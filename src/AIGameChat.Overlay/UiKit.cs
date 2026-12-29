using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AIGameChat.Overlay
{
    /// <summary>统一视觉规范（深色玻璃风、圆角、像素字体、DPI 缩放）。</summary>
    internal static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(22, 24, 30);
        public static readonly Color BgTop = Color.FromArgb(26, 29, 38);
        public static readonly Color BgBottom = Color.FromArgb(17, 19, 25);
        public static readonly Color Panel = Color.FromArgb(30, 33, 41);
        public static readonly Color SidebarTop = Color.FromArgb(33, 36, 47);
        public static readonly Color SidebarBottom = Color.FromArgb(25, 28, 37);
        public static readonly Color Field = Color.FromArgb(38, 42, 52);
        public static readonly Color FieldHover = Color.FromArgb(46, 51, 64);
        public static readonly Color Border = Color.FromArgb(58, 64, 80);
        public static readonly Color Text = Color.FromArgb(236, 239, 246);
        public static readonly Color SubText = Color.FromArgb(152, 161, 180);
        public static readonly Color Accent = Color.FromArgb(122, 150, 255);
        public static readonly Color Accent2 = Color.FromArgb(158, 128, 255);
        public static readonly Color Danger = Color.FromArgb(255, 110, 110);
        public static readonly Color Success = Color.FromArgb(95, 208, 138);
        public static readonly Color Warn = Color.FromArgb(255, 196, 120);

        /// <summary>当前 DPI 缩放（96dpi = 1）。字体用像素单位 × 该系数，布局也用 px×系数，保证任何缩放下一致。</summary>
        public static float S = 1f;

        /// <summary>按当前屏幕 DPI 初始化缩放（程序启动时调用一次）。</summary>
        public static void InitScale()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    S = g.DpiX / 96f;
            }
            catch { S = 1f; }
            if (S < 0.5f || S > 4f) S = 1f;
        }

        public static int Px(float v) => (int)Math.Round(v * S);

        public static Font Font(float px, bool bold = false)
        {
            return new Font("Microsoft YaHei UI", Math.Max(6f, px * S), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color color)
        {
            using (var path = RoundRect(r, radius))
            using (var br = new SolidBrush(color))
                g.FillPath(br, path);
        }

        public static void DrawRound(Graphics g, RectangleF r, float radius, Color color, float width = 1f)
        {
            using (var path = RoundRect(r, radius))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        /// <summary>圆角渐变填充（左上 → 右下为默认 45°）。</summary>
        public static void FillRoundGrad(Graphics g, RectangleF r, float radius, Color c1, Color c2, float angle = 45f)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = RoundRect(r, radius))
            using (var br = new LinearGradientBrush(new RectangleF(r.X - 1f, r.Y - 1f, r.Width + 2f, r.Height + 2f), c1, c2, angle))
                g.FillPath(br, path);
        }

        /// <summary>柔和光晕（径向渐变椭圆，中心色 → 透明）。</summary>
        public static void FillGlow(Graphics g, float cx, float cy, float rx, float ry, Color color)
        {
            if (rx <= 0 || ry <= 0) return;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (var pgb = new PathGradientBrush(path))
                {
                    pgb.CenterPoint = new PointF(cx, cy);
                    pgb.CenterColor = color;
                    pgb.SurroundColors = new[] { Color.FromArgb(0, color.R, color.G, color.B) };
                    g.FillPath(pgb, path);
                }
            }
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0; if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Alpha(Color c, int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }

        public static void DrawCentered(Graphics g, string text, Font font, Color color, RectangleF rect)
        {
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var br = new SolidBrush(color))
                g.DrawString(text ?? "", font, br, rect, sf);
        }
    }

    /// <summary>矢量小图标（不依赖字体，避免缺字/模糊）。</summary>
    internal enum UiIcon
    {
        None,
        Library,
        Sparkle,
        Sliders,
        Play,
        Plus,
        Trash
    }

    internal static class UiIcons
    {
        public static void Draw(Graphics g, UiIcon icon, RectangleF r, Color color)
        {
            if (icon == UiIcon.None) return;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            float u = Math.Min(w, h) / 16f; // 以 16×16 网格设计
            using (var pen = new Pen(color, Math.Max(1.4f, 1.5f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var br = new SolidBrush(color))
            {
                switch (icon)
                {
                    case UiIcon.Library:
                        for (int i = 0; i < 4; i++)
                        {
                            float gx = x + (i % 2) * (8.5f * u);
                            float gy = y + (i / 2) * (8.5f * u);
                            Ui.FillRound(g, new RectangleF(gx, gy, 6.5f * u, 6.5f * u), 1.8f * u, i == 0 ? color : Color.FromArgb(150, color.R, color.G, color.B));
                        }
                        break;

                    case UiIcon.Sparkle:
                    {
                        // 四角星（AI 火花）
                        var pts = new PointF[8];
                        float cx = x + w / 2f, cy = y + h / 2f, R = Math.Min(w, h) / 2f, rr = R * 0.30f;
                        for (int i = 0; i < 8; i++)
                        {
                            double ang = Math.PI / 4 * i - Math.PI / 2;
                            float rad = (i % 2 == 0) ? R : rr;
                            pts[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
                        }
                        g.FillPolygon(br, pts);
                        using (var br2 = new SolidBrush(Color.FromArgb(200, color.R, color.G, color.B)))
                            g.FillEllipse(br2, x + w - 3.5f * u, y + 1.2f * u, 2.6f * u, 2.6f * u);
                        break;
                    }

                    case UiIcon.Sliders:
                        for (int i = 0; i < 3; i++)
                        {
                            float ly = y + (3.2f + i * 4.8f) * u;
                            g.DrawLine(pen, x + 1.5f * u, ly, x + 14.5f * u, ly);
                            float kx = x + (i == 0 ? 5f : i == 1 ? 10.5f : 7.5f) * u;
                            g.FillEllipse(br, kx - 2.2f * u, ly - 2.2f * u, 4.4f * u, 4.4f * u);
                        }
                        break;

                    case UiIcon.Play:
                        g.FillPolygon(br, new[]
                        {
                            new PointF(x + 3.2f * u, y + 2.2f * u),
                            new PointF(x + 13.4f * u, y + 8f * u),
                            new PointF(x + 3.2f * u, y + 13.8f * u)
                        });
                        break;

                    case UiIcon.Plus:
                        g.DrawLine(pen, x + 8f * u, y + 2.6f * u, x + 8f * u, y + 13.4f * u);
                        g.DrawLine(pen, x + 2.6f * u, y + 8f * u, x + 13.4f * u, y + 8f * u);
                        break;

                    case UiIcon.Trash:
                        g.DrawLine(pen, x + 2.6f * u, y + 4.2f * u, x + 13.4f * u, y + 4.2f * u);
                        g.DrawLine(pen, x + 6.2f * u, y + 4.2f * u, x + 6.8f * u, y + 2.4f * u);
                        g.DrawLine(pen, x + 9.8f * u, y + 4.2f * u, x + 9.2f * u, y + 2.4f * u);
                        g.DrawLine(pen, x + 6.5f * u, y + 2.4f * u, x + 9.5f * u, y + 2.4f * u);
                        g.DrawLine(pen, x + 3.8f * u, y + 4.2f * u, x + 4.6f * u, y + 13.4f * u);
                        g.DrawLine(pen, x + 12.2f * u, y + 4.2f * u, x + 11.4f * u, y + 13.4f * u);
                        g.DrawLine(pen, x + 4.6f * u, y + 13.4f * u, x + 11.4f * u, y + 13.4f * u);
                        break;
                }
            }
            g.SmoothingMode = old;
        }
    }
}
