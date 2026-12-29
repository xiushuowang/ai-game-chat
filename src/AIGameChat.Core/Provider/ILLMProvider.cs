using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AIGameChat.Core
{
    public class ChatRequest
    {
        public List<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
        public bool Stream { get; set; }
        public float Temperature { get; set; }
        public int MaxTokens { get; set; }
        public int TimeoutSeconds { get; set; }
    }

    public class ProviderConfig
    {
        public string BaseUrl { get; set; }
        public string Model { get; set; }
        public string ApiKey { get; set; }
    }

    /// <summary>大模型接入抽象（可插拔）。实现只认 OpenAI 兼容协议即可。</summary>
    public interface ILLMProvider
    {
        Task<ChatResult> SendChatAsync(ChatRequest request, Action<string> onChunk, CancellationToken cancellationToken);

        Task<ChatTestResult> TestConnectionAsync(ProviderConfig config, CancellationToken cancellationToken);
    }
}
