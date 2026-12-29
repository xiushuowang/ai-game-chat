using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIGameChat.BepInEx
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.aigamechat.bepinex";
        public const string PluginName = "AIGameChat";
        public const string PluginVersion = "0.1.0";

        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static PluginSettings Settings;

        private static GameObject _host;

        internal ConfigEntry<string> BaseUrl;
        internal ConfigEntry<string> Model;
        internal ConfigEntry<string> ApiKey;
        internal ConfigEntry<float> Temperature;
        internal ConfigEntry<int> MaxTokens;
        internal ConfigEntry<int> TimeoutSeconds;

        internal ConfigEntry<string> CharacterName;
        internal ConfigEntry<string> PlayerName;
        internal ConfigEntry<string> Scene;

        internal ConfigEntry<string> SystemTemplate;
        internal ConfigEntry<string> UserTemplate;

        internal ConfigEntry<KeyCode> ToggleKey;
        internal ConfigEntry<bool> EnableLongTermMemory;
        internal ConfigEntry<string> MemoryFile;
        internal ConfigEntry<string> AutoTestMessage;
        internal ConfigEntry<string> AdapterKey;
        internal ConfigEntry<string> AdapterDataPath;
        internal ConfigEntry<bool> Verbose;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            BaseUrl = Config.Bind("Provider", "BaseUrl", "http://127.0.0.1:11434/v1",
                "OpenAI 兼容接口地址（如 https://api.deepseek.com 或 http://127.0.0.1:11434/v1）");
            Model = Config.Bind("Provider", "Model", "qwen2.5:14b", "模型名");
            ApiKey = Config.Bind("Provider", "ApiKey", "",
                "API Key（仅保存在本机 BepInEx/config 中，切勿提交到仓库或分享）");
            Temperature = Config.Bind("Provider", "Temperature", 0.8f, "温度（0~1.5）");
            MaxTokens = Config.Bind("Provider", "MaxTokens", 600, "最大输出 token（64~1024）");
            TimeoutSeconds = Config.Bind("Provider", "TimeoutSeconds", 25, "超时秒数（5~90）");

            CharacterName = Config.Bind("Character", "Name", "小助手", "角色名");
            PlayerName = Config.Bind("Character", "PlayerName", "玩家", "玩家名");
            Scene = Config.Bind("Character", "Scene", "示例场景", "场景描述");

            SystemTemplate = Config.Bind("Prompt", "SystemTemplate",
                "你是{character_name}，正在和{player_name}相处。\n" +
                "【场景】{scene}（{location}），{game_time}\n" +
                "【你此刻】{current_activity}；穿着：{outfit}；心情：{mood}\n" +
                "【关系】{relationship}\n" +
                "【身边的人】{others}\n" +
                "【你记得的事】{facts}\n" +
                "【其它】{extra}\n" +
                "请始终以角色身份、用{language}自然回答，不要提到你是 AI 或系统。\n" +
                "每次回复末尾附一行：<META>{\"emotion\":\"normal\"}</META>（emotion 可选 normal/shy/nervous/guilty/cold）",
                "系统提示词模板（支持 {character_name}/{player_name}/{scene}/{location}/{outfit}/{others}/{facts}/{extra} 等占位符）");
            UserTemplate = Config.Bind("Prompt", "UserTemplate", "{user_text}", "用户消息模板");

            ToggleKey = Config.Bind("UI", "ToggleKey", KeyCode.F8, "打开/关闭聊天窗的按键");
            EnableLongTermMemory = Config.Bind("Memory", "EnableLongTermMemory", true, "是否启用长期事实抽取");
            MemoryFile = Config.Bind("Memory", "File", "BepInEx/config/AIGameChat/memory.json",
                "记忆落盘文件（相对游戏根目录；留空=不落盘）");
            AutoTestMessage = Config.Bind("Debug", "AutoTestMessage", "", "调试用：启动后自动发送的一条消息（留空=不发送）");
            Verbose = Config.Bind("Debug", "Verbose", false, "输出适配器原始字段等调试日志");
            AdapterKey = Config.Bind("Adapter", "Key", "ntr",
                "适配器：ntr=NTR反射；demo=演示；或 hikikomori/otousan/romantic/natsunooto/dongri/xiari/wolf");
            AdapterDataPath = Config.Bind("Adapter", "DataPath", "",
                "适配器要读的存档/数据路径（ntr/demo/wolf 留空）");

            // 配置快照成纯 C# 对象：插件实例可能被游戏销毁，但静态快照不受影响
            Settings = new PluginSettings
            {
                BaseUrl = BaseUrl.Value,
                Model = Model.Value,
                ApiKey = ResolveApiKey(),
                Temperature = Temperature.Value,
                MaxTokens = MaxTokens.Value,
                TimeoutSeconds = TimeoutSeconds.Value,
                CharacterName = CharacterName.Value,
                PlayerName = PlayerName.Value,
                Scene = Scene.Value,
                SystemTemplate = SystemTemplate.Value,
                UserTemplate = UserTemplate.Value,
                ToggleKey = ToggleKey.Value,
                EnableLongTermMemory = EnableLongTermMemory.Value,
                MemoryFile = MemoryFile.Value,
                AutoTestMessage = AutoTestMessage.Value,
                AdapterKey = AdapterKey.Value,
                AdapterDataPath = AdapterDataPath.Value,
                Verbose = Verbose.Value
            };

            // 静态事件不受 GameObject 生命周期影响，是重建宿主的可靠入口
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureHost();

            // 兜底看门狗：万一游戏在 sceneLoaded 之后又清掉宿主（且不再切场景），
            // 用主线程 SynchronizationContext + 定时器定期检查并重建。
            _mainContext = SynchronizationContext.Current;
            if (_mainContext != null)
            {
                _watchdog = new Timer(_ =>
                {
                    try { _mainContext.Post(_ => EnsureHost(), null); }
                    catch { /* 进程退出阶段可能失败，忽略 */ }
                }, null, 2000, 2000);
            }

            Logger.LogInfo(PluginName + " loaded. watchdog=" + (_mainContext != null));
        }

        private static SynchronizationContext _mainContext;
        private static Timer _watchdog;

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            Log?.LogInfo("[lifecycle] sceneLoaded: " + scene.name + " (" + mode + ")");
            EnsureHost();
        }

        /// <summary>确保 UI 宿主存在；宿主被销毁后会重建（游戏启动/切场景时会清掉根对象）。</summary>
        internal static void EnsureHost()
        {
            if (_host != null) return;
            _host = new GameObject("AIGameChatHost");
            DontDestroyOnLoad(_host);
            _host.AddComponent<MainThreadDispatcher>();
            _host.AddComponent<ChatWindow>();
            Log?.LogInfo("[lifecycle] UI host created");
        }

        internal string ResolveApiKey()
        {
            string key = ApiKey != null ? (ApiKey.Value ?? "") : "";
            if (string.IsNullOrWhiteSpace(key))
                key = System.Environment.GetEnvironmentVariable("AIGAMECHAT_API_KEY") ?? "";
            return key.Trim();
        }
    }

    /// <summary>纯 C# 配置快照（不依赖 Unity 对象生命周期）。</summary>
    public class PluginSettings
    {
        public string BaseUrl;
        public string Model;
        public string ApiKey;
        public float Temperature;
        public int MaxTokens;
        public int TimeoutSeconds;
        public string CharacterName;
        public string PlayerName;
        public string Scene;
        public string SystemTemplate;
        public string UserTemplate;
        public KeyCode ToggleKey;
        public bool EnableLongTermMemory;
        public string MemoryFile;
        public string AutoTestMessage;
        public string AdapterKey;
        public string AdapterDataPath;
        public bool Verbose;
    }
}
