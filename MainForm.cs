using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace SpeakermicMapper
{
    internal sealed class MainForm : Form
    {
        private sealed class KeyOption
        {
            public int VirtualKey;
            public string Label;
            public bool IsCustom;

            public override string ToString()
            {
                return Label;
            }
        }

        private const string ProjectUrl = "https://github.com/neon9809/meet-speakermic-remapping";
        private readonly bool _startHidden;
        private readonly MapperEngine _engine;
        private readonly TrayService _tray;
        private readonly Label _statusLabel;
        private readonly ComboBox[] _combos = new ComboBox[4];
        private readonly Button[] _captureButtons = new Button[4];
        private readonly KeyOption[] _customOptions = new KeyOption[4];
        private readonly int[] _keys = new int[4];
        private readonly NumericUpDown _doubleClickInterval;
        private readonly NumericUpDown _tripleClickInterval;
        private readonly CheckBox _startupCheck;
        private readonly TextBox _logText;
        private AppSettings _settings;
        private int _captureTarget;
        private bool _firstVisibility = true;
        private bool _reallyExit;
        private bool _changingStartup;
        private bool _suppressIntervalEvents;

        public MainForm(bool startHidden)
        {
            _startHidden = startHidden;
            _settings = SettingsManager.Load();
            _keys[0] = _settings.AnswerKey;
            _keys[1] = _settings.HangupKey;
            _keys[2] = _settings.AnswerTripleKey;
            _keys[3] = _settings.HangupTripleKey;
            for (int i = 0; i < _customOptions.Length; i++)
                _customOptions[i] = new KeyOption { IsCustom = true };

            Text = "Speakermic 按键映射";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(760, 690);
            MinimumSize = new Size(740, 650);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            Icon = SystemIcons.Information;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Dpi;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(14);
            root.ColumnCount = 1;
            root.RowCount = 8;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 166));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            Controls.Add(root);

            Label title = new Label();
            title.Text = "Speakermic 按键映射";
            title.Font = new Font(Font.FontFamily, 15F, FontStyle.Bold);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(title, 0, 0);

            Label deviceLabel = new Label();
            deviceLabel.Text = "仅适用于 Google Hangouts Meet Speakermic（18D1:8001），不支持其他麦克风";
            deviceLabel.ForeColor = Color.Firebrick;
            deviceLabel.Dock = DockStyle.Fill;
            deviceLabel.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(deviceLabel, 0, 1);

            _statusLabel = new Label();
            _statusLabel.Text = "● 正在启动…";
            _statusLabel.ForeColor = Color.DarkOrange;
            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(_statusLabel, 0, 2);

            TableLayoutPanel mappingCards = new TableLayoutPanel();
            mappingCards.Dock = DockStyle.Fill;
            mappingCards.ColumnCount = 2;
            mappingCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            mappingCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            mappingCards.Controls.Add(CreateMappingCard("原接听键", 0, 2), 0, 0);
            mappingCards.Controls.Add(CreateMappingCard("原挂断键", 1, 3), 1, 0);
            root.Controls.Add(mappingCards, 0, 3);

            GroupBox timingGroup = new GroupBox();
            timingGroup.Text = "手势时间窗口（修改后立即自动保存并生效）";
            timingGroup.Dock = DockStyle.Fill;
            root.Controls.Add(timingGroup, 0, 4);
            FlowLayoutPanel timingPanel = new FlowLayoutPanel();
            timingPanel.Dock = DockStyle.Fill;
            timingPanel.Padding = new Padding(12, 5, 8, 0);
            timingPanel.WrapContents = false;
            timingGroup.Controls.Add(timingPanel);
            _doubleClickInterval = CreateInterval(timingPanel, "双击：", 100, 3000, 50,
                _settings.DoubleClickMilliseconds);
            Label middleLabel = TimingLabel("毫秒　　三击：");
            timingPanel.Controls.Add(middleLabel);
            _tripleClickInterval = CreateInterval(timingPanel, "", 300, 5000, 100,
                _settings.TripleClickMilliseconds);
            timingPanel.Controls.Add(TimingLabel("毫秒"));

            _startupCheck = new CheckBox();
            _startupCheck.Text = "登录 Windows 时自动启动（在系统托盘后台运行）";
            _startupCheck.Dock = DockStyle.Fill;
            _startupCheck.CheckedChanged += OnStartupCheckChanged;
            root.Controls.Add(_startupCheck, 0, 5);

            GroupBox logGroup = new GroupBox();
            logGroup.Text = "运行记录";
            logGroup.Dock = DockStyle.Fill;
            root.Controls.Add(logGroup, 0, 6);
            _logText = new TextBox();
            _logText.Dock = DockStyle.Fill;
            _logText.Multiline = true;
            _logText.ReadOnly = true;
            _logText.ScrollBars = ScrollBars.Vertical;
            _logText.BackColor = Color.White;
            _logText.Font = new Font("Consolas", 9F);
            logGroup.Controls.Add(_logText);

            FlowLayoutPanel bottom = new FlowLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.FlowDirection = FlowDirection.RightToLeft;
            bottom.WrapContents = false;
            Button exitButton = BottomButton("退出程序", ExitApplication);
            bottom.Controls.Add(exitButton);
            Button saveButton = BottomButton("保存并应用", SaveSettings);
            bottom.Controls.Add(saveButton);
            Button defaultsButton = BottomButton("恢复默认", RestoreDefaults);
            bottom.Controls.Add(defaultsButton);
            LinkLabel projectLink = new LinkLabel();
            projectLink.Text = "Neon · neon9809/meet-speakermic-remapping";
            projectLink.AutoSize = true;
            projectLink.Margin = new Padding(3, 9, 20, 3);
            projectLink.Links.Add(0, projectLink.Text.Length, ProjectUrl);
            projectLink.LinkClicked += delegate(object sender, LinkLabelLinkClickedEventArgs e)
            {
                Process.Start((string)e.Link.LinkData);
            };
            bottom.Controls.Add(projectLink);
            root.Controls.Add(bottom, 0, 7);

            for (int i = 0; i < _combos.Length; i++)
                SelectKey(i, _keys[i]);
            UpdateCaptureButtons();

            _engine = new MapperEngine(_settings);
            _engine.ConnectionChanged += OnConnectionChanged;
            _engine.LogReceived += OnLogReceived;
            _engine.FatalError += OnFatalError;
            _doubleClickInterval.ValueChanged += OnIntervalChanged;
            _tripleClickInterval.ValueChanged += OnIntervalChanged;
            _tray = new TrayService(ShowFromTray, ExitApplication, SetStartupState);
            RefreshStartupState();

            Log("默认：接听键播放／暂停，挂断键扬声器静音；三击均为 Enter。");
            Log("三击提交（保持释放后延迟 1 秒）；双击保持，再按解除；解除后连按两下也可提交。");
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && _firstVisibility)
            {
                _firstVisibility = false;
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _engine.Start();
            if (_startHidden)
                _tray.ShowBalloon("Speakermic Mapper 正在后台运行", "单击托盘图标打开按键设置。");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }
            _engine.Dispose();
            _tray.Dispose();
            base.OnFormClosing(e);
        }

        private GroupBox CreateMappingCard(string title, int singleTarget, int tripleTarget)
        {
            GroupBox group = new GroupBox();
            group.Text = title;
            group.Dock = DockStyle.Fill;
            group.Padding = new Padding(8);

            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.ColumnCount = 3;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            table.RowCount = 3;
            for (int i = 0; i < 3; i++)
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            group.Controls.Add(table);

            table.Controls.Add(CardLabel("单击映射"), 0, 0);
            _combos[singleTarget] = CreateKeyCombo(_customOptions[singleTarget]);
            _captureButtons[singleTarget] = CaptureButton(singleTarget);
            table.Controls.Add(_combos[singleTarget], 1, 0);
            table.Controls.Add(_captureButtons[singleTarget], 2, 0);
            int singleIndex = singleTarget;
            _combos[singleTarget].SelectedIndexChanged += delegate { OnKeyOptionSelected(singleIndex); };

            table.Controls.Add(CardLabel("双击保持"), 0, 1);
            Label doubleHint = CardLabel("保持单击键；再按释放");
            doubleHint.ForeColor = Color.Gray;
            table.Controls.Add(doubleHint, 1, 1);
            table.SetColumnSpan(doubleHint, 2);

            table.Controls.Add(CardLabel("三击映射"), 0, 2);
            _combos[tripleTarget] = CreateKeyCombo(_customOptions[tripleTarget]);
            _captureButtons[tripleTarget] = CaptureButton(tripleTarget);
            table.Controls.Add(_combos[tripleTarget], 1, 2);
            table.Controls.Add(_captureButtons[tripleTarget], 2, 2);
            int tripleIndex = tripleTarget;
            _combos[tripleTarget].SelectedIndexChanged += delegate { OnKeyOptionSelected(tripleIndex); };
            return group;
        }

        private static Label CardLabel(string text)
        {
            Label label = new Label();
            label.Text = text;
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Margin = new Padding(0);
            return label;
        }

        private Button CaptureButton(int target)
        {
            Button button = new Button();
            button.Text = "捕获";
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(4, 2, 0, 2);
            button.Click += delegate { BeginCapture(target); };
            return button;
        }

        private static Button BottomButton(string text, Action action)
        {
            Button button = new Button();
            button.Text = text;
            button.AutoSize = true;
            button.Click += delegate { action(); };
            return button;
        }

        private static Label TimingLabel(string text)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Margin = new Padding(4, 7, 3, 3);
            return label;
        }

        private static NumericUpDown CreateInterval(FlowLayoutPanel panel, string labelText,
            int minimum, int maximum, int increment, int value)
        {
            if (labelText.Length != 0)
                panel.Controls.Add(TimingLabel(labelText));
            NumericUpDown numeric = new NumericUpDown();
            numeric.Minimum = minimum;
            numeric.Maximum = maximum;
            numeric.Increment = increment;
            numeric.Width = 72;
            numeric.Value = value;
            panel.Controls.Add(numeric);
            return numeric;
        }

        private static ComboBox CreateKeyCombo(KeyOption custom)
        {
            ComboBox combo = new ComboBox();
            combo.Dock = DockStyle.Fill;
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.Margin = new Padding(3, 3, 3, 3);
            int[] standardKeys = {
                0xB3, 0xAD, 0xAF, 0xAE, 0xB0, 0xB1, 0xB2,
                0x0D, 0x12, 0x11, 0x10, 0x20, 0x09, 0x1B, 0x2C,
                0x7C, 0x7D, 0x7E, 0x7F, 0x80, 0x81,
                0x82, 0x83, 0x84, 0x85, 0x86, 0x87
            };
            for (int i = 0; i < standardKeys.Length; i++)
            {
                combo.Items.Add(new KeyOption
                {
                    VirtualKey = standardKeys[i],
                    Label = KeyNames.DisplayName(standardKeys[i])
                });
            }
            custom.Label = "自定义按键";
            combo.Items.Add(custom);
            return combo;
        }

        private void OnKeyOptionSelected(int target)
        {
            KeyOption option = _combos[target].SelectedItem as KeyOption;
            if (option == null)
                return;
            _keys[target] = option.VirtualKey;
            if (_captureTarget != 0)
            {
                _captureTarget = 0;
                UpdateCaptureButtons();
            }
        }

        private void SelectKey(int target, int virtualKey)
        {
            foreach (KeyOption option in _combos[target].Items)
            {
                if (!option.IsCustom && option.VirtualKey == virtualKey)
                {
                    _combos[target].SelectedItem = option;
                    _keys[target] = virtualKey;
                    return;
                }
            }
            SetCustomKey(target, virtualKey);
        }

        private void SetCustomKey(int target, int virtualKey)
        {
            KeyOption custom = _customOptions[target];
            custom.VirtualKey = virtualKey;
            custom.Label = "自定义：" + KeyNames.DisplayName(virtualKey);
            int index = _combos[target].Items.IndexOf(custom);
            _combos[target].Items[index] = custom;
            _combos[target].SelectedItem = custom;
            _keys[target] = virtualKey;
        }

        private void BeginCapture(int target)
        {
            int requested = target + 1;
            _captureTarget = _captureTarget == requested ? 0 : requested;
            UpdateCaptureButtons();
        }

        private bool TryCapture(Keys keyData)
        {
            if (_captureTarget == 0)
                return false;
            Keys keyCode = keyData & Keys.KeyCode;
            int virtualKey = (int)keyCode;
            if (virtualKey <= 0 || virtualKey > 0xFE)
                return true;

            int target = _captureTarget - 1;
            _captureTarget = 0;
            SetCustomKey(target, virtualKey);
            UpdateCaptureButtons();
            return true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (TryCapture(keyData))
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (TryCapture(e.KeyData))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        private void UpdateCaptureButtons()
        {
            for (int i = 0; i < _combos.Length; i++)
            {
                _captureButtons[i].Text = _captureTarget == i + 1 ? "取消" : "捕获";
                _combos[i].Enabled = _captureTarget != i + 1;
            }
        }

        private void SaveSettings()
        {
            _captureTarget = 0;
            UpdateCaptureButtons();
            AppSettings updated = new AppSettings
            {
                AnswerKey = _keys[0],
                HangupKey = _keys[1],
                AnswerTripleKey = _keys[2],
                HangupTripleKey = _keys[3],
                DoubleClickMilliseconds = (int)_doubleClickInterval.Value,
                TripleClickMilliseconds = (int)_tripleClickInterval.Value
            };
            try
            {
                SettingsManager.Save(updated);
                _settings = updated;
                _engine.UpdateSettings(updated);
                Log("按键映射已保存并应用。");
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置保存失败：\r\n" + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RestoreDefaults()
        {
            SelectKey(0, NativeMethods.VK_MEDIA_PLAY_PAUSE);
            SelectKey(1, NativeMethods.VK_VOLUME_MUTE);
            SelectKey(2, 0x0D);
            SelectKey(3, 0x0D);
            _suppressIntervalEvents = true;
            _doubleClickInterval.Value = 500;
            _tripleClickInterval.Value = 1300;
            _suppressIntervalEvents = false;
            SaveSettings();
        }

        private void OnIntervalChanged(object sender, EventArgs e)
        {
            if (_suppressIntervalEvents)
                return;
            try
            {
                AppSettings updated = _settings.Clone();
                updated.DoubleClickMilliseconds = (int)_doubleClickInterval.Value;
                updated.TripleClickMilliseconds = (int)_tripleClickInterval.Value;
                SettingsManager.Save(updated);
                _settings = updated;
                _engine.UpdateSettings(updated);
                Log("时间窗口已自动保存：双击 " + updated.DoubleClickMilliseconds +
                    " 毫秒，三击 " + updated.TripleClickMilliseconds + " 毫秒。");
            }
            catch (Exception ex)
            {
                MessageBox.Show("时间窗口保存失败：\r\n" + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnStartupCheckChanged(object sender, EventArgs e)
        {
            if (!_changingStartup)
                SetStartupState(_startupCheck.Checked);
        }

        private void SetStartupState(bool enabled)
        {
            try
            {
                StartupManager.SetEnabled(enabled);
                _changingStartup = true;
                _startupCheck.Checked = enabled;
                _tray.SetStartupChecked(enabled);
                _changingStartup = false;
                Log(enabled ? "已开启开机自动启动。" : "已关闭开机自动启动。");
            }
            catch (Exception ex)
            {
                _changingStartup = false;
                RefreshStartupState();
                MessageBox.Show("启动项设置失败：\r\n" + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RefreshStartupState()
        {
            try
            {
                bool enabled = StartupManager.IsEnabled();
                _changingStartup = true;
                _startupCheck.Checked = enabled;
                _tray.SetStartupChecked(enabled);
                _changingStartup = false;
            }
            catch (Exception ex)
            {
                _changingStartup = false;
                Log("无法读取启动项：" + ex.Message);
            }
        }

        private void OnConnectionChanged(bool connected, string detail)
        {
            RunOnUi(delegate
            {
                _statusLabel.Text = connected ? "● Speakermic 已连接，映射已生效" : "● 等待 Speakermic 连接";
                _statusLabel.ForeColor = connected ? Color.ForestGreen : Color.DarkOrange;
                _tray.SetConnected(connected);
            });
        }

        private void OnLogReceived(string message)
        {
            RunOnUi(delegate { Log(message); });
        }

        private void OnFatalError(string message)
        {
            RunOnUi(delegate
            {
                Log("运行错误：" + message);
                _statusLabel.Text = "● 运行错误，请查看记录";
                _statusLabel.ForeColor = Color.Firebrick;
                MessageBox.Show("运行错误：\r\n" + message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            });
        }

        private void RunOnUi(Action action)
        {
            if (IsDisposed || Disposing)
                return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); }
                catch (InvalidOperationException) { }
            }
            else
            {
                action();
            }
        }

        private void Log(string message)
        {
            if (_logText.TextLength > 30000)
                _logText.Text = _logText.Text.Substring(10000);
            _logText.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
        }

        private void ShowFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitApplication()
        {
            if (_reallyExit)
                return;
            _reallyExit = true;
            _captureTarget = 0;
            _engine.Dispose();
            _tray.Dispose();
            Close();
        }
    }
}
