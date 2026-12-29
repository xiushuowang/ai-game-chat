using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AIGameChat.Adapters;
using AIGameChat.Core;

namespace AIGameChat.Il2Cpp
{
    /// <summary>
    /// 纯 C# 的聊天状态与逻辑（不是 Il2Cpp 注入类，避免注入类字段限制）。
    /// 持有 ChatAgent、记忆、消息列表；UI 只负责画它。
    /// </summary>
    internal static class ChatBridge
    {
        public static readonly List<string> Log = new List<string>();
        public static string Streaming = "";
        public static bool Busy;
        public static string Input = "";
        public static IContextAdapter Adapter;
        public static JsonMemoryStore Memory;
        public static UnityEngine.GUI.WindowFunction WindowFunc;

        private static ChatAgent _agent;
        private static string _memoryPath;

        public static void Init(PluginConfig cfg)
        {
            IContextAdapter l0 = AdapterRegistry.Create(cfg.Adapter, cfg.SavePath);
            if (l0 == null)
            {
                Plugin.Logger?.LogWarning("[bridge] 未知适配器 key=" + cfg.Adapter);
                return;
            }

            // 冗余回退链：L2 运行时（反射 interop 对象）→ L0 存档。任一层失败自动降级。
            if (cfg.UseRuntime)
            {
                var l2 = new Il2CppRuntimeAdapter();
                Adapter = new FallbackContextAdapter(l2, l0);
                Plugin.Logger?.LogInfo("[bridge] context chain: L2(Il2CppRuntimeAdapter) -> L0(" + l0.GetType().Name + ")");
            }
            else
            {
                Adapter = l0;
                Plugin.Logger?.LogInfo("[bridge] context chain: L0(" + l0.GetType().Name + ") only");
            }

            var provider = new OpenAICompatibleProvider(new ProviderConfig
            {
                BaseUrl = cfg.BaseUrl,
                Model = cfg.Model,
                ApiKey = cfg.ApiKey
            });
            var composer = new TemplateComposer(cfg.SystemTemplate, cfg.UserTemplate);
            Memory = new JsonMemoryStore();
            _memoryPath = ResolveMemoryPath(cfg.MemoryFile);
            if (!string.IsNullOrEmpty(_memoryPath))
            {
                Memory.Load(_memoryPath);
                Plugin.Logger?.LogInfo("[memory] file=" + _memoryPath);
            }
            var parser = new SafetyParser();
            _agent = new ChatAgent(provider, composer, Memory, parser, Adapter);
            _agent.Configure(cfg.Temperature, cfg.MaxTokens, cfg.TimeoutSeconds);
            if (cfg.EnableLongTermMemory)
                _agent.FactExtractor = new LlmFactExtractor(provider);

            GameContext c = Adapter.ReadState();
            object src = null;
            c.Extra.TryGetValue("context_source", out src);
            Plugin.Logger?.LogInfo("[ctx] src=" + (src ?? "?") + " | " + c.CharacterName + " | " + c.PlayerName + " | " + c.Scene
                + " | " + c.Location + " | " + c.GameTime + " | tier=" + c.RelationshipTier);
        }

        public static void Send(string text)
        {
            if (Busy || _agent == null) return;
            text = (text ?? "").Trim();
            if (text.Length == 0) return;

            Busy = true;
            Streaming = "";
            AddLog("你：" + text);
            _ = SendCore(text);
        }

        private static async Task SendCore(string text)
        {
            try
            {
                ChatOutput output = await _agent.SendAsync(text, chunk =>
                {
                    // 流式 chunk 在线程池回调 → 切回主线程
                    MainThreadQueue.Enqueue(() => { Streaming = chunk; });
                });

                MainThreadQueue.Enqueue(() =>
                {
                    Busy = false;
                    if (output != null && !string.IsNullOrEmpty(output.Text))
                    {
                        AddLog("角色：" + output.Text);
                        Plugin.Logger?.LogInfo("[chat] reply: " + output.Text);
                    }
                    else
                    {
                        AddLog("（没有收到回复）");
                        Plugin.Logger?.LogWarning("[chat] empty reply");
                    }
                    Streaming = "";
                    SaveMemory();
                });
            }
            catch (Exception ex)
            {
                MainThreadQueue.Enqueue(() =>
                {
                    Busy = false;
                    AddLog("[错误] " + ex.Message);
                    Plugin.Logger?.LogError("[chat] send failed: " + ex);
                    Streaming = "";
                });
            }
        }

        public static void AddLog(string line)
        {
            Log.Add(line);
            while (Log.Count > 200) Log.RemoveAt(0);
        }

        /// <summary>拼出界面要显示的文本（取最近若干行，避免太长）。</summary>
        public static string GetDisplayText()
        {
            int start = Math.Max(0, Log.Count - 24);
            string text = "";
            for (int i = start; i < Log.Count; i++)
            {
                text += Log[i];
                if (i < Log.Count - 1) text += "\n";
            }
            if (!string.IsNullOrEmpty(Streaming))
                text += "\n" + Streaming;
            return text;
        }

        public static void SaveMemory()
        {
            if (Memory == null || string.IsNullOrEmpty(_memoryPath)) return;
            try { Memory.Save(_memoryPath); }
            catch (Exception ex) { Plugin.Logger?.LogWarning("[memory] save failed: " + ex.Message); }
        }

        private static string ResolveMemoryPath(string file)
        {
            if (string.IsNullOrWhiteSpace(file)) return null;
            if (System.IO.Path.IsPathRooted(file)) return file;
            string root = null;
            try { root = global::BepInEx.Paths.GameRootPath; } catch { }
            if (string.IsNullOrEmpty(root)) root = ".";
            return System.IO.Path.Combine(root, file);
        }
    }
}
