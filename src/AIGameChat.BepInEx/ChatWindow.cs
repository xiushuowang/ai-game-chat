using System;
using System.Collections;
using System.Collections.Generic;
using AIGameChat.Adapters;
using AIGameChat.Core;
using UnityEngine;

namespace AIGameChat.BepInEx
{
    /// <summary>IMGUI 简易聊天窗：输入 → 调 Core 的 ChatAgent → 流式显示回复。所有 UI 操作在主线程。</summary>
    public class ChatWindow : MonoBehaviour
    {
        private ChatAgent _agent;
        private JsonMemoryStore _memory;
        private string _memoryPath;
        private IContextAdapter _adapter;
        private string _input = "";
        private readonly List<string> _log = new List<string>();
        private string _streaming = "";
        private bool _busy;
        private Vector2 _scroll;
        private bool _visible = true;
        private Rect _rect = new Rect(40f, 40f, 460f, 560f);

        private Texture2D _bg;
        private GUIStyle _labelStyle;
        private bool _loggedGui;
        private bool _hotkeyUnsupported;

        private void Start()
        {
            BuildAgent();
            if (Plugin.Settings != null && !string.IsNullOrEmpty(Plugin.Settings.AutoTestMessage))
                StartCoroutine(AutoSend());
        }

        private IEnumerator AutoSend()
        {
            yield return new WaitForSeconds(1.5f);
            _input = Plugin.Settings.AutoTestMessage;
            Send();
        }

        private void OnDestroy()
        {
            if (_bg != null) Destroy(_bg);
            _bg = null;
        }

        private void BuildAgent()
        {
            PluginSettings s = Plugin.Settings;
            if (s == null) return;

            var cfg = new ProviderConfig
            {
                BaseUrl = s.BaseUrl,
                Model = s.Model,
                ApiKey = s.ApiKey
            };

            var provider = new OpenAICompatibleProvider(cfg);
            var composer = new TemplateComposer(s.SystemTemplate, s.UserTemplate);
            _memory = new JsonMemoryStore();
            _memoryPath = ResolveMemoryPath(s.MemoryFile);
            if (!string.IsNullOrEmpty(_memoryPath))
            {
                _memory.Load(_memoryPath);   // 损坏/不存在都会安全返回
                Plugin.Log?.LogInfo("[memory] file=" + _memoryPath);
            }
            var parser = new SafetyParser();
            IContextAdapter adapter = BuildAdapter(s);
            _adapter = adapter;

            _agent = new ChatAgent(provider, composer, _memory, parser, adapter);
            _agent.Configure(s.Temperature, s.MaxTokens, s.TimeoutSeconds);
            if (s.EnableLongTermMemory)
                _agent.FactExtractor = new LlmFactExtractor(provider);
        }

        private static IContextAdapter BuildAdapter(PluginSettings s)
        {
            string key = (s.AdapterKey ?? "ntr").Trim().ToLowerInvariant();

            if (key == "demo")
            {
                Plugin.Log?.LogInfo("[adapter] DemoContextAdapter");
                return new DemoContextAdapter(s.CharacterName, s.PlayerName, s.Scene);
            }

            if (key == "ntr")
            {
                bool hasGameState = ReflectionUtil.FindType("PlayerData") != null;
                if (!hasGameState)
                    Plugin.Log?.LogWarning("[adapter] 未检测到 PlayerData 类型，NtrContextAdapter 将全部走默认值");
                Plugin.Log?.LogInfo("[adapter] NtrContextAdapter (game=" + hasGameState + ")");
                return new NtrContextAdapter("girlfriend", s.CharacterName);
            }

            // 其余 7 游戏走统一注册表（存档级适配器）
            IContextAdapter a = AdapterRegistry.Create(key, s.AdapterDataPath);
            if (a != null)
            {
                Plugin.Log?.LogInfo("[adapter] " + a.GetType().Name + " (key=" + key + ")");
                return a;
            }

            Plugin.Log?.LogWarning("[adapter] 未知 key=" + key + "，回退 demo");
            return new DemoContextAdapter(s.CharacterName, s.PlayerName, s.Scene);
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

        private void SaveMemory()
        {
            if (string.IsNullOrEmpty(_memoryPath) || _memory == null) return;
            try { _memory.Save(_memoryPath); }
            catch (Exception ex) { Plugin.Log?.LogWarning("[memory] save failed: " + ex.Message); }
        }

        private void OnApplicationQuit()
        {
            SaveMemory();
        }

        private void Update()
        {
            if (_hotkeyUnsupported) return;
            PluginSettings s = Plugin.Settings;
            if (s == null) return;
            try
            {
                if (Input.GetKeyDown(s.ToggleKey))
                    _visible = !_visible;
            }
            catch (Exception ex)
            {
                // 游戏只启用了新 Input System 时，legacy Input 会抛异常 → 关掉热键，不影响聊天
                _hotkeyUnsupported = true;
                Plugin.Log?.LogWarning("[ui] 热键不可用（可能游戏仅启用了新 Input System），已停用热键: " + ex.Message);
            }
        }

        private const int MaxLogLines = 200;

        private void AddLog(string line)
        {
            _log.Add(line);
            while (_log.Count > MaxLogLines) _log.RemoveAt(0);
            _scroll.y = float.MaxValue; // 新消息置底
        }

        private void EnsureStyles()
        {
            if (_bg == null)
            {
                _bg = new Texture2D(1, 1);
                _bg.SetPixel(0, 0, new Color(0.07f, 0.07f, 0.09f, 0.93f));
                _bg.Apply();
            }
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 15 };
                _labelStyle.normal.textColor = new Color(0.94f, 0.94f, 0.94f);
            }
        }

        private void OnGUI()
        {
            if (!_loggedGui)
            {
                _loggedGui = true;
                Plugin.Log?.LogInfo("[ui] OnGUI alive, screen=" + Screen.width + "x" + Screen.height);
            }
            if (!_visible) return;
            _rect = GUI.Window(0x41474348, _rect, DrawWindow, "AIGameChat");
        }

        private void DrawWindow(int id)
        {
            EnsureStyles();
            // 自绘背景（游戏默认 GUI 皮肤可能没有可用的窗口底图，导致窗口透明）
            GUI.DrawTexture(new Rect(0f, 0f, _rect.width, _rect.height), _bg);

            GUILayout.BeginVertical();
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < _log.Count; i++)
                GUILayout.Label(_log[i], _labelStyle);
            if (!string.IsNullOrEmpty(_streaming))
                GUILayout.Label(_streaming, _labelStyle);
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            _input = GUILayout.TextField(_input, GUILayout.ExpandWidth(true));
            GUI.enabled = !_busy;
            if (GUILayout.Button("发送", GUILayout.Width(60f)))
                Send();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private async void Send()
        {
            string text = (_input ?? "").Trim();
            if (text.Length == 0 || _busy) return;
            _input = "";
            AddLog("你：" + text);
            _busy = true;
            _streaming = "";

            // 便于排查：把这次"看到的上下文"打一行日志
            try
            {
                if (_adapter != null)
                {
                    GameContext c = _adapter.ReadState();
                    string otherInfo = "";
                    if (c.Others != null && c.Others.Count > 0)
                    {
                        OtherCharacter o = c.Others[0];
                        otherInfo = " | other:" + o.Name + "=" + o.State;
                    }
                    Plugin.Log?.LogInfo("[ctx] " + c.CharacterName + " | " + c.PlayerName + " | " + c.Scene + " | " + c.Location
                        + " | " + c.GameTime + " | tier=" + c.RelationshipTier + " | " + c.Outfit + " | " + c.CurrentActivity
                        + " | others=" + (c.Others != null ? c.Others.Count : 0) + otherInfo);
                }
            }
            catch (Exception ex) { Plugin.Log?.LogWarning("[ctx] log failed: " + ex.Message); }

            try
            {
                ChatOutput output = await _agent.SendAsync(text, chunk =>
                {
                    // onChunk 在线程池线程回调 → 切回主线程
                    MainThreadDispatcher.Enqueue(() => { _streaming = chunk; });
                });

                MainThreadDispatcher.Enqueue(() =>
                {
                    _busy = false;
                    if (output != null && !string.IsNullOrEmpty(output.Text))
                    {
                        AddLog("角色：" + output.Text);
                        Plugin.Log?.LogInfo("[chat] reply: " + output.Text);
                    }
                    else
                    {
                        AddLog("（没有收到回复）");
                        Plugin.Log?.LogWarning("[chat] empty reply");
                    }
                    SaveMemory();
                    _streaming = "";
                });
            }
            catch (Exception ex)
            {
                MainThreadDispatcher.Enqueue(() =>
                {
                    _busy = false;
                    AddLog("[错误] " + ex.Message);
                    Plugin.Log?.LogError("[chat] send failed: " + ex);
                    _streaming = "";
                });
            }
        }
    }
}
