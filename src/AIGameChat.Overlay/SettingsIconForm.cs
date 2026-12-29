using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 边角小图标（全局 AI 设置入口）：贴游戏窗口右上角的圆形深色玻璃按钮，里面是三段滑杆图标。
    /// 左键 → 打开 AI 设置页；右键 → 菜单（设置 / 切换对话对象（多 NPC 时）/ 退出）。
    /// 不抢焦点、不挡游戏点击（窗口只有图标大小）。任何游戏通用，不依赖注入。
    /// </summary>
    public sealed class SettingsIconForm : LayeredForm
    {
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();

        private string _text = "打开 AI 设置…";
        private string _switchText = "切换对话对象…";
        private bool _hasNpcChoice;
        private bool _hover;
        private float _alpha;
        private float _target;
        private bool _shown;
        private bool _dirty;
        private ScreenRect _anchor;
        private Color _accent = Color.FromArgb(235, 235, 235);

        public event Action SettingsRequested;
        public event Action SwitchTargetRequested;
        public event Action ExitRequested;

        public SettingsIconForm() : base(clickThrough: false)
        {
            _timer.Tick += (s, e) => OnTick();
            _timer.Start();

            _menu.Items.Add("打开 AI 设置…", null, (s, e) => SettingsRequested?.Invoke());
            _menu.Items.Add("切换对话对象…", null, (s, e) => SwitchTargetRequested?.Invoke());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("退出", null, (s, e) => ExitRequested?.Invoke());
            _menu.Opening += (s, e) => { if (_menu.Items.Count > 1) _menu.Items[1].Visible = _hasNpcChoice; };

            MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) SettingsRequested?.Invoke();
                else if (e.Button == MouseButtons.Right) _menu.Show(Cursor.Position);
            };
            MouseEnter += (s, e) => { _hover = true; };
            MouseLeave += (s, e) => { _hover = false; };
        }

        public void SetAccent(Color accent) { _accent = accent; _dirty = true; }
        public void SetText(string text) { if (!string.IsNullOrEmpty(text)) _text = text; }
        public void SetSwitchText(string text) { if (!string.IsNullOrEmpty(text)) _switchText = text; }

        /// <summary>多角色可选时才显示「切换对话对象…」菜单项。</summary>
        public void SetHasNpcChoice(bool value)
        {
            _hasNpcChoice = value;
            _menu.Items[1].Visible = value;
        }

        public void SetAnchor(ScreenRect anchor)
        {
            if (_anchor.X == anchor.X && _anchor.Y == anchor.Y && _anchor.Width == anchor.Width && _anchor.Height == anchor.Height) return;
            _anchor = anchor;
            _dirty = true; // 游戏窗口移动/缩放后要跟着重绘
        }

        public void SetVisible(bool show)
        {
            _target = show ? 1f : 0f;
        }

        private void OnTick()
        {
            if (Math.Abs(_alpha - _target) < 0.001f)
            {
                if (_target <= 0f && _shown) { Visible = false; _shown = false; }
                else if (_dirty && _shown && _alpha > 0.01f) { Render(_alpha); _dirty = false; }
                return;
            }

            float step = 0.033f * 7f;
            _alpha = _alpha < _target ? Math.Min(_target, _alpha + step) : Math.Max(_target, _alpha - step);

            if (_alpha > 0.01f)
            {
                if (!_shown) { Show(); _shown = true; }
                if (!Visible) Visible = true;
                Render(_alpha);
                _dirty = false;
            }
            else if (_shown)
            {
                Visible = false;
                _shown = false;
            }
        }

        private void Render(float alpha)
        {
            float s = Ui.S;
            int size = (int)(38 * s);

            ScreenRect a = _anchor;
            int x, y;
            if (a.IsEmpty)
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                x = wa.Right - size - (int)(16 * s);
                y = wa.Bottom - size - (int)(16 * s);
            }
            else
            {
                Rectangle wa2 = Screen.FromPoint(new Point(a.X + a.Width / 2, a.Y + a.Height / 2)).WorkingArea;
                x = a.Right - size - (int)(10 * s);
                // 优先贴在窗口上沿外面（不挡游戏画面和标题栏按钮）；窗口贴着屏幕顶时退回窗口内、标题栏下方
                int yOut = a.Y - size - (int)(6 * s);
                y = yOut >= wa2.Top + 2 ? yOut : a.Y + (int)(42 * s);
                if (x < wa2.Left) x = wa2.Left;
                if (x + size > wa2.Right) x = wa2.Right - size;
                if (y < wa2.Top) y = wa2.Top;
            }

            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                int A(float mul) => Math.Max(0, Math.Min(255, (int)(255 * alpha * mul)));

                // 圆底（深色玻璃）
                float pad = 1.2f * s;
                float d = size - pad * 2f;
                using (var bg = new SolidBrush(Color.FromArgb(A(_hover ? 0.92f : 0.80f), 14, 16, 22)))
                    g.FillEllipse(bg, pad, pad, d, d);
                using (var pen = new Pen(Color.FromArgb(A(_hover ? 0.70f : 0.34f), 255, 255, 255), 1f))
                    g.DrawEllipse(pen, pad, pad, d, d);

                // 三段滑杆图标（设置）
                Color fg = _hover ? Color.FromArgb(A(1f), _accent) : Color.FromArgb(A(0.96f), 236, 239, 246);
                float cx = size / 2f;
                float lineW = size * 0.42f;
                float lx1 = cx - lineW / 2f, lx2 = cx + lineW / 2f;
                float[] ys = { size * 0.335f, size * 0.5f, size * 0.665f };
                float[] kx = { cx - lineW * 0.26f, cx + lineW * 0.24f, cx - lineW * 0.04f };
                float kr = Math.Max(1.6f, size * 0.062f);
                using (var linePen = new Pen(fg, Math.Max(1.4f, 1.7f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    for (int i = 0; i < 3; i++)
                        g.DrawLine(linePen, lx1, ys[i], lx2, ys[i]);
                }
                using (var knob = new SolidBrush(fg))
                {
                    for (int i = 0; i < 3; i++)
                        g.FillEllipse(knob, kx[i] - kr, ys[i] - kr, kr * 2f, kr * 2f);
                }

                PaintLayered(bmp, x, y);
            }
        }
    }
}
