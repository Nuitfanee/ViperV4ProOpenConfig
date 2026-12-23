// ============================================================================
// ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Author: Qiye-Theideamaker
// Original Repo:   https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
// Copyright (c) 2026 Qiye-Theideamaker. All Rights Reserved.
//
// 【严禁商用 · 严禁转载 · 允许署名二次开发】
// 1. 本项目为纯非盈利项目，严禁任何形式的商用、售卖、付费代刷或盈利活动；
// 2. 未经作者书面授权，严禁原样转载、搬运或二次分发本源码及文档；
// 3. 允许二次开发，但必须显著注释来源于原作者 Qiye-Theideamaker 及原仓库，
//    且二次开发产物同样严禁商用盈利。详见仓库根目录 LICENSE。
//
// [STRICTLY NON-COMMERCIAL · NO REPOSTING · ATTRIBUTION REQUIRED]
// Commercial use and unauthorized reposting are prohibited. Derivative works
// are permitted ONLY with clear attribution to Qiye-Theideamaker & the repo
// above, and derivative outputs MUST remain non-commercial. See LICENSE.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ViperConfig4
{
    /// <summary>
    /// 全局滚轮保护过滤器：阻止鼠标滚轮误改下拉框、数字输入框和滑块。
    /// </summary>
    public class WheelGuardFilter : IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL) return false;
            Control c = Control.FromHandle(m.HWnd);
            Control underMouse = FindControlAtCursor();
            if (IsGuarded(c) || IsGuarded(underMouse))
            {
                return true;
            }
            return false;
        }

        static Control FindControlAtCursor()
        {
            Form f = Form.ActiveForm;
            if (f == null) return null;
            Point pt = f.PointToClient(Cursor.Position);
            Control cur = f.GetChildAtPoint(pt, GetChildAtPointSkip.Invisible);
            while (cur != null)
            {
                Control next = cur.GetChildAtPoint(cur.PointToClient(Cursor.Position), GetChildAtPointSkip.Invisible);
                if (next == null) break;
                cur = next;
            }
            return cur;
        }

        static bool IsGuarded(Control c)
        {
            while (c != null)
            {
                if (c is NumericUpDown || c is TrackBar) return true;
                var cb = c as ComboBox;
                if (cb != null) return !cb.DroppedDown;
                c = c.Parent;
            }
            return false;
        }
    }

    /// <summary>
    /// 深午夜蓝灰自绘下拉框（消除原生刺眼白框并防未展开误滚轮）。
    /// </summary>
    public class DarkComboBox : ComboBox
    {
        static readonly Color BG      = UiTheme.Input;
        static readonly Color BG_DIS  = Color.FromArgb(14, 21, 34);
        static readonly Color TXT     = UiTheme.Text;
        static readonly Color TXT_DIS = UiTheme.Dim;

        public DarkComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            BackColor = BG;
            ForeColor = TXT;
            ItemHeight = 23;
            UiTheme.ApplyDarkScrollbars(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                using (var g = CreateGraphics())
                {
                    float scale = Math.Max(1.0f, g.DpiX / 96.0f);
                    int targetH = Math.Max(23, (int)Math.Round(23f * scale));
                    if (ItemHeight != targetH) ItemHeight = targetH;
                }
            }
            catch { }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool isEdit = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool selected = (e.State & DrawItemState.Selected) != 0 && !isEdit;
            Color bg = !Enabled ? BG_DIS : (selected ? UiTheme.AccentSoft : BG);
            using (var br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            Color fg = !Enabled ? TXT_DIS : (selected ? UiTheme.Accent : TXT);
            string text = GetItemText(Items[e.Index]);
            int padRight = isEdit ? 4 : 12;
            var r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(8, e.Bounds.Width - 8 - padRight), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, Font, r, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020A && !DroppedDown) return;
            base.WndProc(ref m);
            if (m.Msg == 0x000F)
            {
                using (var g = Graphics.FromHwnd(Handle))
                {
                    var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                    using (var pen = new Pen(UiTheme.Border, 1f)) g.DrawRectangle(pen, rect);
                    var btnRect = new Rectangle(Width - 22, 1, 21, Height - 2);
                    using (var br = new SolidBrush(Enabled ? BG : BG_DIS)) g.FillRectangle(br, btnRect);
                    int cx = Width - 11, cy = Height / 2;
                    Point[] tri = new[] { new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3) };
                    using (var br = new SolidBrush(Enabled ? UiTheme.Muted : TXT_DIS))
                        g.FillPolygon(br, tri);
                }
            }
        }
    }

    /// <summary>
    /// 支持预合成自定义壁纸与双缓冲无闪烁的页面容器（壁纸固定视口不随滚动撕裂）。
    /// </summary>
    public class PageCanvasPanel : Panel
    {
        public bool IsWallpaperRoot = false;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);
        const int SB_HORZ = 0;

        public PageCanvasPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Bg;
            AutoScrollMargin = new Size(0, 16);
        }

        public void HideHorizontalScrollBar()
        {
            try
            {
                HorizontalScroll.Maximum = 0;
                HorizontalScroll.Enabled = false;
                HorizontalScroll.Visible = false;
                if (IsHandleCreated) ShowScrollBar(Handle, SB_HORZ, false);
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyDarkScrollbars(this);
            HideHorizontalScrollBar();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(UiTheme.Bg);
            var wp = UiTheme.CachedWallpaper;
            if (wp != null)
            {
                int ox = 0, oy = 0;
                if (!IsWallpaperRoot)
                {
                    Control p = this;
                    while (p != null)
                    {
                        var root = p as PageCanvasPanel;
                        if (root != null && root.IsWallpaperRoot) break;
                        ox += p.Left;
                        oy += p.Top;
                        p = p.Parent;
                    }
                }
                e.Graphics.DrawImage(wp, new Rectangle(0, 0, Width, Height), new Rectangle(ox, oy, Width, Height), GraphicsUnit.Pixel);
            }
        }
    }

    /// <summary>
    /// Aero Telemetry × PCL2 风格大圆角流光卡片容器（支持主题染色边框、左侧主题胶囊条、半透明壁纸透绘）。
    /// </summary>
    public class CardPanel : Panel
    {
        public string CardTitle { get; set; }
        public string CardSubtitle { get; set; }
        public Color SubtitleColor = UiTheme.Muted;
        public bool UseThemeBorder = true;
        public Color BorderColor = UiTheme.BorderBase;
        public Color CardBack = UiTheme.Card;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
            Padding = new Padding(16, 44, 16, 14);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 在 OnPaint 中统一双缓冲绘制，避免闪烁
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var wp = UiTheme.CachedWallpaper;
            if (wp != null)
            {
                int ox = 0, oy = 0;
                Control cur = this;
                while (cur != null)
                {
                    var root = cur as PageCanvasPanel;
                    if (root != null && root.IsWallpaperRoot) break;
                    ox += cur.Left;
                    oy += cur.Top;
                    cur = cur.Parent;
                }
                g.DrawImage(wp, new Rectangle(0, 0, Width, Height), new Rectangle(ox, oy, Width, Height), GraphicsUnit.Pixel);
            }
            else
            {
                g.Clear(UiTheme.Bg);
            }

            int alpha = (wp != null) ? Math.Max(80, Math.Min(255, UiTheme.CardOpacity)) : Math.Max(140, Math.Min(255, UiTheme.CardOpacity));
            int bdAlpha = Math.Max(0, Math.Min(255, UiTheme.BorderAlpha));
            Color bd = Color.FromArgb(bdAlpha, UseThemeBorder ? UiTheme.Border : BorderColor);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = UiTheme.RoundRect(rect, 12))
            using (var br = new SolidBrush(Color.FromArgb(alpha, CardBack)))
            {
                g.FillPath(br, path);
                if (bdAlpha > 0)
                {
                    using (var pen = new Pen(bd, 1.1f))
                        g.DrawPath(pen, path);
                }
            }

            // PCL2 风格顶部 1px 主题流光高光线（跟随边框透明度）
            if (bdAlpha > 10)
            {
                using (var glowPen = new Pen(Color.FromArgb((int)(58 * (bdAlpha / 255f)), UiTheme.Accent), 1f))
                    g.DrawLine(glowPen, 14, 1, Width - 15, 1);
            }

            int titleRight = 16;
            if (!string.IsNullOrEmpty(CardTitle))
            {
                // PCL2 风格标题左侧 3×14px 主题色圆角指示条
                using (var pill = UiTheme.RoundRect(new RectangleF(14, 13, 3.5f, 15f), 1.7f))
                using (var br = new SolidBrush(UiTheme.Accent))
                    g.FillPath(br, pill);

                using (var f = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold))
                {
                    var sz = TextRenderer.MeasureText(g, CardTitle, f, new Size(Math.Max(40, Width - 40), 32), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    var tr = new Rectangle(24, 5, Math.Min(sz.Width + 10, Math.Max(40, Width - 40)), 30);
                    TextRenderer.DrawText(g, CardTitle, f, tr, UiTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    titleRight = tr.Right + 10;
                }
            }

            if (!string.IsNullOrEmpty(CardSubtitle) && Width - 16 > titleRight + 30)
            {
                using (var f = new Font("Microsoft YaHei UI", 8.3f))
                {
                    var sr = new Rectangle(titleRight, 6, Width - 16 - titleRight, 28);
                    TextRenderer.DrawText(g, CardSubtitle, f, sr, SubtitleColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
            }

            using (var sep = new Pen(Color.FromArgb(30, UiTheme.Accent), 1f))
                g.DrawLine(sep, 16, 39, Width - 16, 39);
        }

        public static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            return UiTheme.RoundRect(r, rad);
        }
    }

    /// <summary>
    /// 5 控制点抗锯齿动态灵敏度曲线画布。
    /// </summary>
    public class CurveCanvas : Control
    {
        public float[] Nodes = new float[] { 1.0f, 1.0f, 1.0f, 1.0f, 1.0f };
        public bool Interactive = true;
        int _dragIdx = -1;
        public event EventHandler CurveChanged;

        public CurveCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void LoadFrom250(float[] pts)
        {
            if (pts == null || pts.Length != 250) return;
            int[] idx = new[] { 0, 62, 125, 187, 249 };
            for (int i = 0; i < 5; i++)
                Nodes[i] = Math.Max(0.25f, Math.Min(3.00f, pts[idx[i]]));
            Invalidate();
        }

        public float[] ExportTo250()
        {
            float[] pts = new float[250];
            for (int i = 0; i < 250; i++)
            {
                float t = i / 249.0f * 4.0f;
                int seg = Math.Min(3, (int)t);
                float frac = t - seg;
                pts[i] = Nodes[seg] + (Nodes[seg + 1] - Nodes[seg]) * frac;
            }
            return pts;
        }

        Rectangle PlotRect() { return new Rectangle(52, 18, Math.Max(40, Width - 74), Math.Max(40, Height - 44)); }

        PointF NodeToScreen(int i)
        {
            var r = PlotRect();
            float x = r.Left + r.Width * (i / 4.0f);
            float normY = (Nodes[i] - 0.25f) / (3.00f - 0.25f);
            float y = r.Bottom - normY * r.Height;
            return new PointF(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(UiTheme.Bg);
            var r = PlotRect();

            using (var gridPen = new Pen(UiTheme.BorderSoft, 1f))
            using (var refPen = new Pen(Color.FromArgb(64, 92, 130), 1f) { DashStyle = DashStyle.Dash })
            using (var f = new Font("Segoe UI", 8f))
            using (var br = new SolidBrush(UiTheme.Muted))
            using (var borderPen = new Pen(UiTheme.Border, 1f))
            {
                float[] yMarks = new[] { 0.25f, 1.0f, 2.0f, 3.0f };
                foreach (float ym in yMarks)
                {
                    float y = r.Bottom - ((ym - 0.25f) / 2.75f) * r.Height;
                    g.DrawLine(Math.Abs(ym - 1.0f) < 0.01f ? refPen : gridPen, r.Left, y, r.Right, y);
                    g.DrawString(ym.ToString("0.00x"), f, br, 6, y - 7);
                }
                for (int i = 0; i <= 4; i++)
                {
                    float x = r.Left + r.Width * (i / 4.0f);
                    g.DrawLine(gridPen, x, r.Top, x, r.Bottom);
                    g.DrawString((i * 25) + "%", f, br, x - 12, r.Bottom + 6);
                }
                g.DrawRectangle(borderPen, r);
            }

            var pts = new PointF[5];
            for (int i = 0; i < 5; i++) pts[i] = NodeToScreen(i);
            using (var fillPath = new GraphicsPath())
            {
                fillPath.AddLines(pts);
                fillPath.AddLine(pts[4].X, r.Bottom, pts[0].X, r.Bottom);
                fillPath.CloseFigure();
                using (var lg = new LinearGradientBrush(r, Color.FromArgb(65, UiTheme.Accent), Color.FromArgb(5, UiTheme.Accent), 90f))
                    g.FillPath(lg, fillPath);
            }
            using (var linePen = new Pen(Interactive ? UiTheme.Accent : UiTheme.Dim, 2.4f))
                g.DrawLines(linePen, pts);

            using (var f = new Font("Segoe UI", 7.8f, FontStyle.Bold))
            {
                for (int i = 0; i < 5; i++)
                {
                    var p = pts[i];
                    float rad = (_dragIdx == i) ? 7.5f : 5.5f;
                    using (var br = new SolidBrush(Interactive ? UiTheme.Accent : Color.Gray))
                        g.FillEllipse(br, p.X - rad, p.Y - rad, rad * 2, rad * 2);
                    g.DrawEllipse(Pens.White, p.X - rad, p.Y - rad, rad * 2, rad * 2);
                    g.DrawString(Nodes[i].ToString("0.00"), f, Brushes.LightGray, p.X - 13, p.Y - 21);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Interactive) return;
            for (int i = 0; i < 5; i++)
            {
                var p = NodeToScreen(i);
                if (Math.Abs(e.X - p.X) <= 14 && Math.Abs(e.Y - p.Y) <= 14) { _dragIdx = i; Invalidate(); return; }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!Interactive || _dragIdx < 0) return;
            var r = PlotRect();
            float norm = (r.Bottom - e.Y) / (float)r.Height;
            float val = 0.25f + norm * 2.75f;
            val = (float)Math.Round(Math.Max(0.25f, Math.Min(3.00f, val)) * 20f) / 20f;
            if (Math.Abs(Nodes[_dragIdx] - val) > 0.001f)
            {
                Nodes[_dragIdx] = val;
                Invalidate();
                if (CurveChanged != null) CurveChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) { _dragIdx = -1; Invalidate(); }
    }

    /// <summary>
    /// 8000Hz 帧间隔波形与抖动实时图。
    /// </summary>
    public class TimingGraph : Control
    {
        readonly Queue<double> _samplesUs = new Queue<double>();
        public TimingGraph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void AddSample(double us)
        {
            if (_samplesUs.Count >= 120) _samplesUs.Dequeue();
            _samplesUs.Enqueue(us);
        }

        public void ClearSamples() { _samplesUs.Clear(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(UiTheme.Bg);
            var r = new Rectangle(52, 12, Math.Max(40, Width - 66), Math.Max(40, Height - 28));
            using (var p = new Pen(UiTheme.Border)) g.DrawRectangle(p, r);

            double[] marks = new[] { 125.0, 250.0, 500.0, 1000.0 };
            using (var f = new Font("Segoe UI", 7.8f))
            using (var br = new SolidBrush(UiTheme.Muted))
            {
                foreach (double m in marks)
                {
                    float y = r.Bottom - (float)(m / 1100.0) * r.Height;
                    Color c = Math.Abs(m - 125.0) < 1 ? UiTheme.Accent : UiTheme.BorderSoft;
                    using (var pen = new Pen(c) { DashStyle = DashStyle.Dot }) g.DrawLine(pen, r.Left, y, r.Right, y);
                    g.DrawString(m.ToString("0") + "us", f, br, 4, y - 6);
                }
            }

            if (_samplesUs.Count < 2) return;
            var arr = _samplesUs.ToArray();
            var pts = new PointF[arr.Length];
            for (int i = 0; i < arr.Length; i++)
            {
                float x = r.Left + (r.Width * i) / (float)Math.Max(1, arr.Length - 1);
                double clamped = Math.Min(1100.0, Math.Max(0.0, arr[i]));
                float y = r.Bottom - (float)(clamped / 1100.0) * r.Height;
                pts[i] = new PointF(x, y);
            }
            using (var pen = new Pen(UiTheme.Accent, 2.0f))
                g.DrawLines(pen, pts);
        }
    }

    /// <summary>
    /// 滑轨预设参考刻度锚点（例如「0 零门槛」「32 V3P默认」「40 V4P默认」）。
    /// </summary>
    public class SliderMarker
    {
        public int Value;
        public string Label;
        public Color Color;
        public SliderMarker(int value, string label, Color color)
        {
            Value = value; Label = label; Color = color;
        }
    }

    /// <summary>
    /// 自绘双缓冲顺滑滑轨（保留全部预设刻度锚点与点击吸附、悬停发光气泡，缓动结束立即 Stop 保证待机 0% CPU）。
    /// </summary>
    public class SmoothSlider : Control
    {
        int _min = 0, _max = 100, _value = 0;
        float _visualVal = 0f;
        bool _dragging = false, _hover = false;
        Timer _anim;

        public Color Accent = UiTheme.Accent;
        public Color TrackBg = Color.FromArgb(30, 44, 68);
        public List<SliderMarker> Markers = new List<SliderMarker>();
        public Func<int, string> FormatBubble;
        public bool Compact = false;
        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return _min; }
            set { _min = value; if (_value < _min) { _value = _min; _visualVal = _min; } Invalidate(); }
        }
        public int Maximum
        {
            get { return _max; }
            set { _max = value; if (_value > _max) { _value = _max; _visualVal = _max; } Invalidate(); }
        }
        public int Value
        {
            get { return _value; }
            set
            {
                int nv = Math.Max(_min, Math.Min(_max, value));
                if (nv != _value)
                {
                    _value = nv;
                    if (_dragging || !IsHandleCreated) _visualVal = _value;
                    else StartAnim();
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
                else
                {
                    if (!IsHandleCreated) _visualVal = _value;
                }
            }
        }

        public void SetValueImmediate(int value)
        {
            _value = Math.Max(_min, Math.Min(_max, value));
            _visualVal = _value;
            Invalidate();
        }

        public SmoothSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            _anim = new Timer { Interval = 16 };
            _anim.Tick += (s, e) => {
                float diff = _value - _visualVal;
                if (Math.Abs(diff) < 0.08f)
                {
                    _visualVal = _value;
                    _anim.Stop();
                }
                else
                {
                    _visualVal += diff * 0.34f;
                }
                Invalidate();
            };
        }

        void StartAnim()
        {
            if (IsHandleCreated && !_anim.Enabled) _anim.Start();
        }

        int PadX { get { return 14; } }
        int TrackY { get { return Compact ? Height / 2 : (Height / 2 - 4); } }

        int XToValue(int x)
        {
            int w = Math.Max(1, Width - PadX * 2);
            float t = (x - PadX) / (float)w;
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return _min + (int)Math.Round(t * (_max - _min));
        }

        float ValToX(float v)
        {
            int span = Math.Max(1, _max - _min);
            float t = (v - _min) / (float)span;
            return PadX + t * (Width - PadX * 2);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Enabled || e.Button != MouseButtons.Left) return;
            // 若点击在下方刻度锚点文字区域，自动精准吸附到最近的预设锚点！
            if (!Compact && Markers.Count > 0 && e.Y > TrackY + 6)
            {
                SliderMarker best = null;
                float bestDist = 42f;
                for (int i = 0; i < Markers.Count; i++)
                {
                    float dist = Math.Abs(e.X - ValToX(Markers[i].Value));
                    if (dist < bestDist) { bestDist = dist; best = Markers[i]; }
                }
                if (best != null)
                {
                    Value = best.Value;
                    base.OnMouseDown(e);
                    return;
                }
            }
            _dragging = true;
            Capture = true;
            Value = XToValue(e.X);
            Invalidate();
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && Enabled) Value = XToValue(e.X);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging) { _dragging = false; Capture = false; Invalidate(); }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = (Parent is CardPanel) ? ((CardPanel)Parent).CardBack : (Parent != null ? Parent.BackColor : UiTheme.Card);
            if (bg == Color.Transparent) bg = UiTheme.Card;
            g.Clear(bg);

            int ty = TrackY;
            int th = Compact ? 6 : 7;
            int tw = Math.Max(4, Width - PadX * 2);
            Color activeCol = Enabled ? Accent : Color.FromArgb(64, 78, 96);

            // 底轨
            using (var gp = UiTheme.RoundRect(new RectangleF(PadX, ty - th / 2f, tw, th), th / 2f))
            using (var br = new SolidBrush(TrackBg))
                g.FillPath(br, gp);

            // 填充高亮轨
            float kx = ValToX(_visualVal);
            float fw = Math.Max(th, kx - PadX);
            using (var gp = UiTheme.RoundRect(new RectangleF(PadX, ty - th / 2f, Math.Min(tw, fw), th), th / 2f))
            using (var br = new SolidBrush(activeCol))
                g.FillPath(br, gp);

            // 预设参考刻度点与下方文字标注（完整保留「0 零门槛 / 32 V3P默认 / 40 V4P默认」等预设标记）
            if (!Compact && Markers.Count > 0)
            {
                using (var mf = new Font("Microsoft YaHei UI", 7.6f))
                {
                    float prevRight = -100f;
                    for (int i = 0; i < Markers.Count; i++)
                    {
                        var mk = Markers[i];
                        float mx = ValToX(mk.Value);
                        bool isExact = (mk.Value == _value);
                        Color mc = Enabled ? mk.Color : UiTheme.Dim;
                        using (var pb = new SolidBrush(mc))
                            g.FillEllipse(pb, mx - (isExact ? 3f : 2.3f), ty + th / 2f + 2f, isExact ? 6f : 4.6f, isExact ? 6f : 4.6f);
                        if (!string.IsNullOrEmpty(mk.Label))
                        {
                            SizeF sz = g.MeasureString(mk.Label, mf);
                            float lx = mx - sz.Width / 2f;
                            if (lx < 0f) lx = 0f;
                            if (lx < prevRight + 6f) lx = prevRight + 6f;
                            if (lx + sz.Width > Width) lx = Width - sz.Width;
                            using (var tb = new SolidBrush(Color.FromArgb(Enabled ? (isExact ? 255 : 195) : 100, mc)))
                                g.DrawString(mk.Label, mf, tb, lx, ty + th / 2f + 8f);
                            prevRight = lx + sz.Width;
                        }
                    }
                }
            }

            // 拖动/悬停微发光外环
            float kr = _dragging ? 8.5f : (_hover ? 7.8f : 7.0f);
            if (Compact) kr -= 1.0f;
            if (Enabled && (_hover || _dragging))
            {
                using (var gb = new SolidBrush(Color.FromArgb(_dragging ? 80 : 44, activeCol)))
                    g.FillEllipse(gb, kx - kr - 5f, ty - kr - 5f, (kr + 5f) * 2f, (kr + 5f) * 2f);
            }

            // 滑块圆钮
            using (var kb = new SolidBrush(Enabled ? Color.White : Color.FromArgb(140, 152, 168)))
                g.FillEllipse(kb, kx - kr, ty - kr, kr * 2f, kr * 2f);
            using (var kp = new Pen(activeCol, 2.2f))
                g.DrawEllipse(kp, kx - kr, ty - kr, kr * 2f, kr * 2f);

            // 拖动或悬停时上方跟随提示气泡
            if (!Compact && Enabled && (_dragging || _hover) && FormatBubble != null)
            {
                string tip = FormatBubble(_value);
                using (var tf = new Font("Microsoft YaHei UI", 7.6f, FontStyle.Bold))
                {
                    SizeF sz = g.MeasureString(tip, tf);
                    float bw = sz.Width + 12f, bh = sz.Height + 2f;
                    float bx = kx - bw / 2f;
                    if (bx < 1f) bx = 1f;
                    if (bx + bw > Width - 1f) bx = Width - 1f - bw;
                    float by = Math.Max(0f, ty - kr - bh - 4f);
                    using (var gp = UiTheme.RoundRect(new RectangleF(bx, by, bw, bh), 5f))
                    using (var bb = new SolidBrush(UiTheme.Bg))
                    using (var bp = new Pen(activeCol, 1.2f))
                    {
                        g.FillPath(bb, gp);
                        g.DrawPath(bp, gp);
                    }
                    using (var tb = new SolidBrush(UiTheme.Text))
                        g.DrawString(tip, tf, tb, bx + 6f, by + 1f);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _anim != null) { _anim.Stop(); _anim.Dispose(); _anim = null; }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 自绘双缓冲现代圆角开关（动画结束立即 Stop）。
    /// </summary>
    public class ToggleSwitch : Control
    {
        bool _checked = false, _hover = false;
        float _pos = 0f;
        Timer _anim;
        public Color OnColor = UiTheme.Accent;
        public Color OffColor = Color.FromArgb(36, 50, 74);
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    if (IsHandleCreated && !_anim.Enabled) _anim.Start();
                    else _pos = _checked ? 1f : 0f;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public void SetCheckedSilent(bool value)
        {
            _checked = value;
            _pos = _checked ? 1f : 0f;
            Invalidate();
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Size = new Size(44, 22);
            Cursor = Cursors.Hand;
            _anim = new Timer { Interval = 16 };
            _anim.Tick += (s, e) => {
                float target = _checked ? 1f : 0f;
                float diff = target - _pos;
                if (Math.Abs(diff) < 0.03f) { _pos = target; _anim.Stop(); }
                else _pos += diff * 0.35f;
                Invalidate();
            };
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnClick(EventArgs e)
        {
            if (!Enabled) return;
            Focus();
            Checked = !Checked;
            base.OnClick(e);
        }
        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space || keyData == Keys.Enter) return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                Checked = !Checked;
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = (Parent is CardPanel) ? ((CardPanel)Parent).CardBack : (Parent != null ? Parent.BackColor : UiTheme.Card);
            if (bg == Color.Transparent) bg = UiTheme.Card;
            g.Clear(bg);

            int h = Height - 2, w = Width - 2;
            Color cOff = Enabled ? OffColor : Color.FromArgb(26, 36, 52);
            Color cOn = Enabled ? OnColor : Color.FromArgb(32, 74, 62);
            int r = (int)(cOff.R + (cOn.R - cOff.R) * _pos);
            int gr = (int)(cOff.G + (cOn.G - cOff.G) * _pos);
            int b = (int)(cOff.B + (cOn.B - cOff.B) * _pos);

            using (var gp = new GraphicsPath())
            {
                gp.AddArc(1, 1, h, h, 90, 180);
                gp.AddArc(1 + w - h, 1, h, h, 270, 180);
                gp.CloseFigure();
                using (var br = new SolidBrush(Color.FromArgb(r, gr, b)))
                    g.FillPath(br, gp);
                if ((_hover || Focused) && Enabled)
                {
                    using (var pen = new Pen(Focused ? Color.White : Color.FromArgb(110, Color.White), Focused ? 1.8f : 1f))
                        g.DrawPath(pen, gp);
                }
            }
            float kd = h - 6f;
            float kx = 4f + _pos * (w - h);
            using (var kb = new SolidBrush(Enabled ? Color.White : Color.FromArgb(130, 144, 162)))
                g.FillEllipse(kb, kx, 4f, kd, kd);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _anim != null) { _anim.Stop(); _anim.Dispose(); _anim = null; }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 4 档一键手感组合圆角卡片按钮（Aero Telemetry 升级版）。
    /// </summary>
    public class QuickPresetCard : Control
    {
        public string TitleText, SubText, BadgeText, ActiveTagText;
        public Color Accent = UiTheme.Accent;
        public bool IsActive;
        bool _hover;

        public QuickPresetCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            MouseLeave += (s, e) => { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color pbg = (Parent is CardPanel) ? ((CardPanel)Parent).CardBack : (Parent != null ? Parent.BackColor : UiTheme.Card);
            g.Clear(pbg);

            int ctlAlpha = Math.Max(90, Math.Min(255, UiTheme.ControlAlpha));
            int bdAlpha = Math.Max(0, Math.Min(255, UiTheme.BorderAlpha));
            Color bg = !Enabled ? Color.FromArgb(ctlAlpha, 14, 21, 34) :
                       (IsActive ? Color.FromArgb(Math.Min(255, ctlAlpha + 20), UiTheme.AccentSoft) :
                       (_hover ? Color.FromArgb(ctlAlpha, UiTheme.Card2) : Color.FromArgb(ctlAlpha, UiTheme.Bg)));
            Color bd = !Enabled ? Color.FromArgb(bdAlpha, UiTheme.BorderSoft) :
                       (IsActive ? Accent : (_hover ? Color.FromArgb(Math.Max(bdAlpha, 120), Color.FromArgb(62, 86, 122)) : Color.FromArgb(bdAlpha, UiTheme.Border)));

            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (var path = UiTheme.RoundRect(r, 9))
            using (var br = new SolidBrush(bg))
            {
                g.FillPath(br, path);
                if (IsActive || bdAlpha > 0)
                {
                    using (var pen = new Pen(bd, IsActive ? 1.6f : 1f))
                        g.DrawPath(pen, path);
                }
            }

            // 左侧竖向色条指示器
            using (var br = new SolidBrush(Enabled ? (IsActive ? Accent : Color.FromArgb(120, Accent)) : UiTheme.Dim))
            using (var barPath = UiTheme.RoundRect(new RectangleF(4, 9, 3, Height - 18), 1.5f))
                g.FillPath(br, barPath);

            string tag = IsActive ? (ActiveTagText ?? "生效中") : BadgeText;
            int tagLeft = Width - 12;
            using (var fTag = new Font("Microsoft YaHei UI", 7.3f, FontStyle.Bold))
            {
                Size sz = TextRenderer.MeasureText(g, tag ?? "", fTag, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int prW = sz.Width + 10;
                int prH = Math.Max(18, sz.Height + 4);
                var pr = new Rectangle(Math.Max(12, Width - prW - 8), 7, prW, prH);
                tagLeft = pr.Left;
                using (var pp = UiTheme.RoundRect(pr, 4))
                using (var br = new SolidBrush(Enabled ? (IsActive ? Accent : Color.FromArgb(34, Accent)) : Color.FromArgb(24, 34, 50)))
                    g.FillPath(br, pp);
                TextRenderer.DrawText(g, tag, fTag, pr,
                    Enabled ? (IsActive ? Color.FromArgb(6, 18, 22) : Accent) : UiTheme.Dim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }

            int subTop = 32;
            using (var fTitle = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold))
            {
                Size tsz = TextRenderer.MeasureText(g, TitleText ?? "", fTitle, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int th = Math.Max(20, tsz.Height + 2);
                int tw = Math.Max(40, tagLeft - 16);
                TextRenderer.DrawText(g, TitleText, fTitle, new Rectangle(12, 7, tw, th),
                    Enabled ? (IsActive ? Accent : UiTheme.Text) : UiTheme.Dim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                subTop = 7 + th + 3;
            }

            using (var fSub = new Font("Microsoft YaHei UI", 7.8f))
            {
                int subH = Math.Max(24, Height - subTop - 6);
                TextRenderer.DrawText(g, SubText, fSub, new Rectangle(12, subTop, Math.Max(40, Width - 18), subH),
                    Enabled ? UiTheme.Muted : Color.FromArgb(72, 86, 108),
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>
    /// 方案 C 极窄图标 Dock 侧栏导航按钮（带图标 + 短标签 + 激活微光框 + 红点通知）。
    /// </summary>
    public class DockNavButton : Control
    {
        public string GlyphText = "";
        public string CaptionText = "";
        public bool IsActive = false;
        public bool ShowDot = false;
        bool _hover = false;

        public DockNavButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(56, 52);
            Cursor = Cursors.Hand;
            MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            MouseLeave += (s, e) => { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Side);

            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            if (IsActive || _hover)
            {
                Color bg = IsActive ? UiTheme.AccentSoft : Color.FromArgb(20, 30, 48);
                Color bd = IsActive ? UiTheme.AccentBd : UiTheme.Border;
                using (var gp = UiTheme.RoundRect(r, 11))
                using (var br = new SolidBrush(bg))
                using (var pen = new Pen(bd, 1f))
                {
                    g.FillPath(br, gp);
                    g.DrawPath(pen, gp);
                }
            }

            Color fg = IsActive ? UiTheme.Accent : (_hover ? UiTheme.Text : UiTheme.Muted);
            using (var fi = new Font("Segoe UI Symbol", 12.5f, FontStyle.Regular))
            {
                TextRenderer.DrawText(g, GlyphText, fi, new Rectangle(0, 5, Width, 24), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            using (var fl = new Font("Microsoft YaHei UI", 7.8f, IsActive ? FontStyle.Bold : FontStyle.Regular))
            {
                TextRenderer.DrawText(g, CaptionText, fl, new Rectangle(0, 29, Width, 18), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            if (ShowDot)
            {
                using (var br = new SolidBrush(UiTheme.Accent))
                    g.FillEllipse(br, Width - 12, 6, 7, 7);
            }
        }
    }

    /// <summary>
    /// 方案 C 顶部「新手简洁 / 极客专家」胶囊分段切换器。
    /// </summary>
    public class ModeSegmentedSwitch : Control
    {
        bool _expertMode = true;
        public string LeftText = "新手简洁";
        public string RightText = "极客专家";
        public event EventHandler ModeChanged;

        public bool ExpertMode
        {
            get { return _expertMode; }
            set
            {
                if (_expertMode != value)
                {
                    _expertMode = value;
                    Invalidate();
                    if (ModeChanged != null) ModeChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModeSegmentedSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(168, 30);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ExpertMode = (e.X >= Width / 2);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.HeroMid);

            var outer = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var gp = UiTheme.RoundRect(outer, Height / 2))
            using (var br = new SolidBrush(UiTheme.Bg))
            using (var pen = new Pen(UiTheme.Border, 1f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }

            int half = Width / 2;
            var activeRect = _expertMode
                ? new Rectangle(half, 3, Width - half - 3, Height - 6)
                : new Rectangle(3, 3, half - 3, Height - 6);
            using (var ap = UiTheme.RoundRect(activeRect, (Height - 6) / 2))
            using (var br = new SolidBrush(UiTheme.Accent))
                g.FillPath(br, ap);

            using (var f = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold))
            {
                var lr = new Rectangle(2, 0, half - 2, Height);
                var rr = new Rectangle(half, 0, Width - half - 2, Height);
                TextRenderer.DrawText(g, LeftText, f, lr, !_expertMode ? Color.FromArgb(6, 18, 22) : UiTheme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, RightText, f, rr, _expertMode ? Color.FromArgb(6, 18, 22) : UiTheme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>
    /// PCL2 风格圆角主题色卡按钮（用于独立「外观」页实时换肤）。
    /// </summary>
    public class ThemeSwatchButton : Control
    {
        public Color SwatchColor = UiTheme.Accent;
        public string SwatchName = "";
        public bool IsSelected = false;
        bool _hover = false;

        public ThemeSwatchButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(108, 44);
            Cursor = Cursors.Hand;
            MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            MouseLeave += (s, e) => { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Card);

            int ctlAlpha = Math.Max(90, Math.Min(255, UiTheme.ControlAlpha));
            int bdAlpha = Math.Max(0, Math.Min(255, UiTheme.BorderAlpha));
            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            Color bg = IsSelected ? Color.FromArgb(Math.Min(255, ctlAlpha + 25), UiTheme.Blend(UiTheme.Bg, SwatchColor, 0.24f))
                                  : (_hover ? Color.FromArgb(ctlAlpha, UiTheme.Card2) : Color.FromArgb(ctlAlpha, UiTheme.Bg));
            Color bd = IsSelected ? SwatchColor : (_hover ? UiTheme.Blend(UiTheme.BorderBase, SwatchColor, 0.5f) : Color.FromArgb(bdAlpha, UiTheme.Border));
            using (var gp = UiTheme.RoundRect(r, 9))
            using (var br = new SolidBrush(bg))
            {
                g.FillPath(br, gp);
                if (IsSelected || bdAlpha > 0)
                {
                    using (var pen = new Pen(bd, IsSelected ? 1.8f : 1f))
                        g.DrawPath(pen, gp);
                }
            }

            using (var br = new SolidBrush(SwatchColor))
                g.FillEllipse(br, 10, (Height - 16) / 2, 16, 16);
            if (IsSelected)
            {
                using (var pen = new Pen(Color.White, 1.5f))
                    g.DrawEllipse(pen, 10, (Height - 16) / 2, 16, 16);
            }
            using (var f = new Font("Microsoft YaHei UI", 8.5f, IsSelected ? FontStyle.Bold : FontStyle.Regular))
            {
                TextRenderer.DrawText(g, SwatchName, f, new Rectangle(32, 0, Width - 36, Height),
                    IsSelected ? SwatchColor : UiTheme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>
    /// 自绘无边框窗口控制按钮（最小化 / 最大化还原 / 关闭，矢量线条抗锯齿绘制，零字体错位）。
    /// </summary>
    public class WindowCaptionButton : Control
    {
        public int ButtonKind = 0; // 0 = Minimize, 1 = Max/Restore, 2 = Close
        public bool IsMaximized = false;
        bool _hover = false;

        public WindowCaptionButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(44, 32);
            Cursor = Cursors.Hand;
            MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            MouseLeave += (s, e) => { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = _hover
                ? (ButtonKind == 2 ? Color.FromArgb(210, 48, 56) : UiTheme.Card2)
                : (Parent != null ? Parent.BackColor : UiTheme.Side);
            g.Clear(bg);

            Color fg = _hover ? Color.White : UiTheme.Muted;
            int cx = Width / 2;
            int cy = Height / 2;

            using (var pen = new Pen(fg, 1.35f))
            {
                if (ButtonKind == 0)
                {
                    // 最小化横线
                    g.DrawLine(pen, cx - 5, cy + 1, cx + 5, cy + 1);
                }
                else if (ButtonKind == 1)
                {
                    if (IsMaximized)
                    {
                        // 还原双框
                        g.DrawRectangle(pen, cx - 5, cy - 3, 8, 8);
                        g.DrawLine(pen, cx - 3, cy - 5, cx + 5, cy - 5);
                        g.DrawLine(pen, cx + 5, cy - 5, cx + 5, cy + 3);
                    }
                    else
                    {
                        // 最大化单框
                        g.DrawRectangle(pen, cx - 5, cy - 5, 10, 10);
                    }
                }
                else
                {
                    // 关闭叉号
                    g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                    g.DrawLine(pen, cx + 5, cy - 5, cx - 5, cy + 5);
                }
            }
        }
    }
}
