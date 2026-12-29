using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AIGameChat.Core
{
    /// <summary>编排入口：把「读状态 → 取记忆 → 组提示词 → 调模型 → 解析 → 存记忆（含长期事实抽取）」串起来。同一实例串行（忙则拒绝），可取消。</summary>
    public class ChatAgent
    {
        public const int DefaultMaxHistory = 16;

        private readonly ILLMProvider _provider;
        private readonly IPromptComposer _composer;
        private readonly IMemoryStore _memory;
        private readonly IOutputParser _parser;
        private readonly IContextAdapter _context;

        private float _temperature = 0.8f;
        private int _maxTokens = 600;
        private int _timeoutSeconds = 25;

        private readonly object _gate = new object();
        private CancellationTokenSource _cts;

        /// <summary>可选事实抽取器；默认 null（不抽取长期记忆，仅短期原文窗口）。</summary>
        public IFactExtractor FactExtractor { get; set; }

        public bool IsBusy
        {
            get { lock (_gate) return _cts != null; }
        }

        public ChatAgent(ILLMProvider provider, IPromptComposer composer, IMemoryStore memory, IOutputParser parser, IContextAdapter context)
        {
            _provider = provider;
            _composer = composer;
            _memory = memory;
            _parser = parser;
            _context = context;
        }

        public void Configure(float temperature, int maxTokens, int timeoutSeconds)
        {
            _temperature = temperature;
            _maxTokens = maxTokens;
            _timeoutSeconds = timeoutSeconds;
        }

        public void Cancel()
        {
            lock (_gate)
            {
                _cts?.Cancel();
            }
        }

        public async Task<ChatOutput> SendAsync(string userText, Action<string> onChunk = null, CancellationToken ct = default)
        {
            lock (_gate)
            {
                if (_cts != null) return new ChatOutput(); // 忙：拒绝并返回空
                _cts = new CancellationTokenSource();
            }

            try
            {
                using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token))
                {
                    return await SendCoreAsync(userText, onChunk, linked.Token).ConfigureAwait(false);
                }
            }
            finally
            {
                lock (_gate)
                {
                    _cts?.Dispose();
                    _cts = null;
                }
            }
        }

        /// <summary>
        /// 主动说话：不由玩家输入触发，而是由定时/情境触发，让角色自己开口（对标 NTR 的 proactive speech）。
        /// 会把一句"情境提示"作为隐藏的 user 消息发给模型，回复照常记入记忆。
        /// </summary>
        public Task<ChatOutput> SendProactiveAsync(string situation = null, Action<string> onChunk = null, CancellationToken ct = default)
        {
            string prompt = string.IsNullOrWhiteSpace(situation)
                ? "（对方一时没有说话。请你按照此刻的心情和状态，自然地对对方主动开口，说一句简短的话。）"
                : "（此刻的情境：" + situation + " 请你按照此刻的心情和状态，自然地对对方主动开口，说一句简短的话。）";
            return SendAsync(prompt, onChunk, ct);
        }

        private async Task<ChatOutput> SendCoreAsync(string userText, Action<string> onChunk, CancellationToken ct)
        {
            GameContext ctx = _context.ReadState();
            if (ctx == null) return new ChatOutput();
            string id = ctx.CharacterId ?? "";
            List<string> facts = _memory.GetFacts(id);
            List<ChatMessage> history = _memory.GetRecent(id, DefaultMaxHistory);
            List<ChatMessage> messages = _composer.Compose(ctx, facts, history, userText);

            ReplyLength length = ReplyLengthPolicy.Decide(userText, ctx);
            int maxTokens = ReplyLengthPolicy.ResolveMaxTokens(length, _maxTokens);

            Action<string> cleanChunk = null;
            if (onChunk != null)
            {
                cleanChunk = raw => onChunk(_parser.ExtractStreamingText(raw));
            }

            ChatResult result = await _provider.SendChatAsync(new ChatRequest
            {
                Messages = messages,
                Stream = true,
                Temperature = _temperature,
                MaxTokens = maxTokens,
                TimeoutSeconds = _timeoutSeconds
            }, cleanChunk, ct).ConfigureAwait(false);

            ChatOutput output = new ChatOutput();
            if (result != null && result.Success)
            {
                ChatOutput parsed = _parser.Parse(result.ReplyText);
                _memory.AppendRound(id, userText, parsed.Text, parsed.Meta.Emotion);

                // 长期记忆：攒满轮数后，用事实抽取器把"关键事实"沉淀下来（默认关闭，防污染）
                if (FactExtractor != null && _memory.NeedsConsolidate(id))
                {
                    List<ChatMessage> recent = _memory.GetRecent(id, DefaultMaxHistory);
                    List<string> newFacts = await FactExtractor.ExtractAsync(id, recent).ConfigureAwait(false);
                    if (newFacts != null && newFacts.Count > 0) _memory.AddFacts(id, newFacts);
                }

                output.Text = parsed.Text;
                output.Meta = parsed.Meta;
            }
            return output;
        }
    }
}
