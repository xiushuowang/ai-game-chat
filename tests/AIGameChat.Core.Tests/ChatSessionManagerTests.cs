using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIGameChat.Core;
using Xunit;

public class ChatSessionManagerTests
{
    private sealed class FakeAdapter : IContextAdapter
    {
        private readonly string _name;
        public FakeAdapter(string name) { _name = name; }
        public GameContext ReadState() => new GameContext { CharacterId = _name, CharacterName = _name };
    }

    private sealed class FakeProvider : ILLMProvider
    {
        public int DelayMs { get; set; }
        public Task<ChatResult> SendChatAsync(ChatRequest request, Action<string> onChunk, CancellationToken ct)
        {
            if (DelayMs > 0) return Task.Delay(DelayMs, ct).ContinueWith(_ => Reply());
            return Task.FromResult(Reply());
        }
        private static ChatResult Reply() => new ChatResult { Success = true, ErrorCode = ChatErrorCode.None, ReplyText = "回复" };
        public Task<ChatTestResult> TestConnectionAsync(ProviderConfig config, CancellationToken ct)
            => Task.FromResult(new ChatTestResult { Success = true });
    }

    private sealed class FakeFactExtractor : IFactExtractor
    {
        public Task<List<string>> ExtractAsync(string characterId, List<ChatMessage> recent)
            => Task.FromResult(new List<string> { "记得主角是" + characterId });
    }

    [Fact]
    public async Task Manager_MultiCharacter_IsolatedMemory()
    {
        var memory = new JsonMemoryStore();
        var mgr = new ChatSessionManager(new FakeProvider(), new TemplateComposer("你是{character_name}"), memory, new SafetyParser());
        mgr.Register("小红", new FakeAdapter("小红"));
        mgr.Register("小蓝", new FakeAdapter("小蓝"));

        await mgr.SendAsync("小红", "hi");
        await mgr.SendAsync("小蓝", "hi");

        Assert.Equal(2, memory.GetRecent("小红", 16).Count);
        Assert.Equal(2, memory.GetRecent("小蓝", 16).Count);
    }

    [Fact]
    public async Task Manager_IsBusy_WhileSending()
    {
        var slowProvider = new FakeProvider { DelayMs = 200 };
        var mgr = new ChatSessionManager(slowProvider, new TemplateComposer("你是{character_name}"), new JsonMemoryStore(), new SafetyParser());
        mgr.Register("小红", new FakeAdapter("小红"));

        Task<ChatOutput> task = mgr.SendAsync("小红", "hi");
        Assert.True(mgr.IsBusy("小红"));
        await task;
        Assert.False(mgr.IsBusy("小红"));
    }

    [Fact]
    public async Task Agent_ExtractsFacts_WhenConsolidating()
    {
        var memory = new JsonMemoryStore();
        var agent = new ChatAgent(new FakeProvider(), new TemplateComposer("你是{character_name}"), memory, new SafetyParser(), new FakeAdapter("小红"));
        agent.FactExtractor = new FakeFactExtractor();

        for (int i = 0; i < 9; i++) await agent.SendAsync("msg" + i);

        Assert.True(memory.GetFacts("小红").Count > 0);
    }
}
