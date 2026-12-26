// ============================================================================
// ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Author: Qiye-Theideamaker
// Upstream co-author: loannes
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
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ViperConfig4
{
    // 动态灵敏度的预设示意和 5 控制点自定义曲线画布
    public class CurveCanvas : Control
    {
        public float[] Nodes = new float[] { 1.0f, 1.0f, 1.0f, 1.0f, 1.0f };
        int _mode = 3;
        int _dragIdx = -1;
        public event EventHandler CurveChanged;

        public int Mode
        {
            get { return _mode; }
            set
            {
                if (_mode == value) return;
                _mode = value;
                _dragIdx = -1;
                Cursor = Interactive ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        bool Interactive { get { return _mode == 3; } }

        public CurveCanvas()
        {
            DoubleBuffered = true;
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

        Rectangle PlotRect() { return new Rectangle(62, 40, Width - 100, Height - 82); }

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
            Ui.Box(g, ClientRectangle, 8, Ui.Panel, Ui.Field);
            if (!Interactive)
            {
                DrawPreset(g);
                return;
            }

            var r = PlotRect();

            using (var gridPen = new Pen(Ui.Line, 1f))
            using (var refPen = new Pen(Ui.Muted, 1f) { DashStyle = DashStyle.Dash })
            using (var f = Ui.Font(12))
            using (var br = new SolidBrush(Ui.Muted))
            {
                float[] yMarks = new[] { 0.25f, 1.0f, 2.0f, 3.0f };
                foreach (float ym in yMarks)
                {
                    float y = r.Bottom - ((ym - 0.25f) / 2.75f) * r.Height;
                    g.DrawLine(Math.Abs(ym - 1.0f) < 0.01f ? refPen : gridPen, r.Left, y, r.Right, y);
                    g.DrawString(ym.ToString("0.00x"), f, br, 10, y - 8);
                }
                for (int i = 0; i <= 4; i++)
                {
                    float x = r.Left + r.Width * (i / 4.0f);
                    g.DrawLine(gridPen, x, r.Top, x, r.Bottom);
                    g.DrawString((i * 25) + "%", f, br, x - 13, r.Bottom + 11);
                }
            }

            var pts = new PointF[5];
            for (int i = 0; i < 5; i++) pts[i] = NodeToScreen(i);
            using (var fillPath = new GraphicsPath())
            {
                fillPath.AddLines(pts);
                fillPath.AddLine(pts[4].X, r.Bottom, pts[0].X, r.Bottom);
                fillPath.CloseFigure();
                using (var fill = new SolidBrush(Color.FromArgb(22, Ui.Green))) g.FillPath(fill, fillPath);
            }
            using (var linePen = new Pen(Ui.Green, 2f))
                g.DrawLines(linePen, pts);

            using (var f = Ui.Number(14))
            using (var pen = new Pen(Ui.Green, 2))
            {
                for (int i = 0; i < 5; i++)
                {
                    var p = pts[i];
                    float rad = (_dragIdx == i) ? 8 : 6;
                    using (var fill = new SolidBrush(_dragIdx == i ? Ui.Green : Ui.Panel))
                        g.FillEllipse(fill, p.X - rad, p.Y - rad, rad * 2, rad * 2);
                    g.DrawEllipse(pen, p.X - rad, p.Y - rad, rad * 2, rad * 2);
                    TextRenderer.DrawText(g, Nodes[i].ToString("0.00"), f,
                        new Rectangle((int)p.X - 24, (int)p.Y - 34, 48, 22), pen.Color, Ui.TextFlags | TextFormatFlags.HorizontalCenter);
                }
            }
        }

        void DrawPreset(Graphics g)
        {
            const int maxSpeed = 70;
            var r = new Rectangle(62, 40, Width - 100, Height - 100);
            using (var grid = new Pen(Ui.Line))
            using (var line = new Pen(Ui.Green, 2f))
            using (var f = Ui.Font(12))
            {
                for (int i = 0; i <= 6; i++)
                {
                    float y = r.Bottom - r.Height * i / 6f;
                    g.DrawLine(grid, r.Left, y, r.Right, y);
                    if (i % 2 == 0)
                        Ui.DrawText(g, (1f + i / 10f).ToString("0.0") + "×", f,
                            new Rectangle(8, (int)y - 8, 44, 16), Ui.Muted, StringAlignment.Far);
                }

                for (int speed = 0; speed <= maxSpeed; speed += 10)
                {
                    int x = r.Left + r.Width * speed / maxSpeed;
                    g.DrawLine(grid, x, r.Top, x, r.Bottom);
                    Ui.DrawText(g, speed.ToString(), f, new Rectangle(x - 17, r.Bottom + 7, 34, 17),
                        Ui.Muted, StringAlignment.Center);
                }

                Ui.DrawText(g, Ui.Chinese ? "示意曲线" : "Illustrative curve", f,
                    new Rectangle(r.Left, 12, r.Width, 17), Ui.Muted, StringAlignment.Far);
                Ui.DrawText(g, Ui.Chinese ? "输入速度（计数/毫秒）" : "Input speed (counts/ms)", f,
                    new Rectangle(r.Left, r.Bottom + 31, r.Width, 18), Ui.Muted, StringAlignment.Center);

                var pts = new PointF[maxSpeed + 1];
                for (int speed = 0; speed <= maxSpeed; speed++)
                    pts[speed] = new PointF(r.Left + r.Width * speed / (float)maxSpeed,
                        r.Bottom - r.Height * (PresetGain(_mode, speed) - 1f) / 0.6f);
                g.DrawLines(line, pts);
            }
        }

        // Approximate the reference shapes for display only; these are not sent to the device.
        static float PresetGain(int mode, float speed)
        {
            switch (mode)
            {
                case 0:
                    return 1f + 0.005f * speed;
                case 1:
                    float remaining = Math.Max(0f, 1f - speed / 20f);
                    return 1.5f - 0.5f * remaining * remaining * remaining;
                case 2:
                    float t = Math.Max(0f, Math.Min(1f, (speed - 9f) / 12f));
                    return 1f + 0.5f * t * t * (3f - 2f * t);
                default:
                    return 1f;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Interactive || e.Button != MouseButtons.Left) return;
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

    // Plot the tail of the same window used for the polling statistics.
    public class TimingGraph : Control
    {
        const int History = 120;
        double[] _samples = new double[0];
        int _total;
        public TimingGraph() { DoubleBuffered = ResizeRedraw = true; }

        public void SetSamples(double[] samples, int total)
        {
            _samples = samples;
            _total = total;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(54, 14, Width - 94, Height - 50);
            if (r.Width <= 0 || r.Height <= 0) return;
            int n = Math.Min(History, _samples.Length), first = _samples.Length - n;
            double max = 0;
            for (int i = first; i < _samples.Length; i++) max = Math.Max(max, _samples[i]);
            int step = max > 1000 ? 500 : max > 500 || n == 0 ? 250 : max > 250 ? 125 : 50;
            int ceiling = Math.Max(4, (int)Math.Ceiling(max / step)) * step;
            using (var f = Ui.Number(13))
            using (var grid = new Pen(Ui.Line))
            using (var vertical = new Pen(Ui.Gray(45)) { DashStyle = DashStyle.Dash })
            {
                for (int mark = 0; mark <= ceiling; mark += step)
                {
                    int y = r.Bottom - mark * r.Height / ceiling;
                    g.DrawLine(grid, r.Left, y, r.Right, y);
                    Ui.DrawText(g, mark.ToString(), f, new Rectangle(0, y - 10, 40, 20), Ui.Muted, StringAlignment.Far);
                }
                int divisions = n < 2 || n >= 6 ? 5 : 1;
                for (int i = 0; i <= divisions; i++)
                {
                    int index = (n - 1) * i / divisions;
                    int x = r.Left + (n < 2 ? i * r.Width / divisions : index * r.Width / (n - 1));
                    g.DrawLine(vertical, x, r.Top, x, r.Bottom);
                    if (n > 1)
                        Ui.DrawText(g, (_total - n + index + 1).ToString(), f,
                            new Rectangle(x - 40, r.Bottom + 9, 80, 20), Ui.Muted, StringAlignment.Center);
                }
            }

            if (n == 0)
            {
                var label = new Rectangle(r.Left + r.Width/2 - 88, r.Top + r.Height/2 - 20, 176, 40);
                using (var fill = new SolidBrush(BackColor)) g.FillRectangle(fill, label);
                Ui.DrawText(g, Ui.Chinese ? "暂无采样数据" : "No samples yet", Font, label, Ui.Muted, StringAlignment.Center);
                return;
            }
            var pts = new PointF[n];
            for (int i = 0; i < n; i++)
                pts[i] = new PointF(r.Left + r.Width * i / (float)Math.Max(1, n - 1),
                    r.Bottom - (float)(_samples[first + i] / ceiling) * r.Height);
            if (n > 1)
            {
                using (var area = new GraphicsPath())
                using (var fill = new SolidBrush(Color.FromArgb(22, Ui.Green)))
                {
                    area.AddLines(pts);
                    area.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
                    area.CloseFigure();
                    g.FillPath(fill, area);
                }
                using (var pen = new Pen(Ui.Green, 2) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
            }
            using (var dot = new SolidBrush(Ui.Green)) g.FillEllipse(dot, pts[n-1].X - 4, pts[n-1].Y - 4, 8, 8);
        }
    }

    public partial class MainForm
    {
        void BuildPageDynamic(Panel p)
        {
            var curve = Surface(p, 0, 0, 544, 524, L("响应曲线", "Response curve"));
            _chkDynEn = Switch(curve, L("动态灵敏度", "Dynamic sensitivity"), 323, 15, 214);
            _cmbDynMode = Combo(curve, 24, 68, 189, L("经典", "Classic"), L("自然", "Natural"), L("跳跃", "Jump"), L("自定义", "Custom"));
            _cmbDynMode.SelectedIndex = 3;
            Caption(curve, L("阈值", "Threshold"), 256, 68, 115, 32, 14, false, true, true);
            _numDynThresh = Number(curve, 393, 68, 127, 0, 250, 0);
            _curveCanvas = new CurveCanvas { Bounds = new Rectangle(20, 130, 504, 299) };
            curve.Controls.Add(_curveCanvas);
            _btnCurveFlat = ActionButton(curve, L("重置曲线", "Reset curve"), "rotate-ccw", 376, 466, 144, () => {
                for (int i = 0; i < 5; i++) _curveCanvas.Nodes[i] = 1;
                _curveCanvas.Invalidate();
            });
            _cmbDynMode.SelectedIndexChanged += (s,e) => {
                _curveCanvas.Mode = _cmbDynMode.SelectedIndex;
                _btnCurveFlat.Enabled = _cmbDynMode.SelectedIndex == 3;
            };
            var rotation = Surface(p, 560, 0, 320, 524, L("旋转角度", "Rotation"));
            _trkAngle = new SmoothSlider { Bounds = new Rectangle(18, 368, 284, 72), Minimum = -44, Maximum = 44,
                Marks = new[] { -44, 0, 44 }, Signed = true, Format = v => v + "°", AccessibleName = L("角度", "Rotation") };
            rotation.Controls.Add(_trkAngle);
            var dial = new BufferedPanel { Bounds = new Rectangle(16, 66, 288, 280), Cursor = Cursors.Hand };
            Action<Point> rotate = point => {
                if (point.Y >= 140) return;
                _trkAngle.Value = (int)Math.Round(Math.Atan2(point.X - 144, 140 - point.Y) * 180 / Math.PI);
            };
            dial.MouseDown += (s,e) => {
                if (e.Button != MouseButtons.Left) return;
                _trkAngle.Focus();
                dial.Capture = true;
                rotate(e.Location);
            };
            dial.MouseMove += (s,e) => { if (dial.Capture && e.Button == MouseButtons.Left) rotate(e.Location); };
            dial.MouseUp += (s,e) => dial.Capture = false;
            dial.DoubleClick += (s,e) => _trkAngle.Value = 0;
            dial.Paint += (s,e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (var cross = new Pen(Ui.Gray(93)) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(cross, 144, 5, 144, 275);
                    g.DrawLine(cross, 8, 140, 280, 140);
                }
                g.TranslateTransform(144, 140);
                using (var guide = new Pen(Ui.Line, 2)) g.DrawArc(guide, -127, -127, 254, 254, 226, 88);
                g.RotateTransform(_trkAngle.Value);
                using (var direction = new Pen(Ui.Green, 2)) g.DrawLine(direction, 0, -126, 0, -99);
                using (var pin = new SolidBrush(Ui.Green)) g.FillEllipse(pin, -4, -131, 8, 8);
                g.DrawImage(Ui.MouseImage, -50, -100, 100, 200);
            };
            rotation.Controls.Add(dial);
            _trkAngle.ValueChanged += (s,e) => dial.Invalidate();
            _btnAngleZero = ActionButton(rotation, L("归零", "Reset angle"), "rotate-ccw", 88, 466, 144, () => _trkAngle.Value = 0);
        }

        void BuildPageLab(Panel p)
        {
            var tabs = new Panel { Bounds = new Rectangle(0, 0, 360, 46) };
            tabs.Paint += (s,e) => Ui.Box(e.Graphics, tabs.ClientRectangle, 23, Ui.Canvas, Ui.Gray(92));
            p.Controls.Add(tabs);
            var chart = ActionButton(tabs, L("轮询测试", "Polling test"), "activity", 5, 5, 155, null);
            var bindings = ActionButton(tabs, L("板载映射", "Onboard bindings"), "layers-2", 162, 5, 193, null);
            chart.Segment = bindings.Segment = true;
            chart.Height = bindings.Height = 36;
            _samplingState = Caption(p, "", 378, 0, 264, 46, 15, false, true, true);
            _btnRawReset = ActionButton(p, "", "rotate-ccw", 656, 4, 38, ResetSampling, L("重置测试", "Reset test"));
            _btnRawReset.Height = 38;
            _btnRawReset.IconSize = 19;
            _btnSampling = ActionButton(p, "", "play", 708, 3, 172, () => SetSampling(!_sampling));
            _btnSampling.Quiet = false;
            _btnSampling.Pill = true;
            _btnSampling.Height = 40;
            _btnSampling.Font = Ui.Font(16);

            var live = Surface(p, 0, 68, CARD_W, 460, null);
            string[] labels = { L("当前轮询率", "Polling rate"), L("峰值", "Peak"), L("平均间隔", "Mean interval"),
                L("抖动", "Jitter"), L("样本数", "Samples") };
            for (int i = 0; i < labels.Length; i++)
            {
                int x = 30 + 164*i;
                if (i > 0) Rule(live, x, 29, 1, 53);
                Caption(live, labels[i], x+1, 21, 162, 26, 14, false, true).TextAlign = ContentAlignment.MiddleCenter;
                _stats[i] = Caption(live, "", x+1, 47, 162, 40);
                _stats[i].TextAlign = ContentAlignment.MiddleCenter;
                _stats[i].Font = Ui.Number(i == 4 ? 23 : 25);
            }
            _stats[0].ForeColor = Ui.Green;
            Rule(live, 32, 108, CARD_W - 64);
            Caption(live, L("报告间隔 (µs)", "Report interval (µs)"), 28, 122, 202, 32, 17);
            _samplingMode = Caption(live, "", 230, 122, 622, 32, 14, false, true, true);
            _timingGraph = new TimingGraph { Bounds = new Rectangle(26, 162, CARD_W - 52, 278),
                AccessibleName = L("报告间隔曲线", "Report interval graph") };
            live.Controls.Add(_timingGraph);
            UpdateSamplingButton();
            RefreshTimingUi();

            var table = new Panel { Bounds = live.Bounds, BackColor = Ui.Panel };
            p.Controls.Add(table);
            _lvButtons = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.None, OwnerDraw = true,
                BackColor = Ui.Panel, ForeColor = Ui.Ink };
            _lvButtons.Columns.Add("ID", 80);
            _lvButtons.Columns.Add(L("按键", "Button"), 188);
            _lvButtons.Columns.Add(L("标准层", "Standard"), 286);
            _lvButtons.Columns.Add("Hypershift", 296);
            _lvButtons.SmallImageList = new ImageList { ImageSize = new Size(1, 46) };
            _lvButtons.Disposed += (s,e) => {
                var icons = ((ListView)s).SmallImageList;
                if (icons != null) icons.Dispose();
            };
            _lvButtons.DrawColumnHeader += (s,e) => {
                using (var b = new SolidBrush(Ui.Field)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, Rectangle.Inflate(e.Bounds,-8,0), Ui.Muted, Ui.TextFlags);
            };
            _lvButtons.DrawSubItem += (s,e) => {
                using (var b = new SolidBrush(e.Item.Selected ? Ui.Line : e.ItemIndex % 2 == 1 ? Ui.Panel : Ui.Canvas)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var f = e.ColumnIndex >= 2 ? new Font("Consolas", 14, GraphicsUnit.Pixel) : Ui.Font(14))
                    TextRenderer.DrawText(e.Graphics, e.SubItem.Text, f, Rectangle.Inflate(e.Bounds,-8,0), Ui.Ink, Ui.TextFlags);
            };
            table.Controls.Add(_lvButtons);
            _emptyBindings = Caption(table, L("暂无板载映射", "No onboard bindings available"), 0, 0, CARD_W, 44, 16, false, true);
            _emptyBindings.TextAlign = ContentAlignment.MiddleCenter;
            _emptyBindings.BringToFront();
            Action<bool> showLive = value => {
                if (!value) SetSampling(false);
                _showBindings = !value;
                live.Visible = chart.Selected = _btnRawReset.Visible = _btnSampling.Visible = _samplingState.Visible = value;
                table.Visible = bindings.Selected = !value;
            };
            chart.Click += (s,e) => showLive(true);
            bindings.Click += (s,e) => showLive(false);
            showLive(!_showBindings);
            EventHandler fit = (s,e) => {
                live.Height = table.Height = Math.Max(444, p.Height - live.Top);
                _timingGraph.Height = live.Height - _timingGraph.Top - 20;
                _emptyBindings.Top = (table.Height - _emptyBindings.Height) / 2;
            };
            p.Resize += fit;
            live.Disposed += (s,e) => p.Resize -= fit;
            fit(null, EventArgs.Empty);
        }

        void UpdateSamplingButton()
        {
            _btnSampling.Primary = !_sampling;
            _btnSampling.Glyph = _sampling ? "pause" : "play";
            _btnSampling.Text = _sampling ? L("暂停", "Pause") :
                _totalPackets > 0 ? L("继续测试", "Resume") : L("开始测试", "Start test");
            _btnSampling.Invalidate();
        }

        void ResetSampling()
        {
            SetSampling(false);
            _recentIntervalsUs.Clear();
            _peakHz = _totalPackets = 0;
            _lastQpc = 0;
            UpdateSamplingButton();
            RefreshTimingUi();
        }

        void SetStats(double hz, double peak, double avg, double std, int count)
        {
            _stats[0].Text = hz > 0 ? hz.ToString("F0") + " Hz" : "-";
            _stats[1].Text = peak > 0 ? peak.ToString("F0") + " Hz" : "-";
            _stats[2].Text = avg > 0 ? avg.ToString("F1") + " µs" : "-";
            _stats[3].Text = avg > 0 ? std.ToString("F1") + " µs" : "-";
            _stats[4].Text = count.ToString("N0");
        }

        void RefreshTimingUi()
        {
            bool moving = _lastQpc != 0 && Stopwatch.GetTimestamp() - _lastQpc < Stopwatch.Frequency / 2;
            _samplingState.ForeColor = _sampling ? Ui.Green : Ui.Muted;
            _samplingState.Text = _sampling ? (moving ? L("采样中", "Sampling") : L("等待鼠标移动", "Waiting for movement")) :
                _totalPackets > 0 ? L("已暂停", "Paused") : L("未开始", "Ready");
            _btnRawReset.Enabled = _totalPackets > 0;
            var samples = _recentIntervalsUs.ToArray();
            _timingGraph.SetSamples(samples, _totalPackets);
            int n = samples.Length;
            if (n < 4) { SetStats(0, 0, 0, 0, _totalPackets); return; }
            double sum = 0;
            for (int i = 0; i < n; i++) sum += samples[i];
            double avg = sum / n;
            double varSum = 0;
            for (int i = 0; i < n; i++) { double d = samples[i] - avg; varSum += d * d; }
            double std = Math.Sqrt(varSum / n);
            double hz = avg > 0 ? 1000000.0 / avg : 0;
            if (hz > _peakHz && hz <= 9000) _peakHz = hz;
            SetStats(hz, _peakHz, avg, std, _totalPackets);
        }

    }
}
