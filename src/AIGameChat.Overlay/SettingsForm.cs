using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using AIGameChat.Core;

namespace AIGameChat.Overlay
{
    /// <summary>
    /// AI 设置页（全自绘深色风格，DPI 安全）：无边框 + 自定义标题栏（可拖动）。
    /// 内容：4 开关 / 6 预设 / 地址·模型·密钥 / 温度·Token·超时 / 回复篇幅 / 主题色 / 呼出键 /
    /// 测试连接 / 清空本档记忆 / 取消 / 保存并应用。
    /// </summary>
    public sealed class SettingsForm : Form
    {
        private const int W = 600;
        private const int H = 790;

        private readonly ChatUiSettings _draft;
        private readonly IGameHost _host;
        private readonly Func<ChatUiSettings, Task<ChatTestResult>> _testConnection;
        private readonly Action _resetMemory;
        private readonly Action<ChatUiSettings> _onSave;

        private UiToggle _tgEnabled, _tgStream, _tgProactive, _tgHint;
        private UiSegmented _segPreset, _segLength;
        private UiTextBox _tbUrl, _tbModel, _tbKey;
        private UiButton _btnToggleKey, _btnHotkey, _btnTest, _btnReset, _btnCancel, _btnSave, _btnClose;
        private UiStepper _stTemp, _stTokens, _stTimeout;
        private Label _lblLengthHint, _lblStatus, _lblHotkeyWarn;
        private readonly List<UiSwatch> _swatches = new List<UiSwatch>();

        private bool _suppressPreset;
        private bool _keyVisible;
        private bool _capturingHotkey;
        private string _theme;

        private static readonly (string Label, string Hex)[] ThemePresets =
        {
            ("透明", ""),
            ("粉", "#FFA8C6"),
            ("蓝", "#7FB3FF"),
            ("绿", "#86E0A8"),
            ("橙", "#FFC27F"),
            ("紫", "#C7A2FF"),
        };

        public SettingsForm(ChatUiSettings current, IGameHost host,
            Func<ChatUiSettings, Task<ChatTestResult>> testConnection, Action resetMemory, Action<ChatUiSettings> onSave)
        {
            _draft = current.Clone();
            _draft.Normalize();
            _theme = _draft.ThemeColor ?? "";
            _host = host;
            _testConnection = testConnection;
            _resetMemory = resetMemory;
            _onSave = onSave;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            DoubleBuffered = true;
            Font = Ui.Font(13f);
            ClientSize = new Size(Ui.Px(W), Ui.Px(H));

            BuildUi();
            LoadValues();
            UpdateThemeSwatches();
            UpdateHotkeyUi();

            MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && e.Y < Ui.Px(48))
                {
                    Win32.ReleaseCapture();
                    Win32.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN / HTCAPTION
                }
            };
            KeyDown += OnFormKeyDown;
        }

        // ================= 构建 =================

        private void BuildUi()
        {
            // 标题栏
            AddLabel("AI 角色扮演设置", 24, 12, 16f, Ui.Text, bold: true);
            _btnClose = AddButton("×", 600 - 24 - 28, 9, 28, 28, small: true);
            _btnClose.Clicked += Close;
            AddLabel("BYOK 模式 · API 密钥仅存于本机文件，不会写入游戏存档", 24, 56, 11f);

            _tgEnabled = AddToggle("启用 AI 对话", 24, 82, 270);
            _tgStream = AddToggle("流式打字显示", 310, 82, 270);
            _tgProactive = AddToggle("互动中主动说话", 24, 112, 270);
            _tgHint = AddToggle("显示呼出提示（hint）", 310, 112, 270);

            AddLabel("接口预设（支持云端与本地模型）", 24, 146, 11.5f);
            _segPreset = new UiSegmented
            {
                Location = new Point(Ui.Px(24), Ui.Px(166)),
                Size = new Size(Ui.Px(552), Ui.Px(34))
            };
            var presetNames = new string[ChatUiPresets.All.Count];
            for (int i = 0; i < presetNames.Length; i++) presetNames[i] = ChatUiPresets.All[i].Label;
            _segPreset.Options = presetNames;
            _segPreset.Changed += OnPresetChanged;
            Controls.Add(_segPreset);

            AddLabel("API 基础地址（OpenAI 兼容 Base URL）", 24, 212, 11.5f);
            _tbUrl = AddTextBox(24, 232, 552);

            AddLabel("模型名称（Model ID）", 24, 278, 11.5f);
            _tbModel = AddTextBox(24, 298, 552);

            AddLabel("API 密钥（本地 Ollama / LM Studio 可留空）", 24, 344, 11.5f);
            _tbKey = AddTextBox(24, 364, 438);
            _tbKey.UseSystemPasswordChar = true;
            _btnToggleKey = AddButton("显示密钥", 470, 364, 106, 36);
            _btnToggleKey.Clicked += () =>
            {
                _keyVisible = !_keyVisible;
                _tbKey.UseSystemPasswordChar = !_keyVisible;
                _btnToggleKey.SetText(_keyVisible ? "隐藏密钥" : "显示密钥");
            };

            AddLabel("温度（0.0~1.5）", 24, 414, 11.5f);
            AddLabel("最大 Token（64~1024）", 214, 414, 11.5f);
            AddLabel("超时秒数（5~90）", 404, 414, 11.5f);
            _stTemp = AddStepper(24, 434, 168, 0, 1.5, 0.1, 1);
            _stTokens = AddStepper(214, 434, 168, 64, 1024, 16, 0);
            _stTimeout = AddStepper(404, 434, 168, 5, 90, 1, 0);

            AddLabel("回复篇幅风格", 24, 484, 11.5f);
            _segLength = new UiSegmented
            {
                Location = new Point(Ui.Px(24), Ui.Px(504)),
                Size = new Size(Ui.Px(300), Ui.Px(32)),
                Options = new[] { "简洁", "自然", "详尽" }
            };
            _segLength.Changed += UpdateLengthHint;
            Controls.Add(_segLength);
            _lblLengthHint = AddLabel("", 24, 544, 11f);

            AddLabel("主题色（默认透明；可自定义字幕竖条与名字的颜色）", 24, 570, 11.5f);
            int sx = 24;
            for (int i = 0; i < ThemePresets.Length; i++)
            {
                string hex = ThemePresets[i].Hex;
                var sw = new UiSwatch
                {
                    Text = ThemePresets[i].Label,
                    TransparentStyle = string.IsNullOrEmpty(hex),
                    SwatchColor = string.IsNullOrEmpty(hex) ? Ui.Field : ColorTranslator.FromHtml(hex),
                    Location = new Point(Ui.Px(sx), Ui.Px(590)),
                    Size = new Size(Ui.Px(54), Ui.Px(30))
                };
                sw.Clicked += () => { _theme = hex; UpdateThemeSwatches(); };
                _swatches.Add(sw);
                Controls.Add(sw);
                sx += 62;
            }
            var customSw = new UiSwatch
            {
                Text = "自定义",
                TransparentStyle = true,
                SwatchColor = Ui.Field,
                Location = new Point(Ui.Px(sx), Ui.Px(590)),
                Size = new Size(Ui.Px(88), Ui.Px(30))
            };
            customSw.Clicked += PickCustomTheme;
            _swatches.Add(customSw);
            Controls.Add(customSw);

            AddLabel("呼出键（对话场景里按它呼出输入框；冲突时可改）", 24, 638, 11.5f);
            _btnHotkey = AddButton("", 24, 658, 300, 36);
            _btnHotkey.Clicked += BeginHotkeyCapture;
            _lblHotkeyWarn = AddLabel("", 336, 660, 10.5f, Ui.Warn);
            _lblHotkeyWarn.AutoSize = false;
            _lblHotkeyWarn.Size = new Size(Ui.Px(240), Ui.Px(34));

            _lblStatus = AddLabel("", 24, 706, 11f);
            _lblStatus.AutoSize = false;
            _lblStatus.Size = new Size(Ui.Px(552), Ui.Px(20));

            _btnTest = AddButton("测试连接", 24, 736, 104, 38);
            _btnReset = AddButton("清空本档记忆", 138, 736, 130, 38);
            _btnCancel = AddButton("取消", 340, 736, 88, 38);
            _btnSave = AddButton("保存并应用", 438, 736, 138, 38, accent: true);
            _btnTest.Clicked += async () => await OnTestAsync();
            _btnReset.Clicked += OnResetMemory;
            _btnCancel.Clicked += Close;
            _btnSave.Clicked += OnSave;
        }

        private Label AddLabel(string text, int x, int y, float px, Color? color = null, bool bold = false)
        {
            var l = new Label
            {
                Text = text, AutoSize = true, ForeColor = color ?? Ui.SubText, BackColor = Color.Transparent,
                Font = Ui.Font(px, bold), Location = new Point(Ui.Px(x), Ui.Px(y))
            };
            Controls.Add(l);
            return l;
        }

        private UiButton AddButton(string text, int x, int y, int w, int h, bool accent = false, bool small = false)
        {
            var b = new UiButton
            {
                Text = text, Accent = accent, Small = small,
                Location = new Point(Ui.Px(x), Ui.Px(y)), Size = new Size(Ui.Px(w), Ui.Px(h))
            };
            Controls.Add(b);
            return b;
        }

        private UiToggle AddToggle(string text, int x, int y, int w)
        {
            var t = new UiToggle
            {
                Text = text, Location = new Point(Ui.Px(x), Ui.Px(y)),
                Size = new Size(Ui.Px(w), Ui.Px(24))
            };
            Controls.Add(t);
            return t;
        }

        private UiTextBox AddTextBox(int x, int y, int w)
        {
            var t = new UiTextBox
            {
                Location = new Point(Ui.Px(x), Ui.Px(y)), Size = new Size(Ui.Px(w), Ui.Px(36))
            };
            Controls.Add(t);
            t.ApplyFont();
            return t;
        }

        private UiStepper AddStepper(int x, int y, int w, double min, double max, double step, int decimals)
        {
            var s = new UiStepper
            {
                Min = min, Max = max, Step = step, Decimals = decimals, Value = min,
                Location = new Point(Ui.Px(x), Ui.Px(y)), Size = new Size(Ui.Px(w), Ui.Px(36))
            };
            Controls.Add(s);
            return s;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Ui.FillRoundGrad(g, new RectangleF(Ui.Px(13), Ui.Px(17), Ui.Px(3), Ui.Px(18)), Ui.Px(1.5f), Ui.Accent, Ui.Accent2, 90f);
            using (var pen = new Pen(Color.FromArgb(42, 46, 58), 1f))
                g.DrawLine(pen, 0, Ui.Px(48), Width, Ui.Px(48));
            using (var pen = new Pen(Ui.Border, 1f))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        // ================= 取值 / 赋值 =================

        private void LoadValues()
        {
            _tgEnabled.Checked = _draft.Enabled;
            _tgStream.Checked = _draft.StreamEnabled;
            _tgProactive.Checked = _draft.ProactiveEnabled;
            _tgHint.Checked = _draft.ShowHint;

            int pi = 0;
            for (int i = 0; i < ChatUiPresets.All.Count; i++)
                if (ChatUiPresets.All[i].Id == _draft.Preset) { pi = i; break; }
            _suppressPreset = true;
            _segPreset.SelectedIndex = pi;
            _suppressPreset = false;

            _tbUrl.TextValue = _draft.BaseUrl;
            _tbModel.TextValue = _draft.Model;
            _tbKey.TextValue = _draft.ApiKey;

            _stTemp.Value = Clamp(_draft.Temperature, _stTemp.Min, _stTemp.Max);
            _stTokens.Value = Clamp(_draft.MaxTokens, _stTokens.Min, _stTokens.Max);
            _stTimeout.Value = Clamp(_draft.TimeoutSeconds, _stTimeout.Min, _stTimeout.Max);

            _segLength.SelectedIndex = _draft.LengthMode == "concise" ? 0 : (_draft.LengthMode == "detailed" ? 2 : 1);
            UpdateLengthHint();

            SetStatus("每个接口地址单独使用当前密钥；要清空密钥，请把密钥框清空后保存。", 0);
        }

        private static double Clamp(double v, double min, double max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private ChatUiSettings ReadUi()
        {
            ChatUiSettings s = _draft.Clone();
            s.Enabled = _tgEnabled.Checked;
            s.StreamEnabled = _tgStream.Checked;
            s.ProactiveEnabled = _tgProactive.Checked;
            s.ShowHint = _tgHint.Checked;
            int pi = _segPreset.SelectedIndex;
            s.Preset = (pi >= 0 && pi < ChatUiPresets.All.Count) ? ChatUiPresets.All[pi].Id : "custom";
            s.BaseUrl = _tbUrl.TextValue.Trim();
            s.Model = _tbModel.TextValue.Trim();
            s.ApiKey = _tbKey.TextValue.Trim();
            s.Temperature = (float)_stTemp.Value;
            s.MaxTokens = (int)Math.Round(_stTokens.Value);
            s.TimeoutSeconds = (int)Math.Round(_stTimeout.Value);
            s.LengthMode = _segLength.SelectedIndex == 0 ? "concise" : (_segLength.SelectedIndex == 2 ? "detailed" : "natural");
            s.ThemeColor = _theme;
            s.Hotkey = _draft.Hotkey;
            s.Normalize();
            return s;
        }

        // ================= 事件 =================

        private void OnPresetChanged()
        {
            if (_suppressPreset) return;
            int i = _segPreset.SelectedIndex;
            if (i < 0 || i >= ChatUiPresets.All.Count) return;
            ChatUiPreset p = ChatUiPresets.All[i];
            if (p.Id != "custom")
            {
                _tbUrl.TextValue = p.BaseUrl;
                _tbModel.TextValue = p.DefaultModel;
            }
            SetStatus("已切换预设：" + p.Label, 0);
        }

        private void UpdateLengthHint()
        {
            string mode = _segLength.SelectedIndex == 0 ? "concise" : (_segLength.SelectedIndex == 2 ? "detailed" : "natural");
            _lblLengthHint.Text = new ChatUiSettings { LengthMode = mode }.LengthHint();
        }

        private void PickCustomTheme()
        {
            using (var dlg = new ColorDialog { FullOpen = true })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _theme = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
                    UpdateThemeSwatches();
                }
            }
        }

        private void UpdateThemeSwatches()
        {
            for (int i = 0; i < _swatches.Count; i++)
            {
                UiSwatch sw = _swatches[i];
                if (i < ThemePresets.Length)
                {
                    string hex = ThemePresets[i].Hex;
                    sw.Selected = string.Equals(hex ?? "", _theme ?? "", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    bool preset = false;
                    for (int j = 0; j < ThemePresets.Length; j++)
                        if (string.Equals(ThemePresets[j].Hex, _theme, StringComparison.OrdinalIgnoreCase)) { preset = true; break; }
                    bool custom = !string.IsNullOrEmpty(_theme) && !preset;
                    sw.Selected = custom;
                    if (custom && _theme.StartsWith("#") && _theme.Length == 7)
                    {
                        try
                        {
                            sw.SwatchColor = ColorTranslator.FromHtml(_theme);
                            sw.TransparentStyle = false;
                            sw.Text = _theme;
                        }
                        catch { }
                    }
                    else
                    {
                        sw.SwatchColor = Ui.Field;
                        sw.TransparentStyle = true;
                        sw.Text = "自定义";
                    }
                }
                sw.Invalidate();
            }
        }

        private void BeginHotkeyCapture()
        {
            _capturingHotkey = true;
            _btnHotkey.SetText("请按下新的呼出键…（Esc 取消）");
            Focus();
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (_capturingHotkey)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Escape)
                {
                    _capturingHotkey = false;
                    UpdateHotkeyUi();
                    return;
                }
                int vk = e.KeyValue;
                if (KeyNames.IsModifier(vk)) return;
                _draft.Hotkey = KeyNames.FromVk(vk);
                _capturingHotkey = false;
                UpdateHotkeyUi();
                return;
            }
            if (e.KeyCode == Keys.Escape) { Close(); }
        }

        private void UpdateHotkeyUi()
        {
            _btnHotkey.SetText("当前呼出键：" + _draft.Hotkey + "（点击后按下新键）");
            string warn = "";
            if (_host != null && _host.OccupiedKeys != null)
            {
                for (int i = 0; i < _host.OccupiedKeys.Count; i++)
                {
                    if (string.Equals(_host.OccupiedKeys[i], _draft.Hotkey, StringComparison.OrdinalIgnoreCase))
                    {
                        warn = "本游戏常用按键含 " + _draft.Hotkey + "，建议改 F2 / Tab，或直接点 hint 呼出。";
                        break;
                    }
                }
            }
            _lblHotkeyWarn.Text = warn;
        }

        private async Task OnTestAsync()
        {
            if (_testConnection == null) return;
            ChatUiSettings s = ReadUi();
            if (string.IsNullOrWhiteSpace(s.BaseUrl) || string.IsNullOrWhiteSpace(s.Model))
            {
                SetStatus("请先填写接口地址和模型名称。", 2);
                return;
            }
            _btnTest.Enabled = false;
            _btnTest.SetText("测试中…");
            SetStatus("正在连接 AI 接口并发送测试请求…", 0);
            try
            {
                ChatTestResult r = await _testConnection(s);
                if (r != null && r.Success)
                    SetStatus("连接成功（耗时 " + r.LatencyMs + " ms），模型已就绪。", 1);
                else
                    SetStatus("连接失败：" + (r == null ? "未知错误" : (string.IsNullOrEmpty(r.Message) ? r.ErrorCode.ToString() : r.Message)), 2);
            }
            catch (Exception ex)
            {
                SetStatus("连接失败：" + ex.Message, 2);
            }
            finally
            {
                _btnTest.Enabled = true;
                _btnTest.SetText("测试连接");
            }
        }

        private void OnResetMemory()
        {
            if (_resetMemory == null) return;
            if (!ConfirmDialog.Ask(this, "清空对话记忆", "确定清空当前存档的 AI 对话记忆吗？此操作不会影响游戏本身。", "清空", danger: true)) return;
            try
            {
                _resetMemory();
                SetStatus("已清空当前存档的 AI 对话记忆。", 1);
            }
            catch (Exception ex)
            {
                SetStatus("清空失败：" + ex.Message, 2);
            }
        }

        private void OnSave()
        {
            ChatUiSettings s = ReadUi();
            _onSave?.Invoke(s);
            Close();
        }

        private void SetStatus(string msg, int kind)
        {
            if (_lblStatus == null) return;
            _lblStatus.Text = msg ?? "";
            _lblStatus.ForeColor = kind == 2 ? Ui.Danger : (kind == 1 ? Ui.Success : Ui.SubText);
        }
    }
}
