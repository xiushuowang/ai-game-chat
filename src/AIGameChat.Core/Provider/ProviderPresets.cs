namespace AIGameChat.Core
{
    /// <summary>常用 Provider 预设（只作便利；ProviderConfig 本身已支持任意自定义 baseUrl/model）。</summary>
    public static class ProviderPresets
    {
        public static ProviderConfig DeepSeek(string apiKey) =>
            new ProviderConfig { BaseUrl = "https://api.deepseek.com", Model = "deepseek-chat", ApiKey = apiKey };

        public static ProviderConfig OpenAI(string apiKey) =>
            new ProviderConfig { BaseUrl = "https://api.openai.com/v1", Model = "gpt-4o-mini", ApiKey = apiKey };

        public static ProviderConfig Ollama(string model = "qwen2.5:14b") =>
            new ProviderConfig { BaseUrl = "http://127.0.0.1:11434/v1", Model = model, ApiKey = "" };

        public static ProviderConfig LMStudio(string model = "local-model") =>
            new ProviderConfig { BaseUrl = "http://127.0.0.1:1234/v1", Model = model, ApiKey = "" };

        public static ProviderConfig OpenRouter(string apiKey, string model = "openai/gpt-4o-mini") =>
            new ProviderConfig { BaseUrl = "https://openrouter.ai/api/v1", Model = model, ApiKey = apiKey };

        public static ProviderConfig Venice(string apiKey, string model = "llama-3.1-70b") =>
            new ProviderConfig { BaseUrl = "https://api.venice.ai/api/v1", Model = model, ApiKey = apiKey };

        public static ProviderConfig Custom(string baseUrl, string model, string apiKey = "") =>
            new ProviderConfig { BaseUrl = baseUrl, Model = model, ApiKey = apiKey };
    }
}
