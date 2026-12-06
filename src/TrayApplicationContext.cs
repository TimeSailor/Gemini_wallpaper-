using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GeminiWallpaperCompanion
{
    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private const int HotkeyId = 0x474D; // "GM"
        private const uint VkG = 0x47;
        public const string ShowSettingsMessageName = "GeminiWallpaperCompanion_WM_SHOW_SETTINGS";
        public const string ExitGracefullyMessageName = "GeminiWallpaperCompanion_WM_EXIT_GRACEFULLY";

        private sealed class MessageSinkWindow : NativeWindow, IDisposable
        {
            private readonly Action _onHotkey;
            private readonly Action _onShowSettings;
            private readonly Action _onExitGracefully;
            private readonly uint _showSettingsMsg;
            private readonly uint _exitGracefullyMsg;
            private bool _hotkeyRegistered = false;

            public MessageSinkWindow(uint showSettingsMsg, uint exitGracefullyMsg, Action onHotkey, Action onShowSettings, Action onExitGracefully)
            {
                _showSettingsMsg = showSettingsMsg;
                _exitGracefullyMsg = exitGracefullyMsg;
                _onHotkey = onHotkey;
                _onShowSettings = onShowSettings;
                _onExitGracefully = onExitGracefully;

                CreateParams cp = new CreateParams();
                cp.Caption = "GeminiWallpaperCompanion_Sink";
                CreateHandle(cp);
            }

            public void SetHotkeyEnabled(bool enabled)
            {
                if (Handle == IntPtr.Zero)
                {
                    return;
                }
                if (enabled && !_hotkeyRegistered)
                {
                    _hotkeyRegistered = NativeMethods.RegisterHotKey(
                        Handle,
                        HotkeyId,
                        NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
                        VkG);
                }
                else if (!enabled && _hotkeyRegistered)
                {
                    NativeMethods.UnregisterHotKey(Handle, HotkeyId);
                    _hotkeyRegistered = false;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
                {
                    if (_onHotkey != null)
                    {
                        _onHotkey();
                    }
                    return;
                }
                if (_showSettingsMsg != 0 && (uint)m.Msg == _showSettingsMsg)
                {
                    if (_onShowSettings != null)
                    {
                        _onShowSettings();
                    }
                    return;
                }
                if (_exitGracefullyMsg != 0 && (uint)m.Msg == _exitGracefullyMsg)
                {
                    if (_onExitGracefully != null)
                    {
                        _onExitGracefully();
                    }
                    return;
                }
                base.WndProc(ref m);
            }

            public void Dispose()
            {
                SetHotkeyEnabled(false);
                if (Handle != IntPtr.Zero)
                {
                    DestroyHandle();
                }
            }
        }

        private readonly AppConfig _config;
        private readonly string _configPath;
        private readonly GeminiTracker _tracker;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _programmaticIcon;
        private readonly IntPtr _programmaticIconHandle;
        private readonly MessageSinkWindow _sinkWindow;

        private ToolStripMenuItem _toggleMenuItem;
        private ToolStripMenuItem _smartModeMenuItem;
        private ToolStripMenuItem _autoStartMenuItem;
        private SettingsForm _settingsForm;
        private bool _exiting = false;

        public TrayApplicationContext(AppConfig config, string configPath, bool startSilent)
        {
            _config = config;
            _configPath = configPath;

            _tracker = new GeminiTracker(_config);
            _tracker.StatusChanged += OnTrackerStatusChanged;

            _programmaticIcon = CreateTrayIcon(out _programmaticIconHandle);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _programmaticIcon;
            _trayIcon.Text = "Gemini 壁纸伴侣";
            _trayIcon.Visible = true;
            _trayIcon.ContextMenuStrip = BuildContextMenu();
            _trayIcon.MouseDoubleClick += OnTrayDoubleClick;

            uint showMsg = NativeMethods.RegisterWindowMessage(ShowSettingsMessageName);
            uint exitMsg = NativeMethods.RegisterWindowMessage(ExitGracefullyMessageName);
            _sinkWindow = new MessageSinkWindow(showMsg, exitMsg, OnToggleWallpaper, ShowSettings, ExitAndRestore);
            _sinkWindow.SetHotkeyEnabled(_config.HotkeyEnabled);

            Application.ApplicationExit += OnApplicationExit;
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            SystemEvents.SessionEnding += OnSessionEnding;

            _tracker.SyncAll();
            UpdateTrayState();

            if (!startSilent)
            {
                ShowSettings();
            }
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenuRenderer();
            menu.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            menu.BackColor = Color.FromArgb(22, 27, 40);
            menu.ForeColor = UiTheme.TextPrimary;

            ToolStripMenuItem openItem = new ToolStripMenuItem("打开设置面板");
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowSettings(); };
            menu.Items.Add(openItem);

            ToolStripMenuItem pickItem = new ToolStripMenuItem("选择壁纸图片...");
            pickItem.Click += OnChooseImageFromTray;
            menu.Items.Add(pickItem);

            _toggleMenuItem = new ToolStripMenuItem("启用壁纸效果");
            _toggleMenuItem.CheckOnClick = false;
            _toggleMenuItem.Click += delegate { OnToggleWallpaper(); };
            menu.Items.Add(_toggleMenuItem);

            _smartModeMenuItem = new ToolStripMenuItem("光影护字模式（零闪烁 · 文字不透明）");
            _smartModeMenuItem.CheckOnClick = false;
            _smartModeMenuItem.Click += delegate
            {
                bool isSmart = string.Equals(_config.RenderMode, "SmartKey", StringComparison.OrdinalIgnoreCase);
                _config.RenderMode = isSmart ? "Translucent" : "SmartKey";
                _config.Save(_configPath);
                _tracker.UpdateConfig(_config);
                UpdateTrayState();
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.RefreshFromExternalChange();
                }
            };
            menu.Items.Add(_smartModeMenuItem);

            ToolStripMenuItem restoreItem = new ToolStripMenuItem("恢复 Gemini 原生外观");
            restoreItem.Click += delegate { OnRestoreNative(); };
            menu.Items.Add(restoreItem);

            _autoStartMenuItem = new ToolStripMenuItem("开机自动启动");
            _autoStartMenuItem.CheckOnClick = false;
            _autoStartMenuItem.Click += delegate
            {
                bool next = !AutoStartHelper.IsEnabled();
                AutoStartHelper.SetEnabled(next);
                UpdateTrayState();
                if (_settingsForm != null && !_settingsForm.IsDisposed)
                {
                    _settingsForm.RefreshFromExternalChange();
                }
            };
            menu.Items.Add(_autoStartMenuItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出并还原 Gemini");
            exitItem.Click += delegate { ExitAndRestore(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void ShowSettings()
        {
            if (_exiting)
            {
                return;
            }
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(
                    _config,
                    _configPath,
                    OnConfigChangedFromUi,
                    OnRestoreNative,
                    delegate { return _tracker.ConnectedWindowCount; });
                _settingsForm.Icon = _programmaticIcon;
            }
            if (!_settingsForm.Visible)
            {
                _settingsForm.Show();
            }
            if (_settingsForm.WindowState == FormWindowState.Minimized)
            {
                _settingsForm.WindowState = FormWindowState.Normal;
            }
            _settingsForm.Activate();
            _settingsForm.RefreshConnectionStatus();
        }

        private void OnTrayDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowSettings();
            }
        }

        private void OnChooseImageFromTray(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 Gemini 桌面端静态壁纸";
                dlg.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _config.ImagePath = dlg.FileName;
                    _config.Enabled = true;
                    _config.AddRecentImage(dlg.FileName);
                    _config.Save(_configPath);
                    _tracker.UpdateConfig(_config);
                    UpdateTrayState();
                    if (_settingsForm != null && !_settingsForm.IsDisposed)
                    {
                        _settingsForm.RefreshFromExternalChange();
                    }
                }
            }
        }

        private void OnConfigChangedFromUi(AppConfig updated)
        {
            _sinkWindow.SetHotkeyEnabled(updated.HotkeyEnabled);
            _tracker.UpdateConfig(updated);
            UpdateTrayState();
        }

        private void OnToggleWallpaper()
        {
            _config.Enabled = !_config.Enabled;
            _config.Save(_configPath);
            _tracker.UpdateConfig(_config);
            UpdateTrayState();
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.RefreshFromExternalChange();
            }
        }

        private void OnRestoreNative()
        {
            _config.Enabled = false;
            _config.Save(_configPath);
            _tracker.UpdateConfig(_config);
            _tracker.RestoreAll();
            UpdateTrayState();
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.RefreshFromExternalChange();
            }
        }

        private void OnTrackerStatusChanged(object sender, EventArgs e)
        {
            UpdateTrayState();
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.RefreshConnectionStatus();
            }
        }

        private void UpdateTrayState()
        {
            if (_toggleMenuItem != null)
            {
                _toggleMenuItem.Checked = _config.Enabled;
            }
            if (_smartModeMenuItem != null)
            {
                _smartModeMenuItem.Checked = string.Equals(_config.RenderMode, "SmartKey", StringComparison.OrdinalIgnoreCase);
            }
            if (_autoStartMenuItem != null)
            {
                _autoStartMenuItem.Checked = AutoStartHelper.IsEnabled();
            }

            string statusText = _config.Enabled
                ? (_tracker.ConnectedWindowCount > 0 ? "已连接 Gemini" : "等待 Gemini 启动")
                : "已暂停 (原生外观)";
            string tip = string.Format("Gemini 壁纸伴侣 - {0}", statusText);
            if (tip.Length > 63)
            {
                tip = tip.Substring(0, 63);
            }
            _trayIcon.Text = tip;
        }

        private void ExitAndRestore()
        {
            if (_exiting)
            {
                return;
            }
            _exiting = true;

            CleanupAll();
            ExitThread();
        }

        private void OnApplicationExit(object sender, EventArgs e)
        {
            CleanupAll();
        }

        private void OnProcessExit(object sender, EventArgs e)
        {
            CleanupAll();
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            CleanupAll();
        }

        private void CleanupAll()
        {
            try
            {
                Application.ApplicationExit -= OnApplicationExit;
                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
                SystemEvents.SessionEnding -= OnSessionEnding;
            }
            catch
            {
            }

            try
            {
                _tracker.RestoreAll();
                _tracker.Dispose();
            }
            catch
            {
            }

            try
            {
                _sinkWindow.Dispose();
            }
            catch
            {
            }

            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                try
                {
                    _settingsForm.AllowClose();
                    _settingsForm.Close();
                    _settingsForm.Dispose();
                }
                catch
                {
                }
            }

            try
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            catch
            {
            }

            if (_programmaticIcon != null)
            {
                _programmaticIcon.Dispose();
            }
            if (_programmaticIconHandle != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(_programmaticIconHandle);
            }
        }

        private static Icon CreateTrayIcon(out IntPtr hIcon)
        {
            using (Bitmap bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    using (GraphicsPath bgPath = CreateRoundedRect(new RectangleF(1, 1, 30, 30), 7))
                    using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                        new Rectangle(0, 0, 32, 32),
                        Color.FromArgb(24, 34, 62),
                        Color.FromArgb(52, 92, 196),
                        45f))
                    {
                        g.FillPath(bgBrush, bgPath);
                    }

                    // 4-point Gemini-inspired star
                    PointF[] star = new PointF[]
                    {
                        new PointF(16f, 5f),
                        new PointF(19f, 13f),
                        new PointF(27f, 16f),
                        new PointF(19f, 19f),
                        new PointF(16f, 27f),
                        new PointF(13f, 19f),
                        new PointF(5f, 16f),
                        new PointF(13f, 13f)
                    };
                    using (SolidBrush starBrush = new SolidBrush(Color.FromArgb(240, 246, 255)))
                    {
                        g.FillPolygon(starBrush, star);
                    }
                }

                hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
