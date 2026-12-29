using System;
using System.Collections.Generic;

namespace AIGameChat.Core
{
    /// <summary>设置页里的「接口预设」一项。</summary>
    public sealed class ChatUiPreset
    {
        public string Id;
        public string Label;
        public string BaseUrl;
        public string DefaultModel;
        public bool RequiresKey;
    }

    /// <summary>适配本项目的接口预设（OpenAI 兼容：DeepSeek / OpenAI / OpenRouter / Ollama / LM Studio / 自定义）。</summary>
    public static class ChatUiPresets
    {
        public static readonly IReadOnlyList<ChatUiPreset> All = new List<ChatUiPreset>
        {
            new ChatUiPreset { Id = "deepseek",   Label = "DeepSeek",    BaseUrl = "https://api.deepseek.com",        DefaultModel = "deepseek-chat",       RequiresKey = true },
            new ChatUiPreset { Id = "openai",     Label = "OpenAI",      BaseUrl = "https://api.openai.com/v1",       DefaultModel = "gpt-4o-mini",         RequiresKey = true },
            new ChatUiPreset { Id = "openrouter", Label = "OpenRouter",  BaseUrl = "https://openrouter.ai/api/v1",    DefaultModel = "openai/gpt-4o-mini",  RequiresKey = true },
            new ChatUiPreset { Id = "ollama",     Label = "Ollama 本地", BaseUrl = "http://127.0.0.1:11434/v1",       DefaultModel = "qwen2.5:14b",         RequiresKey = false },
            new ChatUiPreset { Id = "lmstudio",   Label = "LM Studio",   BaseUrl = "http://127.0.0.1:1234/v1",        DefaultModel = "local-model",         RequiresKey = false },
            new ChatUiPreset { Id = "custom",     Label = "自定义端点",  BaseUrl = "",                                DefaultModel = "",                    RequiresKey = false },
        };

        public static ChatUiPreset Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < All.Count; i++)
                if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase)) return All[i];
            return null;
        }
    }

    /// <summary>
    /// AI 设置页的数据模型（纯数据 + 取值约束，不依赖任何 UI 框架）。
    /// 对应 NTR 设置页清单做了本项目适配：三开关 + 预设 + 地址/模型/密钥 + 温度/Token/超时 +
    /// 回复篇幅 + 主题色（默认透明）+ 呼出键。
    /// </summary>
    public sealed class ChatUiSettings
    {
        public const float TemperatureMin = 0f, TemperatureMax = 1.5f;
        public const int MaxTokensMin = 64, MaxTokensMax = 1024;
        public const int TimeoutMin = 5, TimeoutMax = 90;

        public bool Enabled = false;
        public bool StreamEnabled = true;
        public bool ProactiveEnabled = true;
        public int ProactiveIdleSeconds = 60;
        public bool ShowHint = true;

        public string Preset = "deepseek";
        public string BaseUrl = "https://api.deepseek.com";
        public string Model = "deepseek-chat";
        public string ApiKey = "";

        public float Temperature = 0.8f;
        public int MaxTokens = 600;
        public int TimeoutSeconds = 25;

        /// <summary>concise | natural | detailed</summary>
        public string LengthMode = "natural";

        /// <summary>主题色：空 = 透明（默认）；否则 #RRGGBB。</summary>
        public string ThemeColor = "";

        /// <summary>启动引导页记住的游戏适配器 key（空 = 尚未选择过）。</summary>
        public string Game = "";

        /// <summary>启动引导页记住的游戏路径（游戏目录 / 存档）。</summary>
        public string GamePath = "";

        /// <summary>呼出键（键名，如 Enter / F2 / Tab）。</summary>
        public string Hotkey = "F9";

        public void Normalize()
        {
            if (Temperature < TemperatureMin) Temperature = TemperatureMin;
            if (Temperature > TemperatureMax) Temperature = TemperatureMax;
            if (MaxTokens < MaxTokensMin) MaxTokens = MaxTokensMin;
            if (MaxTokens > MaxTokensMax) MaxTokens = MaxTokensMax;
            if (TimeoutSeconds < TimeoutMin) TimeoutSeconds = TimeoutMin;
            if (TimeoutSeconds > TimeoutMax) TimeoutSeconds = TimeoutMax;
            if (ProactiveIdleSeconds < 10) ProactiveIdleSeconds = 10;
            if (ProactiveIdleSeconds > 3600) ProactiveIdleSeconds = 3600;
            if (BaseUrl == null) BaseUrl = "";
            if (Model == null) Model = "";
            if (ApiKey == null) ApiKey = "";
            if (ThemeColor == null) ThemeColor = "";
            if (string.IsNullOrEmpty(Hotkey)) Hotkey = "F9";
            if (LengthMode != "concise" && LengthMode != "natural" && LengthMode != "detailed") LengthMode = "natural";
            if (Preset == null) Preset = "custom";
        }

        /// <summary>当前设置是否具备发起对话的条件（本地模型可无 key）。</summary>
        public bool IsConfigured()
        {
            if (string.IsNullOrWhiteSpace(BaseUrl) || string.IsNullOrWhiteSpace(Model)) return false;
            ChatUiPreset preset = ChatUiPresets.Find(Preset);
            bool needsKey = preset == null || preset.RequiresKey;
            if (needsKey && string.IsNullOrWhiteSpace(ApiKey)) return false;
            return true;
        }

        public ProviderConfig ToProviderConfig()
        {
            return new ProviderConfig { BaseUrl = (BaseUrl ?? "").Trim(), Model = (Model ?? "").Trim(), ApiKey = (ApiKey ?? "").Trim() };
        }

        /// <summary>回复篇幅 → 给 ChatAgent 配置的 maxTokens 上限（简洁 220 / 自然 600 / 详尽 1024）。</summary>
        public int ResolveConfiguredMaxTokens()
        {
            switch (LengthMode)
            {
                case "concise": return 220;
                case "detailed": return 1024;
                default: return MaxTokens;
            }
        }

        public string LengthHint()
        {
            switch (LengthMode)
            {
                case "concise": return "始终简短回应（1 句为主）";
                case "detailed": return "现场允许时尽量展开多说几句";
                default: return "闲聊自由长短，认真提问时展开";
            }
        }

        public ChatUiSettings Clone()
        {
            return (ChatUiSettings)MemberwiseClone();
        }
    }
}
