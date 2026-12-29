using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AIGameChat.Core;
using Xunit;

public class OpenAICompatibleProviderTests
{
    [Fact]
    public async Task Send_NonStream_ParsesContent()
    {
        using MockOpenAiServer server = new MockOpenAiServer(body =>
            new MockResponse { Body = "{\"choices\":[{\"message\":{\"content\":\"你好呀\"}}]}" });

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = server.BaseUrl, Model = "test" });
        ChatResult result = await provider.SendChatAsync(new ChatRequest
        {
            Messages = new List<ChatMessage> { new ChatMessage("user", "hi") },
            Stream = false,
            TimeoutSeconds = 10
        }, null, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("你好呀", result.ReplyText);
    }

    [Fact]
    public async Task Send_Stream_AccumulatesDeltas()
    {
        string sse =
            "data: {\"choices\":[{\"delta\":{\"content\":\"你\"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"好\"}}]}\n\n" +
            "data: [DONE]\n\n";
        using MockOpenAiServer server = new MockOpenAiServer(body =>
            new MockResponse { Body = sse, ContentType = "text/event-stream" });

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = server.BaseUrl, Model = "test" });
        var sb = new StringBuilder();
        ChatResult result = await provider.SendChatAsync(new ChatRequest
        {
            Messages = new List<ChatMessage> { new ChatMessage("user", "hi") },
            Stream = true,
            TimeoutSeconds = 10
        }, raw => sb.Append(raw), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("你好", result.ReplyText);
    }

    [Fact]
    public async Task Send_Unauthorized_ExtractsErrorMessage()
    {
        using MockOpenAiServer server = new MockOpenAiServer(body =>
            new MockResponse { StatusCode = 401, Body = "{\"error\":{\"message\":\"Invalid API key\"}}" });

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = server.BaseUrl, Model = "test" });
        ChatResult result = await provider.SendChatAsync(new ChatRequest
        {
            Messages = new List<ChatMessage> { new ChatMessage("user", "hi") },
            Stream = false,
            TimeoutSeconds = 10
        }, null, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(ChatErrorCode.Unauthorized, result.ErrorCode);
        Assert.Contains("Invalid API key", result.ErrorDetail);
    }

    [Fact]
    public async Task Send_NotConfigured_Fails()
    {
        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = "", Model = "test" });
        ChatResult result = await provider.SendChatAsync(new ChatRequest
        {
            Messages = new List<ChatMessage> { new ChatMessage("user", "hi") },
            Stream = false
        }, null, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(ChatErrorCode.NotConfigured, result.ErrorCode);
    }

    [Fact]
    public async Task Send_RetriesOnServerError()
    {
        int calls = 0;
        using MockOpenAiServer server = new MockOpenAiServer(body =>
        {
            calls++;
            if (calls == 1) return new MockResponse { StatusCode = 500, Body = "{\"error\":{\"message\":\"boom\"}}" };
            return new MockResponse { Body = "{\"choices\":[{\"message\":{\"content\":\"恢复\"}}]}" };
        });

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = server.BaseUrl, Model = "test" });
        ChatResult result = await provider.SendChatAsync(new ChatRequest
        {
            Messages = new List<ChatMessage> { new ChatMessage("user", "hi") },
            Stream = false,
            TimeoutSeconds = 10
        }, null, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("恢复", result.ReplyText);
        Assert.Equal(2, server.RequestCount);
    }
}
