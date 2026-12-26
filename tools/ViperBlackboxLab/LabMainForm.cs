#if WINDOWS_DESKTOP
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using ViperConfig4;

namespace ViperBlackboxLab
{
    public sealed class LabMainForm : Form
    {
        readonly string _workDir;
        readonly string _proofPath;
        readonly ViperTransport _transport = new ViperTransport();
        readonly RawInputCaptureEngine _recorder = new RawInputCaptureEngine();
        readonly BootloaderVerifyTracker _blTracker = new BootloaderVerifyTracker();

        List<FirmwareCatalogItem> _catalog = FirmwareRecipes.CreateCatalog();
        BootloaderVerifyProof _blProof = new BootloaderVerifyProof();
        DeviceSnapshot _curDevSnap = new DeviceSnapshot();
        List<RawFrameRecord> _lastFrames = new List<RawFrameRecord>();
        LabSessionSummary _lastSummary;
        LabSessionSummary _summaryA;
        LabSessionSummary _summaryB;
        string _lastExpectedFlashVer = "";
        bool _powerCycleConfirmed = false;
        bool _clean8BExecuted = false;
        bool _skipPowerCycleGuard = false;
        bool _suppressSkipCheckEvent = false;
        double _lastConfirmedOfflineSec = 0.0;
        string _lastLockRegsAfterPowerCycle = "";

        // 顶部状态栏控件
        ComboBox _cmbDevices;
        Button _btnRefreshDev, _btnReadSnap;
        Label _lblDevStatus, _lblPersistBadge, _lbl110EBadge;

        // Tab 1: 固件矩阵与安全刷写
        TextBox _txtStockExe, _txtFlashLog;
        Button _btnBrowseStock, _btnVerifyAll;
        ListView _lvCatalog;
        CheckBox _chkArchiveBeforeFlash, _chkClear8BBeforeFlash;
        Label _lblJumpVerPreview, _lblBlMonitorStatus;
        Button _btnToggleBlMonitor, _btnFlashSelected, _btnVerifyDevVer, _btnOneClickClean, _btnEmergencyBrick, _btnRecoveryGuide;
        System.Windows.Forms.Timer _blMonitorTimer;

        // Tab 2: 实时采样与跳点监控
        RadioButton _radHoriz, _radVert, _radFree;
        CheckBox _chkOptSpiAfterStop, _chkSkipPowerGuard;
        Label _lblPowerGuardBanner;
        Button _btnRecOneClickClean, _btnRecStart, _btnRecStop, _btnRecReanalyze, _btnSetA, _btnSetB, _btnLoadCsv;
        NumericUpDown _numMutDelta, _numMutRatio, _numRebMin, _numRebCancel, _numOrtho, _numGapMult;
        Label _kpiFrames, _kpiTear255, _kpiMutReb, _kpiInterval;
        Panel _cardTear255, _cardMutReb;
        ListView _lvAnomalies;
        System.Windows.Forms.Timer _recUiTimer;

        // Tab 3: A/B 对照报告
        TextBox _txtPathA, _txtPathB, _txtAbReport;
        Label _lblAbBanner;
        Button _btnBrowseA, _btnBrowseB, _btnRunAb, _btnSaveAb, _btnCopyAb;

        static readonly Color BgDark = Color.FromArgb(20, 24, 31);
        static readonly Color BgPanel = Color.FromArgb(29, 35, 45);
        static readonly Color BgInput = Color.FromArgb(38, 46, 58);
        static readonly Color FgText = Color.FromArgb(232, 238, 245);
        static readonly Color FgMuted = Color.FromArgb(156, 168, 184);
        static readonly Color AccentGreen = Color.FromArgb(46, 184, 114);
        static readonly Color WarnAmber = Color.FromArgb(217, 148, 38);
        static readonly Color ErrRed = Color.FromArgb(214, 69, 69);

        public LabMainForm()
        {
            _workDir = AppDomain.CurrentDomain.BaseDirectory;
            _proofPath = BootloaderVerifyProof.DefaultProofPath(_workDir);
            _blProof = BootloaderVerifyProof.Load(_proofPath);

            Text = "ViperBlackboxLab v1.0 — Viper V4 Pro 黑箱固件矩阵与逐帧跳点实验室";
            Size = new Size(1120, 760);
            MinimumSize = new Size(1100, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgDark;
            ForeColor = FgText;
            Font = new Font("Microsoft YaHei UI", 9f);

            BuildUi();
            TryAutoFindStockUpdater();
            RefreshDevices(true);
            Update110EBadge();
            UpdateRecordingGuardUi();
            RefreshCatalogListView();
        }

        void BuildUi()
        {
            // --- 顶部设备与安全门控栏 ---
            var topBar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = BgPanel, Padding = new Padding(10, 8, 10, 8) };
            var lblDev = new Label { Text = "设备:", Location = new Point(10, 18), AutoSize = true, ForeColor = FgMuted };
            _cmbDevices = new ComboBox { Location = new Point(52, 14), Width = 290, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = BgInput, ForeColor = FgText };
            _cmbDevices.SelectedIndexChanged += (s, e) => ConnectSelectedDevice();
            _btnRefreshDev = MakeBtn("刷新设备", new Point(350, 12), new Size(82, 28), BgInput, FgText);
            _btnRefreshDev.Click += (s, e) => RefreshDevices(false);
            _btnReadSnap = MakeBtn("读回 DEVVER", new Point(438, 12), new Size(98, 28), BgInput, FgText);
            _btnReadSnap.Click += (s, e) => ReadCurrentSnapshot(true);

            _lblDevStatus = new Label { Location = new Point(546, 8), Size = new Size(255, 20), ForeColor = AccentGreen, Text = "待检测设备..." };
            _lblPersistBadge = new Label { Location = new Point(546, 30), Size = new Size(255, 20), ForeColor = FgMuted, Text = "8B 持久槽: -" };
            _lbl110EBadge = new Label { Location = new Point(808, 12), Size = new Size(248, 32), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold), Anchor = AnchorStyles.Top | AnchorStyles.Right };

            topBar.Controls.AddRange(new Control[] { lblDev, _cmbDevices, _btnRefreshDev, _btnReadSnap, _lblDevStatus, _lblPersistBadge, _lbl110EBadge });

            // --- 主 3-Tab 容器 ---
            var tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Microsoft YaHei UI", 9.2f) };
            var tab1 = new TabPage("1. 固件矩阵与一键切换") { BackColor = BgDark, Padding = new Padding(8) };
            var tab2 = new TabPage("2. 实时采样与跳点监控") { BackColor = BgDark, Padding = new Padding(8) };
            var tab3 = new TabPage("3. A/B 黑箱对照报告") { BackColor = BgDark, Padding = new Padding(8) };
            BuildTab1Firmware(tab1);
            BuildTab2Recorder(tab2);
            BuildTab3Compare(tab3);
            tabs.TabPages.AddRange(new TabPage[] { tab1, tab2, tab3 });

            Controls.Add(tabs);
            Controls.Add(topBar);

            _blMonitorTimer = new System.Windows.Forms.Timer { Interval = 350 };
            _blMonitorTimer.Tick += (s, e) => OnBlMonitorTick();

            _recUiTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _recUiTimer.Tick += (s, e) => OnRecorderUiTick();
        }

        // ====================================================================
        // Tab 1: 固件矩阵、真值强校验、110E 闭环验证与安全刷写
        // ====================================================================
        void BuildTab1Firmware(TabPage page)
        {
            var topRow = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = BgPanel, Padding = new Padding(8, 6, 8, 6) };
            var lbl = new Label { Text = "官方母本 v1.04.01_r1.exe:", Location = new Point(8, 11), AutoSize = true, ForeColor = FgMuted };
            _txtStockExe = new TextBox { Location = new Point(176, 8), Width = 620, BackColor = BgInput, ForeColor = FgText, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _btnBrowseStock = MakeBtn("选择母本...", new Point(804, 6), new Size(92, 26), BgInput, FgText);
            _btnBrowseStock.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnBrowseStock.Click += (s, e) => BrowseStockUpdater();
            _btnVerifyAll = MakeBtn("重建并校验 9 版本", new Point(902, 6), new Size(134, 26), AccentGreen, Color.Black);
            _btnVerifyAll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnVerifyAll.Click += (s, e) => RunVerifyCatalogUi();
            topRow.Controls.AddRange(new Control[] { lbl, _txtStockExe, _btnBrowseStock, _btnVerifyAll });

            var logPanel = new Panel { Dock = DockStyle.Bottom, Height = 135, BackColor = BgPanel, Padding = new Padding(6) };
            var lblLog = new Label { Text = "刷写、校验与 110E 探测日志：", Dock = DockStyle.Top, Height = 20, ForeColor = FgMuted };
            _txtFlashLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(14, 17, 22), ForeColor = Color.FromArgb(200, 225, 210), Font = new Font("Consolas", 8.8f), BorderStyle = BorderStyle.FixedSingle };
            logPanel.Controls.Add(_txtFlashLog);
            logPanel.Controls.Add(lblLog);

            var rightPanel = new Panel { Dock = DockStyle.Right, Width = 330, BackColor = BgPanel, Padding = new Padding(10) };
            int y = 8;

            var lblBlTitle = new Label { Text = "【110E 救砖链路闭环验证】", Location = new Point(10, y), Size = new Size(310, 20), ForeColor = WarnAmber, Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold) };
            y += 22;
            var lblBlHint = new Label {
                Text = "原厂更新器无「只进 110E 不刷写」模式。请点下方开启监听，再用默认放行的「1.04.01 原厂」刷一次，工具纯只读观测到 00E5→110E→00E5 即解锁全版本。",
                Location = new Point(10, y), Size = new Size(310, 52), ForeColor = FgMuted, Font = new Font("Microsoft YaHei UI", 8.2f)
            };
            y += 54;
            _lblBlMonitorStatus = new Label { Text = "监听状态: 未开启", Location = new Point(10, y), Size = new Size(310, 20), ForeColor = FgText };
            y += 22;
            _btnToggleBlMonitor = MakeBtn("开启 110E 闭环监听 (只读)", new Point(10, y), new Size(310, 30), BgInput, FgText);
            _btnToggleBlMonitor.Click += (s, e) => ToggleBlMonitor();
            y += 40;

            var sep1 = new Label { BorderStyle = BorderStyle.Fixed3D, Location = new Point(10, y), Size = new Size(310, 2) };
            y += 10;

            _chkArchiveBeforeFlash = new CheckBox { Text = "刷前自动存档当前全部鼠标设置到 snapshots/", Location = new Point(10, y), Size = new Size(310, 22), Checked = true, ForeColor = FgText };
            y += 24;
            _chkClear8BBeforeFlash = new CheckBox { Text = "刷前尝试清空板载 8 字节高级设置槽", Location = new Point(10, y), Size = new Size(310, 22), Checked = true, ForeColor = FgText };
            y += 26;
            _lblJumpVerPreview = new Label { Text = "动态比较版本: DevFWVer2 = 1.99.00 (可任意升降级)", Location = new Point(10, y), Size = new Size(310, 20), ForeColor = Color.FromArgb(120, 200, 255), Font = new Font("Microsoft YaHei UI", 8.3f) };
            y += 26;

            _btnFlashSelected = MakeBtn("一键刷入所选历史版本", new Point(10, y), new Size(310, 36), AccentGreen, Color.Black);
            _btnFlashSelected.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnFlashSelected.Click += (s, e) => RunFlashSelected();
            y += 44;

            _btnVerifyDevVer = MakeBtn("刷后核验 DEVVER", new Point(10, y), new Size(138, 32), BgInput, FgText);
            _btnVerifyDevVer.Click += (s, e) => VerifyFlashedDevVer();
            _btnOneClickClean = MakeBtn("一键清理 (清8B+断电引导)", new Point(154, y), new Size(166, 32), Color.FromArgb(42, 92, 140), Color.White);
            _btnOneClickClean.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _btnOneClickClean.Click += (s, e) => RunOneClickCleanWizardUi();
            y += 42;

            _btnEmergencyBrick = MakeBtn("紧急救砖：刷纯原厂 1.04.01", new Point(10, y), new Size(195, 32), ErrRed, Color.White);
            _btnEmergencyBrick.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            _btnEmergencyBrick.Click += (s, e) => RunEmergencyStockRecovery();
            _btnRecoveryGuide = MakeBtn("手册与实验", new Point(213, y), new Size(107, 32), BgInput, FgText);
            _btnRecoveryGuide.Click += (s, e) => ShowRecoveryGuideDialog();

            rightPanel.Controls.AddRange(new Control[] {
                lblBlTitle, lblBlHint, _lblBlMonitorStatus, _btnToggleBlMonitor, sep1,
                _chkArchiveBeforeFlash, _chkClear8BBeforeFlash, _lblJumpVerPreview,
                _btnFlashSelected, _btnVerifyDevVer, _btnOneClickClean, _btnEmergencyBrick, _btnRecoveryGuide
            });

            _lvCatalog = new ListView {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true,
                MultiSelect = false, HideSelection = false, BackColor = BgInput, ForeColor = FgText
            };
            _lvCatalog.Columns.Add("版本", 98);
            _lvCatalog.Columns.Add("真值校验", 90);
            _lvCatalog.Columns.Add("门控许可", 88);
            _lvCatalog.Columns.Add("Suit2 SHA-256 (前12位)", 148);
            _lvCatalog.Columns.Add("特征与真值来源说明", 260);
            _lvCatalog.SelectedIndexChanged += (s, e) => UpdateFlashButtonState();

            page.Controls.Add(_lvCatalog);
            page.Controls.Add(rightPanel);
            page.Controls.Add(logPanel);
            page.Controls.Add(topRow);
        }

        // ====================================================================
        // Tab 2: 实时采样与可调阈值跳点监控
        // ====================================================================
        void BuildTab2Recorder(TabPage page)
        {
            // 顶部强制物理断电门控条（未确认物理断电 ≥ 5 秒前禁止开始录制；显式跳过则报告与 A/B 标红）
            var guardPanel = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.FromArgb(95, 28, 28), Padding = new Padding(8, 4, 8, 4) };
            _lblPowerGuardBanner = new Label {
                Location = new Point(8, 8), Size = new Size(510, 22), ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                Text = "🔒 未通过自动断电检测（≥ 5.0 秒）— 已禁止录制（请先点右侧「一键清理与断电检测」）"
            };
            _btnRecOneClickClean = MakeBtn("一键清理与断电检测", new Point(526, 5), new Size(150, 28), Color.FromArgb(42, 92, 140), Color.White);
            _btnRecOneClickClean.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _btnRecOneClickClean.Click += (s, e) => RunOneClickCleanWizardUi();
            _chkSkipPowerGuard = new CheckBox {
                Text = "跳过断电检查（仅复现热重启残留，报告标红）",
                Location = new Point(688, 9), Size = new Size(340, 22), Checked = false,
                ForeColor = Color.FromArgb(255, 220, 175), Font = new Font("Microsoft YaHei UI", 8.4f)
            };
            _chkSkipPowerGuard.CheckedChanged += (s, e) => OnSkipPowerGuardCheckedChanged();
            guardPanel.Controls.AddRange(new Control[] { _lblPowerGuardBanner, _btnRecOneClickClean, _chkSkipPowerGuard });

            var ctrlPanel = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = BgPanel, Padding = new Padding(8) };

            // 行 1：测试模式与控制按钮
            _radHoriz = new RadioButton { Text = "慢速横滑", Location = new Point(10, 10), AutoSize = true, Checked = true, ForeColor = FgText };
            _radVert = new RadioButton { Text = "慢速竖滑", Location = new Point(92, 10), AutoSize = true, ForeColor = FgText };
            _radFree = new RadioButton { Text = "自由移动", Location = new Point(174, 10), AutoSize = true, ForeColor = FgText };
            _chkOptSpiAfterStop = new CheckBox { Text = "结束读SPI锁相(默认关)", Location = new Point(268, 10), AutoSize = true, Checked = false, ForeColor = FgMuted };

            _btnRecStart = MakeBtn("● 开始录制", new Point(510, 6), new Size(136, 30), AccentGreen, Color.Black);
            _btnRecStart.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            _btnRecStart.Click += (s, e) => StartRecording();

            _btnRecStop = MakeBtn("■ 停止并导出", new Point(654, 6), new Size(106, 30), ErrRed, Color.White);
            _btnRecStop.Enabled = false;
            _btnRecStop.Click += (s, e) => StopAndExportRecording();

            _btnSetA = MakeBtn("设为基准 A", new Point(768, 6), new Size(82, 30), BgInput, FgText);
            _btnSetA.Click += (s, e) => AssignLastToAb(true);
            _btnSetB = MakeBtn("设为对照 B", new Point(856, 6), new Size(82, 30), BgInput, FgText);
            _btnSetB.Click += (s, e) => AssignLastToAb(false);
            _btnLoadCsv = MakeBtn("重分析CSV", new Point(944, 6), new Size(88, 30), BgInput, FgText);
            _btnLoadCsv.Click += (s, e) => ReanalyzeExternalCsvUi();

            // 行 2：全部可调阈值
            int tx = 10;
            _numMutDelta = AddThresh(ctrlPanel, "突变Δ:", ref tx, 40, 5, 500, 0);
            _numMutRatio = AddThresh(ctrlPanel, "倍数:", ref tx, 4.0m, 1.5m, 20m, 1);
            _numRebMin = AddThresh(ctrlPanel, "回弹最小:", ref tx, 25, 5, 300, 0);
            _numRebCancel = AddThresh(ctrlPanel, "抵消%:", ref tx, 55, 20, 100, 0);
            _numOrtho = AddThresh(ctrlPanel, "正交轴:", ref tx, 24, 5, 300, 0);
            _numGapMult = AddThresh(ctrlPanel, "丢帧倍率:", ref tx, 2.2m, 1.3m, 10m, 1);

            _btnRecReanalyze = MakeBtn("按当前阈值重算", new Point(tx + 8, 50), new Size(124, 28), Color.FromArgb(42, 92, 140), FgText);
            _btnRecReanalyze.Click += (s, e) => RecomputeCurrentFramesUi();

            ctrlPanel.Controls.AddRange(new Control[] {
                _radHoriz, _radVert, _radFree, _chkOptSpiAfterStop,
                _btnRecStart, _btnRecStop, _btnSetA, _btnSetB, _btnLoadCsv, _btnRecReanalyze
            });

            // 4 张 KPI 卡片
            var kpiRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 82, ColumnCount = 4, RowCount = 1, BackColor = BgDark, Padding = new Padding(0, 6, 0, 6) };
            for (int c = 0; c < 4; c++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            Panel p1, p4;
            _kpiFrames = MakeKpiCard("活跃帧 / 时长 / 有效回报率", "0 帧 | 0.0s | 0 Hz", out p1);
            _kpiTear255 = MakeKpiCard("±255 / -256 撕裂跳点", "0 次", out _cardTear255);
            _kpiMutReb = MakeKpiCard("相邻突变 / 反向回弹 / 正交", "0 / 0 / 0", out _cardMutReb);
            _kpiInterval = MakeKpiCard("间隔 Mean / P99 / Max / 丢帧", "- / - / - / 0%", out p4);
            kpiRow.Controls.Add(p1, 0, 0);
            kpiRow.Controls.Add(_cardTear255, 1, 0);
            kpiRow.Controls.Add(_cardMutReb, 2, 0);
            kpiRow.Controls.Add(p4, 3, 0);

            _lvAnomalies = new ListView {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true,
                BackColor = BgInput, ForeColor = FgText, Font = new Font("Consolas", 8.8f)
            };
            _lvAnomalies.Columns.Add("帧序号", 76);
            _lvAnomalies.Columns.Add("时间(s)", 72);
            _lvAnomalies.Columns.Add("dt(us)", 72);
            _lvAnomalies.Columns.Add("dx", 60);
            _lvAnomalies.Columns.Add("dy", 60);
            _lvAnomalies.Columns.Add("异常类型", 160);
            _lvAnomalies.Columns.Add("前后帧上下文 (* 为命中帧)", 480);

            page.Controls.Add(_lvAnomalies);
            page.Controls.Add(kpiRow);
            page.Controls.Add(ctrlPanel);
            page.Controls.Add(guardPanel);
        }

        // ====================================================================
        // Tab 3: A/B 对照报告
        // ====================================================================
        void BuildTab3Compare(TabPage page)
        {
            var top = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = BgPanel, Padding = new Padding(8) };
            var lA = new Label { Text = "基准 A (_summary.json):", Location = new Point(10, 12), AutoSize = true, ForeColor = FgMuted };
            _txtPathA = new TextBox { Location = new Point(165, 9), Width = 620, BackColor = BgInput, ForeColor = FgText, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _btnBrowseA = MakeBtn("选择 A...", new Point(795, 7), new Size(80, 25), BgInput, FgText);
            _btnBrowseA.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnBrowseA.Click += (s, e) => BrowseSummaryJson(true);

            var lB = new Label { Text = "对照 B (_summary.json):", Location = new Point(10, 44), AutoSize = true, ForeColor = FgMuted };
            _txtPathB = new TextBox { Location = new Point(165, 41), Width = 620, BackColor = BgInput, ForeColor = FgText, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _btnBrowseB = MakeBtn("选择 B...", new Point(795, 39), new Size(80, 25), BgInput, FgText);
            _btnBrowseB.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnBrowseB.Click += (s, e) => BrowseSummaryJson(false);

            _btnRunAb = MakeBtn("生成 A/B 对比", new Point(885, 7), new Size(150, 28), AccentGreen, Color.Black);
            _btnRunAb.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnRunAb.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            _btnRunAb.Click += (s, e) => RunAbComparisonUi();

            _btnSaveAb = MakeBtn("导出对比 TXT", new Point(885, 39), new Size(74, 26), BgInput, FgText);
            _btnSaveAb.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnSaveAb.Click += (s, e) => SaveAbReportTxt();
            _btnCopyAb = MakeBtn("复制", new Point(963, 39), new Size(72, 26), BgInput, FgText);
            _btnCopyAb.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnCopyAb.Click += (s, e) => { if (!string.IsNullOrEmpty(_txtAbReport.Text)) Clipboard.SetText(_txtAbReport.Text); };

            _lblAbBanner = new Label {
                Location = new Point(10, 74), Size = new Size(1025, 24), TextAlign = ContentAlignment.MiddleLeft,
                BackColor = BgInput, ForeColor = FgMuted, Text = "  配置一致性审计：请选择或从录制页指定基准 A 与对照 B。",
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            top.Controls.AddRange(new Control[] { lA, _txtPathA, _btnBrowseA, lB, _txtPathB, _btnBrowseB, _btnRunAb, _btnSaveAb, _btnCopyAb, _lblAbBanner });

            _txtAbReport = new TextBox {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                BackColor = Color.FromArgb(14, 17, 22), ForeColor = FgText, Font = new Font("Consolas", 9.4f), BorderStyle = BorderStyle.FixedSingle
            };

            page.Controls.Add(_txtAbReport);
            page.Controls.Add(top);
        }

        // ====================================================================
        // 核心交互逻辑
        // ====================================================================
        void TryAutoFindStockUpdater()
        {
            string[] candidates = new string[] {
                Path.Combine(_workDir, "ViperV4Pro_00E600E5_FirmwareUpdater_v1.04.01_r1.exe"),
                Path.Combine(_workDir, "firmware", "ViperV4Pro_00E600E5_FirmwareUpdater_v1.04.01_r1.exe"),
                Path.GetFullPath(Path.Combine(_workDir, @"..\ViperV4Pro_00E600E5_FirmwareUpdater_v1.04.01_r1.exe"))
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c))
                {
                    _txtStockExe.Text = c;
                    RunVerifyCatalogUi();
                    return;
                }
            }
            AppendLog("未自动找到官方母本 ViperV4Pro_00E600E5_FirmwareUpdater_v1.04.01_r1.exe，请在上方手动选择后点「重建并校验 9 版本」。");
        }

        void BrowseStockUpdater()
        {
            using (var ofd = new OpenFileDialog { Filter = "雷蛇官方原厂更新器 (*.exe)|*.exe", Title = "选择官方 ViperV4Pro v1.04.01_r1.exe" })
            {
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _txtStockExe.Text = ofd.FileName;
                    RunVerifyCatalogUi();
                }
            }
        }

        void RunVerifyCatalogUi()
        {
            string stockExe = (_txtStockExe.Text ?? "").Trim();
            if (string.IsNullOrEmpty(stockExe) || !File.Exists(stockExe))
            {
                MessageBox.Show(this, "请先选择有效的官方原厂更新器 v1.04.01_r1.exe。", "缺少母本", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                FirmwareRecipes.BuildAndVerifyCatalog(stockExe, _catalog);
                string catJson = Path.Combine(_workDir, "firmware_catalog.json");
                FirmwareRecipes.WriteCatalogJson(catJson, _catalog);
                int ok = 0;
                foreach (var c in _catalog) if (c.Status == FirmwareVerifyStatus.Verified) ok++;
                AppendLog(string.Format("历史目录重建与真值校验完成：{0}/{1} 通过 SHA-256 逐字节比对（已导出 firmware_catalog.json）。", ok, _catalog.Count));
            }
            catch (Exception ex)
            {
                AppendLog("ERROR 校验母本或重建目录失败：" + ex.Message);
                MessageBox.Show(this, "校验失败：" + ex.Message, "母本校验错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RefreshCatalogListView();
        }

        void RefreshCatalogListView()
        {
            _lvCatalog.BeginUpdate();
            _lvCatalog.Items.Clear();
            foreach (var c in _catalog)
            {
                string reason;
                bool can = FirmwareRecipes.CanFlash(c, _blProof, out reason);
                string gateText = c.Status != FirmwareVerifyStatus.Verified ? "禁止(未验真)" : (can ? "允许刷写" : "锁定(待验110E)");
                string shaShort = !string.IsNullOrEmpty(c.ActualSuit2Sha256) ? c.ActualSuit2Sha256.Substring(0, 12) : "(未构建)";
                var lvi = new ListViewItem(new string[] {
                    c.VersionId,
                    c.Status.ToString(),
                    gateText,
                    shaShort,
                    c.Status == FirmwareVerifyStatus.Verified ? c.Summary : c.StatusMessage
                });
                lvi.Tag = c;
                if (c.Status == FirmwareVerifyStatus.MismatchBlocked || c.Status == FirmwareVerifyStatus.UnverifiedNoGroundTruth || c.Status == FirmwareVerifyStatus.BuildError)
                {
                    lvi.BackColor = Color.FromArgb(115, 28, 28);
                    lvi.ForeColor = Color.White;
                }
                else if (c.Status == FirmwareVerifyStatus.Verified && can)
                {
                    lvi.BackColor = Color.FromArgb(24, 68, 48);
                    lvi.ForeColor = Color.White;
                }
                else if (c.Status == FirmwareVerifyStatus.Verified)
                {
                    lvi.BackColor = Color.FromArgb(72, 54, 22);
                    lvi.ForeColor = Color.FromArgb(255, 226, 150);
                }
                _lvCatalog.Items.Add(lvi);
            }
            _lvCatalog.EndUpdate();
            UpdateFlashButtonState();
        }

        void UpdateFlashButtonState()
        {
            var item = GetSelectedCatalogItem();
            string curVer = (_curDevSnap != null && _curDevSnap.Connected) ? _curDevSnap.FirmwareVersion : "1.04.01";
            string jmp = FirmwareRecipes.ComputeJumpCompareVersion(curVer);
            _lblJumpVerPreview.Text = string.Format("动态比较版本: 当前 {0} -> 生成 DevFWVer2 = {1}", curVer, jmp);
            if (item == null) { _btnFlashSelected.Enabled = false; return; }
            string reason;
            bool can = FirmwareRecipes.CanFlash(item, _blProof, out reason);
            _btnFlashSelected.Enabled = can;
            _btnFlashSelected.BackColor = can ? AccentGreen : Color.FromArgb(70, 75, 85);
            _btnFlashSelected.ForeColor = can ? Color.Black : FgMuted;
        }

        FirmwareCatalogItem GetSelectedCatalogItem()
        {
            if (_lvCatalog.SelectedItems.Count == 0) return null;
            return _lvCatalog.SelectedItems[0].Tag as FirmwareCatalogItem;
        }

        void RefreshDevices(bool quiet)
        {
            var probes = BootloaderProbe.ProbeAllRazerHidDevices();
            bool has110E = false;
            foreach (var p in probes) if (p.Kind == RazerDeviceKind.Bootloader110E) has110E = true;

            var devs = ViperTransport.Discover();
            _cmbDevices.Items.Clear();
            foreach (var d in devs) _cmbDevices.Items.Add(d);

            if (has110E)
            {
                AppendLog("⚠ 检测到 VID_1532 PID_110E (Bootloader 模式)！若处于刷写中断状态可直接点「紧急救砖：刷纯原厂 1.04.01」。");
                _lblDevStatus.ForeColor = WarnAmber;
                _lblDevStatus.Text = "⚠ 检测到 110E Bootloader 模式";
            }

            if (devs.Count > 0)
            {
                _cmbDevices.SelectedIndex = 0;
            }
            else if (!has110E)
            {
                _curDevSnap = new DeviceSnapshot();
                _lblDevStatus.ForeColor = WarnAmber;
                _lblDevStatus.Text = "未检测到 Viper V4 Pro (00E5/00E6)";
                _lblPersistBadge.Text = "8B 持久槽: -";
                if (!quiet) AppendLog("未检测到 Viper V4 Pro (00E5/00E6/110E)。");
            }
            UpdateFlashButtonState();
        }

        void ConnectSelectedDevice()
        {
            var dev = _cmbDevices.SelectedItem as DeviceEntry;
            if (dev == null) return;
            if (!_transport.Open(dev))
            {
                _lblDevStatus.ForeColor = ErrRed;
                _lblDevStatus.Text = "无法打开设备 HID 接口";
                return;
            }
            ReadCurrentSnapshot(false);
        }

        void ReadCurrentSnapshot(bool logVerbose)
        {
            _curDevSnap = _transport.ReadFullSnapshot();
            if (_curDevSnap.Connected)
            {
                string mode = _curDevSnap.Pid == 0x00E5 ? "00E5 有线" : "00E6 无线";
                _lblDevStatus.ForeColor = AccentGreen;
                _lblDevStatus.Text = string.Format("FW {0} | {1} | {2} Hz", _curDevSnap.FirmwareVersion, mode, _curDevSnap.PollingRateHz);
                var labSnap = LabSettingsSnapshot.FromDeviceSnapshot(_curDevSnap, _powerCycleConfirmed, _clean8BExecuted, _skipPowerCycleGuard, _lastConfirmedOfflineSec, _lastLockRegsAfterPowerCycle);
                _lblPersistBadge.Text = "8B 持久槽: " + labSnap.PersistSlotSummary();
                if (logVerbose)
                    AppendLog(string.Format("读回快照: FW={0}, Dongle={1}, Conn={2}, {3}Hz, DPI={4}, 8B={5}",
                        labSnap.FirmwareVersion, labSnap.DongleVersion, mode, labSnap.PollingRateHz, labSnap.ActiveDpiX, labSnap.PersistSlotSummary()));
            }
            else
            {
                _lblDevStatus.ForeColor = WarnAmber;
                _lblDevStatus.Text = "接口打开但鼠标未响应（可能休眠）";
                _lblPersistBadge.Text = "8B 持久槽: -";
            }
            UpdateFlashButtonState();
        }

        void ToggleBlMonitor()
        {
            if (_blMonitorTimer.Enabled)
            {
                _blMonitorTimer.Stop();
                _btnToggleBlMonitor.Text = "开启 110E 闭环监听 (只读)";
                _lblBlMonitorStatus.Text = "监听状态: 已停止";
                AppendLog("已停止 110E 闭环监听。");
            }
            else
            {
                _blTracker.Reset();
                _blMonitorTimer.Start();
                _btnToggleBlMonitor.Text = "停止 110E 监听 (正在轮询...)";
                _lblBlMonitorStatus.Text = "监听状态: 等待正常态 00E5 有线连接...";
                AppendLog("已开启 110E 闭环监听：请插好 USB 有线 (00E5)，并用默认放行的纯原厂 1.04.01 刷写一次，工具将自动观测 00E5 -> 110E -> 00E5。");
            }
        }

        void OnBlMonitorTick()
        {
            var probes = BootloaderProbe.ProbeAllRazerHidDevices();
            BootloaderVerifyProof completed;
            BlVerifyPhase prev = _blTracker.Phase;
            bool done = _blTracker.FeedSnapshot(probes, out completed);
            if (_blTracker.Phase != prev)
            {
                if (_blTracker.Phase == BlVerifyPhase.SawNormal00E5)
                {
                    _lblBlMonitorStatus.Text = "阶段 1/3: 已检测到 00E5 正常态，等待进入 110E...";
                    AppendLog("[110E监听] 阶段 1/3: 已捕获 00E5 正常态。");
                }
                else if (_blTracker.Phase == BlVerifyPhase.SawBootloader110E)
                {
                    _lblBlMonitorStatus.Text = "阶段 2/3: ✓ 已捕获 PID_110E Bootloader！等待退出回 00E5...";
                    AppendLog("[110E监听] 阶段 2/3: 已捕获 PID_110E: " + (_blTracker.Last110E != null ? _blTracker.Last110E.Describe() : ""));
                }
            }
            if (done && completed != null)
            {
                _blMonitorTimer.Stop();
                _blProof = completed;
                _blProof.Save(_proofPath);
                _btnToggleBlMonitor.Text = "重新执行 110E 闭环监听";
                _lblBlMonitorStatus.Text = "阶段 3/3: ✓ 已完成 00E5 -> 110E -> 00E5 闭环验证！";
                AppendLog("[110E监听] ✓ 闭环验证成功，已保存凭证 bl110e_verified.json，全部历史版本已解锁！");
                Update110EBadge();
                RefreshCatalogListView();
            }
        }

        void Update110EBadge()
        {
            if (_blProof != null && _blProof.Verified)
            {
                _lbl110EBadge.BackColor = Color.FromArgb(24, 92, 58);
                _lbl110EBadge.ForeColor = Color.White;
                _lbl110EBadge.Text = "✓ 110E 救砖已验证 · 全版本解锁";
            }
            else
            {
                _lbl110EBadge.BackColor = Color.FromArgb(110, 74, 18);
                _lbl110EBadge.ForeColor = Color.FromArgb(255, 232, 166);
                _lbl110EBadge.Text = "🔒 110E 未验证 · 仅限 1.04.01/1.09.00";
            }
        }

        void RunFlashSelected()
        {
            var item = GetSelectedCatalogItem();
            string reason;
            if (!FirmwareRecipes.CanFlash(item, _blProof, out reason))
            {
                MessageBox.Show(this, reason, "禁止刷写", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            LaunchUpdaterForItem(item, false);
        }

        void RunEmergencyStockRecovery()
        {
            FirmwareCatalogItem stock = _catalog.Find(x => x.VersionId == "1.04.01");
            if (stock == null || stock.Status != FirmwareVerifyStatus.Verified)
            {
                MessageBox.Show(this, "请先选择官方母本 v1.04.01_r1.exe 并点击「重建并校验 9 版本」。", "未就绪", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(this, "确认启动「紧急救砖：刷回纯原厂 1.04.01」？\r\n\r\n请确保已关闭雷云 Synapse，且鼠标已用 USB 线直连主板后置 USB 口。",
                "紧急救砖确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            LaunchUpdaterForItem(stock, true);
        }

        void LaunchUpdaterForItem(FirmwareCatalogItem item, bool isEmergencyBrick)
        {
            // 检查雷云进程提醒
            var synapseProcs = Process.GetProcessesByName("Razer Synapse 3");
            var synapse4 = Process.GetProcessesByName("RazerAppEngine");
            if (synapseProcs.Length > 0 || synapse4.Length > 0)
            {
                if (MessageBox.Show(this, "检测到雷云（Synapse）进程正在运行，可能抢占 HID 接口导致更新器无法识别鼠标。\r\n\r\n建议先彻底退出雷云再继续，是否仍要继续？",
                    "雷云冲突提醒", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }

            if (!isEmergencyBrick && _curDevSnap != null && _curDevSnap.Connected)
            {
                var snapObj = LabSettingsSnapshot.FromDeviceSnapshot(_curDevSnap, _powerCycleConfirmed, _clean8BExecuted, _skipPowerCycleGuard, _lastConfirmedOfflineSec, _lastLockRegsAfterPowerCycle);
                if (_chkArchiveBeforeFlash.Checked)
                {
                    string f = SettingsManager.ArchiveSnapshotBeforeFlash(_workDir, "before_flash_" + item.VersionId, snapObj);
                    AppendLog("已存档刷前设置快照: " + Path.GetFileName(f));
                }
                if (_chkClear8BBeforeFlash.Checked && (_curDevSnap.HookActive || (_curDevSnap.Sensor != null && _curDevSnap.Sensor.PersistSupported)))
                {
                    bool clr = _transport.ClearPersistentSensor();
                    AppendLog("刷前清空 8 字节高级槽: " + (clr ? "OK" : "FAIL"));
                }
            }

            try
            {
                int rem, left;
                FirmwareManager.CleanAllUpdaterTempResidue(null, out rem, out left);
                string curVer = (!isEmergencyBrick && _curDevSnap != null && _curDevSnap.Connected) ? _curDevSnap.FirmwareVersion : "1.04.01";
                string cmpVer, sha;
                string outDir = Path.Combine(_workDir, "temp_updaters");
                string exePath = FirmwareRecipes.BuildDynamicUpdater(_txtStockExe.Text.Trim(), item, curVer, outDir, out cmpVer, out sha);
                _lastExpectedFlashVer = item.VersionId.Split('-')[0];
                AppendLog(string.Format("已生成一次性更新器: {0} (DevFWVer2={1}, 目标 Suit2={2}, SHA={3})",
                    Path.GetFileName(exePath), cmpVer, item.VersionId, sha.Substring(0, 12)));

                Process.Start(new ProcessStartInfo { FileName = exePath, Verb = "runas", UseShellExecute = true });
                ResetPowerCycleGate("已启动固件刷写 (" + item.VersionId + ")：录制门控已重新锁定，刷完请执行「一键清理」并拔线拨底部开关 OFF ≥5秒。");
                AppendLog("已提权启动更新器！提示：Step 1 需插无线接收器 00E6，Step 2 需插有线鼠标 00E5；刷完请先点「刷后核验 DEVVER」，再点「一键清理」完成拔线断电 ≥ 5 秒确认。");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR 启动更新器失败: " + ex.Message);
                MessageBox.Show(this, "启动失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void VerifyFlashedDevVer()
        {
            RefreshDevices(true);
            ReadCurrentSnapshot(true);
            if (!_curDevSnap.Connected)
            {
                MessageBox.Show(this, "未读到鼠标响应，请确认连接并唤醒鼠标后重试。", "核验失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string actual = _curDevSnap.FirmwareVersion ?? "-";
            string expect = string.IsNullOrEmpty(_lastExpectedFlashVer) ? "(未记录上次目标)" : _lastExpectedFlashVer;
            bool match = !string.IsNullOrEmpty(_lastExpectedFlashVer) && string.Equals(actual, _lastExpectedFlashVer, StringComparison.Ordinal);
            string msg = string.Format("当前鼠标真实 DEVVER：{0}\r\n上次目标刷写版本：{1}\r\n核验结果：{2}\r\n\r\n下一步：请点击「一键清理 (清8B+断电引导)」，点击「开始断电检测」并拔掉 USB 线将底部开关拨至 OFF 持续 ≥ 5 秒后重新上线，工具自动检测通过后即解锁录制！",
                actual, expect, match ? "✓ 一致" : "请人工核对");
            MessageBox.Show(this, msg, "刷后 DEVVER 核验", MessageBoxButtons.OK, match ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void ResetPowerCycleGate(string reasonLog)
        {
            _powerCycleConfirmed = false;
            _clean8BExecuted = false;
            _skipPowerCycleGuard = false;
            _lastConfirmedOfflineSec = 0.0;
            _lastLockRegsAfterPowerCycle = "";
            if (_chkSkipPowerGuard != null)
            {
                _suppressSkipCheckEvent = true;
                _chkSkipPowerGuard.Checked = false;
                _suppressSkipCheckEvent = false;
            }
            UpdateRecordingGuardUi();
            if (!string.IsNullOrEmpty(reasonLog)) AppendLog(reasonLog);
        }

        void UpdateRecordingGuardUi()
        {
            if (_lblPowerGuardBanner == null || _btnRecStart == null) return;
            var parentBar = _lblPowerGuardBanner.Parent;
            bool running = _recorder.IsRunning;

            if (_powerCycleConfirmed)
            {
                if (parentBar != null) parentBar.BackColor = Color.FromArgb(24, 88, 56);
                _lblPowerGuardBanner.Text = string.Format("✓ 已通过自动断电检测（实测连续掉线 {0:F1} 秒 ≥ 5.0 秒）— 允许开始干净对照录制", _lastConfirmedOfflineSec);
                _btnRecStart.Text = "● 开始录制";
                _btnRecStart.Enabled = !running;
                _btnRecStart.BackColor = !running ? AccentGreen : Color.FromArgb(65, 72, 82);
                _btnRecStart.ForeColor = !running ? Color.Black : FgMuted;
            }
            else if (_skipPowerCycleGuard)
            {
                if (parentBar != null) parentBar.BackColor = Color.FromArgb(150, 26, 26);
                _lblPowerGuardBanner.Text = "⚠ 已跳过物理断电检查 — 本轮导出报告与 A/B 对比将标红「未确认物理断电」";
                _btnRecStart.Text = "● 录制 (未断电!)";
                _btnRecStart.Enabled = !running;
                _btnRecStart.BackColor = !running ? ErrRed : Color.FromArgb(65, 72, 82);
                _btnRecStart.ForeColor = Color.White;
            }
            else
            {
                if (parentBar != null) parentBar.BackColor = Color.FromArgb(95, 28, 28);
                _lblPowerGuardBanner.Text = "🔒 未通过自动断电检测（≥ 5.0 秒）— 已禁止录制（请点「一键清理与断电检测」）";
                _btnRecStart.Text = "🔒 需先断电检测";
                _btnRecStart.Enabled = false;
                _btnRecStart.BackColor = Color.FromArgb(65, 72, 82);
                _btnRecStart.ForeColor = FgMuted;
            }
        }

        void OnSkipPowerGuardCheckedChanged()
        {
            if (_suppressSkipCheckEvent) return;
            if (_chkSkipPowerGuard.Checked)
            {
                var ans = MessageBox.Show(this,
                    "确认跳过「物理断电 ≥ 5 秒」自动检测并解锁录制？\r\n\r\n" +
                    "• 仅建议在专门复现「刷完不断电 → 热重启残留跳动」实验时使用；\r\n" +
                    "• 跳过后，本轮导出的摘要报告 (TXT/JSON) 与 A/B 对照界面都将标红显示【⚠ 未确认物理断电】。",
                    "跳过物理断电检查确认",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes)
                {
                    _suppressSkipCheckEvent = true;
                    _chkSkipPowerGuard.Checked = false;
                    _suppressSkipCheckEvent = false;
                    _skipPowerCycleGuard = false;
                }
                else
                {
                    _powerCycleConfirmed = false;
                    _lastConfirmedOfflineSec = 0.0;
                    _skipPowerCycleGuard = true;
                    AppendLog("⚠ 用户显式跳过物理断电检查（本轮录制报告与 A/B 对比将标红「未确认物理断电」）。");
                }
            }
            else
            {
                _skipPowerCycleGuard = false;
            }
            UpdateRecordingGuardUi();
        }

        void RunOneClickCleanWizardUi()
        {
            bool connected = _curDevSnap != null && _curDevSnap.Connected;
            bool hasPersistSlot = connected && (_curDevSnap.HookActive || (_curDevSnap.Sensor != null && _curDevSnap.Sensor.PersistSupported));

            // 并发防护：一键清理及 500ms 断电检测期间暂停主窗口所有会访问设备/刷新的定时器，结束后恢复
            bool prevBlTimer = (_blMonitorTimer != null && _blMonitorTimer.Enabled);
            bool prevRecTimer = (_recUiTimer != null && _recUiTimer.Enabled);
            if (_blMonitorTimer != null) _blMonitorTimer.Stop();
            if (_recUiTimer != null) _recUiTimer.Stop();
            try
            {
            using (var dlg = new Form())
            {
                dlg.Text = "一键清理 · 清空 8B 槽 + 可选基准 + 自动物理断电检测";
                dlg.Size = new Size(616, 535);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = BgDark;
                dlg.ForeColor = FgText;
                dlg.Font = new Font("Microsoft YaHei UI", 9f);

                int y = 14;
                var lblStep1 = new Label { Text = "步骤 1：软件侧清理（不动固件热路径，不触发运行时重训）", Location = new Point(16, y), Size = new Size(570, 22), ForeColor = AccentGreen, Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold) };
                y += 26;

                var chkClear8B = new CheckBox {
                    Text = hasPersistSlot
                        ? "清空板载 8 字节高级设置持久槽（Block_A102 +0x34）"
                        : (connected ? "清空板载 8B 持久槽（当前为原厂固件，无自定义槽，自动跳过）" : "清空板载 8B 持久槽（当前未连接鼠标，将跳过）"),
                    Location = new Point(20, y), Size = new Size(566, 22), Checked = hasPersistSlot, Enabled = hasPersistSlot, ForeColor = hasPersistSlot ? FgText : FgMuted
                };
                y += 26;

                var chkWriteBase = new CheckBox {
                    Text = "可选：同时写回干净基准（会覆盖你当前的 DPI 档位设置：仅剩 1600 DPI 单档 / 8000 Hz / 原厂中档 LOD / 关动态 / 0°）",
                    Location = new Point(20, y), Size = new Size(566, 34), Checked = false, Enabled = connected, ForeColor = connected ? WarnAmber : FgMuted
                };
                y += 38;

                var btnRunSoft = MakeBtn("执行步骤 1：软件清理", new Point(20, y), new Size(200, 32), AccentGreen, Color.Black);
                btnRunSoft.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
                btnRunSoft.Enabled = connected;
                var lblSoftNote = new Label {
                    Text = connected ? "先点左侧执行软件清理，再点击下方「开始断电检测」。" : "未检测到鼠标时可直接点击下方「开始断电检测」。",
                    Location = new Point(230, y + 7), Size = new Size(355, 20), ForeColor = FgMuted, Font = new Font("Microsoft YaHei UI", 8.3f)
                };
                y += 40;

                var txtSoftOut = new TextBox {
                    Location = new Point(20, y), Size = new Size(564, 64), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                    BackColor = Color.FromArgb(14, 17, 22), ForeColor = Color.FromArgb(200, 225, 210), Font = new Font("Consolas", 8.6f), BorderStyle = BorderStyle.FixedSingle,
                    Text = connected ? "待执行：可先勾选上方选项点击「执行步骤 1：软件清理」，再执行步骤 2 自动断电检测。" : "设备未连接：跳过软件清理，直接执行步骤 2 自动断电检测。"
                };
                y += 74;

                var pnlPower = new Panel { Location = new Point(16, y), Size = new Size(568, 184), BackColor = Color.FromArgb(64, 24, 24), BorderStyle = BorderStyle.FixedSingle };
                var lblStep2 = new Label { Text = "步骤 2：自动物理断电检测（每 500 ms 只读查询 DEVVER，不可手动勾选）", Location = new Point(10, 8), Size = new Size(546, 20), ForeColor = Color.FromArgb(255, 200, 120), Font = new Font("Microsoft YaHei UI", 9.1f, FontStyle.Bold) };
                var lblSteps = new Label {
                    Text =
                        "点击「开始断电检测」后，工具每 500 ms 发一次只读版本查询（不碰 8B 槽、不碰 SPI、不重训）：\r\n" +
                        "  1）拔掉鼠标 USB 数据线，并将鼠标底部电源开关拨至 OFF；\r\n" +
                        "  2）保持鼠标连续无响应 ≥ 5.0 秒（有线 00E5 消失且无线 00E6 鼠标本体查询无响应）；\r\n" +
                        "  3）拨回 ON 重新上线并读回版本即判定 CONFIRMED_5S（不足 5 秒判失败，3 分钟超时锁定）。",
                    Location = new Point(10, 30), Size = new Size(546, 72), ForeColor = Color.FromArgb(245, 232, 224), Font = new Font("Microsoft YaHei UI", 8.3f)
                };
                var btnStartDetect = MakeBtn("开始断电检测", new Point(10, 108), new Size(160, 32), WarnAmber, Color.Black);
                btnStartDetect.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
                var lblDetectStatus = new Label {
                    Text = "状态：尚未开始检测（等待掉线 → 已掉线 ≥ 5.0 秒 → 已重新上线）",
                    Location = new Point(180, 106), Size = new Size(376, 68),
                    ForeColor = Color.FromArgb(255, 232, 180), Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold)
                };
                pnlPower.Controls.AddRange(new Control[] { lblStep2, lblSteps, btnStartDetect, lblDetectStatus });
                y += 194;

                var btnConfirm = MakeBtn("完成并解锁录制（需先通过自动断电检测）", new Point(16, y), new Size(356, 34), Color.FromArgb(65, 72, 82), FgMuted);
                btnConfirm.Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold);
                btnConfirm.Enabled = false;
                var btnLater = MakeBtn("稍后断电（保持录制锁定）", new Point(382, y), new Size(202, 34), BgInput, FgText);

                bool cleared8BLocal = false;
                bool softRan = false;
                var monitor = new PowerCycleMonitor(5.0, 180.0);
                int stopProbeFlag = 0;
                int probingFlag = 0;

                Action stopProbeLoop = () =>
                {
                    System.Threading.Interlocked.Exchange(ref stopProbeFlag, 1);
                    System.Threading.Interlocked.Exchange(ref probingFlag, 0);
                };

                btnRunSoft.Click += (s2, e2) =>
                {
                    string rep;
                    bool ok = SettingsManager.ExecuteOneClickClean(_transport, _curDevSnap, chkClear8B.Checked, chkWriteBase.Checked, new BaselineTestProfile(), out cleared8BLocal, out rep);
                    softRan = true;
                    // 只要向硬件写入了配置，就强制失效旧的断电确认，要求重新检测
                    _powerCycleConfirmed = false;
                    _lastConfirmedOfflineSec = 0.0;
                    _lastLockRegsAfterPowerCycle = "";
                    txtSoftOut.Text = (ok ? "[PASS] " : "[PARTIAL] ") + rep + "\r\n→ 请现在点击下方「开始断电检测」并拔线将底部开关拨至 OFF 持续 ≥ 5 秒。";
                    AppendLog("一键清理步骤 1 => " + (ok ? "PASS" : "PARTIAL") + " | " + rep);
                };

                btnStartDetect.Click += (s2, e2) =>
                {
                    if (System.Threading.Interlocked.CompareExchange(ref probingFlag, 1, 0) != 0) return;
                    System.Threading.Interlocked.Exchange(ref stopProbeFlag, 0);
                    btnStartDetect.Enabled = false;
                    btnStartDetect.Text = "正在检测 (500ms)...";
                    btnConfirm.Enabled = false;
                    btnConfirm.BackColor = Color.FromArgb(65, 72, 82);
                    btnConfirm.ForeColor = FgMuted;
                    pnlPower.BackColor = Color.FromArgb(66, 44, 18);

                    var sw = Stopwatch.StartNew();
                    monitor.Start(0.0);
                    lblDetectStatus.Text = monitor.StatusMessage;
                    AppendLog("[断电检测] 已启动 500 ms 只读 DEVVER 自动检测，等待鼠标掉线 ≥ 5.0 秒后重新上线...");

                    var th = new System.Threading.Thread(() =>
                    {
                        while (System.Threading.Thread.VolatileRead(ref stopProbeFlag) == 0)
                        {
                            long tickStart = sw.ElapsedMilliseconds;
                            ushort pPid;
                            string pVer;
                            bool online = ViperTransport.TryProbeMouseFirmwareVersion(out pPid, out pVer);
                            if (System.Threading.Thread.VolatileRead(ref stopProbeFlag) != 0) break;

                            PowerCycleState st = monitor.FeedSample(sw.Elapsed.TotalSeconds, online, pPid, pVer);
                            string msg = monitor.StatusMessage;
                            bool terminal = monitor.IsTerminal;
                            bool confirmed = monitor.IsConfirmed;

                            try
                            {
                                if (!dlg.IsDisposed && dlg.IsHandleCreated)
                                {
                                    dlg.BeginInvoke((Action)(() =>
                                    {
                                        if (dlg.IsDisposed) return;
                                        lblDetectStatus.Text = msg;
                                        if (st == PowerCycleState.OfflineCounting)
                                            pnlPower.BackColor = monitor.OfflineSeconds >= 5.0 ? Color.FromArgb(24, 72, 68) : Color.FromArgb(72, 46, 16);
                                        else if (confirmed)
                                        {
                                            pnlPower.BackColor = Color.FromArgb(22, 82, 50);
                                            lblDetectStatus.ForeColor = Color.FromArgb(165, 255, 200);
                                            btnStartDetect.Text = "✓ 已通过断电检测";
                                            btnStartDetect.Enabled = false;
                                            btnConfirm.Enabled = true;
                                            btnConfirm.Text = string.Format("完成并解锁录制 (实测离线 {0:F1}s)", monitor.OfflineSeconds);
                                            btnConfirm.BackColor = AccentGreen;
                                            btnConfirm.ForeColor = Color.Black;
                                        }
                                        else if (terminal)
                                        {
                                            pnlPower.BackColor = Color.FromArgb(125, 24, 24);
                                            lblDetectStatus.ForeColor = Color.White;
                                            btnStartDetect.Text = "重新开始断电检测";
                                            btnStartDetect.Enabled = true;
                                            System.Threading.Interlocked.Exchange(ref probingFlag, 0);
                                            AppendLog("[断电检测] " + msg);
                                        }
                                    }));
                                }
                            }
                            catch { break; }

                            if (terminal) { System.Threading.Interlocked.Exchange(ref probingFlag, 0); break; }

                            long spent = sw.ElapsedMilliseconds - tickStart;
                            long remain = 500 - spent;
                            while (remain > 0 && System.Threading.Thread.VolatileRead(ref stopProbeFlag) == 0)
                            {
                                int step = (int)Math.Min(50, remain);
                                System.Threading.Thread.Sleep(step);
                                remain -= step;
                            }
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                };

                dlg.FormClosing += (s2, e2) => stopProbeLoop();
                btnConfirm.Click += (s2, e2) => { stopProbeLoop(); dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                btnLater.Click += (s2, e2) => { stopProbeLoop(); dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

                dlg.Controls.AddRange(new Control[] { lblStep1, chkClear8B, chkWriteBase, btnRunSoft, lblSoftNote, txtSoftOut, pnlPower, btnConfirm, btnLater });
                var dr = dlg.ShowDialog(this);
                stopProbeLoop();
                if (dr == DialogResult.OK && monitor.IsConfirmed)
                {
                    _powerCycleConfirmed = true;
                    _lastConfirmedOfflineSec = monitor.OfflineSeconds;
                    _clean8BExecuted = cleared8BLocal;
                    _skipPowerCycleGuard = false;
                    _lastLockRegsAfterPowerCycle = "";
                    if (_chkSkipPowerGuard != null)
                    {
                        _suppressSkipCheckEvent = true;
                        _chkSkipPowerGuard.Checked = false;
                        _suppressSkipCheckEvent = false;
                    }
                    RefreshDevices(true);
                    ReadCurrentSnapshot(true);

                    // 断电重连后自动补一条纯只读实时 SPI 读回（op=2 读 b24:40/41/46, b6:57/53），与驱动共用 ClassifyLiveRegs 精准识别全五档锁相与异步
                    if (_curDevSnap != null && _curDevSnap.Connected)
                    {
                        if (_curDevSnap.HookActive)
                        {
                            int hzNow = _curDevSnap.PollingRateHz > 0 ? _curDevSnap.PollingRateHz : 8000;
                            LiveLockRegs liveRegs;
                            if (_transport.ReadLiveLockRegs(out liveRegs) && liveRegs.Valid)
                            {
                                var cls = ViperTransport.ClassifyLiveRegs(liveRegs, true);
                                _lastLockRegsAfterPowerCycle = string.Format(
                                    "b24:40={0:X2} 41={1:X2} 46={2:X2} b6:57={3:X2} 53={4:X2} [{5}] ({6}, usbHz={7}, sensorFps={8})",
                                    liveRegs.B24_40, liveRegs.B24_41, liveRegs.B24_46, liveRegs.B6_57, liveRegs.B6_53,
                                    cls.Code, cls.IsAsync ? "ASYNC" : (cls.IsLockedHealthy ? "LOCK_OK" : "ANOMALY"), hzNow, cls.SensorFps);
                            }
                            else
                            {
                                _lastLockRegsAfterPowerCycle = "SPI_READ_FAIL";
                            }
                        }
                        else
                        {
                            _lastLockRegsAfterPowerCycle = "N/A (stock firmware)";
                        }
                        AppendLog("[断电后锁相/异步读回] lockRegsAfterPowerCycle = " + _lastLockRegsAfterPowerCycle);
                    }

                    UpdateRecordingGuardUi();
                    AppendLog(string.Format("✓ 自动断电检测通过 CONFIRMED_5S（实测连续离线 {0:F1}s，重新上线 FW {1}，清8B={2}），录制已解锁。",
                        _lastConfirmedOfflineSec, monitor.ReconnectedVersion, _clean8BExecuted ? "YES" : "NO/SKIP"));
                }
                else
                {
                    if (softRan)
                    {
                        _clean8BExecuted = cleared8BLocal;
                        _powerCycleConfirmed = false;
                        _lastConfirmedOfflineSec = 0.0;
                        _lastLockRegsAfterPowerCycle = "";
                        ReadCurrentSnapshot(true);
                        AppendLog("⚠ 已执行软件清理，但尚未通过自动断电 ≥ 5 秒检测，录制保持锁定。");
                    }
                    UpdateRecordingGuardUi();
                }
            }
            }
            finally
            {
                if (prevBlTimer && _blMonitorTimer != null && !IsDisposed) _blMonitorTimer.Start();
                if (prevRecTimer && _recUiTimer != null && !IsDisposed && _recorder.IsRunning) _recUiTimer.Start();
            }
        }

        void ShowRecoveryGuideDialog()
        {
            using (var f = new Form { Text = "110E 验证说明与刷写中断恢复手册", Size = new Size(760, 520), StartPosition = FormStartPosition.CenterParent, BackColor = BgDark, ForeColor = FgText })
            {
                var tb = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(14, 17, 22), ForeColor = FgText, Font = new Font("Consolas", 9.5f), Text = BootloaderProbe.GetBrickRecoveryGuide() };
                f.Controls.Add(tb);
                f.ShowDialog(this);
            }
        }

        // ====================================================================
        // Tab 2: 录制、实时标红、导出与重分析
        // ====================================================================
        DetectorConfig ReadDetectorConfigFromUi()
        {
            return new DetectorConfig
            {
                Mode = _radHoriz.Checked ? SlideTestMode.SlowHorizontal : (_radVert.Checked ? SlideTestMode.SlowVertical : SlideTestMode.FreeMove),
                ExpectedPollingHz = (_curDevSnap != null && _curDevSnap.PollingRateHz > 0) ? _curDevSnap.PollingRateHz : 8000,
                MutationDeltaThreshold = (int)_numMutDelta.Value,
                MutationRatioThreshold = (double)_numMutRatio.Value,
                ReboundMinJumpAbs = (int)_numRebMin.Value,
                ReboundCancelRatio = (double)_numRebCancel.Value / 100.0,
                OrthoAxisThreshold = (int)_numOrtho.Value,
                GapDropMultiplier = (double)_numGapMult.Value
            };
        }

        void StartRecording()
        {
            if (!_powerCycleConfirmed && !_skipPowerCycleGuard)
            {
                MessageBox.Show(this,
                    "未通过自动物理断电检测（≥ 5.0 秒）前禁止录制！\r\n\r\n请先点击「一键清理与断电检测」→「开始断电检测」，拔掉 USB 线并将底部开关拨至 OFF 持续 ≥ 5 秒后再重新上线，待工具自动读回版本后即自动解锁。\r\n（若专门要复现刷完不断电的残留跳动，请先显式勾选右侧「跳过断电检查」。）",
                    "禁止录制（未通过自动断电检测）", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdateRecordingGuardUi();
                return;
            }
            _lastFrames.Clear();
            _lvAnomalies.Items.Clear();
            _recorder.Start();
            _btnRecStart.Enabled = false;
            _btnRecStop.Enabled = true;
            _recUiTimer.Start();
        }

        void OnRecorderUiTick()
        {
            if (!_recorder.IsRunning) return;
            var snap = _recorder.PeekLatestSnapshot();
            if (snap.Count == 0) return;
            var stats = JumpAnalyzer.AnalyzeFrames(snap, ReadDetectorConfigFromUi(), false);
            UpdateRecorderKpiUi(stats);
        }

        void StopAndExportRecording()
        {
            _recUiTimer.Stop();
            _lastFrames = _recorder.StopAndSnapshot();
            _btnRecStop.Enabled = false;
            UpdateRecordingGuardUi();

            var cfg = ReadDetectorConfigFromUi();
            var snap = LabSettingsSnapshot.FromDeviceSnapshot(_curDevSnap, _powerCycleConfirmed, _clean8BExecuted, _skipPowerCycleGuard, _lastConfirmedOfflineSec, _lastLockRegsAfterPowerCycle);
            if (_chkOptSpiAfterStop.Checked && _curDevSnap != null && _curDevSnap.Connected)
                SettingsManager.TryReadOptionalSpiLock(_transport, snap);

            _lastSummary = new LabSessionSummary { Detector = cfg, Settings = snap };
            string csvPath, jsonPath, txtPath;
            string logsDir = Path.Combine(_workDir, "logs");
            ReportAndCompare.ExportSession(logsDir, _lastFrames, _lastSummary, out csvPath, out jsonPath, out txtPath);
            UpdateRecorderKpiUi(_lastSummary.Stats);
            string pwrTag = snap.PowerCycledConfirmed ? "已断电确认" : "【⚠ 未确认物理断电】";
            AppendLog(string.Format("录制已导出：{0} ({1} 帧, Tear255={2}, Mut={3}, Reb={4}) {5}",
                Path.GetFileName(csvPath), _lastSummary.Stats.TotalFrames, _lastSummary.Stats.Tear255Count, _lastSummary.Stats.MutationCount, _lastSummary.Stats.ReboundCount, pwrTag));
            MessageBox.Show(this,
                (snap.PowerCycledConfirmed ? "" : "【⚠ 未确认物理断电 — 报告已标红提醒，数据可能受热重启残留污染】\r\n\r\n") +
                "已导出逐帧 CSV 与摘要报告到 logs/ 目录：\r\n" + Path.GetFileName(csvPath) + "\r\n" + Path.GetFileName(txtPath),
                snap.PowerCycledConfirmed ? "导出完成" : "导出完成（⚠ 未确认物理断电）",
                MessageBoxButtons.OK, snap.PowerCycledConfirmed ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void RecomputeCurrentFramesUi()
        {
            if (_lastFrames == null || _lastFrames.Count == 0) return;
            var stats = JumpAnalyzer.AnalyzeFrames(_lastFrames, ReadDetectorConfigFromUi(), true);
            if (_lastSummary != null) _lastSummary.Stats = stats;
            UpdateRecorderKpiUi(stats);
        }

        void ReanalyzeExternalCsvUi()
        {
            using (var ofd = new OpenFileDialog { Filter = "原始逐帧 CSV (*.csv)|*.csv", InitialDirectory = Directory.Exists(Path.Combine(_workDir, "logs")) ? Path.Combine(_workDir, "logs") : _workDir })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                _lastFrames = ReportAndCompare.LoadFramesFromCsv(ofd.FileName);
                var stats = JumpAnalyzer.AnalyzeFrames(_lastFrames, ReadDetectorConfigFromUi(), true);
                UpdateRecorderKpiUi(stats);
                AppendLog(string.Format("已按当前阈值重分析 CSV: {0} ({1} 帧, Tear255={2}, Mut={3}, Reb={4})",
                    Path.GetFileName(ofd.FileName), stats.TotalFrames, stats.Tear255Count, stats.MutationCount, stats.ReboundCount));
            }
        }

        void UpdateRecorderKpiUi(RecordingStats st)
        {
            _kpiFrames.Text = string.Format("{0:N0} 帧 | {1:F1}s | {2:F0} Hz", st.ActiveFrames, st.ActiveDurationSec, st.EffectivePollingHz);
            _kpiTear255.Text = string.Format("{0} 次", st.Tear255Count);
            _cardTear255.BackColor = st.Tear255Count > 0 ? Color.FromArgb(145, 28, 28) : BgPanel;
            _kpiMutReb.Text = string.Format("{0} / {1} / {2}", st.MutationCount, st.ReboundCount, st.OrthoSpikeCount);
            _cardMutReb.BackColor = (st.MutationCount > 0 || st.ReboundCount > 0) ? Color.FromArgb(120, 68, 18) : BgPanel;
            _kpiInterval.Text = string.Format("{0:F1} / {1:F1} / {2:F0} us ({3:F2}%)", st.DtMeanUs, st.DtP99Us, st.DtMaxUs, st.DropRatePercent);

            _lvAnomalies.BeginUpdate();
            _lvAnomalies.Items.Clear();
            int show = Math.Min(120, st.TopAnomalies.Count);
            for (int i = 0; i < show; i++)
            {
                var a = st.TopAnomalies[i];
                var lvi = new ListViewItem(new string[] {
                    a.Seq.ToString(), a.TimeSec.ToString("F3"), a.DtUs.ToString("F1"),
                    a.Dx.ToString(), a.Dy.ToString(), a.Detail, a.ContextWindow
                });
                if ((a.Flags & FrameAnomalyFlags.Tear255) != 0)
                {
                    lvi.BackColor = Color.FromArgb(135, 24, 24);
                    lvi.ForeColor = Color.White;
                }
                else
                {
                    lvi.BackColor = Color.FromArgb(95, 48, 20);
                    lvi.ForeColor = Color.White;
                }
                _lvAnomalies.Items.Add(lvi);
            }
            _lvAnomalies.EndUpdate();
        }

        // ====================================================================
        // Tab 3: A/B 对比
        // ====================================================================
        void AssignLastToAb(bool isA)
        {
            if (_lastSummary == null)
            {
                MessageBox.Show(this, "请先完成一次录制（点击「停止并导出」）。", "无录制记录", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string jsonPath = Path.Combine(_workDir, "logs", _lastSummary.SessionId + "_summary.json");
            if (isA) { _summaryA = _lastSummary; _txtPathA.Text = jsonPath; }
            else { _summaryB = _lastSummary; _txtPathB.Text = jsonPath; }
            if (_summaryA != null && _summaryB != null) RunAbComparisonUi();
        }

        void BrowseSummaryJson(bool isA)
        {
            using (var ofd = new OpenFileDialog { Filter = "测试摘要 JSON (*_summary.json)|*_summary.json|所有 JSON (*.json)|*.json", InitialDirectory = Directory.Exists(Path.Combine(_workDir, "logs")) ? Path.Combine(_workDir, "logs") : _workDir })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                if (isA) { _txtPathA.Text = ofd.FileName; _summaryA = ReportAndCompare.LoadSummaryJson(ofd.FileName); }
                else { _txtPathB.Text = ofd.FileName; _summaryB = ReportAndCompare.LoadSummaryJson(ofd.FileName); }
            }
        }

        void RunAbComparisonUi()
        {
            try
            {
                if (_summaryA == null && File.Exists(_txtPathA.Text.Trim())) _summaryA = ReportAndCompare.LoadSummaryJson(_txtPathA.Text.Trim());
                if (_summaryB == null && File.Exists(_txtPathB.Text.Trim())) _summaryB = ReportAndCompare.LoadSummaryJson(_txtPathB.Text.Trim());
                if (_summaryA == null || _summaryB == null)
                {
                    MessageBox.Show(this, "请先分别选定基准 A 和对照 B 的摘要 JSON。", "缺少对照样本", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                List<string> warns;
                string rep = ReportAndCompare.BuildAbComparisonReport(_summaryA, _summaryB, out warns);
                bool hasUnconfirmedPwr = ReportAndCompare.HasUnconfirmedPowerCycle(_summaryA, _summaryB);
                _txtAbReport.Text = rep;
                if (hasUnconfirmedPwr)
                {
                    _lblAbBanner.BackColor = Color.FromArgb(165, 28, 28);
                    _lblAbBanner.ForeColor = Color.White;
                    _lblAbBanner.Text = "  ⚠ 未确认物理断电 (" + warns.Count + " 项告警)： " + string.Join("；", warns.ToArray());
                }
                else if (warns.Count == 0)
                {
                    _lblAbBanner.BackColor = Color.FromArgb(24, 92, 58);
                    _lblAbBanner.ForeColor = Color.White;
                    _lblAbBanner.Text = "  ✓ 配置一致性核验 PASS — A 与 B 的连接方式、回报率、DPI、LOD、8B 槽与断电重启状态完全一致。";
                }
                else
                {
                    _lblAbBanner.BackColor = Color.FromArgb(135, 86, 16);
                    _lblAbBanner.ForeColor = Color.White;
                    _lblAbBanner.Text = "  ⚠ 配置不一致 WARNING (" + warns.Count + " 项)： " + string.Join("；", warns.ToArray());
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "生成 A/B 报告失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void SaveAbReportTxt()
        {
            if (string.IsNullOrEmpty(_txtAbReport.Text)) return;
            using (var sfd = new SaveFileDialog { Filter = "文本报告 (*.txt)|*.txt", FileName = "AB_Compare_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt" })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                    File.WriteAllText(sfd.FileName, _txtAbReport.Text, new UTF8Encoding(false));
            }
        }

        // ====================================================================
        // UI 辅助工厂
        // ====================================================================
        Button MakeBtn(string text, Point loc, Size sz, Color back, Color fore)
        {
            var b = new Button { Text = text, Location = loc, Size = sz, BackColor = back, ForeColor = fore, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Color.FromArgb(72, 84, 102);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        NumericUpDown AddThresh(Panel parent, string label, ref int x, decimal val, decimal min, decimal max, int decimals)
        {
            var l = new Label { Text = label, Location = new Point(x, 54), AutoSize = true, ForeColor = FgMuted };
            parent.Controls.Add(l);
            int lw = TextRenderer.MeasureText(label, Font).Width;
            x += lw + 4;
            var n = new NumericUpDown {
                Location = new Point(x, 51), Width = 58, DecimalPlaces = decimals, Minimum = min, Maximum = max, Value = val,
                BackColor = BgInput, ForeColor = FgText
            };
            parent.Controls.Add(n);
            x += 66;
            return n;
        }

        Label MakeKpiCard(string title, string initVal, out Panel card)
        {
            card = new Panel { Dock = DockStyle.Fill, BackColor = BgPanel, Margin = new Padding(4), Padding = new Padding(10, 8, 10, 8) };
            var lt = new Label { Text = title, Dock = DockStyle.Top, Height = 20, ForeColor = FgMuted, Font = new Font("Microsoft YaHei UI", 8.4f) };
            var lv = new Label { Text = initVal, Dock = DockStyle.Fill, ForeColor = FgText, Font = new Font("Segoe UI", 12f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
            card.Controls.Add(lv);
            card.Controls.Add(lt);
            return lv;
        }

        void AppendLog(string msg)
        {
            if (_txtFlashLog == null) return;
            _txtFlashLog.AppendText(string.Format("[{0}] {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), msg));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { _blMonitorTimer.Stop(); } catch { }
            try { _recUiTimer.Stop(); } catch { }
            try { _recorder.Dispose(); } catch { }
            try { _transport.Dispose(); } catch { }
            base.OnFormClosing(e);
        }
    }
}
#endif
