using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AIGameChat.Core;
using Xunit;

/// <summary>
/// 真实 API 冒烟测试：从环境变量读取配置（AI_BASE_URL / AI_MODEL / AI_API_KEY）。
/// 未配置时静默跳过（视为通过），避免 CI 或无密钥环境误报。
/// </summary>
public class LiveApiSmokeTest
{
    [Fact]
    public async Task Live_ChatCompletions_RoundTrip()
    {
        string baseUrl = Environment.GetEnvironmentVariable("AI_BASE_URL") ?? "";
        string model = Environment.GetEnvironmentVariable("AI_MODEL") ?? "";
        string key = Environment.GetEnvironmentVariable("AI_API_KEY") ?? "";
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(key))
            return;

        var provider = new OpenAICompatibleProvider(new ProviderConfig { BaseUrl = baseUrl, Model = model, ApiKey = key });
        ChatResult result = await provider.SendChatAsync(new ChatRequest
        {
            Messages = new List<ChatMessage> { new ChatMessage("user", "用一句话回复：你好") },
            Stream = false,
            Temperature = 0.2f,
            MaxTokens = 32,
            TimeoutSeconds = 30
        }, null, default);

        Assert.True(result.Success, "调用失败: " + result.ErrorCode + " " + result.ErrorDetail);
        Assert.False(string.IsNullOrWhiteSpace(result.ReplyText), "返回内容为空");
    }
}
