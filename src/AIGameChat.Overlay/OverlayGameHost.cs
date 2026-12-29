using System;
using System.Collections.Generic;
using System.Diagnostics;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 覆盖层版的薄适配层实现：包住已有的 IContextAdapter，补上「游戏窗口矩形 / 前台判断 / 占用键」。
    /// 别的引擎做适配时照这个抄即可（大多数方法都有默认实现）。
    /// </summary>
    public sealed class OverlayGameHost : IGameHost
    {
        private static readonly string[] WolfOccupied = { "Enter", "Z", "X", "Space" };
        private static readonly string[] None = new string[0];
        private static readonly NpcRef[] EmptyNpcs = new NpcRef[0];
        private static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;

        private readonly IContextAdapter _adapter;
        private readonly string _adapterKey;
        private readonly string _windowHint;
        private readonly int _launchPid;
        private readonly bool _alwaysForeground;

        private IntPtr _window = IntPtr.Zero;
        private ScreenRect _anchor;
        private GameContext _cached;
        private DateTime _cachedAt = DateTime.MinValue;
        private DateTime _windowCheckedAt = DateTime.MinValue;

        // 生命周期绑定：记住游戏窗口所属的进程，进程退出即认为游戏已关闭
        private uint _gamePid;
        private Process _gameProc;
        private bool _everSeen;

        public OverlayGameHost(IContextAdapter adapter, string adapterKey, string windowHint = null, int launchPid = 0)
        {
            _adapter = adapter;
            _adapterKey = adapterKey ?? "";
            _windowHint = windowHint;
            _launchPid = launchPid;
            _alwaysForeground = string.Equals(_adapterKey, "demo", StringComparison.OrdinalIgnoreCase);
        }

        public string CharacterName
        {
            get
            {
                GameContext c = Context;
                return c != null && !string.IsNullOrEmpty(c.CharacterName) ? c.CharacterName : "她";
            }
        }

        public GameContext Context
        {
            get
            {
                if (_adapter == null) return null;
                if (_cached != null && (DateTime.UtcNow - _cachedAt).TotalSeconds < 1.5) return _cached;
                try
                {
                    _cached = _adapter.ReadState();
                    _cachedAt = DateTime.UtcNow;
                }
                catch { /* 读状态失败沿用旧值 */ }
                return _cached;
            }
        }

        public bool TryGetAnchor(out ScreenRect anchor)
        {
            RefreshWindow();
            anchor = _anchor;
            return !anchor.IsEmpty;
        }

        public bool IsChatAvailable()
        {
            return true;
        }

        public IReadOnlyList<string> OccupiedKeys
        {
            get
            {
                if (string.Equals(_adapterKey, "wolf", StringComparison.OrdinalIgnoreCase)) return WolfOccupied;
                return None;
            }
        }

        public bool IsGameTypingNow()
        {
            return false;
        }

        public bool IsForeground()
        {
            if (_alwaysForeground) return true;
            RefreshWindow();
            if (_window == IntPtr.Zero) return false;   // 游戏最小化/隐藏 → 不算在前台
            IntPtr fg = Win32.GetForegroundWindow();
            if (fg == _window) return true;
            if (fg == IntPtr.Zero) return false;
            // 我们自己的窗口（输入框/设置页/选择条）在前台时，也算「还在游戏里」——否则输入框一激活就会被当成游戏失焦
            uint pid;
            Win32.GetWindowThreadProcessId(fg, out pid);
            return pid != 0 && pid == OwnPid;
        }

        public GameContext ReadContext()
        {
            return Context ?? new GameContext { CharacterId = "default", CharacterName = "她", Language = "zh" };
        }

        public IReadOnlyList<NpcRef> GetAvailableNpcs()
        {
            GameContext c = Context;
            if (c != null && c.AvailableNpcs != null && c.AvailableNpcs.Count > 0)
                return c.AvailableNpcs;
            return EmptyNpcs;
        }

        public NpcRef CurrentTarget
        {
            get
            {
                IReadOnlyList<NpcRef> npcs = GetAvailableNpcs();
                if (npcs.Count == 0) return null;
                // 单 NPC 自动指定；多 NPC 交回呈现层出选择条（返回 null = 未定）
                return npcs.Count == 1 ? npcs[0] : null;
            }
        }

        /// <summary>是否已经成功附着到游戏（区分「游戏还没启动」和「游戏启动后又退出了」）。</summary>
        public bool HasSeenGame => _everSeen || _launchPid != 0;

        /// <summary>
        /// 游戏进程是否仍在运行（覆盖层据此在游戏关闭后自动退出/回到启动器）。
        /// 注意按「进程存活」判断而不是「窗口可见」：游戏最小化不算退出。
        /// demo 模式没有真实游戏进程，永远返回 true。
        /// </summary>
        public bool IsGameRunning()
        {
            if (_alwaysForeground) return true;
            RefreshWindow();
            uint pid = _gamePid != 0 ? _gamePid : (uint)_launchPid;
            if (pid == 0) return false;
            try
            {
                if (_gamePid != 0 && _gameProc != null && !_gameProc.HasExited) return true;
            }
            catch { /* 进程对象失效，下面按 PID 复查 */ }
            try
            {
                using (Process p = Process.GetProcessById((int)pid)) return !p.HasExited;
            }
            catch { return false; }
        }

        private void RefreshWindow()
        {
            if ((DateTime.UtcNow - _windowCheckedAt).TotalMilliseconds < 400) return;
            _windowCheckedAt = DateTime.UtcNow;

            if (_window != IntPtr.Zero)
            {
                Win32.RECT cur;
                if (!Win32.IsWindowVisible(_window) || Win32.IsIconic(_window) || !Win32.GetWindowRect(_window, out cur))
                    _window = IntPtr.Zero;
            }

            if (_window == IntPtr.Zero)
            {
                // 启动器启动游戏时知道 PID：先按 PID 找窗口（最准，不依赖标题）；
                // bootstrap 再拉起真正游戏 exe 的情况（如 UE 的 Xxx.exe → Xxx-Win64-Shipping.exe）按进程树找
                if (_launchPid != 0) _window = Win32.FindWindowByPid(_launchPid);
                if (_window == IntPtr.Zero && _launchPid != 0) _window = Win32.FindWindowByPidTree(_launchPid);

                // 再按标题提示找（命令行 --window 或 启动器给的标题片段）
                if (_window == IntPtr.Zero && !string.IsNullOrEmpty(_windowHint))
                    _window = Win32.FindWindowByTitle(_windowHint, IntPtr.Zero);

                // 最后退回「上下文里的场景名」当标题提示
                if (_window == IntPtr.Zero)
                {
                    GameContext c = Context;
                    string scene = c != null ? c.Scene : "";
                    string hint = !string.IsNullOrEmpty(scene) && scene.Length > 8 ? scene.Substring(0, 6) : scene;
                    if (!string.IsNullOrEmpty(hint)) _window = Win32.FindWindowByTitle(hint, IntPtr.Zero);
                }
            }

            if (_window != IntPtr.Zero)
            {
                // 记录窗口所属进程（游戏重启换了 PID 也能重新附着）
                uint pid;
                Win32.GetWindowThreadProcessId(_window, out pid);
                if (pid != 0 && pid != _gamePid)
                {
                    _gamePid = pid;
                    try { _gameProc = Process.GetProcessById((int)pid); } catch { _gameProc = null; }
                }
                if (_gamePid != 0) _everSeen = true;

                Win32.RECT r;
                if (Win32.GetWindowRect(_window, out r))
                    _anchor = new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            }
            else
            {
                _anchor = default;
            }
        }
    }

    /// <summary>演示用上下文（--demo）：不连游戏也能看字幕/输入/设置的样子。</summary>
    public sealed class DemoAdapter : IContextAdapter
    {
        public GameContext ReadState()
        {
            return new GameContext
            {
                CharacterId = "demo",
                CharacterName = "妹妹",
                PlayerName = "哥哥",
                Language = "zh",
                CharacterColor = "#ff8fab",
                AvailableNpcs = new List<NpcRef>
                {
                    new NpcRef { Id = "demo", Name = "妹妹", Color = "#ff8fab" },
                    new NpcRef { Id = "demo2", Name = "小夜", Color = "#8b8bff" }
                },
                Scene = "演示模式",
                Location = "家里",
                CurrentActivity = "就在你身边",
                Outfit = "日常穿着",
                Mood = "平静",
                GameTime = "第 1 天 18:30",
                PlayerContext = "所持金 2963 G；行动力 90/90；精力 3/3；性欲 20%",
                Relationship = "妹妹对哥哥的信赖 15（关系档位 1/4）",
                WorldBackground = "《妹相随》的演示世界。"
            };
        }
    }
}
