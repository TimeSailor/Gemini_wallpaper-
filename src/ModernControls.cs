using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace GeminiWallpaperCompanion
{
    internal static class UiTheme
    {
        public static readonly Color BgCanvas = Color.FromArgb(14, 17, 26);         // #0E111A
        public static readonly Color CardBg = Color.FromArgb(21, 26, 40);           // #151A28
        public static readonly Color CardBorder = Color.FromArgb(36, 45, 68);       // #242D44
        public static readonly Color ControlBg = Color.FromArgb(28, 35, 54);        // #1C2336
        public static readonly Color ControlHover = Color.FromArgb(37, 48, 74);     // #25304A
        public static readonly Color AccentBlue = Color.FromArgb(79, 139, 255);     // #4F8BFF
        public static readonly Color AccentViolet = Color.FromArgb(139, 107, 255);  // #8B6BFF
        public static readonly Color TextPrimary = Color.FromArgb(240, 244, 250);   // #F0F4FA
        public static readonly Color TextSecondary = Color.FromArgb(142, 155, 176); // #8E9BB0
        public static readonly Color TextMuted = Color.FromArgb(102, 115, 137);     // #667389
        public static readonly Color ValueText = Color.FromArgb(122, 168, 255);     // #7AA8FF

        public static readonly Color SuccessBg = Color.FromArgb(18, 43, 34);        // #122B22
        public static readonly Color SuccessBorder = Color.FromArgb(33, 89, 69);    // #215945
        public static readonly Color SuccessText = Color.FromArgb(63, 224, 142);    // #3FE08E

        public static readonly Color WarnBg = Color.FromArgb(43, 34, 20);           // #2B2214
        public static readonly Color WarnBorder = Color.FromArgb(89, 68, 32);       // #594420
        public static readonly Color WarnText = Color.FromArgb(245, 183, 75);       // #F5B74B

        public static readonly Color MutedPillBg = Color.FromArgb(29, 35, 51);      // #1D2333
        public static readonly Color MutedPillBorder = Color.FromArgb(50, 60, 84);  // #323C54

        public static float GetScale(Graphics g)
        {
            if (g == null) return 1.0f;
            float sc = g.DpiX / 96.0f;
            return sc < 1.0f ? 1.0f : sc;
        }

        public static float GetControlScale(Control c)
        {
            if (c == null) return 1.0f;
            try
            {
                using (Graphics g = c.CreateGraphics())
                {
                    return GetScale(g);
                }
            }
            catch
            {
                return 1.0f;
            }
        }

        public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0.1f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            float d = radius * 2f;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class RoundedCardPanel : Panel
    {
        public int CornerRadius { get; set; }

        public RoundedCardPanel()
        {
            CornerRadius = 12;
            DoubleBuffered = true;
            BackColor = UiTheme.BgCanvas;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(UiTheme.BgCanvas);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = UiTheme.CreateRoundedRect(rect, CornerRadius * sc))
            using (SolidBrush fill = new SolidBrush(UiTheme.CardBg))
            using (Pen border = new Pen(UiTheme.CardBorder, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
        }
    }

    internal sealed class StatusPillLabel : Control
    {
        private Color _pillBackColor = UiTheme.MutedPillBg;
        private Color _pillBorderColor = UiTheme.MutedPillBorder;
        private Color _dotColor = UiTheme.TextSecondary;
        private Color _labelForeColor = UiTheme.TextSecondary;

        public Color PillBackColor
        {
            get { return _pillBackColor; }
            set { _pillBackColor = value; Invalidate(); }
        }

        public Color PillBorderColor
        {
            get { return _pillBorderColor; }
            set { _pillBorderColor = value; Invalidate(); }
        }

        public Color DotColor
        {
            get { return _dotColor; }
            set { _dotColor = value; Invalidate(); }
        }

        public Color LabelForeColor
        {
            get { return _labelForeColor; }
            set { _labelForeColor = value; Invalidate(); }
        }

        public StatusPillLabel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            BackColor = UiTheme.BgCanvas;
            Size = new Size(190, 30);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = rect.Height / 2f;
            using (GraphicsPath path = UiTheme.CreateRoundedRect(rect, radius))
            using (SolidBrush fill = new SolidBrush(_pillBackColor))
            using (Pen border = new Pen(_pillBorderColor, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            float dotSize = 7f * sc;
            float dotX = 12f * sc;
            float dotY = (Height - dotSize) / 2f;
            using (SolidBrush dotBrush = new SolidBrush(_dotColor))
            {
                g.FillEllipse(dotBrush, dotX, dotY, dotSize, dotSize);
            }

            int leftPad = (int)Math.Round(24f * sc);
            int rightPad = (int)Math.Round(10f * sc);
            Rectangle textRect = new Rectangle(leftPad, 0, Math.Max(1, Width - leftPad - rightPad), Height);
            TextRenderer.DrawText(
                g,
                Text ?? string.Empty,
                Font,
                textRect,
                _labelForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class PillButton : Control
    {
        private bool _isPrimary = false;
        private bool _isHover = false;
        private bool _isPressed = false;
        private int _cornerRadius = 9;

        public bool IsPrimary
        {
            get { return _isPrimary; }
            set { _isPrimary = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = value; Invalidate(); }
        }

        public PillButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            BackColor = UiTheme.CardBg;
            ForeColor = UiTheme.TextPrimary;
            Size = new Size(120, 34);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _isHover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _isHover = false;
            _isPressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _isPressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _isPressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = UiTheme.CreateRoundedRect(rect, _cornerRadius * sc))
            {
                if (_isPrimary)
                {
                    Color c1 = _isPressed ? Color.FromArgb(65, 118, 224) : (_isHover ? Color.FromArgb(95, 152, 255) : UiTheme.AccentBlue);
                    Color c2 = _isPressed ? Color.FromArgb(116, 88, 224) : (_isHover ? Color.FromArgb(154, 125, 255) : UiTheme.AccentViolet);
                    using (LinearGradientBrush grad = new LinearGradientBrush(rect, c1, c2, 0f))
                    {
                        g.FillPath(grad, path);
                    }
                }
                else
                {
                    Color fillC = _isPressed ? Color.FromArgb(22, 28, 44) : (_isHover ? UiTheme.ControlHover : UiTheme.ControlBg);
                    Color borderC = _isHover ? Color.FromArgb(62, 79, 118) : UiTheme.CardBorder;
                    using (SolidBrush fill = new SolidBrush(fillC))
                    using (Pen pen = new Pen(borderC, 1f))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(pen, path);
                    }
                }
            }

            Color textC = Enabled ? (_isPrimary ? Color.White : UiTheme.TextPrimary) : UiTheme.TextMuted;
            int hPad = (int)Math.Round(8f * sc);
            Rectangle textRect = new Rectangle(hPad, 0, Math.Max(1, Width - hPad * 2), Height);
            TextRenderer.DrawText(
                g,
                Text ?? string.Empty,
                Font,
                textRect,
                textC,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class ModernSlider : Control
    {
        private string _title = string.Empty;
        private string _valueFormat = "{0}";
        private string _disabledText = "已禁用";
        private int _minimum = 0;
        private int _maximum = 100;
        private int _value = 50;
        private bool _dragging = false;
        private bool _hovering = false;

        public event EventHandler ValueChanged;

        public string Title
        {
            get { return _title; }
            set { _title = value ?? string.Empty; Invalidate(); }
        }

        public string ValueFormat
        {
            get { return _valueFormat; }
            set { _valueFormat = string.IsNullOrEmpty(value) ? "{0}" : value; Invalidate(); }
        }

        public string DisabledText
        {
            get { return _disabledText; }
            set { _disabledText = value ?? string.Empty; Invalidate(); }
        }

        public int Minimum
        {
            get { return _minimum; }
            set
            {
                _minimum = value;
                if (_maximum < _minimum) _maximum = _minimum;
                SetValueInternal(_value, false);
                Invalidate();
            }
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = value;
                if (_minimum > _maximum) _minimum = _maximum;
                SetValueInternal(_value, false);
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                SetValueInternal(value, false);
                Invalidate();
            }
        }

        public ModernSlider()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            BackColor = UiTheme.CardBg;
            Size = new Size(316, 56);
        }

        private void SetValueInternal(int newValue, bool raiseEvent)
        {
            if (newValue < _minimum) newValue = _minimum;
            if (newValue > _maximum) newValue = _maximum;
            if (_value != newValue)
            {
                _value = newValue;
                Invalidate();
                if (raiseEvent)
                {
                    EventHandler handler = ValueChanged;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
                }
            }
        }

        private void UpdateFromMouseX(int mouseX)
        {
            if (!Enabled || _maximum <= _minimum)
            {
                return;
            }
            float sc = UiTheme.GetControlScale(this);
            float pad = 10f * sc;
            float trackW = Math.Max(1f, Width - pad * 2f);
            float ratio = (mouseX - pad) / trackW;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            int val = _minimum + (int)Math.Round(ratio * (_maximum - _minimum));
            SetValueInternal(val, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovering = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovering = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                _dragging = true;
                Capture = true;
                UpdateFromMouseX(e.X);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging && Enabled)
            {
                UpdateFromMouseX(e.X);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled) return;
            int delta = e.Delta > 0 ? 1 : -1;
            SetValueInternal(_value + delta, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            Color titleColor = Enabled ? UiTheme.TextPrimary : UiTheme.TextMuted;
            Color valColor = Enabled ? UiTheme.ValueText : UiTheme.TextMuted;
            string valStr = Enabled ? string.Format(_valueFormat, _value) : _disabledText;

            int titleH = (int)Math.Round(26f * sc);
            int valW = (int)Math.Round(86f * sc);
            int leftPad = (int)Math.Round(2f * sc);

            Rectangle titleRect = new Rectangle(leftPad, 0, Math.Max(1, Width - valW - leftPad * 2), titleH);
            TextRenderer.DrawText(
                g,
                _title,
                Font,
                titleRect,
                titleColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle valRect = new Rectangle(Width - valW - leftPad, 0, valW, titleH);
            using (Font valFont = new Font(Font, FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g,
                    valStr,
                    valFont,
                    valRect,
                    valColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            float pad = 10f * sc;
            float trackH = 5.5f * sc;
            float trackY = 36f * sc;
            float trackW = Math.Max(10f, Width - pad * 2f);
            RectangleF trackRect = new RectangleF(pad, trackY, trackW, trackH);

            using (GraphicsPath trackPath = UiTheme.CreateRoundedRect(trackRect, trackH / 2f))
            using (SolidBrush trackBg = new SolidBrush(Color.FromArgb(35, 44, 66)))
            {
                g.FillPath(trackBg, trackPath);
            }

            float ratio = (_maximum > _minimum) ? (float)(_value - _minimum) / (_maximum - _minimum) : 0f;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            float fillW = trackW * ratio;

            if (fillW >= 2f && Enabled)
            {
                RectangleF fillRect = new RectangleF(pad, trackY, fillW, trackH);
                using (GraphicsPath fillPath = UiTheme.CreateRoundedRect(fillRect, trackH / 2f))
                using (LinearGradientBrush grad = new LinearGradientBrush(
                    new RectangleF(pad, trackY, Math.Max(4f, trackW), trackH),
                    UiTheme.AccentBlue,
                    UiTheme.AccentViolet,
                    0f))
                {
                    g.FillPath(grad, fillPath);
                }
            }

            float cx = pad + fillW;
            float cy = trackY + trackH / 2f;

            if (Enabled && (_hovering || _dragging))
            {
                float haloR = 12f * sc;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(55, 79, 139, 255)))
                {
                    g.FillEllipse(halo, cx - haloR, cy - haloR, haloR * 2f, haloR * 2f);
                }
            }

            float thumbR = ((_hovering || _dragging) && Enabled ? 8f : 7f) * sc;
            Color thumbFill = Enabled ? Color.FromArgb(245, 248, 255) : Color.FromArgb(95, 106, 128);
            Color thumbBorder = Enabled ? UiTheme.AccentBlue : Color.FromArgb(65, 75, 96);
            using (SolidBrush tb = new SolidBrush(thumbFill))
            using (Pen tp = new Pen(thumbBorder, 2f * sc))
            {
                g.FillEllipse(tb, cx - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);
                g.DrawEllipse(tp, cx - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);
            }
        }
    }

    internal sealed class ToggleSwitch : Control
    {
        private bool _checked = false;
        private string _labelText = string.Empty;
        private bool _hovering = false;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                }
            }
        }

        public string LabelText
        {
            get { return _labelText; }
            set { _labelText = value ?? string.Empty; Invalidate(); }
        }

        public ToggleSwitch()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            BackColor = UiTheme.CardBg;
            Size = new Size(180, 28);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovering = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovering = false;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            _checked = !_checked;
            Invalidate();
            EventHandler handler = CheckedChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            float pillX = 1f * sc;
            float pillW = 40f * sc;
            float pillH = 21f * sc;
            float pillY = (Height - pillH) / 2f;
            RectangleF pillRect = new RectangleF(pillX, pillY, pillW, pillH);

            Color pillFill = _checked
                ? (_hovering ? Color.FromArgb(95, 152, 255) : UiTheme.AccentBlue)
                : (_hovering ? Color.FromArgb(48, 59, 86) : Color.FromArgb(38, 48, 71));

            using (GraphicsPath path = UiTheme.CreateRoundedRect(pillRect, pillH / 2f))
            using (SolidBrush sb = new SolidBrush(pillFill))
            {
                g.FillPath(sb, path);
            }

            float thumbD = 15f * sc;
            float thumbY = pillY + (pillH - thumbD) / 2f;
            float inset = 3f * sc;
            float thumbX = _checked ? (pillX + pillW - thumbD - inset) : (pillX + inset);
            using (SolidBrush tb = new SolidBrush(Color.White))
            {
                g.FillEllipse(tb, thumbX, thumbY, thumbD, thumbD);
            }

            if (!string.IsNullOrEmpty(_labelText))
            {
                int textX = (int)Math.Round(48f * sc);
                Rectangle textRect = new Rectangle(textX, 0, Math.Max(1, Width - textX), Height);
                TextRenderer.DrawText(
                    g,
                    _labelText,
                    Font,
                    textRect,
                    Enabled ? UiTheme.TextPrimary : UiTheme.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    internal sealed class SegmentedControl : Control
    {
        private string[] _options = new string[0];
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public string[] Options
        {
            get { return _options; }
            set
            {
                _options = value ?? new string[0];
                if (_selectedIndex >= _options.Length) _selectedIndex = 0;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int next = value;
                if (next < 0) next = 0;
                if (_options.Length > 0 && next >= _options.Length) next = _options.Length - 1;
                if (_selectedIndex != next)
                {
                    _selectedIndex = next;
                    Invalidate();
                }
            }
        }

        public SegmentedControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            BackColor = UiTheme.CardBg;
            Size = new Size(400, 34);
        }

        private int HitTestIndex(int x)
        {
            if (_options == null || _options.Length == 0 || Width <= 0) return -1;
            int idx = (x * _options.Length) / Width;
            if (idx < 0) idx = 0;
            if (idx >= _options.Length) idx = _options.Length - 1;
            return idx;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTestIndex(e.X);
            if (_hoverIndex != idx)
            {
                _hoverIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            int idx = HitTestIndex(e.X);
            if (idx >= 0 && idx != _selectedIndex)
            {
                _selectedIndex = idx;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath outerPath = UiTheme.CreateRoundedRect(outer, 9f * sc))
            using (SolidBrush outerBg = new SolidBrush(Color.FromArgb(15, 20, 32)))
            using (Pen outerBorder = new Pen(Color.FromArgb(35, 44, 66), 1f))
            {
                g.FillPath(outerBg, outerPath);
                g.DrawPath(outerBorder, outerPath);
            }

            if (_options == null || _options.Length == 0)
            {
                return;
            }

            float pad = 3f * sc;
            float segW = (Width - pad * 2f) / _options.Length;
            float segH = Height - pad * 2f;
            int textPad = (int)Math.Round(6f * sc);

            for (int i = 0; i < _options.Length; i++)
            {
                float x = pad + i * segW;
                RectangleF segRect = new RectangleF(x, pad, segW, segH);

                if (i == _selectedIndex)
                {
                    using (GraphicsPath segPath = UiTheme.CreateRoundedRect(segRect, 7f * sc))
                    using (SolidBrush segFill = new SolidBrush(Color.FromArgb(36, 49, 80)))
                    using (Pen segBorder = new Pen(Color.FromArgb(140, 79, 139, 255), 1f))
                    {
                        g.FillPath(segFill, segPath);
                        g.DrawPath(segBorder, segPath);
                    }
                }
                else if (i == _hoverIndex)
                {
                    using (GraphicsPath segPath = UiTheme.CreateRoundedRect(segRect, 7f * sc))
                    using (SolidBrush hoverFill = new SolidBrush(Color.FromArgb(25, 33, 54)))
                    {
                        g.FillPath(hoverFill, segPath);
                    }
                }

                Color textC = (i == _selectedIndex) ? UiTheme.TextPrimary : UiTheme.TextSecondary;
                Rectangle textRect = new Rectangle(
                    (int)Math.Round(x) + textPad,
                    (int)Math.Round(pad),
                    Math.Max(1, (int)Math.Round(segW) - textPad * 2),
                    Math.Max(1, (int)Math.Round(segH)));

                TextRenderer.DrawText(
                    g,
                    _options[i] ?? string.Empty,
                    Font,
                    textRect,
                    textC,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    internal sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Color.FromArgb(22, 27, 40); } }
        public override Color MenuBorder { get { return Color.FromArgb(42, 53, 80); } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return Color.FromArgb(38, 51, 80); } }
        public override Color ImageMarginGradientBegin { get { return Color.FromArgb(22, 27, 40); } }
        public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(22, 27, 40); } }
        public override Color ImageMarginGradientEnd { get { return Color.FromArgb(22, 27, 40); } }
        public override Color SeparatorDark { get { return Color.FromArgb(40, 50, 76); } }
        public override Color SeparatorLight { get { return Color.FromArgb(40, 50, 76); } }
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle rect = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (Pen pen = new Pen(Color.FromArgb(42, 53, 80), 1f))
            {
                e.Graphics.DrawRectangle(pen, rect);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF rect = new RectangleF(4f, 1f, e.Item.Width - 8f, e.Item.Height - 2f);
                using (GraphicsPath path = UiTheme.CreateRoundedRect(rect, 6f))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(38, 51, 80)))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? UiTheme.TextPrimary : UiTheme.TextMuted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle;
            float size = Math.Max(12f, Math.Min(r.Width, r.Height) - 2f);
            float bx = r.X + (r.Width - size) / 2f;
            float by = r.Y + (r.Height - size) / 2f;
            RectangleF box = new RectangleF(bx, by, size, size);
            using (GraphicsPath path = UiTheme.CreateRoundedRect(box, size * 0.28f))
            using (SolidBrush fill = new SolidBrush(UiTheme.AccentBlue))
            {
                e.Graphics.FillPath(fill, path);
            }
            using (Pen checkPen = new Pen(Color.White, Math.Max(1.6f, size * 0.13f)))
            {
                checkPen.StartCap = LineCap.Round;
                checkPen.EndCap = LineCap.Round;
                e.Graphics.DrawLines(checkPen, new PointF[]
                {
                    new PointF(box.X + size * 0.24f, box.Y + size * 0.52f),
                    new PointF(box.X + size * 0.44f, box.Y + size * 0.72f),
                    new PointF(box.X + size * 0.76f, box.Y + size * 0.32f)
                });
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(Color.FromArgb(40, 50, 76), 1f))
            {
                e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
            }
        }
    }

    internal sealed class RecentThumbStrip : Control
    {
        public delegate void PathSelectedHandler(string path);

        private sealed class ThumbEntry : IDisposable
        {
            public string FilePath;
            public string FileName;
            public Bitmap Thumbnail;

            public void Dispose()
            {
                if (Thumbnail != null)
                {
                    Thumbnail.Dispose();
                    Thumbnail = null;
                }
            }
        }

        private const int MaxThumbs = 6;
        private readonly List<ThumbEntry> _entries = new List<ThumbEntry>();
        private readonly ToolTip _toolTip = new ToolTip();
        private string _activePath = string.Empty;
        private int _hoverSlot = -1;
        private int _hoverRemoveSlot = -1;
        private int _lastTipSlot = -2;
        private bool _lastTipRemove = false;
        private ContextMenuStrip _contextMenu;

        public event PathSelectedHandler ImageSelected;
        public event PathSelectedHandler ImageRemoved;
        public event EventHandler AddClicked;
        public event EventHandler ClearAllRequested;

        public RecentThumbStrip()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            BackColor = UiTheme.CardBg;
            Size = new Size(592, 52);
        }

        public void SetItems(List<string> paths, string activePath)
        {
            _activePath = activePath ?? string.Empty;

            // Reuse already cached thumbnails when possible
            Dictionary<string, Bitmap> existing = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(_entries[i].FilePath) && _entries[i].Thumbnail != null)
                {
                    existing[_entries[i].FilePath] = _entries[i].Thumbnail;
                    _entries[i].Thumbnail = null;
                }
                _entries[i].Dispose();
            }
            _entries.Clear();

            if (paths != null)
            {
                for (int i = 0; i < paths.Count && _entries.Count < MaxThumbs; i++)
                {
                    string p = paths[i];
                    if (string.IsNullOrEmpty(p) || !File.Exists(p))
                    {
                        continue;
                    }
                    Bitmap thumb;
                    if (existing.TryGetValue(p, out thumb))
                    {
                        existing.Remove(p);
                    }
                    else
                    {
                        using (Bitmap src = ImageProcessor.LoadStaticImage(p, 320))
                        {
                            thumb = ImageProcessor.RenderWallpaper(src, 160, 90, "Cover", 0, 0);
                        }
                    }

                    ThumbEntry entry = new ThumbEntry();
                    entry.FilePath = p;
                    entry.FileName = Path.GetFileName(p);
                    entry.Thumbnail = thumb;
                    _entries.Add(entry);
                }
            }

            foreach (KeyValuePair<string, Bitmap> leftover in existing)
            {
                if (leftover.Value != null)
                {
                    leftover.Value.Dispose();
                }
            }

            Invalidate();
        }

        private int TotalSlots
        {
            get { return _entries.Count < MaxThumbs ? _entries.Count + 1 : _entries.Count; }
        }

        private RectangleF GetSlotRect(int index, float sc)
        {
            float padY = 3f * sc;
            float thumbH = Math.Max(16f, Height - padY * 2f);
            float thumbW = thumbH * 16f / 9f;
            float gap = 8f * sc;
            float x = index * (thumbW + gap) + 1f;
            return new RectangleF(x, padY, thumbW, thumbH);
        }

        private int HitTestSlot(int mouseX, int mouseY)
        {
            float sc = UiTheme.GetControlScale(this);
            int total = TotalSlots;
            for (int i = 0; i < total; i++)
            {
                RectangleF r = GetSlotRect(i, sc);
                if (r.Contains(mouseX, mouseY))
                {
                    return i;
                }
            }
            return -1;
        }

        private static RectangleF GetRemoveButtonRect(RectangleF slotRect, float sc)
        {
            float size = 16f * sc;
            return new RectangleF(slotRect.Right - size - 3f * sc, slotRect.Top + 3f * sc, size, size);
        }

        private bool IsOverRemoveButton(int slot, int mouseX, int mouseY, float sc)
        {
            if (slot < 0 || slot >= _entries.Count)
            {
                return false;
            }
            RectangleF btnRect = GetRemoveButtonRect(GetSlotRect(slot, sc), sc);
            btnRect.Inflate(2f * sc, 2f * sc);
            return btnRect.Contains(mouseX, mouseY);
        }

        private void ShowThumbContextMenu(int slot, Point location)
        {
            if (_entries.Count == 0)
            {
                return;
            }
            if (_contextMenu == null)
            {
                _contextMenu = new ContextMenuStrip();
                _contextMenu.Renderer = new DarkMenuRenderer();
                _contextMenu.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
                _contextMenu.BackColor = Color.FromArgb(22, 27, 40);
                _contextMenu.ForeColor = UiTheme.TextPrimary;
            }
            _contextMenu.Items.Clear();

            if (slot >= 0 && slot < _entries.Count)
            {
                string targetPath = _entries[slot].FilePath;
                ToolStripMenuItem removeItem = new ToolStripMenuItem("从最近壁纸中移除");
                removeItem.Click += delegate
                {
                    PathSelectedHandler handler = ImageRemoved;
                    if (handler != null)
                    {
                        handler(targetPath);
                    }
                };
                _contextMenu.Items.Add(removeItem);
                _contextMenu.Items.Add(new ToolStripSeparator());
            }

            ToolStripMenuItem clearItem = new ToolStripMenuItem("清空全部最近壁纸");
            clearItem.Click += delegate
            {
                EventHandler handler = ClearAllRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            _contextMenu.Items.Add(clearItem);
            _contextMenu.Show(this, location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            float sc = UiTheme.GetControlScale(this);
            int slot = HitTestSlot(e.X, e.Y);
            int removeSlot = (slot >= 0 && slot < _entries.Count && IsOverRemoveButton(slot, e.X, e.Y, sc)) ? slot : -1;

            if (_hoverSlot != slot || _hoverRemoveSlot != removeSlot)
            {
                _hoverSlot = slot;
                _hoverRemoveSlot = removeSlot;
                Invalidate();
            }

            bool isRemove = removeSlot >= 0;
            if (_lastTipSlot != slot || _lastTipRemove != isRemove)
            {
                _lastTipSlot = slot;
                _lastTipRemove = isRemove;
                if (isRemove)
                {
                    _toolTip.SetToolTip(this, "从最近壁纸中移除");
                }
                else if (slot >= 0 && slot < _entries.Count)
                {
                    _toolTip.SetToolTip(this, _entries[slot].FileName + "（点击切换 · 右键管理）");
                }
                else if (slot == _entries.Count && _entries.Count < MaxThumbs)
                {
                    _toolTip.SetToolTip(this, "添加新壁纸...");
                }
                else
                {
                    _toolTip.SetToolTip(this, string.Empty);
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverSlot = -1;
            _hoverRemoveSlot = -1;
            _lastTipSlot = -2;
            _lastTipRemove = false;
            _toolTip.SetToolTip(this, string.Empty);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;

            int slot = HitTestSlot(e.X, e.Y);
            if (e.Button == MouseButtons.Right)
            {
                ShowThumbContextMenu(slot, e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            float sc = UiTheme.GetControlScale(this);
            if (slot >= 0 && slot < _entries.Count)
            {
                if (IsOverRemoveButton(slot, e.X, e.Y, sc))
                {
                    PathSelectedHandler removeHandler = ImageRemoved;
                    if (removeHandler != null)
                    {
                        removeHandler(_entries[slot].FilePath);
                    }
                    return;
                }
                PathSelectedHandler handler = ImageSelected;
                if (handler != null)
                {
                    handler(_entries[slot].FilePath);
                }
            }
            else if (slot == _entries.Count && _entries.Count < MaxThumbs)
            {
                EventHandler addHandler = AddClicked;
                if (addHandler != null)
                {
                    addHandler(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float sc = UiTheme.GetScale(g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.Clear(BackColor);

            float radius = 7f * sc;

            for (int i = 0; i < _entries.Count; i++)
            {
                RectangleF rect = GetSlotRect(i, sc);
                if (rect.Right > Width) break;

                ThumbEntry item = _entries[i];
                bool isActive = string.Equals(item.FilePath, _activePath, StringComparison.OrdinalIgnoreCase);
                bool isHover = (_hoverSlot == i);

                using (GraphicsPath clipPath = UiTheme.CreateRoundedRect(rect, radius))
                {
                    Region oldClip = g.Clip;
                    g.SetClip(clipPath);
                    if (item.Thumbnail != null)
                    {
                        g.DrawImage(item.Thumbnail, rect);
                    }
                    else
                    {
                        using (SolidBrush fb = new SolidBrush(UiTheme.ControlBg))
                        {
                            g.FillRectangle(fb, rect);
                        }
                    }
                    g.Clip = oldClip;

                    if (isActive)
                    {
                        using (LinearGradientBrush grad = new LinearGradientBrush(rect, UiTheme.AccentBlue, UiTheme.AccentViolet, 0f))
                        using (Pen activePen = new Pen(grad, 2.2f * sc))
                        {
                            g.DrawPath(activePen, clipPath);
                        }
                        if (!isHover)
                        {
                            float dotD = 7f * sc;
                            float dx = rect.Right - dotD - 4f * sc;
                            float dy = rect.Top + 4f * sc;
                            using (SolidBrush dotB = new SolidBrush(UiTheme.SuccessText))
                            using (Pen dotP = new Pen(Color.FromArgb(200, 14, 17, 26), 1.2f * sc))
                            {
                                g.FillEllipse(dotB, dx, dy, dotD, dotD);
                                g.DrawEllipse(dotP, dx, dy, dotD, dotD);
                            }
                        }
                    }
                    else
                    {
                        Color borderC = isHover ? UiTheme.ValueText : Color.FromArgb(40, 51, 78);
                        using (Pen p = new Pen(borderC, isHover ? 1.6f * sc : 1f))
                        {
                            g.DrawPath(p, clipPath);
                        }
                    }

                    if (isHover)
                    {
                        bool isRemoveHover = (_hoverRemoveSlot == i);
                        RectangleF btnRect = GetRemoveButtonRect(rect, sc);
                        using (SolidBrush btnBg = new SolidBrush(isRemoveHover ? Color.FromArgb(230, 220, 68, 78) : Color.FromArgb(200, 18, 22, 34)))
                        using (Pen btnBorder = new Pen(isRemoveHover ? Color.FromArgb(255, 255, 130, 138) : Color.FromArgb(180, 120, 135, 165), 1f * sc))
                        {
                            g.FillEllipse(btnBg, btnRect);
                            g.DrawEllipse(btnBorder, btnRect);
                        }
                        float pad = btnRect.Width * 0.30f;
                        using (Pen xPen = new Pen(Color.White, Math.Max(1.4f, 1.5f * sc)))
                        {
                            xPen.StartCap = LineCap.Round;
                            xPen.EndCap = LineCap.Round;
                            g.DrawLine(xPen, btnRect.Left + pad, btnRect.Top + pad, btnRect.Right - pad, btnRect.Bottom - pad);
                            g.DrawLine(xPen, btnRect.Right - pad, btnRect.Top + pad, btnRect.Left + pad, btnRect.Bottom - pad);
                        }
                    }
                }
            }

            if (_entries.Count < MaxThumbs)
            {
                int addIdx = _entries.Count;
                RectangleF addRect = GetSlotRect(addIdx, sc);
                if (addRect.Right <= Width)
                {
                    bool isHover = (_hoverSlot == addIdx);
                    using (GraphicsPath addPath = UiTheme.CreateRoundedRect(addRect, radius))
                    using (SolidBrush addFill = new SolidBrush(isHover ? UiTheme.ControlHover : Color.FromArgb(20, 26, 42)))
                    using (Pen addPen = new Pen(isHover ? UiTheme.AccentBlue : Color.FromArgb(52, 66, 98), 1.2f * sc))
                    {
                        addPen.DashStyle = DashStyle.Dash;
                        g.FillPath(addFill, addPath);
                        g.DrawPath(addPen, addPath);
                    }

                    float cx = addRect.X + addRect.Width / 2f;
                    float cy = addRect.Y + addRect.Height / 2f;
                    float arm = 5.5f * sc;
                    using (Pen plusPen = new Pen(isHover ? UiTheme.TextPrimary : UiTheme.TextSecondary, 1.8f * sc))
                    {
                        plusPen.StartCap = LineCap.Round;
                        plusPen.EndCap = LineCap.Round;
                        g.DrawLine(plusPen, cx - arm, cy, cx + arm, cy);
                        g.DrawLine(plusPen, cx, cy - arm, cx, cy + arm);
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < _entries.Count; i++)
                {
                    _entries[i].Dispose();
                }
                _entries.Clear();
                _toolTip.Dispose();
                if (_contextMenu != null)
                {
                    _contextMenu.Dispose();
                    _contextMenu = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
