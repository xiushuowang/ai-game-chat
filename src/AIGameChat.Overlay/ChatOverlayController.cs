using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIGameChat.Adapters;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 覆盖层控制器（UI 状态机）：
    ///   Idle（出 hint）→ InputOpen（回车/点 hint）→ Waiting（「……」/流式）→ Speaking（字幕分页）→ Idle。
    /// 负责：读设置、建 Agent、呼出键钩子、主动说话、字幕/输入/设置窗的调度。
    /// 内核（ChatAgent/记忆/解析）一行不改，全部复用。
    /// </summary>
    public sealed class ChatOverlayController : IDisposable
    {
        private const string DefaultTemplate =
            "你是{character_name}，正在和{player_name}相处。\n" +
            "【场景】{scene}（{location}），{game_time}\n" +
            "【你此刻】{current_activity}；穿着：{outfit}；心情：{mood}\n" +
            "【{player_name}的状态】{player_context}\n" +
            "【关系】{relationship}\n" +
            "【身边的人】{others}\n" +
            "【你记得的事】{facts}\n" +
            "【其它】{extra}\n" +
            "请始终以角色身份、用{language}自然回答，不要提到你是 AI 或系统。";

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        private enum UiState { Idle, InputOpen, Waiting, Speaking, Picking }

        private readonly string _settingsPath;
        private string _adapterKey;
        private readonly string _adapterPath;
        private readonly string _windowHint;
        private readonly bool _demo;
        private readonly string _memoryPathOverride;
        private readonly Action _onGameExited;
        private readonly Action _onExitRequested;
        private readonly int _launchPid;

        private ChatUiSettings _settings = new ChatUiSettings();
        private IContextAdapter _adapter;
        private OverlayGameHost _host;

        private SubtitleForm _subtitle;
        private HintForm _hint;
        private InputForm _input;
        private SettingsForm _settingsForm;
        private SettingsIconForm _settingsIcon;
        private NpcPickerForm _npcPicker;
        private NpcRef _selectedNpc;
        private GlobalKeyboardHook _hook;
        private System.Windows.Forms.Timer _tick;
        private readonly Control _sync = new Control();

        private ChatAgent _agent;
        private JsonMemoryStore _memory;
        private string _memoryPath;

        private UiState _state = UiState.Idle;
        private DateTime _lastActivity = DateTime.Now;
        private int _hotkeyVk = 0x0D;
        private Color _accent = Color.FromArgb(235, 235, 235);
        private bool _disposed;
        private bool _seenGame;
        private DateTime _gameExitSince = DateTime.MinValue;

        /// <param name="settingsPath">该游戏的 AI 配置路径（启动器模式：data/&lt;id&gt;/config.json；空 = 旧版 overlay.config.json）。</param>
        /// <param name="memoryPath">该游戏的记忆路径（启动器模式：data/&lt;id&gt;/memory.json；空 = 旧版 memory/&lt;key&gt;.json）。</param>
        /// <param name="onGameExited">游戏退出后的回调（启动器模式：回到启动器而不是退出整个应用）。</param>
        /// <param name="onExitRequested">用户主动退出时的回调（启动器模式：关闭启动器并退出应用）。</param>
        /// <param name="launchPid">启动器拉起的游戏进程 PID（按 PID 找窗口/判断存活更准）。</param>
        public ChatOverlayController(string adapterKey, string adapterPath, string windowHint, bool demo,
            string settingsPath = null, string memoryPath = null,
            Action onGameExited = null, Action onExitRequested = null, int launchPid = 0)
        {
            _adapterKey = adapterKey ?? "";
            _adapterPath = adapterPath ?? "";
            _windowHint = windowHint;
            _demo = demo;
            _settingsPath = string.IsNullOrEmpty(settingsPath)
                ? Path.Combine(AppContext.BaseDirectory, "overlay.config.json")
                : settingsPath;
            _memoryPathOverride = memoryPath;
            _onGameExited = onGameExited;
            _onExitRequested = onExitRequested;
            _launchPid = launchPid;
        }

        // ================= 生命周期 =================

        public void Start()
        {
            var _ = _sync.Handle; // 提前创建句柄，供后台线程/钩子回调做 UI 封送
            LoadSettings();

            if (_demo || string.IsNullOrEmpty(_adapterKey))
            {
                _adapter = new DemoAdapter();
                if (string.IsNullOrEmpty(_adapterKey)) _adapterKey = "demo";
            }
            else
            {
                _adapter = AdapterRegistry.Create(_adapterKey, _adapterPath) ?? new DemoAdapter();
            }
            _host = new OverlayGameHost(_adapter, _adapterKey, _windowHint, _launchPid);

            _subtitle = new SubtitleForm();
            _subtitle.Finished += OnSubtitleFinished;

            _hint = new HintForm();
            _hint.Clicked += InvokeChat;
            _hint.SettingsRequested += OpenSettings;
            _hint.ExitRequested += ExitApp;

            _input = new InputForm();

            _settingsIcon = new SettingsIconForm();
            _settingsIcon.SettingsRequested += OpenSettings;
            _settingsIcon.SwitchTargetRequested += ShowNpcSwitch;
            _settingsIcon.ExitRequested += ExitApp;

            _npcPicker = new NpcPickerForm();
            _npcPicker.Picked += OnNpcPicked;
            _npcPicker.Cancelled += OnNpcPickCancelled;

            _hook = new GlobalKeyboardHook();
            _hook.OnKeyDown = OnGlobalKeyDown;
            // 消息循环起来之后再装钩子（线程无消息队列时装 LL 钩子收不到回调）
            _sync.BeginInvoke(new Action(() =>
            {
                bool ok = _hook != null && _hook.Install();
            }));

            _tick = new System.Windows.Forms.Timer { Interval = 200 };
            _tick.Tick += (s, e) => OnTick();
            _tick.Start();

            ApplySettings();
            _lastActivity = DateTime.Now;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _tick?.Stop(); _tick?.Dispose(); } catch { }
            try { _hook?.Dispose(); } catch { }
            try { _agent?.Cancel(); } catch { }
            try { _subtitle?.Close(); } catch { }
            try { _hint?.Close(); } catch { }
            try { _input?.Close(); } catch { }
            try { _settingsIcon?.Close(); } catch { }
            try { _npcPicker?.Close(); } catch { }
            try { _settingsForm?.Close(); } catch { }
            SaveMemory();
        }

        private void ExitApp()
        {
            Dispose();
            if (_onExitRequested != null)
            {
                try { _onExitRequested(); } catch { }
            }
            else
            {
                Application.Exit();
            }
        }

        /// <summary>本局结束：游戏进程退出 → 释放覆盖层资源；启动器模式回到启动器，命令行动模式退出应用。</summary>
        private void EndSession()
        {
            Dispose();
            if (_onGameExited != null)
            {
                try { _onGameExited(); } catch { }
            }
            else
            {
                Application.Exit();
            }
        }

        // ================= 设置 =================

        private void LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    ChatUiSettings loaded = JsonSerializer.Deserialize<ChatUiSettings>(File.ReadAllText(_settingsPath), JsonOpts);
                    if (loaded != null) _settings = loaded;
                }
            }
            catch { /* 配置损坏就用默认 */ }
            _settings.Normalize();
        }

        private void SaveSettings()
        {
            try { File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_settings, JsonOpts)); }
            catch { /* 写不了就算了，不影响对话 */ }
        }

        private void ApplySettings()
        {
            _accent = ParseAccent(_settings.ThemeColor);
            _subtitle.SetAccent(TargetColor());
            _hint.SetAccent(_accent);
            _settingsIcon.SetAccent(_accent);
            _npcPicker.SetAccent(_accent);
            int vk;
            _hotkeyVk = KeyNames.TryParse(_settings.Hotkey, out vk) ? vk : 0x78; // 默认 F9
            RebuildAgent();
        }

        private static Color ParseAccent(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return Color.FromArgb(235, 235, 235);
            try
            {
                if (hex.StartsWith("#") && hex.Length == 7)
                    return Color.FromArgb(Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16), Convert.ToInt32(hex.Substring(5, 2), 16));
            }
            catch { }
            return Color.FromArgb(235, 235, 235);
        }

        private void RebuildAgent()
        {
            _agent = null;
            _memory = null;
            if (!_settings.IsConfigured()) return;

            ProviderConfig cfg = _settings.ToProviderConfig();
            var provider = new OpenAICompatibleProvider(cfg);
            _memory = new JsonMemoryStore();
            _memoryPath = !string.IsNullOrEmpty(_memoryPathOverride)
                ? _memoryPathOverride
                : Path.Combine(AppContext.BaseDirectory, "memory", _adapterKey + ".json");
            try { _memory.Load(_memoryPath); } catch { }

            _agent = new ChatAgent(provider, new TemplateComposer(DefaultTemplate), _memory, new SafetyParser(),
                new TargetedContextAdapter(_adapter, () => _selectedNpc));
            _agent.Configure(_settings.Temperature, _settings.ResolveConfiguredMaxTokens(), _settings.TimeoutSeconds);
            _agent.FactExtractor = new LlmFactExtractor(provider);
        }

        /// <summary>把「当前选中的目标 NPC」叠加到适配器读到的上下文上（记忆按 CharacterId 分档）。</summary>
        private sealed class TargetedContextAdapter : IContextAdapter
        {
            private readonly IContextAdapter _inner;
            private readonly Func<NpcRef> _target;

            public TargetedContextAdapter(IContextAdapter inner, Func<NpcRef> target)
            {
                _inner = inner;
                _target = target;
            }

            public GameContext ReadState()
            {
                NpcRef t = _target != null ? _target() : null;
                GameContext c = null;
                ITargetAwareAdapter aware = _inner as ITargetAwareAdapter;
                if (aware != null && t != null && !string.IsNullOrEmpty(t.Id))
                    c = aware.ReadStateFor(t.Id);   // 多角色适配器按目标重读（好感/位置跟着换人）
                if (c == null) c = _inner.ReadState();
                if (c != null && t != null)
                {
                    if (!string.IsNullOrEmpty(t.Id)) c.CharacterId = t.Id;
                    if (!string.IsNullOrEmpty(t.Name)) c.CharacterName = t.Name;
                    if (!string.IsNullOrEmpty(t.Color)) c.CharacterColor = t.Color;
                }
                return c;
            }
        }

        private void SaveMemory()
        {
            if (_memory == null || string.IsNullOrEmpty(_memoryPath)) return;
            try { _memory.Save(_memoryPath); } catch { }
        }

        // ================= 定时器（hint / 主动说话） =================

        private void OnTick()
        {
            if (_disposed) return;

            // 生命周期跟随游戏：附着过游戏后，一旦游戏进程退出，覆盖层跟着退出（不留后台进程和钩子）
            if (!_demo)
            {
                if (_host.IsGameRunning())
                {
                    _seenGame = true;
                    _gameExitSince = DateTime.MinValue;
                }
                else if (_seenGame)
                {
                    if (_gameExitSince == DateTime.MinValue) _gameExitSince = DateTime.Now;
                    else if ((DateTime.Now - _gameExitSince).TotalSeconds >= 1.5)
                    {
                        EndSession();
                        return;
                    }
                }
            }

            ScreenRect anchor = default;
            bool hasAnchor = _host.TryGetAnchor(out anchor);
            if (hasAnchor)
            {
                _subtitle.SetAnchor(anchor);
                _hint.SetAnchor(anchor);
                _settingsIcon.SetAnchor(anchor);
                _npcPicker.SetAnchor(anchor);
            }

            // 目标 NPC 跟随适配器列表：选中的目标不在列表里了（换场景/换 NPC）就清空重选
            List<NpcRef> npcs = AvailableNpcs();
            if (_selectedNpc != null && npcs.Count > 0 && !ContainsNpc(npcs, _selectedNpc.Id)) _selectedNpc = null;
            if (_selectedNpc == null)
            {
                NpcRef auto = _host.CurrentTarget;
                if (auto != null && auto.CanAiChat) _selectedNpc = auto;
            }

            bool settingsOpen = _settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible;
            bool waitingForGame = !_demo && !_seenGame; // 启动后还没找到游戏窗口：显示等待提示，可右键退出
            bool gameActive = (_host.IsForeground() && _host.IsChatAvailable()) || waitingForGame;

            // 游戏失焦/最小化：收起选择条、输入框、字幕（覆盖层不浮在其他程序上面）
            if (!waitingForGame && !_host.IsForeground())
            {
                if (_state == UiState.Picking)
                {
                    _npcPicker.Hide();
                    _state = UiState.Idle;
                }
                else if (_state == UiState.InputOpen)
                {
                    _input.CloseInput();
                    _state = UiState.Idle;
                }
                else if (_state == UiState.Speaking)
                {
                    _subtitle.HideNow();
                    _state = UiState.Idle;
                }
            }

            // 边角小图标（AI 设置入口）：常驻，即使 AI 关闭也能点进去设置
            _settingsIcon.SetHasNpcChoice(npcs.Count > 1);
            _settingsIcon.SetVisible(!settingsOpen && _state == UiState.Idle && gameActive);

            // hint：只在 AI 启用时出现（默认关）
            bool showHint = _settings.Enabled && _settings.ShowHint && _state == UiState.Idle
                && gameActive && !settingsOpen;
            // 呼出键与游戏占用键冲突时：不吃键（不干扰游戏操作），只保留「点 hint」的鼠标呼出
            bool hotkeyConflict = IsHotkeyConflicted();
            string text = waitingForGame
                ? "未找到游戏窗口 · 等待游戏启动（右键退出）"
                : (_settings.IsConfigured()
                    ? (hotkeyConflict ? "点这里，和" + TargetName() + "说话" : "按 " + _settings.Hotkey + " 或点这里，和" + TargetName() + "说话")
                    : "AI 还没配置 · 点这里去设置");
            _hint.SetText(text);
            _hint.SetVisible(showHint);

            // 主动说话
            if (_settings.Enabled && _settings.ProactiveEnabled && _state == UiState.Idle && _agent != null && !_agent.IsBusy
                && _settings.IsConfigured() && _host.IsForeground() && _host.IsChatAvailable() && !settingsOpen
                && (DateTime.Now - _lastActivity).TotalSeconds >= _settings.ProactiveIdleSeconds)
            {
                SendProactive();
            }
        }

        // ================= 目标 NPC（多角色） =================

        private List<NpcRef> AvailableNpcs()
        {
            var result = new List<NpcRef>();
            IReadOnlyList<NpcRef> list = _host.GetAvailableNpcs();
            if (list == null) return result;
            for (int i = 0; i < list.Count; i++)
            {
                NpcRef n = list[i];
                if (n != null && n.CanAiChat) result.Add(n);
            }
            return result;
        }

        private static bool ContainsNpc(List<NpcRef> list, string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].Id == id) return true;
            return false;
        }

        private void SelectNpc(NpcRef npc)
        {
            _selectedNpc = npc;
            UpdateSubtitleAccent();
        }

        private string TargetName()
        {
            if (_selectedNpc != null && !string.IsNullOrEmpty(_selectedNpc.Name)) return _selectedNpc.Name;
            return _host.CharacterName;
        }

        private Color TargetColor()
        {
            Color theme = ParseAccent(_settings.ThemeColor);
            Color? c = null;
            if (_selectedNpc != null) c = ParseColorOrNull(_selectedNpc.Color);
            if (c == null)
            {
                GameContext ctx = _host.ReadContext();
                if (ctx != null) c = ParseColorOrNull(ctx.CharacterColor);
            }
            return c ?? theme;
        }

        private void UpdateSubtitleAccent()
        {
            _subtitle.SetAccent(TargetColor());
        }

        private GameContext TargetContext()
        {
            GameContext c = _host.ReadContext();
            if (c != null && _selectedNpc != null)
            {
                if (!string.IsNullOrEmpty(_selectedNpc.Id)) c.CharacterId = _selectedNpc.Id;
                if (!string.IsNullOrEmpty(_selectedNpc.Name)) c.CharacterName = _selectedNpc.Name;
            }
            return c;
        }

        private static Color? ParseColorOrNull(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 7 || !hex.StartsWith("#")) return null;
            try
            {
                return Color.FromArgb(
                    Convert.ToInt32(hex.Substring(1, 2), 16),
                    Convert.ToInt32(hex.Substring(3, 2), 16),
                    Convert.ToInt32(hex.Substring(5, 2), 16));
            }
            catch { return null; }
        }

        private void ShowNpcPicker(List<NpcRef> npcs)
        {
            if (npcs == null || npcs.Count == 0) return;
            _state = UiState.Picking;
            _hint.SetVisible(false);
            _settingsIcon.SetVisible(false);
            ScreenRect anchor = default;
            _host.TryGetAnchor(out anchor);
            _npcPicker.ShowPicker(npcs, anchor);
        }

        private void OnNpcPicked(NpcRef npc)
        {
            if (_disposed) return;
            SelectNpc(npc);
            if (_state == UiState.Picking) _state = UiState.Idle;
            InvokeChat();
        }

        private void OnNpcPickCancelled()
        {
            if (_disposed) return;
            if (_state == UiState.Picking) _state = UiState.Idle;
        }

        private void ShowNpcSwitch()
        {
            if (_disposed) return;
            List<NpcRef> npcs = AvailableNpcs();
            if (npcs.Count <= 1) return;
            if (_state != UiState.Idle) return;
            ShowNpcPicker(npcs);
        }

        // ================= 呼出 / 输入 =================

        /// <summary>当前呼出键是否与游戏占用键冲突（冲突时不吃键、不显示按键提示，改用鼠标点 hint）。</summary>
        private bool IsHotkeyConflicted()
        {
            if (_host == null || _host.OccupiedKeys == null) return false;
            for (int i = 0; i < _host.OccupiedKeys.Count; i++)
            {
                if (string.Equals(_host.OccupiedKeys[i], _settings.Hotkey, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private bool OnGlobalKeyDown(int vk)
        {
            if (_disposed) return false;

            if (_state == UiState.Waiting && vk == 0x1B)
            {
                SafeUi(CancelWaiting);
                return true;
            }

            if (_state == UiState.Picking && vk == 0x1B)
            {
                SafeUi(() => { _npcPicker.Hide(); if (_state == UiState.Picking) _state = UiState.Idle; });
                return true;
            }

            if (vk != _hotkeyVk) return false;
            if (_state != UiState.Idle) return false;
            if (!_settings.Enabled) return false;
            if (IsHotkeyConflicted()) return false; // 与游戏占用键冲突：不吃键，让游戏正常响应，改用鼠标点 hint
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible) return false;
            if (!_host.IsForeground() || !_host.IsChatAvailable() || _host.IsGameTypingNow()) return false;

            SafeUi(InvokeChat);
            return true; // 吃掉按键，游戏不会同时响应
        }

        private void InvokeChat()
        {
            if (_disposed || _state != UiState.Idle) return;
            if (!_settings.Enabled) return;
            if (!_host.IsForeground()) return; // 游戏不在前台不弹输入框

            _hint.SetVisible(false);
            if (!_settings.IsConfigured())
            {
                OpenSettings();
                return;
            }
            if (_agent == null) RebuildAgent();
            if (_agent == null) { OpenSettings(); return; }

            // 多角色：还没定目标 → 先弹选择条，选完再开输入框
            List<NpcRef> npcs = AvailableNpcs();
            if (_selectedNpc == null)
            {
                if (npcs.Count > 1) { ShowNpcPicker(npcs); return; }
                if (npcs.Count == 1) SelectNpc(npcs[0]);
            }

            _state = UiState.InputOpen;
            ScreenRect anchor = default;
            _host.TryGetAnchor(out anchor);
            _input.Open(TargetName(), true, false, anchor,
                text => { _state = UiState.Idle; SendText(text); },
                () => { if (_state == UiState.InputOpen) _state = UiState.Idle; },
                OpenSettings);
        }

        private async void SendText(string text)
        {
            if (_disposed || _agent == null) return;
            _state = UiState.Waiting;
            _lastActivity = DateTime.Now;
            string name = TargetName();
            _subtitle.ShowPending(name);

            try
            {
                ChatOutput output = await _agent.SendAsync(text, chunk =>
                {
                    if (!_settings.StreamEnabled) return;
                    string clean = chunk ?? "";
                    if (clean.Length == 0) return;
                    SafeUi(() => { if (_state == UiState.Waiting) _subtitle.ShowStreaming(name, clean); });
                }).ConfigureAwait(false);

                SafeUi(() => FinishOutput(output, name));
            }
            catch (Exception ex)
            {
                SafeUi(() =>
                {
                    if (_state != UiState.Waiting) return;
                    _subtitle.ShowError(name, "出错：" + ex.Message);
                    _state = UiState.Speaking;
                });
            }
        }

        private async void SendProactive()
        {
            if (_disposed || _agent == null || _state != UiState.Idle) return;
            _state = UiState.Waiting;
            _lastActivity = DateTime.Now;
            string name = TargetName();
            _subtitle.ShowPending(name);

            try
            {
                ChatOutput output = await _agent.SendProactiveAsync(null, chunk =>
                {
                    if (!_settings.StreamEnabled) return;
                    string clean = chunk ?? "";
                    if (clean.Length == 0) return;
                    SafeUi(() => { if (_state == UiState.Waiting) _subtitle.ShowStreaming(name, clean); });
                }).ConfigureAwait(false);

                SafeUi(() => FinishOutput(output, name));
            }
            catch (Exception ex)
            {
                SafeUi(() =>
                {
                    if (_state != UiState.Waiting) return;
                    _subtitle.ShowError(name, "出错：" + ex.Message);
                    _state = UiState.Speaking;
                });
            }
        }

        private void FinishOutput(ChatOutput output, string name)
        {
            if (_state != UiState.Waiting) return; // 已被取消
            if (output == null || string.IsNullOrWhiteSpace(output.Text))
            {
                _subtitle.ShowError(name, "（没有收到回复）");
                _state = UiState.Speaking;
                return;
            }

            List<string> pages = ReplySegmenter.Split(output.Text);
            if (pages.Count == 0) pages.Add(output.Text.Trim());
            _subtitle.ShowPages(name, pages);
            _state = UiState.Speaking;
            SaveMemory();
        }

        private void CancelWaiting()
        {
            try { _agent?.Cancel(); } catch { }
            _subtitle.HideNow();
            _state = UiState.Idle;
            _lastActivity = DateTime.Now;
        }

        private void OnSubtitleFinished()
        {
            if (_disposed) return;
            if (_state == UiState.Speaking) _state = UiState.Idle;
            _lastActivity = DateTime.Now;
        }

        private void SafeUi(Action action)
        {
            if (_disposed || action == null) return;
            try
            {
                if (_sync.IsHandleCreated)
                {
                    if (_sync.InvokeRequired) _sync.BeginInvoke(action);
                    else action();
                }
            }
            catch { }
        }

        // ================= 设置页 =================

        public void OpenSettings()
        {
            if (_disposed) return;
            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
            {
                _settingsForm.Activate();
                return;
            }
            _settingsForm = new SettingsForm(_settings, _host, TestConnectionAsync, ResetMemory, OnSettingsSaved);
            _settingsForm.FormClosed += (s, e) => { _settingsForm = null; };
            _settingsForm.Show();
        }

        private Task<ChatTestResult> TestConnectionAsync(ChatUiSettings s)
        {
            var provider = new OpenAICompatibleProvider(s.ToProviderConfig());
            return provider.TestConnectionAsync(s.ToProviderConfig(), CancellationToken.None);
        }

        private void ResetMemory()
        {
            try { _agent?.Cancel(); } catch { }
            GameContext ctx = TargetContext();
            string id = ctx != null ? (ctx.CharacterId ?? "") : "";
            if (_memory != null && !string.IsNullOrEmpty(id))
            {
                _memory.Reset(id);
                SaveMemory();
            }
        }

        private void OnSettingsSaved(ChatUiSettings s)
        {
            if (s == null) return;
            s.Normalize();
            _settings = s;
            SaveSettings();
            ApplySettings();
            _lastActivity = DateTime.Now;
        }
    }
}
