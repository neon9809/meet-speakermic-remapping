using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SpeakermicMapper
{
    /// <summary>Tray icon and per-user logon startup.</summary>
    internal sealed class TrayService : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _startupItem;
        private bool _disposed;

        public TrayService(Action showSettings, Action exit, Action<bool> startupChanged)
        {
            _statusItem = new ToolStripMenuItem("状态：正在启动");
            _statusItem.Enabled = false;

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("打开按键设置");
            settingsItem.Click += delegate { showSettings(); };

            _startupItem = new ToolStripMenuItem("开机自动启动");
            _startupItem.CheckOnClick = true;
            _startupItem.Click += delegate { startupChanged(_startupItem.Checked); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { exit(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settingsItem);
            menu.Items.Add(_startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = SystemIcons.Warning;
            _notifyIcon.Text = "Speakermic Mapper：正在启动";
            _notifyIcon.ContextMenuStrip = menu;
            _notifyIcon.Visible = true;
            _notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                    showSettings();
            };
            _notifyIcon.BalloonTipClicked += delegate { showSettings(); };
        }

        public void SetConnected(bool connected)
        {
            if (_disposed)
                return;
            _statusItem.Text = connected ? "状态：Speakermic 已连接" : "状态：等待 Speakermic";
            _notifyIcon.Icon = connected ? SystemIcons.Information : SystemIcons.Warning;
            _notifyIcon.Text = connected ? "Speakermic Mapper：已连接" : "Speakermic Mapper：等待设备";
        }

        public void SetStartupChecked(bool enabled)
        {
            if (!_disposed)
                _startupItem.Checked = enabled;
        }

        public void ShowBalloon(string title, string text)
        {
            if (!_disposed)
                _notifyIcon.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
    }

    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SpeakermicMapper";

        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                return key != null && key.GetValue(ValueName) != null;
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null)
                    throw new InvalidOperationException("无法打开当前用户的启动项注册表。");
                if (enabled)
                {
                    string command = "\"" + Application.ExecutablePath + "\" --startup";
                    key.SetValue(ValueName, command, RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
