using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AIGameChat.Overlay
{
    /// <summary>自绘按钮（圆角；Accent=true 为主按钮）。</summary>
    public class UiButton : Control
    {
        public bool Accent;
        public bool Danger;
        public bool Small;
        public int Radius = 8;
        private bool _hover, _down;

        public event Action Clicked;

        public UiButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        public void SetText(string text) { Text = text; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool filled = Accent || Danger;
            Color bg = Danger ? Ui.Danger : (Accent ? Ui.Accent : Ui.Field);
            if (!Enabled) bg = Ui.Mix(Ui.Field, Ui.Bg, 0.5f);
            else if (_down) bg = Ui.Mix(bg, Color.Black, 0.18f);
            else if (_hover) bg = filled ? Ui.Mix(bg, Color.White, 0.12f) : Ui.FieldHover;
            Ui.FillRound(g, r, Radius, bg);
            if (!filled) Ui.DrawRound(g, r, Radius, Ui.Border, 1f);

            Color fg = Enabled ? (filled ? Color.White : Ui.Text) : Ui.SubText;
            using (var font = Ui.Font(Small ? 12f : 13f))
                Ui.DrawCentered(g, Text, font, fg, new RectangleF(0, 0, Width, Height));
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool wasDown = _down;
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
            if (wasDown && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
                Clicked?.Invoke();
        }
    }

    /// <summary>开关（圆角轨道 + 圆点 + 右侧文字）。</summary>
    public class UiToggle : Control
    {
        public bool Checked;
        public event Action Changed;

        public UiToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int th = Ui.Px(22), tw = Ui.Px(40);
            var track = new RectangleF(1f, (Height - th) / 2f, tw, th);
            Ui.FillRound(g, track, th / 2f, Checked ? Ui.Accent : Ui.Field);
            if (!Checked) Ui.DrawRound(g, track, th / 2f, Ui.Border, 1f);
            float knob = th - Ui.Px(6);
            float kx = Checked ? track.Right - knob - Ui.Px(3) : track.X + Ui.Px(3);
            using (var br = new SolidBrush(Checked ? Color.White : Ui.SubText))
                g.FillEllipse(br, kx, track.Y + Ui.Px(3), knob, knob);

            using (var font = Ui.Font(13f))
            using (var br = new SolidBrush(Ui.Text))
                g.DrawString(Text ?? "", font, br, tw + Ui.Px(10), (Height - font.Height) / 2f - 1);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            Checked = !Checked;
            Invalidate();
            Changed?.Invoke();
        }
    }

    /// <summary>分段选择器（多个选项，选中项高亮）。</summary>
    public class UiSegmented : Control
    {
        public string[] Options = new string[0];
        public int SelectedIndex;
        public event Action Changed;

        public UiSegmented()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Ui.FillRound(g, r, Ui.Px(8), Ui.Field);
            Ui.DrawRound(g, r, Ui.Px(8), Ui.Border, 1f);

            int n = Options.Length;
            if (n == 0) return;
            float segW = (Width - 2f) / n;
            for (int i = 0; i < n; i++)
            {
                var cell = new RectangleF(1f + i * segW, 1f, segW, Height - 2f);
                if (i == SelectedIndex)
                {
                    Ui.FillRound(g, new RectangleF(cell.X + 2f, cell.Y + 2f, cell.Width - 4f, cell.Height - 4f), Ui.Px(6), Ui.Accent);
                }
                using (var font = Ui.Font(12.5f))
                    Ui.DrawCentered(g, Options[i], font, i == SelectedIndex ? Color.White : Ui.SubText, cell);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || Options.Length == 0) return;
            int idx = (int)(e.X / ((Width - 2f) / Options.Length));
            if (idx < 0) idx = 0;
            if (idx >= Options.Length) idx = Options.Length - 1;
            if (idx != SelectedIndex)
            {
                SelectedIndex = idx;
                Invalidate();
                Changed?.Invoke();
            }
        }
    }

    /// <summary>数值步进器： [−] 值 [+]，全自绘，避免原生 NumericUpDown 的白底外观。</summary>
    public class UiStepper : Control
    {
        public double Value;
        public double Min;
        public double Max;
        public double Step = 1;
        public int Decimals;
        public event Action Changed;

        private bool _hoverMinus, _hoverPlus;

        public UiStepper()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public string DisplayText => Value.ToString("F" + Math.Max(0, Decimals));

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Ui.FillRound(g, r, Ui.Px(8), Ui.Field);
            Ui.DrawRound(g, r, Ui.Px(8), Ui.Border, 1f);

            int zone = Ui.Px(28);
            using (var font = Ui.Font(15f))
            {
                Ui.DrawCentered(g, "−", font, _hoverMinus ? Ui.Accent : Ui.SubText, new RectangleF(0, 0, zone, Height));
                Ui.DrawCentered(g, "+", font, _hoverPlus ? Ui.Accent : Ui.SubText, new RectangleF(Width - zone, 0, zone, Height));
            }
            using (var font = Ui.Font(13.5f))
                Ui.DrawCentered(g, DisplayText, font, Ui.Text, new RectangleF(zone, 0, Width - zone * 2, Height));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int zone = Ui.Px(28);
            bool m = e.X < zone, p = e.X > Width - zone;
            if (m != _hoverMinus || p != _hoverPlus)
            {
                _hoverMinus = m; _hoverPlus = p;
                Cursor = (m || p) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverMinus = _hoverPlus = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int zone = Ui.Px(28);
            double v = Value;
            if (e.X < zone) v -= Step;
            else if (e.X > Width - zone) v += Step;
            else return;
            if (v < Min) v = Min;
            if (v > Max) v = Max;
            if (Math.Abs(v - Value) > 1e-9)
            {
                Value = v;
                Invalidate();
                Changed?.Invoke();
            }
        }
    }

    /// <summary>带圆角边框的输入框（内嵌无边框 TextBox）。</summary>
    public class UiTextBox : Control
    {
        private readonly TextBox _tb = new TextBox();
        private bool _focused;

        public UiTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;

            _tb.BorderStyle = BorderStyle.None;
            _tb.BackColor = Ui.Field;
            _tb.ForeColor = Ui.Text;
            _tb.Font = Ui.Font(13.5f);
            _tb.GotFocus += (s, e) => { _focused = true; Invalidate(); };
            _tb.LostFocus += (s, e) => { _focused = false; Invalidate(); };
            Controls.Add(_tb);
        }

        public void ApplyFont()
        {
            _tb.Font = Ui.Font(13.5f);
            LayoutChild();
        }

        public string TextValue
        {
            get { return _tb.Text; }
            set { _tb.Text = value ?? ""; }
        }

        public bool UseSystemPasswordChar
        {
            get { return _tb.UseSystemPasswordChar; }
            set { _tb.UseSystemPasswordChar = value; }
        }

        public string PlaceholderText
        {
            get { return _tb.PlaceholderText; }
            set { _tb.PlaceholderText = value; }
        }

        public void FocusInput() { _tb.Focus(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChild();
        }

        private void LayoutChild()
        {
            int padX = Ui.Px(12);
            _tb.Location = new Point(padX, Math.Max(0, (Height - _tb.Height) / 2));
            _tb.Width = Math.Max(10, Width - padX * 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Ui.FillRound(g, r, Ui.Px(8), Ui.Field);
            Ui.DrawRound(g, r, Ui.Px(8), _focused ? Ui.Accent : Ui.Border, _focused ? 1.5f : 1f);
        }
    }
}

namespace AIGameChat.Overlay
{
    /// <summary>主题色块（选中时白边加粗）。</summary>
    public class UiSwatch : Control
    {
        public Color SwatchColor = Color.Gray;
        public bool Selected;
        public bool TransparentStyle;
        public event Action Clicked;

        public UiSwatch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            Color fill = TransparentStyle ? Ui.Field : SwatchColor;
            Ui.FillRound(g, r, Ui.Px(7), fill);
            if (TransparentStyle) Ui.DrawRound(g, r, Ui.Px(7), Ui.Border, 1f);
            Ui.DrawRound(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Ui.Px(7), Selected ? Color.White : Color.FromArgb(70, 74, 88), Selected ? 2f : 1f);
            Color fg = TransparentStyle ? Ui.Text : (Luma(SwatchColor) < 140 ? Color.White : Color.FromArgb(24, 26, 32));
            using (var font = Ui.Font(11.5f))
                Ui.DrawCentered(g, Text, font, fg, new RectangleF(0, 0, Width, Height));
        }

        private static double Luma(Color c) { return c.R * 0.299 + c.G * 0.587 + c.B * 0.114; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) Clicked?.Invoke();
        }
    }
}
