using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TeamsRoomsUsbStudio
{
    public enum ButtonTone
    {
        Primary,
        Surface,
        Success,
        Cyan,
        Warning,
        Danger
    }

    public enum ToastTone
    {
        Info,
        Success,
        Warning,
        Error
    }

    public static class UiScale
    {
        private static float _factor;

        public static float Factor
        {
            get
            {
                if (_factor <= 0.01f)
                {
                    try
                    {
                        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                        {
                            _factor = Math.Max(1.0f, Math.Min(2.5f, g.DpiX / 96.0f));
                        }
                    }
                    catch
                    {
                        _factor = 1.0f;
                    }
                }
                return _factor;
            }
        }

        public static int Px(int logicalPixels)
        {
            return (int)Math.Round(logicalPixels * Factor);
        }

        public static Padding Pad(int left, int top, int right, int bottom)
        {
            return new Padding(Px(left), Px(top), Px(right), Px(bottom));
        }

        public static Size Sz(int width, int height)
        {
            return new Size(Px(width), Px(height));
        }
    }

    internal static class GdiPaths
    {
        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return path;

            int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (d <= 1)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // =========================================================================
    // FLUENT BUTTON (DPI-AWARE, AUTO-FIT WIDTH, ZERO TRUNCATION, NO MNEMONIC BUG)
    // =========================================================================
    public class FluentButton : Button
    {
        private ButtonTone _tone = ButtonTone.Surface;
        private bool _hovered;
        private bool _pressed;
        private int _cornerRadius = 6;
        private bool _autoFitText = true;
        private int _minLogicalWidth = 0;

        public ButtonTone Tone
        {
            get { return _tone; }
            set { _tone = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(2, value); Invalidate(); }
        }

        public bool AutoFitText
        {
            get { return _autoFitText; }
            set { _autoFitText = value; EnsureTextFits(); Invalidate(); }
        }

        public int MinLogicalWidth
        {
            get { return _minLogicalWidth; }
            set { _minLogicalWidth = value; EnsureTextFits(); }
        }

        protected override bool ShowFocusCues
        {
            get { return false; }
        }

        public FluentButton()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.FlatStyle = FlatStyle.Flat;
            this.FlatAppearance.BorderSize = 0;
            this.UseMnemonic = false;
            this.Cursor = Cursors.Hand;
            this.Font = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold);
            this.Size = UiScale.Sz(120, 32);
            this.Margin = new Padding(0, 0, UiScale.Px(8), UiScale.Px(4));
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            EnsureTextFits();
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            EnsureTextFits();
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnsureTextFits();
        }

        public void EnsureTextFits()
        {
            if (!_autoFitText || String.IsNullOrEmpty(this.Text))
                return;
            if (this.Dock == DockStyle.Fill || this.Dock == DockStyle.Top || this.Dock == DockStyle.Bottom)
                return;

            Size measured = TextRenderer.MeasureText(
                this.Text,
                this.Font,
                new Size(4000, 400),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            int padX = UiScale.Px(26);
            int padY = UiScale.Px(12);
            int neededW = Math.Max(UiScale.Px(_minLogicalWidth), measured.Width + padX);
            int neededH = Math.Max(this.Height, measured.Height + padY);

            if (this.Width < neededW || this.Height < neededH)
            {
                this.Size = new Size(Math.Max(this.Width, neededW), neededH);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color parentBg = ResolveOpaqueBackColor(this.Parent, Color.FromArgb(17, 25, 44));
            using (var clearBrush = new SolidBrush(parentBg))
            {
                g.FillRectangle(clearBrush, this.ClientRectangle);
            }

            Rectangle rect = new Rectangle(1, 1, Math.Max(4, this.Width - 3), Math.Max(4, this.Height - 3));
            Color fillTop, fillBot, border, textCol;
            ResolvePalette(out fillTop, out fillBot, out border, out textCol);

            int rad = UiScale.Px(_cornerRadius);
            using (GraphicsPath path = GdiPaths.RoundedRect(rect, rad))
            {
                if (rect.Height > 2 && rect.Width > 2)
                {
                    using (var grad = new LinearGradientBrush(rect, fillTop, fillBot, LinearGradientMode.Vertical))
                    {
                        g.FillPath(grad, path);
                    }
                }
                using (var pen = new Pen(border, 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            int hPad = UiScale.Px(6);
            TextRenderer.DrawText(
                g,
                this.Text,
                this.Font,
                new Rectangle(hPad, 0, Math.Max(10, this.Width - hPad * 2), this.Height - 1),
                textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        internal static Color ResolveOpaqueBackColor(Control c, Color fallback)
        {
            while (c != null)
            {
                if (c.BackColor != Color.Transparent && c.BackColor.A == 255)
                    return c.BackColor;
                c = c.Parent;
            }
            return fallback;
        }

        private void ResolvePalette(out Color top, out Color bot, out Color border, out Color text)
        {
            if (!this.Enabled)
            {
                top = Color.FromArgb(22, 30, 48);
                bot = Color.FromArgb(19, 26, 42);
                border = Color.FromArgb(38, 52, 78);
                text = Color.FromArgb(100, 116, 139);
                return;
            }

            switch (_tone)
            {
                case ButtonTone.Primary:
                    top = _pressed ? Color.FromArgb(74, 78, 178) : (_hovered ? Color.FromArgb(114, 118, 232) : Color.FromArgb(96, 100, 212));
                    bot = _pressed ? Color.FromArgb(64, 68, 162) : (_hovered ? Color.FromArgb(92, 96, 208) : Color.FromArgb(79, 83, 188));
                    border = _hovered ? Color.FromArgb(148, 152, 248) : Color.FromArgb(112, 117, 226);
                    text = Color.White;
                    break;

                case ButtonTone.Success:
                    top = _pressed ? Color.FromArgb(5, 126, 88) : (_hovered ? Color.FromArgb(20, 192, 136) : Color.FromArgb(14, 166, 118));
                    bot = _pressed ? Color.FromArgb(4, 110, 78) : (_hovered ? Color.FromArgb(12, 162, 114) : Color.FromArgb(9, 140, 99));
                    border = _hovered ? Color.FromArgb(74, 222, 168) : Color.FromArgb(42, 196, 144);
                    text = Color.White;
                    break;

                case ButtonTone.Cyan:
                    top = _pressed ? Color.FromArgb(8, 120, 148) : (_hovered ? Color.FromArgb(16, 178, 212) : Color.FromArgb(10, 150, 182));
                    bot = _pressed ? Color.FromArgb(6, 104, 128) : (_hovered ? Color.FromArgb(9, 148, 178) : Color.FromArgb(7, 126, 156));
                    border = _hovered ? Color.FromArgb(86, 204, 248) : Color.FromArgb(46, 178, 224);
                    text = Color.White;
                    break;

                case ButtonTone.Warning:
                    top = _pressed ? Color.FromArgb(172, 98, 8) : (_hovered ? Color.FromArgb(236, 154, 18) : Color.FromArgb(206, 128, 10));
                    bot = _pressed ? Color.FromArgb(150, 86, 6) : (_hovered ? Color.FromArgb(208, 130, 10) : Color.FromArgb(180, 108, 8));
                    border = Color.FromArgb(245, 182, 38);
                    text = Color.White;
                    break;

                case ButtonTone.Danger:
                    top = _pressed ? Color.FromArgb(170, 30, 30) : (_hovered ? Color.FromArgb(232, 62, 62) : Color.FromArgb(204, 44, 44));
                    bot = _pressed ? Color.FromArgb(148, 24, 24) : (_hovered ? Color.FromArgb(202, 42, 42) : Color.FromArgb(176, 34, 34));
                    border = Color.FromArgb(244, 104, 104);
                    text = Color.White;
                    break;

                default: // Surface
                    top = _pressed ? Color.FromArgb(20, 29, 48) : (_hovered ? Color.FromArgb(37, 53, 86) : Color.FromArgb(26, 38, 64));
                    bot = _pressed ? Color.FromArgb(18, 26, 44) : (_hovered ? Color.FromArgb(30, 44, 72) : Color.FromArgb(21, 31, 53));
                    border = _hovered ? Color.FromArgb(82, 108, 162) : Color.FromArgb(48, 68, 106);
                    text = Color.FromArgb(232, 240, 250);
                    break;
            }
        }
    }

    // =========================================================================
    // KPI METRIC TILE (OWNER-DRAWN GDI+, ZERO CLIPPING AT ANY DPI, HOVER GLOW)
    // =========================================================================
    public class KpiMetricTile : Control
    {
        private string _category = "";
        private string _valueText = "";
        private string _subText = "";
        private Color _accentColor = Color.FromArgb(91, 95, 199);
        private Color _valueColor = Color.FromArgb(241, 245, 249);
        private bool _hovered;

        public string Category
        {
            get { return _category; }
            set { _category = value ?? ""; Invalidate(); }
        }

        public string ValueText
        {
            get { return _valueText; }
            set { _valueText = value ?? ""; Invalidate(); }
        }

        public string SubText
        {
            get { return _subText; }
            set { _subText = value ?? ""; Invalidate(); }
        }

        public Color AccentColor
        {
            get { return _accentColor; }
            set { _accentColor = value; Invalidate(); }
        }

        public Color ValueColor
        {
            get { return _valueColor; }
            set { _valueColor = value; Invalidate(); }
        }

        public KpiMetricTile()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            this.BackColor = Color.FromArgb(21, 31, 51);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color outerBg = FluentButton.ResolveOpaqueBackColor(this.Parent, Color.FromArgb(11, 17, 32));
            using (var cb = new SolidBrush(outerBg))
                g.FillRectangle(cb, this.ClientRectangle);

            Rectangle r = new Rectangle(0, 0, Math.Max(4, this.Width - 1), Math.Max(4, this.Height - 1));
            Color surface = _hovered ? Color.FromArgb(26, 39, 64) : this.BackColor;
            Color border = _hovered ? ControlPaint.Light(_accentColor, 0.08f) : Color.FromArgb(39, 56, 88);

            using (GraphicsPath gp = GdiPaths.RoundedRect(r, UiScale.Px(7)))
            {
                using (var fill = new SolidBrush(surface))
                    g.FillPath(fill, gp);

                g.SetClip(gp);
                using (var topBar = new SolidBrush(_accentColor))
                    g.FillRectangle(topBar, r.X, r.Y, r.Width, UiScale.Px(3));
                g.ResetClip();

                using (var pen = new Pen(border, 1f))
                    g.DrawPath(pen, gp);
            }

            int padX = UiScale.Px(12);
            int padTop = UiScale.Px(8);
            int availW = Math.Max(20, this.Width - padX * 2);

            // Status indicator dot top-right
            int dotSize = UiScale.Px(7);
            using (var dotBrush = new SolidBrush(_valueColor))
            {
                g.FillEllipse(dotBrush, this.Width - padX - dotSize, padTop + UiScale.Px(3), dotSize, dotSize);
            }

            using (var fCat = new Font("Segoe UI Semibold", 7.6f, FontStyle.Bold))
            using (var fVal = new Font("Segoe UI Semibold", 10.6f, FontStyle.Bold))
            using (var fSub = new Font("Segoe UI", 8.1f, FontStyle.Regular))
            {
                int hCat = TextRenderer.MeasureText(g, "A", fCat).Height;
                int hVal = TextRenderer.MeasureText(g, "Ag", fVal).Height;
                int hSub = TextRenderer.MeasureText(g, "Ag", fSub).Height;

                int totalTextH = hCat + hVal + hSub + UiScale.Px(4);
                int startY = Math.Max(UiScale.Px(6), (this.Height - totalTextH) / 2 + UiScale.Px(1));

                // Row 1: Category
                TextRenderer.DrawText(
                    g,
                    _category,
                    fCat,
                    new Rectangle(padX, startY, Math.Max(16, availW - dotSize - UiScale.Px(6)), hCat + 2),
                    Color.FromArgb(148, 163, 184),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                // Row 2: Main Value
                int yVal = startY + hCat + UiScale.Px(2);
                TextRenderer.DrawText(
                    g,
                    _valueText,
                    fVal,
                    new Rectangle(padX, yVal, availW, hVal + 2),
                    _valueColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                // Row 3: Subtitle
                int ySub = yVal + hVal + UiScale.Px(1);
                TextRenderer.DrawText(
                    g,
                    _subText,
                    fSub,
                    new Rectangle(padX, ySub, availW, hSub + 2),
                    Color.FromArgb(132, 148, 172),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }

    // =========================================================================
    // FLUENT TOGGLE SWITCH (DPI-AWARE, NO MNEMONIC BUG)
    // =========================================================================
    public class FluentToggle : Control
    {
        private bool _checked;
        private bool _hovered;
        private string _subtitle = "";
        private Color _activeColor = Color.FromArgb(91, 95, 199);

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
                    if (CheckedChanged != null)
                        CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public string Subtitle
        {
            get { return _subtitle; }
            set { _subtitle = value ?? ""; Invalidate(); }
        }

        public Color ActiveColor
        {
            get { return _activeColor; }
            set { _activeColor = value; Invalidate(); }
        }

        public FluentToggle()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            this.Cursor = Cursors.Hand;
            this.Size = UiScale.Sz(460, 29);
            this.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            this.ForeColor = Color.FromArgb(241, 245, 249);
            this.BackColor = Color.FromArgb(21, 31, 51);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (this.Enabled)
                this.Checked = !this.Checked;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (this.Enabled && e.KeyCode == Keys.Space)
            {
                this.Checked = !this.Checked;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg = FluentButton.ResolveOpaqueBackColor(this.Parent, this.BackColor);
            using (var b = new SolidBrush(bg))
                g.FillRectangle(b, this.ClientRectangle);

            int swW = UiScale.Px(38);
            int swH = UiScale.Px(20);
            int swY = String.IsNullOrEmpty(_subtitle) ? (this.Height - swH) / 2 : UiScale.Px(4);
            Rectangle trackRect = new Rectangle(UiScale.Px(2), swY, swW, swH);

            Color trackFill = _checked
                ? (_hovered ? ControlPaint.Light(_activeColor, 0.12f) : _activeColor)
                : (_hovered ? Color.FromArgb(52, 68, 98) : Color.FromArgb(35, 48, 74));

            Color trackBorder = _checked
                ? ControlPaint.Light(_activeColor, 0.22f)
                : Color.FromArgb(62, 80, 114);

            using (GraphicsPath tp = GdiPaths.RoundedRect(trackRect, swH / 2))
            {
                using (var tb = new SolidBrush(trackFill))
                    g.FillPath(tb, tp);
                using (var pen = new Pen(trackBorder, 1f))
                    g.DrawPath(pen, tp);
            }

            int pad = UiScale.Px(3);
            int knobSize = Math.Max(8, swH - pad * 2);
            int knobX = _checked ? (trackRect.Right - knobSize - pad) : (trackRect.X + pad);
            int knobY = trackRect.Y + pad;
            using (var kb = new SolidBrush(Color.White))
            {
                g.FillEllipse(kb, knobX, knobY, knobSize, knobSize);
            }

            int textX = trackRect.Right + UiScale.Px(10);
            int availW = Math.Max(40, this.Width - textX - UiScale.Px(4));
            if (String.IsNullOrEmpty(_subtitle))
            {
                TextRenderer.DrawText(
                    g,
                    this.Text,
                    this.Font,
                    new Rectangle(textX, 0, availW, this.Height),
                    this.Enabled ? this.ForeColor : Color.FromArgb(115, 130, 155),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
            else
            {
                using (var fTitle = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold))
                using (var fSub = new Font("Segoe UI", 8.1f, FontStyle.Regular))
                {
                    int hTitle = TextRenderer.MeasureText(g, "Ag", fTitle).Height;
                    TextRenderer.DrawText(
                        g,
                        this.Text,
                        fTitle,
                        new Rectangle(textX, UiScale.Px(2), availW, hTitle + 2),
                        this.ForeColor,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                    int subY = UiScale.Px(3) + hTitle;
                    TextRenderer.DrawText(
                        g,
                        _subtitle,
                        fSub,
                        new Rectangle(textX, subY, availW, Math.Max(16, this.Height - subY - 2)),
                        Color.FromArgb(148, 163, 184),
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    // =========================================================================
    // FLUENT CARD (DPI-SCALED HEADER BAND, NON-COLLIDING SUBTITLE & PILL BADGE)
    // =========================================================================
    public class FluentCard : Panel
    {
        private string _title = "";
        private string _subtitle = "";
        private string _badgeText = "";
        private Color _badgeColor = Color.FromArgb(16, 185, 129);
        private Color _accentColor = Color.FromArgb(91, 95, 199);

        public string Title
        {
            get { return _title; }
            set { _title = value ?? ""; Invalidate(); }
        }

        public string Subtitle
        {
            get { return _subtitle; }
            set { _subtitle = value ?? ""; Invalidate(); }
        }

        public string BadgeText
        {
            get { return _badgeText; }
            set { _badgeText = value ?? ""; Invalidate(); }
        }

        public Color BadgeColor
        {
            get { return _badgeColor; }
            set { _badgeColor = value; Invalidate(); }
        }

        public Color AccentColor
        {
            get { return _accentColor; }
            set { _accentColor = value; Invalidate(); }
        }

        private int HeaderBandHeight
        {
            get { return UiScale.Px(42); }
        }

        public FluentCard()
        {
            this.DoubleBuffered = true;
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.BackColor = Color.FromArgb(21, 31, 51);
            this.Margin = new Padding(0);
            int hdrH = HeaderBandHeight;
            this.Padding = new Padding(UiScale.Px(14), hdrH + UiScale.Px(10), UiScale.Px(14), UiScale.Px(12));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color outerBg = FluentButton.ResolveOpaqueBackColor(this.Parent, Color.FromArgb(11, 17, 32));
            using (var cb = new SolidBrush(outerBg))
                g.FillRectangle(cb, this.ClientRectangle);

            int hdrH = HeaderBandHeight;
            Rectangle cardRect = new Rectangle(0, 0, Math.Max(6, this.Width - 1), Math.Max(6, this.Height - 1));
            using (GraphicsPath path = GdiPaths.RoundedRect(cardRect, UiScale.Px(8)))
            {
                using (var fill = new SolidBrush(this.BackColor))
                    g.FillPath(fill, path);

                g.SetClip(path);
                using (var hdrFill = new SolidBrush(Color.FromArgb(26, 38, 63)))
                    g.FillRectangle(hdrFill, cardRect.X, cardRect.Y, cardRect.Width, hdrH);
                using (var topBar = new SolidBrush(_accentColor))
                    g.FillRectangle(topBar, cardRect.X, cardRect.Y, cardRect.Width, UiScale.Px(3));
                g.ResetClip();

                using (var borderPen = new Pen(Color.FromArgb(39, 56, 88), 1f))
                    g.DrawPath(borderPen, path);
            }

            using (var sepPen = new Pen(Color.FromArgb(36, 52, 82), 1f))
                g.DrawLine(sepPen, 1, hdrH, this.Width - 2, hdrH);

            int padX = UiScale.Px(14);
            int rightLimit = this.Width - padX;

            // 1. Draw Right Status Pill Badge First
            if (!String.IsNullOrEmpty(_badgeText))
            {
                using (var bf = new Font("Segoe UI Semibold", 7.8f, FontStyle.Bold))
                {
                    Size bs = TextRenderer.MeasureText(g, _badgeText, bf, new Size(1000, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    int bw = bs.Width + UiScale.Px(18);
                    int bh = Math.Max(UiScale.Px(22), bs.Height + UiScale.Px(6));
                    int by = (hdrH - bh) / 2 + UiScale.Px(1);
                    Rectangle br = new Rectangle(this.Width - padX - bw, by, bw, bh);
                    rightLimit = br.Left - UiScale.Px(12);

                    using (GraphicsPath bp = GdiPaths.RoundedRect(br, bh / 2))
                    {
                        using (var bFill = new SolidBrush(Color.FromArgb(38, _badgeColor)))
                            g.FillPath(bFill, bp);
                        using (var bPen = new Pen(_badgeColor, 1f))
                            g.DrawPath(bPen, bp);
                    }
                    TextRenderer.DrawText(
                        g,
                        _badgeText,
                        bf,
                        br,
                        _badgeColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
            }

            // 2. Draw Card Title (Vertically Centered in HeaderBandHeight, Zero Clipping!)
            using (var titleFont = new Font("Segoe UI Semibold", 10.0f, FontStyle.Bold))
            {
                int maxTitleW = Math.Max(40, rightLimit - padX);
                Size tSize = TextRenderer.MeasureText(g, _title, titleFont, new Size(4000, 200), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int actualTitleW = Math.Min(maxTitleW, tSize.Width + UiScale.Px(4));

                TextRenderer.DrawText(
                    g,
                    _title,
                    titleFont,
                    new Rectangle(padX, UiScale.Px(1), actualTitleW, hdrH - UiScale.Px(1)),
                    Color.White,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                // 3. Draw Optional Subtitle Only If Generous Horizontal Space Remains
                if (!String.IsNullOrEmpty(_subtitle))
                {
                    int subX = padX + actualTitleW + UiScale.Px(8);
                    int subW = rightLimit - subX;
                    if (subW >= UiScale.Px(95))
                    {
                        using (var subFont = new Font("Segoe UI", 8.3f, FontStyle.Regular))
                        {
                            TextRenderer.DrawText(
                                g,
                                "•  " + _subtitle,
                                subFont,
                                new Rectangle(subX, UiScale.Px(2), subW, hdrH - UiScale.Px(2)),
                                Color.FromArgb(148, 163, 184),
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                        }
                    }
                }
            }
        }
    }

    // =========================================================================
    // WORKFLOW STEPPER BAR (EXACT EDGE-TO-EDGE PIXEL ALIGNMENT, NO MNEMONIC BUG)
    // =========================================================================
    public class WorkflowStepperBar : Control
    {
        public class StepItem
        {
            public string Title;
            public string CompactTitle;
            public string ShortBadge;
            public bool Completed;
        }

        private readonly List<StepItem> _steps = new List<StepItem>();
        private int _selectedIndex;
        private int _hoverIndex = -1;

        public event Action<int> StepSelected;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set { _selectedIndex = value; Invalidate(); }
        }

        public WorkflowStepperBar()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Height = UiScale.Px(44);
            this.BackColor = Color.FromArgb(14, 21, 38);
            this.Cursor = Cursors.Hand;
        }

        public void SetSteps(string[] titles, string[] compactTitles = null)
        {
            _steps.Clear();
            for (int i = 0; i < titles.Length; i++)
            {
                string compact = (compactTitles != null && i < compactTitles.Length && !String.IsNullOrEmpty(compactTitles[i]))
                    ? compactTitles[i]
                    : titles[i];
                _steps.Add(new StepItem { Title = titles[i], CompactTitle = compact, ShortBadge = "", Completed = false });
            }
            Invalidate();
        }

        public void SetStepState(int index, bool completed, string badge)
        {
            if (index < 0 || index >= _steps.Count) return;
            _steps[index].Completed = completed;
            _steps[index].ShortBadge = badge ?? "";
            Invalidate();
        }

        private Rectangle GetStepBounds(int index)
        {
            int count = _steps.Count;
            int outerPad = UiScale.Px(16);
            int gap = UiScale.Px(8);
            int totalAvail = Math.Max(140, this.Width - outerPad * 2 - gap * (count - 1));

            int xStart = outerPad + (index * totalAvail) / count + index * gap;
            int xEnd = outerPad + ((index + 1) * totalAvail) / count + index * gap;
            int padY = UiScale.Px(5);
            return new Rectangle(xStart, padY, Math.Max(20, xEnd - xStart), Math.Max(16, this.Height - padY * 2));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = HitTestStep(e.Location);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitTestStep(e.Location);
                if (idx >= 0 && idx < _steps.Count)
                {
                    _selectedIndex = idx;
                    Invalidate();
                    if (StepSelected != null) StepSelected(idx);
                }
            }
            base.OnMouseClick(e);
        }

        private int HitTestStep(Point pt)
        {
            for (int i = 0; i < _steps.Count; i++)
            {
                if (GetStepBounds(i).Contains(pt))
                    return i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (var bg = new SolidBrush(this.BackColor))
                g.FillRectangle(bg, this.ClientRectangle);

            using (var borderPen = new Pen(Color.FromArgb(35, 50, 78), 1f))
            {
                g.DrawLine(borderPen, 0, 0, this.Width, 0);
                g.DrawLine(borderPen, 0, this.Height - 1, this.Width, this.Height - 1);
            }

            if (_steps.Count == 0) return;

            int circleD = UiScale.Px(20);
            int rad = UiScale.Px(6);

            using (var fNum = new Font("Segoe UI Semibold", 8.2f, FontStyle.Bold))
            using (var fActive = new Font("Segoe UI Semibold", 8.8f, FontStyle.Bold))
            using (var fNormal = new Font("Segoe UI Semibold", 8.6f, FontStyle.Regular))
            {
                for (int i = 0; i < _steps.Count; i++)
                {
                    bool active = (i == _selectedIndex);
                    bool hover = (i == _hoverIndex);
                    var st = _steps[i];

                    Rectangle pill = GetStepBounds(i);
                    Color pillFill = active
                        ? Color.FromArgb(33, 46, 82)
                        : (hover ? Color.FromArgb(24, 35, 60) : Color.FromArgb(18, 27, 46));
                    Color pillBorder = active
                        ? Color.FromArgb(105, 110, 228)
                        : (hover ? Color.FromArgb(62, 82, 124) : Color.FromArgb(33, 48, 76));

                    using (GraphicsPath gp = GdiPaths.RoundedRect(pill, rad))
                    {
                        using (var b = new SolidBrush(pillFill))
                            g.FillPath(b, gp);
                        using (var p = new Pen(pillBorder, 1f))
                            g.DrawPath(p, gp);
                    }

                    if (active)
                    {
                        int indPad = UiScale.Px(10);
                        int indH = UiScale.Px(3);
                        using (var ind = new SolidBrush(Color.FromArgb(108, 114, 236)))
                            g.FillRectangle(ind, pill.X + indPad, pill.Bottom - indH, Math.Max(10, pill.Width - indPad * 2), indH);
                    }

                    int cLeft = pill.X + UiScale.Px(9);
                    Rectangle circle = new Rectangle(cLeft, pill.Y + (pill.Height - circleD) / 2, circleD, circleD);
                    Color cFill = st.Completed
                        ? Color.FromArgb(16, 185, 129)
                        : (active ? Color.FromArgb(91, 95, 199) : Color.FromArgb(40, 56, 86));
                    using (var cb = new SolidBrush(cFill))
                        g.FillEllipse(cb, circle);

                    string numTxt = st.Completed ? "✓" : ((i + 1).ToString());
                    TextRenderer.DrawText(
                        g,
                        numTxt,
                        fNum,
                        circle,
                        Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                    int txtX = circle.Right + UiScale.Px(7);
                    int txtW = Math.Max(16, pill.Right - txtX - UiScale.Px(6));
                    Font stepFont = active ? fActive : fNormal;
                    string labelToDraw = st.Title;
                    if (!String.IsNullOrEmpty(st.CompactTitle) && st.CompactTitle != st.Title)
                    {
                        Size fullSz = TextRenderer.MeasureText(g, st.Title, stepFont, new Size(2000, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                        if (fullSz.Width > txtW)
                            labelToDraw = st.CompactTitle;
                    }

                    TextRenderer.DrawText(
                        g,
                        labelToDraw,
                        stepFont,
                        new Rectangle(txtX, pill.Y, txtW, pill.Height),
                        active ? Color.White : Color.FromArgb(192, 204, 222),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    // =========================================================================
    // FLUENT PROGRESS BAR (DPI-SCALED)
    // =========================================================================
    public class FluentProgressBar : Control
    {
        private int _value;

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (_value != clamped)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        public FluentProgressBar()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Size = UiScale.Sz(260, 20);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color outer = FluentButton.ResolveOpaqueBackColor(this.Parent, Color.FromArgb(17, 25, 44));
            using (var ob = new SolidBrush(outer))
                g.FillRectangle(ob, this.ClientRectangle);

            Rectangle track = new Rectangle(0, 1, Math.Max(4, this.Width - 1), Math.Max(4, this.Height - 2));
            using (GraphicsPath tp = GdiPaths.RoundedRect(track, track.Height / 2))
            {
                using (var tb = new SolidBrush(Color.FromArgb(11, 16, 29)))
                    g.FillPath(tb, tp);

                if (_value > 0)
                {
                    int fillW = Math.Max(10, (int)((track.Width * _value) / 100.0));
                    Rectangle fillRect = new Rectangle(track.X, track.Y, Math.Min(track.Width, fillW), track.Height);
                    g.SetClip(tp);
                    using (var grad = new LinearGradientBrush(track, Color.FromArgb(91, 95, 199), Color.FromArgb(6, 182, 212), LinearGradientMode.Horizontal))
                    {
                        g.FillRectangle(grad, fillRect);
                    }
                    g.ResetClip();
                }

                using (var pen = new Pen(Color.FromArgb(42, 58, 92), 1f))
                    g.DrawPath(pen, tp);
            }

            if (_value > 0)
            {
                using (var pf = new Font("Segoe UI Semibold", 7.6f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(
                        g,
                        _value + "%",
                        pf,
                        track,
                        Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    // =========================================================================
    // TOAST NOTIFICATION BANNER (DPI-SCALED, NO MNEMONIC BUG)
    // =========================================================================
    public class ToastNotificationBanner : Panel
    {
        private ToastTone _tone = ToastTone.Info;
        private string _message = "";
        private readonly System.Windows.Forms.Timer _hideTimer;

        public ToastNotificationBanner()
        {
            this.DoubleBuffered = true;
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Height = UiScale.Px(36);
            this.Dock = DockStyle.Top;
            this.Visible = false;

            _hideTimer = new System.Windows.Forms.Timer();
            _hideTimer.Interval = 6500;
            _hideTimer.Tick += (s, e) =>
            {
                _hideTimer.Stop();
                this.Visible = false;
            };

            this.Cursor = Cursors.Hand;
            this.Click += (s, e) =>
            {
                _hideTimer.Stop();
                this.Visible = false;
            };
        }

        public void ShowToast(ToastTone tone, string message, int autoHideMs = 6000)
        {
            _tone = tone;
            _message = message ?? "";
            this.Visible = true;
            this.Invalidate();
            _hideTimer.Stop();
            if (autoHideMs > 0)
            {
                _hideTimer.Interval = autoHideMs;
                _hideTimer.Start();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _hideTimer != null)
                _hideTimer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg, accent, fg;
            string prefix;
            switch (_tone)
            {
                case ToastTone.Success:
                    bg = Color.FromArgb(14, 42, 34);
                    accent = Color.FromArgb(16, 185, 129);
                    fg = Color.FromArgb(167, 243, 208);
                    prefix = "✓  ";
                    break;
                case ToastTone.Warning:
                    bg = Color.FromArgb(46, 34, 14);
                    accent = Color.FromArgb(245, 158, 11);
                    fg = Color.FromArgb(253, 230, 138);
                    prefix = "!  ";
                    break;
                case ToastTone.Error:
                    bg = Color.FromArgb(48, 18, 22);
                    accent = Color.FromArgb(239, 68, 68);
                    fg = Color.FromArgb(254, 202, 202);
                    prefix = "✕  ";
                    break;
                default:
                    bg = Color.FromArgb(15, 36, 52);
                    accent = Color.FromArgb(6, 182, 212);
                    fg = Color.FromArgb(186, 230, 253);
                    prefix = "●  ";
                    break;
            }

            using (var b = new SolidBrush(bg))
                g.FillRectangle(b, this.ClientRectangle);
            using (var ab = new SolidBrush(accent))
                g.FillRectangle(ab, 0, 0, UiScale.Px(5), this.Height);
            using (var p = new Pen(accent, 1f))
                g.DrawLine(p, 0, this.Height - 1, this.Width, this.Height - 1);

            int padX = UiScale.Px(16);
            int dismissW = UiScale.Px(90);
            using (var mf = new Font("Segoe UI Semibold", 8.9f, FontStyle.Bold))
            using (var df = new Font("Segoe UI", 8.1f, FontStyle.Regular))
            {
                TextRenderer.DrawText(
                    g,
                    prefix + _message,
                    mf,
                    new Rectangle(padX, 0, Math.Max(50, this.Width - padX - dismissW - UiScale.Px(12)), this.Height),
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(
                    g,
                    "[Dismiss]",
                    df,
                    new Rectangle(this.Width - dismissW - padX, 0, dismissW, this.Height),
                    Color.FromArgb(148, 163, 184),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }

    // =========================================================================
    // PORTAL LAUNCH TILE (OWNER-DRAWN INTERACTIVE CLOUD PORTAL CARD)
    // =========================================================================
    public class PortalLaunchTile : Control
    {
        public string Title { get; set; }
        public string Description { get; set; }
        public string UrlLabel { get; set; }
        public string ActionBadge { get; set; }
        public Color AccentColor { get; set; }

        private bool _hovered;
        private bool _pressed;

        public PortalLaunchTile()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            this.Cursor = Cursors.Hand;
            this.BackColor = Color.FromArgb(13, 20, 35);
            this.AccentColor = Color.FromArgb(91, 95, 199);
            this.ActionBadge = "Open  ↗";
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color outer = FluentButton.ResolveOpaqueBackColor(this.Parent, Color.FromArgb(21, 31, 51));
            using (var ob = new SolidBrush(outer))
                g.FillRectangle(ob, this.ClientRectangle);

            Rectangle r = new Rectangle(0, 0, Math.Max(10, this.Width - 1), Math.Max(10, this.Height - 1));
            Color fillCol = _pressed
                ? Color.FromArgb(18, 28, 48)
                : (_hovered ? Color.FromArgb(20, 32, 56) : this.BackColor);
            Color borderCol = _hovered ? ControlPaint.Light(this.AccentColor, 0.1f) : Color.FromArgb(39, 56, 88);

            using (GraphicsPath gp = GdiPaths.RoundedRect(r, UiScale.Px(7)))
            {
                using (var fill = new SolidBrush(fillCol))
                    g.FillPath(fill, gp);

                g.SetClip(gp);
                using (var bar = new SolidBrush(this.AccentColor))
                    g.FillRectangle(bar, r.X, r.Y, UiScale.Px(4), r.Height);
                g.ResetClip();

                using (var pen = new Pen(borderCol, 1f))
                    g.DrawPath(pen, gp);
            }

            int padX = UiScale.Px(14);
            int rightX = this.Width - padX;

            // Right Action Pill ("Open ↗")
            int pillW = UiScale.Px(82);
            int pillH = UiScale.Px(26);
            Rectangle pillRect = new Rectangle(rightX - pillW, Math.Max(UiScale.Px(6), (this.Height - pillH) / 2), pillW, pillH);
            using (GraphicsPath pp = GdiPaths.RoundedRect(pillRect, pillH / 2))
            {
                Color pBg = _hovered ? this.AccentColor : Color.FromArgb(34, this.AccentColor);
                using (var pb = new SolidBrush(pBg))
                    g.FillPath(pb, pp);
                using (var pPen = new Pen(this.AccentColor, 1f))
                    g.DrawPath(pPen, pp);
            }

            using (var fPill = new Font("Segoe UI Semibold", 8.2f, FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g,
                    this.ActionBadge ?? "Open  ↗",
                    fPill,
                    pillRect,
                    _hovered ? Color.White : ControlPaint.Light(this.AccentColor, 0.35f),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            int textW = Math.Max(40, pillRect.Left - padX - UiScale.Px(12));
            using (var fTitle = new Font("Segoe UI Semibold", 9.3f, FontStyle.Bold))
            using (var fDesc = new Font("Segoe UI", 8.2f, FontStyle.Regular))
            using (var fUrl = new Font("Consolas", 7.8f, FontStyle.Regular))
            {
                int hT = TextRenderer.MeasureText(g, "Ag", fTitle).Height;
                int hD = TextRenderer.MeasureText(g, "Ag", fDesc).Height;
                int hU = TextRenderer.MeasureText(g, "Ag", fUrl).Height;

                bool showUrl = (this.Height >= hT + hD + hU + UiScale.Px(16)) && !String.IsNullOrEmpty(this.UrlLabel);
                bool showTwoLineDesc = (this.Height >= hT + hD * 2 + (showUrl ? hU : 0) + UiScale.Px(18));
                int descBoxH = showTwoLineDesc ? (hD * 2 + 2) : (hD + 2);
                int totalH = hT + descBoxH + (showUrl ? hU + UiScale.Px(2) : 0) + UiScale.Px(2);
                int y = Math.Max(UiScale.Px(5), (this.Height - totalH) / 2);

                TextRenderer.DrawText(
                    g,
                    this.Title ?? "",
                    fTitle,
                    new Rectangle(padX, y, textW, hT + 2),
                    Color.FromArgb(241, 245, 249),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                int yDesc = y + hT + UiScale.Px(2);
                TextRenderer.DrawText(
                    g,
                    this.Description ?? "",
                    fDesc,
                    new Rectangle(padX, yDesc, textW, descBoxH),
                    Color.FromArgb(148, 163, 184),
                    TextFormatFlags.Left | TextFormatFlags.EndEllipsis | (showTwoLineDesc ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine) | TextFormatFlags.NoPrefix);

                if (showUrl)
                {
                    int yUrl = yDesc + descBoxH + UiScale.Px(1);
                    TextRenderer.DrawText(
                        g,
                        this.UrlLabel,
                        fUrl,
                        new Rectangle(padX, yUrl, textW, hU + 2),
                        ControlPaint.Light(this.AccentColor, 0.25f),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
