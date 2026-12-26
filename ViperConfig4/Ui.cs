// ViperV4Pro-OpenConfig, non-commercial derivative. See LICENSE.
// Original author: Qiye-Theideamaker
// Upstream co-author: loannes
// https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ViperConfig4
{
    static class Ui
    {
        public static readonly Color Ink = Gray(199), Muted = Gray(160), Line = Gray(58),
            Field = Gray(17), Canvas = Gray(34), Panel = Gray(28), Rail = Gray(20),
            Green = Color.FromArgb(68, 214, 44), Tint = Color.FromArgb(33, 47, 32),
            Error = Color.FromArgb(255, 112, 105);
        // Razer Viper V4 Pro imagery, cropped/converted for offline display. Copyright Razer Inc.
        // https://synapse.razer.com/products/229/229_0/PluginImages/229_0_0_dashboard3x.png
        // https://synapse.razer.com/products/229/static/media/dongle.906ae2ee.avif
        public static readonly Bitmap MouseImage = new Bitmap(typeof(Ui), "viper.png");
        public static readonly Bitmap ReceiverImage = new Bitmap(typeof(Ui), "receiver.png");

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        public static void DarkChrome(Form form)
        {
            form.HandleCreated += (s,e) => {
                int on = 1;
                try { DwmSetWindowAttribute(form.Handle, 20, ref on, 4); }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            };
        }
        public static Color Gray(int level) { return Color.FromArgb(level, level, level); }
        public static bool Chinese;
        public static Font Font(int pixels, bool bold = false)
        {
            return new Font(Chinese ? "Microsoft YaHei UI" : "Segoe UI", pixels,
                bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        public static Font Number(int pixels)
        {
            return new Font("Segoe UI Semibold", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }
        public static void Box(Graphics g, Rectangle r, int radius, Color fill, Color border)
        {
            if (r.Width < 2 || r.Height < 2) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Math.Min(Math.Min(r.Width, r.Height) - 1, radius * 2);
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
                path.CloseFigure();
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(border)) g.DrawPath(p, path);
            }
        }
        public const TextFormatFlags TextFlags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        public static void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color,
            StringAlignment align = StringAlignment.Near)
        {
            var hint = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var format = new StringFormat(StringFormat.GenericTypographic) {
                Alignment = align, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var brush = new SolidBrush(color))
                g.DrawString(text, font, brush, bounds, format);
            g.TextRenderingHint = hint;
        }

        // lucide-static 0.468.0, ISC (lucide-LICENSE.txt). 10 columns of 48px monochrome masks.
        const string Icons = "gauge scan-line chart-spline mouse keyboard battery-charging activity cpu heart bug refresh-cw folder-open download languages undo-2 redo-2 check plus minus chevron-down chevron-right chevron-up chevron-left rotate-ccw arrow-up arrow-down copy trash-2 save upload play circle square list-x info x target settings-2 radio zap battery-full battery-low battery-medium battery battery-warning cable circle-check arrow-up-right plug-2 circle-dot sliders-horizontal timer mouse-pointer-2 crosshair move-horizontal move-vertical list-filter lock-keyhole scan swatch-book waypoints pause clipboard external-link file-text unplug circle-alert circle-power moon antenna usb waves focus layers-2 square-activity mouse-pointer-click orbit circle-help panel-left-open";
        static readonly string[] Names = Icons.Split(' ');
        static readonly Bitmap Atlas = new Bitmap(typeof(Ui), "lucide.png");

        public static void Icon(Graphics g, string name, int x, int y, int size, Color color)
        {
            int i = Array.IndexOf(Names, name);
            if (i < 0) return;
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var attr = new ImageAttributes())
            {
                attr.SetColorMatrix(new ColorMatrix { Matrix40 = color.R / 255f, Matrix41 = color.G / 255f,
                    Matrix42 = color.B / 255f, Matrix33 = color.A / 255f });
                g.DrawImage(Atlas, new Rectangle(x, y, size, size), i % 10 * 48, i / 10 * 48, 48, 48, GraphicsUnit.Pixel, attr);
            }
            g.Restore(state);
        }
    }

    sealed class BufferedPanel : Panel
    {
        public BufferedPanel() { DoubleBuffered = true; }
    }

    sealed class DeviceReadOverlay : Control
    {
        readonly Timer _timer = new Timer { Interval = 30 };
        readonly Bitmap _backdrop;
        readonly Font _title = Ui.Font(20, true);
        int _angle;

        public DeviceReadOverlay(string message, Control backdropSource)
        {
            Dock = DockStyle.Fill;
            DoubleBuffered = ResizeRedraw = true;
            Cursor = Cursors.WaitCursor;
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = message;
            BackColor = Ui.Gray(13);
            if (backdropSource != null) _backdrop = CaptureBackdrop(backdropSource);

            _timer.Tick += (s,e) => {
                _angle = (_angle + 12) % 360;
                Invalidate(new Rectangle(Width / 2 - 30, Height / 2 - 50, 60, 60));
            };
            _timer.Start();
        }

        // WinForms transparency skips siblings. Fall back to the solid backdrop if a control cannot print.
        static Bitmap CaptureBackdrop(Control owner)
        {
            if (owner.ClientSize.Width <= 0 || owner.ClientSize.Height <= 0) return null;
            Bitmap image = null;
            try
            {
                image = new Bitmap(owner.ClientSize.Width, owner.ClientSize.Height);
                using (var g = Graphics.FromImage(image)) g.Clear(owner.BackColor);
                for (int i = owner.Controls.Count - 1; i >= 0; i--)
                {
                    var child = owner.Controls[i];
                    if (child.Visible) child.DrawToBitmap(image, child.Bounds);
                }
                using (var g = Graphics.FromImage(image))
                using (var shade = new SolidBrush(Color.FromArgb(158, Color.Black)))
                    g.FillRectangle(shade, owner.ClientRectangle);
                return image;
            }
            catch (ArgumentException) { }
            catch (ExternalException) { }
            if (image != null) image.Dispose();
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int x = Width / 2, y = Height / 2;
            if (_backdrop != null && _backdrop.Size == ClientSize)
                g.DrawImageUnscaled(_backdrop, 0, 0);
            Ui.Box(g, new Rectangle(x - 158, y - 76, 316, 152), 8, Ui.Panel, Ui.Line);
            var ring = new Rectangle(x - 25, y - 45, 50, 50);
            using (var track = new Pen(Ui.Line, 3))
            using (var arc = new Pen(Ui.Green, 3))
            {
                arc.StartCap = arc.EndCap = LineCap.Round;
                g.DrawEllipse(track, ring);
                g.DrawArc(arc, ring, _angle, 105);
            }
            Ui.DrawText(g, AccessibleName, _title, new Rectangle(x - 150, y + 20, 300, 32),
                Ui.Gray(238), StringAlignment.Center);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                if (_backdrop != null) _backdrop.Dispose();
                _title.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Keep WinForms' native focus scrolling, but clip its light non-client scrollbar.
    sealed class PageViewport : Panel
    {
        public const int Gutter = 18;
        readonly Panel _clip = new BufferedPanel();
        Panel _active;
        int _grab;

        public PageViewport()
        {
            DoubleBuffered = true;
            Controls.Add(_clip);
            Resize += (s,e) => {
                _clip.Size = new Size(Math.Max(0, Width - Gutter), Height);
                foreach (Control page in _clip.Controls) page.Height = Height;
                Invalidate();
            };
        }
        public Panel AddPage(int contentWidth)
        {
            // A hidden wide page must never inherit the narrow page's width and create a native horizontal bar.
            var page = new BufferedPanel {
                Visible = false, BackColor = Ui.Canvas, AutoScroll = true,
                Size = new Size(contentWidth + SystemInformation.VerticalScrollBarWidth, Height)
            };
            page.VisibleChanged += (s,e) => { if (page.Visible) { _active = page; Invalidate(); } };
            page.Layout += (s,e) => Invalidate();
            page.Scroll += (s,e) => Invalidate();
            page.MouseWheel += (s,e) => Invalidate();
            page.Paint += (s,e) => Invalidate(new Rectangle(Width - Gutter, 0, Gutter, Height));
            _clip.Controls.Add(page);
            return page;
        }
        Rectangle Thumb
        {
            get
            {
                if (_active == null || !_active.VerticalScroll.Visible || Height < 32) return Rectangle.Empty;
                int extent = _active.DisplayRectangle.Height;
                if (extent <= Height) return Rectangle.Empty;
                int h = Math.Max(32, Height * Height / extent);
                int top = -_active.AutoScrollPosition.Y * (Height - h) / (extent - Height);
                return new Rectangle(Width - 9, top, 5, h);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color color = Ui.Gray(Capture ? 165 : 86);
            Ui.Box(e.Graphics, Thumb, 3, color, color);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            var r = Thumb;
            if (e.Button != MouseButtons.Left || r.IsEmpty) return;
            _grab = e.Y >= r.Top && e.Y < r.Bottom ? e.Y - r.Top : r.Height/2;
            Capture = true;
            OnMouseMove(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var r = Thumb;
            if (!Capture || e.Button != MouseButtons.Left || r.IsEmpty || r.Height >= Height) return;
            int y = Math.Max(0, Math.Min(Height - r.Height, e.Y - _grab));
            _active.AutoScrollPosition = new Point(0, y * (_active.DisplayRectangle.Height - Height) / (Height - r.Height));
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) { Capture = false; Invalidate(); }
    }

    sealed class UiCaption : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Font.Size < 16 || Padding != Padding.Empty)
            {
                base.OnPaint(e);
                return;
            }
            Ui.DrawText(e.Graphics, Text, Font, Rectangle.Inflate(ClientRectangle, -4, 0), ForeColor,
                TextAlign == ContentAlignment.MiddleCenter ? StringAlignment.Center :
                TextAlign == ContentAlignment.MiddleRight ? StringAlignment.Far : StringAlignment.Near);
        }
    }

    class UiButton : Button
    {
        public bool Primary, Quiet, Navigation, Stage, Emblem, Segment, Pending, Pill;
        public int IconSize = 17;
        public Color Dot = Color.Empty;
        public string Glyph;
        bool _selected, _hot, _pressed;
        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }
        public UiButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            ForeColor = Ui.Ink;
            Font = Ui.Font(15);
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            DoubleBuffered = true;
            MouseEnter += (s, e) => { _hot = true; Invalidate(); };
            MouseLeave += (s, e) => { _hot = _pressed = false; Invalidate(); };
            MouseDown += (s, e) => { _pressed = true; Invalidate(); };
            MouseUp += (s, e) => { _pressed = false; Invalidate(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            // ButtonBase can skip the background pass when drawing into a reused buffer.
            g.Clear(Parent is UiNumber ? Ui.Field : Parent == null ? Ui.Canvas : Parent.BackColor);
            if (Segment)
            {
                // The outer pill extends into each child's rectangular paint area.
                var outline = Parent.ClientRectangle;
                outline.Offset(-Left, -Top);
                Ui.Box(g, outline, outline.Height/2, Ui.Canvas, Ui.Gray(92));
            }
            bool hover = Enabled && _hot;
            if (Emblem)
            {
                var bg = hover ? Color.FromArgb(104,235,78) : Ui.Green;
                Ui.Box(g, new Rectangle((Width - 30)/2, (Height - 30)/2, 30, 30), 15, bg,
                    Focused && ShowFocusCues ? Ui.Ink : bg);
                Ui.Icon(g, Glyph, (Width-IconSize)/2, (Height-IconSize)/2, IconSize, Ui.Rail);
                return;
            }
            if (Stage)
            {
                var circle = Rectangle.Inflate(ClientRectangle, -2, -2);
                var bg = Selected ? Ui.Green : hover ? Ui.Gray(78) : Ui.Gray(50);
                Ui.Box(g, circle, 22, bg, Focused && ShowFocusCues ? Ui.Ink : bg);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 2, Width, Height-2), Selected ? Ui.Field : Ui.Ink, Ui.TextFlags | TextFormatFlags.HorizontalCenter);
                return;
            }
            bool solid = Primary || (Segment && Selected);
            Color fill = !Enabled ? (Quiet ? Color.Transparent : Ui.Gray(36))
                : solid ? (_pressed ? Color.FromArgb(63,184,42) : hover ? Color.FromArgb(104,235,78) : Ui.Green)
                : Selected && Navigation ? Ui.Gray(45)
                : hover ? Ui.Gray(_pressed ? 61 : 42)
                : Quiet ? Color.Transparent : Ui.Canvas;
            Color stroke = Focused && ShowFocusCues ? Ui.Ink : (Primary || Quiet || Segment || !Enabled) ? fill :
                Selected ? Ui.Green : hover ? Ui.Gray(154) : Ui.Gray(92);
            Color ink = !Enabled ? Ui.Gray(110) : solid ? Ui.Field : Selected && !Navigation && Quiet ? Ui.Green :
                Selected || hover ? Ui.Gray(238) : ForeColor;
            Ui.Box(g, ClientRectangle, Primary || Segment || Pill ? Height / 2 : Navigation ? 4 : Quiet ? 6 : 3, fill, stroke);
            if (Pending)
                using (var b = new SolidBrush(Ui.Green))
                    g.FillEllipse(b, Width - (Text.Length == 0 ? 9 : 21), Text.Length == 0 ? 5 : Height / 2 - 3, 6, 6);
            bool icon = !string.IsNullOrEmpty(Glyph);
            int size = Navigation ? 21 : Math.Min(IconSize, Height - 8);
            if (icon && TextImageRelation == TextImageRelation.ImageAboveText && Height >= 64)
            {
                int top = (Height - size - 28) / 2;
                Ui.Icon(g, Glyph, (Width - size) / 2, top, size, Enabled && Selected ? Ui.Green : ink);
                Ui.DrawText(g, Text, Font, new Rectangle(0, top + size + 4, Width, 24), ink, StringAlignment.Center);
                return;
            }
            int gap = icon && Text.Length > 0 ? (Navigation ? 12 : 7) : 0;
            int textWidth = Text.Length == 0 ? 0 : TextRenderer.MeasureText(g, Text, Font,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            int x = Navigation && textWidth > 0 ? 20 : Math.Max(0, (Width - textWidth - (icon ? size + gap : 0) - (Dot.IsEmpty ? 0 : 13)) / 2);
            if (TextAlign == ContentAlignment.MiddleRight) x = Math.Max(6, Width - 12 - textWidth - (icon ? size + gap : 0));
            if (TextAlign == ContentAlignment.MiddleLeft) x = 12;
            if (!Dot.IsEmpty)
            {
                using (var b = new SolidBrush(Dot)) g.FillEllipse(b, x, Height / 2 - 3, 7, 7);
                x += 13;
            }
            if (icon)
            {
                Ui.Icon(g, Glyph, x, (Height - size) / 2, size, ink);
                x += size + gap;
            }
            if (textWidth > 0) Ui.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), ink);
        }
    }

    class UiCheck : CheckBox
    {
        public bool LabelFirst;
        public UiCheck()
        {
            Size = new Size(40, 28);
            TabStop = true;
            AutoSize = false;
            Cursor = Cursors.Hand;
            ForeColor = Ui.Ink;
            DoubleBuffered = true;
            MouseEnter += (s,e) => Invalidate();
            MouseLeave += (s,e) => Invalidate();
        }
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData != Keys.Enter) return base.ProcessDialogKey(keyData);
            OnClick(EventArgs.Empty);
            return true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Ui.Canvas : Parent.BackColor);
            int top = Height / 2 - 10;
            bool hover = ClientRectangle.Contains(PointToClient(Cursor.Position));
            Color fill = !Enabled ? Ui.Gray(57) : Checked ? (hover ? Color.FromArgb(99,235,77) : Ui.Green) : Ui.Gray(hover ? 151 : 110);
            int x = LabelFirst ? Width - 38 : 1;
            Ui.Box(g, new Rectangle(x, top, 37, 21), 11, fill, Focused && ShowFocusCues ? Ui.Ink : fill);
            using (var knob = new SolidBrush(Ui.Field)) g.FillEllipse(knob, x + (Checked ? 18 : 2), top + 2, 16, 16);
            if (Width > 44) Ui.DrawText(g, Text, Font, new Rectangle(LabelFirst ? 0 : 48, 0, Width - 48, Height),
                Enabled ? ForeColor : Ui.Muted);
        }
    }

    class UiCombo : ComboBox
    {
        public string Placeholder = "";
        public bool Device;
        public UiCombo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            Font = Ui.Font(15);
            ItemHeight = 26;
            BackColor = Ui.Panel;
            ForeColor = Ui.Ink;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            MouseEnter += (s,e) => Invalidate();
            MouseLeave += (s,e) => Invalidate();
            SelectedIndexChanged += (s,e) => Invalidate();
            DropDownClosed += (s,e) => Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            var color = Enabled && SelectedIndex >= 0 ? Ui.Ink : Ui.Muted;
            bool hover = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
            if (!Device) Ui.Box(g, ClientRectangle, 3, Ui.Panel,
                Focused || DroppedDown ? Ui.Green : hover ? Ui.Gray(126) : Ui.Gray(78));
            int x = Device ? 0 : 12;
            if (!Device || Items.Count > 1 || hover || Focused)
                Ui.Icon(g, DroppedDown ? "chevron-up" : "chevron-down", Width - 25, Height / 2 - 8, 16, Ui.Muted);
            TextRenderer.DrawText(g, Device ? "RAZER VIPER V4 PRO" : SelectedIndex < 0 ? Placeholder : GetItemText(SelectedItem), Font,
                new Rectangle(x, 0, Width - x - 26, Height), Device ? Ui.Green : color, Ui.TextFlags);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Ui.Gray(48) : Ui.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, Rectangle.Inflate(e.Bounds, -9, 0), e.Index == SelectedIndex ? Ui.Green : Ui.Ink, Ui.TextFlags);
        }
    }

    // Keep native numeric parsing, keyboard navigation and validation behind the two steppers.
    class UiNumber : UserControl
    {
        readonly NumericUpDown _input;
        public event EventHandler ValueChanged;
        public decimal Value { get { return _input.Value; } set { _input.Value = value; } }
        public decimal Increment { get { return _input.Increment; } set { _input.Increment = value; } }
        public bool Hexadecimal { get { return _input.Hexadecimal; } set { _input.Hexadecimal = value; } }

        readonly bool _plain;
        public UiNumber(int min, int max, int value, int step, int width, int height = 32, bool plain = false)
        {
            DoubleBuffered = true;
            Size = new Size(width, height);
            _plain = plain;
            int side = plain ? 5 : 22;
            var clip = new Panel { Bounds = new Rectangle(side, 2, width - side * 2, height - 4), BackColor = Ui.Field };
            _input = new NumericUpDown {
                BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center,
                Width = clip.Width + SystemInformation.VerticalScrollBarWidth,
                Font = Ui.Number(plain ? 17 : 15), ForeColor = Ui.Ink, BackColor = Ui.Field,
                Minimum = min, Maximum = max, Value = value, Increment = step
            };
            _input.Top = (clip.Height - _input.Height) / 2;
            _input.ValueChanged += (s,e) => { if (ValueChanged != null) ValueChanged(this, e); };
            _input.Enter += (s,e) => { _input.Select(0, _input.Text.Length); Invalidate(); };
            _input.Leave += (s,e) => Invalidate();
            clip.Controls.Add(_input);
            Controls.Add(clip);
            if (plain) return;
            for (int i = 0; i < 2; i++)
            {
                bool up = i == 1;
                var b = new UiButton { Glyph = up ? "plus" : "minus", Quiet = true, TabStop = false,
                    AccessibleName = up ? "+" : "-", Bounds = new Rectangle(up ? width - side : 3, (height - side) / 2, side - 3, side) };
                b.Click += (s,e) => { if (up) _input.UpButton(); else _input.DownButton(); };
                Controls.Add(b);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Ui.Box(e.Graphics, ClientRectangle, 3, Ui.Field, ContainsFocus ? Ui.Green : _plain ? Ui.Field : Ui.Line);
        }
    }

    class SmoothSlider : Control
    {
        public int Minimum, Maximum = 100, Step = 1;
        public bool LogScale;
        public int[] Marks;
        public Func<int, string> Format;
        public bool Ticks;
        static readonly int[] DpiTicks = { 100, 200, 400, 800, 1600, 3200, 4800, 6400, 8000, 10000, 12500,
            15000, 17500, 20000, 22500, 25000, 27500, 30000, 32500, 35000, 37500, 40000, 42500, 45000, 47500, 50000 };
        public bool Signed;
        int _value;
        public event EventHandler ValueChanged;
        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Min(Maximum, Math.Max(Minimum, value));
                if (_value == v) return;
                SetValueImmediate(v);
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }
        Timer _animation;
        int _startX, _started;
        public void SetValueImmediate(int v) { SetValue(v, false); }
        public void SetValue(int v, bool animate)
        {
            int target = Math.Min(Maximum, Math.Max(Minimum, v));
            if (_animation != null) _animation.Stop();
            if (animate && target != _value && Visible)
            {
                if (_animation == null)
                {
                    _animation = new Timer { Interval = 16 };
                    _animation.Tick += (s,e) => {
                        if (Environment.TickCount - _started >= 160) _animation.Stop();
                        Invalidate();
                    };
                    Disposed += (s,e) => _animation.Dispose();
                }
                _startX = X(_value);
                _started = Environment.TickCount;
                _animation.Start();
            }
            _value = target;
            Invalidate();
        }
        public SmoothSlider()
        {
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
            MouseEnter += (s,e) => Invalidate();
            MouseLeave += (s,e) => Invalidate();
            GotFocus += (s,e) => Invalidate();
            LostFocus += (s,e) => Invalidate();
        }
        int X(int value)
        {
            double t = LogScale ? Math.Log((double)value / Minimum) / Math.Log((double)Maximum / Minimum)
                                : (double)(value - Minimum) / (Maximum - Minimum);
            return 12 + (int)Math.Round((Width - 24) * t);
        }
        void MoveTo(int x)
        {
            double t = Math.Min(1, Math.Max(0, (double)(x - 12) / (Width - 24)));
            double raw = LogScale ? Minimum * Math.Pow((double)Maximum / Minimum, t) : Minimum + t * (Maximum - Minimum);
            Value = Minimum + (int)Math.Round((raw - Minimum) / Step) * Step;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (Marks != null && e.Y > TrackY + 10)
            {
                int nearest = Marks[0];
                foreach (int mark in Marks) if (Math.Abs(X(mark) - e.X) < Math.Abs(X(nearest) - e.X)) nearest = mark;
                if (Math.Abs(X(nearest) - e.X) < 18) { Value = nearest; return; }
            }
            Capture = true;
            MoveTo(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Capture && e.Button == MouseButtons.Left) MoveTo(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e) { Capture = false; Invalidate(); }
        protected override bool IsInputKey(Keys key)
        {
            return (key >= Keys.Left && key <= Keys.Down) || key == Keys.Home || key == Keys.End || base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Home: Value = Minimum; break;
                case Keys.End: Value = Maximum; break;
                case Keys.Left: case Keys.Down: Value -= Step; break;
                case Keys.Right: case Keys.Up: Value += Step; break;
                default: base.OnKeyDown(e); return;
            }
            e.Handled = true;
        }
        int TrackY { get { return Format != null ? 37 : Marks == null ? Height/2 : 13; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int y = TrackY, x = X(Math.Max(Minimum, _value)), origin = Signed ? X(0) : 12;
            if (_animation != null && _animation.Enabled)
            {
                double remaining = Math.Max(0, 1 - (Environment.TickCount - _started) / 160.0);
                x += (int)Math.Round((_startX - x) * remaining * remaining * remaining);
            }
            Color ink = Enabled ? Ui.Green : Ui.Gray(100);
            Color rail = Enabled ? Color.FromArgb(43,82,37) : Ui.Line;
            int thickness = Format == null ? 5 : 7;
            Ui.Box(g, new Rectangle(12, y-thickness/2, Width-24, thickness), 4, rail, rail);
            Ui.Box(g, new Rectangle(Math.Min(x,origin), y-thickness/2, Math.Abs(x-origin)+1, thickness), 4, ink, ink);
            if (Ticks)
                using (var pen = new Pen(Color.FromArgb(82, Ui.Green)))
                    foreach (int i in DpiTicks)
                    {
                        int pos = X(i);
                        g.DrawLine(pen,pos,y-8,pos,y+8);
                    }
            if (Format != null)
            {
                string value = Format(_value);
                using (var f = Ui.Number(14))
                {
                    int w = TextRenderer.MeasureText(g, value, f).Width + 10;
                    var r = new Rectangle(Math.Max(0, Math.Min(Width-w, x-w/2)), 0, w, 25);
                    Ui.Box(g, r, 4, ink, ink);
                    TextRenderer.DrawText(g, value, f, r, Ui.Field, Ui.TextFlags | TextFormatFlags.HorizontalCenter);
                }
            }
            if (Marks != null)
            {
                using (var f = Ui.Number(13))
                foreach (int mark in Marks)
                {
                    int mx = X(mark);
                    string t = mark.ToString();
                    int w = TextRenderer.MeasureText(g, t, f, Size.Empty, TextFormatFlags.NoPadding).Width;
                    TextRenderer.DrawText(g, t, f, new Rectangle(Math.Max(0, Math.Min(Width-w, mx-w/2)), y+12, w, 19), Ui.Muted, Ui.TextFlags);
                }
            }
            if (Enabled && (Capture || (Focused && ShowFocusCues) || ClientRectangle.Contains(PointToClient(Cursor.Position))))
                using (var b = new SolidBrush(Color.FromArgb(28, ink))) g.FillEllipse(b, x-12, y-12, 24, 24);
            int radius = Format == null ? 8 : 10;
            using (var b = new SolidBrush(ink)) g.FillEllipse(b, x-radius, y-radius, radius*2, radius*2);
        }
    }
}
