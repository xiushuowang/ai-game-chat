using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AIGameChat.Core
{
    /// <summary>多角色会话管理：一个实例管多个角色；不同角色可并行，同一角色串行（忙则拒绝）。</summary>
    public class ChatSessionManager
    {
        private readonly ILLMProvider _provider;
        private readonly IPromptComposer _composer;
        private readonly IMemoryStore _memory;
        private readonly IOutputParser _parser;
        private readonly Dictionary<string, ChatAgent> _agents = new Dictionary<string, ChatAgent>();

        public ChatSessionManager(ILLMProvider provider, IPromptComposer composer, IMemoryStore memory, IOutputParser parser)
        {
            _provider = provider;
            _composer = composer;
            _memory = memory;
            _parser = parser;
        }

        public void Register(string characterId, IContextAdapter adapter)
        {
            if (!_agents.ContainsKey(characterId))
                _agents[characterId] = new ChatAgent(_provider, _composer, _memory, _parser, adapter);
        }

        public Task<ChatOutput> SendAsync(string characterId, string userText, Action<string> onChunk = null, CancellationToken ct = default)
        {
            if (!_agents.TryGetValue(characterId, out ChatAgent agent))
                throw new InvalidOperationException("未注册角色: " + characterId);
            return agent.SendAsync(userText, onChunk, ct);
        }

        public bool IsBusy(string characterId) => _agents.TryGetValue(characterId, out ChatAgent a) && a.IsBusy;

        public void Cancel(string characterId)
        {
            if (_agents.TryGetValue(characterId, out ChatAgent a)) a.Cancel();
        }
    }
}
