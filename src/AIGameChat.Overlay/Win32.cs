using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace AIGameChat.Overlay
{
    /// <summary>Win32 互操作（分层窗口 / 窗口枚举 / 前景窗口）。</summary>
    internal static class Win32
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x20;
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int WS_EX_LAYERED = 0x80000;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int ULW_ALPHA = 2;
        public const int AC_SRC_OVER = 0;
        public const int AC_SRC_ALPHA = 1;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] public static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] public static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr hObject);

        public static string GetTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return "";
            var sb = new StringBuilder(len + 2);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>找标题包含 hint 的可见顶层窗口（取面积最大的那个），找不到返回 IntPtr.Zero。</summary>
        public static IntPtr FindWindowByTitle(string hint, IntPtr excludeHwnd)
        {
            if (string.IsNullOrEmpty(hint)) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            EnumWindows((h, l) =>
            {
                if (h == excludeHwnd || !IsWindowVisible(h) || IsIconic(h)) return true;
                string title = GetTitle(h);
                if (title.Length == 0 || title.IndexOf(hint, StringComparison.OrdinalIgnoreCase) < 0) return true;
                RECT r;
                if (!GetWindowRect(h, out r)) return true;
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea) { bestArea = area; best = h; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        /// <summary>
        /// 找 pid 及其所有后代进程（启动器 bootstrap 再拉起真正的游戏 exe 的情况）的可见顶层窗口，
        /// 取面积最大的带标题窗口；找不到返回 IntPtr.Zero。
        /// </summary>
        public static IntPtr FindWindowByPidTree(int rootPid)
        {
            if (rootPid <= 0) return IntPtr.Zero;
            var pids = new HashSet<uint>();
            try
            {
                pids.Add((uint)rootPid);
                var pairs = new List<KeyValuePair<uint, uint>>();
                IntPtr snap = CreateToolhelp32Snapshot(0x00000002, 0); // TH32CS_SNAPPROCESS
                if (snap != IntPtr.Zero && snap != new IntPtr(-1))
                {
                    var pe = new PROCESSENTRY32();
                    pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                    if (Process32FirstW(snap, ref pe))
                    {
                        do { pairs.Add(new KeyValuePair<uint, uint>(pe.th32ProcessID, pe.th32ParentProcessID)); }
                        while (Process32NextW(snap, ref pe));
                    }
                    CloseHandle(snap);
                }
                bool added = true;
                while (added)
                {
                    added = false;
                    for (int i = 0; i < pairs.Count; i++)
                    {
                        if (!pids.Contains(pairs[i].Key) && pids.Contains(pairs[i].Value))
                        {
                            pids.Add(pairs[i].Key);
                            added = true;
                        }
                    }
                }
            }
            catch { }

            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                uint wp;
                GetWindowThreadProcessId(h, out wp);
                if (!pids.Contains(wp)) return true;
                if (GetTitle(h).Length == 0) return true;
                RECT r;
                if (!GetWindowRect(h, out r)) return true;
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea) { bestArea = area; best = h; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        /// <summary>找指定进程的可见顶层窗口（取面积最大的带标题窗口），找不到返回 IntPtr.Zero。</summary>
        public static IntPtr FindWindowByPid(int pid)
        {
            if (pid <= 0) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                uint wp;
                GetWindowThreadProcessId(h, out wp);
                if (wp != (uint)pid) return true;
                string title = GetTitle(h);
                if (title.Length == 0) return true;
                RECT r;
                if (!GetWindowRect(h, out r)) return true;
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea) { bestArea = area; best = h; }
                return true;
            }, IntPtr.Zero);
            return best;
        }
    }

    /// <summary>
    /// 分层窗口基类：用 UpdateLayeredWindow 做逐像素透明（文字抗锯齿干净、可半透明底）。
    /// clickThrough=true 时整窗鼠标穿透（不挡游戏点击）；false 时可接收鼠标（如 hint）。
    /// </summary>
    public class LayeredForm : Form
    {
        private readonly bool _clickThrough;
        protected int LayerX, LayerY, LayerW, LayerH;

        protected LayeredForm(bool clickThrough)
        {
            _clickThrough = clickThrough;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            DoubleBuffered = true;
            Location = new Point(-4000, -4000);
            Size = new Size(10, 10);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
                if (_clickThrough) cp.ExStyle |= Win32.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        /// <summary>把位图贴到屏幕 (x,y)，窗口尺寸=位图尺寸。必须在 Handle 创建后调用。</summary>
        protected void PaintLayered(Bitmap bmp, int x, int y)
        {
            if (bmp == null || !IsHandleCreated) return;
            LayerX = x; LayerY = y; LayerW = bmp.Width; LayerH = bmp.Height;

            // 无边框 + NOACTIVATE 的分层窗在 WinForms 里 TopMost 不一定生效：每次绘制前强制置顶一次
            Win32.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200); // NOSIZE|NOMOVE|NOACTIVATE|NOWNERZORDER

            IntPtr screenDc = Win32.GetDC(IntPtr.Zero);
            IntPtr memDc = Win32.CreateCompatibleDC(screenDc);
            IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Win32.SelectObject(memDc, hBmp);

            var size = new Win32.SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new Win32.POINT { x = 0, y = 0 };
            var dst = new Win32.POINT { x = x, y = y };
            var blend = new Win32.BLENDFUNCTION
            {
                BlendOp = Win32.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = Win32.AC_SRC_ALPHA
            };
            Win32.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Win32.ULW_ALPHA);

            Win32.SelectObject(memDc, old);
            Win32.DeleteObject(hBmp);
            Win32.DeleteDC(memDc);
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}
