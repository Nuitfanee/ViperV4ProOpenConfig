// ============================================================================
// ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Author: Qiye-Theideamaker
// Co-author:       loannes
// Original Repo:   https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
// Copyright (c) 2026 Qiye-Theideamaker. All Rights Reserved.
//
// 【严禁商用 · 严禁转载 · 允许署名二次开发】
// 1. 本项目为纯非盈利项目，严禁任何形式的商用、售卖、付费代刷或盈利活动；
// 2. 未经作者书面授权，严禁原样转载、搬运或二次分发本源码及文档；
// 3. 允许二次开发，但必须显著注释来源于原作者 Qiye-Theideamaker 及原仓库，
//    且二次开发产物同样严禁商用盈利。详见仓库根目录 LICENSE 文件。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ViperConfig4
{
    /// <summary>
    /// 雷云风格「灵敏度匹配器」可视化向导弹窗（零术语、双缓冲 60fps 实时双轨动画）。
    /// 支持「两只鼠标并排一起滑」和「单手先后滑」两种方式。
    /// </summary>
    public sealed class SensitivityMatcherDialog : Form
    {
        const int WM_INPUT = 0x00FF;
        const uint RID_INPUT = 0x10000003;
        const uint RIDEV_INPUTSINK = 0x00000100;
        const uint RIDEV_REMOVE = 0x00000001;
        const uint RIDI_DEVICENAME = 0x20000007;

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, wParam; }

        [StructLayout(LayoutKind.Sequential)]
        struct RAWMOUSE { public ushort usFlags; public uint ulButtons, ulRawButtons; public int lLastX, lLastY; public uint ulExtraInformation; }

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUT { public RAWINPUTHEADER header; public RAWMOUSE mouse; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, StringBuilder pData, ref uint pcbSize);

        // 推荐最小有效移动距离（约 10–15 cm @ 800 DPI ≈ 3200，这里设 1600 就能出高准度）
        const double TARGET_DIST = 2400.0;
        const double MIN_VALID_DIST = 400.0;

        readonly bool _zh;
        readonly int _currentDpi;
        readonly Dictionary<IntPtr, bool> _devCache = new Dictionary<IntPtr, bool>();

        bool _singleHandMode;       // false = 两只一起滑（默认，同雷云）；true = 单手先后滑
        int _step = 0;              // 0 = 准备, 1 = 正在滑动校准, 2 = 结果对比
        int _seqPhase = 0;          // 单手模式：0 = 滑旧鼠标, 1 = 滑 V4 Pro
        bool _isRecording;          // 当前是否正在按住采样
        bool _seenRef;              // 是否已晃动检测到旧鼠标
        bool _seenV4;               // 是否已晃动检测到 V4 Pro
        double _refDist;
        double _v4Dist;
        int _recommendedDpi;
        double _exactDpi;

        UiButton _btnModeBoth;
        UiButton _btnModeOne;
        UiButton _btnAction;
        Button _btnRetry;
        Button _btnApply;
        CanvasPanel _canvas;
        Timer _uiTimer;

        public int AppliedDpi { get; private set; }
        public bool ShouldApply { get; private set; }

        sealed class CanvasPanel : Panel
        {
            public CanvasPanel()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }
        }

        string L(string zh, string en) { return _zh ? zh : en; }

        public SensitivityMatcherDialog(int currentDpi, bool zh, Icon icon)
        {
            _currentDpi = Math.Max(100, currentDpi);
            Ui.DarkChrome(this);
            _zh = zh;
            _recommendedDpi = _currentDpi;

            Text = L("灵敏度匹配器 · ", "Sensitivity Matcher · ") + Program.ProductName;
            ClientSize = new Size(740, 520);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Ui.Canvas;
            ForeColor = Ui.Ink;
            Font = Ui.Font(14);
            KeyPreview = true;
            if (icon != null) Icon = icon;

            BuildUi();

            _uiTimer = new Timer { Interval = 16 };
            _uiTimer.Tick += (s, e) => { _canvas.Invalidate(); };
            _uiTimer.Start();

            Shown += (s, e) => RegisterMouseRawInput(true);
            FormClosing += (s, e) =>
            {
                RegisterMouseRawInput(false);
                if (_uiTimer != null) { _uiTimer.Stop(); _uiTimer.Dispose(); _uiTimer = null; }
            };
        }

        void BuildUi()
        {
            // 顶部模式切换胶囊（默认：两只并排一起滑）
            _btnModeBoth = new UiButton { Text = L("同时测量", "Together"), Bounds = new Rectangle(28, 18, 132, 34) };
            _btnModeBoth.Click += (s, e) => SetMode(false);
            _btnModeOne = new UiButton { Text = L("分步测量", "One at a time"), Bounds = new Rectangle(168, 18, 140, 34) };
            _btnModeOne.Click += (s, e) => SetMode(true);
            Controls.AddRange(new Control[] { _btnModeBoth, _btnModeOne });

            // 中间超大可视化动画画布
            _canvas = new CanvasPanel
            {
                Location = new Point(28, 66),
                Size = new Size(684, 376),
                BackColor = Ui.Canvas
            };
            _canvas.Paint += OnPaintCanvas;
            Controls.Add(_canvas);

            // 底部操作按钮
            _btnRetry = new UiButton { Text = L("重测", "Retry"), Glyph = "rotate-ccw", Bounds = new Rectangle(28, 458, 125, 39) };
            _btnRetry.Click += (s, e) => ResetMeasurement();

            _btnAction = new UiButton { Bounds = new Rectangle(475, 458, 237, 39), Primary = true };
            _btnAction.Click += (s, e) => OnPrimaryActionClick();

            _btnApply = new UiButton { Bounds = _btnAction.Bounds, Primary = true, Glyph = "check" };
            _btnApply.Visible = false;
            _btnApply.Click += (s, e) =>
            {
                AppliedDpi = _recommendedDpi;
                ShouldApply = true;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnClose = new UiButton { Text = L("关闭", "Close"), Bounds = new Rectangle(364, 458, 100, 39) };
            btnClose.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { _btnRetry, _btnAction, _btnApply, btnClose });
            UpdateControlsState();
        }

        void UpdateControlsState()
        {
            _btnModeBoth.Selected = !_singleHandMode;
            _btnModeOne.Selected = _singleHandMode;
            _btnRetry.Visible = _step > 0;
            _btnApply.Visible = _step == 2;
            _btnApply.Text = L("应用 ", "Apply ") + _recommendedDpi + " DPI";
            _btnAction.Visible = _step != 2;
            _btnAction.Glyph = _isRecording ? "square" : "play";
            _btnAction.Text = _isRecording ? L("结束测量", "Finish measurement") : L("开始测量", "Start measurement");
        }

        void OnPaintCanvas(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            bool done = _step == 2;
            bool second = _singleHandMode && _seqPhase == 1;
            bool ready = _singleHandMode ? (second ? _v4Dist : _refDist) >= TARGET_DIST * .7 :
                Math.Min(_v4Dist, _refDist) >= MIN_VALID_DIST && Math.Max(_v4Dist, _refDist) >= TARGET_DIST * .7;
            bool shortMove = !_isRecording && _step == 1 && !second;
            string title = done ? L("匹配结果", "Matched sensitivity") :
                _isRecording && ready ? L("距离足够，可以结束测量", "Ready to finish") :
                shortMove ? L("移动距离不足", "More movement needed") :
                !_singleHandMode ? L("两只鼠标并排向右移动", "Slide both mice together to the right") :
                second ? L("用 Viper V4 Pro 移动相同距离", "Move Viper V4 Pro the same distance") :
                L("先向右移动旧鼠标", "Slide your old mouse to the right");
            string summary = _currentDpi + " DPI";
            if (done || (_refDist >= MIN_VALID_DIST && _v4Dist >= MIN_VALID_DIST))
            {
                int estimate = done ? _recommendedDpi : ViperTransport.NormalizeDpi((int)Math.Round(_currentDpi * _refDist / _v4Dist));
                summary += "    →    " + estimate + " DPI";
            }
            Ui.Box(g, _canvas.ClientRectangle, 8, Ui.Panel, Ui.Field);
            using (var f = Ui.Font(20, true))
                TextRenderer.DrawText(g, title, f, new Rectangle(32, 24, 620, 40), Ui.Ink, Ui.TextFlags);
            using (var f = Ui.Number(25))
                TextRenderer.DrawText(g, summary, f, new Rectangle(32, 68, 620, 42), Ui.Ink, Ui.TextFlags);
            double max = Math.Max(_refDist, _v4Dist);
            if (!done) max = Math.Max(TARGET_DIST, max * 1.08);
            DrawTrack(g, 133, L("旧鼠标", "Reference mouse"), _seenRef || _singleHandMode, _refDist / max, done ? "100%" : "");
            DrawTrack(g, 227, "Viper V4 Pro", _seenV4 || _singleHandMode, _v4Dist / max, done ? (_v4Dist / _refDist).ToString("P1") : "");
            string status = done ? string.Format(L("Viper V4 Pro 差值  {0:+0.0;-0.0;0}%", "Viper V4 Pro difference  {0:+0.0;-0.0;0}%"), (_v4Dist / _refDist - 1) * 100) :
                _isRecording ? L("正在测量", "Measuring") : second ? L("旧鼠标已记录", "Reference saved") :
                L("建议距离  15 cm", "Target distance  15 cm");
            TextRenderer.DrawText(g, status, Font, new Rectangle(32, 321, 620, 32), Ui.Muted, Ui.TextFlags);
        }

        void DrawTrack(Graphics g, int y, string name, bool seen, double ratio, string result)
        {
            string status = result.Length > 0 ? result : seen ? L("已检测", "Detected") : L("待检测", "Waiting");
            TextRenderer.DrawText(g, name, Font, new Rectangle(32, y, 300, 24), Ui.Ink, Ui.TextFlags);
            TextRenderer.DrawText(g, status, Font, new Rectangle(345, y, 305, 24), Ui.Muted, Ui.TextFlags | TextFormatFlags.Right);
            Ui.Box(g, new Rectangle(48, y+46, 588, 5), 2, Ui.Line, Ui.Line);
            int width = (int)Math.Round(588 * Math.Min(ratio, 1));
            Ui.Box(g, new Rectangle(48, y+46, width, 5), 2, Ui.Green, Ui.Green);
            Ui.Box(g, new Rectangle(31+width, y+31, 35, 35), 18, Ui.Canvas, Ui.Line);
            Ui.Icon(g, "mouse", 38+width, y+38, 21, seen ? Ui.Green : Ui.Muted);
        }

        void SetMode(bool singleHand)
        {
            _singleHandMode = singleHand;
            ResetMeasurement();
        }

        void ResetMeasurement()
        {
            _step = 0;
            _seqPhase = 0;
            _isRecording = false;
            _refDist = 0;
            _v4Dist = 0;
            _recommendedDpi = _currentDpi;
            _exactDpi = _currentDpi;
            UpdateControlsState();
            _canvas.Invalidate();
        }

        void OnPrimaryActionClick()
        {
            if (_step == 2) return;
            if (!_isRecording) StartRecording();
            else StopRecording();
        }

        void StartRecording()
        {
            if (_step == 0)
            {
                _refDist = 0;
                _v4Dist = 0;
            }
            _step = 1;
            _isRecording = true;
            UpdateControlsState();
            _canvas.Invalidate();
        }

        void StopRecording()
        {
            _isRecording = false;
            if (_singleHandMode && _seqPhase == 0)
            {
                if (_refDist < MIN_VALID_DIST)
                {
                    // 距离太短，留在第 0 阶段提示再滑长一点
                    UpdateControlsState();
                    _canvas.Invalidate();
                    return;
                }
                _seqPhase = 1;
                UpdateControlsState();
                _canvas.Invalidate();
                return;
            }

            if (_refDist >= MIN_VALID_DIST && _v4Dist >= MIN_VALID_DIST)
            {
                _exactDpi = _currentDpi * (_refDist / _v4Dist);
                _recommendedDpi = ViperTransport.NormalizeDpi((int)Math.Round(_exactDpi));
                _step = 2;
            }
            else
            {
                // 没滑够或只动了一只鼠标，留在步骤 1 给提示
                _step = 1;
            }
            UpdateControlsState();
            _canvas.Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && _step < 2 && !_isRecording)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                StartRecording();
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && _isRecording)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                StopRecording();
                return;
            }
            base.OnKeyUp(e);
        }

        void RegisterMouseRawInput(bool enable)
        {
            var rid = new RAWINPUTDEVICE[] {
                new RAWINPUTDEVICE
                {
                    UsagePage = 0x01, Usage = 0x02,
                    Flags = enable ? RIDEV_INPUTSINK : RIDEV_REMOVE,
                    Target = enable ? Handle : IntPtr.Zero
                }
            };
            RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        bool IsV4Pro(IntPtr hDev)
        {
            bool cached;
            if (_devCache.TryGetValue(hDev, out cached)) return cached;
            bool isV4 = false;
            try
            {
                uint sz = 0;
                GetRawInputDeviceInfo(hDev, RIDI_DEVICENAME, null, ref sz);
                if (sz > 0 && sz < 1024)
                {
                    var sb = new StringBuilder((int)sz + 2);
                    if (GetRawInputDeviceInfo(hDev, RIDI_DEVICENAME, sb, ref sz) > 0)
                    {
                        string u = sb.ToString().ToUpperInvariant();
                        isV4 = u.Contains("VID_1532") && (u.Contains("PID_00E5") || u.Contains("PID_00E6"));
                    }
                }
            }
            catch { }
            _devCache[hDev] = isV4;
            return isV4;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT)
            {
                uint sz = (uint)Marshal.SizeOf(typeof(RAWINPUT));
                uint hdr = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
                IntPtr buf = Marshal.AllocHGlobal((int)sz);
                try
                {
                    if (GetRawInputData(m.LParam, RID_INPUT, buf, ref sz, hdr) > 0)
                    {
                        var raw = (RAWINPUT)Marshal.PtrToStructure(buf, typeof(RAWINPUT));
                        if ((raw.mouse.usFlags & 1) == 0)
                        {
                            double d = Math.Sqrt((double)raw.mouse.lLastX * raw.mouse.lLastX + (double)raw.mouse.lLastY * raw.mouse.lLastY);
                            if (d > 0.0)
                            {
                                bool isV4 = IsV4Pro(raw.header.Device);
                                if (isV4) _seenV4 = true; else _seenRef = true;
                                if (_isRecording)
                                {
                                    if (!_singleHandMode)
                                    {
                                        if (isV4) _v4Dist += d; else _refDist += d;
                                    }
                                    else
                                    {
                                        if (_seqPhase == 0) _refDist += d; else _v4Dist += d;
                                    }
                                }
                            }
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            base.WndProc(ref m);
        }

    }
}
