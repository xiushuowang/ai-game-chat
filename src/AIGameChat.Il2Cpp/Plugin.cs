using System;
using System.IO;
using AIGameChat.Core;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using Newtonsoft.Json;
using UnityEngine;

namespace AIGameChat.Il2Cpp
{
    /// <summary>
    /// BepInEx 6（Unity IL2CPP）插件入口。
    /// 读 JSON 配置 → 注册 IMGUI 聊天窗 → 挂到场景。
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BasePlugin
    {
        public const string PluginGuid = "com.aigamechat.il2cpp";
        public const string PluginName = "AIGameChat IL2CPP";
        public const string PluginVersion = "0.1.0";

        internal static ManualLogSource Logger;
        internal static PluginConfig Cfg;

        public override void Load()
        {
            Logger = base.Log;
            Logger.LogInfo(PluginName + " loaded.");

            Cfg = LoadConfig();
            Logger.LogInfo("[config] adapter=" + Cfg.Adapter + " savePath=" + Cfg.SavePath);

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<Il2CppChatWindow>();
                AddComponent<Il2CppChatWindow>();
                Logger.LogInfo("[ui] Il2CppChatWindow added");
            }
            catch (Exception ex)
            {
                Logger.LogError("[ui] 挂载聊天窗失败：" + ex);
            }
        }

        private PluginConfig LoadConfig()
        {
            try
            {
                string dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
                string path = Path.Combine(dir, "config.json");
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    PluginConfig cfg = JsonConvert.DeserializeObject<PluginConfig>(json);
                    if (cfg != null) return cfg;
                }
                Logger.LogWarning("[config] 未找到 config.json，使用默认配置：" + path);
            }
            catch (Exception ex)
            {
                Logger.LogError("[config] 读取失败：" + ex.Message);
            }
            return new PluginConfig();
        }
    }

    /// <summary>插件配置（JSON，与插件 DLL 同目录）。</summary>
    public class PluginConfig
    {
        [JsonProperty("adapter")]
        public string Adapter { get; set; } = "hikikomori";

        [JsonProperty("savePath")]
        public string SavePath { get; set; } = "";

        /// <summary>是否启用 L2 运行时适配器（true=L2→L0 回退链；false=只用 L0 存档）。</summary>
        [JsonProperty("useRuntime")]
        public bool UseRuntime { get; set; } = true;

        [JsonProperty("baseUrl")]
        public string BaseUrl { get; set; } = "https://api.deepseek.com";

        [JsonProperty("model")]
        public string Model { get; set; } = "deepseek-chat";

        [JsonProperty("apiKey")]
        public string ApiKey { get; set; } = "";

        [JsonProperty("temperature")]
        public float Temperature { get; set; } = 0.7f;

        [JsonProperty("maxTokens")]
        public int MaxTokens { get; set; } = 600;

        [JsonProperty("timeoutSeconds")]
        public int TimeoutSeconds { get; set; } = 30;

        [JsonProperty("systemTemplate")]
        public string SystemTemplate { get; set; } =
            "你是{character_name}，正在和{player_name}相处。\n" +
            "【场景】{scene}（{location}），{game_time}\n" +
            "【你此刻】{current_activity}；穿着：{outfit}；心情：{mood}\n" +
            "【关系】{relationship}\n" +
            "【你记得的事】{facts}\n" +
            "请始终以角色身份、用{language}自然回答，不要提到你是 AI。";

        [JsonProperty("userTemplate")]
        public string UserTemplate { get; set; } = "{user_text}";

        [JsonProperty("toggleKey")]
        public KeyCode ToggleKey { get; set; } = KeyCode.F8;

        [JsonProperty("enableLongTermMemory")]
        public bool EnableLongTermMemory { get; set; } = true;

        [JsonProperty("memoryFile")]
        public string MemoryFile { get; set; } = "BepInEx/config/AIGameChat/memory_il2cpp.json";

        [JsonProperty("testMessage")]
        public string TestMessage { get; set; } = "";
    }
}
