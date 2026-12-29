using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;
using AIGameChat.Adapters;

namespace AIGameChat.Overlay
{
    /// <summary>手动选适配器（自动识别没把握 / 需要覆盖时用）：选适配器 + 可改数据/存档路径。</summary>
    public sealed class AdapterPickerForm : Form
    {
        private const int W = 540;
        private const int H = 588;

        private readonly ListBox _list;
        private readonly UiTextBox _path;
        private readonly Label _lblPathHint;
        private readonly Label _lblError;
        private readonly UiButton _btnOk, _btnCancel, _btnClose;

        public string SelectedKey { get; private set; } = "";
        public string SelectedPath { get; private set; } = "";

        private void AttachPaint()
        {
            Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Ui.FillRoundGrad(g, new RectangleF(Ui.Px(13), Ui.Px(17), Ui.Px(3), Ui.Px(18)), Ui.Px(1.5f), Ui.Accent, Ui.Accent2, 90f);
                using (var pen = new Pen(Color.FromArgb(42, 46, 58), 1f))
                    g.DrawLine(pen, 0, Ui.Px(48), Width, Ui.Px(48));
                using (var pen = new Pen(Ui.Border, 1f))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };
        }

        public AdapterPickerForm(string currentKey, string currentPath)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            Font = Ui.Font(13f);
            ClientSize = new Size(Ui.Px(W), Ui.Px(H));
            AttachPaint();

            AddLabel("选择适配器", 24, 12, 16f, Ui.Text, bold: true);
            _btnClose = AddButton("×", W - 24 - 28, 9, 28, 28, small: true);
            _btnClose.Clicked += () => { DialogResult = DialogResult.Cancel; Close(); };

            Label sub = AddLabel("自动识别没把握时手动指定；不同适配器需要的路径见下方说明。", 24, 50, 11.5f, Ui.SubText);
            sub.AutoSize = false;
            sub.Size = new Size(Ui.Px(492), Ui.Px(20));

            // 列表：高度刚好放下全部适配器（10 项），避免出现原生白色滚动条
            _list = new ListBox
            {
                Location = new Point(Ui.Px(24), Ui.Px(80)),
                Size = new Size(Ui.Px(492), Ui.Px(324)),
                Font = Ui.Font(13f),
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Panel,
                ForeColor = Ui.Text,
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = Ui.Px(32)
            };
            for (int i = 0; i < AdapterRegistry.All.Count; i++) _list.Items.Add(AdapterRegistry.All[i]);
            _list.DrawItem += OnDrawItem;
            _list.SelectedIndexChanged += (s, e) => OnAdapterChanged();
            Controls.Add(_list);

            _lblPathHint = AddLabel("路径说明", 24, 418, 11.5f, Ui.SubText);

            _path = new UiTextBox { Location = new Point(Ui.Px(24), Ui.Px(442)), Size = new Size(Ui.Px(492), Ui.Px(34)) };
            _path.TextValue = currentPath ?? "";
            Controls.Add(_path);

            _lblError = AddLabel("", 24, 486, 11.5f, Ui.Danger);
            _lblError.AutoSize = false;
            _lblError.Size = new Size(Ui.Px(492), Ui.Px(22));

            _btnCancel = AddButton("取消", W - 24 - 100 - 12 - 110, 526, 100, 36);
            _btnCancel.Clicked += () => { DialogResult = DialogResult.Cancel; Close(); };
            _btnOk = AddButton("确定", W - 24 - 110, 526, 110, 36, accent: true);
            _btnOk.Clicked += OnOk;

            int sel = 0;
            if (!string.IsNullOrEmpty(currentKey))
            {
                for (int i = 0; i < _list.Items.Count; i++)
                {
                    GameAdapterInfo info = _list.Items[i] as GameAdapterInfo;
                    if (info != null && string.Equals(info.Key, currentKey, StringComparison.OrdinalIgnoreCase)) { sel = i; break; }
                }
            }
            _list.SelectedIndex = sel;
            OnAdapterChanged();

            MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && e.Y < Ui.Px(48))
                {
                    Win32.ReleaseCapture();
                    Win32.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                }
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
        }

        private Label AddLabel(string text, int x, int y, float px, Color? color = null, bool bold = false)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                Location = new Point(Ui.Px(x), Ui.Px(y)),
                Font = Ui.Font(px, bold),
                ForeColor = color ?? Ui.Text,
                BackColor = Color.Transparent
            };
            Controls.Add(l);
            return l;
        }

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

        private GameAdapterInfo CurrentInfo()
        {
            if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _list.Items.Count) return null;
            return _list.Items[_list.SelectedIndex] as GameAdapterInfo;
        }

        private void OnAdapterChanged()
        {
            GameAdapterInfo info = CurrentInfo();
            _lblPathHint.Text = info == null ? "" : "路径说明：" + info.PathLabel;
            _lblError.Text = "";
        }

        private void OnDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count) return;
            GameAdapterInfo info = _list.Items[e.Index] as GameAdapterInfo;
            if (info == null) return;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            // 列表底色（未选中行保持 Panel 底）
            using (var bg = new SolidBrush(Ui.Panel)) g.FillRectangle(bg, e.Bounds);
            var r = new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 2, e.Bounds.Width - 4, e.Bounds.Height - 4);
            if (sel)
            {
                Ui.FillRound(g, r, Ui.Px(7), Ui.Mix(Ui.Panel, Ui.Accent, 0.28f));
                Ui.DrawRound(g, r, Ui.Px(7), Ui.Mix(Ui.Border, Ui.Accent, 0.5f), 1f);
            }
            using (var fg = new SolidBrush(sel ? Ui.Text : Ui.Mix(Ui.Text, Ui.SubText, 0.22f)))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(info.Label, _list.Font, fg,
                    new RectangleF(e.Bounds.X + Ui.Px(16), e.Bounds.Y, e.Bounds.Width - Ui.Px(30), e.Bounds.Height), sf);
            }
        }

        private void OnOk()
        {
            GameAdapterInfo info = CurrentInfo();
            if (info == null) { _lblError.Text = "请先选一个适配器。"; return; }
            string path = (_path.TextValue ?? "").Trim();
            if (path.Length == 0) { _lblError.Text = "请填写路径：" + info.PathLabel; _path.FocusInput(); return; }
            SelectedKey = info.Key;
            SelectedPath = path;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>启动器级设置（目前只有 SteamGridDB key，可选）。</summary>
    public sealed class LauncherSettingsForm : Form
    {
        private const int W = 520;
        private const int H = 300;

        private readonly UiTextBox _key;
        private readonly UiButton _btnCancel, _btnSave, _btnClose;

        public string SteamGridDbKey { get; private set; } = "";

        private void AttachPaint()
        {
            Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Ui.FillRoundGrad(g, new RectangleF(Ui.Px(13), Ui.Px(17), Ui.Px(3), Ui.Px(18)), Ui.Px(1.5f), Ui.Accent, Ui.Accent2, 90f);
                using (var pen = new Pen(Color.FromArgb(42, 46, 58), 1f))
                    g.DrawLine(pen, 0, Ui.Px(48), Width, Ui.Px(48));
                using (var pen = new Pen(Ui.Border, 1f))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            };
        }

        public LauncherSettingsForm(string currentKey)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            Font = Ui.Font(13f);
            ClientSize = new Size(Ui.Px(W), Ui.Px(H));
            AttachPaint();

            AddLabel("启动器设置", 24, 12, 16f, Ui.Text, bold: true);
            _btnClose = AddButton("×", W - 24 - 28, 9, 28, 28, small: true);
            _btnClose.Clicked += () => { DialogResult = DialogResult.Cancel; Close(); };

            AddLabel("SteamGridDB API Key（可选）", 24, 60, 12.5f, Ui.Text);
            _key = new UiTextBox { Location = new Point(Ui.Px(24), Ui.Px(88)), Size = new Size(Ui.Px(472), Ui.Px(34)) };
            _key.TextValue = currentKey ?? "";
            Controls.Add(_key);

            Label hint = AddLabel("填了它，导入游戏时会尝试在线抓 600×900 竖版封面（steamgriddb.com 免费申请）。不填也能用：自动用 exe 图标或主色首字生成封面；在线抓取失败自动降级，不影响使用。",
                24, 134, 11.5f, Ui.SubText);
            hint.AutoSize = false;
            hint.Size = new Size(Ui.Px(472), Ui.Px(64));

            _btnCancel = AddButton("取消", W - 24 - 100 - 12 - 110, 244, 100, 36);
            _btnCancel.Clicked += () => { DialogResult = DialogResult.Cancel; Close(); };
            _btnSave = AddButton("保存", W - 24 - 110, 244, 110, 36, accent: true);
            _btnSave.Clicked += OnSave;

            MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && e.Y < Ui.Px(48))
                {
                    Win32.ReleaseCapture();
                    Win32.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                }
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
        }

        private Label AddLabel(string text, int x, int y, float px, Color? color = null, bool bold = false)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                Location = new Point(Ui.Px(x), Ui.Px(y)),
                Font = Ui.Font(px, bold),
                ForeColor = color ?? Ui.Text,
                BackColor = Color.Transparent
            };
            Controls.Add(l);
            return l;
        }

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

        private void OnSave()
        {
            SteamGridDbKey = (_key.TextValue ?? "").Trim();
            DialogResult = DialogResult.OK;
            Close();
        }
    }


    /// <summary>深色确认弹窗（替代系统 MessageBox，和整体深色风格一致）。</summary>
    public sealed class ConfirmDialog : Form
    {
        private readonly string _title;
        private readonly bool _danger;

        private ConfirmDialog(string title, string message, string okText, string cancelText, bool danger)
        {
            _title = title ?? "";
            _danger = danger;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            Font = Ui.Font(13f);

            int W = 460;
            Font mf = Ui.Font(12.5f);      // 生命周期跟随 Label（不能 using 掉）
            SizeF sz;
            using (var probe = new Bitmap(1, 1))
            using (var pg = Graphics.FromImage(probe))
                sz = pg.MeasureString(message ?? "", mf, Ui.Px(W - 56));
            int mhPx = Math.Max(Ui.Px(24), (int)Math.Ceiling(sz.Height) + Ui.Px(4));
            int mh = (int)Math.Ceiling(mhPx / Ui.S);   // 逻辑高度（后面统一用 Ui.Px 换算）
            int H = 60 + mh + 64;
            ClientSize = new Size(Ui.Px(W), Ui.Px(H));

            var lbl = new Label
            {
                Text = message ?? "",
                AutoSize = false,
                Location = new Point(Ui.Px(28), Ui.Px(56)),
                Size = new Size(Ui.Px(W - 56), Ui.Px(mh)),
                Font = mf,
                ForeColor = Ui.Mix(Ui.Text, Ui.SubText, 0.25f),
                BackColor = Color.Transparent
            };
            Controls.Add(lbl);

            int by = H - 36 - 22;
            UiButton cancel = AddButton(cancelText ?? "取消", W - 28 - 96 - 10 - 96, by, 96, 36, false, false);
            cancel.Clicked += () => { DialogResult = DialogResult.Cancel; Close(); };
            UiButton ok = AddButton(okText ?? "确定", W - 28 - 96, by, 96, 36, !danger, false);
            ok.Danger = danger;
            ok.Clicked += () => { DialogResult = DialogResult.OK; Close(); };

            MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && e.Y < Ui.Px(48))
                {
                    Win32.ReleaseCapture();
                    Win32.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                }
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
                else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
            };
            Paint += (s, e) =>
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Ui.FillRoundGrad(g, new RectangleF(Ui.Px(26), Ui.Px(24), Ui.Px(4), Ui.Px(20)), Ui.Px(2), _danger ? Ui.Danger : Ui.Accent, _danger ? Ui.Mix(Ui.Danger, Ui.Warn, 0.3f) : Ui.Accent2, 90f);
                using (var f = Ui.Font(15.5f, true))
                using (var br = new SolidBrush(Ui.Text))
                    g.DrawString(_title, f, br, Ui.Px(40), Ui.Px(20));
                using (var pen = new Pen(Ui.Border, 1f))
                    g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            };
        }

        private UiButton AddButton(string text, int x, int y, int w, int h, bool accent, bool small)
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

        /// <summary>弹出深色确认框：点确定返回 true。</summary>
        public static bool Ask(IWin32Window owner, string title, string message, string okText = "确定", bool danger = false, string cancelText = "取消")
        {
            using (var dlg = new ConfirmDialog(title, message, okText, cancelText, danger))
                return dlg.ShowDialog(owner) == DialogResult.OK;
        }
    }
}
