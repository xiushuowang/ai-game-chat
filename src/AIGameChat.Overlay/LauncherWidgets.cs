using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AIGameChat.Overlay
{
    /// <summary>封面墙卡片：2:3 封面（带投影）+ 引擎徽章（封面上方）+ 名称（最多两行）；悬停/选中态。</summary>
    internal sealed class CoverCard : Control
    {
        public GameEntry Entry;
        public bool Selected;
        public Bitmap Cover;

        private bool _hover;

        public event Action<CoverCard> Activated;        // 单击（选中）
        public event Action<CoverCard> DoubleActivated;  // 双击（启动）

        public CoverCard(GameEntry entry, Bitmap cover)
        {
            Entry = entry;
            Cover = cover;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            AllowDrop = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { Cover?.Dispose(); } catch { }
                Cover = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks >= 2) DoubleActivated?.Invoke(this);
            else Activated?.Invoke(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int w = Width;
            int coverH = Ui.Px(210);
            float radius = Ui.Px(12);
            var coverRect = new RectangleF(1f, 1f, w - 2f, coverH - 2f);

            // 投影（悬停时略深）
            {
                int a1 = _hover || Selected ? 70 : 46;
                Ui.FillRound(g, new RectangleF(3f, 5f, w - 6f, coverH - 2f), radius, Color.FromArgb(a1, 0, 0, 0));
                Ui.FillRound(g, new RectangleF(2f, 3f, w - 4f, coverH - 2f), radius, Color.FromArgb(a1 + 24, 0, 0, 0));
            }

            using (GraphicsPath path = Ui.RoundRect(coverRect, radius))
            {
                g.SetClip(path);
                if (Cover != null)
                {
                    g.DrawImage(Cover, new RectangleF(0, 0, w, coverH));
                }
                else
                {
                    using (var bg = new SolidBrush(Ui.Field))
                        g.FillRectangle(bg, coverRect);
                    using (var font = Ui.Font(46f, true))
                        Ui.DrawCentered(g, FirstGlyph(Entry != null ? Entry.Label : "?"), font, Ui.SubText, coverRect);
                }

                // 底部轻微压暗，让封面更有层次
                using (var fade = new LinearGradientBrush(new PointF(0, coverH * 0.62f), new PointF(0, coverH), Color.FromArgb(0, 8, 9, 12), Color.FromArgb(110, 8, 9, 12)))
                    g.FillRectangle(fade, 0, coverH * 0.62f, w, coverH * 0.38f);

                if (_hover && !Selected)
                {
                    using (var hl = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
                        g.FillRectangle(hl, coverRect);
                }
                g.ResetClip();
            }

            // 引擎徽章（封面左上角的玻璃小药丸）
            string badge = BadgeText(Entry);
            if (!string.IsNullOrEmpty(badge))
            {
                bool warn = Entry != null && string.IsNullOrEmpty(Entry.Key);
                using (Font bf = Ui.Font(10.5f))
                {
                    SizeF sz = g.MeasureString(badge, bf);
                    float bw = Math.Min(w - Ui.Px(16), sz.Width + Ui.Px(24));
                    var br = new RectangleF(Ui.Px(8), Ui.Px(8), bw, Ui.Px(20));
                    Ui.FillRound(g, br, Ui.Px(6), Color.FromArgb(175, 10, 12, 17));
                    Ui.DrawRound(g, br, Ui.Px(6), Color.FromArgb(46, 255, 255, 255), 1f);
                    Color dot = warn ? Ui.Warn : Color.FromArgb(130, 220, 205);
                    using (var db = new SolidBrush(dot))
                        g.FillEllipse(db, br.X + Ui.Px(7), br.Y + (br.Height - Ui.Px(5)) / 2f, Ui.Px(5), Ui.Px(5));
                    using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    using (var tb = new SolidBrush(warn ? Ui.Warn : Color.FromArgb(232, 236, 244)))
                        g.DrawString(badge, bf, tb, new RectangleF(br.X + Ui.Px(16), br.Y - Ui.Px(0.5f), br.Width - Ui.Px(22), br.Height), sf);
                }
            }

            // 选中描边 / 悬停描边
            if (Selected)
            {
                Ui.DrawRound(g, new RectangleF(-1f, -1f, w + 2f, coverH + 2f), radius + 1.5f, Color.FromArgb(46, Ui.Accent), 3f);
                Ui.DrawRound(g, coverRect, radius, Ui.Accent, 2f);
            }
            else if (_hover)
            {
                Ui.DrawRound(g, coverRect, radius, Ui.Mix(Ui.Border, Ui.Accent, 0.55f), 1.5f);
            }
            else
            {
                Ui.DrawRound(g, coverRect, radius, Color.FromArgb(120, 70, 76, 94), 1f);
            }

            // 名称（最多两行）
            int tw = w - Ui.Px(2);
            float ty = coverH + Ui.Px(8);
            using (Font f = Ui.Font(12.5f, Selected))
            using (StringFormat sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Near })
            using (SolidBrush br = new SolidBrush(Selected ? Ui.Text : Ui.Mix(Ui.Text, Ui.SubText, 0.22f)))
            {
                string title = FitTitle(g, Entry != null ? Entry.Label : "", f, tw);
                g.DrawString(title, f, br, new RectangleF(Ui.Px(1), ty, tw, Ui.Px(42)), sf);
            }
        }

        private static string BadgeText(GameEntry e)
        {
            if (e == null) return "";
            if (string.IsNullOrEmpty(e.Key)) return "未识别适配器";
            return string.IsNullOrEmpty(e.Engine) ? e.Key : e.Engine;
        }

        private static string FirstGlyph(string label)
        {
            string s = (label ?? "").Trim();
            if (s.Length == 0) return "?";
            return char.ToUpperInvariant(s[0]).ToString();
        }

        /// <summary>名称放不下时折成两行；第二行仍放不下就省略号截断。</summary>
        private static string FitTitle(Graphics g, string text, Font font, float maxWidth)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return "";
            if (g.MeasureString(text, font).Width <= maxWidth) return text;
            int cut = 0;
            for (int i = 1; i <= text.Length; i++)
            {
                if (g.MeasureString(text.Substring(0, i), font).Width > maxWidth) break;
                cut = i;
            }
            if (cut <= 0) cut = 1;
            string line1 = text.Substring(0, cut);
            string rest = text.Substring(cut);
            if (rest.Length == 0) return line1;
            if (g.MeasureString(rest, font).Width <= maxWidth) return line1 + "\n" + rest;
            int cut2 = rest.Length;
            while (cut2 > 1 && g.MeasureString(rest.Substring(0, cut2) + "…", font).Width > maxWidth) cut2--;
            return line1 + "\n" + rest.Substring(0, cut2) + "…";
        }
    }

    /// <summary>侧边栏导航项（矢量图标 + 文字；激活态渐变底 + 左侧色条）。</summary>
    internal sealed class NavItem : Control
    {
        public bool Active;
        public UiIcon Icon = UiIcon.None;
        private bool _hover;
        public event Action Clicked;

        public NavItem()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && Enabled) Clicked?.Invoke();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var r = new RectangleF(Ui.Px(4), Ui.Px(2), Width - Ui.Px(8), Height - Ui.Px(4));
            float rad = Ui.Px(9);
            if (Active)
            {
                Ui.FillRoundGrad(g, r, rad, Ui.Mix(Ui.Panel, Ui.Accent, 0.24f), Ui.Mix(Ui.Panel, Ui.Accent, 0.06f), 25f);
                Ui.DrawRound(g, r, rad, Ui.Mix(Ui.Border, Ui.Accent, 0.38f), 1f);
                Ui.FillRound(g, new RectangleF(r.X, r.Y + Ui.Px(9), Ui.Px(3), r.Height - Ui.Px(18)), Ui.Px(1.5f), Ui.Accent);
            }
            else if (_hover && Enabled)
            {
                Ui.FillRound(g, r, rad, Ui.Field);
            }

            Color fg = !Enabled ? Ui.Border : (Active ? Ui.Text : Ui.SubText);
            Color iconColor = !Enabled ? Ui.Border : (Active ? Ui.Accent : Ui.SubText);
            int isz = Ui.Px(16);
            var irect = new RectangleF(r.X + Ui.Px(13), r.Y + (r.Height - isz) / 2f, isz, isz);
            UiIcons.Draw(g, Icon, irect, iconColor);

            using (var font = Ui.Font(13f, Active))
            using (var br = new SolidBrush(fg))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(Text ?? "", font, br, new RectangleF(r.X + Ui.Px(40), r.Y, r.Width - Ui.Px(46), r.Height), sf);
        }
    }

    /// <summary>空库时的拖拽引导区（虚线框 + 图标 + 提示）。</summary>
    internal sealed class EmptyStateControl : Control
    {
        private bool _dragOver;

        public EmptyStateControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            AllowDrop = true;
        }

        public bool DragOverState
        {
            get { return _dragOver; }
            set { if (_dragOver != value) { _dragOver = value; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var r = new RectangleF(Ui.Px(10), Ui.Px(10), Width - Ui.Px(20), Height - Ui.Px(20));
            float rad = Ui.Px(18);
            if (_dragOver)
            {
                Ui.FillRound(g, r, rad, Ui.Mix(Ui.Field, Ui.Accent, 0.10f));
                Ui.DrawRound(g, r, rad, Ui.Accent, Math.Max(1f, Ui.Px(1.5f)));
            }
            else
            {
                using (GraphicsPath path = Ui.RoundRect(r, rad))
                using (var pen = new Pen(Ui.Border, Math.Max(1f, Ui.Px(1.5f))) { DashStyle = DashStyle.Dash })
                    g.DrawPath(pen, path);
            }

            float cx = Width / 2f;
            float cy = Height / 2f - Ui.Px(6);
            int sq = Ui.Px(74);
            var sqr = new RectangleF(cx - sq / 2f, cy - Ui.Px(126), sq, sq);
            Ui.FillGlow(g, cx, cy - Ui.Px(126) + sq / 2f, Ui.Px(120), Ui.Px(90), Color.FromArgb(36, Ui.Accent));
            Ui.FillRoundGrad(g, sqr, Ui.Px(20), Ui.Mix(Ui.Field, Ui.Accent, 0.28f), Ui.Field, 45f);
            Ui.DrawRound(g, sqr, Ui.Px(20), Ui.Mix(Ui.Border, Ui.Accent, 0.55f), 1.5f);
            int isz = Ui.Px(30);
            UiIcons.Draw(g, UiIcon.Plus, new RectangleF(cx - isz / 2f, sqr.Y + (sqr.Height - isz) / 2f, isz, isz), _dragOver ? Ui.Accent : Ui.Text);

            using (var f1 = Ui.Font(17f, true))
            using (var b1 = new SolidBrush(Ui.Text))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("把游戏文件夹拖到这里", f1, b1, new RectangleF(0, cy - Ui.Px(42), Width, Ui.Px(30)), sf);

            using (var f2 = Ui.Font(12f))
            using (var b2 = new SolidBrush(Ui.SubText))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("自动识别引擎（Unity / Unreal / Wolf / RPG Maker / Ren'Py）", f2, b2, new RectangleF(0, cy - Ui.Px(4), Width, Ui.Px(22)), sf);
            }

            // 小提示药丸
            using (var f3 = Ui.Font(11.5f))
            using (var b3 = new SolidBrush(Ui.SubText))
            {
                string tip = "不写入游戏目录 · 也可点右上角「导入游戏」";
                SizeF sz = g.MeasureString(tip, f3);
                var pr = new RectangleF(cx - sz.Width / 2f - Ui.Px(14), cy + Ui.Px(28), sz.Width + Ui.Px(28), Ui.Px(28));
                Ui.FillRound(g, pr, pr.Height / 2f, Ui.Panel);
                Ui.DrawRound(g, pr, pr.Height / 2f, Ui.Border, 1f);
                Ui.DrawCentered(g, tip, f3, Ui.SubText, pr);
            }
        }
    }
}
