using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIGameChat.Adapters;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 启动器主界面：游戏库封面墙 + 拖拽导入（自动识别引擎）+ 一键启动（最小化到托盘，游戏退出后回来）
    /// + 按游戏隔离的 AI 设置。零侵入：不往游戏目录写任何文件。
    /// </summary>
    public sealed class LauncherForm : Form
    {
        private const int DW = 1120, DH = 760;
        private const int SidebarW = 176, TopBarH = 48, BottomBarH = 78;
        private const int CardW = 140, CardH = 264, GapX = 20, GapY = 18;

        private readonly GameLibrary _library;
        private AppOptions _appOptions;
        private readonly Panel _gridPanel = new Panel();
        private readonly EmptyStateControl _emptyState = new EmptyStateControl();
        private readonly List<CoverCard> _cards = new List<CoverCard>();
        private NavItem _navLibrary, _navAi, _navAppSettings;
        private readonly UiButton _btnImport, _btnMin, _btnClose;
        private readonly UiButton _btnLaunch, _btnAi, _btnAdapter, _btnRemove;
        private readonly System.Windows.Forms.Timer _toastTimer = new System.Windows.Forms.Timer { Interval = 3200 };
        private string _toastText = "";
        private string _selectedId = "";
        private ChatOverlayController _controller;
        private NotifyIcon _tray;
        private bool _exiting;
        private string _importOnShown;

        public LauncherForm(string importOnShown = null)
        {
            _library = GameLibrary.Load();
            _appOptions = AppOptions.Load();
            _importOnShown = importOnShown;

            Text = "AI 游戏启动器";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            Font = Ui.Font(13f);
            KeyPreview = true;
            AllowDrop = true;
            ClientSize = new Size(Ui.Px(DW), Ui.Px(DH));

            // 封面墙面板
            _gridPanel.BackColor = Ui.Bg;
            _gridPanel.AutoScroll = true;
            _gridPanel.AllowDrop = true;
            _gridPanel.Resize += (s, e) => RelayoutCards();
            _gridPanel.DragEnter += OnDragEnter;
            _gridPanel.DragDrop += OnDragDrop;
            _gridPanel.MouseDown += OnFormMouseDown;
            Controls.Add(_gridPanel);

            _emptyState.AllowDrop = true;
            _emptyState.DragEnter += OnDragEnter;
            _emptyState.DragDrop += OnDragDrop;
            _emptyState.DragLeave += (s, e) => _emptyState.DragOverState = false;
            _emptyState.MouseDown += OnFormMouseDown;
            _gridPanel.Controls.Add(_emptyState);

            _btnImport = AddButton("导入游戏", 0, 0, 100, 30, false, true);
            _btnImport.Clicked += OnImportClick;
            _btnMin = AddButton("–", 0, 0, 28, 30, false, true);
            _btnMin.Clicked += () => { WindowState = FormWindowState.Minimized; };
            _btnClose = AddButton("×", 0, 0, 28, 30, false, true);
            _btnClose.Clicked += () => Close();

            _navLibrary = AddNav("游戏库");
            _navAi = AddNav("AI 设置");
            _navAppSettings = AddNav("启动器设置");
            _navLibrary.Icon = UiIcon.Library;
            _navAi.Icon = UiIcon.Sparkle;
            _navAppSettings.Icon = UiIcon.Sliders;
            _navLibrary.Active = true;
            _navAi.Clicked += () => { if (SelectedEntry != null) OpenAiSettings(); else Toast("先选一个游戏"); };
            _navAppSettings.Clicked += OpenAppSettings;

            // 底栏按钮
            _btnLaunch = AddButton("启动游戏", 0, 0, 128, 40, true);
            _btnLaunch.Clicked += LaunchSelected;
            _btnAi = AddButton("AI 设置", 0, 0, 90, 36);
            _btnAi.Clicked += OpenAiSettings;
            _btnAdapter = AddButton("适配器", 0, 0, 82, 36);
            _btnAdapter.Clicked += () => { GameEntry e = SelectedEntry; if (e != null) PickAdapter(e, false); };
            _btnRemove = AddButton("移除", 0, 0, 68, 36);
            _btnRemove.Clicked += RemoveSelected;

            MouseDown += OnFormMouseDown;
            Resize += (s, e) => LayoutAll();
            Shown += (s, e) =>
            {
                LayoutAll();
                if (!string.IsNullOrEmpty(_importOnShown))
                {
                    string p = _importOnShown;
                    _importOnShown = null;
                    ImportPaths(new[] { p });
                }
            };
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toastText = ""; Invalidate(); };

            MigrateLegacyIfNeeded();
            RefreshCards();
            if (string.IsNullOrEmpty(_selectedId) && _library.Games.Count > 0) SelectEntry(_library.Games[0].Id);
            LayoutAll();
        }

        // ================= 构建辅助 =================

        private UiButton AddButton(string text, int x, int y, int w, int h, bool accent = false, bool small = false)
        {
            var b = new UiButton
            {
                Text = text,
                Location = new Point(Ui.Px(x), Ui.Px(y)),
                Size = new Size(Ui.Px(w), Ui.Px(h)),
                Accent = accent,
                Small = small,
                Radius = Ui.Px(small ? 6 : 8)
            };
            Controls.Add(b);
            return b;
        }

        private NavItem AddNav(string text)
        {
            var n = new NavItem
            {
                Text = text,
                Location = new Point(Ui.Px(8), Ui.Px(64)),
                Size = new Size(Ui.Px(SidebarW - 16), Ui.Px(36))
            };
            Controls.Add(n);
            return n;
        }

        // ================= 布局 =================

        private void LayoutAll()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int sb = Ui.Px(SidebarW);
            int bottom = Ui.Px(BottomBarH);

            int bhTop = Ui.Px(30);
            _btnClose.SetBounds(w - Ui.Px(14) - Ui.Px(28), Ui.Px(9), Ui.Px(28), bhTop);
            _btnMin.SetBounds(_btnClose.Left - Ui.Px(6) - Ui.Px(28), Ui.Px(9), Ui.Px(28), bhTop);
            _btnImport.SetBounds(_btnMin.Left - Ui.Px(12) - Ui.Px(100), Ui.Px(9), Ui.Px(100), bhTop);

            int navW = sb - Ui.Px(16);
            _navLibrary.SetBounds(Ui.Px(8), Ui.Px(72), navW, Ui.Px(38));
            _navAi.SetBounds(Ui.Px(8), Ui.Px(114), navW, Ui.Px(38));
            _navAppSettings.SetBounds(Ui.Px(8), Ui.Px(156), navW, Ui.Px(38));

            int gx = sb + Ui.Px(24);
            int gy = Ui.Px(128);
            int gw = w - gx - Ui.Px(24);
            int gh = h - gy - bottom - Ui.Px(8);
            if (gw < 10) gw = 10;
            if (gh < 10) gh = 10;
            _gridPanel.SetBounds(gx, gy, gw, gh);

            int bh = Ui.Px(36), bigH = Ui.Px(40);
            int by = h - bottom + (bottom - bh) / 2;
            int right = w - Ui.Px(24);
            _btnLaunch.SetBounds(right - Ui.Px(128), h - bottom + (bottom - bigH) / 2, Ui.Px(128), bigH);
            _btnRemove.SetBounds(_btnLaunch.Left - Ui.Px(10) - Ui.Px(68), by, Ui.Px(68), bh);
            _btnAdapter.SetBounds(_btnRemove.Left - Ui.Px(8) - Ui.Px(82), by, Ui.Px(82), bh);
            _btnAi.SetBounds(_btnAdapter.Left - Ui.Px(8) - Ui.Px(90), by, Ui.Px(90), bh);

            RelayoutCards();
        }

        private void RelayoutCards()
        {
            if (_gridPanel == null) return;
            int panelW = _gridPanel.ClientSize.Width;
            int pad = Ui.Px(4);
            int cw = Ui.Px(CardW), ch = Ui.Px(CardH), gx = Ui.Px(GapX), gy = Ui.Px(GapY);
            int cols = Math.Max(1, (panelW - pad * 2 + gx) / (cw + gx));
            for (int i = 0; i < _cards.Count; i++)
            {
                int r = i / cols, c = i % cols;
                _cards[i].SetBounds(pad + c * (cw + gx), pad + r * (ch + gy), cw, ch);
            }
            int rows = _cards.Count == 0 ? 0 : (_cards.Count + cols - 1) / cols;
            _gridPanel.AutoScrollMinSize = new Size(0, rows == 0 ? 0 : rows * (ch + gy) + pad * 2);
            _emptyState.Visible = _cards.Count == 0;
            if (_emptyState.Visible)
                _emptyState.Bounds = new Rectangle(0, 0, Math.Max(Ui.Px(100), panelW), Math.Max(Ui.Px(120), _gridPanel.ClientSize.Height));
        }

        // ================= 自绘（侧栏 / 头部 / 底栏 / toast） =================

        private Bitmap _thumbBmp;
        private string _thumbId = "";

        private Bitmap SelectedCover(GameEntry sel)
        {
            if (sel == null) return null;
            if (_thumbId == sel.Id && _thumbBmp != null) return _thumbBmp;
            try { _thumbBmp?.Dispose(); } catch { }
            _thumbBmp = null;
            _thumbId = sel.Id;
            string path = string.IsNullOrEmpty(sel.CoverPath) ? GameConfigStore.CoverPath(sel.Id) : sel.CoverPath;
            _thumbBmp = LoadBitmap(path);
            return _thumbBmp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int w = ClientSize.Width, h = ClientSize.Height;
            int sb = Ui.Px(SidebarW);
            int bottom = Ui.Px(BottomBarH);
            int cx = sb + Ui.Px(28);

            // 背景：纵向渐变 + 两处柔和光晕
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Ui.BgTop, Ui.BgBottom, 90f))
                g.FillRectangle(bg, 0, 0, w, h);
            Ui.FillGlow(g, sb + Ui.Px(150), Ui.Px(0), Ui.Px(460), Ui.Px(210), Color.FromArgb(48, Ui.Accent));
            Ui.FillGlow(g, w - Ui.Px(100), h - bottom, Ui.Px(340), Ui.Px(190), Color.FromArgb(30, Ui.Accent2));

            // 侧栏（渐变底 + 右侧发丝线）
            using (var sbg = new LinearGradientBrush(new Rectangle(0, 0, sb, h), Ui.SidebarTop, Ui.SidebarBottom, 90f))
                g.FillRectangle(sbg, 0, 0, sb, h);
            using (var pen = new Pen(Color.FromArgb(78, 255, 255, 255), 1f))
                g.DrawLine(pen, sb, 0, sb, h);

            // 品牌：渐变圆角方块 logo + 名称 + 副标
            var logo = new RectangleF(Ui.Px(16), Ui.Px(16), Ui.Px(28), Ui.Px(28));
            Ui.FillRound(g, new RectangleF(logo.X, logo.Y + Ui.Px(2), logo.Width, logo.Height), Ui.Px(8), Color.FromArgb(80, 0, 0, 0));
            Ui.FillRoundGrad(g, logo, Ui.Px(8), Ui.Accent, Ui.Accent2, 55f);
            using (var f = Ui.Font(12f, true))
                Ui.DrawCentered(g, "AI", f, Color.White, logo);
            using (var f = Ui.Font(14.5f, true))
            using (var br = new SolidBrush(Ui.Text))
                g.DrawString("AI 游戏启动器", f, br, Ui.Px(52), Ui.Px(14));
            using (var f = Ui.Font(10.5f))
            using (var br = new SolidBrush(Ui.SubText))
                g.DrawString("AI 覆盖层 · 本地运行", f, br, Ui.Px(53), Ui.Px(35));

            // 侧栏底部说明
            using (var dot = new SolidBrush(Ui.Success))
                g.FillEllipse(dot, Ui.Px(17), h - Ui.Px(45), Ui.Px(6), Ui.Px(6));
            using (var f = Ui.Font(11f))
            using (var br = new SolidBrush(Ui.SubText))
            {
                g.DrawString("本地库 · 零侵入", f, br, Ui.Px(28), h - Ui.Px(49));
                g.DrawString("不往游戏目录写文件", f, br, Ui.Px(17), h - Ui.Px(29));
            }

            // 内容头：主题色竖条 + 标题 + 计数胶囊 + 副标题
            Ui.FillRoundGrad(g, new RectangleF(sb + Ui.Px(28), Ui.Px(56), Ui.Px(4), Ui.Px(26)), Ui.Px(2), Ui.Accent, Ui.Accent2, 90f);
            using (var fTitle = Ui.Font(22f, true))
            using (var br = new SolidBrush(Ui.Text))
            {
                g.DrawString("游戏库", fTitle, br, cx + Ui.Px(12), Ui.Px(52));
                float tw = g.MeasureString("游戏库", fTitle).Width;
                using (var f = Ui.Font(11f))
                {
                    string chip = _library.Games.Count + " 个游戏";
                    SizeF sz = g.MeasureString(chip, f);
                    var pr = new RectangleF(cx + Ui.Px(12) + tw + Ui.Px(10), Ui.Px(59), sz.Width + Ui.Px(18), Ui.Px(22));
                    Ui.FillRound(g, pr, pr.Height / 2f, Ui.Mix(Ui.Field, Ui.Accent, 0.18f));
                    Ui.DrawRound(g, pr, pr.Height / 2f, Ui.Mix(Ui.Border, Ui.Accent, 0.42f), 1f);
                    Ui.DrawCentered(g, chip, f, Ui.Mix(Ui.Text, Ui.Accent, 0.35f), pr);
                }
            }

            string sub = "还没有游戏 · 把游戏文件夹拖进来";
            if (_library.Games.Count > 0)
            {
                string lastLabel = null;
                string lastTime = "";
                for (int i = 0; i < _library.Games.Count; i++)
                {
                    GameEntry gg = _library.Games[i];
                    if (gg == null || string.IsNullOrEmpty(gg.LastPlayed)) continue;
                    if (string.CompareOrdinal(gg.LastPlayed, lastTime) > 0) { lastTime = gg.LastPlayed; lastLabel = gg.Label; }
                }
                sub = lastLabel != null ? "最近游玩：" + lastLabel : "把游戏文件夹拖进来添加更多游戏";
            }
            using (var f = Ui.Font(12f))
            using (var br = new SolidBrush(Ui.SubText))
                g.DrawString(sub, f, br, cx + Ui.Px(12), Ui.Px(95));

            // 底栏
            using (var bbg = new LinearGradientBrush(new Rectangle(sb, h - bottom, w - sb, bottom), Color.FromArgb(31, 34, 44), Color.FromArgb(25, 28, 36), 90f))
                g.FillRectangle(bbg, sb, h - bottom, w - sb, bottom);
            using (var pen = new Pen(Color.FromArgb(74, 255, 255, 255), 1f))
                g.DrawLine(pen, sb, h - bottom, w, h - bottom);

            GameEntry sel = SelectedEntry;
            if (sel != null)
            {
                int thW = Ui.Px(36), thH = Ui.Px(54);
                var tr = new RectangleF(cx, h - bottom + (bottom - thH) / 2f + Ui.Px(1), thW, thH);
                Bitmap cover = SelectedCover(sel);
                using (GraphicsPath p = Ui.RoundRect(tr, Ui.Px(7)))
                {
                    g.SetClip(p);
                    if (cover != null) g.DrawImage(cover, tr);
                    else
                    {
                        using (var b = new LinearGradientBrush(new RectangleF(tr.X - 1, tr.Y - 1, tr.Width + 2, tr.Height + 2), Ui.Mix(Ui.Field, Ui.Accent, 0.32f), Ui.Field, 45f))
                            g.FillRectangle(b, tr);
                    }
                    g.ResetClip();
                }
                Ui.DrawRound(g, tr, Ui.Px(7), Color.FromArgb(88, 255, 255, 255), 1f);

                float tx = tr.Right + Ui.Px(12);
                float maxTitle = Math.Max(Ui.Px(80), _btnAi.Left - Ui.Px(16) - tx);
                using (var f = Ui.Font(15.5f, true))
                using (var br = new SolidBrush(Ui.Text))
                    g.DrawString(Ellipsis(g, sel.Label, f, maxTitle), f, br, tx, h - bottom + Ui.Px(13));
                string info = (string.IsNullOrEmpty(sel.Key) ? "未识别适配器" : (string.IsNullOrEmpty(sel.Engine) ? sel.Key : sel.Engine + " · " + sel.Key))
                    + (string.IsNullOrEmpty(sel.LastPlayed) ? "" : " · 上次 " + sel.LastPlayed)
                    + " · " + sel.Path;
                using (var f = Ui.Font(11.5f))
                using (var br = new SolidBrush(Ui.SubText))
                    g.DrawString(Ellipsis(g, info, f, maxTitle), f, br, tx, h - bottom + Ui.Px(43));
            }
            else
            {
                using (var f = Ui.Font(13f))
                using (var br = new SolidBrush(Ui.SubText))
                    g.DrawString(_library.Games.Count == 0 ? "把游戏文件夹拖进窗口，自动识别引擎并开始" : "选一个游戏，然后点「启动游戏」", f, br, cx, h - bottom + Ui.Px(28));
            }

            // toast（玻璃胶囊 + 投影）
            if (!string.IsNullOrEmpty(_toastText))
            {
                using (var f = Ui.Font(12.5f))
                {
                    SizeF sz = g.MeasureString(_toastText, f);
                    float tw2 = sz.Width + Ui.Px(46), th2 = Ui.Px(36);
                    float tx2 = sb + (w - sb) / 2f - tw2 / 2f;
                    float ty2 = h - bottom - th2 - Ui.Px(14);
                    var tr = new RectangleF(tx2, ty2, tw2, th2);
                    Ui.FillRound(g, new RectangleF(tr.X + 2f, tr.Y + 3f, tr.Width, tr.Height), Ui.Px(18), Color.FromArgb(70, 0, 0, 0));
                    Ui.FillRound(g, tr, Ui.Px(18), Color.FromArgb(240, 34, 38, 50));
                    Ui.DrawRound(g, tr, Ui.Px(18), Ui.Mix(Ui.Border, Ui.Accent, 0.55f), 1f);
                    using (var dot = new SolidBrush(Ui.Success))
                        g.FillEllipse(dot, tr.X + Ui.Px(15), tr.Y + (tr.Height - Ui.Px(6)) / 2f, Ui.Px(6), Ui.Px(6));
                    using (var br = new SolidBrush(Ui.Text))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(_toastText, f, br, new RectangleF(tr.X + Ui.Px(28), tr.Y, tr.Width - Ui.Px(38), tr.Height), sf);
                }
            }

            // 外边框
            using (var pen = new Pen(Ui.Border, 1f))
                g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
        }

        private static string Ellipsis(Graphics g, string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (maxWidth <= 10) return "";
            if (g.MeasureString(text, font).Width <= maxWidth) return text;
            string t = text;
            while (t.Length > 1 && g.MeasureString(t + "…", font).Width > maxWidth) t = t.Substring(0, t.Length - 1);
            return t + "…";
        }

        // ================= 卡片 / 选择 =================

        private GameEntry SelectedEntry
        {
            get { return _library.Find(_selectedId); }
        }

        private static Bitmap LoadBitmap(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var tmp = new Bitmap(fs))
                    return new Bitmap(tmp);
            }
            catch { return null; }
        }

        private void RefreshCards()
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                CoverCard c = _cards[i];
                try { c.Parent?.Controls.Remove(c); c.Dispose(); } catch { }
            }
            _cards.Clear();

            for (int i = 0; i < _library.Games.Count; i++)
            {
                GameEntry e = _library.Games[i];
                if (e == null) continue;
                string cover = string.IsNullOrEmpty(e.CoverPath) ? GameConfigStore.CoverPath(e.Id) : e.CoverPath;
                var card = new CoverCard(e, LoadBitmap(cover));
                card.Selected = e.Id == _selectedId;
                card.Activated += OnCardActivated;
                card.DoubleActivated += OnCardDoubleActivated;
                card.DragEnter += OnDragEnter;
                card.DragDrop += OnDragDrop;
                card.MouseDown += OnFormMouseDown;
                _gridPanel.Controls.Add(card);
                _cards.Add(card);
            }
            _emptyState.BringToFront();
            RelayoutCards();
            UpdateButtons();
            Invalidate();
        }

        private void OnCardActivated(CoverCard card)
        {
            if (card == null || card.Entry == null) return;
            SelectEntry(card.Entry.Id);
        }

        private void OnCardDoubleActivated(CoverCard card)
        {
            if (card == null || card.Entry == null) return;
            SelectEntry(card.Entry.Id);
            LaunchSelected();
        }

        private void SelectEntry(string id)
        {
            _selectedId = id ?? "";
            for (int i = 0; i < _cards.Count; i++)
            {
                bool sel = _cards[i].Entry != null && _cards[i].Entry.Id == _selectedId;
                if (_cards[i].Selected != sel) { _cards[i].Selected = sel; _cards[i].Invalidate(); }
            }
            UpdateButtons();
            Invalidate();
        }

        private void UpdateButtons()
        {
            bool has = SelectedEntry != null;
            _btnLaunch.Enabled = has;
            _btnAi.Enabled = has;
            _btnAdapter.Enabled = has;
            _btnRemove.Enabled = has;
            _navAi.Enabled = has;
        }

        private void Toast(string msg)
        {
            _toastText = msg ?? "";
            _toastTimer.Stop();
            _toastTimer.Start();
            Invalidate();
        }

        // ================= 拖拽导入 / 文件夹导入 =================

        private void OnFormMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < Ui.Px(TopBarH))
            {
                Win32.ReleaseCapture();
                Win32.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                _emptyState.DragOverState = true;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            _emptyState.DragOverState = false;
            if (e.Data == null) return;
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null && paths.Length > 0) ImportPaths(paths);
        }

        private void OnImportClick()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择游戏文件夹（或游戏所在目录）";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog(this) == DialogResult.OK) ImportPaths(new[] { dlg.SelectedPath });
            }
        }

        private void ImportPaths(string[] paths)
        {
            string lastId = "";
            int ok = 0, failed = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrWhiteSpace(p)) continue;
                EngineInfo info;
                try { info = EngineDetector.Detect(p); }
                catch { failed++; continue; }
                if (!info.Recognized && string.IsNullOrEmpty(info.LaunchExe)) { failed++; continue; }
                GameEntry e = _library.AddFromInfo(info, p);
                if (e == null) { failed++; continue; }
                bool renamed = LabelEnricher.TryEnrich(e);
                CoverProvider.EnsureLocalCover(e, force: renamed);
                if (renamed) _library.Save();
                lastId = e.Id;
                ok++;
                TryFetchOnlineCover(e);
            }
            if (ok > 0)
            {
                _selectedId = lastId;
                RefreshCards();
                GameEntry sel = SelectedEntry;
                if (sel != null)
                    Toast(sel.Key == "" ? "已导入：" + sel.Label + "（未识别适配器，点「适配器」选择）" : "已导入：" + sel.Label + "（" + sel.Engine + "）");
            }
            else if (failed > 0)
            {
                Toast("没识别到游戏：需要含已知引擎特征或可执行文件");
            }
        }

        private async void TryFetchOnlineCover(GameEntry e)
        {
            string key = _appOptions != null ? _appOptions.SteamGridDbKey : "";
            if (string.IsNullOrWhiteSpace(key) || e == null) return;
            try
            {
                bool ok = await CoverProvider.TryFetchOnlineAsync(e, key);
                if (ok && !IsDisposed)
                {
                    RefreshCards();
                    if (SelectedEntry != null && SelectedEntry.Id == e.Id) SelectEntry(e.Id);
                }
            }
            catch { }
        }

        /// <summary>旧版 overlay.config.json 的 Game/GamePath 迁移进游戏库（空库时只做一次）。</summary>
        private void MigrateLegacyIfNeeded()
        {
            if (_library.Games.Count > 0) return;
            try
            {
                ChatUiSettings legacy = OverlayConfig.Load(OverlayConfig.DefaultPath);
                if (string.IsNullOrEmpty(legacy.Game) || string.IsNullOrEmpty(legacy.GamePath)) return;
                string p = legacy.GamePath;
                if (!Directory.Exists(p) && !File.Exists(p)) return;
                EngineInfo info = EngineDetector.Detect(p);
                GameEntry e = _library.AddFromInfo(info, p, legacy.Game);
                if (e == null) return;
                bool renamed = LabelEnricher.TryEnrich(e);
                if (!File.Exists(GameConfigStore.ConfigPath(e.Id)))
                {
                    ChatUiSettings seed = legacy.Clone();
                    seed.Game = "";
                    seed.GamePath = "";
                    seed.Normalize();
                    GameConfigStore.Save(e.Id, seed);
                }
                CoverProvider.EnsureLocalCover(e, force: renamed);
                _library.Save();
                _selectedId = e.Id;
            }
            catch { }
        }

        // ================= 启动 / 生命周期 =================

        private static string ComputeWindowHint(GameEntry e)
        {
            string t = e.Label ?? "";
            int cut = t.IndexOfAny(new[] { '～', '~' });
            if (cut >= 4) t = t.Substring(0, cut);
            t = t.Trim();
            if (t.Length > 12) t = t.Substring(0, 12);
            return t;
        }

        private void LaunchSelected()
        {
            GameEntry e = SelectedEntry;
            if (e == null) return;
            if (string.IsNullOrEmpty(e.Key))
            {
                Toast("这个游戏还没匹配适配器，先选一个适配器");
                PickAdapter(e, true);
                return;
            }
            if (string.IsNullOrEmpty(e.LaunchExe) || !File.Exists(e.LaunchExe))
            {
                Toast("找不到启动程序：请检查游戏目录，或在「适配器」里改路径");
                return;
            }

            Process proc;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = e.LaunchExe,
                    WorkingDirectory = Path.GetDirectoryName(e.LaunchExe) ?? e.Path,
                    UseShellExecute = false
                };
                proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                Toast("启动失败：" + ex.Message);
                return;
            }

            e.LastPlayed = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            _library.Save();

            int pid = 0;
            try { if (proc != null) pid = proc.Id; } catch { }

            HideToTray();

            try
            {
                _controller = new ChatOverlayController(e.Key,
                    string.IsNullOrEmpty(e.AdapterPath) ? e.Path : e.AdapterPath,
                    ComputeWindowHint(e), false,
                    GameConfigStore.ConfigPath(e.Id), GameConfigStore.MemoryPath(e.Id),
                    OnGameExited, ExitAll, pid);
                _controller.Start();
            }
            catch (Exception ex)
            {
                try { _controller?.Dispose(); } catch { }
                _controller = null;
                RestoreLauncher();
                Toast("启动 AI 覆盖层失败：" + ex.Message);
            }
        }

        private void EnsureTray()
        {
            if (_tray != null) return;
            _tray = new NotifyIcon();
            try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
            catch { _tray.Icon = SystemIcons.Application; }
            _tray.Text = "AI 游戏启动器";
            var menu = new ContextMenuStrip();
            menu.Items.Add("显示启动器", null, (s, e) => RestoreLauncher());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => ExitAll());
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (s, e) => RestoreLauncher();
        }

        private void HideToTray()
        {
            EnsureTray();
            _tray.Visible = true;
            Hide();
        }

        private void RestoreLauncher()
        {
            if (_tray != null) { try { _tray.Visible = false; } catch { } }
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        /// <summary>游戏进程退出（覆盖层回调）：回到启动器，而不是退出应用。</summary>
        private void OnGameExited()
        {
            _controller = null;
            RestoreLauncher();
            RefreshCards();
            if (!string.IsNullOrEmpty(_selectedId)) SelectEntry(_selectedId);
        }

        /// <summary>彻底退出（覆盖层「退出」菜单 / 托盘「退出」）。</summary>
        private void ExitAll()
        {
            _exiting = true;
            try { _controller?.Dispose(); } catch { }
            _controller = null;
            if (_tray != null) { try { _tray.Visible = false; } catch { } }
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && _controller != null && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _thumbBmp?.Dispose(); _thumbBmp = null; } catch { }
            try { _controller?.Dispose(); } catch { }
            _controller = null;
            if (_tray != null)
            {
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
                _tray = null;
            }
            base.OnFormClosed(e);
        }

        // ================= 设置 / 适配器 / 移除 =================

        private static Task<ChatTestResult> TestConnectionAsync(ChatUiSettings s)
        {
            var provider = new OpenAICompatibleProvider(s.ToProviderConfig());
            return provider.TestConnectionAsync(s.ToProviderConfig(), System.Threading.CancellationToken.None);
        }

        private void OpenAiSettings()
        {
            GameEntry e = SelectedEntry;
            if (e == null) { Toast("先选一个游戏"); return; }
            string id = e.Id;
            string label = e.Label;
            ChatUiSettings cfg = GameConfigStore.Load(id);
            var host = new NullGameHost(label);
            using (var f = new SettingsForm(cfg, host, TestConnectionAsync,
                () => GameConfigStore.ResetMemoryFile(id),
                s =>
                {
                    if (s == null) return;
                    s.Normalize();
                    GameConfigStore.Save(id, s);
                    Toast("已保存「" + label + "」的 AI 设置");
                }))
            {
                f.ShowDialog(this);
            }
        }

        private void OpenAppSettings()
        {
            using (var dlg = new LauncherSettingsForm(_appOptions.SteamGridDbKey))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _appOptions.SteamGridDbKey = dlg.SteamGridDbKey;
                _appOptions.Save();
                Toast(string.IsNullOrEmpty(_appOptions.SteamGridDbKey) ? "已保存启动器设置" : "已保存，正在用 SteamGridDB 抓封面…");
                if (!string.IsNullOrEmpty(_appOptions.SteamGridDbKey))
                {
                    for (int i = 0; i < _library.Games.Count; i++)
                        TryFetchOnlineCover(_library.Games[i]);
                }
            }
        }

        private void PickAdapter(GameEntry e, bool thenLaunch)
        {
            if (e == null) return;
            using (var dlg = new AdapterPickerForm(e.Key, string.IsNullOrEmpty(e.AdapterPath) ? e.Path : e.AdapterPath))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                e.Key = dlg.SelectedKey;
                e.AdapterPath = dlg.SelectedPath;
                if (string.IsNullOrEmpty(e.Engine) || e.Engine == "Unknown") e.Engine = "自定义适配器";
                _library.Save();
                RefreshCards();
                SelectEntry(e.Id);
                Toast("已为「" + e.Label + "」设置适配器：" + e.Key);
                if (thenLaunch) LaunchSelected();
            }
        }

        private void RemoveSelected()
        {
            GameEntry e = SelectedEntry;
            if (e == null) return;
            if (!ConfirmDialog.Ask(this, "移除游戏",
                "从游戏库移除「" + e.Label + "」？\n只会删除启动器里的条目和它的 AI 配置，不会删除游戏文件。",
                "移除", danger: true)) return;

            _library.Remove(e.Id);
            try
            {
                string dir = Path.Combine(GameLibrary.DataDir, e.Id);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                string cover = GameConfigStore.CoverPath(e.Id);
                if (File.Exists(cover)) File.Delete(cover);
            }
            catch { }
            _selectedId = "";
            RefreshCards();
            if (_library.Games.Count > 0) SelectEntry(_library.Games[0].Id);
            Toast("已移除「" + e.Label + "」（游戏文件未改动）");
        }
    }
}
