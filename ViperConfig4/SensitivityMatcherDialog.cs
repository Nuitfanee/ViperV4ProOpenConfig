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

        // 配色
        static readonly Color C_BG = Color.FromArgb(14, 18, 22);
        static readonly Color C_PANEL = Color.FromArgb(22, 27, 34);
        static readonly Color C_BORDER = Color.FromArgb(46, 56, 68);
        static readonly Color C_GREEN = Color.FromArgb(0, 230, 118);
        static readonly Color C_GREEN_D = Color.FromArgb(18, 56, 38);
        static readonly Color C_AMBER = Color.FromArgb(255, 183, 77);
        static readonly Color C_CYAN = Color.FromArgb(56, 189, 248);
        static readonly Color C_WHITE = Color.FromArgb(240, 244, 248);
        static readonly Color C_MUTED = Color.FromArgb(142, 156, 170);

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

        Button _btnModeBoth;
        Button _btnModeOne;
        Button _btnAction;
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
            _zh = zh;
            _recommendedDpi = _currentDpi;

            Text = L("灵敏度匹配器 · ViperConfig 4", "Sensitivity Matcher · ViperConfig 4");
            ClientSize = new Size(740, 520);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = C_BG;
            ForeColor = C_WHITE;
            Font = new Font("Microsoft YaHei UI", 9.5f);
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
            _btnModeBoth = MakeTabBtn(L("两只鼠标一起滑（推荐）", "Slide Both Together"), new Point(28, 20), 196);
            _btnModeBoth.Click += (s, e) => SetMode(false);
            _btnModeOne = MakeTabBtn(L("单手先后分别滑", "Slide One by One"), new Point(232, 20), 156);
            _btnModeOne.Click += (s, e) => SetMode(true);
            Controls.AddRange(new Control[] { _btnModeBoth, _btnModeOne });

            // 中间超大可视化动画画布
            _canvas = new CanvasPanel
            {
                Location = new Point(28, 66),
                Size = new Size(684, 376),
                BackColor = C_PANEL
            };
            _canvas.Paint += OnPaintCanvas;
            Controls.Add(_canvas);

            // 底部操作按钮
            _btnRetry = MakeActionBtn(L("↺ 重新测量", "↺ Retry"), new Point(28, 458), 140, false);
            _btnRetry.Click += (s, e) => ResetMeasurement();

            _btnAction = MakeActionBtn(L("按住 空格键 或点此开始滑动", "Hold SPACE or Click to Start"), new Point(182, 458), 376, true);
            _btnAction.Click += (s, e) => OnPrimaryActionClick();

            _btnApply = MakeActionBtn(L("✓ 一键应用", "✓ Apply DPI"), new Point(182, 458), 376, true);
            _btnApply.Visible = false;
            _btnApply.Click += (s, e) =>
            {
                AppliedDpi = _recommendedDpi;
                ShouldApply = true;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnClose = MakeActionBtn(L("关闭", "Close"), new Point(572, 458), 140, false);
            btnClose.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { _btnRetry, _btnAction, _btnApply, btnClose });
            UpdateControlsState();
        }

        Button MakeTabBtn(string text, Point loc, int w)
        {
            var b = new Button
            {
                Text = text, Location = loc, Size = new Size(w, 32),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        Button MakeActionBtn(string text, Point loc, int w, bool primary)
        {
            var b = new Button
            {
                Text = text, Location = loc, Size = new Size(w, 42),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Bold),
                BackColor = primary ? C_GREEN_D : Color.FromArgb(30, 36, 44),
                ForeColor = primary ? C_GREEN : C_WHITE,
                TabStop = false
            };
            b.FlatAppearance.BorderColor = primary ? C_GREEN : C_BORDER;
            b.FlatAppearance.BorderSize = primary ? 2 : 1;
            return b;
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

        void UpdateControlsState()
        {
            _btnModeBoth.BackColor = !_singleHandMode ? C_GREEN_D : C_PANEL;
            _btnModeBoth.ForeColor = !_singleHandMode ? C_GREEN : C_MUTED;
            _btnModeBoth.FlatAppearance.BorderColor = !_singleHandMode ? C_GREEN : C_BORDER;

            _btnModeOne.BackColor = _singleHandMode ? C_GREEN_D : C_PANEL;
            _btnModeOne.ForeColor = _singleHandMode ? C_GREEN : C_MUTED;
            _btnModeOne.FlatAppearance.BorderColor = _singleHandMode ? C_GREEN : C_BORDER;

            if (_step == 2)
            {
                _btnAction.Visible = false;
                _btnApply.Visible = true;
                _btnApply.Text = string.Format(L("✓ 一键应用 {0} DPI", "✓ Apply {0} DPI"), _recommendedDpi);
                _btnApply.BackColor = C_GREEN;
                _btnApply.ForeColor = Color.FromArgb(10, 14, 18);
                _btnRetry.Visible = true;
            }
            else
            {
                _btnApply.Visible = false;
                _btnAction.Visible = true;
                _btnRetry.Visible = (_refDist > 0 || _v4Dist > 0 || _step > 0);
                if (_isRecording)
                {
                    _btnAction.Text = (_singleHandMode && _seqPhase == 0)
                        ? L("■ 滑好了，点此完成「旧鼠标」（或松开空格）", "■ Done with Old Mouse (or release SPACE)")
                        : L("■ 滑好了，点此查看结果（或松开空格）", "■ Finish & View Result (or release SPACE)");
                    _btnAction.BackColor = Color.FromArgb(62, 22, 28);
                    _btnAction.ForeColor = Color.FromArgb(255, 110, 110);
                    _btnAction.FlatAppearance.BorderColor = Color.FromArgb(255, 82, 82);
                }
                else
                {
                    _btnAction.BackColor = C_GREEN_D;
                    _btnAction.ForeColor = C_GREEN;
                    _btnAction.FlatAppearance.BorderColor = C_GREEN;
                    if (_singleHandMode)
                    {
                        _btnAction.Text = (_seqPhase == 0)
                            ? L("▶ 开始：用【旧鼠标】从左向右滑（或按住空格）", "▶ Start: Slide Old Mouse (or hold SPACE)")
                            : L("▶ 下一步：用【毒蝰 V4 Pro】滑同样距离（或按住空格）", "▶ Next: Slide V4 Pro Same Distance");
                    }
                    else
                    {
                        _btnAction.Text = L("▶ 按住 空格键 或点此开始（两只一起向右滑）", "▶ Hold SPACE or Click (Slide Both Right)");
                    }
                }
            }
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

        // === 绘制极简可视化界面 ===
        void OnPaintCanvas(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = _canvas.Width, h = _canvas.Height;

            // 外边框
            using (var pen = new Pen(C_BORDER, 1.5f))
                DrawRoundRect(g, new RectangleF(1, 1, w - 2, h - 2), 14, null, pen);

            // 顶部分步进度条
            DrawStepHeader(g, w);

            if (_step == 2)
            {
                DrawResultView(g, w, h);
            }
            else
            {
                DrawCalibrationView(g, w, h);
            }
        }

        void DrawStepHeader(Graphics g, int w)
        {
            string[] titles = {
                L("1. 放好鼠标", "1. Get Ready"),
                L("2. 滑动校准", "2. Slide Mice"),
                L("3. 应用结果", "3. Apply DPI")
            };
            int segW = (w - 80) / 3;
            for (int i = 0; i < 3; i++)
            {
                int cx = 40 + i * segW + segW / 2;
                bool active = (_step == i);
                bool done = (_step > i);
                Color col = (active || done) ? C_GREEN : C_MUTED;
                if (i < 2)
                {
                    using (var p = new Pen(done ? C_GREEN : C_BORDER, 2f))
                        g.DrawLine(p, cx + 18, 34, cx + segW - 18, 34);
                }
                using (var br = new SolidBrush(done ? C_GREEN : (active ? C_GREEN_D : C_BG)))
                using (var p = new Pen(col, 2f))
                {
                    g.FillEllipse(br, cx - 13, 21, 26, 26);
                    g.DrawEllipse(p, cx - 13, 21, 26, 26);
                }
                using (var f = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
                using (var br = new SolidBrush(done ? C_BG : col))
                    DrawCentered(g, done ? "✓" : (i + 1).ToString(), f, br, cx, 34);
                using (var f = new Font("Microsoft YaHei UI", 8.5f, active ? FontStyle.Bold : FontStyle.Regular))
                using (var br = new SolidBrush(col))
                    DrawCentered(g, titles[i], f, br, cx, 58);
            }
            using (var p = new Pen(Color.FromArgb(36, 44, 54), 1f))
                g.DrawLine(p, 24, 76, w - 24, 76);
        }

        void DrawCalibrationView(Graphics g, int w, int h)
        {
            // 中央主引导语（大白话）
            string headline, sub;
            if (_isRecording)
            {
                bool enough = (!_singleHandMode && _refDist >= MIN_VALID_DIST && _v4Dist >= MIN_VALID_DIST && Math.Max(_refDist, _v4Dist) >= TARGET_DIST * 0.7)
                           || (_singleHandMode && _seqPhase == 0 && _refDist >= TARGET_DIST * 0.7)
                           || (_singleHandMode && _seqPhase == 1 && _v4Dist >= TARGET_DIST * 0.7);
                if (enough)
                {
                    headline = L("✓ 距离足够了！现在松开空格（或点下方停止）", "✓ Great distance! Release SPACE or click Stop");
                }
                else if (_singleHandMode && _seqPhase == 0)
                {
                    headline = L("正在记录【旧鼠标】… 请沿水平直线向右滑", "Recording Old Mouse… Slide straight right");
                }
                else if (_singleHandMode && _seqPhase == 1)
                {
                    headline = L("正在记录【毒蝰 V4 Pro】… 请滑完全相同的距离", "Recording V4 Pro… Slide the exact same distance");
                }
                else
                {
                    headline = L("正在记录… 把两只鼠标并排一起向右滑！", "Recording… Slide BOTH mice together to the right!");
                }
                sub = L("建议贴着尺子或鼠标垫边缘移动，这样结果最准", "Tip: Slide along a ruler or mousepad edge for best accuracy");
            }
            else if (_step == 1 && !_singleHandMode && (_refDist < MIN_VALID_DIST || _v4Dist < MIN_VALID_DIST))
            {
                headline = (_refDist < MIN_VALID_DIST)
                    ? L("还没检测到【旧鼠标】移动，请两只一起滑再试一次", "Didn't detect Old Mouse movement. Slide both together!")
                    : L("还没检测到【毒蝰 V4 Pro】移动，请两只一起滑再试一次", "Didn't detect V4 Pro movement. Slide both together!");
                sub = L("如果只有一只手不好同时推，可以点左上角切到「单手先后分别滑」", "Prefer one hand? Switch to 'Slide One by One' above.");
            }
            else if (_singleHandMode && _seqPhase == 1)
            {
                headline = L("✓ 旧鼠标已记录！现在换【毒蝰 V4 Pro】", "✓ Old mouse saved! Now switch to V4 Pro");
                sub = L("把毒蝰 V4 Pro 放到刚才完全相同的起点，按住空格滑到同一终点", "Place V4 Pro at the exact same start point and slide to the same end");
            }
            else if (_singleHandMode)
            {
                headline = L("用旧鼠标和毒蝰 V4 Pro，先后滑过同一段距离", "Slide each mouse across the exact same distance");
                sub = L("先拿【旧鼠标】放在起点，按住空格向右滑到终点后松手", "Start with your old mouse: hold SPACE, slide right, then release");
            }
            else
            {
                headline = L("把旧鼠标和毒蝰 V4 Pro 并排放在鼠标垫上", "Place your old mouse and V4 Pro side by side");
                sub = L("同时插在电脑上 · 按住空格键，两只鼠标一起向右滑过约一掌宽后松手", "Plug both in · Hold SPACE, slide both together ~15 cm, then release");
            }

            using (var f = new Font("Microsoft YaHei UI", 13.0f, FontStyle.Bold))
            using (var br = new SolidBrush(_isRecording ? C_GREEN : C_WHITE))
                DrawCentered(g, headline, f, br, w / 2, 110);
            using (var f = new Font("Microsoft YaHei UI", 9.0f))
            using (var br = new SolidBrush(C_MUTED))
                DrawCentered(g, sub, f, br, w / 2, 138);

            // 两条实时轨道
            double scaleMax = Math.Max(TARGET_DIST, Math.Max(_refDist, _v4Dist) * 1.08);
            string refStatus = _singleHandMode
                ? (_seqPhase == 1 ? L("✓ 已记录", "✓ Saved") : (_isRecording ? L("● 滑动中", "● Moving") : L("待滑动", "Waiting")))
                : (_seenRef ? L("● 已检测到", "● Ready") : L("请晃动一下旧鼠标", "Move to detect"));
            string v4Status = _singleHandMode
                ? (_seqPhase == 1 ? (_isRecording ? L("● 滑动中", "● Moving") : L("待滑动", "Waiting")) : L("下一步", "Next"))
                : (_seenV4 ? L("● 已检测到", "● Ready") : L("请晃动一下 V4 Pro", "Move to detect"));

            DrawTrack(g, 48, 178, w - 96, L("旧鼠标（参考）", "Old Mouse"), refStatus, _refDist / scaleMax, C_AMBER, _seenRef || _singleHandMode);
            DrawTrack(g, 48, 258, w - 96, L("毒蝰 V4 Pro", "Viper V4 Pro"), v4Status, _v4Dist / scaleMax, C_GREEN, _seenV4 || _singleHandMode);

            // 底部实时预览提示
            string foot;
            if (_refDist >= MIN_VALID_DIST && _v4Dist >= MIN_VALID_DIST)
            {
                int previewDpi = ViperTransport.NormalizeDpi((int)Math.Round(_currentDpi * (_refDist / _v4Dist)));
                foot = string.Format(L("实时估算：当前 {0} DPI → 约 {1} DPI", "Live estimate: {0} DPI → ~{1} DPI"), _currentDpi, previewDpi);
            }
            else
            {
                foot = string.Format(L("当前毒蝰 V4 Pro 灵敏度：{0} DPI", "Current Viper V4 Pro DPI: {0}"), _currentDpi);
            }
            using (var f = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold))
            using (var br = new SolidBrush(C_CYAN))
                DrawCentered(g, foot, f, br, w / 2, 342);
        }

        void DrawTrack(Graphics g, int x, int y, int w, string name, string badge, double ratio, Color col, bool ready)
        {
            ratio = Math.Max(0.0, Math.Min(1.0, ratio));
            using (var f = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold))
            using (var br = new SolidBrush(ready ? col : C_MUTED))
                g.DrawString(name, f, br, x, y);
            using (var f = new Font("Microsoft YaHei UI", 8.4f))
            using (var br = new SolidBrush(ready ? col : Color.FromArgb(120, 130, 142)))
            {
                var sz = g.MeasureString(badge, f);
                g.DrawString(badge, f, br, x + w - sz.Width, y + 2);
            }

            int ty = y + 26, th = 28;
            using (var br = new SolidBrush(C_BG))
            using (var p = new Pen(ready ? Color.FromArgb(80, col) : C_BORDER, 1.5f))
                DrawRoundRect(g, new RectangleF(x, ty, w, th), 14, br, p);

            // 刻度短线
            using (var p = new Pen(Color.FromArgb(38, 46, 56), 1f))
                for (int i = 1; i < 10; i++)
                    g.DrawLine(p, x + w * i / 10f, ty + 6, x + w * i / 10f, ty + th - 6);

            // 进度填充
            float fw = (float)((w - 4) * ratio);
            if (fw > 8)
            {
                using (var br = new SolidBrush(Color.FromArgb(190, col)))
                    DrawRoundRect(g, new RectangleF(x + 2, ty + 2, fw, th - 4), 12, br, null);
            }

            // 跟随滑行的小鼠标图标
            float mx = x + 16 + (float)((w - 32) * ratio);
            float my = ty + th / 2f;
            using (var br = new SolidBrush(ready ? C_WHITE : C_MUTED))
            using (var p = new Pen(col, 2f))
            {
                DrawRoundRect(g, new RectangleF(mx - 12, my - 8, 24, 16), 7, br, p);
                g.DrawLine(p, mx + 2, my - 7, mx + 2, my + 7);
            }
        }

        void DrawResultView(Graphics g, int w, int h)
        {
            double pctDiff = (_v4Dist / _refDist - 1.0) * 100.0;
            string diffText;
            if (Math.Abs(pctDiff) < 1.0)
                diffText = L("太准了！两只鼠标的实际手感几乎完全一致", "Spot on! Both mice already match almost identically");
            else if (pctDiff < 0)
                diffText = string.Format(L("毒蝰 V4 Pro 目前比旧鼠标慢了约 {0:F1}%", "Viper V4 Pro is currently ~{0:F1}% slower than your old mouse"), -pctDiff);
            else
                diffText = string.Format(L("毒蝰 V4 Pro 目前比旧鼠标快了约 {0:F1}%", "Viper V4 Pro is currently ~{0:F1}% faster than your old mouse"), pctDiff);

            using (var f = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold))
            using (var br = new SolidBrush(C_WHITE))
                DrawCentered(g, diffText, f, br, w / 2, 112);

            // 超大 DPI 对比框
            using (var br = new SolidBrush(C_BG))
            using (var p = new Pen(C_GREEN, 2f))
                DrawRoundRect(g, new RectangleF(108, 144, w - 216, 108), 16, br, p);

            using (var fLbl = new Font("Microsoft YaHei UI", 9.0f))
            using (var fNum = new Font("Segoe UI", 28f, FontStyle.Bold))
            using (var brM = new SolidBrush(C_MUTED))
            using (var brW = new SolidBrush(C_WHITE))
            using (var brG = new SolidBrush(C_GREEN))
            {
                DrawCentered(g, L("当前 DPI", "Current DPI"), fLbl, brM, w / 2 - 140, 172);
                DrawCentered(g, _currentDpi.ToString(), fNum, brW, w / 2 - 140, 210);

                DrawCentered(g, "→", fNum, brG, w / 2, 206);

                DrawCentered(g, L("建议匹配 DPI", "Matched DPI"), fLbl, brG, w / 2 + 140, 172);
                DrawCentered(g, _recommendedDpi.ToString(), fNum, brG, w / 2 + 140, 210);
            }

            // 两条简洁等比例结果对比条
            double maxD = Math.Max(_refDist, _v4Dist);
            DrawTrack(g, 108, 276, w - 216, L("旧鼠标（100% 基准）", "Old Mouse (100%)"), "100%", _refDist / maxD, C_AMBER, true);
            DrawTrack(g, 108, 326, w - 216, L("毒蝰 V4 Pro（实测）", "Viper V4 Pro"), string.Format("{0:F1}%", _v4Dist / _refDist * 100.0), _v4Dist / maxD, C_GREEN, true);
        }

        static void DrawCentered(Graphics g, string text, Font f, Brush br, float cx, float cy)
        {
            var sz = g.MeasureString(text, f);
            g.DrawString(text, f, br, cx - sz.Width / 2f, cy - sz.Height / 2f);
        }

        static void DrawRoundRect(Graphics g, RectangleF r, float rad, Brush fill, Pen stroke)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                if (fill != null) g.FillPath(fill, path);
                if (stroke != null) g.DrawPath(stroke, path);
            }
        }
    }
}
