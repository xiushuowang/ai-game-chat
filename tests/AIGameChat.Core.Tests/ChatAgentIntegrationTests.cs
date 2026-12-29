using System.Threading.Tasks;
using AIGameChat.Core;
using Xunit;

public class ChatAgentIntegrationTests
{
    private sealed class FakeAdapter : IContextAdapter
    {
        public GameContext ReadState()
        {
            return new GameContext { CharacterId = "c1", CharacterName = "小红", Scene = "客厅" };
        }
    }

    [Fact]
    public async Task SendAsync_EndToEnd_ComposeCallParseStore()
    {
        string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"你好呀\"}}]}\n\ndata: [DONE]\n\n";
        using MockOpenAiServer server = new MockOpenAiServer(body =>
            new MockResponse { Body = sse, ContentType = "text/event-stream" });

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = server.BaseUrl, Model = "test" });
        var memory = new JsonMemoryStore();
        var agent = new ChatAgent(
            provider,
            new TemplateComposer("你是{character_name}，你在{scene}"),
            memory,
            new SafetyParser(),
            new FakeAdapter());

        ChatOutput output = await agent.SendAsync("嗨");

        Assert.Equal("你好呀", output.Text);
        Assert.Equal(2, memory.GetRecent("c1", 16).Count);
        Assert.Equal(1, server.RequestCount);
        Assert.Contains("你是小红", server.LastRequestBody);
    }

    [Fact]
    public async Task SendProactiveAsync_UsesHint_AndRecordsRound()
    {
        string sse = "data: {\"choices\":[{\"delta\":{\"content\":\"（主动）在吗？\"}}]}\n\ndata: [DONE]\n\n";
        using MockOpenAiServer server = new MockOpenAiServer(body =>
            new MockResponse { Body = sse, ContentType = "text/event-stream" });

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = server.BaseUrl, Model = "test" });
        var memory = new JsonMemoryStore();
        var agent = new ChatAgent(
            provider,
            new TemplateComposer("你是{character_name}，你在{scene}"),
            memory,
            new SafetyParser(),
            new FakeAdapter());

        ChatOutput output = await agent.SendProactiveAsync("外面打雷了");

        Assert.Equal("（主动）在吗？", output.Text);
        Assert.Contains("外面打雷了", server.LastRequestBody);
        Assert.Contains("主动开口", server.LastRequestBody);
        Assert.Equal(2, memory.GetRecent("c1", 16).Count);
    }
}
