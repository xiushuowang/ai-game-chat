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
    /// 当面聊天层的「字幕气泡」：贴游戏窗口底部居中，透明底 + 淡色衬底 + 主题色竖条 + 说话者名 + 阴影正文。
    /// 支持：等待「……」、流式、分页（页码）、淡入淡出、错误红色。整窗鼠标穿透。
    /// 所有尺寸/字体按 DPI 缩放（像素字体），任何缩放比例下都清晰且不挤。
    /// </summary>
    public sealed class SubtitleForm : LayeredForm
    {
        private enum Mode { Hidden, Pending, Streaming, Pages, Error, FadingOut }

        private const float FadeInSeconds = 0.18f;
        private const float FadeOutSeconds = 0.55f;

        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 33 };
        private Font _contentFont;
        private Font _speakerFont;

        private Mode _mode = Mode.Hidden;
        private float _alpha;
        private float _time;
        private float _hold;
        private string _speaker = "";
        private string _text = "";
        private List<string> _pages;
        private int _pageIndex;
        private bool _isError;
        private Color _accent = Color.FromArgb(235, 235, 235);
        private ScreenRect _anchor;
        private bool _shown;
        private bool _dirty = true;
        private float _lastAlpha = -1f;

        public event Action Finished;

        public SubtitleForm() : base(clickThrough: true)
        {
            _timer.Tick += (s, e) => OnTick();
            _timer.Start();
        }

        private void EnsureFonts()
        {
            if (_contentFont == null) _contentFont = Ui.Font(22f);
            if (_speakerFont == null) _speakerFont = Ui.Font(14f, bold: true);
        }

        public void SetAnchor(ScreenRect anchor)
        {
            if (_anchor.X == anchor.X && _anchor.Y == anchor.Y && _anchor.Width == anchor.Width && _anchor.Height == anchor.Height) return;
            _anchor = anchor;
            _dirty = true;
        }

        public void SetAccent(Color accent)
        {
            _accent = accent;
            _dirty = true;
        }

        public void ShowPending(string speaker)
        {
            _mode = Mode.Pending;
            _speaker = speaker ?? "";
            _text = "……";
            _isError = false;
            _pages = null;
            _time = 0;
            _dirty = true;
            EnsureShown();
        }

        public void ShowStreaming(string speaker, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_mode != Mode.Streaming)
            {
                _mode = Mode.Streaming;
                _time = 0;
            }
            _speaker = speaker ?? "";
            _text = text;
            _isError = false;
            _pages = null;
            _dirty = true;
            EnsureShown();
        }

        public void ShowPages(string speaker, IList<string> pages)
        {
            if (pages == null || pages.Count == 0) { HideNow(); return; }
            _mode = Mode.Pages;
            _speaker = speaker ?? "";
            _isError = false;
            _pages = new List<string>(pages);
            _pageIndex = 0;
            _time = 0;
            _dirty = true;
            ApplyCurrentPage();
            EnsureShown();
        }

        public void ShowError(string speaker, string text)
        {
            _mode = Mode.Error;
            _speaker = speaker ?? "";
            _text = text ?? "";
            _isError = true;
            _pages = null;
            _hold = 3.8f;
            _time = 0;
            _dirty = true;
            EnsureShown();
        }

        public void HideNow()
        {
            _mode = Mode.Hidden;
            _alpha = 0;
            _time = 0;
            _pages = null;
            if (_shown) Visible = false;
        }

        private void EnsureShown()
        {
            if (!_shown)
            {
                Show();
                _shown = true;
            }
            if (!Visible) Visible = true;
        }

        private void ApplyCurrentPage()
        {
            _text = _pages[_pageIndex];
            bool last = _pageIndex >= _pages.Count - 1;
            int len = _text.Length;
            _hold = last
                ? Clamp(2.8f + len * 0.07f, 3.6f, 7.2f)
                : Clamp(1.2f + len * 0.06f, 1.8f, 4.8f);
            _dirty = true;
        }

        private string HeaderText()
        {
            if (_pages != null && _pages.Count > 1) return _speaker + "  " + (_pageIndex + 1) + "/" + _pages.Count;
            return _speaker;
        }

        private void OnTick()
        {
            if (_mode == Mode.Hidden) return;
            float dt = 0.033f;
            switch (_mode)
            {
                case Mode.Pending:
                case Mode.Streaming:
                    if (_alpha < 1f) { _alpha = Math.Min(1f, _alpha + dt / FadeInSeconds); _dirty = true; }
                    break;

                case Mode.Pages:
                    if (_alpha < 1f) { _alpha = Math.Min(1f, _alpha + dt / FadeInSeconds); _dirty = true; }
                    else
                    {
                        _time += dt;
                        if (_time >= _hold)
                        {
                            if (_pageIndex + 1 < _pages.Count)
                            {
                                _pageIndex++;
                                _time = 0;
                                ApplyCurrentPage();
                            }
                            else
                            {
                                _mode = Mode.FadingOut;
                                _time = 0;
                            }
                        }
                    }
                    break;

                case Mode.Error:
                    if (_alpha < 1f) { _alpha = Math.Min(1f, _alpha + dt / FadeInSeconds); _dirty = true; }
                    else
                    {
                        _time += dt;
                        if (_time >= _hold) { _mode = Mode.FadingOut; _time = 0; }
                    }
                    break;

                case Mode.FadingOut:
                    _time += dt;
                    _alpha = Math.Max(0f, 1f - _time / FadeOutSeconds);
                    _dirty = true;
                    if (_alpha <= 0f)
                    {
                        HideNow();
                        Finished?.Invoke();
                        return;
                    }
                    break;
            }

            if (_dirty || Math.Abs(_alpha - _lastAlpha) > 0.01f)
            {
                Render(_alpha);
                _lastAlpha = _alpha;
                _dirty = false;
            }
        }

        private void Render(float alpha)
        {
            if (alpha <= 0.001f) return;
            EnsureFonts();

            float s = Ui.S;
            int maxW = (int)(760 * s);
            string header = HeaderText();
            SizeF contentSize, headerSize;
            using (var probe = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(probe))
            {
                contentSize = g.MeasureString(_text, _contentFont, maxW);
                headerSize = g.MeasureString(header, _speakerFont);
            }

            int padLeft = (int)(28 * s), padRight = (int)(26 * s), padTop = (int)(12 * s), padBottom = (int)(16 * s);
            int contentW = (int)Math.Ceiling(contentSize.Width);
            int contentH = (int)Math.Ceiling(contentSize.Height);
            int headerW = (int)Math.Ceiling(headerSize.Width);
            int headerH = (int)Math.Ceiling(headerSize.Height);

            int width = Clamp(Math.Max(contentW, headerW) + padLeft + padRight, (int)(240 * s), (int)(880 * s));
            int height = padTop + headerH + (int)(4 * s) + contentH + padBottom;

            ScreenRect a = _anchor;
            if (a.IsEmpty) a = new ScreenRect(0, 0, Screen.PrimaryScreen.WorkingArea.Width, Screen.PrimaryScreen.WorkingArea.Height);
            int x = a.X + (a.Width - width) / 2;
            int y = a.Bottom - height - (int)(36 * s);
            Rectangle wa = Screen.FromPoint(new Point(a.X + a.Width / 2, a.Y + a.Height / 2)).WorkingArea;
            if (x < wa.Left) x = wa.Left;
            if (x + width > wa.Right) x = wa.Right - width;
            if (y < wa.Top) y = wa.Top;
            if (y + height > wa.Bottom) y = wa.Bottom - height;

            using (var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                int A(float mul) => Math.Max(0, Math.Min(255, (int)(255 * alpha * mul)));

                // 很淡的衬底（保证亮色场景也读得清，同时保留“透明字幕”观感）
                using (var path = Ui.RoundRect(new RectangleF(0, 0, width, height), (int)(16 * s)))
                using (var plate = new SolidBrush(Color.FromArgb(A(0.30f), 8, 10, 14)))
                    g.FillPath(plate, path);

                // 左侧主题色竖条
                Color barColor = _isError ? Color.FromArgb(A(0.95f), 255, 110, 110) : Color.FromArgb(A(0.95f), _accent);
                int barW = Math.Max(3, (int)(5 * s));
                int barX = (int)(10 * s);
                int barH = height - (int)(22 * s);
                using (var barBrush = new SolidBrush(barColor))
                using (var path = Ui.RoundRect(new RectangleF(barX, (height - barH) / 2f, barW, barH), barW / 2f))
                    g.FillPath(barBrush, path);

                Color speakerColor = _isError ? Color.FromArgb(A(1f), 255, 150, 150) : Color.FromArgb(A(1f), _accent);
                Color textColor = _isError ? Color.FromArgb(A(1f), 255, 205, 205) : Color.FromArgb(A(1f), 255, 255, 255);

                DrawShadowed(g, header, _speakerFont, padLeft, padTop, width - padLeft - padRight, speakerColor, A);
                DrawShadowed(g, _text, _contentFont, padLeft, padTop + headerH + (int)(4 * s), width - padLeft - padRight, textColor, A);

                PaintLayered(bmp, x, y);
            }
        }

        private static void DrawShadowed(Graphics g, string text, Font font, int x, int y, int width, Color color, Func<float, int> A)
        {
            using (var shadow = new SolidBrush(Color.FromArgb(A(0.80f), 0, 0, 0)))
            using (var brush = new SolidBrush(color))
            using (var sf = new StringFormat { Trimming = StringTrimming.Word })
            {
                var rect = new RectangleF(x, y, width, 10000);
                var srect = new RectangleF(x + 1.4f, y + 1.6f, width, 10000);
                g.DrawString(text, font, shadow, srect, sf);
                g.DrawString(text, font, brush, rect, sf);
            }
        }

        private static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }
        private static float Clamp(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }
    }
}
