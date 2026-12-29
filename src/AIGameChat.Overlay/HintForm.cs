using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 呼出提示（hint）：贴游戏窗口底部居中的小药丸（深色玻璃 + 细边 + 主题色圆点）。
    /// 左键呼出对话；右键菜单（设置 / 退出）。不抢焦点，不挡游戏点击（窗口只有药丸大小）。
    /// </summary>
    public sealed class HintForm : LayeredForm
    {
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private Font _font;

        private string _text = "";
        private float _alpha;
        private float _target;
        private ScreenRect _anchor;
        private bool _shown;
        private bool _dirty;
        private Color _accent = Color.FromArgb(235, 235, 235);

        public event Action Clicked;
        public event Action SettingsRequested;
        public event Action ExitRequested;

        public HintForm() : base(clickThrough: false)
        {
            _timer.Tick += (s, e) => OnTick();
            _timer.Start();

            _menu.Items.Add("打开 AI 设置…", null, (s, e) => SettingsRequested?.Invoke());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("退出", null, (s, e) => ExitRequested?.Invoke());

            MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) Clicked?.Invoke();
                else if (e.Button == MouseButtons.Right) _menu.Show(Cursor.Position);
            };
        }

        public void SetAccent(Color accent)
        {
            _accent = accent;
            _dirty = true;
        }

        public void SetAnchor(ScreenRect anchor)
        {
            if (_anchor.X == anchor.X && _anchor.Y == anchor.Y && _anchor.Width == anchor.Width && _anchor.Height == anchor.Height) return;
            _anchor = anchor;
            _dirty = true; // 游戏窗口移动/缩放后要让 hint 跟着重绘
        }

        public void SetText(string text)
        {
            text = text ?? "";
            if (_text == text) return;
            _text = text;
            _dirty = true;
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

            float step = 0.033f * 6f;
            _alpha = _alpha < _target ? Math.Min(_target, _alpha + step) : Math.Max(_target, _alpha - step);

            if (_alpha > 0.01f)
            {
                if (!_shown)
                {
                    Show();
                    _shown = true;
                }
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
            if (_font == null) _font = Ui.Font(13f);
            float s = Ui.S;

            string text = string.IsNullOrEmpty(_text) ? " " : _text;
            SizeF ts;
            using (var probe = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(probe))
                ts = g.MeasureString(text, _font);

            int dot = (int)(7 * s);
            int padL = (int)(16 * s), padR = (int)(18 * s), gap = (int)(10 * s);
            int width = padL + dot + gap + (int)Math.Ceiling(ts.Width) + padR;
            int height = (int)(38 * s);

            ScreenRect a = _anchor;
            if (a.IsEmpty) a = new ScreenRect(0, 0, Screen.PrimaryScreen.WorkingArea.Width, Screen.PrimaryScreen.WorkingArea.Height);
            int x = a.X + (a.Width - width) / 2;
            int y = a.Bottom - height - (int)(86 * s);
            Rectangle wa = Screen.FromPoint(new Point(a.X + a.Width / 2, a.Y + a.Height / 2)).WorkingArea;
            if (x < wa.Left) x = wa.Left;
            if (x + width > wa.Right) x = wa.Right - width;
            if (y < wa.Top) y = wa.Top;

            using (var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                int A(float mul) => Math.Max(0, Math.Min(255, (int)(255 * alpha * mul)));

                var r = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);
                Ui.FillRound(g, r, height / 2f, Color.FromArgb(A(0.80f), 14, 16, 22));
                Ui.DrawRound(g, r, height / 2f, Color.FromArgb(A(0.30f), 255, 255, 255), 1f);

                // 主题色小圆点
                using (var dotBrush = new SolidBrush(Color.FromArgb(A(0.95f), _accent)))
                    g.FillEllipse(dotBrush, padL, (height - dot) / 2f, dot, dot);

                using (var brush = new SolidBrush(Color.FromArgb(A(1f), 238, 241, 248)))
                    g.DrawString(text, _font, brush, padL + dot + gap, (height - ts.Height) / 2f - 1);

                PaintLayered(bmp, x, y);
            }
        }
    }
}
