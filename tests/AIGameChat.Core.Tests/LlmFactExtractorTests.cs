using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIGameChat.Core;
using Xunit;

public class LlmFactExtractorTests
{
    private sealed class FakeProvider : ILLMProvider
    {
        private readonly string _reply;
        public FakeProvider(string reply) { _reply = reply; }
        public Task<ChatResult> SendChatAsync(ChatRequest request, Action<string> onChunk, CancellationToken ct)
            => Task.FromResult(new ChatResult { Success = true, ErrorCode = ChatErrorCode.None, ReplyText = _reply });
        public Task<ChatTestResult> TestConnectionAsync(ProviderConfig config, CancellationToken ct)
            => Task.FromResult(new ChatTestResult { Success = true });
    }

    [Fact]
    public async Task Extract_ParsesLinesAndStripsMarkers()
    {
        var extractor = new LlmFactExtractor(new FakeProvider("主角叫佐藤\n- 约定周五见面\n1. 去过居酒屋"));
        List<string> facts = await extractor.ExtractAsync("小红", new List<ChatMessage> { new ChatMessage("user", "hi") });

        Assert.Equal(3, facts.Count);
        Assert.Equal("主角叫佐藤", facts[0]);
        Assert.Equal("约定周五见面", facts[1]);
        Assert.Equal("去过居酒屋", facts[2]);
    }
}
