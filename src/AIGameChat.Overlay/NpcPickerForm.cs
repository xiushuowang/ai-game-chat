using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 多角色「目标 NPC 选择条」：当适配器报告多个可聊 NPC 时弹出，横向一排胶囊按钮
    /// （角色色圆点 + 名字）。点谁就跟谁聊。贴游戏窗口底部居中（同 hint 位置）。
    /// </summary>
    public sealed class NpcPickerForm : LayeredForm
    {
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly List<NpcRef> _npcs = new List<NpcRef>();
        private readonly List<RectangleF> _hit = new List<RectangleF>();

        private string _title = "和谁说话？";
        private float _alpha;
        private float _target;
        private bool _shown;
        private bool _dirty = true;
        private int _hover = -1;
        private ScreenRect _anchor;
        private Color _accent = Color.FromArgb(235, 235, 235);
        private Font _font;
        private Font _titleFont;

        public event Action<NpcRef> Picked;
        public event Action Cancelled;

        public NpcPickerForm() : base(clickThrough: false)
        {
            _timer.Tick += (s, e) => OnTick();
            _timer.Start();

            MouseMove += (s, e) =>
            {
                int h = HitTest(e.Location);
                if (h != _hover) { _hover = h; _dirty = true; }
            };
            MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                int idx = HitTest(e.Location);
                if (idx >= 0 && idx < _npcs.Count)
                {
                    NpcRef npc = _npcs[idx];
                    Hide();
                    Picked?.Invoke(npc);
                }
                else
                {
                    Hide();
                    Cancelled?.Invoke();
                }
            };
            MouseLeave += (s, e) => { if (_hover != -1) { _hover = -1; _dirty = true; } };
        }

        public void SetAccent(Color accent) { _accent = accent; }

        public void SetAnchor(ScreenRect anchor)
        {
            if (_anchor.X == anchor.X && _anchor.Y == anchor.Y && _anchor.Width == anchor.Width && _anchor.Height == anchor.Height) return;
            _anchor = anchor;
            _dirty = true;
        }

        public void ShowPicker(IReadOnlyList<NpcRef> npcs, ScreenRect anchor)
        {
            if (npcs == null || npcs.Count == 0) return;
            _npcs.Clear();
            for (int i = 0; i < npcs.Count; i++) _npcs.Add(npcs[i]);
            _anchor = anchor;
            _hover = -1;
            _target = 1f;
            _shown = true;
            _dirty = true;
            if (!Visible) Show();
        }

        public new void Hide()
        {
            _target = 0f;
        }

        public bool IsOpen => _target > 0f || _shown;

        private int HitTest(Point p)
        {
            for (int i = 0; i < _hit.Count; i++)
                if (_hit[i].Contains(p)) return i;
            return -1;
        }

        private void OnTick()
        {
            if (Math.Abs(_alpha - _target) < 0.001f)
            {
                if (_target <= 0f && _shown) { Visible = false; _shown = false; }
                return;
            }

            float step = 0.033f * 8f;
            _alpha = _alpha < _target ? Math.Min(_target, _alpha + step) : Math.Max(_target, _alpha - step);

            if (_alpha > 0.01f)
            {
                if (!_shown) { Show(); _shown = true; }
                if (!Visible) Visible = true;
                Render(_alpha);
            }
            else if (_shown)
            {
                Visible = false;
                _shown = false;
            }

            if (_dirty && _alpha > 0.01f) { Render(_alpha); _dirty = false; }
        }

        private void Render(float alpha)
        {
            if (_font == null) _font = Ui.Font(14f);
            if (_titleFont == null) _titleFont = Ui.Font(11.5f);
            float s = Ui.S;

            int pad = (int)(16 * s);
            int gap = (int)(10 * s);
            int dot = (int)(8 * s);
            int btnH = (int)(36 * s);
            int innerGap = (int)(8 * s);

            var widths = new int[_npcs.Count];
            float titleW;
            using (var probe = new Bitmap(1, 1))
            using (var pg = Graphics.FromImage(probe))
            {
                titleW = pg.MeasureString(_title, _titleFont).Width;
                for (int i = 0; i < _npcs.Count; i++)
                {
                    string name = _npcs[i].Name ?? "?";
                    widths[i] = (int)Math.Ceiling(pg.MeasureString(name, _font).Width) + (int)(14 * s) * 2 + dot + innerGap;
                }
            }
            int rowW = 0;
            for (int i = 0; i < widths.Length; i++) rowW += widths[i] + (i > 0 ? gap : 0);
            int titleH = (int)Math.Ceiling(titleW > 0 ? _titleFont.GetHeight() : 0);
            int width = Math.Max((int)Math.Ceiling(titleW), rowW) + pad * 2;
            int height = pad + titleH + (int)(4 * s) + btnH + pad;

            ScreenRect a = _anchor;
            if (a.IsEmpty) a = new ScreenRect(0, 0, Screen.PrimaryScreen.WorkingArea.Width, Screen.PrimaryScreen.WorkingArea.Height);
            int x = a.X + (a.Width - width) / 2;
            int y = a.Bottom - height - (int)(86 * s);
            Rectangle wa = Screen.FromPoint(new Point(a.X + a.Width / 2, a.Y + a.Height / 2)).WorkingArea;
            if (x < wa.Left) x = wa.Left;
            if (x + width > wa.Right) x = wa.Right - width;
            if (y < wa.Top) y = wa.Top;

            _hit.Clear();
            using (var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                int A(float mul) => Math.Max(0, Math.Min(255, (int)(255 * alpha * mul)));

                // 底板
                var plate = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);
                Ui.FillRound(g, plate, (int)(16 * s), Color.FromArgb(A(0.90f), 14, 16, 22));
                Ui.DrawRound(g, plate, (int)(16 * s), Color.FromArgb(A(0.32f), 255, 255, 255), 1f);

                // 标题
                using (var titleBrush = new SolidBrush(Color.FromArgb(A(0.85f), 190, 198, 214)))
                    g.DrawString(_title, _titleFont, titleBrush, pad, pad - (int)(2 * s));

                // 按钮
                int bx = pad;
                int by = pad + titleH + (int)(4 * s);
                for (int i = 0; i < _npcs.Count; i++)
                {
                    var rect = new RectangleF(bx, by, widths[i], btnH);
                    _hit.Add(new RectangleF(bx, by, widths[i], btnH));

                    bool hover = i == _hover;
                    Ui.FillRound(g, rect, btnH / 2f, hover
                        ? Color.FromArgb(A(0.95f), 46, 52, 66)
                        : Color.FromArgb(A(0.70f), 26, 29, 37));
                    Ui.DrawRound(g, rect, btnH / 2f, hover
                        ? Color.FromArgb(A(0.75f), 255, 255, 255)
                        : Color.FromArgb(A(0.22f), 255, 255, 255), 1f);

                    Color c = ParseColor(_npcs[i].Color, _accent);
                    using (var dotBrush = new SolidBrush(Color.FromArgb(A(1f), c)))
                        g.FillEllipse(dotBrush, bx + (int)(14 * s), by + (btnH - dot) / 2f, dot, dot);

                    using (var tb = new SolidBrush(Color.FromArgb(A(1f), 236, 239, 246)))
                        g.DrawString(_npcs[i].Name ?? "?", _font, tb, bx + (int)(14 * s) + dot + innerGap,
                            by + (btnH - _font.GetHeight()) / 2f - (int)(1 * s));

                    bx += widths[i] + gap;
                }

                PaintLayered(bmp, x, y);
            }
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            if (!string.IsNullOrEmpty(hex) && hex.StartsWith("#") && hex.Length == 7)
            {
                try
                {
                    return Color.FromArgb(
                        Convert.ToInt32(hex.Substring(1, 2), 16),
                        Convert.ToInt32(hex.Substring(3, 2), 16),
                        Convert.ToInt32(hex.Substring(5, 2), 16));
                }
                catch { }
            }
            return fallback;
        }
    }
}
