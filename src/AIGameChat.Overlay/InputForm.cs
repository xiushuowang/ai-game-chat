using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// 输入条（回车/点 hint 后弹出）：圆角深色条 + 无边框输入 + 主按钮，贴游戏窗口底部居中。
    /// 三态：可发送 / 等待回复（按钮变「取消」）/ 未配置（按钮变「去设置」）。
    /// Enter 发送、Esc 取消/关闭。
    /// </summary>
    public sealed class InputForm : Form
    {
        private readonly TextBox _text = new TextBox();
        private readonly UiButton _btn = new UiButton();
        private readonly Label _placeholder = new Label();

        private Action<string> _onSubmit;
        private Action _onCancel;
        private Action _onOpenSettings;

        private bool _waiting;
        private bool _configured;
        private bool _closing;
        private string _speaker = "";

        public InputForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            Size = new Size(Ui.Px(620), Ui.Px(54));

            _text.BorderStyle = BorderStyle.None;
            _text.BackColor = Ui.Bg;
            _text.ForeColor = Ui.Text;
            _text.Font = Ui.Font(14f);
            _text.KeyDown += OnTextKeyDown;

            _btn.Accent = true;
            _btn.Radius = Ui.Px(10);
            _btn.Clicked += OnButtonClick;
            Controls.Add(_text);
            Controls.Add(_btn);

            // 自绘占位提示（WinForms 的 PlaceholderText 走 cue banner，聚焦即隐藏，这里统一用 Label 叠在输入框上）
            _placeholder.AutoSize = false;
            _placeholder.BackColor = Ui.Bg;
            _placeholder.ForeColor = Color.FromArgb(118, 126, 144);
            _placeholder.Font = Ui.Font(14f);
            _placeholder.TextAlign = ContentAlignment.MiddleLeft;
            _placeholder.Visible = false;
            _placeholder.Cursor = Cursors.IBeam;
            _placeholder.MouseDown += (s, e) => { if (!_waiting) _text.Focus(); };
            Controls.Add(_placeholder);
            _placeholder.BringToFront();

            _text.TextChanged += (s, e) => UpdatePlaceholder();
            _text.GotFocus += (s, e) => UpdatePlaceholder();
            _text.LostFocus += (s, e) => UpdatePlaceholder();

            Resize += (s, e) => { LayoutChildren(); ApplyRegion(); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseInput(); }
            };
        }

        private void LayoutChildren()
        {
            int pad = Ui.Px(16);
            int btnW = Ui.Px(88), btnH = Ui.Px(36);
            _btn.Size = new Size(btnW, btnH);
            _btn.Location = new Point(Width - pad - btnW, (Height - btnH) / 2);
            _text.Location = new Point(Ui.Px(22), (Height - _text.Height) / 2);
            _text.Width = Math.Max(80, _btn.Left - Ui.Px(14) - _text.Left);
            _placeholder.Location = _text.Location;
            _placeholder.Size = _text.Size;
        }

        private void UpdatePlaceholder()
        {
            _placeholder.Visible = string.IsNullOrEmpty(_text.Text) && !_text.Focused && Visible;
        }

        private void ApplyRegion()
        {
            using (var path = Ui.RoundRect(new RectangleF(0, 0, Width, Height), Ui.Px(14)))
                Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var br = new SolidBrush(Ui.Bg)) e.Graphics.FillRectangle(br, ClientRectangle);
            Ui.DrawRound(e.Graphics, r, Ui.Px(14), Color.FromArgb(74, 82, 104), 1.2f);
            using (var pen = new Pen(Color.FromArgb(32, 36, 46), 1f))
                e.Graphics.DrawLine(pen, Ui.Px(18), Ui.Px(9), Ui.Px(18), Height - Ui.Px(9));
        }

        public void Open(string speaker, bool configured, bool waiting, ScreenRect anchor, Action<string> onSubmit, Action onCancel, Action onOpenSettings)
        {
            _speaker = speaker ?? "";
            _configured = configured;
            _waiting = waiting;
            _onSubmit = onSubmit;
            _onCancel = onCancel;
            _onOpenSettings = onOpenSettings;
            _closing = false;

            _text.Text = "";
            _text.ReadOnly = waiting;
            _placeholder.Text = string.IsNullOrEmpty(_speaker)
                ? "说点什么…（Enter 发送 / Esc 取消）"
                : "对" + _speaker + "说点什么…（Enter 发送 / Esc 取消）";
            RefreshButton();

            ScreenRect a = anchor;
            if (a.IsEmpty) a = new ScreenRect(0, 0, Screen.PrimaryScreen.WorkingArea.Width, Screen.PrimaryScreen.WorkingArea.Height);
            int x = a.X + (a.Width - Width) / 2;
            int y = a.Bottom - Height - 40;
            Rectangle wa = Screen.FromPoint(new Point(a.X + a.Width / 2, a.Y + a.Height / 2)).WorkingArea;
            if (x < wa.Left) x = wa.Left;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (y < wa.Top) y = wa.Top;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            Location = new Point(x, y);

            LayoutChildren();
            ApplyRegion();

            Show();
            Activate();
            BringToFront();
            if (!_waiting) { _text.Focus(); _text.SelectAll(); }
        }

        public void SetWaiting(bool waiting)
        {
            _waiting = waiting;
            _text.ReadOnly = waiting;
            RefreshButton();
        }

        private void RefreshButton()
        {
            if (_waiting) _btn.SetText("取消");
            else if (!_configured) _btn.SetText("去设置");
            else _btn.SetText("发送");
        }

        private void OnTextKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                if (_waiting) CloseInput();
                else if (_configured) TrySubmit();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CloseInput();
            }
        }

        private void OnButtonClick()
        {
            if (_waiting) { CloseInput(); return; }
            if (!_configured) { CloseInput(); _onOpenSettings?.Invoke(); return; }
            TrySubmit();
        }

        private void TrySubmit()
        {
            string text = (_text.Text ?? "").Trim();
            if (text.Length == 0) return;
            _text.Text = "";
            string cb = text;
            CloseInput(silent: true);
            _onSubmit?.Invoke(cb);
        }

        /// <summary>关闭输入框（不触发取消回调），等待态下由控制器决定是否取消请求。</summary>
        public void CloseInput(bool silent = false)
        {
            if (_closing) return;
            _closing = true;
            bool wasWaiting = _waiting;
            Hide();
            if (!silent && wasWaiting) _onCancel?.Invoke();
        }
    }
}
