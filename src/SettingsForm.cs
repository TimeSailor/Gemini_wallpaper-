using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace GeminiWallpaperCompanion
{
    internal sealed class SettingsForm : Form
    {
        private sealed class LivePreviewCanvas : Control
        {
            private Bitmap _wallpaper;
            private bool _enabled = true;
            private bool _smartKey = true;
            private int _wallStrength = 92;
            private int _contrastGuard = 22;
            private int _opacity = 88;
            private int _sidebarOpacity = 85;
            private int _inputOpacity = 85;
            private bool _dragHighlight = false;

            public LivePreviewCanvas()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                BackColor = UiTheme.CardBg;
                AllowDrop = true;
            }

            public void SetDragHighlight(bool active)
            {
                if (_dragHighlight != active)
                {
                    _dragHighlight = active;
                    Invalidate();
                }
            }

            public void ClearPreview()
            {
                if (_wallpaper != null)
                {
                    _wallpaper.Dispose();
                    _wallpaper = null;
                }
                Invalidate();
            }

            public void UpdatePreviewState(Bitmap wallpaper, AppConfig cfg)
            {
                Bitmap old = _wallpaper;
                _wallpaper = wallpaper;
                if (old != null && old != wallpaper)
                {
                    old.Dispose();
                }
                if (cfg != null)
                {
                    _enabled = cfg.Enabled;
                    _smartKey = string.Equals(cfg.RenderMode, "SmartKey", StringComparison.OrdinalIgnoreCase);
                    _wallStrength = cfg.WallpaperStrengthPercent;
                    _contrastGuard = cfg.ContrastGuardPercent;
                    _opacity = cfg.OpacityPercent;
                    _sidebarOpacity = cfg.SidebarOpacityPercent;
                    _inputOpacity = cfg.InputBoxOpacityPercent;
                }
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                float sc = UiTheme.GetScale(g);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(UiTheme.CardBg);

                RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using (GraphicsPath clipPath = UiTheme.CreateRoundedRect(bounds, 10f * sc))
                {
                    Region oldClip = g.Clip;
                    g.SetClip(clipPath);

                    // 1. Base Gemini dark canvas
                    using (SolidBrush baseBrush = new SolidBrush(Color.FromArgb(15, 16, 20)))
                    {
                        g.FillRectangle(baseBrush, 0, 0, Width, Height);
                    }

                    // 2. Wallpaper layer
                    if (_enabled && _wallpaper != null)
                    {
                        if (_smartKey)
                        {
                            float effective = (_wallStrength / 100f) * (1f - _contrastGuard * 0.008f);
                            DrawBitmapWithOpacity(g, _wallpaper, new Rectangle(0, 0, Width, Height), effective);
                        }
                        else
                        {
                            g.DrawImage(_wallpaper, 0, 0, Width, Height);
                            int coverAlpha = (int)Math.Round(_opacity * 2.55);
                            using (SolidBrush veil = new SolidBrush(Color.FromArgb(coverAlpha, 15, 16, 20)))
                            {
                                g.FillRectangle(veil, 0, 0, Width, Height);
                            }
                        }
                    }

                    // 3. Mini Gemini UI mockup (DPI-scaled)
                    int sideW = (int)Math.Round(108f * sc);
                    int sideAlpha = !_enabled ? 255 : (_smartKey ? (int)Math.Round(_sidebarOpacity * 2.55) : (int)Math.Round(_opacity * 2.55));
                    using (SolidBrush sideBrush = new SolidBrush(Color.FromArgb(sideAlpha, 31, 31, 31)))
                    {
                        g.FillRectangle(sideBrush, 0, 0, sideW, Height);
                    }

                    int uiTextAlpha = (!_enabled || _smartKey) ? 255 : (int)Math.Round(_opacity * 2.55);

                    // Mini sidebar title + pill + items
                    using (SolidBrush starB = new SolidBrush(Color.FromArgb(uiTextAlpha, 110, 160, 255)))
                    {
                        g.FillEllipse(starB, 12f * sc, 12f * sc, 10f * sc, 10f * sc);
                    }
                    using (SolidBrush sideTitle = new SolidBrush(Color.FromArgb(uiTextAlpha, 232, 236, 244)))
                    {
                        g.FillRectangle(sideTitle, 28f * sc, 14f * sc, 44f * sc, 6f * sc);
                    }
                    using (GraphicsPath activePill = UiTheme.CreateRoundedRect(new RectangleF(10f * sc, 32f * sc, sideW - 20f * sc, 16f * sc), 8f * sc))
                    using (SolidBrush activeFill = new SolidBrush(Color.FromArgb(uiTextAlpha, 38, 56, 98)))
                    {
                        g.FillPath(activeFill, activePill);
                    }
                    for (int row = 0; row < 4; row++)
                    {
                        float rw = (52 + ((row * 17) % 24)) * sc;
                        using (SolidBrush lineB = new SolidBrush(Color.FromArgb((int)(uiTextAlpha * 0.72f), 205, 212, 224)))
                        {
                            g.FillRectangle(lineB, 14f * sc, (58f + row * 17f) * sc, rw, 5f * sc);
                        }
                    }

                    // Mini workspace title + input box
                    int mainX = sideW;
                    int mainW = Width - sideW;
                    using (Font miniTitleFont = new Font("Segoe UI", 10.5f, FontStyle.Regular))
                    {
                        Rectangle titleRect = new Rectangle(mainX, (int)Math.Round(28f * sc), mainW, (int)Math.Round(26f * sc));
                        TextRenderer.DrawText(
                            g,
                            "Where should we start?",
                            miniTitleFont,
                            titleRect,
                            Color.FromArgb(uiTextAlpha, 240, 244, 250),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    }

                    int boxW = (int)Math.Round(256f * sc);
                    int boxH = (int)Math.Round(38f * sc);
                    int boxX = mainX + (mainW - boxW) / 2;
                    int boxY = (int)Math.Round(60f * sc);
                    int inputAlpha = !_enabled ? 255 : (_smartKey ? (int)Math.Round(_inputOpacity * 2.55) : (int)Math.Round(_opacity * 2.55));
                    using (GraphicsPath boxPath = UiTheme.CreateRoundedRect(new RectangleF(boxX, boxY, boxW, boxH), 12f * sc))
                    using (SolidBrush boxFill = new SolidBrush(Color.FromArgb(inputAlpha, 30, 31, 33)))
                    using (Pen boxBorder = new Pen(Color.FromArgb(Math.Min(255, inputAlpha + 40), 68, 74, 88), 1f))
                    {
                        g.FillPath(boxFill, boxPath);
                        g.DrawPath(boxBorder, boxPath);
                    }

                    using (Font hintFont = new Font("Segoe UI", 8f, FontStyle.Regular))
                    {
                        TextRenderer.DrawText(
                            g,
                            "Ask Gemini",
                            hintFont,
                            new Rectangle(boxX + (int)Math.Round(14f * sc), boxY + (int)Math.Round(5f * sc), (int)Math.Round(130f * sc), (int)Math.Round(20f * sc)),
                            Color.FromArgb(uiTextAlpha, 180, 186, 198),
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    }

                    // Mini Chat / Task pills
                    using (GraphicsPath chatPill = UiTheme.CreateRoundedRect(new RectangleF(mainX + mainW / 2f - 44f * sc, 108f * sc, 40f * sc, 16f * sc), 8f * sc))
                    using (SolidBrush chatFill = new SolidBrush(Color.FromArgb(uiTextAlpha, 48, 46, 44)))
                    {
                        g.FillPath(chatFill, chatPill);
                    }
                    using (GraphicsPath taskPill = UiTheme.CreateRoundedRect(new RectangleF(mainX + mainW / 2f + 4f * sc, 108f * sc, 40f * sc, 16f * sc), 8f * sc))
                    using (SolidBrush taskFill = new SolidBrush(Color.FromArgb((int)(uiTextAlpha * 0.5f), 40, 44, 58)))
                    {
                        g.FillPath(taskFill, taskPill);
                    }

                    g.Clip = oldClip;
                }

                // Outer border / drag highlight
                if (_dragHighlight)
                {
                    using (GraphicsPath borderPath = UiTheme.CreateRoundedRect(bounds, 10f * sc))
                    using (Pen glowPen = new Pen(UiTheme.AccentBlue, 2f * sc))
                    {
                        glowPen.DashStyle = DashStyle.Dash;
                        g.DrawPath(glowPen, borderPath);
                    }
                }
                else
                {
                    using (GraphicsPath borderPath = UiTheme.CreateRoundedRect(bounds, 10f * sc))
                    using (Pen borderPen = new Pen(UiTheme.CardBorder, 1f))
                    {
                        g.DrawPath(borderPen, borderPath);
                    }
                }
            }

            private static void DrawBitmapWithOpacity(Graphics g, Bitmap bmp, Rectangle destRect, float opacity)
            {
                if (opacity < 0f) opacity = 0f;
                if (opacity > 1f) opacity = 1f;
                System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix();
                cm.Matrix33 = opacity;
                using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    g.DrawImage(bmp, destRect, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _wallpaper != null)
                {
                    _wallpaper.Dispose();
                    _wallpaper = null;
                }
                base.Dispose(disposing);
            }
        }

        private readonly AppConfig _config;
        private readonly string _configPath;
        private readonly Action<AppConfig> _onConfigChanged;
        private readonly Action _onRestoreNative;
        private readonly Func<int> _getConnectedCount;

        private StatusPillLabel _statusPill;
        private ToggleSwitch _enabledSwitch;
        private LivePreviewCanvas _previewCanvas;
        private Label _fileNameLabel;
        private PillButton _chooseImageBtn;
        private PillButton _restoreNativeBtn;
        private RecentThumbStrip _recentThumbStrip;

        private SegmentedControl _renderModeSegment;
        private ModernSlider _primaryOpacitySlider;
        private ModernSlider _contrastGuardSlider;
        private ModernSlider _sidebarOpacitySlider;
        private ModernSlider _inputBoxOpacitySlider;
        private ModernSlider _dimSlider;
        private ModernSlider _blurSlider;

        private SegmentedControl _fitModeSegment;
        private ToggleSwitch _autoStartSwitch;
        private ToggleSwitch _hotkeySwitch;

        private Bitmap _previewSource;
        private string _previewSourcePath;
        private bool _suppressEvents = false;
        private bool _allowRealClose = false;

        public SettingsForm(
            AppConfig config,
            string configPath,
            Action<AppConfig> onConfigChanged,
            Action onRestoreNative,
            Func<int> getConnectedCount)
        {
            _config = config;
            _configPath = configPath;
            _onConfigChanged = onConfigChanged;
            _onRestoreNative = onRestoreNative;
            _getConnectedCount = getConnectedCount;

            InitializeUi();
            SyncControlsFromConfig();
            RefreshConnectionStatus();
            UpdatePreview();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.EnableDarkTitleBar(Handle, UiTheme.BgCanvas);
        }

        public void AllowClose()
        {
            _allowRealClose = true;
        }

        public void RefreshFromExternalChange()
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(RefreshFromExternalChange));
                return;
            }
            SyncControlsFromConfig();
            RefreshConnectionStatus();
            UpdatePreview();
        }

        public void RefreshConnectionStatus()
        {
            if (IsDisposed || _statusPill == null)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(RefreshConnectionStatus));
                return;
            }
            int count = _getConnectedCount != null ? _getConnectedCount() : 0;
            if (!_config.Enabled)
            {
                _statusPill.Text = "壁纸效果已暂停";
                _statusPill.PillBackColor = UiTheme.MutedPillBg;
                _statusPill.PillBorderColor = UiTheme.MutedPillBorder;
                _statusPill.DotColor = UiTheme.TextSecondary;
                _statusPill.LabelForeColor = UiTheme.TextSecondary;
            }
            else if (count > 0)
            {
                _statusPill.Text = string.Format("已连接 Gemini ({0})", count);
                _statusPill.PillBackColor = UiTheme.SuccessBg;
                _statusPill.PillBorderColor = UiTheme.SuccessBorder;
                _statusPill.DotColor = UiTheme.SuccessText;
                _statusPill.LabelForeColor = UiTheme.SuccessText;
            }
            else
            {
                _statusPill.Text = "等待 Gemini 启动";
                _statusPill.PillBackColor = UiTheme.WarnBg;
                _statusPill.PillBorderColor = UiTheme.WarnBorder;
                _statusPill.DotColor = UiTheme.WarnText;
                _statusPill.LabelForeColor = UiTheme.WarnText;
            }
        }

        private static int ScalePx(int v, float sc)
        {
            return (int)Math.Round(v * sc);
        }

        private void InitializeUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            float sc = UiTheme.GetControlScale(this);

            Text = "Gemini 壁纸伴侣";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(ScalePx(720, sc), ScalePx(672, sc));
            BackColor = UiTheme.BgCanvas;
            ForeColor = UiTheme.TextPrimary;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            AllowDrop = true;
            DragEnter += OnDragEnterImage;
            DragLeave += OnDragLeaveImage;
            DragDrop += OnDragDropImage;

            // Header bar
            Label titleLabel = new Label();
            titleLabel.Location = new Point(ScalePx(18, sc), ScalePx(10, sc));
            titleLabel.Size = new Size(ScalePx(240, sc), ScalePx(28, sc));
            titleLabel.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            titleLabel.ForeColor = UiTheme.TextPrimary;
            titleLabel.Text = "Gemini 壁纸伴侣";
            Controls.Add(titleLabel);

            Label subtitleLabel = new Label();
            subtitleLabel.Location = new Point(ScalePx(19, sc), ScalePx(38, sc));
            subtitleLabel.Size = new Size(ScalePx(320, sc), ScalePx(20, sc));
            subtitleLabel.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            subtitleLabel.ForeColor = UiTheme.TextSecondary;
            subtitleLabel.Text = "官方桌面端非侵入式壁纸合成";
            Controls.Add(subtitleLabel);

            _statusPill = new StatusPillLabel();
            _statusPill.Location = new Point(ScalePx(410, sc), ScalePx(18, sc));
            _statusPill.Size = new Size(ScalePx(190, sc), ScalePx(30, sc));
            Controls.Add(_statusPill);

            _enabledSwitch = new ToggleSwitch();
            _enabledSwitch.Location = new Point(ScalePx(610, sc), ScalePx(18, sc));
            _enabledSwitch.Size = new Size(ScalePx(94, sc), ScalePx(30, sc));
            _enabledSwitch.BackColor = UiTheme.BgCanvas;
            _enabledSwitch.LabelText = "启用";
            _enabledSwitch.CheckedChanged += OnEnabledSwitchChanged;
            Controls.Add(_enabledSwitch);

            // Hero Preview Card
            RoundedCardPanel previewCard = new RoundedCardPanel();
            previewCard.Location = new Point(ScalePx(16, sc), ScalePx(64, sc));
            previewCard.Size = new Size(ScalePx(688, sc), ScalePx(256, sc));
            previewCard.AllowDrop = true;
            previewCard.DragEnter += OnDragEnterImage;
            previewCard.DragLeave += OnDragLeaveImage;
            previewCard.DragDrop += OnDragDropImage;
            Controls.Add(previewCard);

            _previewCanvas = new LivePreviewCanvas();
            _previewCanvas.Location = new Point(ScalePx(12, sc), ScalePx(12, sc));
            _previewCanvas.Size = new Size(ScalePx(664, sc), ScalePx(134, sc));
            _previewCanvas.DragEnter += OnDragEnterImage;
            _previewCanvas.DragLeave += OnDragLeaveImage;
            _previewCanvas.DragDrop += OnDragDropImage;
            previewCard.Controls.Add(_previewCanvas);

            _fileNameLabel = new Label();
            _fileNameLabel.Location = new Point(ScalePx(14, sc), ScalePx(154, sc));
            _fileNameLabel.Size = new Size(ScalePx(416, sc), ScalePx(30, sc));
            _fileNameLabel.ForeColor = UiTheme.TextSecondary;
            _fileNameLabel.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _fileNameLabel.TextAlign = ContentAlignment.MiddleLeft;
            _fileNameLabel.AutoEllipsis = true;
            previewCard.Controls.Add(_fileNameLabel);

            _chooseImageBtn = new PillButton();
            _chooseImageBtn.Location = new Point(ScalePx(438, sc), ScalePx(152, sc));
            _chooseImageBtn.Size = new Size(ScalePx(122, sc), ScalePx(32, sc));
            _chooseImageBtn.Text = "选择壁纸...";
            _chooseImageBtn.IsPrimary = true;
            _chooseImageBtn.Click += OnChooseImageClick;
            previewCard.Controls.Add(_chooseImageBtn);

            _restoreNativeBtn = new PillButton();
            _restoreNativeBtn.Location = new Point(ScalePx(568, sc), ScalePx(152, sc));
            _restoreNativeBtn.Size = new Size(ScalePx(108, sc), ScalePx(32, sc));
            _restoreNativeBtn.Text = "还原原生";
            _restoreNativeBtn.Click += OnRestoreNativeClick;
            previewCard.Controls.Add(_restoreNativeBtn);

            Label recentLabel = new Label();
            recentLabel.Location = new Point(ScalePx(14, sc), ScalePx(194, sc));
            recentLabel.Size = new Size(ScalePx(66, sc), ScalePx(48, sc));
            recentLabel.Text = "最近壁纸";
            recentLabel.ForeColor = UiTheme.TextSecondary;
            recentLabel.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            recentLabel.TextAlign = ContentAlignment.MiddleLeft;
            previewCard.Controls.Add(recentLabel);

            _recentThumbStrip = new RecentThumbStrip();
            _recentThumbStrip.Location = new Point(ScalePx(84, sc), ScalePx(192, sc));
            _recentThumbStrip.Size = new Size(ScalePx(592, sc), ScalePx(52, sc));
            _recentThumbStrip.ImageSelected += ApplySelectedImage;
            _recentThumbStrip.ImageRemoved += OnRemoveRecentImage;
            _recentThumbStrip.AddClicked += OnChooseImageClick;
            _recentThumbStrip.ClearAllRequested += OnClearRecentImages;
            previewCard.Controls.Add(_recentThumbStrip);

            // Mode & Sliders Card
            RoundedCardPanel controlCard = new RoundedCardPanel();
            controlCard.Location = new Point(ScalePx(16, sc), ScalePx(330, sc));
            controlCard.Size = new Size(ScalePx(688, sc), ScalePx(246, sc));
            Controls.Add(controlCard);

            _renderModeSegment = new SegmentedControl();
            _renderModeSegment.Location = new Point(ScalePx(14, sc), ScalePx(12, sc));
            _renderModeSegment.Size = new Size(ScalePx(660, sc), ScalePx(36, sc));
            _renderModeSegment.Options = new string[]
            {
                "光影护字模式（零闪烁 · 144Hz 丝滑）",
                "传统全窗微透明（兼容浅色主题）"
            };
            _renderModeSegment.SelectedIndexChanged += OnRenderModeChanged;
            controlCard.Controls.Add(_renderModeSegment);

            _primaryOpacitySlider = new ModernSlider();
            _primaryOpacitySlider.Location = new Point(ScalePx(16, sc), ScalePx(58, sc));
            _primaryOpacitySlider.Size = new Size(ScalePx(316, sc), ScalePx(56, sc));
            _primaryOpacitySlider.Title = "壁纸显色强度";
            _primaryOpacitySlider.ValueFormat = "{0}%";
            _primaryOpacitySlider.Minimum = 20;
            _primaryOpacitySlider.Maximum = 100;
            _primaryOpacitySlider.ValueChanged += OnSliderChanged;
            controlCard.Controls.Add(_primaryOpacitySlider);

            _contrastGuardSlider = new ModernSlider();
            _contrastGuardSlider.Location = new Point(ScalePx(356, sc), ScalePx(58, sc));
            _contrastGuardSlider.Size = new Size(ScalePx(316, sc), ScalePx(56, sc));
            _contrastGuardSlider.Title = "护字对比度保护";
            _contrastGuardSlider.ValueFormat = "{0}%";
            _contrastGuardSlider.DisabledText = "仅护字";
            _contrastGuardSlider.Minimum = 0;
            _contrastGuardSlider.Maximum = 50;
            _contrastGuardSlider.ValueChanged += OnSliderChanged;
            controlCard.Controls.Add(_contrastGuardSlider);

            _sidebarOpacitySlider = new ModernSlider();
            _sidebarOpacitySlider.Location = new Point(ScalePx(16, sc), ScalePx(118, sc));
            _sidebarOpacitySlider.Size = new Size(ScalePx(316, sc), ScalePx(56, sc));
            _sidebarOpacitySlider.Title = "侧边栏不透明度";
            _sidebarOpacitySlider.ValueFormat = "{0}%";
            _sidebarOpacitySlider.DisabledText = "仅护字";
            _sidebarOpacitySlider.Minimum = 0;
            _sidebarOpacitySlider.Maximum = 100;
            _sidebarOpacitySlider.ValueChanged += OnSliderChanged;
            controlCard.Controls.Add(_sidebarOpacitySlider);

            _inputBoxOpacitySlider = new ModernSlider();
            _inputBoxOpacitySlider.Location = new Point(ScalePx(356, sc), ScalePx(118, sc));
            _inputBoxOpacitySlider.Size = new Size(ScalePx(316, sc), ScalePx(56, sc));
            _inputBoxOpacitySlider.Title = "输入栏不透明度";
            _inputBoxOpacitySlider.ValueFormat = "{0}%";
            _inputBoxOpacitySlider.DisabledText = "仅护字";
            _inputBoxOpacitySlider.Minimum = 0;
            _inputBoxOpacitySlider.Maximum = 100;
            _inputBoxOpacitySlider.ValueChanged += OnSliderChanged;
            controlCard.Controls.Add(_inputBoxOpacitySlider);

            _dimSlider = new ModernSlider();
            _dimSlider.Location = new Point(ScalePx(16, sc), ScalePx(178, sc));
            _dimSlider.Size = new Size(ScalePx(316, sc), ScalePx(56, sc));
            _dimSlider.Title = "壁纸暗角压暗";
            _dimSlider.ValueFormat = "{0}%";
            _dimSlider.Minimum = 0;
            _dimSlider.Maximum = 75;
            _dimSlider.ValueChanged += OnSliderChanged;
            controlCard.Controls.Add(_dimSlider);

            _blurSlider = new ModernSlider();
            _blurSlider.Location = new Point(ScalePx(356, sc), ScalePx(178, sc));
            _blurSlider.Size = new Size(ScalePx(316, sc), ScalePx(56, sc));
            _blurSlider.Title = "壁纸柔和模糊";
            _blurSlider.ValueFormat = "{0}";
            _blurSlider.Minimum = 0;
            _blurSlider.Maximum = 24;
            _blurSlider.ValueChanged += OnSliderChanged;
            controlCard.Controls.Add(_blurSlider);

            // Bottom Preferences Card
            RoundedCardPanel prefsCard = new RoundedCardPanel();
            prefsCard.Location = new Point(ScalePx(16, sc), ScalePx(586, sc));
            prefsCard.Size = new Size(ScalePx(688, sc), ScalePx(74, sc));
            Controls.Add(prefsCard);

            Label fitLabel = new Label();
            fitLabel.Location = new Point(ScalePx(16, sc), ScalePx(10, sc));
            fitLabel.Size = new Size(ScalePx(84, sc), ScalePx(30, sc));
            fitLabel.Text = "填充模式";
            fitLabel.ForeColor = UiTheme.TextSecondary;
            fitLabel.TextAlign = ContentAlignment.MiddleLeft;
            prefsCard.Controls.Add(fitLabel);

            _fitModeSegment = new SegmentedControl();
            _fitModeSegment.Location = new Point(ScalePx(102, sc), ScalePx(8, sc));
            _fitModeSegment.Size = new Size(ScalePx(570, sc), ScalePx(32, sc));
            _fitModeSegment.Options = new string[] { "铺满裁切", "完整适应", "拉伸铺满", "原图居中" };
            _fitModeSegment.SelectedIndexChanged += OnFitModeChanged;
            prefsCard.Controls.Add(_fitModeSegment);

            _autoStartSwitch = new ToggleSwitch();
            _autoStartSwitch.Location = new Point(ScalePx(16, sc), ScalePx(44, sc));
            _autoStartSwitch.Size = new Size(ScalePx(180, sc), ScalePx(26, sc));
            _autoStartSwitch.LabelText = "开机自动启动";
            _autoStartSwitch.CheckedChanged += OnAutoStartChanged;
            prefsCard.Controls.Add(_autoStartSwitch);

            _hotkeySwitch = new ToggleSwitch();
            _hotkeySwitch.Location = new Point(ScalePx(216, sc), ScalePx(44, sc));
            _hotkeySwitch.Size = new Size(ScalePx(340, sc), ScalePx(26, sc));
            _hotkeySwitch.LabelText = "全局快捷键 Ctrl+Alt+G 开关壁纸";
            _hotkeySwitch.CheckedChanged += OnHotkeyChanged;
            prefsCard.Controls.Add(_hotkeySwitch);

            try
            {
                Rectangle work = Screen.FromControl(this).WorkingArea;
                if (Height > work.Height - 16)
                {
                    AutoScroll = true;
                    Height = work.Height - 16;
                }
            }
            catch
            {
            }
        }

        private void SyncControlsFromConfig()
        {
            _suppressEvents = true;
            try
            {
                _enabledSwitch.Checked = _config.Enabled;

                bool smart = string.Equals(_config.RenderMode, "SmartKey", StringComparison.OrdinalIgnoreCase);
                _renderModeSegment.SelectedIndex = smart ? 0 : 1;

                if (smart)
                {
                    _primaryOpacitySlider.Title = "壁纸显色强度";
                    _primaryOpacitySlider.Minimum = 20;
                    _primaryOpacitySlider.Maximum = 100;
                    _primaryOpacitySlider.Value = _config.WallpaperStrengthPercent;

                    _contrastGuardSlider.Enabled = true;
                    _contrastGuardSlider.Value = _config.ContrastGuardPercent;

                    _sidebarOpacitySlider.Enabled = true;
                    _sidebarOpacitySlider.Value = _config.SidebarOpacityPercent;

                    _inputBoxOpacitySlider.Enabled = true;
                    _inputBoxOpacitySlider.Value = _config.InputBoxOpacityPercent;
                }
                else
                {
                    _primaryOpacitySlider.Title = "Gemini 窗口不透明度";
                    _primaryOpacitySlider.Minimum = 55;
                    _primaryOpacitySlider.Maximum = 100;
                    _primaryOpacitySlider.Value = _config.OpacityPercent;

                    _contrastGuardSlider.Enabled = false;
                    _contrastGuardSlider.Value = _config.ContrastGuardPercent;

                    _sidebarOpacitySlider.Enabled = false;
                    _sidebarOpacitySlider.Value = _config.SidebarOpacityPercent;

                    _inputBoxOpacitySlider.Enabled = false;
                    _inputBoxOpacitySlider.Value = _config.InputBoxOpacityPercent;
                }

                _dimSlider.Value = _config.DimPercent;
                _blurSlider.Value = _config.BlurRadius;

                if (string.Equals(_config.FitMode, "Contain", StringComparison.OrdinalIgnoreCase))
                    _fitModeSegment.SelectedIndex = 1;
                else if (string.Equals(_config.FitMode, "Stretch", StringComparison.OrdinalIgnoreCase))
                    _fitModeSegment.SelectedIndex = 2;
                else if (string.Equals(_config.FitMode, "Center", StringComparison.OrdinalIgnoreCase))
                    _fitModeSegment.SelectedIndex = 3;
                else
                    _fitModeSegment.SelectedIndex = 0;

                _autoStartSwitch.Checked = AutoStartHelper.IsEnabled();
                _hotkeySwitch.Checked = _config.HotkeyEnabled;

                if (!string.IsNullOrEmpty(_config.ImagePath) && File.Exists(_config.ImagePath))
                {
                    _fileNameLabel.Text = string.Format("当前：{0}（支持拖拽图片）", Path.GetFileName(_config.ImagePath));
                }
                else
                {
                    _fileNameLabel.Text = "拖拽 PNG / JPG / WebP 到预览区更换壁纸";
                }

                if (_recentThumbStrip != null)
                {
                    _recentThumbStrip.SetItems(_config.RecentImages, _config.ImagePath);
                }
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void ReleasePreviewResources()
        {
            if (_previewSource != null)
            {
                _previewSource.Dispose();
                _previewSource = null;
            }
            _previewSourcePath = null;
            if (_previewCanvas != null && !_previewCanvas.IsDisposed)
            {
                _previewCanvas.ClearPreview();
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (IsDisposed)
            {
                return;
            }
            if (!Visible)
            {
                ReleasePreviewResources();
                NativeMethods.TrimProcessMemory();
            }
            else
            {
                SyncControlsFromConfig();
                UpdatePreview();
            }
        }

        private void UpdatePreview()
        {
            if (!Visible)
            {
                return;
            }
            string imgPath = _config.ImagePath ?? string.Empty;
            if (!string.Equals(_previewSourcePath, imgPath, StringComparison.Ordinal))
            {
                Bitmap nextSrc = null;
                if (!string.IsNullOrEmpty(imgPath) && File.Exists(imgPath))
                {
                    nextSrc = ImageProcessor.LoadStaticImage(imgPath, 960);
                }
                if (_previewSource != null)
                {
                    _previewSource.Dispose();
                }
                _previewSource = nextSrc;
                _previewSourcePath = imgPath;
            }

            Bitmap rendered = ImageProcessor.RenderWallpaper(
                _previewSource,
                _previewCanvas.Width,
                _previewCanvas.Height,
                _config.FitMode,
                _config.DimPercent,
                Math.Max(0, _config.BlurRadius / 2));

            _previewCanvas.UpdatePreviewState(rendered, _config);
        }

        private void CommitChanges()
        {
            _config.Save(_configPath);
            if (_onConfigChanged != null)
            {
                _onConfigChanged(_config);
            }
            RefreshConnectionStatus();
            UpdatePreview();
        }

        private void ApplySelectedImage(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return;
            }
            _config.ImagePath = filePath;
            _config.Enabled = true;
            _config.AddRecentImage(filePath);
            SyncControlsFromConfig();
            CommitChanges();
        }

        private void OnRemoveRecentImage(string filePath)
        {
            if (_config.RemoveRecentImage(filePath))
            {
                SyncControlsFromConfig();
                _config.Save(_configPath);
            }
        }

        private void OnClearRecentImages(object sender, EventArgs e)
        {
            if (_config.ClearRecentImages())
            {
                SyncControlsFromConfig();
                _config.Save(_configPath);
            }
        }

        private void OnEnabledSwitchChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            _config.Enabled = _enabledSwitch.Checked;
            SyncControlsFromConfig();
            CommitChanges();
        }

        private void OnChooseImageClick(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 Gemini 桌面端静态壁纸";
                dlg.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件 (*.*)|*.*";
                if (!string.IsNullOrEmpty(_config.ImagePath))
                {
                    string dir = Path.GetDirectoryName(_config.ImagePath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        dlg.InitialDirectory = dir;
                    }
                }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ApplySelectedImage(dlg.FileName);
                }
            }
        }

        private void OnRestoreNativeClick(object sender, EventArgs e)
        {
            _config.Enabled = false;
            SyncControlsFromConfig();
            _config.Save(_configPath);
            if (_onRestoreNative != null)
            {
                _onRestoreNative();
            }
            RefreshConnectionStatus();
            UpdatePreview();
        }

        private void OnRenderModeChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            _config.RenderMode = _renderModeSegment.SelectedIndex == 0 ? "SmartKey" : "Translucent";
            SyncControlsFromConfig();
            CommitChanges();
        }

        private void OnSliderChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            bool smart = string.Equals(_config.RenderMode, "SmartKey", StringComparison.OrdinalIgnoreCase);
            if (smart)
            {
                _config.WallpaperStrengthPercent = _primaryOpacitySlider.Value;
                _config.ContrastGuardPercent = _contrastGuardSlider.Value;
                _config.SidebarOpacityPercent = _sidebarOpacitySlider.Value;
                _config.InputBoxOpacityPercent = _inputBoxOpacitySlider.Value;
            }
            else
            {
                _config.OpacityPercent = _primaryOpacitySlider.Value;
            }

            _config.DimPercent = _dimSlider.Value;
            _config.BlurRadius = _blurSlider.Value;

            CommitChanges();
        }

        private void OnFitModeChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            switch (_fitModeSegment.SelectedIndex)
            {
                case 1: _config.FitMode = "Contain"; break;
                case 2: _config.FitMode = "Stretch"; break;
                case 3: _config.FitMode = "Center"; break;
                default: _config.FitMode = "Cover"; break;
            }
            CommitChanges();
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            AutoStartHelper.SetEnabled(_autoStartSwitch.Checked);
        }

        private void OnHotkeyChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            _config.HotkeyEnabled = _hotkeySwitch.Checked;
            CommitChanges();
        }

        private void OnDragEnterImage(object sender, DragEventArgs e)
        {
            string file = ExtractSupportedImagePath(e.Data);
            bool ok = !string.IsNullOrEmpty(file);
            e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
            _previewCanvas.SetDragHighlight(ok);
        }

        private void OnDragLeaveImage(object sender, EventArgs e)
        {
            _previewCanvas.SetDragHighlight(false);
        }

        private void OnDragDropImage(object sender, DragEventArgs e)
        {
            _previewCanvas.SetDragHighlight(false);
            string file = ExtractSupportedImagePath(e.Data);
            if (!string.IsNullOrEmpty(file))
            {
                ApplySelectedImage(file);
            }
        }

        private static string ExtractSupportedImagePath(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop))
            {
                return null;
            }
            string[] files = data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0)
            {
                return null;
            }
            string path = files[0];
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp" || ext == ".bmp" || ext == ".gif")
            {
                return path;
            }
            return null;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_previewSource != null)
                {
                    _previewSource.Dispose();
                    _previewSource = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
