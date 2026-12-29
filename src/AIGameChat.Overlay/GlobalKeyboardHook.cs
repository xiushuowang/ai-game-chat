using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AIGameChat.Overlay
{
    /// <summary>键名 ↔ 虚拟键码（呼出键配置用）。</summary>
    public static class KeyNames
    {
        private static readonly Dictionary<string, int> Map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "Enter", 0x0D }, { "Tab", 0x09 }, { "Space", 0x20 }, { "Backspace", 0x08 },
            { "Insert", 0x2D }, { "Delete", 0x2E }, { "Home", 0x24 }, { "End", 0x23 },
            { "PageUp", 0x21 }, { "PageDown", 0x22 },
            { "F1", 0x70 }, { "F2", 0x71 }, { "F3", 0x72 }, { "F4", 0x73 }, { "F5", 0x74 }, { "F6", 0x75 },
            { "F7", 0x76 }, { "F8", 0x77 }, { "F9", 0x78 }, { "F10", 0x79 }, { "F11", 0x7A }, { "F12", 0x7B },
        };

        static KeyNames()
        {
            for (char c = 'A'; c <= 'Z'; c++) Map[c.ToString()] = 0x41 + (c - 'A');
            for (char c = '0'; c <= '9'; c++) Map[c.ToString()] = 0x30 + (c - '0');
        }

        public static bool TryParse(string name, out int vk)
        {
            vk = 0;
            if (string.IsNullOrEmpty(name)) return false;
            return Map.TryGetValue(name.Trim(), out vk);
        }

        public static string FromVk(int vk)
        {
            foreach (var kv in Map)
                if (kv.Value == vk) return kv.Key;
            return "Enter";
        }

        public static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0xA0 || vk == 0xA1 || vk == 0xA2 || vk == 0xA3 || vk == 0xA4 || vk == 0xA5 || vk == 0x5B || vk == 0x5C;
        }

        public static string Describe(string name)
        {
            int vk;
            if (TryParse(name, out vk)) return name;
            return "Enter";
        }
    }

    /// <summary>
    /// 低级键盘钩子（WH_KEYBOARD_LL）：全局检测呼出键，命中后吃掉按键（不透传给游戏）。
    /// 只在控制器判断「游戏前台 + 可聊 + 没在输入」时才吞，其余一律放行。
    /// </summary>
    public sealed class GlobalKeyboardHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string lpModuleName);

        private IntPtr _hook = IntPtr.Zero;
        private HookProc _proc; // 防止被 GC

        /// <summary>返回 true 表示吞掉这次按键。</summary>
        public Func<int, bool> OnKeyDown;

        public bool IsInstalled => _hook != IntPtr.Zero;

        public bool Install()
        {
            if (_hook != IntPtr.Zero) return true;
            _proc = HookCallback;
            IntPtr hMod = GetModuleHandle(null);
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, hMod, 0);
            return _hook != IntPtr.Zero;
        }

        public void Uninstall()
        {
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                {
                    int vk = Marshal.ReadInt32(lParam);
                    try
                    {
                        if (OnKeyDown != null && OnKeyDown(vk)) return (IntPtr)1;
                    }
                    catch { /* 钩子里绝不抛异常 */ }
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose() { Uninstall(); }
    }
}
