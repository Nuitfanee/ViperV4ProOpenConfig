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
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm : Form
    {
        // 与 MainForm.KeysAndTools.cs 共享的语义色别名（统一指向方案 C 主题）
        static readonly Color C_BG      = UiTheme.Bg;
        static readonly Color C_SIDE    = UiTheme.Side;
        static readonly Color C_CARD    = UiTheme.Card;
        static readonly Color C_INPUT   = UiTheme.Input;
        static readonly Color C_ACCENT  = UiTheme.Accent;
        static readonly Color C_ACCENTD = UiTheme.AccentSoft;
        static readonly Color C_TEXT    = UiTheme.Text;
        static readonly Color C_MUTED   = UiTheme.Muted;
        static readonly Color C_WARN    = UiTheme.Warn;
        static readonly Color C_ERR     = UiTheme.Err;

        readonly ViperTransport _transport = new ViperTransport();
        DeviceSnapshot _snap = new DeviceSnapshot();
        readonly bool _previewMode;
        bool _zh = true;
        bool _expertMode = true;
        bool _hasUnsavedChanges = false;
        int _currentTab = 0;
        bool _loadingUi = false;

        // 顶栏 Hero 与底栏控件
        DarkComboBox _cmbDevices;
        Label _lblDeviceTitle, _lblFwBadge, _lblHookBadge, _lblBatBadge, _lblHeroKpi, _lblSafeHint, _lblStatus;
        PictureBox _pbCat;
        ModeSegmentedSwitch _modeSwitch;
        Button _btnRefresh, _btnImport, _btnExport, _btnLang, _btnApply, _btnUndo, _btnRedo, _btnSponsor;
        ToolTip _tips = new ToolTip();
        float _dpiScale = 1.0f;

        // 自定义背景、无边框标题栏与自由缩放状态
        UiPrefs _prefs = new UiPrefs();
        Image _rawWallpaper;
        PageCanvasPanel _contentHost;
        Panel _titleBar, _heroBar, _dockBar, _botBar, _applyWrap;
        WindowCaptionButton _btnWinMin, _btnWinMax, _btnWinClose;
        System.Windows.Forms.Timer _resizeDebounceTimer;

        string L(string zh, string en) { return _zh ? zh : en; }

        // 全局 Undo / Redo 历史栈
        class HistoryItem { public string Desc; public DeviceSnapshot Before; public DeviceSnapshot After; }
        readonly Stack<HistoryItem> _undoStack = new Stack<HistoryItem>();
        readonly Stack<HistoryItem> _redoStack = new Stack<HistoryItem>();

        // 左侧 82px 图标 Dock 与 7 个页面容器（含独立「⚙ 外观」页）
        const int PAGE_COUNT = 7;
        readonly DockNavButton[] _navBtns = new DockNavButton[PAGE_COUNT];
        readonly PageCanvasPanel[] _pages = new PageCanvasPanel[PAGE_COUNT];
        bool _hasNewFirmware = false;

        // Page 0: 性能总览（第一行 USB 回报率 1K/2K/4K/8K；第二行传感器刷新率 1K/2K/4K/8K/16K）
        readonly int[] _rateVals = new[] { 1000, 2000, 4000, 8000, 16000 };
        readonly int[] _scanVals = new[] { 1000, 2000, 4000, 8000, 16000 };
        readonly Button[] _rateBtns = new Button[4];
        readonly Button[] _scanBtns = new Button[5]; // 传感器刷新率：1K / 2K / 4K / 8K / 16K
        int _selectedRate = 8000; // 当前选中的 USB 回报率 (1000/2000/4000/8000)
        int _selectedScanHz = 8000; // 当前选中的传感器刷新率具体数值 (1000/2000/4000/8000/16000)
        string _lastLiveModeShort = "";
        int SelectedUsbHz() { return _selectedRate >= 16000 ? 8000 : (_selectedRate > 0 ? _selectedRate : 1000); }
        bool SelectedWants16K() { return _selectedScanHz == 16000; }
        bool IsWiredSnap() { return _snap != null && _snap.Pid == 0x00E5; }
        bool HasPersistV7Snap() { return _snap != null && _snap.HookActive && _snap.Sensor != null && _snap.Sensor.PersistSupported && ViperTransport.IsPersistV7(_snap.FirmwareVersion); }
        int HwScanHz()
        {
            int hwHz = (_snap != null && _snap.PollingRateHz > 0) ? _snap.PollingRateHz : 1000;
            bool wired = IsWiredSnap();
            int nativeHz = ViperTransport.DefaultScanHzForPolling(hwHz, wired);
            if (_snap == null || _snap.Sensor == null) return nativeHz;
            var s = _snap.Sensor;
            if (s.PersistActive)
            {
                if (s.PersistOc16K && (hwHz >= 8000 || wired || s.PersistFpsOverride == 4)) return 16000;
                if (s.PersistFpsOverride == 3) return 8000;
                if (s.PersistFpsOverride == 2 && !wired && hwHz <= 4000) return 4000;
                return nativeHz;
            }
            if ((hwHz >= 8000 || wired) && s.Valid && (s.Is16KActive || s.Is16KAsyncActive)) return 16000;
            return nativeHz;
        }
        static string FormatScanK(int scanHz)
        {
            return (scanHz >= 1000 ? (scanHz / 1000) + "K" : scanHz + "Hz");
        }
        CheckBox _chkSplitXY, _chkDpiStep1;
        readonly RadioButton[] _dpiRadios = new RadioButton[5];
        readonly NumericUpDown[] _dpiX = new NumericUpDown[5];
        readonly NumericUpDown[] _dpiY = new NumericUpDown[5];
        readonly Panel[] _dpiRows = new Panel[5];
        int _stageCount = 1;
        Button _btnAddStage, _btnDelStage;
        RadioButton _radLodSym, _radLodAsym;
        DarkComboBox _cmbLodPreset;
        SmoothSlider _sldLodLift, _sldLodLand;
        Label _lblLodLiftVal, _lblLodLandVal;
        NumericUpDown _numSleep, _numLowBat;

        // Page 1: 传感器精调 & 实时寄存器核对 & LED & 开发者寄存器
        CardPanel _cardLiveCheck, _cardLed, _cardTel, _cardDbg;
        Button _btnReadLiveRegs, _btnCopyLiveRegs;
        Label _lblLiveRegsCol, _lblPersistRegsCol, _lblAsyncSafetyHint;
        readonly DarkComboBox[] _cmbLeds = new DarkComboBox[3];
        Label _lblSensorMode, _lblSensorRegs, _lblHookNotice, _lblFsPersist, _lbl16kPersist;
        Label _lblDzVal, _lblLandVal;
        Button _btnToggleDev;
        bool _showDevRegs = false;
        readonly QuickPresetCard[] _presetBtns = new QuickPresetCard[4];
        bool _presetBusy = false;
        bool _animateSensorSlidersOnce = false;
        ToggleSwitch _tglFrameSync, _tglOc16k;
        readonly Button[] _fpsBtns = new Button[5];
        Label _lblFpsCompare, _lblFpsHint;
        byte _selectedFpsMode = 0;
        SmoothSlider _sldDeadzone, _sldLanding;
        CheckBox _chkDisableRest, _chkAngleSnap, _chkDownshift;
        Button _btnRestoreSensor;
        NumericUpDown _numDbgBank, _numDbgReg, _numDbgVal;
        CheckBox _chkDbgUnlockWrite;
        Button _btnDbgRead, _btnDbgWrite;
        Label _lblDbgOut;

        // Page 2: 动态灵敏度与角度
        SmoothSlider _sldAngle;
        Label _lblAngleVal;
        Button _btnAngleZero;
        CheckBox _chkDynEn;
        DarkComboBox _cmbDynMode;
        NumericUpDown _numDynThresh;
        CurveCanvas _curveCanvas;
        Button _btnCurveFlat;

        // Page 4: 8K 实测与配对
        CheckBox _chkRawMeasure;
        Button _btnRawReset;
        Label _lblRawStats;
        TimingGraph _timingGraph;
        ListView _lvButtons;
        System.Windows.Forms.Timer _rawUiTimer;
        long _lastQpc = 0;
        readonly double[] _recentIntervalsRing = new double[400];
        int _recentIntervalsHead = 0;
        int _recentIntervalsCount = 0;
        double _peakHz = 0;
        int _totalPackets = 0;

        // Page 5: 固件与更新中心
        Label _lblFwCurBig, _lblFwDongle, _lblFwConnHint, _lblFwCheckResult, _lblFwSha, _lblFwFlashWarn;
        TextBox _txtManifestUrl;
        Button _btnCheckUpdate, _btnOpenOfficial, _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp, _btnReturnPrevStable;
        System.Windows.Forms.Timer _hotplugTimer;
        bool _fpsOverridePendingReboot = false;
        int _fpsOverridePrevActualFps = 0;
        string _lastDevSignature = "";
        DarkComboBox _cmbReleases;
        TextBox _txtChangelog;
        FirmwareManifest _manifest;

        // Raw Input & 无边框拖拽/缩放 Win32 Interop
        const int WM_INPUT = 0x00FF;
        const int WM_DEVICECHANGE = 0x0219;
        const int WM_NCHITTEST = 0x0084;
        const int WM_NCLBUTTONDOWN = 0x00A1;
        const int WM_GETMINMAXINFO = 0x0024;
        const int HTCAPTION = 2;
        const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
        const int DBT_DEVNODES_CHANGED = 0x0007;
        const int DBT_DEVICEARRIVAL = 0x8000;
        const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        const int RID_INPUT = 0x10000003;

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, wParam; }
        [StructLayout(LayoutKind.Sequential)]
        struct POINTAPI { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MINMAXINFO { public POINTAPI ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);
        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public MainForm(bool previewMode, bool startChinese)
        {
            _previewMode = previewMode;
            _zh = startChinese;
            try
            {
                using (var g = CreateGraphics())
                    _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f);
            }
            catch { _dpiScale = 1.0f; }
            AutoScaleMode = AutoScaleMode.None;
            Text = "ViperConfig 4 · Razer Viper V4 Pro";
            try { var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (ic != null) Icon = ic; } catch { }
            _prefs = UiPrefs.Load();
            UiTheme.ApplyAccent(Color.FromArgb(_prefs.AccentRgb), _prefs.BorderTintPct);
            UiTheme.CardOpacity = _prefs.CardAlpha;
            UiTheme.BorderAlpha = _prefs.BorderAlpha;
            UiTheme.ControlAlpha = _prefs.ControlAlpha;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(1);
            Size = new Size(_prefs.WinWidth, _prefs.WinHeight);
            MinimumSize = new Size(960, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UiTheme.Bg;
            ForeColor = UiTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9.0f);
            DoubleBuffered = true;
            KeyPreview = true;
            KeyDown += (s, e) => {
                if (e.Control && e.Shift && e.KeyCode == Keys.R) { EmergencyClearPersistSlot(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Z) { PerformUndo(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.Y) { PerformRedo(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.S && _currentTab <= 3) { ApplyCurrentPage(); e.Handled = true; }
            };

            BuildLayout();
            ApplyLanguage();

            // 按需启停：未勾选 8K 实测/灵敏度配对时彻底停表，保证待机 0.0% CPU
            _rawUiTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _rawUiTimer.Tick += (s, e) => RefreshTimingUi();

            // USB 热插拔防抖定时器（仅在系统发 WM_DEVICECHANGE 时一次性触发）
            _hotplugTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _hotplugTimer.Tick += (s, e) => {
                _hotplugTimer.Stop();
                HandleUsbHotplug();
            };

            // 窗口自由缩放防抖重排（按需触发、结束立即 Stop，待机 0% CPU）
            _resizeDebounceTimer = new System.Windows.Forms.Timer { Interval = 80 };
            _resizeDebounceTimer.Tick += (s, e) => {
                _resizeDebounceTimer.Stop();
                RebuildWallpaperCache();
                DoResponsiveRelayout();
            };
            Resize += (s, e) => {
                if (WindowState == FormWindowState.Minimized) return;
                bool isMax = (WindowState == FormWindowState.Maximized);
                Padding = isMax ? Padding.Empty : new Padding(1);
                if (_btnWinMax != null) { _btnWinMax.IsMaximized = isMax; _btnWinMax.Invalidate(); }
                DoResponsiveRelayout();
                Invalidate();
                if (_rawWallpaper != null && _resizeDebounceTimer != null)
                {
                    _resizeDebounceTimer.Stop();
                    _resizeDebounceTimer.Start();
                }
            };

            Shown += (s, e) => {
                UiTheme.ApplyDarkWindowFrame(this);
                LoadWallpaperFromPrefs();
                RefreshAdaptiveAccentAndApply(false);
                SyncWindowsEppUi();
                DoResponsiveRelayout();
                if (_previewMode) LoadPreviewData();
                else RefreshDevices(true);
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.ApplyDarkWindowFrame(this);
        }

        void BuildLayout()
        {
            // === 1. 主内容区 (Fill，支持自定义壁纸双缓冲透绘) ===
            _contentHost = new PageCanvasPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, Padding = new Padding(20, 16, 20, 12), IsWallpaperRoot = true };
            var contentHost = _contentHost;
            for (int i = 0; i < PAGE_COUNT; i++)
            {
                _pages[i] = new PageCanvasPanel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg, AutoScroll = true, Visible = (i == 0) };
                contentHost.Controls.Add(_pages[i]);
            }

            // === 2. 顶部沉浸式硬件 Hero 横幅 (Top, 84px，无卡通鼠标图，纯精致硬件遥测) ===
            var heroBar = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = UiTheme.HeroMid };
            _heroBar = heroBar;
            heroBar.Paint += (s, e) => {
                var r = heroBar.ClientRectangle;
                if (r.Width > 0 && r.Height > 0)
                {
                    using (var lg = new LinearGradientBrush(r, UiTheme.HeroStart, UiTheme.HeroEnd, 0f))
                        e.Graphics.FillRectangle(lg, r);
                }
                using (var p = new Pen(UiTheme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, heroBar.Height - 1, heroBar.Width, heroBar.Height - 1);
            };

            _lblDeviceTitle = new Label
            {
                Text = "Razer Viper V4 Pro",
                Font = new Font("Segoe UI", 11.2f, FontStyle.Bold),
                ForeColor = UiTheme.Text,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(16, 12)
            };

            _cmbDevices = new DarkComboBox { Location = new Point(190, 13), Width = 232, DropDownWidth = 340 };
            _cmbDevices.SelectedIndexChanged += (s, e) => {
                if (_cmbDevices.SelectedItem != null)
                {
                    var de = _cmbDevices.SelectedItem as DeviceEntry;
                    string tip = (de != null && !string.IsNullOrEmpty(de.InstanceId))
                        ? (de.DisplayName + " · " + de.InstanceId)
                        : _cmbDevices.SelectedItem.ToString();
                    _tips.SetToolTip(_cmbDevices, tip);
                }
                RelayoutHeroBar();
                if (!_loadingUi && !_previewMode) ConnectSelectedDevice();
            };

            // 顶部固件、电量与 HOOK 徽章（统一由 SizeBadge 精确测宽并由 RelayoutHeroBar 排布，绝不截断/遗漏）
            _lblFwBadge   = MakeBadge("固件 -",  new Point(430, 14), UiTheme.Card2, UiTheme.Text);
            _lblBatBadge  = MakeBadge("电量 -",  new Point(512, 14), UiTheme.Card2, UiTheme.Accent);
            _lblHookBadge = MakeBadge("HOOK -",  new Point(16, 48),  UiTheme.Card2, UiTheme.Muted);
            _lblHeroKpi = new Label
            {
                Location = new Point(160, 50),
                Size = new Size(496, 22),
                BackColor = Color.Transparent,
                ForeColor = UiTheme.Muted,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Text = "DPI - · 回报率 - · 传感器 - · LOD -"
            };

            // 右侧工具按钮直接放在 heroBar 上并由 RelayoutHeroBar 动态定位（避免 Dock=Right 面板遮挡第 2 行 KPI）
            _modeSwitch = new ModeSegmentedSwitch
            {
                Location = new Point(620, 12),
                Size = new Size(148, 28),
                ExpertMode = _expertMode
            };
            _modeSwitch.ModeChanged += (s, e) => {
                _expertMode = _modeSwitch.ExpertMode;
                ApplyExpertModeVisibility();
                SetStatus(_expertMode
                    ? L("已切换至「极客专家」模式：显示全部传感器 FPS、帧同步与寄存器选项。", "Switched to Expert Mode: all advanced sensor controls visible.")
                    : L("已切换至「新手简洁」模式：自动隐藏高阶底层项，聚焦核心调校。", "Switched to Simple Mode: streamlined for quick setup."), UiTheme.Accent);
            };

            _btnRefresh = MakeMiniBtn("刷新", new Point(774, 12), 46); _btnRefresh.Height = 28;
            _btnImport  = MakeMiniBtn("导入", new Point(824, 12), 46); _btnImport.Height = 28;
            _btnExport  = MakeMiniBtn("导出", new Point(874, 12), 46); _btnExport.Height = 28;
            _btnLang    = MakeMiniBtn("EN",   new Point(924, 12), 36); _btnLang.Height = 28;
            _btnRefresh.Click += (s, e) => { if (_previewMode) LoadPreviewData(); else RefreshDevices(false); };
            _btnImport.Click  += (s, e) => ImportProfile();
            _btnExport.Click  += (s, e) => ExportProfile();
            _btnLang.Click    += (s, e) => { _zh = !_zh; RebuildAllPagesForLanguage(); };

            _lblSafeHint = new Label
            {
                Location = new Point(620, 51),
                Size = new Size(340, 22),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = UiTheme.Dim,
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.3f),
                Text = L("零驻留极速架构 · 滚轮防误触 · 写入读回校验", "Zero-resident · Wheel-guard · Readback verified")
            };

            // 右上角保留粉色小猫头品牌头像（嵌入资源 ViperConfig4.app_icon.png）
            Image catAvatar = null;
            try
            {
                using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ViperConfig4.app_icon.png"))
                    if (s != null) catAvatar = Image.FromStream(s);
            }
            catch { }
            _pbCat = null;
            if (catAvatar != null)
            {
                _pbCat = new PictureBox
                {
                    Image = catAvatar,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    Location = new Point(972, 16),
                    Size = new Size(50, 50),
                    BackColor = Color.Transparent,
                    Cursor = Cursors.Hand
                };
                _pbCat.Click += (s, e) => ShowSponsorDialog();
                _tips.SetToolTip(_pbCat, L("ViperConfig 4 · 点击查看开源说明与支持作者", "ViperConfig 4 · About & Support"));
                heroBar.Controls.Add(_pbCat);
            }

            heroBar.Controls.AddRange(new Control[] {
                _lblDeviceTitle, _cmbDevices, _lblFwBadge, _lblBatBadge,
                _lblHookBadge, _lblHeroKpi,
                _modeSwitch, _btnRefresh, _btnImport, _btnExport, _btnLang, _lblSafeHint
            });

            // === 3. 底部现代状态栏 (Bottom, 52px) ===
            var botBar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = UiTheme.Side };
            _botBar = botBar;
            botBar.Paint += (s, e) => {
                using (var p = new Pen(UiTheme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, 0, botBar.Width, 0);
            };
            var applyWrap = new Panel { Dock = DockStyle.Right, Width = 382, BackColor = Color.Transparent };
            _applyWrap = applyWrap;
            _btnUndo = MakeMiniBtn("↩ 撤销", new Point(6, 9), 84);
            _btnUndo.Height = 34; _btnUndo.Enabled = false;
            _btnUndo.Click += (s, e) => PerformUndo();

            _btnRedo = MakeMiniBtn("↪ 重做", new Point(96, 9), 84);
            _btnRedo.Height = 34; _btnRedo.Enabled = false;
            _btnRedo.Click += (s, e) => PerformRedo();

            _btnApply = new Button
            {
                Text = "应用当前页修改",
                Location = new Point(188, 9),
                Size = new Size(176, 34),
                BackColor = UiTheme.Accent,
                ForeColor = Color.FromArgb(6, 18, 22),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnApply.FlatAppearance.BorderSize = 0;
            _btnApply.Click += (s, e) => ApplyCurrentPage();
            applyWrap.Controls.AddRange(new Control[] { _btnUndo, _btnRedo, _btnApply });

            _lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 0, 10, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 8.9f)
            };
            botBar.Controls.Add(_lblStatus);
            botBar.Controls.Add(applyWrap);

            // === 4. 右侧主容器（包含 Hero + 内容区 + 底栏） ===
            var mainArea = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Bg };
            mainArea.Controls.Add(contentHost);
            mainArea.Controls.Add(botBar);
            mainArea.Controls.Add(heroBar);

            // === 5. 左侧 82px 图标 Dock 栏（含独立「⚙ 外观」齿轮页 + 大号醒目「♡ 赞助」栏目） ===
            var dockBar = new Panel { Dock = DockStyle.Left, Width = 82, BackColor = UiTheme.Side };
            _dockBar = dockBar;
            dockBar.Paint += (s, e) => {
                using (var p = new Pen(UiTheme.Border, 1f))
                    e.Graphics.DrawLine(p, dockBar.Width - 1, 0, dockBar.Width - 1, dockBar.Height);
            };

            // 顶部 V4 主题渐变品牌徽标
            var brandBadge = new Panel { Location = new Point(19, 14), Size = new Size(44, 44), BackColor = UiTheme.Side };
            brandBadge.Paint += (s, e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new Rectangle(0, 0, 43, 43);
                using (var gp = UiTheme.RoundRect(r, 12))
                using (var lg = new LinearGradientBrush(r, UiTheme.Accent, UiTheme.Cyan, 135f))
                    g.FillPath(lg, gp);
                using (var f = new Font("Segoe UI", 13.5f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "V4", f, r, Color.FromArgb(6, 18, 22), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            dockBar.Controls.Add(brandBadge);

            string[] glyphs = { "⚡", "◎", "∿", "⌘", "▤", "⇪", "⚙" };
            for (int i = 0; i < PAGE_COUNT; i++)
            {
                int idx = i;
                var nb = new DockNavButton
                {
                    Location = new Point(11, 70 + i * 52),
                    Size = new Size(60, 46),
                    GlyphText = glyphs[i]
                };
                nb.Click += (s, e) => SwitchTab(idx);
                _navBtns[i] = nb;
                dockBar.Controls.Add(nb);
            }

            // 底部大号赞助栏目 + 错误日志入口
            var dockBot = new Panel { Dock = DockStyle.Bottom, Height = 104, BackColor = Color.Transparent };
            _btnSponsor = new Button
            {
                Location = new Point(8, 4),
                Size = new Size(66, 56),
                FlatStyle = FlatStyle.Flat,
                BackColor = UiTheme.PinkSoft,
                ForeColor = UiTheme.Pink,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Text = L("♡\n赞助", "♡\nSupport")
            };
            _btnSponsor.FlatAppearance.BorderColor = UiTheme.Pink;
            _btnSponsor.FlatAppearance.BorderSize = 1;
            _btnSponsor.Click += (s, e) => ShowSponsorDialog();

            _btnBugReport = new Button
            {
                Location = new Point(8, 66),
                Size = new Size(66, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = UiTheme.Card2,
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 7.8f),
                Cursor = Cursors.Hand,
                Text = L("日志", "Logs")
            };
            _btnBugReport.FlatAppearance.BorderColor = UiTheme.Border;
            _btnBugReport.FlatAppearance.BorderSize = 1;
            _btnBugReport.Click += (s, e) => ErrorReporter.ShowReportDialog(this, _zh, null, null);
            dockBot.Controls.AddRange(new Control[] { _btnSponsor, _btnBugReport });
            dockBar.Controls.Add(dockBot);

            // === 6. 全宽自绘暗黑标题栏 (Top, 32px，彻底取代 Windows 原生白框) ===
            _titleBar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = UiTheme.Side };
            _titleBar.Paint += (s, e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var br = new SolidBrush(UiTheme.Accent))
                    g.FillEllipse(br, 14, 12, 8, 8);
                using (var f = new Font("Segoe UI", 8.8f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "ViperConfig 4", f, new Rectangle(28, 0, 110, 32), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var fs = new Font("Segoe UI", 8.1f))
                    TextRenderer.DrawText(g, "·  Razer Viper V4 Pro  " + ErrorReporter.APP_VERSION, fs, new Rectangle(124, 0, 260, 32), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                using (var p = new Pen(UiTheme.Border, 1f))
                    g.DrawLine(p, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
            };
            _titleBar.MouseDown += (s, e) => {
                if (e.Button == MouseButtons.Left && e.Clicks == 1)
                {
                    ReleaseCapture();
                    SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                }
            };
            _titleBar.DoubleClick += (s, e) => ToggleMaximizeWindow();

            var winBtnHost = new Panel { Dock = DockStyle.Right, Width = 132, BackColor = Color.Transparent };
            _btnWinMin = new WindowCaptionButton { ButtonKind = 0, Location = new Point(0, 0), Size = new Size(44, 31) };
            _btnWinMax = new WindowCaptionButton { ButtonKind = 1, Location = new Point(44, 0), Size = new Size(44, 31) };
            _btnWinClose = new WindowCaptionButton { ButtonKind = 2, Location = new Point(88, 0), Size = new Size(44, 31) };
            _btnWinMin.Click += (s, e) => WindowState = FormWindowState.Minimized;
            _btnWinMax.Click += (s, e) => ToggleMaximizeWindow();
            _btnWinClose.Click += (s, e) => Close();
            winBtnHost.Controls.AddRange(new Control[] { _btnWinMin, _btnWinMax, _btnWinClose });
            _titleBar.Controls.Add(winBtnHost);

            // 装配到主窗体：Fill 先加，Left 次之，全宽 Top 标题栏最后加
            Controls.Add(mainArea);
            Controls.Add(dockBar);
            Controls.Add(_titleBar);

            BuildPagePerformance(_pages[0]);
            BuildPageSensor(_pages[1]);
            BuildPageDynamic(_pages[2]);
            BuildPageKeysAndMacros(_pages[3]);
            BuildPageLab(_pages[4]);
            BuildPageFirmware(_pages[5]);
            BuildPageAppearance(_pages[6]);
            InitKeysAndMacrosLifecycle();
            ApplyExpertModeVisibility();
            SwitchTab(0);
        }

        void UpdateHeroKpi()
        {
            if (_lblHeroKpi == null) return;
            int activeIdx = 0;
            for (int i = 0; i < _stageCount && i < 5; i++)
                if (_dpiRadios[i] != null && _dpiRadios[i].Checked) { activeIdx = i; break; }
            int curDpi = (_dpiX[activeIdx] != null) ? (int)_dpiX[activeIdx].Value : 1600;
            int hwRate = _snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000;
            int hwScan = HwScanHz();
            int selUsb = SelectedUsbHz();
            int selScan = _selectedScanHz;
            string tierNameHw = string.Format(L("{0} Hz + {1} 刷新率", "{0} Hz + {1} Refresh"), hwRate, FormatScanK(hwScan));
            string tierNameSel = string.Format(L("{0} Hz + {1} 刷新率", "{0} Hz + {1} Refresh"), selUsb, FormatScanK(selScan));
            bool pairDirty = (selUsb != hwRate || selScan != hwScan);
            string rateTxt = pairDirty
                ? string.Format(L("{0} → {1}(未应用)", "{0} -> {1}*"), tierNameHw, tierNameSel)
                : tierNameHw;
            bool fsOnNow = (_snap.Sensor != null && _snap.Sensor.Valid) ? _snap.Sensor.FrameSyncEnabled : true;
            string fpsTxt;
            if (_snap.Sensor != null && _snap.Sensor.Valid)
            {
                fpsTxt = fsOnNow ? L("帧同步开", "Sync ON") : L("异步", "Async");
            }
            else
            {
                fpsTxt = hwRate + " Hz";
            }
            int lift = _sldLodLift != null ? _sldLodLift.Value : _snap.LodLift;
            int land = _sldLodLand != null ? _sldLodLand.Value : _snap.LodLand;
            string lodTxt = (_radLodAsym != null && _radLodAsym.Checked) ? string.Format("{0}/{1}", lift, land) : L("对称", "Sym");

            string kpiText = string.Format(
                L("DPI: {0} · 回报率: {1} · 传感器: {2} · LOD: {3} · 固件 v{4}",
                  "DPI: {0} · Poll: {1} · Sensor: {2} · LOD: {3} · FW v{4}"),
                curDpi, rateTxt, fpsTxt, lodTxt, string.IsNullOrEmpty(_snap.FirmwareVersion) ? "-" : _snap.FirmwareVersion);
            _lblHeroKpi.Text = kpiText;
            _tips.SetToolTip(_lblHeroKpi, kpiText);
            RelayoutHeroBar();
        }

        static string DescribeDeadzone(int v, bool zh)
        {
            if (v == 0) return zh ? "0 · 零门槛（极致灵敏 · 推荐）" : "0 · OFF (Instant · Best)";
            if (v < 20) return string.Format(zh ? "{0} · 极敏微调" : "{0} · Ultra-Sensitive", v);
            if (v < 32) return string.Format(zh ? "{0} · 轻度稳手" : "{0} · Light Steady", v);
            if (v == 32) return zh ? "32 · V3P 默认基准" : "32 · V3P Stock Baseline";
            if (v < 40) return string.Format(zh ? "{0} · 略偏稳重" : "{0} · Slightly Firm", v);
            if (v == 40) return zh ? "40 · V4P 原厂默认" : "40 · V4P Stock Default";
            if (v >= 60) return string.Format(zh ? "{0} · 最大抑制" : "{0} · Max Filter", v);
            return string.Format(zh ? "{0} · 重度死区" : "{0} · Heavy Filter", v);
        }

        static string DescribeLanding(int v, bool zh)
        {
            if (v == 0) return zh ? "0 · 零平滑极限（完全关闭）" : "0 · Zero Smooth (OFF)";
            if (v == 2) return zh ? "2 · V3P 默认等效（极脆 · 推荐）" : "2 · V3P Equivalent (Crisp · Best)";
            if (v <= 3) return string.Format(zh ? "{0} · 极脆低阻尼（推荐）" : "{0} · Crisp Low-Damp (Best)", v);
            if (v <= 7) return string.Format(zh ? "{0} · 轻度平滑" : "{0} · Light Smooth", v);
            if (v <= 15) return string.Format(zh ? "{0} · 适中柔滑" : "{0} · Medium Smooth", v);
            if (v < 32) return string.Format(zh ? "{0} · 较强阻尼" : "{0} · Soft / Strong", v);
            return zh ? "32 · V4P 原厂默认（重阻尼）" : "32 · V4P Stock (Heavy)";
        }

        static void LandingSliderToRegs(int v, out byte landA, out byte landB)
        {
            if (v <= 0) { landA = 0x00; landB = 0x00; return; }
            if (v >= 32) { landA = 0x02; landB = 0x20; return; }
            landB = (byte)v;
            landA = (byte)(v <= 16 ? v : 16);
        }

        static int RegsToLandingSlider(byte landA, byte landB)
        {
            if (landA == 0x02 && landB == 0x20) return 32;
            return Math.Max(0, Math.Min(32, (int)landB));
        }

        void CheckFirmwareUpdates(bool silent)
        {
            try
            {
                _manifest = FirmwareManager.LoadManifest(_txtManifestUrl != null ? _txtManifestUrl.Text : "");
                _cmbReleases.Items.Clear();
                foreach (var r in _manifest.Releases) _cmbReleases.Items.Add(r);
                if (_cmbReleases.Items.Count > 0) _cmbReleases.SelectedIndex = 0;

                string curVer = _snap.Connected ? _snap.FirmwareVersion : "";
                FirmwareRelease latest = _manifest.Releases.Count > 0 ? _manifest.Releases[0] : null;
                _hasNewFirmware = (latest != null && !string.IsNullOrEmpty(curVer) && FirmwareManager.CompareVersion(latest.Version, curVer) > 0);

                if (latest == null)
                {
                    _lblFwCheckResult.ForeColor = UiTheme.Warn;
                    _lblFwCheckResult.Text = L("未在当前更新源中找到固件条目（请检查 patched\\firmware_manifest.json）。", "No firmware manifest found in patched\\ (generate via PatchBuilderV7.exe first).");
                }
                else if (_hasNewFirmware)
                {
                    _lblFwCheckResult.ForeColor = UiTheme.Accent;
                    _lblFwCheckResult.Text = string.Format(L("发现新固件 {0}（当前鼠标 {1}）！请查看下方更新内容决定是否更新。", "New firmware {0} available (current: {1}). Review changelog below."), latest.Version, curVer);
                    if (!silent)
                        SetStatus(string.Format(L("发现可用固件更新 {0}，请在「固件」页查看详情。", "Firmware update {0} available. Open Firmware tab to review."), latest.Version), UiTheme.Accent);
                }
                else if (!string.IsNullOrEmpty(curVer))
                {
                    _lblFwCheckResult.ForeColor = UiTheme.Accent;
                    _lblFwCheckResult.Text = string.Format(L("✓ 当前已是最新版本（鼠标 {0}，通道最新 {1}，官方基准 {2}）", "✓ Up to date (Mouse: {0}, Latest: {1}, Stock: {2})"), curVer, latest.Version, _manifest.OfficialStockVersion);
                    if (!silent) SetStatus(L("固件检查完成：当前已是最新版本 ", "Firmware up to date: ") + curVer, UiTheme.Accent);
                }
                else
                {
                    _lblFwCheckResult.ForeColor = UiTheme.Muted;
                    _lblFwCheckResult.Text = string.Format(L("已载入更新清单（共 {0} 个版本，最新 {1} · {2}）", "Loaded manifest ({0} release(s), latest {1})"), _manifest.Releases.Count, latest.Version, _manifest.SourceDesc);
                }
                ShowSelectedReleaseDetails();
                UpdateReturnPreviousStableButton();
                ApplyLanguage();
            }
            catch (Exception ex)
            {
                _lblFwCheckResult.ForeColor = UiTheme.Err;
                _lblFwCheckResult.Text = "检查更新失败：" + ex.Message;
            }
        }

        void ShowSelectedReleaseDetails()
        {
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            if (rel == null) { _txtChangelog.Text = ""; _lblFwSha.Text = ""; return; }
            var sb = new StringBuilder();
            sb.AppendLine(string.Format("版本：{0}   发布日期：{1}", rel.Title, rel.Date));
            sb.AppendLine(string.Format("安装包：{0}", rel.FileName));
            sb.AppendLine("------------------------------------------------------------");
            sb.AppendLine("本次更新内容：");
            for (int i = 0; i < rel.Notes.Count; i++) sb.AppendLine("  " + (i + 1) + ". " + rel.Notes[i]);
            if (_manifest != null && _manifest.Rollback != null)
            {
                sb.AppendLine();
                sb.AppendLine(string.Format("撤销保障：随时可点击「撤销更新」通过 {0} 无损回滚至原厂 {1}。",
                    _manifest.Rollback.FileName, _manifest.Rollback.Version));
            }
            _txtChangelog.Text = sb.ToString();

            if (!rel.FileExists) { _lblFwSha.ForeColor = UiTheme.Warn; _lblFwSha.Text = "⚠ 本地未找到安装包"; }
            else if (rel.Sha256Valid) { _lblFwSha.ForeColor = UiTheme.Accent; _lblFwSha.Text = "✓ SHA-256 校验通过"; }
            else { _lblFwSha.ForeColor = UiTheme.Err; _lblFwSha.Text = "✗ SHA-256 不匹配"; }
        }

        void RunSelectedFirmwareUpdate()
        {
            if (_previewMode) { SetStatus("离线预览模式下不执行刷写。", UiTheme.Warn); return; }
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            if (rel == null) return;
            if (_snap.Connected && _snap.Pid == 0x00E6)
            {
                if (MessageBox.Show("当前检测到的是无线接收器 (00E6)。刷写鼠标固件 (Suit2) 需要先用 USB 数据线直连鼠标 (00E5)。\n\n确认你已插上 USB 线后再继续启动更新器吗？",
                    "请先切换 USB 有线连接", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string cur = _snap.Connected ? _snap.FirmwareVersion : "未知";
            if (_snap.Connected && FirmwareManager.CompareVersion(rel.Version, cur) <= 0)
            {
                if (MessageBox.Show(string.Format("当前鼠标固件已是 {0}，不低于所选版本 {1}。\n（雷蛇更新器仅允许刷入高于当前版本的固件；如需降级请先点「撤销更新」回滚原厂 1.04.01，再升级目标版本。）\n\n仍要启动更新器吗？", cur, rel.Version),
                    "版本提示", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            }
            string notes = string.Join("\n• ", rel.Notes);
            if (MessageBox.Show(string.Format("确认更新至 {0}？\n\n更新内容：\n• {1}\n\n刷写期间请保持 USB 有线连接切勿拔线，完成后点右上角「刷新」即可查看新版本。", rel.Title, notes),
                "确认固件更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string err;
            if (FirmwareManager.LaunchUpdaterElevated(rel, out err))
                SetStatus("✓ 已校验 SHA-256 并启动固件更新器 " + rel.Version + "，请在向导完成后点击「刷新」。", UiTheme.Accent);
            else
                SetStatus("✗ " + err, UiTheme.Err);
        }

        void RunRollbackToStock()
        {
            if (_previewMode) { SetStatus(L("离线预览模式下不执行回滚。", "Rollback is disabled in preview mode."), UiTheme.Warn); return; }
            if (_manifest == null || _manifest.Rollback == null)
            {
                SetStatus(L("未找到原厂回滚包配置（firmware_manifest.json）。", "Stock rollback entry not found in firmware_manifest.json."), UiTheme.Err);
                return;
            }
            var rb = _manifest.Rollback;
            if (_snap.Connected && _snap.Pid == 0x00E6)
            {
                if (MessageBox.Show(L(
                        "当前为无线连接 (00E6)。撤销更新/回滚原厂固件请先插上 USB 数据线直连鼠标 (00E5)。\n\n确认已插好 USB 线并继续吗？",
                        "Wireless dongle (00E6) detected. Connect the mouse via USB cable (00E5) before rolling back.\n\nContinue anyway?"),
                    L("请先切换 USB 有线连接", "Switch to USB Wired Connection"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string notes = string.Join("\n• ", rb.Notes);
            if (MessageBox.Show(string.Format(L(
                    "确认「撤销更新」并将鼠标无损回滚至原厂固件 v{0}？\n\n" +
                    "说明：\n• {1}\n\n" +
                    "【板载设置保留与清理说明】\n" +
                    "• 若当前补丁固件在线，启动回滚前会自动清空补丁的板载 8 字节高级设置槽（死区 / 落地平滑 / 帧同步 / 16K / 独立 FPS），防止残留影响后续重刷；\n" +
                    "• DPI 档位、USB 回报率、LOD 高度、角度、按键映射等雷蛇原厂板载设置将会保留，不会被重置为出厂默认值；\n" +
                    "• 回滚完成后建议拔线并将鼠标底部开关拨至 OFF 断电 5 秒以上重启。",
                    "Confirm rollback to stock Razer firmware v{0}?\n\n" +
                    "Notes:\n• {1}\n\n" +
                    "[Onboard Settings Notice]\n" +
                    "• If patched firmware is online, the 8-byte custom advanced slot (deadzone / landing / Frame Sync / 16K / Sensor FPS) will be cleared before launching the rollback updater.\n" +
                    "• Stock Razer onboard settings (DPI stages, polling rate, LOD, rotation angle, button bindings) are PRESERVED and will not be factory-reset.\n" +
                    "• After flashing, unplug USB and power-cycle the bottom switch (OFF for 5+ seconds)."),
                    rb.Version, notes),
                L("确认撤销更新（回滚原厂）", "Confirm Stock Rollback"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            // Bug ①：回滚原厂前，若补丁固件在线，先清空板载 8 字节持久化槽；失败时弹框让用户决定是否继续
            // TODO: 后续按需补充「写回雷蛇出厂值」（重置 DPI / 回报率 / LOD / 角度 / 动态灵敏度）选项，本轮保留原厂项不自动覆盖。
            bool patchOnline = _snap != null && _snap.Connected && (_snap.HookActive || (_snap.Sensor != null && _snap.Sensor.PersistSupported));
            if (patchOnline)
            {
                bool cleared = false;
                try { cleared = _transport.ClearPersistentSensor(); }
                catch (Exception ex) { ErrorReporter.LogError("Rollback ClearPersistentSensor", ex); }

                if (cleared)
                {
                    ErrorReporter.Log("INFO", "Rollback pre-clear persistent sensor slot: OK");
                    SetStatus(L("✓ 回滚前已清空板载高级设置槽，正在启动原厂回滚更新器...", "✓ Cleared onboard advanced slot; launching stock rollback updater..."), UiTheme.Accent);
                }
                else
                {
                    ErrorReporter.Log("WARN", "Rollback pre-clear persistent sensor slot: FAIL");
                    var cont = MessageBox.Show(L(
                            "清空板载 8 字节高级设置槽失败（可能鼠标处于休眠、未接有线或通道通信异常）。\n\n" +
                            "直接刷回原厂固件后，原厂不会读取该自定义槽，但如果以后再次刷回补丁固件，旧的死区/16K/帧率覆盖设置可能会残留生效。\n\n" +
                            "是否仍要继续启动原厂回滚更新器？（选「否」可先检查连接或点击「清空板载高级设置」重试）",
                            "Failed to clear the 8-byte custom persistent slot before rollback (mouse may be sleeping or disconnected).\n\n" +
                            "Stock firmware ignores this slot, but old deadzone/16K/FPS settings may re-activate if you flash patched firmware again later.\n\n" +
                            "Continue launching the stock rollback updater anyway?"),
                        L("清空板载高级设置失败", "Failed to Clear Onboard Advanced Slot"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (cont != DialogResult.Yes)
                    {
                        SetStatus(L("已取消回滚：请检查鼠标有线连接后重试清空板载高级设置。", "Rollback cancelled: check connection and retry clearing advanced settings."), UiTheme.Warn);
                        return;
                    }
                }
            }

            string err;
            if (FirmwareManager.LaunchUpdaterElevated(rb, out err))
                SetStatus(L("✓ 已校验 SHA-256 并启动原厂回滚更新器，刷完建议断电 5 秒以上重启后再点「刷新」。", "✓ SHA-256 verified and stock rollback updater launched. Power-cycle OFF 5+ seconds after flashing."), UiTheme.Warn);
            else
                SetStatus("✗ " + err, UiTheme.Err);
        }

        void UpdateReturnPreviousStableButton()
        {
            if (_btnReturnPrevStable == null) return;
            var prev = FirmwareManager.FindPreviousStableRelease(_manifest);
            bool show = (prev != null && prev.FileExists && prev.Sha256Valid);
            if (show)
            {
                _btnReturnPrevStable.Text = string.Format(
                    L("↩ 一键回到上一正式版 v{0}（自动清槽 → 回滚 1.04.01 → 确认后刷入 v{0}）",
                      "↩ One-Click Return to Previous Stable v{0} (Clear -> Rollback 1.04.01 -> Flash v{0})"),
                    prev.Version);
            }
            if (_btnReturnPrevStable.Visible != show)
            {
                _btnReturnPrevStable.Visible = show;
                DoResponsiveRelayout();
            }
        }

        void RunReturnToPreviousStable()
        {
            if (_previewMode) { SetStatus(L("离线预览模式下不执行刷写。", "Disabled in preview mode."), UiTheme.Warn); return; }
            if (_presetBusy) return;
            CheckFirmwareUpdates(true);
            RefreshDevices(true);

            var plan = FirmwareManager.PlanReturnToPreviousStable(
                _snap != null ? _snap.FirmwareVersion : "",
                _snap != null && _snap.Connected,
                _snap != null ? _snap.Pid : (ushort)0,
                _manifest, _zh);

            if (plan.Action == ReturnToPreviousAction.Unavailable || plan.Action == ReturnToPreviousAction.Blocked)
            {
                SetStatus("✗ " + plan.Message, UiTheme.Err);
                MessageBox.Show(this, plan.Message, L("无法回到上一正式版", "Cannot Return to Previous Stable"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (plan.Action == ReturnToPreviousAction.AlreadyTarget)
            {
                SetStatus("✓ " + plan.Message, UiTheme.Accent);
                MessageBox.Show(this, plan.Message, L("已是目标版本", "Already on Target Version"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string targetVer = plan.TargetStable.Version;
            if (MessageBox.Show(this,
                plan.Message + L("\r\n\r\n每一步失败都会停在安全状态，且支持断点续接。请确认已用 USB 有线直连（00E5）并退出雷云，是否继续？",
                                 "\r\n\r\nEach step stops safely on failure and is resumable. Ensure USB cable (00E5) is connected. Continue?"),
                string.Format(L("回到上一正式版 v{0}", "Return to Stable v{0}"), targetVer),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            _presetBusy = true;
            try
            {
                bool needClear = (plan.Action == ReturnToPreviousAction.FullThreeStep || plan.Action == ReturnToPreviousAction.DirectUpgradeTarget)
                                 && _snap != null && _snap.Connected && (_snap.HookActive || (_snap.Sensor != null && _snap.Sensor.PersistSupported));
                if (needClear)
                {
                    bool cleared = false;
                    try { cleared = _transport.ClearPersistentSensor(); } catch { }
                    if (!cleared && MessageBox.Show(this,
                        L("清空板载 8B 持久槽失败。选「否」安全中止检查连接；选「是」跳过清槽继续回滚。", "Failed clearing 8B slot. Choose No to stop safely, or Yes to continue."),
                        L("清空持久槽失败", "Clear Slot Failed"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                }

                if (plan.Action == ReturnToPreviousAction.FullThreeStep)
                {
                    _transport.Close();
                    string rbErr;
                    if (!FirmwareManager.LaunchUpdaterElevated(plan.RollbackToStock, out rbErr))
                    {
                        SetStatus("✗ " + rbErr, UiTheme.Err);
                        MessageBox.Show(this, rbErr, L("启动回滚包失败", "Rollback Launch Failed"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    while (true)
                    {
                        if (MessageBox.Show(this, L(
                                "【步骤 2/3】请在弹出的原厂回滚更新器中完成刷写并关闭窗口，然后：\r\n" +
                                "1. 拔掉 USB 线 → 底部开关 OFF 断电 ≥5 秒 → 拨回 ON 并插稳 USB 线（00E5）；\r\n" +
                                "2. 点击「确定」自动核实读到原厂 v1.04.01 后继续刷入目标正式版。",
                                "[Step 2/3] Finish stock rollback, unplug USB & power-cycle OFF 5+s, reconnect USB (00E5), then click OK to verify v1.04.01."),
                            L("等待原厂回滚完成", "Waiting for Stock Rollback"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                        { RefreshDevices(true); return; }

                        bool verified = false;
                        string seenVer = "-"; ushort seenPid = 0;
                        for (int attempt = 0; attempt < 10; attempt++)
                        {
                            var devs = ViperTransport.Discover();
                            DeviceEntry wired = null;
                            for (int di = 0; di < devs.Count; di++) if (devs[di].Pid == 0x00E5) { wired = devs[di]; break; }
                            if (wired != null && _transport.Open(wired))
                            {
                                var sn = _transport.ReadFullSnapshot();
                                if (sn != null && sn.Connected)
                                {
                                    seenPid = sn.Pid; seenVer = sn.FirmwareVersion;
                                    if (FirmwareManager.CompareVersion(sn.FirmwareVersion, "1.04.01") == 0) { verified = true; break; }
                                }
                            }
                            System.Threading.Thread.Sleep(500);
                            Application.DoEvents();
                        }
                        if (verified) break;
                        if (MessageBox.Show(this,
                            string.Format(L("尚未检测到有线原厂 v1.04.01（当前 PID=0x{0:X4}, FW={1}）。请确认已断电重插 USB 线后点「重试」，或「取消」安全中止。",
                                            "v1.04.01 (00E5) not confirmed yet (PID=0x{0:X4}, FW={1}). Click Retry or Cancel."), seenPid, seenVer),
                            L("核实原厂 v1.04.01", "Verify v1.04.01"), MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry)
                        { RefreshDevices(true); return; }
                    }
                }

                _transport.Close();
                string stErr;
                if (!FirmwareManager.LaunchUpdaterElevated(plan.TargetStable, out stErr))
                {
                    RefreshDevices(true);
                    SetStatus("✗ " + stErr, UiTheme.Err);
                    MessageBox.Show(this, stErr, L("启动目标更新器失败", "Target Updater Launch Failed"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SetStatus(string.Format(L("✓ 已校验 SHA-256 并启动 v{0} 更新器，刷完请拔线断电 ≥5 秒重启。", "✓ Launched v{0} updater — power-cycle OFF 5+s after flashing."), targetVer), UiTheme.Accent);
                MessageBox.Show(this,
                    string.Format(L("✓ 已启动 v{0} 更新器！刷完后请拔线断电 ≥5 秒重启并点右上角「刷新」。", "✓ v{0} updater launched! Power-cycle OFF 5+s after flashing and click Scan."), targetVer),
                    string.Format(L("正在刷入 v{0}", "Flashing v{0}"), targetVer), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally { _presetBusy = false; }
        }

        // Bug ①：固件页独立「清空板载高级设置」按钮，仅清补丁 8 字节持久化槽，保留原厂 DPI / 回报率 / LOD
        void RunClearPersistentSensor()
        {
            if (_previewMode)
            {
                SetStatus(L("离线预览模式下不执行板载写入。", "Disabled in preview mode."), UiTheme.Warn);
                return;
            }
            if (_snap == null || !_snap.Connected)
            {
                SetStatus(L("未检测到在线鼠标，请先连接鼠标并点击「刷新」。", "No online mouse detected. Connect and click Scan first."), UiTheme.Warn);
                return;
            }
            if (!_snap.HookActive && (_snap.Sensor == null || !_snap.Sensor.PersistSupported))
            {
                MessageBox.Show(L(
                        "当前鼠标运行的是原厂固件或不支持板载持久化槽的旧版固件，无需清空自定义高级设置槽。",
                        "Current device is running stock firmware (no custom persistent advanced slot to clear)."),
                    "ViperConfig 4", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(L(
                    "确认清空补丁写入的板载高级设置槽（死区 / 落地平滑 / 帧同步 / 16K / 独立传感器 FPS）？\n\n" +
                    "• 本操作会清除自定义持久槽，让传感器恢复原厂开机默认策略；\n" +
                    "• DPI 档位、USB 回报率、LOD 高度、角度、按键映射等雷蛇原厂设置将会保留，不会被重置；\n" +
                    "• 清空完成后请拔线并拨动底部开关断电 5 秒以上重启后生效。",
                    "Clear the custom onboard advanced settings slot (deadzone / landing / Frame Sync / 16K / Sensor FPS)?\n\n" +
                    "• Restores sensor boot behavior to stock defaults.\n" +
                    "• Stock Razer settings (DPI, polling rate, LOD, angle, buttons) are preserved.\n" +
                    "• Unplug USB and power-cycle the bottom switch (OFF for 5+ seconds) to take effect."),
                L("确认清空板载高级设置", "Confirm Clear Onboard Advanced Settings"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            // TODO: 后续按需补充「写回雷蛇出厂值」（重置 DPI / 回报率 / LOD 等原厂项）选项，本轮仅清补丁高级设置槽。
            bool ok = false;
            try { ok = _transport.ClearPersistentSensor(); }
            catch (Exception ex) { ErrorReporter.LogError("RunClearPersistentSensor", ex); }

            if (ok)
            {
                ErrorReporter.Log("INFO", "Firmware page manual ClearPersistentSensor: OK");
                ReadSnapshotAndBind();
                SetStatus(L("✓ 已清空板载高级设置槽（原厂 DPI / 回报率 / LOD 已保留），请拔线并断电 5 秒以上重启后生效。", "✓ Cleared onboard advanced slot (DPI/polling/LOD preserved). Power-cycle OFF 5+ seconds to take effect."), UiTheme.Accent);
            }
            else
            {
                ErrorReporter.Log("WARN", "Firmware page manual ClearPersistentSensor: FAIL");
                SetStatus(L("✗ 清空板载高级设置失败，请唤醒鼠标或改用 USB 有线连接后重试。", "✗ Failed clearing onboard advanced slot. Wake mouse or connect via USB and retry."), UiTheme.Err);
            }
        }

        public void SelectTabForCapture(int idx)
        {
            if (idx >= 0 && idx < PAGE_COUNT) SwitchTab(idx);
        }

        void SwitchTab(int idx)
        {
            if (idx < 0 || idx >= PAGE_COUNT) return;
            _currentTab = idx;
            for (int i = 0; i < PAGE_COUNT; i++)
            {
                _pages[i].Visible = (i == idx);
                _navBtns[i].IsActive = (i == idx);
                _navBtns[i].Invalidate();
            }
            _btnApply.Visible = (idx <= 3);
            if (idx == 5 && _manifest == null) CheckFirmwareUpdates(true);
        }

        void ApplyLanguage()
        {
            string[] capsZh = { "性能", "传感", "曲线", "按键", "实测", "固件", "设置" };
            string[] capsEn = { "Perf", "Sensor", "Curve", "Keys", "8K Lab", "FW", "Settings" };
            string[] tipsZh = { "性能总览（回报率 / 预设 / DPI / LOD / 指针加速）", "传感器精调（死区 / 落地平滑 / 接收器 LED）", "动态灵敏度与角度微调", "6 键板载改键与软件宏", "8K 帧率实测与灵敏度配对", "固件更新与无损回滚中心", "设置（主题换肤 / 壁纸缩放 / 透明度 / 系统设置）" };
            string[] tipsEn = { "Performance Overview", "Sensor Fine Tuning & LEDs", "Dynamic Sens & Angle", "Keys & Macros", "8K Lab & Sens Matcher", "Firmware & Rollback", "Settings (Theme, Wallpaper, Opacity & OS)" };
            for (int i = 0; i < PAGE_COUNT; i++)
            {
                _navBtns[i].CaptionText = _zh ? capsZh[i] : capsEn[i];
                _navBtns[i].ShowDot = (i == 5 && _hasNewFirmware);
                _navBtns[i].Invalidate();
                _tips.SetToolTip(_navBtns[i], _zh ? tipsZh[i] : tipsEn[i]);
            }
            if (_modeSwitch != null)
            {
                _modeSwitch.LeftText = _zh ? "新手简洁" : "Simple";
                _modeSwitch.RightText = _zh ? "极客专家" : "Expert";
                _modeSwitch.Invalidate();
            }
            _btnRefresh.Text = _zh ? "刷新" : "Scan";
            _btnImport.Text  = _zh ? "导入" : "Load";
            _btnExport.Text  = _zh ? "导出" : "Save";
            _btnLang.Text    = _zh ? "EN" : "中";
            if (_lblSafeHint != null)
                _lblSafeHint.Text = L("零驻留极速架构 · 滚轮防误触 · 写入读回校验", "Zero-resident · Wheel-guard · Readback verified");
            MarkDirty(_hasUnsavedChanges);
            if (_btnSponsor != null)
            {
                _btnSponsor.Text = L("♡\n赞助", "♡\nSupport");
                _tips.SetToolTip(_btnSponsor, L("赞助支持作者", "Sponsor Author"));
            }
            if (_btnBugReport != null)
            {
                _btnBugReport.Text = L("日志", "Logs");
                _tips.SetToolTip(_btnBugReport, L("提交错误日志 / 诊断", "Bug Report / Diagnostics"));
            }
            UpdateHistoryButtons();
            UpdateHeroKpi();
        }

        void RebuildAllPagesForLanguage()
        {
            int cur = _currentTab;
            SuspendLayout();
            try
            {
                for (int i = 0; i < PAGE_COUNT; i++) _pages[i].Controls.Clear();
                BuildPagePerformance(_pages[0]);
                BuildPageSensor(_pages[1]);
                BuildPageDynamic(_pages[2]);
                BuildPageKeysAndMacros(_pages[3]);
                BuildPageLab(_pages[4]);
                BuildPageFirmware(_pages[5]);
                BuildPageAppearance(_pages[6]);
                ApplyLanguage();
                ApplyExpertModeVisibility();
                BindSnapshotToUi();
                UpdateBadges();
                CheckFirmwareUpdates(true);
                RefreshAdaptiveAccentAndApply(false);
                SyncWindowsEppUi();
                SwitchTab(cur);
                DoResponsiveRelayout();
            }
            finally { ResumeLayout(true); }
        }

        Size MeasureTextSize(string text, Font font)
        {
            if (string.IsNullOrEmpty(text) || font == null) return new Size(0, 16);
            return TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        void SizeBadge(Label lbl)
        {
            if (lbl == null) return;
            Size sz = MeasureTextSize(lbl.Text, lbl.Font);
            int w = sz.Width + lbl.Padding.Horizontal + 10;
            int h = Math.Max(24, sz.Height + lbl.Padding.Vertical + 2);
            lbl.Size = new Size(w, h);
        }

        void RelayoutHeroBar()
        {
            if (_heroBar == null || IsDisposed) return;
            int heroW = _heroBar.ClientSize.Width;
            if (heroW < 400) return;

            float scale = _dpiScale > 0.5f ? _dpiScale : 1.0f;
            int topPad = 10;
            int rowGap = 8;

            // 先按当前 DPI 精确测量徽章与第 1 行按钮高度
            SizeBadge(_lblFwBadge);
            SizeBadge(_lblBatBadge);
            SizeBadge(_lblHookBadge);

            int btnTextH = (_btnRefresh != null) ? MeasureTextSize(_btnRefresh.Text, _btnRefresh.Font).Height : 16;
            int row1H = Math.Max(30, btnTextH + 12);
            if (_cmbDevices != null && _cmbDevices.Height > row1H) row1H = _cmbDevices.Height;
            int badgeH = Math.Max(24, Math.Max(_lblFwBadge != null ? _lblFwBadge.Height : 24,
                Math.Max(_lblBatBadge != null ? _lblBatBadge.Height : 24, _lblHookBadge != null ? _lblHookBadge.Height : 24)));
            int kpiH = (_lblHeroKpi != null) ? Math.Max(22, MeasureTextSize("DPI: 1600 固件 v1.09.00", _lblHeroKpi.Font).Height + 4) : 22;
            int row2H = Math.Max(badgeH, kpiH);

            // 1. 第 1 行右侧工具组：全部按文字实测宽度排布，杜绝 125%/150% 缩放挤压按钮文字
            int rightEdge = heroW - 14;
            int catSize = (heroW < (int)(1040 * scale)) ? Math.Min(40, row1H + 4) : Math.Min(48, row1H + 12);
            if (_pbCat != null)
            {
                _pbCat.Size = new Size(catSize, catSize);
                _pbCat.Left = rightEdge - catSize;
                _pbCat.Top = topPad + Math.Max(0, (row1H - catSize) / 2);
                rightEdge = _pbCat.Left - 8;
            }

            int btnGap = 4;
            int curR = rightEdge;
            if (_btnLang != null)
            {
                int w = Math.Max(36, MeasureTextSize(_btnLang.Text, _btnLang.Font).Width + 16);
                _btnLang.Size = new Size(w, row1H);
                _btnLang.Location = new Point(curR - w, topPad);
                curR = _btnLang.Left - btnGap;
            }
            if (_btnExport != null)
            {
                int w = Math.Max(44, MeasureTextSize(_btnExport.Text, _btnExport.Font).Width + 16);
                _btnExport.Size = new Size(w, row1H);
                _btnExport.Location = new Point(curR - w, topPad);
                curR = _btnExport.Left - btnGap;
            }
            if (_btnImport != null)
            {
                int w = Math.Max(44, MeasureTextSize(_btnImport.Text, _btnImport.Font).Width + 16);
                _btnImport.Size = new Size(w, row1H);
                _btnImport.Location = new Point(curR - w, topPad);
                curR = _btnImport.Left - btnGap;
            }
            if (_btnRefresh != null)
            {
                int w = Math.Max(44, MeasureTextSize(_btnRefresh.Text, _btnRefresh.Font).Width + 16);
                _btnRefresh.Size = new Size(w, row1H);
                _btnRefresh.Location = new Point(curR - w, topPad);
                curR = _btnRefresh.Left - 6;
            }
            if (_modeSwitch != null)
            {
                bool tightSwitch = heroW < (int)(1040 * scale);
                _modeSwitch.LeftText = _zh ? (tightSwitch ? "简洁" : "新手简洁") : "Simple";
                _modeSwitch.RightText = _zh ? (tightSwitch ? "专家" : "极客专家") : "Expert";
                int swW;
                using (var sf = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold))
                {
                    int lw = MeasureTextSize(_modeSwitch.LeftText, sf).Width;
                    int rw = MeasureTextSize(_modeSwitch.RightText, sf).Width;
                    swW = Math.Max(tightSwitch ? 96 : 136, Math.Max(lw, rw) * 2 + 28);
                }
                _modeSwitch.Size = new Size(swW, row1H);
                _modeSwitch.Location = new Point(curR - swW, topPad);
                _modeSwitch.Invalidate();
                curR = _modeSwitch.Left - 10;
            }

            // 2. 第 1 行左侧：设备标题 + 设备下拉框 +（空间充裕时放 FW/电量胶囊；不足时折到第 2 行永不隐藏/截断）
            string curDevText = (_cmbDevices != null && _cmbDevices.SelectedItem != null)
                ? _cmbDevices.SelectedItem.ToString()
                : "HyperSpeed 无线 (00E6)";
            int cmbNeedW = (_cmbDevices != null) ? (MeasureTextSize(curDevText, _cmbDevices.Font).Width + 40) : 200;
            if (_cmbDevices != null)
            {
                int maxItemW = cmbNeedW;
                for (int i = 0; i < _cmbDevices.Items.Count; i++)
                {
                    int iw = MeasureTextSize(_cmbDevices.Items[i].ToString(), _cmbDevices.Font).Width + 40;
                    if (iw > maxItemW) maxItemW = iw;
                }
                _cmbDevices.DropDownWidth = Math.Max(260, maxItemW);
            }

            int x = 16;
            bool compactTitle = heroW < (int)(1120 * scale);
            if (_lblDeviceTitle != null)
            {
                string fullTitle = compactTitle ? "Viper V4 Pro" : "Razer Viper V4 Pro";
                int titleNeedW = MeasureTextSize(fullTitle, _lblDeviceTitle.Font).Width + 8;
                // 若标题加上完整设备名会挤占下拉框导致截断，则隐藏此处重复标题（顶部标题栏已有型号），确保设备名完整显示
                bool showTitle = (curR - x - titleNeedW - 8) >= cmbNeedW;
                _lblDeviceTitle.Visible = showTitle;
                if (showTitle)
                {
                    _lblDeviceTitle.Text = fullTitle;
                    _lblDeviceTitle.Left = x;
                    _lblDeviceTitle.Top = topPad + Math.Max(0, (row1H - _lblDeviceTitle.Height) / 2);
                    x = _lblDeviceTitle.Right + 8;
                }
            }

            int fwW = (_lblFwBadge != null) ? _lblFwBadge.Width : 0;
            int batW = (_lblBatBadge != null) ? _lblBatBadge.Width : 0;
            int badgesRow1Need = (fwW > 0 ? fwW + 6 : 0) + (batW > 0 ? batW + 6 : 0);
            int leftAvail = Math.Max(140, curR - x);
            bool badgesOnRow1 = (leftAvail - badgesRow1Need) >= cmbNeedW;

            if (_cmbDevices != null)
            {
                int cmbW = badgesOnRow1
                    ? Math.Max(cmbNeedW, Math.Min(280, leftAvail - badgesRow1Need))
                    : Math.Min(leftAvail, Math.Max(cmbNeedW, Math.Min(320, leftAvail)));
                _cmbDevices.Left = x;
                _cmbDevices.Width = Math.Max(140, cmbW);
                _cmbDevices.Top = topPad + Math.Max(0, (row1H - _cmbDevices.Height) / 2);
                x = _cmbDevices.Right + 8;
            }

            if (badgesOnRow1)
            {
                if (_lblFwBadge != null)
                {
                    _lblFwBadge.Visible = true;
                    _lblFwBadge.Location = new Point(x, topPad + Math.Max(0, (row1H - _lblFwBadge.Height) / 2));
                    x = _lblFwBadge.Right + 6;
                }
                if (_lblBatBadge != null)
                {
                    _lblBatBadge.Visible = true;
                    _lblBatBadge.Location = new Point(x, topPad + Math.Max(0, (row1H - _lblBatBadge.Height) / 2));
                }
            }

            // 3. 第 2 行（与必要时的第 3 行）：固件/电量/HOOK 徽章始终完整展示，KPI 与右侧安全提示绝不互相挤压截断
            int row2Top = topPad + row1H + rowGap;
            int row2Right = (_pbCat != null && _pbCat.Bottom > row2Top + 2) ? (_pbCat.Left - 10) : (heroW - 14);
            int x2 = 16;

            if (!badgesOnRow1)
            {
                if (_lblFwBadge != null)
                {
                    _lblFwBadge.Visible = true;
                    _lblFwBadge.Location = new Point(x2, row2Top + Math.Max(0, (row2H - _lblFwBadge.Height) / 2));
                    x2 = _lblFwBadge.Right + 6;
                }
                if (_lblBatBadge != null)
                {
                    _lblBatBadge.Visible = true;
                    _lblBatBadge.Location = new Point(x2, row2Top + Math.Max(0, (row2H - _lblBatBadge.Height) / 2));
                    x2 = _lblBatBadge.Right + 6;
                }
            }

            if (_lblHookBadge != null)
            {
                _lblHookBadge.Visible = true;
                _lblHookBadge.Location = new Point(x2, row2Top + Math.Max(0, (row2H - _lblHookBadge.Height) / 2));
                x2 = _lblHookBadge.Right + 10;
            }

            int kpiNeedW = (_lblHeroKpi != null) ? (MeasureTextSize(_lblHeroKpi.Text, _lblHeroKpi.Font).Width + 8) : 200;
            int hintNeedW = (_lblSafeHint != null) ? (MeasureTextSize(_lblSafeHint.Text, _lblSafeHint.Font).Width + 10) : 0;
            int row2Remain = row2Right - x2;
            bool kpiOnRow2 = row2Remain >= kpiNeedW;
            bool wideEnoughForHint = heroW >= (int)(1100 * scale);

            int heroTargetH = row2Top + row2H + 10;
            if (kpiOnRow2)
            {
                // 宽窗且第 2 行剩余宽度充裕时才显示正常字号的 _lblSafeHint，窄窗/高缩放直接隐藏防挤压
                bool showHint = wideEnoughForHint && (_lblSafeHint != null) && (row2Remain - kpiNeedW >= hintNeedW + 32);
                if (_lblSafeHint != null)
                {
                    _lblSafeHint.Visible = showHint;
                    if (showHint)
                    {
                        _lblSafeHint.Size = new Size(hintNeedW, row2H);
                        _lblSafeHint.Location = new Point(row2Right - hintNeedW, row2Top);
                    }
                }
                if (_lblHeroKpi != null)
                {
                    int kpiRight = showHint ? (_lblSafeHint.Left - 14) : row2Right;
                    _lblHeroKpi.Location = new Point(x2, row2Top + Math.Max(0, (row2H - kpiH) / 2));
                    _lblHeroKpi.Size = new Size(Math.Max(kpiNeedW, kpiRight - x2), kpiH);
                }
            }
            else
            {
                // 窄窗或 125%/150% 高缩放：隐藏装饰性安全提示，将 KPI 自动放到第 3 行全宽，彻底消灭「固件 v…」截断
                int row3Top = row2Top + row2H + 5;
                int row3Right = heroW - 14;
                int fullKpiAvail = row3Right - 16;
                bool showHintOnRow2 = wideEnoughForHint && (_lblSafeHint != null) && (row2Remain >= hintNeedW + 32);
                if (_lblSafeHint != null)
                {
                    _lblSafeHint.Visible = showHintOnRow2;
                    if (showHintOnRow2)
                    {
                        _lblSafeHint.Size = new Size(hintNeedW, row2H);
                        _lblSafeHint.Location = new Point(row2Right - hintNeedW, row2Top);
                    }
                }
                if (_lblHeroKpi != null)
                {
                    _lblHeroKpi.Location = new Point(16, row3Top);
                    _lblHeroKpi.Size = new Size(Math.Max(160, fullKpiAvail), kpiH);
                }
                heroTargetH = row3Top + kpiH + 9;
            }

            if (_heroBar.Height != heroTargetH)
                _heroBar.Height = heroTargetH;

            // 同步按 DPI 适配底栏 3 颗操作按钮宽度，防止 150% 缩放下文字被裁切
            if (_applyWrap != null && _btnUndo != null && _btnRedo != null && _btnApply != null)
            {
                int uW = Math.Max(82, MeasureTextSize(_btnUndo.Text, _btnUndo.Font).Width + 20);
                int rW = Math.Max(82, MeasureTextSize(_btnRedo.Text, _btnRedo.Font).Width + 20);
                int aW = Math.Max(176, MeasureTextSize(_btnApply.Text, _btnApply.Font).Width + 26);
                int bH = Math.Max(34, MeasureTextSize(_btnApply.Text, _btnApply.Font).Height + 12);
                int barH = Math.Max(52, bH + 18);
                if (_botBar != null && _botBar.Height != barH) _botBar.Height = barH;
                int bTop = Math.Max(6, (barH - bH) / 2);
                _btnUndo.Size = new Size(uW, bH);
                _btnUndo.Location = new Point(6, bTop);
                _btnRedo.Size = new Size(rW, bH);
                _btnRedo.Location = new Point(_btnUndo.Right + 6, bTop);
                _btnApply.Size = new Size(aW, bH);
                _btnApply.Location = new Point(_btnRedo.Right + 8, bTop);
                int wrapW = _btnApply.Right + 16;
                if (_applyWrap.Width != wrapW) _applyWrap.Width = wrapW;
            }
        }

        void DoResponsiveRelayout()
        {
            if (_contentHost == null || IsDisposed) return;
            RelayoutHeroBar();
            // 始终预留垂直滚动条宽度，保证所有页面内容宽度 <= 可视宽度，彻底杜绝水平滚动条和右侧白边
            int sbW = Math.Max(17, SystemInformation.VerticalScrollBarWidth);
            int availW = _contentHost.ClientSize.Width - _contentHost.Padding.Horizontal - sbW - 8;
            int availH = _contentHost.ClientSize.Height - _contentHost.Padding.Vertical;
            if (availW > 300)
            {
                for (int i = 0; i < PAGE_COUNT; i++)
                {
                    if (_pages[i] != null)
                    {
                        _pages[i].SuspendLayout();
                        // 重排前复位滚动偏移，防止 WinForms AutoScroll 面板把绝对 Top/Left 算偏
                        if (_pages[i].AutoScrollPosition.X != 0 || _pages[i].AutoScrollPosition.Y != 0)
                            _pages[i].AutoScrollPosition = new Point(0, 0);
                    }
                }
                try
                {
                    RelayoutAllPages(availW, availH);
                }
                finally
                {
                    for (int i = 0; i < PAGE_COUNT; i++)
                    {
                        if (_pages[i] != null)
                        {
                            _pages[i].ResumeLayout(true);
                            // 必须在 ResumeLayout(true) 之后再次关闭水平滚动条，避免 WinForms 自动复开
                            _pages[i].HideHorizontalScrollBar();
                        }
                    }
                }
            }
        }

        void LoadWallpaperFromPrefs()
        {
            if (_rawWallpaper != null) { _rawWallpaper.Dispose(); _rawWallpaper = null; }
            if (_prefs != null && !string.IsNullOrEmpty(_prefs.BgImagePath) && File.Exists(_prefs.BgImagePath))
            {
                try
                {
                    using (var fs = new FileStream(_prefs.BgImagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var tmp = Image.FromStream(fs))
                    {
                        _rawWallpaper = new Bitmap(tmp);
                    }
                }
                catch { _rawWallpaper = null; }
            }
            UiTheme.CardOpacity = (_prefs != null) ? _prefs.CardAlpha : 255;
            UiTheme.BorderAlpha = (_prefs != null) ? _prefs.BorderAlpha : 215;
            UiTheme.ControlAlpha = (_prefs != null) ? _prefs.ControlAlpha : 220;
            RebuildWallpaperCache();
        }

        void RebuildWallpaperCache()
        {
            if (UiTheme.CachedWallpaper != null)
            {
                UiTheme.CachedWallpaper.Dispose();
                UiTheme.CachedWallpaper = null;
            }
            if (_rawWallpaper != null && _contentHost != null && _contentHost.ClientSize.Width > 16 && _contentHost.ClientSize.Height > 16)
            {
                int dim = _prefs != null ? _prefs.BgDimAlpha : 165;
                int fit = _prefs != null ? _prefs.BgFitMode : 0;
                int zoom = _prefs != null ? _prefs.BgZoomPct : 100;
                int ox = _prefs != null ? _prefs.BgOffsetX : 0;
                int oy = _prefs != null ? _prefs.BgOffsetY : 0;
                UiTheme.CachedWallpaper = UiTheme.BuildCoverWallpaper(_rawWallpaper, _contentHost.ClientSize, dim, fit, zoom, ox, oy);
            }
            InvalidateAllPages();
        }

        void InvalidateAllPages()
        {
            if (_contentHost != null) _contentHost.Invalidate(true);
            for (int i = 0; i < PAGE_COUNT; i++)
                if (_pages[i] != null) _pages[i].Invalidate(true);
        }

        void PickCustomWallpaper()
        {
            using (var ofd = new OpenFileDialog { Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                _prefs.BgImagePath = ofd.FileName;
                LoadWallpaperFromPrefs();
                RefreshAdaptiveAccentAndApply(true);
                SetStatus(L("✓ 已应用自定义背景壁纸，主题色已跟随壁纸更新。", "✓ Custom wallpaper applied; accent color updated."), UiTheme.Accent);
            }
        }

        void ClearCustomWallpaper()
        {
            _prefs.BgImagePath = "";
            LoadWallpaperFromPrefs();
            RefreshAdaptiveAccentAndApply(true);
            SetStatus(L("✓ 已恢复默认深午夜蓝灰纯色背景", "✓ Restored default dark background"), UiTheme.Accent);
        }

        void RefreshAdaptiveAccentAndApply(bool savePrefs)
        {
            Color target = (_prefs.AutoAccentFromBg && _rawWallpaper != null)
                ? UiTheme.ExtractAdaptiveAccent(_rawWallpaper)
                : Color.FromArgb(_prefs.AccentRgb);
            UiTheme.ApplyAccent(target, _prefs.BorderTintPct);

            // 同步更新动态强调色控件
            if (_btnApply != null) _btnApply.BackColor = UiTheme.Accent;
            if (_btnDoUpdate != null) _btnDoUpdate.BackColor = UiTheme.Accent;
            if (_sldDeadzone != null) _sldDeadzone.Accent = UiTheme.Accent;
            if (_sldLodLift != null) _sldLodLift.Accent = UiTheme.Accent;
            if (_sldAngle != null) _sldAngle.Accent = UiTheme.Accent;
            if (_sldAppDim != null) _sldAppDim.Accent = UiTheme.Accent;
            if (_sldAppZoom != null) _sldAppZoom.Accent = UiTheme.Accent;
            if (_sldAppBorder != null) _sldAppBorder.Accent = UiTheme.Accent;
            if (_tglFrameSync != null) _tglFrameSync.OnColor = UiTheme.Accent;
            if (_tglAutoAccent != null) _tglAutoAccent.OnColor = UiTheme.Accent;
            if (_lblAngleVal != null) _lblAngleVal.ForeColor = UiTheme.Accent;
            if (_lblDzVal != null) _lblDzVal.ForeColor = UiTheme.Accent;
            if (_lblLodLiftVal != null) _lblLodLiftVal.ForeColor = UiTheme.Accent;
            if (_lblBatBadge != null) _lblBatBadge.ForeColor = UiTheme.Accent;

            HighlightRateButtons();
            bool canFps = _snap.HookActive && _snap.Sensor.Valid && ViperTransport.IsPersistV7(_snap.FirmwareVersion);
            HighlightFpsButtons(canFps, _snap.Sensor.Valid ? _snap.Sensor.ActualSensorFps() : 0);
            UpdateBadges();
            SyncAppearancePageUi();

            if (_titleBar != null) _titleBar.Invalidate(true);
            if (_heroBar != null) _heroBar.Invalidate(true);
            if (_dockBar != null) _dockBar.Invalidate(true);
            if (_botBar != null) _botBar.Invalidate(true);
            Invalidate();
            InvalidateAllPages();
            if (savePrefs && _prefs != null) _prefs.Save();
        }

        void ToggleMaximizeWindow()
        {
            WindowState = (WindowState == FormWindowState.Maximized) ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (WindowState != FormWindowState.Maximized && UiTheme.BorderAlpha > 0)
            {
                using (var pen = new Pen(Color.FromArgb(UiTheme.BorderAlpha, UiTheme.Border), 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        void MarkDirty(bool dirty)
        {
            _hasUnsavedChanges = dirty;
            if (_btnApply == null) return;
            if (dirty)
            {
                _btnApply.Text = _zh ? "● 保存修改 (Ctrl+S)" : "● Save Changes (Ctrl+S)";
                _btnApply.BackColor = UiTheme.Accent;
                _btnApply.ForeColor = Color.FromArgb(6, 18, 22);
            }
            else
            {
                _btnApply.Text = _zh ? "应用当前页修改" : "Apply Page Changes";
                _btnApply.BackColor = UiTheme.Accent;
                _btnApply.ForeColor = Color.FromArgb(6, 18, 22);
            }
        }

        void SyncAppearancePageUi()
        {
            if (_lblAppBgPath != null)
            {
                _lblAppBgPath.Text = string.IsNullOrEmpty(_prefs.BgImagePath)
                    ? L("当前背景：默认深午夜蓝灰纯色", "Current: Default Midnight Blue")
                    : L("当前壁纸：", "Wallpaper: ") + Path.GetFileName(_prefs.BgImagePath);
            }
            for (int i = 0; i < 3; i++)
            {
                if (_fitModeBtns[i] == null) continue;
                bool on = (_prefs.BgFitMode == i);
                _fitModeBtns[i].BackColor = on ? UiTheme.AccentSoft : UiTheme.Bg;
                _fitModeBtns[i].ForeColor = on ? UiTheme.Accent : UiTheme.Muted;
                _fitModeBtns[i].FlatAppearance.BorderColor = on ? UiTheme.Accent : UiTheme.Border;
            }
            if (_lblAppZoomVal != null) _lblAppZoomVal.Text = _prefs.BgZoomPct + "%";
            if (_lblAppOffXVal != null) _lblAppOffXVal.Text = (_prefs.BgOffsetX > 0 ? "+" : "") + _prefs.BgOffsetX + "%";
            if (_lblAppOffYVal != null) _lblAppOffYVal.Text = (_prefs.BgOffsetY > 0 ? "+" : "") + _prefs.BgOffsetY + "%";
            if (_lblAppDimVal != null) _lblAppDimVal.Text = (int)Math.Round(_prefs.BgDimAlpha * 100.0 / 255.0) + "%";
            if (_lblAppCardVal != null) _lblAppCardVal.Text = (int)Math.Round(_prefs.CardAlpha * 100.0 / 255.0) + "%";
            if (_lblAppBorderAlphaVal != null) _lblAppBorderAlphaVal.Text = (int)Math.Round(_prefs.BorderAlpha * 100.0 / 255.0) + "%";
            if (_lblAppCtlAlphaVal != null) _lblAppCtlAlphaVal.Text = (int)Math.Round(_prefs.ControlAlpha * 100.0 / 255.0) + "%";
            if (_lblAppBorderVal != null) _lblAppBorderVal.Text = _prefs.BorderTintPct + "%";
            for (int i = 0; i < 8; i++)
            {
                if (_themeSwatches[i] == null) continue;
                _themeSwatches[i].IsSelected = (!_prefs.AutoAccentFromBg && UiTheme.PresetColors[i].ToArgb() == UiTheme.Accent.ToArgb());
                _themeSwatches[i].Invalidate();
            }
        }

        void SyncWindowsEppUi()
        {
            bool enabled = false;
            bool ok = WinPointerPrecision.TryGetEnabled(out enabled);
            bool prevLoad = _loadingUi;
            _loadingUi = true;
            try
            {
                if (_tglWinEppPerf != null) _tglWinEppPerf.SetCheckedSilent(enabled);
                if (_tglWinEppSys != null) _tglWinEppSys.SetCheckedSilent(enabled);
                if (_btnForceOffEppPerf != null) _btnForceOffEppPerf.Visible = enabled;
                if (_btnForceOffEppSys != null) _btnForceOffEppSys.Visible = enabled;

                string txtPerf = !ok
                    ? L("无法读取系统加速状态", "Unable to query OS accel")
                    : (enabled
                        ? L("⚠ 系统已开启鼠标加速，建议强行关闭！", "⚠ OS Accel ON — Force OFF recommended!")
                        : L("✓ 已关闭 Windows 鼠标加速（1:1 原始定位）", "✓ Pointer Precision OFF (1:1 Raw Aim)"));
                string txtSys = !ok
                    ? L("无法读取 Windows「提高指针精确度」状态", "Unable to query Windows Enhance Pointer Precision")
                    : (enabled
                        ? L("⚠ 检测到 Windows 已开启「提高指针精确度」（鼠标加速），FPS 强烈建议强行关闭！", "⚠ Windows Enhance Pointer Precision is ON — Force OFF strongly recommended!")
                        : L("✓ 已关闭 Windows「提高指针精确度」（1:1 原始定位，无系统鼠标加速）", "✓ Windows Enhance Pointer Precision is OFF (1:1 raw tracking)"));
                Color fg = !ok ? UiTheme.Muted : (enabled ? UiTheme.Err : UiTheme.Accent);
                if (_lblWinEppPerf != null) { _lblWinEppPerf.Text = txtPerf; _lblWinEppPerf.ForeColor = fg; }
                if (_lblWinEppSys != null) { _lblWinEppSys.Text = txtSys; _lblWinEppSys.ForeColor = fg; }
            }
            finally { _loadingUi = prevLoad; }
        }

        void SetWindowsPointerPrecision(bool enable)
        {
            if (_previewMode)
            {
                SetStatus(L("离线预览模式下不修改 Windows 系统设置。", "Preview mode — OS settings not modified."), UiTheme.Warn);
                SyncWindowsEppUi();
                return;
            }
            if (WinPointerPrecision.SetEnabled(enable))
            {
                SyncWindowsEppUi();
                SetStatus(enable
                    ? L("⚠ 已开启 Windows「提高指针精确度」（鼠标加速），FPS 游戏建议保持关闭。", "⚠ Enabled Windows Enhance Pointer Precision (not recommended for FPS).")
                    : L("✓ 已强行关闭 Windows「提高指针精确度」（鼠标加速），现为 1:1 原始定位！", "✓ Forced OFF Windows Enhance Pointer Precision (1:1 raw aim)!"),
                    enable ? UiTheme.Warn : UiTheme.Accent);
            }
            else
            {
                SetStatus(L("⚠ 修改 Windows 鼠标加速失败，请尝试以管理员身份运行。", "⚠ Failed updating Windows Pointer Precision."), UiTheme.Err);
                SyncWindowsEppUi();
            }
        }

        void ShowSponsorDialog()
        {
            string xianyuUrl = "https://www.goofish.com/item?id=1107782778955";
            string xianyuHome = "https://www.goofish.com/personal?userId=2200686043983";
            string ghUrl = "https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig";
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string cfg = Path.Combine(baseDir, "sponsor_links.txt");
            if (File.Exists(cfg))
            {
                foreach (string raw in File.ReadAllLines(cfg))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = raw.Substring(eq + 1).Trim();
                    if (string.IsNullOrEmpty(v)) continue;
                    if (k == "xianyu" || k == "goofish") xianyuUrl = v;
                    else if (k == "github") ghUrl = v;
                }
            }

            string wxImg = File.Exists(Path.Combine(baseDir, "donate_wechat.png")) ? Path.Combine(baseDir, "donate_wechat.png") : null;
            string aliImg = File.Exists(Path.Combine(baseDir, "donate_alipay.png")) ? Path.Combine(baseDir, "donate_alipay.png") : null;
            bool hasQr = (wxImg != null || aliImg != null);

            using (var dlg = new Form())
            {
                dlg.Text = L("支持一下 · ViperConfig 4", "Support · ViperConfig 4");
                dlg.ClientSize = new Size(468, hasQr ? 496 : 312);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = UiTheme.Bg; dlg.ForeColor = UiTheme.Text;
                dlg.Font = new Font("Microsoft YaHei UI", 9.2f);
                if (Icon != null) dlg.Icon = Icon;

                var lblH = new Label
                {
                    Text = L("♡ 感谢支持 ViperConfig 4！", "♡ Thank you for supporting ViperConfig 4!"),
                    Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold),
                    ForeColor = UiTheme.Pink,
                    Location = new Point(22, 16), AutoSize = true
                };
                var lblDesc = new Label
                {
                    Text = L("本项目完全免费开源、严禁商用与转载。如果它帮你摆脱了雷云、\n找回了更干脆的手感，欢迎通过下方闲鱼链接自愿支持作者！",
                             "100% free & open-source (non-commercial). If this tool improved your\nViper V4 Pro feel or freed you from bloatware, consider supporting!"),
                    ForeColor = UiTheme.Muted,
                    Location = new Point(22, 50), Size = new Size(424, 42)
                };

                Action<string> openUrl = (u) => { if (string.IsNullOrEmpty(u)) return; try { Process.Start(new ProcessStartInfo { FileName = u, UseShellExecute = true }); } catch { } };

                var bXy = MakeMiniBtn(L("打开闲鱼支持链接（推荐）", "Open Goofish Support Link"), new Point(22, 104), 278);
                bXy.Height = 38; bXy.BackColor = UiTheme.WarnSoft; bXy.ForeColor = UiTheme.Warn; bXy.FlatAppearance.BorderColor = UiTheme.Warn;
                bXy.Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold);
                bXy.Click += (s, e) => openUrl(xianyuUrl);

                var bCopyXy = MakeMiniBtn(L("复制闲鱼链接", "Copy Link"), new Point(308, 104), 138);
                bCopyXy.Height = 38;
                bCopyXy.Click += (s, e) => { try { Clipboard.SetText(xianyuUrl); } catch { } SetStatus(L("✓ 已复制闲鱼支持链接", "✓ Goofish link copied"), UiTheme.Accent); };

                var bXyHome = MakeMiniBtn(L("作者闲鱼主页（备用）", "Author Goofish Profile"), new Point(22, 150), 206);
                bXyHome.Height = 34;
                bXyHome.Click += (s, e) => openUrl(xianyuHome);

                var bGh = MakeMiniBtn(L("GitHub 开源仓库", "GitHub Repository"), new Point(238, 150), 208);
                bGh.Height = 34; bGh.ForeColor = UiTheme.Cyan; bGh.FlatAppearance.BorderColor = UiTheme.Cyan;
                bGh.Click += (s, e) => openUrl(ghUrl);

                var bQq = MakeMiniBtn(L("复制官方 QQ 交流群：572340722（更新日志 & 反馈）", "Copy QQ Group: 572340722 (Changelog & Feedback)"), new Point(22, 192), 424);
                bQq.Height = 34; bQq.ForeColor = UiTheme.Accent; bQq.FlatAppearance.BorderColor = UiTheme.Accent;
                bQq.Click += (s, e) => { try { Clipboard.SetText(ErrorReporter.QQ_GROUP); } catch { } SetStatus(L("✓ 已复制 QQ 群号：572340722", "✓ Copied QQ Group: 572340722"), UiTheme.Accent); };

                var txtUrl = new TextBox
                {
                    Text = xianyuUrl, ReadOnly = true, Location = new Point(22, 234), Size = new Size(424, 22),
                    BackColor = UiTheme.Input, ForeColor = UiTheme.Muted, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 8.2f)
                };

                dlg.Controls.AddRange(new Control[] { lblH, lblDesc, bXy, bCopyXy, bXyHome, bGh, bQq, txtUrl });

                if (hasQr)
                {
                    int qx = 50;
                    if (wxImg != null)
                    {
                        var pb = new PictureBox { Location = new Point(qx, 266), Size = new Size(164, 164), SizeMode = PictureBoxSizeMode.Zoom, ImageLocation = wxImg, BackColor = Color.White };
                        var lb = new Label { Text = L("微信赞赏", "WeChat Pay"), Location = new Point(qx, 434), Size = new Size(164, 18), TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiTheme.Accent };
                        dlg.Controls.AddRange(new Control[] { pb, lb });
                        qx += 200;
                    }
                    if (aliImg != null)
                    {
                        var pb = new PictureBox { Location = new Point(qx, 266), Size = new Size(164, 164), SizeMode = PictureBoxSizeMode.Zoom, ImageLocation = aliImg, BackColor = Color.White };
                        var lb = new Label { Text = L("支付宝赞赏", "Alipay"), Location = new Point(qx, 434), Size = new Size(164, 18), TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiTheme.Cyan };
                        dlg.Controls.AddRange(new Control[] { pb, lb });
                    }
                }

                var btnClose = MakeMiniBtn(L("关闭", "Close"), new Point(358, dlg.ClientSize.Height - 42), 88);
                btnClose.Click += (s, e) => dlg.Close();
                dlg.Controls.Add(btnClose);
                dlg.ShowDialog(this);
            }
        }

        void HighlightRateButtons()
        {
            int usb = SelectedUsbHz();
            bool isWired = IsWiredSnap();
            bool hookOn = _previewMode || (_snap != null && _snap.HookActive);
            bool persistSup = _previewMode || (_snap != null && _snap.Sensor != null && _snap.Sensor.PersistSupported);
            string fwVer = _previewMode ? "1.13.00" : (_snap != null ? _snap.FirmwareVersion : "");

            for (int i = 0; i < _rateBtns.Length; i++)
            {
                if (_rateBtns[i] == null) continue;
                bool sel = (_rateVals[i] == usb);
                _rateBtns[i].BackColor = sel ? UiTheme.AccentSoft : UiTheme.Bg;
                _rateBtns[i].ForeColor = sel ? UiTheme.Accent : UiTheme.Muted;
                _rateBtns[i].FlatAppearance.BorderColor = sel ? UiTheme.Accent : UiTheme.Border;
                _rateBtns[i].FlatAppearance.BorderSize = sel ? 2 : 1;
            }
            for (int i = 0; i < _scanBtns.Length; i++)
            {
                if (_scanBtns[i] == null) continue;
                int scanHz = _scanVals[i];
                string rej;
                bool allowed = ViperTransport.IsSensorRefreshAllowed(usb, scanHz, isWired, hookOn, persistSup, fwVer, _zh, out rej);
                bool sel = (_selectedScanHz == scanHz) && allowed;
                bool is16 = (scanHz == 16000);
                Color ac = is16 ? UiTheme.Cyan : UiTheme.Accent;
                Color acSoft = is16 ? UiTheme.CyanSoft : UiTheme.AccentSoft;
                _scanBtns[i].Enabled = allowed;
                _scanBtns[i].BackColor = sel ? acSoft : (allowed ? UiTheme.Bg : Color.FromArgb(13, 19, 31));
                _scanBtns[i].ForeColor = sel ? ac : (allowed ? UiTheme.Muted : Color.FromArgb(62, 76, 98));
                _scanBtns[i].FlatAppearance.BorderColor = sel ? ac : (allowed ? UiTheme.Border : Color.FromArgb(24, 32, 46));
                _scanBtns[i].FlatAppearance.BorderSize = sel ? 2 : 1;

                string tip;
                if (!allowed)
                {
                    tip = rej;
                }
                else
                {
                    byte wOv; bool w16;
                    ViperTransport.ResolveSensorWriteParams(usb, scanHz, isWired, out wOv, out w16);
                    tip = string.Format(
                        L("{0} Hz 回报率 + {1} 传感器刷新率（板载写入 fpsOverride={2}, oc16k={3}）。",
                          "{0} Hz polling + {1} sensor refresh (Flash fpsOverride={2}, oc16k={3})."),
                        usb, FormatScanK(scanHz), wOv, w16 ? 1 : 0);
                }
                _tips.SetToolTip(_scanBtns[i], tip);
            }
            UpdateRateHint();
        }

        // 第一行 USB 回报率点击入口：
        // - 高于或等于新回报率且合法的选择照常保留；
        // - 若已选刷新率低于新回报率（或在新回报率下不受固件支持），自动改为与新回报率同档（有线为 8K），并在状态栏写明改成了多少。
        void OnUsbRatePicked(int hz)
        {
            _selectedRate = hz;
            bool isWired = IsWiredSnap();
            bool hookOn = _previewMode || (_snap != null && _snap.HookActive);
            bool persistSup = _previewMode || (_snap != null && _snap.Sensor != null && _snap.Sensor.PersistSupported);
            string fwVer = _previewMode ? "1.13.00" : (_snap != null ? _snap.FirmwareVersion : "");

            int prevScanHz = _selectedScanHz;
            string autoAdjustReason = null;
            string rej;
            if (!ViperTransport.IsSensorRefreshAllowed(hz, _selectedScanHz, isWired, hookOn, persistSup, fwVer, _zh, out rej))
            {
                _selectedScanHz = ViperTransport.DefaultScanHzForPolling(hz, isWired);
                autoAdjustReason = rej;
            }
            HighlightRateButtons();
            UpdateFrameSyncControlsState();
            UpdateHeroKpi();

            bool changed = (SelectedUsbHz() != (_snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000)) || (_selectedScanHz != HwScanHz());
            if (!string.IsNullOrEmpty(autoAdjustReason))
            {
                SetStatus(string.Format(
                    L("⚠ 传感器刷新率已自动由 {0} 改为 {1}（当前 {2} Hz：{3}），点右下角「应用」生效。",
                      "⚠ Sensor refresh auto-adjusted from {0} to {1} (at {2} Hz: {3}). Click Apply."),
                    FormatScanK(prevScanHz), FormatScanK(_selectedScanHz), hz, autoAdjustReason), UiTheme.Warn);
                MarkDirty(true);
            }
            else if (changed)
            {
                SetStatus(string.Format(
                    L("已选 {0}，尚未写入。点右下角「应用」或按 Ctrl+S 生效。", "Selected {0}, not applied yet. Click Apply or press Ctrl+S."),
                    DescribeCurrentSelection()), UiTheme.Warn);
                MarkDirty(true);
            }
        }

        // 第二行传感器刷新率点击入口（具体档位：1000 / 2000 / 4000 / 8000 / 16000）
        void OnScanHzPicked(int scanHz)
        {
            int usb = SelectedUsbHz();
            bool isWired = IsWiredSnap();
            bool hookOn = _previewMode || (_snap != null && _snap.HookActive);
            bool persistSup = _previewMode || (_snap != null && _snap.Sensor != null && _snap.Sensor.PersistSupported);
            string fwVer = _previewMode ? "1.13.00" : (_snap != null ? _snap.FirmwareVersion : "");

            string rej;
            if (!ViperTransport.IsSensorRefreshAllowed(usb, scanHz, isWired, hookOn, persistSup, fwVer, _zh, out rej))
            {
                SetStatus("⚠ " + rej, UiTheme.Warn);
                return;
            }
            _selectedScanHz = scanHz;
            HighlightRateButtons();
            UpdateFrameSyncControlsState();
            UpdateHeroKpi();

            bool changed = (usb != (_snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000)) || (_selectedScanHz != HwScanHz());
            if (changed)
            {
                SetStatus(string.Format(
                    L("已选 {0}，尚未写入。点右下角「应用」或按 Ctrl+S 生效。", "Selected {0}, not applied yet. Click Apply or press Ctrl+S."),
                    DescribeCurrentSelection()), UiTheme.Warn);
                MarkDirty(true);
            }
        }

        string DescribeCurrentSelection()
        {
            return string.Format(L("{0} Hz + {1} 刷新率", "{0} Hz + {1} refresh"), SelectedUsbHz(), FormatScanK(_selectedScanHz));
        }

        void UpdateRateHint()
        {
            if (_lblFpsHint == null) return;
            int usb = SelectedUsbHz();
            bool isWired = IsWiredSnap();
            bool hookOn = _previewMode || (_snap != null && _snap.HookActive);
            bool persistSup = _previewMode || (_snap != null && _snap.Sensor != null && _snap.Sensor.PersistSupported);
            string fwVer = _previewMode ? "1.13.00" : (_snap != null ? _snap.FirmwareVersion : "");
            int nativeHz = ViperTransport.DefaultScanHzForPolling(usb, isWired);

            string hint;
            if (!hookOn || !persistSup || !ViperTransport.IsPersistV7(fwVer))
            {
                hint = string.Format(
                    L("原厂/旧固件仅支持与回报率同档（{0}）；刷入 v1.13.00 固件后可自由选择更高刷新率。",
                      "Stock/legacy FW supports native {0} only; flash v1.13.00 to unlock higher refresh rates."),
                    FormatScanK(nativeHz));
            }
            else if (isWired)
            {
                hint = L("有线模式固定运行 Mode A (≥8K)，1K / 2K / 4K 已置灰；8K / 16K 可选，点「应用」后断电 ≥5 秒生效。",
                         "Wired mode always runs Mode A (>=8K), so 1K/2K/4K are disabled; 8K/16K available. Apply & power-cycle 5+s.");
            }
            else if (usb == 1000)
            {
                hint = L("1000 Hz 下 2K 已置灰（v1.13.00 固件未做 1K→2K 重定向）；1K / 4K / 8K / 16K 可选，点「应用」后断电 ≥5 秒生效。",
                         "2K disabled at 1000 Hz (FW v1.13.00 has no 1K->2K redirect); 1K/4K/8K/16K available. Apply & power-cycle 5+s.");
            }
            else if (usb == 2000)
            {
                hint = L("防呆：低于 2000 Hz 的 1K 已置灰；2K / 4K / 8K / 16K 可选，点「应用」后断电 ≥5 秒生效。",
                         "Guard: 1K (<2000 Hz) disabled; 2K/4K/8K/16K available. Apply & power-cycle 5+s.");
            }
            else if (usb == 4000)
            {
                hint = L("防呆：低于 4000 Hz 的 1K / 2K 已置灰；4K / 8K / 16K 可选，点「应用」后断电 ≥5 秒生效。",
                         "Guard: 1K/2K (<4000 Hz) disabled; 4K/8K/16K available. Apply & power-cycle 5+s.");
            }
            else
            {
                hint = L("防呆：低于 8000 Hz 的 1K / 2K / 4K 已置灰；8K / 16K 可选，点「应用」后断电 ≥5 秒生效。",
                         "Guard: 1K/2K/4K (<8000 Hz) disabled; 8K/16K available. Apply & power-cycle 5+s.");
            }
            _lblFpsHint.Text = hint;
            _tips.SetToolTip(_lblFpsHint, hint);
            _lblFpsHint.ForeColor = UiTheme.Dim;
        }

        void UpdateDpiRowsVisible()
        {
            for (int i = 0; i < 5; i++) _dpiRows[i].Visible = (i < _stageCount);
            bool anyActive = false;
            for (int i = 0; i < _stageCount; i++) if (_dpiRadios[i].Checked) anyActive = true;
            if (!anyActive) _dpiRadios[0].Checked = true;
            UpdateHeroKpi();
        }

        void UpdateDpiSplitUi()
        {
            for (int i = 0; i < 5; i++)
            {
                _dpiY[i].Enabled = _chkSplitXY.Checked;
                if (!_chkSplitXY.Checked) _dpiY[i].Value = _dpiX[i].Value;
            }
        }

        void SetStatus(string msg, Color color)
        {
            _lblStatus.Text = msg;
            _lblStatus.ForeColor = color;
            if (color == UiTheme.Err) ErrorReporter.Log("ERR", msg);
            else if (color == UiTheme.Warn) ErrorReporter.Log("WARN", msg);
        }

        static string BuildDevSignature(List<DeviceEntry> devs)
        {
            if (devs == null || devs.Count == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < devs.Count; i++)
                sb.Append(devs[i].Pid.ToString("X4")).Append('|').Append(devs[i].Path).Append(';');
            return sb.ToString();
        }

        void HandleUsbHotplug()
        {
            if (_previewMode || IsDisposed) return;
            var devs = ViperTransport.Discover();
            string sig = BuildDevSignature(devs);
            if (sig == _lastDevSignature) return;
            ErrorReporter.Log("INFO", "USB hotplug detected (Viper device topology changed), auto-refreshing...");
            RefreshDevices(false);
        }

        void RefreshDevices(bool autoSelect)
        {
            _loadingUi = true;
            _cmbDevices.Items.Clear();
            var devs = ViperTransport.Discover();
            _lastDevSignature = BuildDevSignature(devs);
            foreach (var d in devs) _cmbDevices.Items.Add(d);
            _loadingUi = false;

            if (devs.Count == 0)
            {
                _snap = new DeviceSnapshot();
                UpdateBadges();
                UpdateHeroKpi();
                SetStatus(_zh ? "未检测到 Razer Viper V4 Pro (00E5/00E6)，请检查连接后点「刷新」。" : "No Viper V4 Pro detected. Check USB/dongle and click Scan.", UiTheme.Warn);
                return;
            }
            _cmbDevices.SelectedIndex = 0;
            ConnectSelectedDevice();
        }

        void ConnectSelectedDevice()
        {
            var dev = _cmbDevices.SelectedItem as DeviceEntry;
            if (dev == null) return;
            if (!_transport.Open(dev))
            {
                SetStatus("无法打开设备 HID 接口", UiTheme.Err);
                return;
            }
            _fpsOverridePendingReboot = false;
            _fpsOverridePrevActualFps = 0;
            ReadSnapshotAndBind();
        }

        void ReadSnapshotAndBind()
        {
            SetStatus(_zh ? "正在读取设备板载与传感器状态..." : "Reading device and sensor snapshot...", UiTheme.Muted);
            Application.DoEvents();
            _snap = _transport.ReadFullSnapshot();
            string migrationNotice = null;
            if (!_previewMode && _snap.Connected && !string.IsNullOrEmpty(_snap.FirmwareVersion) && _snap.FirmwareVersion != "-")
            {
                var mig = ViperTransport.PlanFirmwareMigration(_prefs.LastSeenFwVersion, _snap.FirmwareVersion, _snap, _zh);
                if (mig.NeedCleanAndRewrite)
                {
                    bool migOk = _transport.ExecuteFirmwareMigration(mig);
                    ErrorReporter.Log(migOk ? "INFO" : "WARN", "FirmwareMigration(" + _prefs.LastSeenFwVersion + " -> " + _snap.FirmwareVersion + "): ok=" + migOk + " | " + mig.Reason);
                    if (migOk)
                    {
                        _prefs.LastSeenFwVersion = _snap.FirmwareVersion;
                        _prefs.Save();
                        _snap = _transport.ReadFullSnapshot();
                        migrationNotice = mig.Reason + L("\r\n\r\n建议立即拔掉 USB 线并将底部开关拨至 OFF 断电 ≥5 秒后重新开机，以确保新固件完全以干净状态运行。",
                            "\r\n\r\nPlease unplug USB and power-cycle bottom switch OFF for 5+ seconds so the new firmware boots cleanly.");
                    }
                }
                else if (_prefs.LastSeenFwVersion != _snap.FirmwareVersion)
                {
                    _prefs.LastSeenFwVersion = _snap.FirmwareVersion;
                    _prefs.Save();
                }
            }
            BindSnapshotToUi();
            UpdateBadges();
            CheckFirmwareUpdates(true);
            if (!string.IsNullOrEmpty(migrationNotice))
            {
                SetStatus("✓ " + L("已完成固件升级安全清槽迁移，请断电 ≥5 秒重启", "Safe 8B persistent slot migration complete — power-cycle OFF 5+s"), UiTheme.Warn);
                MessageBox.Show(this, migrationNotice, L("升级安全清槽迁移完成", "Upgrade Safety Migration Complete"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (_snap.Connected)
                SetStatus(_zh ? string.Format("已连接 Viper V4 Pro (0x{0:X4}) · FW {1} · {2}", _snap.Pid, _snap.FirmwareVersion, _snap.HookActive ? "Livehook 已就绪" : "原厂模式")
                              : string.Format("Connected Viper V4 Pro (0x{0:X4}) · FW {1}", _snap.Pid, _snap.FirmwareVersion), UiTheme.Accent);
            else
                SetStatus(_zh ? "当前无线接口鼠标侧未响应（可能处于休眠或已插 USB 线），请唤醒鼠标或切换至 00E5 有线接口。" : "Mouse interface did not respond (sleeping or on USB cable).", UiTheme.Warn);
        }

        void EmergencyClearPersistSlot()
        {
            if (_previewMode)
            {
                SetStatus(L("离线预览模式下不会执行硬件清槽（实机按 Ctrl+Shift+R 可紧急清空 8B 持久槽）。", "Preview mode — Ctrl+Shift+R emergency clears 8B Flash slot on live hardware."), UiTheme.Warn);
                return;
            }
            if (!_snap.Connected || !_snap.HookActive || !_snap.Sensor.PersistSupported)
            {
                SetStatus(L("当前未检测到支持持久槽的在线设备，无法执行紧急清槽。", "No online persistent-slot device detected."), UiTheme.Err);
                return;
            }
            bool ok = _transport.ClearPersistentSensor();
            if (ok) ReadSnapshotAndBind();
            string msg = ok
                ? L("✓ [Ctrl+Shift+R 紧急自救] 已清空板载 8B 高级设置持久槽！\r\n\r\n请立即拔掉 USB 线，将鼠标底部开关拨至 OFF 断电 ≥5 秒后重新开机，即可恢复纯原厂帧同步与默认传感器设置。",
                    "✓ [Ctrl+Shift+R Recovery] Cleared onboard 8B persistent slot!\r\n\r\nUnplug USB and switch bottom power OFF for 5+ seconds to restore stock state.")
                : L("✗ 紧急清槽失败，请改用有线直连或运行命令行：ViperConfig4.exe --clear-persist", "✗ Emergency clear failed. Connect USB or run: ViperConfig4.exe --clear-persist");
            SetStatus(ok ? L("✓ 紧急清槽成功，请拔线断电 ≥5 秒重启", "✓ Emergency clear succeeded — power-cycle OFF 5+s") : L("✗ 紧急清槽失败", "✗ Emergency clear failed"), ok ? UiTheme.Accent : UiTheme.Err);
            MessageBox.Show(this, msg, L("紧急自救 · 清空板载持久槽", "Emergency Recovery · Clear Persist"), MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        }

        void LoadPreviewData()
        {
            _snap = new DeviceSnapshot
            {
                Connected = true, Pid = 0x00E6, FirmwareVersion = "1.13.00", HookActive = true,
                BatteryPercent = 88, Charging = 0, PollingRateHz = 8000, ActiveStage = 2,
                LodAsymmetric = true, LodLift = 11, LodLand = 3, SleepSeconds = 300, LowBatteryPercent = 30,
                DynEnabled = false, DynMode = 3, DynThreshold = 0, RotationAngle = 0, CustomCurveValid = true,
                ButtonsValid = true, HasDongleLeds = true
            };
            _snap.DongleLeds = new byte[] { 1, 2, 3 };
            _snap.Stages.Add(new DpiStage { Index = 1, X = 800, Y = 800, Extra = 400 });
            _snap.Stages.Add(new DpiStage { Index = 2, X = 1600, Y = 1600, Extra = 800 });
            for (int i = 0; i < 250; i++) _snap.CustomCurve[i] = 1.0f;
            _snap.ButtonIds = new byte[] { 1, 2, 3, 4, 5, 96, 9, 10 };
            for (int i = 0; i < 8; i++)
            {
                _snap.ButtonRecords[0, i] = new byte[] { 0x01, 0x01, (byte)(i + 1), 0, 0, 0, 0 };
                _snap.ButtonRecords[1, i] = new byte[] { 0x01, 0x01, (byte)(i + 1), 0, 0, 0, 0 };
            }
            _snap.Sensor = new SensorTelemetry
            {
                Valid = true, ProductId = 0x5A, Reg0_07 = 0xE7, Reg0_0F = 0x01, Reg0_10 = 0x01,
                Reg0_40 = 0x83, Reg0_56 = 0x00, Reg5_44 = 0x04,
                Reg6_53 = 0x02, Reg6_57 = 0x64, Reg6_6B = 0x00, Reg7_42 = 0x32, Reg7_51 = 0x1C, Reg7_53 = 0x00,
                Reg7_7C = 0x02, Reg7_7D = 0x02, Reg12_4D = 0x02, Reg12_6B = 0x2F,
                Reg24_40 = 0x41, Reg24_41 = 0x11, Reg24_44 = 0x0A, Reg24_46 = 0x80, Reg24_54 = 0x02,
                PersistSupported = true, PersistActive = true
            };
            _cmbDevices.Items.Clear();
            _cmbDevices.Items.Add(L("HyperSpeed 无线 (00E6) · 预览", "HyperSpeed Wireless (00E6) · Preview"));
            _cmbDevices.SelectedIndex = 0;
            BindSnapshotToUi();
            UpdateBadges();
            CheckFirmwareUpdates(true);
            SetStatus(L("当前处于离线预览模式 (--preview)，不会向任何真实设备写入。", "Offline preview mode (--preview) — no hardware writes will occur."), UiTheme.Accent);
        }

        void UpdateBadges()
        {
            bool hasDongle = !string.IsNullOrEmpty(_snap.DongleVersion) && _snap.DongleVersion != "-";
            bool hasFw = !string.IsNullOrEmpty(_snap.FirmwareVersion) && _snap.FirmwareVersion != "-";
            _lblFwBadge.Text = hasFw
                ? string.Format(L("固件 v{0}", "FW v{0}"), _snap.FirmwareVersion)
                : L("固件 -", "FW -");
            if (_snap.HookActive)
            {
                _lblHookBadge.Text = _snap.Sensor.PersistSupported
                    ? string.Format(L("LIVEHOOK 持久 · 0x{0:X2}", "LIVEHOOK FLASH · 0x{0:X2}"), _snap.Sensor.ProductId)
                    : string.Format("LIVEHOOK · 0x{0:X2}", _snap.Sensor.ProductId);
                _lblHookBadge.BackColor = UiTheme.AccentSoft;
                _lblHookBadge.ForeColor = UiTheme.Accent;
            }
            else
            {
                _lblHookBadge.Text = _zh ? "原厂固件 (无 Hook)" : "Stock FW";
                _lblHookBadge.BackColor = UiTheme.Card2;
                _lblHookBadge.ForeColor = UiTheme.Muted;
            }
            // 使用纯中文/ASCII 电量文案（避免 Segoe UI 渲染 ⚡ Emoji 时 GDI 测宽偏小切掉半个字）
            if (_snap.BatteryPercent >= 0)
            {
                _lblBatBadge.Text = _snap.Charging == 1
                    ? string.Format(L("电量 {0}% 充电中", "BAT {0}% CHG"), _snap.BatteryPercent)
                    : string.Format(L("电量 {0}%", "BAT {0}%"), _snap.BatteryPercent);
            }
            else
            {
                _lblBatBadge.Text = L("电量 -", "BAT -");
            }
            SizeBadge(_lblFwBadge);
            SizeBadge(_lblBatBadge);
            SizeBadge(_lblHookBadge);
            RelayoutHeroBar();

            if (_lblFwCurBig != null)
            {
                string kind = !_snap.Connected ? L("未连接", "Offline") :
                    (_snap.Sensor.PersistSupported ? L("Livehook 掉电持久化版", "Livehook Persistent Flash") :
                    (_snap.HookActive ? L("Livehook 实时版", "Livehook Live") : L("原厂固件", "Stock Firmware")));
                _lblFwCurBig.Text = _snap.Connected
                    ? string.Format(L("鼠标当前版本：v{0}  ({1})", "Mouse FW: v{0}  ({1})"), _snap.FirmwareVersion, kind)
                    : L("鼠标当前版本：未检测到在线鼠标", "Mouse FW: No online mouse detected");
                _lblFwDongle.Text = hasDongle ? (L("接收器固件：v", "Dongle FW: v") + _snap.DongleVersion) : L("接收器固件：USB 有线模式", "Dongle FW: USB Wired");
                _lblFwConnHint.Text = _snap.Connected
                    ? string.Format(L("当前通道：PID 0x{0:X4} ({1})  |  传感器芯片：0x{2:X2}  |  轮询率：{3} Hz",
                                      "Link: PID 0x{0:X4} ({1})  |  Sensor ID: 0x{2:X2}  |  Polling: {3} Hz"),
                        _snap.Pid, _snap.Pid == 0x00E5 ? L("USB 有线 · 可直接刷写/回滚", "USB Wired · Ready to flash") : L("无线模式 · 刷写需先插 USB 线", "Wireless · Plug USB to flash"),
                        _snap.Sensor.Valid ? _snap.Sensor.ProductId : (byte)0, _snap.PollingRateHz)
                    : L("请连接 Viper V4 Pro 后点击右上角「刷新」读取实时固件版本。", "Connect Viper V4 Pro and click Scan to read live firmware version.");
            }
            UpdateHeroKpi();
        }

        void BindSnapshotToUi()
        {
            _loadingUi = true;
            try
            {
                _selectedRate = _snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000;
                _selectedScanHz = HwScanHz();
                HighlightRateButtons();

                _stageCount = Math.Max(1, Math.Min(5, _snap.Stages.Count));
                bool split = false;
                bool anyFineStep = false;
                for (int i = 0; i < _snap.Stages.Count && i < 5; i++)
                {
                    _dpiX[i].Value = Math.Max(100, Math.Min(50000, _snap.Stages[i].X));
                    _dpiY[i].Value = Math.Max(100, Math.Min(50000, _snap.Stages[i].Y));
                    if (_snap.Stages[i].X != _snap.Stages[i].Y) split = true;
                    if ((_snap.Stages[i].X % 50) != 0 || (_snap.Stages[i].Y % 50) != 0) anyFineStep = true;
                    _dpiRadios[i].Checked = (_snap.ActiveStage == i + 1);
                }
                _chkSplitXY.Checked = split;
                if (_chkDpiStep1 != null && anyFineStep) _chkDpiStep1.Checked = true;
                UpdateDpiRowsVisible();
                UpdateDpiSplitUi();

                _radLodAsym.Checked = _snap.LodAsymmetric;
                _radLodSym.Checked = !_snap.LodAsymmetric;
                _cmbLodPreset.SelectedIndex = Math.Max(0, Math.Min(2, _snap.LodPreset));
                _sldLodLift.SetValueImmediate(Math.Max(2, Math.Min(26, _snap.LodLift)));
                _sldLodLand.SetValueImmediate(Math.Max(1, Math.Min(_sldLodLift.Value - 1, _snap.LodLand)));
                _lblLodLiftVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLift.Value, 0.8 + (_sldLodLift.Value - 1) * 0.088);
                _lblLodLandVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLand.Value, 0.8 + (_sldLodLand.Value - 1) * 0.088);

                _numSleep.Value = Math.Max(0, Math.Min(65535, _snap.SleepSeconds));
                _numLowBat.Value = Math.Max(5, Math.Min(100, _snap.LowBatteryPercent));

                for (int i = 0; i < 3; i++)
                {
                    _cmbLeds[i].Enabled = _snap.HasDongleLeds;
                    int rawMode = (int)_snap.DongleLeds[i];
                    _cmbLeds[i].Tag = rawMode;
                    if (rawMode >= 0 && rawMode <= 4)
                        _cmbLeds[i].SelectedIndex = rawMode;
                    else
                        _cmbLeds[i].SelectedIndex = -1; // 保留未知原始值，不强行伪装成「4 · 电量警告」
                    _cmbLeds[i].Invalidate();
                }
                _cardLed.CardSubtitle = _snap.HasDongleLeds
                    ? L("无线接收器已在线，可分别独立设置 3 颗 LED", "Wireless dongle online — configure all 3 LEDs independently")
                    : L("当前为 USB 有线模式，接无线接收器 (00E6) 时自动激活", "USB wired mode — active when connected via 00E6 wireless dongle");
                _cardLed.SubtitleColor = _snap.HasDongleLeds ? UiTheme.Accent : UiTheme.Warn;
                _cardLed.Invalidate();

                _sldAngle.SetValueImmediate(Math.Max(-44, Math.Min(44, _snap.RotationAngle)));
                _lblAngleVal.Text = (_sldAngle.Value > 0 ? "+" : "") + _sldAngle.Value + "°";
                _chkDynEn.Checked = _snap.DynEnabled;
                _cmbDynMode.SelectedIndex = Math.Max(0, Math.Min(3, _snap.DynMode));
                _numDynThresh.Value = Math.Max(0, Math.Min(250, _snap.DynThreshold));
                _curveCanvas.LoadFrom250(_snap.CustomCurve);
                _curveCanvas.Interactive = (_cmbDynMode.SelectedIndex == 3);

                var t = _snap.Sensor;
                _lblSensorMode.Text = t.ModeSummary(_zh, _snap.PollingRateHz);
                _lblSensorMode.ForeColor = (t.Valid && t.Reg24_40 == 0x00 && t.Reg24_46 == 0x00)
                    ? UiTheme.Warn
                    : (t.Valid && t.Reg24_41 == 0x10 ? UiTheme.Cyan : UiTheme.Accent);
                _lblSensorRegs.Text = t.Valid
                    ? (t.LiveSpiRead
                        ? string.Format(L("[实时SPI] PID:0x{0:X2} | SQUAL:0x{1:X2} | b24:40/41/46:{2:X2}/{3:X2}/{4:X2} | b6:53:{5:X2} | 平滑:{6:X2}/{7:X2} | b0:40:{8:X2}",
                                          "[Live SPI] PID:0x{0:X2} | SQUAL:0x{1:X2} | b24:40/41/46:{2:X2}/{3:X2}/{4:X2} | b6:53:{5:X2} | Smooth:{6:X2}/{7:X2} | b0:40:{8:X2}"),
                            t.ProductId, t.Reg0_07, t.Reg24_40, t.Reg24_41, t.Reg24_46, t.Reg6_53, t.Reg12_4D, t.Reg24_54, t.Reg0_40)
                        : string.Format(L("[零干扰RAM] 持久:{0} | flags:0x{1:X2} | 死区:{2} | 平滑:{3:X2}/{4:X2} | FPS:{5}（点击右侧读取实时 SPI）",
                                          "[Zero-SPI RAM] Active:{0} | flags:0x{1:X2} | DZ:{2} | Smooth:{3:X2}/{4:X2} | FPS:{5}"),
                            t.PersistActive ? "ON" : "Stock", t.PersistFlags, t.DeadzoneRaw, t.Reg12_4D, t.Reg24_54, t.PersistFpsOverride))
                    : L("需要刷入 Livehook 固件 (v1.05.00+) 才可读取传感器内部寄存器", "Livehook firmware (v1.05.00+) required to read sensor registers");

                bool hookOn = _snap.HookActive && t.Valid;
                int activePreset = hookOn ? t.ActiveQuickPresetIndex() : -1;
                for (int i = 0; i < 4; i++)
                {
                    if (_presetBtns[i] != null)
                    {
                        _presetBtns[i].Enabled = hookOn;
                        _presetBtns[i].IsActive = (i == activePreset);
                        _presetBtns[i].Invalidate();
                    }
                }
                bool isV7 = ViperTransport.IsPersistV7(_snap.FirmwareVersion);
                if (!hookOn)
                {
                    _lblHookNotice.Text = L("未检测到 Livehook，以下高级传感器控制已安全锁定", "Livehook not detected — advanced sensor controls are safely locked");
                    _lblHookNotice.ForeColor = UiTheme.Warn;
                }
                else if (isV7)
                {
                    _lblHookNotice.Text = L("✓ v1.07.00+ 全量掉电持久化已就绪（含死区、落地平滑、帧同步与 16K）", "✓ v1.07.00+ full Flash persistence active (incl. Frame Sync & 16K)");
                    _lblHookNotice.ForeColor = UiTheme.Accent;
                }
                else if (t.PersistSupported)
                {
                    _lblHookNotice.Text = L("✓ v1.06.00 已支持死区/平滑掉电持久化（升级 v1.07.00+ 支持帧同步与 16K 持久）", "✓ v1.06.00 Flash persistence ready (update to v1.07.00+ to persist Sync/16K)");
                    _lblHookNotice.ForeColor = UiTheme.Accent;
                }
                else
                {
                    _lblHookNotice.Text = L("当前为 v1.05.00 临时模式（刷入 v1.07.00+ 即可支持全量断电持久化）", "v1.05.00 live RAM mode (update to v1.07.00+ for Flash persistence)");
                    _lblHookNotice.ForeColor = UiTheme.Warn;
                }
                _chkDisableRest.Enabled = _chkAngleSnap.Enabled = _chkDownshift.Enabled =
                    _sldDeadzone.Enabled = _sldLanding.Enabled = _btnRestoreSensor.Enabled =
                    _tglFrameSync.Enabled = _btnDbgRead.Enabled = _chkDbgUnlockWrite.Enabled = hookOn;
                _btnDbgWrite.Enabled = hookOn && _chkDbgUnlockWrite.Checked;

                if (hookOn)
                {
                    int actFps = t.ActualSensorFps();
                    UpdateFrameSyncControlsState();

                    _chkDisableRest.Checked = t.DisableRest;
                    _chkAngleSnap.Checked = (t.AngleSnapping == 1);
                    _chkDownshift.Checked = t.CpiDownshift;
                    int dz = Math.Max(0, Math.Min(63, t.DeadzoneRaw));
                    int lv = RegsToLandingSlider(t.Reg12_4D, t.Reg24_54);
                    if (_animateSensorSlidersOnce)
                    {
                        _animateSensorSlidersOnce = false;
                        _sldDeadzone.Value = dz;
                        _sldLanding.Value = lv;
                    }
                    else
                    {
                        _sldDeadzone.SetValueImmediate(dz);
                        _sldLanding.SetValueImmediate(lv);
                    }
                    _lblDzVal.Text = DescribeDeadzone(dz, _zh);
                    _lblLandVal.Text = DescribeLanding(lv, _zh);

                    _selectedFpsMode = (isV7 && t.PersistActive) ? t.PersistFpsOverride : (byte)0;
                    int cmpUsb = _snap.PollingRateHz > 0 ? _snap.PollingRateHz : 0;
                    string cmpScan = FormatScanK(actFps > 0 ? actFps : HwScanHz());
                    string cmpSync = t.FrameSyncEnabled ? L("帧同步开", "Frame Sync ON") : L("异步", "Async");
                    _lblFpsCompare.Text = (cmpUsb > 0)
                        ? string.Format(L("{0} Hz + {1} 刷新率 · {2}", "{0} Hz + {1} Refresh · {2}"), cmpUsb, cmpScan, cmpSync)
                        : string.Format(L("{0} 刷新率 · {1}", "{0} Refresh · {1}"), cmpScan, cmpSync);
                }
                else
                {
                    _tglOc16k.Enabled = false;
                    _lblFsPersist.Text = _lbl16kPersist.Text = "";
                    HighlightFpsButtons(false, 0);
                    _lblFpsCompare.Text = "";
                }
                UpdateSideBySideRegUi(null);

                _lvButtons.Items.Clear();
                if (_snap.ButtonsValid)
                {
                    string[] names = _zh
                        ? new[] { "左键", "右键", "中键", "后退侧键", "前进侧键", "DPI 键", "滚轮上", "滚轮下" }
                        : new[] { "Left Click", "Right Click", "Middle Click", "Side Back", "Side Forward", "DPI Button", "Scroll Up", "Scroll Down" };
                    for (int i = 0; i < 8; i++)
                    {
                        var it = new ListViewItem(_snap.ButtonIds[i].ToString());
                        it.SubItems.Add(i < names.Length ? names[i] : "Btn");
                        it.SubItems.Add(BitConverter.ToString(_snap.ButtonRecords[0, i]));
                        it.SubItems.Add(BitConverter.ToString(_snap.ButtonRecords[1, i]));
                        _lvButtons.Items.Add(it);
                    }
                }
            }
            finally { _loadingUi = false; }
            BindButtonsToUi();
            UpdateMatcherUi();
            UpdateHeroKpi();
        }

        void UpdateHistoryButtons()
        {
            _btnUndo.Enabled = _undoStack.Count > 0;
            _btnRedo.Enabled = _redoStack.Count > 0;
            _btnUndo.Text = _undoStack.Count > 0 ? string.Format("↩ 撤销({0})", _undoStack.Count) : (_zh ? "↩ 撤销" : "↩ Undo");
            _btnRedo.Text = _redoStack.Count > 0 ? string.Format("↪ 重做({0})", _redoStack.Count) : (_zh ? "↪ 重做" : "↪ Redo");
        }

        void PushHistory(string desc, DeviceSnapshot before, DeviceSnapshot after)
        {
            _undoStack.Push(new HistoryItem { Desc = desc, Before = before, After = after });
            _redoStack.Clear();
            UpdateHistoryButtons();
        }

        void PerformUndo()
        {
            if (_undoStack.Count == 0 || _previewMode || !_snap.Connected) return;
            var item = _undoStack.Pop();
            string sum;
            bool ok = _transport.ApplySnapshotDiff(_snap, item.Before, out sum);
            _redoStack.Push(item);
            ReadSnapshotAndBind();
            UpdateHistoryButtons();
            SetStatus((ok ? "↩ 已撤销：" : "⚠ 撤销部分失败：") + item.Desc + " (" + sum + ")", ok ? UiTheme.Accent : UiTheme.Warn);
        }

        void PerformRedo()
        {
            if (_redoStack.Count == 0 || _previewMode || !_snap.Connected) return;
            var item = _redoStack.Pop();
            string sum;
            bool ok = _transport.ApplySnapshotDiff(_snap, item.After, out sum);
            _undoStack.Push(item);
            ReadSnapshotAndBind();
            UpdateHistoryButtons();
            SetStatus((ok ? "↪ 已重做：" : "⚠ 重做部分失败：") + item.Desc + " (" + sum + ")", ok ? UiTheme.Accent : UiTheme.Warn);
        }

        void ApplyCurrentPage()
        {
            if (_previewMode) { SetStatus("离线预览模式下不会写入设备。", UiTheme.Warn); return; }
            if (!_snap.Connected) { SetStatus("设备未就绪，请先刷新连接。", UiTheme.Err); return; }

            var beforeSnap = _snap.Clone();
            var log = new List<string>();
            bool allOk = true;

            if (_currentTab == 0 || _currentTab == 1)
            {
                int targetUsbHz = SelectedUsbHz();
                int targetScanHz = _selectedScanHz;
                bool isWired = IsWiredSnap();
                // 照搬 v1.09 写入前兜底防呆：如果目标传感器刷新率在新回报率下不合法（例如低于新回报率），自动改为同档再下发！
                string scanRej;
                if (!ViperTransport.IsSensorRefreshAllowed(targetUsbHz, targetScanHz, isWired, _snap.HookActive, _snap.Sensor != null && _snap.Sensor.PersistSupported, _snap.FirmwareVersion, _zh, out scanRej))
                {
                    targetScanHz = ViperTransport.DefaultScanHzForPolling(targetUsbHz, isWired);
                    _selectedScanHz = targetScanHz;
                    log.Add(string.Format(L("FPS防呆:已改为{0}", "FPS-Guard:{0}"), FormatScanK(targetScanHz)));
                }
                byte targetFpsOv;
                bool want16k;
                ViperTransport.ResolveSensorWriteParams(targetUsbHz, targetScanHz, isWired, out targetFpsOv, out want16k);
                bool wantFsOff = _snap.HookActive && !_tglFrameSync.Checked;
                if (wantFsOff)
                {
                    string fsRej;
                    if (!ViperTransport.CanDisableFrameSync(targetUsbHz, want16k, _snap.HookActive, _snap.Sensor.PersistSupported, _snap.FirmwareVersion, _zh, out fsRej))
                    {
                        SetStatus("⚠ " + fsRej, UiTheme.Warn);
                        MessageBox.Show(this, fsRej, L("当前固件不支持该组合", "Unsupported on Current Firmware"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        wantFsOff = false;
                        _tglFrameSync.SetCheckedSilent(true);
                    }
                }

                bool rateChanged = (targetUsbHz != _snap.PollingRateHz);
                if (rateChanged)
                {
                    bool ok = _transport.SetPollingRate(targetUsbHz);
                    allOk &= ok; log.Add(L("回报率:", "Polling:") + (ok ? "OK" : "FAIL"));
                    if (ok) { _fpsOverridePendingReboot = false; _fpsOverridePrevActualFps = 0; }
                }
                var stages = new List<DpiStage>();
                int act = 1;
                for (int i = 0; i < _stageCount; i++)
                {
                    if (_dpiRadios[i].Checked) act = i + 1;
                    ushort ex = (i < _snap.Stages.Count) ? _snap.Stages[i].Extra : (ushort)0;
                    stages.Add(new DpiStage { Index = i + 1, X = (int)_dpiX[i].Value, Y = (int)_dpiY[i].Value, Extra = ex });
                }
                bool dpiChanged = (act != _snap.ActiveStage) || (stages.Count != _snap.Stages.Count);
                if (!dpiChanged)
                {
                    for (int i = 0; i < stages.Count; i++)
                    {
                        if (stages[i].X != _snap.Stages[i].X || stages[i].Y != _snap.Stages[i].Y)
                        {
                            dpiChanged = true;
                            break;
                        }
                    }
                }
                if (dpiChanged)
                {
                    bool dok = _transport.SetDpiStages(stages, act);
                    allOk &= dok; log.Add("DPI:" + (dok ? "OK" : "FAIL"));
                }

                // LOD 仅在真正改动时才写入，避免每次点「应用」无条件发原厂 Class 11 命令扰动传感器锁相
                bool wantAsym = _radLodAsym.Checked;
                bool lodChanged = (wantAsym != _snap.LodAsymmetric) ||
                    (wantAsym ? (_sldLodLift.Value != _snap.LodLift || _sldLodLand.Value != _snap.LodLand)
                              : (_cmbLodPreset.SelectedIndex != _snap.LodPreset));
                if (lodChanged)
                {
                    bool lok = _transport.SetLod(wantAsym, _cmbLodPreset.SelectedIndex, _sldLodLift.Value, _sldLodLand.Value);
                    allOk &= lok; log.Add("LOD:" + (lok ? "OK" : "FAIL"));
                }

                if ((int)_numSleep.Value != _snap.SleepSeconds)
                {
                    bool sok = _transport.SetSleep((int)_numSleep.Value);
                    allOk &= sok; log.Add("休眠:" + (sok ? "OK" : "FAIL"));
                }
                if ((int)_numLowBat.Value != _snap.LowBatteryPercent)
                {
                    bool bok = _transport.SetLowBattery((int)_numLowBat.Value);
                    allOk &= bok; log.Add("低电:" + (bok ? "OK" : "FAIL"));
                }
                if (_snap.HasDongleLeds)
                {
                    int sel0 = _cmbLeds[0].SelectedIndex;
                    int sel1 = _cmbLeds[1].SelectedIndex;
                    int sel2 = _cmbLeds[2].SelectedIndex;
                    byte target0 = (sel0 >= 0 && sel0 <= 4) ? (byte)sel0 : _snap.DongleLeds[0];
                    byte target1 = (sel1 >= 0 && sel1 <= 4) ? (byte)sel1 : _snap.DongleLeds[1];
                    byte target2 = (sel2 >= 0 && sel2 <= 4) ? (byte)sel2 : _snap.DongleLeds[2];
                    // 仅当用户确实修改了接收器 LED 选项时才下发写入，避免改 DPI/回报率时误刷灯光！
                    bool ledChanged = (target0 != _snap.DongleLeds[0]) || (target1 != _snap.DongleLeds[1]) || (target2 != _snap.DongleLeds[2]);
                    if (ledChanged)
                    {
                        bool ledOk = _transport.SetDongleLeds(target0, target1, target2);
                        allOk &= ledOk; log.Add("LED:" + (ledOk ? "OK" : "FAIL"));
                    }
                }
                bool sensorWriteDone = false;
                bool needPowerCycleHint = false;
                if (_snap.HookActive)
                {
                    byte dz = (byte)Math.Max(0, Math.Min(63, _sldDeadzone.Value));
                    byte landA, landB;
                    LandingSliderToRegs(_sldLanding.Value, out landA, out landB);
                    bool supports16kAsync = ViperTransport.Is16KAsyncFirmware(_snap.FirmwareVersion);
                    bool fsOff = wantFsOff;
                    bool oc16k = want16k;
                    byte fpsOv = targetFpsOv;
                    var st = _snap.Sensor;
                    bool cur16kAny = st.Is16KActive || st.Is16KAsyncActive || st.PersistOc16K;
                    bool curFsOff = !st.FrameSyncEnabled || st.PersistFrameSyncOff;
                    bool sensorChanged = !st.Valid ||
                        _chkDisableRest.Checked != st.DisableRest ||
                        _chkAngleSnap.Checked != (st.AngleSnapping == 1) ||
                        _chkDownshift.Checked != st.CpiDownshift ||
                        dz != (byte)st.DeadzoneRaw ||
                        landA != st.Reg12_4D || landB != st.Reg24_54 ||
                        fsOff != curFsOff || oc16k != cur16kAny || st.PersistFpsOverride != fpsOv;
                    if (sensorChanged)
                    {
                        sensorWriteDone = true;
                        if (fsOff != curFsOff || oc16k != cur16kAny || st.PersistFpsOverride != fpsOv || rateChanged) needPowerCycleHint = true;
                        if (_snap.Sensor.PersistSupported)
                        {
                            bool ok = (fsOff && oc16k && supports16kAsync)
                                ? _transport.WritePersistentSensor16KAsync(_chkDisableRest.Checked, _chkAngleSnap.Checked, _chkDownshift.Checked, dz, landA, landB, fpsOv)
                                : _transport.WritePersistentSensor(_chkDisableRest.Checked, _chkAngleSnap.Checked, _chkDownshift.Checked, dz, landA, landB, oc16k, fsOff, fpsOv);
                            allOk &= ok;
                            log.Add(ok ? "传感器持久化:OK" : "传感器持久化:FAIL");
                        }
                        else
                        {
                            bool ok1 = _transport.SpiModifyBits(0, 0x40, 0x80, _chkDisableRest.Checked ? (byte)0x80 : (byte)0x00);
                            bool ok2 = _transport.SpiWriteVerified(0, 0x56, _chkAngleSnap.Checked ? (byte)0x0D : (byte)0x00);
                            bool ok3 = _transport.SpiModifyBits(5, 0x44, 0x40, _chkDownshift.Checked ? (byte)0x40 : (byte)0x00);
                            bool ok4 = _transport.SpiModifyBits(6, 0x6B, 0x3F, dz);
                            bool ok5 = _transport.WriteLandingSmoothing(landA, landB);
                            allOk &= ok1 && ok2 && ok3 && ok4 && ok5;
                            log.Add("传感器:" + ((ok1 && ok2 && ok3 && ok4 && ok5) ? "OK" : "PARTIAL"));
                        }
                    }
                }

                // 仅做纯只读锁相健康检查，绝不在运行中切档重训；涉及异步/16K/LOD 变动统一提示断电 ≥5 秒重启生效
                bool touchedSensor = lodChanged || dpiChanged || sensorWriteDone;
                if (needPowerCycleHint || (touchedSensor && lodChanged))
                {
                    log.Add(L("请拔线并将底部开关拨至 OFF 断电 ≥5 秒重启生效", "Unplug USB & power-cycle OFF 5+s to take effect"));
                }
                else if (touchedSensor && _snap.HookActive && _snap.Sensor != null && !wantFsOff)
                {
                    int desiredFps = want16k ? 16000 : (targetFpsOv > 0 ? ViperTransport.FpsModeToHz(targetFpsOv) : targetUsbHz);
                    string lockNote;
                    bool lockOk = _transport.CheckLockHealthy(targetUsbHz, desiredFps, desiredFps, out lockNote, _zh);
                    if (!lockOk)
                    {
                        log.Add(L("建议断电 5 秒以上重启后生效（刷新锁相）", "Power-cycle OFF 5+ seconds to take effect (refresh phase lock)"));
                    }
                    else if (!string.IsNullOrEmpty(lockNote))
                    {
                        log.Add(lockNote);
                    }
                }
            }
            else if (_currentTab == 2)
            {
                bool angleChanged = (_sldAngle.Value != _snap.RotationAngle);
                bool dynChanged = (_chkDynEn.Checked != _snap.DynEnabled) ||
                                  (_cmbDynMode.SelectedIndex != _snap.DynMode) ||
                                  ((int)_numDynThresh.Value != _snap.DynThreshold);
                bool curveWrite = (_cmbDynMode.SelectedIndex == 3);

                if (angleChanged)
                {
                    bool aok = _transport.SetRotationAngle(_sldAngle.Value);
                    allOk &= aok; log.Add("角度:" + (aok ? "OK" : "FAIL"));
                }

                if (dynChanged)
                {
                    bool dok = _transport.SetDynSensitivity(_chkDynEn.Checked, _cmbDynMode.SelectedIndex, (int)_numDynThresh.Value);
                    allOk &= dok; log.Add("动态灵敏度:" + (dok ? "OK" : "FAIL"));
                }

                if (curveWrite)
                {
                    bool cok = _transport.WriteCustomCurve(_curveCanvas.ExportTo250());
                    allOk &= cok; log.Add("自定义曲线:" + (cok ? "OK" : "FAIL"));
                }
            }
            else if (_currentTab == 3)
            {
                SaveSixButtonsToMouse();
                return;
            }

            ReadSnapshotAndBind();
            MarkDirty(false);
            if (allOk) PushHistory(string.Join(" ", log), beforeSnap, _snap.Clone());
            SetStatus((allOk ? "✓ 已应用并读回校验（可 Ctrl+Z 撤销）：" : "⚠ 部分项目未通过：") + string.Join("  ", log), allOk ? UiTheme.Accent : UiTheme.Warn);
        }

        // 全五档帧同步状态管理（v1.13.00+ 全五档自由开关；旧固件按能力分级锁定并引导升级）
        void UpdateFrameSyncControlsState()
        {
            if (_tglFrameSync == null || _lblFsPersist == null) return;
            bool hookOn = _snap != null && _snap.Connected && _snap.HookActive && _snap.Sensor != null && _snap.Sensor.Valid;
            if (!hookOn)
            {
                _tglFrameSync.SetCheckedSilent(true);
                _tglFrameSync.Enabled = false;
                _lblFsPersist.Text = L("未连接或原厂固件：帧同步保持开启（刷 v1.13.00 固件后可自由开关）。",
                    "Offline or stock FW: Frame Sync stays ON (flash v1.13.00 to toggle).");
                _lblFsPersist.ForeColor = UiTheme.Muted;
                return;
            }
            var t = _snap.Sensor;
            int targetUsbHz = SelectedUsbHz();
            bool want16k = SelectedWants16K();
            string tierTag = string.Format(L("{0} Hz + {1} 刷新率", "{0} Hz + {1} refresh"), targetUsbHz, FormatScanK(_selectedScanHz));
            string rej;
            bool canDisableFs = ViperTransport.CanDisableFrameSync(targetUsbHz, want16k, _snap.HookActive, t.PersistSupported, _snap.FirmwareVersion, _zh, out rej);

            bool fsOn = !t.PersistFrameSyncOff && t.FrameSyncEnabled;
            if (!canDisableFs)
            {
                _tglFrameSync.SetCheckedSilent(true);
                _tglFrameSync.Enabled = false;
                _lblFsPersist.Text = "⚠ " + rej;
                _lblFsPersist.ForeColor = UiTheme.Warn;
                return;
            }

            _tglFrameSync.SetCheckedSilent(fsOn);
            _tglFrameSync.Enabled = true;

            if (!fsOn)
            {
                _lblFsPersist.Text = string.Format(
                    L("{0} · 帧同步关（卡死时按 Ctrl+Shift+R 恢复）",
                      "{0} · Frame Sync OFF (Ctrl+Shift+R to recover if stuck)"),
                    tierTag);
                _lblFsPersist.ForeColor = want16k ? UiTheme.Cyan : UiTheme.Warn;
            }
            else
            {
                _lblFsPersist.Text = string.Format(
                    L("{0} · 帧同步开", "{0} · Frame Sync ON"),
                    tierTag);
                _lblFsPersist.ForeColor = UiTheme.Accent;
            }
        }

        void HighlightFpsButtons(bool enabled, int actualFps)
        {
            int[] fpsMap = new int[] { 0, 2000, 4000, 8000, 16000 };
            int hwRate = _snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000;
            int curRate = _selectedRate > 0 ? _selectedRate : hwRate;
            for (int i = 1; i <= 4; i++)
            {
                if (_fpsBtns[i] == null) continue;
                // Bug ③：独立传感器 FPS 仅在 USB 回报率等于 8K 时可选（且不得低于当前回报率）
                bool allowed = enabled && ViperTransport.IsIndependentFpsAllowed(curRate, (byte)i);
                bool isLive = (actualFps == fpsMap[i]);
                _fpsBtns[i].Enabled = allowed;
                if (isLive && allowed)
                {
                    _fpsBtns[i].BackColor = (i == 4) ? UiTheme.CyanSoft : UiTheme.AccentSoft;
                    _fpsBtns[i].ForeColor = (i == 4) ? UiTheme.Cyan : UiTheme.Accent;
                    _fpsBtns[i].FlatAppearance.BorderColor = (i == 4) ? UiTheme.Cyan : UiTheme.Accent;
                }
                else
                {
                    _fpsBtns[i].BackColor = allowed ? UiTheme.Bg : Color.FromArgb(13, 19, 31);
                    _fpsBtns[i].ForeColor = allowed ? UiTheme.Muted : Color.FromArgb(62, 76, 98);
                    _fpsBtns[i].FlatAppearance.BorderColor = UiTheme.Border;
                }
            }
            if (_fpsBtns[0] != null)
            {
                bool isLocked = enabled && (_selectedFpsMode != 0);
                _fpsBtns[0].Enabled = isLocked;
                _fpsBtns[0].BackColor = isLocked ? UiTheme.WarnSoft : UiTheme.Bg;
                _fpsBtns[0].ForeColor = isLocked ? UiTheme.Warn : UiTheme.Dim;
                _fpsBtns[0].FlatAppearance.BorderColor = isLocked ? UiTheme.Warn : UiTheme.Border;
            }
            UpdateRateHint();
        }

        void OnSensorFpsClick(byte fpsMode)
        {
            if (_presetBusy) return;
            int targetRate = ((_currentTab == 0 || _currentTab == 1) && _selectedRate > 0) ? _selectedRate : (_snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000);
            int targetFps = ViperTransport.FpsModeToHz(fpsMode);
            if (!ViperTransport.IsIndependentFpsAllowed(targetRate, fpsMode))
            {
                SetStatus(string.Format(
                    L("⚠ 防呆拦截：传感器刷新率 ({0}) 不能用于当前回报率 ({1} Hz)，请选择不低于当前回报率且固件支持的档位！",
                      "⚠ Blocked: Sensor refresh ({0}) is not allowed at {1} Hz polling; pick a supported tier >= polling rate!"),
                    targetFps > 0 ? (targetFps / 1000) + "K" : (targetRate / 1000) + "K", targetRate), UiTheme.Warn);
                return;
            }
            if (_previewMode)
            {
                _selectedFpsMode = fpsMode;
                int[] map = { 8000, 2000, 4000, 8000, 16000 };
                HighlightFpsButtons(true, map[fpsMode]);
                _lblFpsCompare.Text = string.Format(L("实时：USB {0}Hz → 传感器 {1} FPS", "Live: USB {0}Hz → {1} FPS"), _snap.PollingRateHz, map[fpsMode]);
                UpdateHeroKpi();
                return;
            }
            if (!_snap.Connected || !_snap.HookActive) return;
            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            var beforeSnap = _snap.Clone();
            SetStatus(L("正在将独立传感器内部 FPS 写入板载 Flash...", "Saving independent sensor FPS to Flash..."), UiTheme.Warn);
            Application.DoEvents();
            try
            {
                if ((_currentTab == 0 || _currentTab == 1) && _selectedRate > 0 && _selectedRate <= 8000 && _selectedRate != _snap.PollingRateHz)
                {
                    if (!_transport.SetPollingRate(_selectedRate))
                    {
                        SetStatus(L("⚠ 切换 USB 轮询率失败，已中止传感器 FPS 修改以防参数倒挂。", "⚠ Polling rate switch failed; aborted FPS change to prevent mismatch."), UiTheme.Err);
                        return;
                    }
                    System.Threading.Thread.Sleep(160);
                    _snap.PollingRateHz = _selectedRate;
                }
                int prevActualFps = (_snap.Sensor != null && _snap.Sensor.Valid && _snap.Sensor.ActualSensorFps() > 0)
                    ? _snap.Sensor.ActualSensorFps()
                    : (_snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000);
                string detail;
                bool ok = _transport.ApplySensorFpsOverride(_snap, fpsMode, _zh, out detail);
                if (ok)
                {
                    // ApplySensorFpsOverride 仅落盘 Flash，需断电 5 秒重启生效；记录重启前实际档位防 LockCheck 误报
                    _fpsOverridePendingReboot = true;
                    _fpsOverridePrevActualFps = prevActualFps;
                }
                ReadSnapshotAndBind();
                if (ok) PushHistory("传感器 FPS", beforeSnap, _snap.Clone());
                SetStatus((ok ? "✓ " : "⚠ ") + detail, ok ? UiTheme.Accent : UiTheme.Err);
            }
            finally
            {
                Cursor = Cursors.Default;
                _presetBusy = false;
            }
        }

        void OnFrameSyncOr16KToggled()
        {
            if (_presetBusy) return;
            int targetUsbHz = SelectedUsbHz();
            byte targetFpsOv;
            bool want16k;
            ViperTransport.ResolveSensorWriteParams(targetUsbHz, _selectedScanHz, IsWiredSnap(), out targetFpsOv, out want16k);
            bool fsOn = _tglFrameSync.Checked;
            bool supports16kAsync = ViperTransport.Is16KAsyncFirmware(_snap.FirmwareVersion);

            if (!fsOn)
            {
                string rej;
                if (!ViperTransport.CanDisableFrameSync(targetUsbHz, want16k, _snap.HookActive, _snap.Sensor != null && _snap.Sensor.PersistSupported, _snap.FirmwareVersion, _zh, out rej))
                {
                    UpdateFrameSyncControlsState();
                    SetStatus("✗ " + rej, UiTheme.Warn);
                    MessageBox.Show(this, rej, L("当前固件不支持", "Unsupported on Current Firmware"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            if (_previewMode)
            {
                if (_snap != null && _snap.Sensor != null)
                {
                    _snap.PollingRateHz = targetUsbHz;
                    _snap.Sensor.PersistActive = true;
                    _snap.Sensor.PersistFpsOverride = targetFpsOv;
                    byte pf = (byte)(_snap.Sensor.PersistFlags & ~0x18);
                    if (!fsOn) pf |= 0x10;
                    if (want16k) pf |= 0x08;
                    _snap.Sensor.PersistFlags = pf;
                    ViperTransport.PopulateTelemetryFromPersist(_snap.Sensor, targetUsbHz, _snap.FirmwareVersion, _snap.Pid == 0x00E5);
                    BindSnapshotToUi();
                }
                SetStatus(L("离线预览模式下不会写入设备。", "Preview mode — no device writes."), UiTheme.Warn);
                return;
            }
            if (!_snap.Connected || !_snap.HookActive) return;

            bool entering16kAsync = (!fsOn && want16k && supports16kAsync);
            if (entering16kAsync)
            {
                if (MessageBox.Show(this, string.Format(L(
                        "确认开启「{0} Hz + 16K 异步」模式（帧同步 OFF · flags=0x18 · fpsOverride={1}）？\r\n\r\n" +
                        "• 会保留你当前的死区、落地平滑、直线修正等其他手感设置；\r\n" +
                        "• 写入板载 Flash 后，必须「拔掉 USB 线 → 底部开关拨到 OFF 断电 ≥5 秒 → 拨回 ON 重启」才会生效；\r\n" +
                        "• 生效后可在「传感」页点击「🔍 读回实时寄存器」核对左右两栏均为 00 10 00 64 01。\r\n\r\n" +
                        "【卡死自救三重保障】\r\n" +
                        "因写入板载持久槽，如个别环境出现光标不动，单靠断电无法清除：\r\n" +
                        "1）直接按键盘快捷键 Ctrl+Shift+R 一键清空 8B 持久槽；\r\n" +
                        "2）或用键盘 Tab + 回车/空格 重新开启帧同步；\r\n" +
                        "3）或命令行执行 ViperConfig4.exe --clear-persist 后断电 ≥5 秒恢复！",
                        "Enable '{0} Hz + 16K Async' mode (Frame Sync OFF · flags=0x18 · fpsOverride={1})?\r\n\r\n" +
                        "• Preserves deadzone, landing smoothing, angle snap, and downshift settings.\r\n" +
                        "• Unplug USB & power-cycle bottom switch OFF for 5+ seconds to take effect.\r\n\r\n" +
                        "[RECOVERY] Power-cycling alone will NOT clear Flash if frozen: press Ctrl+Shift+R, use Tab+Space/Enter, or run 'ViperConfig4.exe --clear-persist', then power-cycle 5+s."),
                        targetUsbHz, targetFpsOv),
                    L("确认开启 16K 异步", "Confirm 16K Async"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    UpdateFrameSyncControlsState();
                    return;
                }
            }

            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            var beforeSnap = _snap.Clone();
            bool isV7 = ViperTransport.IsPersistV7(_snap.FirmwareVersion);
            SetStatus(L("正在写入回报率与帧同步状态...", "Applying polling tier & Frame Sync..."), UiTheme.Warn);
            Application.DoEvents();
            try
            {
                bool rateOk = true;
                if (targetUsbHz != _snap.PollingRateHz)
                {
                    rateOk = _transport.SetPollingRate(targetUsbHz);
                    if (rateOk) _snap.PollingRateHz = targetUsbHz;
                }
                string detail = "";
                bool ok = rateOk && _transport.ApplyFrameSyncAnd16K(_snap.Sensor, fsOn, want16k, isV7, _zh, out detail, targetUsbHz, supports16kAsync, targetFpsOv);
                ReadSnapshotAndBind();
                if (ok) PushHistory(entering16kAsync ? "开启 16K 异步" : (fsOn ? "开启帧同步" : "关闭帧同步"), beforeSnap, _snap.Clone());
                SetStatus((ok ? "✓ " : "⚠ ") + (rateOk ? detail : L("切换 USB 回报率失败，请唤醒鼠标后重试。", "Polling rate switch failed.")), ok ? UiTheme.Accent : UiTheme.Err);
                if (ok && entering16kAsync)
                {
                    MessageBox.Show(this, L(
                            "✓ 「16K 异步」已写入板载持久槽（flags=0x18，其他手感设置已保留）！\r\n\r\n" +
                            "1. 请立即拔掉 USB 线，将鼠标底部开关拨到 OFF 断电 ≥5 秒后再拨回 ON 重启生效；\r\n" +
                            "2. 重启后可在「传感」页点「🔍 读回实时寄存器」核对左右两栏均为 00 10 00 64 01。\r\n\r\n" +
                            "（如遇异常卡死，按 Ctrl+Shift+R 或命令行 --clear-persist 清槽后再断电 5 秒即可恢复。）",
                            "✓ '16K Async' saved to onboard Flash (flags=0x18)!\r\n\r\n1. Unplug USB and power-cycle bottom switch OFF for 5+ seconds to take effect.\r\n2. Verify 00 10 00 64 01 via 'Read Live Registers' in Sensor tab.\r\n\r\n(Recovery: press Ctrl+Shift+R or run --clear-persist, then power-cycle 5+s.)"),
                        L("16K 异步已写入 · 请断电 ≥5 秒生效", "16K Async Saved — Power-Cycle 5+s"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            finally
            {
                Cursor = Cursors.Default;
                _presetBusy = false;
            }
        }

        void UpdateSideBySideRegUi(LiveLockRegs liveRegs)
        {
            int curHz = (_snap != null && _snap.PollingRateHz > 0) ? _snap.PollingRateHz : 0;
            UpdateSideBySideRegUi(liveRegs, curHz, curHz, curHz, false);
        }

        void UpdateSideBySideRegUi(LiveLockRegs liveRegs, int effUsbHz, int rawLiveHz, int rawProfHz, bool probedUsb)
        {
            if (_lblPersistRegsCol == null) return;
            var t = (_snap != null && _snap.Sensor != null) ? _snap.Sensor : new SensorTelemetry();
            int displayUsbHz = probedUsb ? effUsbHz : ((_snap != null && _snap.PollingRateHz > 0) ? _snap.PollingRateHz : 0);
            bool persistOn = _snap != null && _snap.Connected && _snap.HookActive && t.Valid && t.PersistSupported;
            if (!persistOn)
            {
                _lblPersistRegsCol.Text = L("[板载持久槽 · op=4]\r\n未检测到持久槽（原厂固件或未连接）", "[Onboard Persist Slot · op=4]\r\nUnavailable (stock FW or offline)");
                _lblPersistRegsCol.ForeColor = UiTheme.Muted;
            }
            else
            {
                var expectRegs = new LiveLockRegs
                {
                    Valid = true,
                    B24_40 = t.Reg24_40,
                    B24_41 = t.Reg24_41,
                    B24_46 = t.Reg24_46,
                    B6_57 = t.Reg6_57,
                    B6_53 = t.Reg6_53
                };
                var expectCls = expectRegs.ClassifyInfo(_zh, displayUsbHz);
                string matchNote = "";
                if (liveRegs != null && liveRegs.Valid)
                {
                    bool same = (liveRegs.B24_40 == t.Reg24_40 && liveRegs.B24_41 == t.Reg24_41 &&
                                 liveRegs.B24_46 == t.Reg24_46 && liveRegs.B6_57 == t.Reg6_57 && liveRegs.B6_53 == t.Reg6_53);
                    matchNote = same
                        ? L("\r\n比对：✓ 与左侧真实 SPI 寄存器完全一致", "\r\nMatch: ✓ Matches Live SPI")
                        : L("\r\n比对：⚠ 与左侧真实 SPI 不一致（请拔线断电 ≥5 秒重启生效）", "\r\nMatch: ⚠ Differs from Live SPI (power-cycle OFF 5+s)");
                }
                string usbTagR = displayUsbHz > 0 ? (displayUsbHz + " Hz") : L("未读回", "Unreadable");
                _lblPersistRegsCol.Text = string.Format(
                    L("[板载持久槽 · op=4] (USB {9})\r\nmagic={0}  flags=0x{1:X2} (FS_OFF={2}, 16K={3})  FPS={8}\r\n期望：{4}\r\n死区={5}  平滑={6:X2}/{7:X2}{10}",
                      "[Onboard Persist Slot · op=4] (USB {9})\r\nmagic={0}  flags=0x{1:X2} (FS_OFF={2}, 16K={3})  FPS={8}\r\nExpect: {4}\r\nDZ={5}  Land={6:X2}/{7:X2}{10}"),
                    t.PersistActive ? "0xA5" : "0x00", t.PersistFlags,
                    (t.PersistFlags & 0x10) != 0 ? 1 : 0, (t.PersistFlags & 0x08) != 0 ? 1 : 0,
                    expectCls.Label, t.PersistDeadzone, t.PersistLandA, t.PersistLandB, t.PersistFpsOverride,
                    usbTagR, matchNote);
                _lblPersistRegsCol.ForeColor = t.Persist16KAsync ? UiTheme.Cyan : UiTheme.Text;
            }
            if (liveRegs != null && _lblLiveRegsCol != null)
            {
                string ts = DateTime.Now.ToString("HH:mm:ss");
                if (!liveRegs.Valid)
                {
                    _lblLiveRegsCol.Text = string.Format(L("[实时 SPI 寄存器 · op=2] ({0})\r\n读回失败（鼠标可能正在休眠或未激活 Livehook）", "[Live SPI Regs · op=2] ({0})\r\nRead failed (sleeping or no Livehook)"), ts);
                    _lblLiveRegsCol.ForeColor = UiTheme.Err;
                }
                else
                {
                    var cls = liveRegs.ClassifyInfo(_zh, displayUsbHz);
                    string usbLine;
                    if (!probedUsb)
                    {
                        usbLine = displayUsbHz > 0 ? string.Format("USB={0} Hz", displayUsbHz) : L("USB=未知", "USB=Unknown");
                    }
                    else if (displayUsbHz <= 0)
                    {
                        usbLine = L("⚠ USB回报率读取失败(0xC0)", "⚠ USB polling read failed (0xC0)");
                    }
                    else if (rawLiveHz > 0 && rawProfHz > 0 && rawLiveHz != rawProfHz)
                    {
                        usbLine = string.Format(L("USB={0} Hz (⚠运行={1}/持久={2})", "USB={0} Hz (⚠live={1}/prof={2})"), displayUsbHz, rawLiveHz, rawProfHz);
                    }
                    else
                    {
                        usbLine = string.Format(L("USB={0} Hz (实读0xC0)", "USB={0} Hz (live 0xC0)"), displayUsbHz);
                    }
                    _lastLiveModeShort = (displayUsbHz > 0 ? (displayUsbHz + "Hz+") : "") + cls.Code + " (" + liveRegs.ToShortHex() + ")";
                    _lblLiveRegsCol.Text = string.Format(
                        L("[实时 SPI 寄存器 · op=2] ({0})  {1}\r\n{2}\r\n状态：{3}",
                          "[Live SPI Regs · op=2] ({0})  {1}\r\n{2}\r\nState: {3}"),
                        ts, usbLine, liveRegs.ToLabeledHex(), cls.Label);
                    _lblLiveRegsCol.ForeColor = (probedUsb && displayUsbHz <= 0)
                        ? UiTheme.Warn
                        : (cls.IsAsync ? UiTheme.Cyan : (cls.IsLockedHealthy ? UiTheme.Accent : UiTheme.Warn));
                }
            }
            DoResponsiveRelayout();
        }

        void RunSideBySideRegReadback()
        {
            if (_previewMode)
            {
                int simUsb = SelectedUsbHz();
                bool simWired = IsWiredSnap();
                byte simOv; bool sim16;
                ViperTransport.ResolveSensorWriteParams(simUsb, _selectedScanHz, simWired, out simOv, out sim16);
                bool simFsOff = (_tglFrameSync != null && !_tglFrameSync.Checked);
                var simT = _snap.Sensor;
                _snap.PollingRateHz = simUsb;
                simT.Valid = true; simT.PersistSupported = true; simT.PersistActive = true;
                simT.PersistFpsOverride = simOv;
                simT.PersistFlags = (byte)((simT.PersistFlags & 0x07) | (sim16 ? 0x08 : 0) | (simFsOff ? 0x10 : 0));
                ViperTransport.PopulateTelemetryFromPersist(simT, simUsb, "1.13.00", simWired);
                var fake = new LiveLockRegs
                {
                    Valid = true,
                    B24_40 = simT.Reg24_40,
                    B24_41 = simT.Reg24_41,
                    B24_46 = simT.Reg24_46,
                    B6_57 = simT.Reg6_57,
                    B6_53 = simT.Reg6_53
                };
                UpdateSideBySideRegUi(fake, simUsb, simUsb, simUsb, true);
                SetStatus(string.Format(L("离线预览模式：模拟读回 {0}", "Preview mode: simulated {0}"), fake.Classify(_zh, simUsb)), UiTheme.Muted);
                return;
            }
            if (_snap == null || !_snap.Connected) RefreshDevices(true);
            if (_snap == null || !_snap.Connected || !_snap.HookActive)
            {
                UpdateSideBySideRegUi(new LiveLockRegs { Valid = false }, 0, 0, 0, true);
                SetStatus(L("未检测到在线 Livehook 鼠标，无法读回实时 SPI 寄存器。", "Livehook mouse offline — cannot read SPI registers."), UiTheme.Warn);
                return;
            }
            // 1) 强制实时读回 USB 回报率（0xC0 selector=0 运行态 & selector=1 持久态），绝不静默回落 8000
            int rawLiveHz, rawProfHz;
            int effUsbHz = _transport.ReadLivePollingRateDetail(out rawLiveHz, out rawProfHz);
            if (effUsbHz > 0) _snap.PollingRateHz = effUsbHz;

            // 2) 实时读回板载 8B 持久槽 (op=4)，并按实读回报率与连接通道推导期望 5B
            bool pAct; byte pf, pdz, pla, plb, pfps;
            if (_transport.ReadPersistentSensor(out pAct, out pf, out pdz, out pla, out plb, out pfps))
            {
                var t = _snap.Sensor;
                t.Valid = true; t.PersistSupported = true; t.PersistActive = pAct;
                t.PersistFlags = pf; t.PersistDeadzone = pdz; t.PersistLandA = pla; t.PersistLandB = plb; t.PersistFpsOverride = pfps;
                ViperTransport.PopulateTelemetryFromPersist(t, effUsbHz > 0 ? effUsbHz : _snap.PollingRateHz, _snap.FirmwareVersion, _snap.Pid == 0x00E5);
            }

            // 3) 通过真实 SPI (op=2) 读回 5 个核心寄存器，并同步刷新性能页/顶栏状态
            LiveLockRegs liveRegs;
            bool ok = _transport.ReadLiveLockRegs(out liveRegs);
            UpdateSideBySideRegUi(liveRegs, effUsbHz, rawLiveHz, rawProfHz, true);
            if (effUsbHz > 0)
            {
                UpdateHeroKpi();
                if (_lblFpsCompare != null && _snap.Sensor != null && _snap.Sensor.Valid)
                {
                    int actFps = ok ? liveRegs.ClassifyInfo(_zh, effUsbHz).SensorFps : _snap.Sensor.ActualSensorFps();
                    bool fsOn = ok ? !liveRegs.ClassifyInfo(_zh, effUsbHz).IsAsync : _snap.Sensor.FrameSyncEnabled;
                    _lblFpsCompare.Text = string.Format(
                        L("{0} Hz + {1} 刷新率 · {2}", "{0} Hz + {1} Refresh · {2}"),
                        effUsbHz, FormatScanK(actFps > 0 ? actFps : HwScanHz()), fsOn ? L("帧同步开", "Frame Sync ON") : L("异步", "Async"));
                }
            }
            if (!ok)
            {
                SetStatus(L("✗ op=2 真实 SPI 读回失败（鼠标可能正在休眠，请晃动唤醒后重试）。", "✗ Live SPI op=2 readback failed (wake mouse and retry)."), UiTheme.Err);
            }
            else if (effUsbHz <= 0)
            {
                SetStatus(string.Format(L("⚠ 已读回实时 SPI={0}，但 USB 回报率 (0xC0) 读取失败，请晃动鼠标唤醒后重试。", "⚠ Live SPI={0} read, but USB polling (0xC0) failed — wake mouse and retry."), liveRegs.ToShortHex()), UiTheme.Warn);
            }
            else
            {
                var cls = liveRegs.ClassifyInfo(_zh, effUsbHz);
                SetStatus(string.Format(L("✓ 实时读回：{0} | 持久槽 flags=0x{1:X2} fps={2}", "✓ Live Readback: {0} | Persist flags=0x{1:X2} fps={2}"),
                    cls.Label, _snap.Sensor.PersistFlags, _snap.Sensor.PersistFpsOverride), UiTheme.Accent);
            }
        }

        void ApplyQuickPresetClick(int presetIdx)
        {
            if (_presetBusy) return;
            string[] names = { "① V4P 原厂柔稳", "② V3P 经典均衡", "③ 零死区微平滑", "④ 零阻尼极限裸感" };
            if (_previewMode)
            {
                int[] dzArr = { 40, 32, 0, 0 };
                byte[] laArr = { 0x02, 0x02, 0x02, 0x00 };
                byte[] lbArr = { 0x20, 0x02, 0x02, 0x00 };
                bool[] dsArr = { true, false, false, false };
                _snap.Sensor.Reg6_6B = (byte)dzArr[presetIdx];
                _snap.Sensor.Reg12_4D = laArr[presetIdx];
                _snap.Sensor.Reg24_54 = lbArr[presetIdx];
                _snap.Sensor.Reg5_44 = dsArr[presetIdx] ? (byte)0x44 : (byte)0x04;
                _animateSensorSlidersOnce = true;
                BindSnapshotToUi();
                SetStatus("✓ [预览] 已切至 " + names[presetIdx] + "（仅调整死区与平滑，不改回报率与帧率）", UiTheme.Accent);
                return;
            }
            if (!_snap.Connected || !_snap.HookActive) { SetStatus("未检测到 Livehook，无法切换平滑组合。", UiTheme.Warn); return; }

            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            var beforeSnap = _snap.Clone();
            SetStatus("正在切换平滑组合至 " + names[presetIdx] + " ...", UiTheme.Warn);
            Application.DoEvents();
            try
            {
                string detail;
                bool ok = _transport.ApplyQuickPreset(presetIdx, _snap.Sensor.PersistSupported, out detail, _snap.PollingRateHz);
                _animateSensorSlidersOnce = true;
                ReadSnapshotAndBind();
                if (ok) PushHistory("切至 " + names[presetIdx], beforeSnap, _snap.Clone());
                SetStatus((ok ? "✓ " : "⚠ ") + detail, ok ? UiTheme.Accent : UiTheme.Err);
            }
            finally
            {
                Cursor = Cursors.Default;
                _presetBusy = false;
            }
        }

        void RestoreSensorBaseline()
        {
            if (_previewMode || !_snap.HookActive) return;
            var beforeSnap = _snap.Clone();
            bool ok = _transport.RestoreStock8kSensorBaseline(_snap.PollingRateHz);
            ReadSnapshotAndBind();
            if (ok) PushHistory("恢复 V4 原厂 8K 传感器基线", beforeSnap, _snap.Clone());
            SetStatus(ok
                ? L("✓ 已恢复 V4P 原厂传感器基线并清除持久覆盖（若此前关闭过帧同步或改过独立 FPS，请断电 5 秒以上重启后生效）。",
                    "✓ Restored V4P stock sensor baseline & cleared persistent slot (if Frame Sync was OFF or Sensor FPS was overridden, power-cycle OFF 5+ seconds to take effect).")
                : L("⚠ 恢复基线时发生读写错误，请重试。", "⚠ Read/write error while restoring baseline. Please retry."),
                ok ? UiTheme.Accent : UiTheme.Err);
        }

        void ExportProfile()
        {
            using (var sfd = new SaveFileDialog { Filter = "Viper V4 Profile (*.v4p)|*.v4p", FileName = "viper_v4_pro.v4p" })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return;
                string txt = ViperTransport.SerializeProfile(_snap);
                string tmp = sfd.FileName + ".tmp";
                File.WriteAllText(tmp, txt, Encoding.UTF8);
                ViperTransport.ParseProfile(File.ReadAllText(tmp, Encoding.UTF8));
                if (File.Exists(sfd.FileName)) File.Delete(sfd.FileName);
                File.Move(tmp, sfd.FileName);
                SetStatus("✓ 已安全导出配置至 " + Path.GetFileName(sfd.FileName), UiTheme.Accent);
            }
        }

        void ImportProfile()
        {
            using (var ofd = new OpenFileDialog { Filter = "Viper V4 Profile (*.v4p)|*.v4p" })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                try
                {
                    var loaded = ViperTransport.ParseProfile(File.ReadAllText(ofd.FileName, Encoding.UTF8));
                    loaded.Connected = _snap.Connected;
                    loaded.Pid = _snap.Pid;
                    loaded.FirmwareVersion = _snap.FirmwareVersion;
                    loaded.HookActive = _snap.HookActive;
                    loaded.Sensor = _snap.Sensor;
                    loaded.ButtonsValid = _snap.ButtonsValid;
                    loaded.ButtonIds = _snap.ButtonIds;
                    loaded.ButtonRecords = _snap.ButtonRecords;
                    _snap = loaded;
                    BindSnapshotToUi();
                    SetStatus("✓ 已载入配置草稿（请核对后点击「应用当前页修改」写入设备）。", UiTheme.Accent);
                }
                catch (Exception ex) { SetStatus("导入失败：" + ex.Message, UiTheme.Err); }
            }
        }

        void ToggleRawInput(bool enable)
        {
            var rid = new RAWINPUTDEVICE[] {
                new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = enable ? 0u : 1u, Target = enable ? Handle : IntPtr.Zero }
            };
            RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            _lastQpc = 0;
            if (_rawUiTimer != null)
            {
                if (enable) _rawUiTimer.Start();
                else _rawUiTimer.Stop();
            }
        }

        protected override void WndProc(ref Message m)
        {
            // 1) 无边框最大化防遮挡 Windows 任务栏（多显示器自适应）
            if (m.Msg == WM_GETMINMAXINFO)
            {
                var mmi = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                Screen scr = Screen.FromHandle(Handle);
                Rectangle wa = scr.WorkingArea;
                Rectangle mb = scr.Bounds;
                mmi.ptMaxPosition.X = wa.Left - mb.Left;
                mmi.ptMaxPosition.Y = wa.Top - mb.Top;
                mmi.ptMaxSize.X = wa.Width;
                mmi.ptMaxSize.Y = wa.Height;
                mmi.ptMinTrackSize.X = MinimumSize.Width;
                mmi.ptMinTrackSize.Y = MinimumSize.Height;
                Marshal.StructureToPtr(mmi, m.LParam, true);
                m.Result = IntPtr.Zero;
                return;
            }
            // 2) 无边框 8 方向自由拖拽缩放（7px 隐形热区）
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                int lp = m.LParam.ToInt32();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                Point pt = PointToClient(new Point(sx, sy));
                const int grip = 7;
                bool left = pt.X <= grip;
                bool right = pt.X >= ClientSize.Width - grip;
                bool top = pt.Y <= grip;
                bool bottom = pt.Y >= ClientSize.Height - grip;
                if (top && left) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
                return;
            }
            if (m.Msg == WM_DEVICECHANGE && !_previewMode && _hotplugTimer != null)
            {
                int ev = m.WParam.ToInt32();
                if (ev == DBT_DEVNODES_CHANGED || ev == DBT_DEVICEARRIVAL || ev == DBT_DEVICEREMOVECOMPLETE)
                {
                    _hotplugTimer.Stop();
                    _hotplugTimer.Start();
                }
            }
            if (m.Msg == WM_INPUT && ((_chkRawMeasure != null && _chkRawMeasure.Checked) || (_chkMatchActive != null && _chkMatchActive.Checked)))
            {
                uint hdrSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
                if (_chkMatchActive != null && _chkMatchActive.Checked)
                    ProcessSensMatcherPacket(m.LParam, hdrSize);
                if (_chkRawMeasure != null && _chkRawMeasure.Checked)
                {
                    uint sz = 0;
                    GetRawInputData(m.LParam, RID_INPUT, IntPtr.Zero, ref sz, hdrSize);
                    if (sz > 0)
                    {
                        long now = Stopwatch.GetTimestamp();
                        if (_lastQpc != 0)
                        {
                            double us = (now - _lastQpc) * 1000000.0 / Stopwatch.Frequency;
                            if (us >= 25.0 && us <= 2500.0)
                            {
                                _recentIntervalsRing[_recentIntervalsHead] = us;
                                _recentIntervalsHead = (_recentIntervalsHead + 1) % _recentIntervalsRing.Length;
                                if (_recentIntervalsCount < _recentIntervalsRing.Length) _recentIntervalsCount++;
                                _timingGraph.AddSample(us);
                                _totalPackets++;
                            }
                        }
                        _lastQpc = now;
                    }
                }
            }
            base.WndProc(ref m);
        }

        void RefreshTimingUi()
        {
            if (_currentTab == 4 && _chkMatchActive != null && _chkMatchActive.Checked) UpdateMatcherUi();
            if (_currentTab != 4 || _recentIntervalsCount < 4) return;
            double sum = 0;
            int n = _recentIntervalsCount;
            for (int i = 0; i < n; i++) sum += _recentIntervalsRing[i];
            double avg = sum / n;
            double varSum = 0;
            for (int i = 0; i < n; i++) { double d = _recentIntervalsRing[i] - avg; varSum += d * d; }
            double std = Math.Sqrt(varSum / n);
            double hz = avg > 0 ? 1000000.0 / avg : 0;
            if (hz > _peakHz && hz <= 9000) _peakHz = hz;
            string modeBadge = !string.IsNullOrEmpty(_lastLiveModeShort)
                ? ("SPI:" + _lastLiveModeShort)
                : ((_snap != null && _snap.Sensor != null && _snap.Sensor.Valid) ? _snap.Sensor.ModeSummary(_zh, _snap.PollingRateHz) : "-");
            _lblRawStats.Text = string.Format(
                L("当前: {0:F0} Hz | 峰值: {1:F0} Hz | 间隔: {2:F1} µs | 抖动: {3:F1} µs | 样本: {4} | {5}",
                  "Live: {0:F0} Hz | Peak: {1:F0} Hz | Avg: {2:F1} µs | Jitter: {3:F1} µs | N: {4} | {5}"),
                hz, _peakHz, avg, std, _totalPackets, modeBadge);
            _timingGraph.Invalidate();
        }

        Label MakeBadge(string txt, Point loc, Color bg, Color fg)
        {
            var lbl = new Label
            {
                Text = txt, Location = loc, AutoSize = false, UseMnemonic = false,
                BackColor = bg, ForeColor = fg, TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(8, 3, 8, 3), Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold)
            };
            SizeBadge(lbl);
            return lbl;
        }

        Button MakeMiniBtn(string txt, Point loc, int w)
        {
            var b = new Button
            {
                Text = txt, Location = loc, Size = new Size(w, 30),
                BackColor = UiTheme.Input, ForeColor = UiTheme.Text, FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.5f), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = UiTheme.Border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = UiTheme.Card2;
            b.FlatAppearance.MouseDownBackColor = UiTheme.AccentSoft;
            return b;
        }

        NumericUpDown MakeNum(int min, int max, int val, int inc, Point loc, int w)
        {
            return new NumericUpDown
            {
                Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, val)), Increment = inc,
                Location = loc, Width = w, BackColor = UiTheme.Input, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle
            };
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                if (WindowState == FormWindowState.Normal && _prefs != null)
                {
                    _prefs.WinWidth = Width;
                    _prefs.WinHeight = Height;
                    _prefs.Save();
                }
            }
            catch { }
            try { ToggleRawInput(false); } catch { }
            if (_rawUiTimer != null) { _rawUiTimer.Stop(); _rawUiTimer.Dispose(); _rawUiTimer = null; }
            if (_hotplugTimer != null) { _hotplugTimer.Stop(); _hotplugTimer.Dispose(); _hotplugTimer = null; }
            if (_resizeDebounceTimer != null) { _resizeDebounceTimer.Stop(); _resizeDebounceTimer.Dispose(); _resizeDebounceTimer = null; }
            if (_rawWallpaper != null) { _rawWallpaper.Dispose(); _rawWallpaper = null; }
            if (UiTheme.CachedWallpaper != null) { UiTheme.CachedWallpaper.Dispose(); UiTheme.CachedWallpaper = null; }
            _transport.Dispose();
            base.OnFormClosed(e);
        }
    }
}
