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
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ViperConfig4
{
    // 全局滚轮保护过滤器：阻止鼠标滚轮误改下拉框、数字输入框和滑块
    public class WheelGuardFilter : IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL) return false;
            Control c = Control.FromHandle(m.HWnd);
            // 也检查当前鼠标光标下的控件（Win10/11 默认支持非聚焦滚轮）
            Control underMouse = FindControlAtCursor();
            if (IsGuarded(c) || IsGuarded(underMouse))
            {
                return true; // 吞掉滚轮消息，防止误修改选项值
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
                if (cb != null) return !cb.DroppedDown; // 未展开下拉列表时彻底禁用滚轮
                c = c.Parent;
            }
            return false;
        }
    }

    public partial class MainForm : Form
    {
        static readonly Color C_BG = Ui.Canvas, C_INPUT = Ui.Field, C_TEXT = Ui.Ink, C_MUTED = Ui.Muted;
        static readonly Color C_ACCENT = Ui.Green, C_WARN = Color.FromArgb(244,190,90), C_ERR = Ui.Error;

        readonly ViperTransport _transport = new ViperTransport();
        DeviceSnapshot _snap = new DeviceSnapshot();
        readonly bool _previewMode;
        bool _zh = true;
        int _currentTab = 0;
        bool _loadingUi = false;
        bool _readingDevice;
        Task _pendingRead;
        System.Windows.Forms.Timer _hotplugTimer;
        bool _checkingHotplug;

        // 顶栏与底栏控件
        UiCombo _cmbDevices;
        Label _lblFwBadge, _lblHookBadge, _lblBatBadge, _lblStatus;
        Button _btnRefresh, _btnImport, _btnExport, _btnLang, _btnUndo, _btnRedo, _btnSponsor;
        UiButton _btnApply;

        string L(string zh, string en) { return _zh ? zh : en; }

        // 全局 Undo / Redo 历史栈（每条记录保存修改前后完整设备快照）
        class HistoryItem { public string Desc; public DeviceSnapshot Before; public DeviceSnapshot After; }
        readonly Stack<HistoryItem> _undoStack = new Stack<HistoryItem>();
        readonly Stack<HistoryItem> _redoStack = new Stack<HistoryItem>();

        public const int PageCount = 9;
        readonly UiButton[] _navBtns = new UiButton[PageCount];
        readonly Panel[] _pages = new Panel[PageCount];
        bool _hasNewFirmware = false;

        // Page 0: 性能与基础
        readonly int[] _rateVals = new[] { 1000, 2000, 4000, 8000 };
        readonly int[] _scanVals = new[] { 1000, 2000, 4000, 8000, 16000 };
        readonly UiButton[] _rateBtns = new UiButton[4];
        readonly UiButton[] _scanBtns = new UiButton[5]; // 传感器刷新率：1K / 2K / 4K / 8K / 16K
        int _selectedRate = 8000; // 当前选中的 USB 回报率 (1000/2000/4000/8000)
        int _selectedScanHz = 8000; // 当前选中的传感器刷新率具体数值 (1000/2000/4000/8000/16000)
        int SelectedUsbHz() { return _selectedRate >= 16000 ? 8000 : (_selectedRate > 0 ? _selectedRate : 1000); }
        bool SelectedWants16K() { return _selectedScanHz == 16000; }
        bool IsWiredSnap() { return _snap != null && _snap.Pid == 0x00E5; }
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
        CheckBox _chkSplitXY;
        readonly UiButton[] _stages = new UiButton[5];
        readonly UiNumber[] _dpiX = new UiNumber[5], _dpiY = new UiNumber[5];
        int _stageCount = 1, _activeStage;
        Button _btnAddStage, _btnDelStage;
        UiButton _lodSym, _lodAsym;
        SmoothSlider _sldLodLift, _sldLodLand;
        Label _lblLodLiftVal, _lblLodLandVal;
        UiNumber _numSleep, _numLowBat;
        Label _ledStatus;
        readonly UiCombo[] _cmbLeds = new UiCombo[3];

        // Page 1: 动态灵敏度与角度
        SmoothSlider _trkAngle;
        Button _btnAngleZero;
        CheckBox _chkDynEn;
        UiCombo _cmbDynMode;
        UiNumber _numDynThresh;
        CurveCanvas _curveCanvas;
        Button _btnCurveFlat;

        // Sensor & Frame Sync
        Label _lblSensorRegs, _lblHookNotice, _lblFsPersist;
        Label _lblDzVal, _lblLandVal;
        RegisterToggle _btnToggleDev;
        readonly UiButton[] _presetBtns = new UiButton[4];
        bool _presetBusy = false;
        UiCheck _tglFrameSync;
        SmoothSlider _sldDeadzone, _sldLanding;
        CheckBox _chkDisableRest, _chkAngleSnap, _chkDownshift;
        Button _btnRestoreSensor;
        UiNumber _numDbgBank, _numDbgReg, _numDbgVal;
        CheckBox _chkDbgUnlockWrite;
        Button _btnDbgRead, _btnDbgWrite, _btnLiveSpi;
        Label _lblDbgOut;

        // Page 3: 8K 帧率实测与按键
        bool _sampling, _showBindings;
        UiButton _btnSampling, _btnRawReset;
        Label _samplingState, _emptyBindings, _samplingMode;
        readonly Label[] _stats = new Label[5];
        TimingGraph _timingGraph;
        ListView _lvButtons;
        System.Windows.Forms.Timer _rawUiTimer;
        long _lastQpc = 0;
        readonly Queue<double> _recentIntervalsUs = new Queue<double>(400);
        double _peakHz = 0;
        int _totalPackets = 0;

        // Page 4: 固件与更新中心
        Label _lblFwCurBig, _lblFwDongle, _lblFwConnHint, _lblFwCheckResult, _lblFwSha;
        TextBox _txtManifestUrl;
        Button _btnCheckUpdate, _btnOpenOfficial, _btnDoUpdate, _btnDoRollback;
        UiCombo _cmbReleases;
        TextBox _txtChangelog;
        FirmwareManifest _manifest;

        // Raw Input Win32 Interop
        const int WM_INPUT = 0x00FF;
        const int WM_DEVICECHANGE = 0x0219;
        const int DBT_DEVNODES_CHANGED = 0x0007, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;
        const int RID_INPUT = 0x10000003;

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, wParam; }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        bool _startupComplete;

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_COMPOSITED = 0x02000000;
                var cp = base.CreateParams;
                // DoubleBuffered alone does not cover the sidebar and other child windows.
                if (!_startupComplete) cp.ExStyle |= WS_EX_COMPOSITED;
                return cp;
            }
        }

        public MainForm(bool previewMode, bool startChinese)
        {
            _previewMode = previewMode;
            Opacity = 0;
            Ui.DarkChrome(this);
            Ui.Chinese = _zh = startChinese;
            Text = "Razer Viper V4 Pro";
            try { var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (ic != null) Icon = ic; } catch { }
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Math.Min(1312, Screen.PrimaryScreen.WorkingArea.Width - 20),
                Math.Min(822, Screen.PrimaryScreen.WorkingArea.Height - 48));
            MinimumSize = new Size(1024, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = C_BG;
            ForeColor = C_TEXT;
            Font = Ui.Font(15);
            DoubleBuffered = true;
            KeyPreview = true;
            KeyDown += (s, e) => {
                if (_readingDevice || _presetBusy) return;
                if (e.KeyData == (Keys.Control | Keys.Shift | Keys.R)) { EmergencyClearPersistSlot(); e.SuppressKeyPress = true; }
                else if (e.KeyData == (Keys.Control | Keys.S) && _currentTab <= 2) { ApplyCurrentPage(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Z) { PerformUndo(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.Y) { PerformRedo(); e.Handled = true; }
            };

            BuildLayout();
            ApplyLanguage();

            _rawUiTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _rawUiTimer.Tick += (s, e) => RefreshTimingUi();
            if (!_previewMode)
            {
                _hotplugTimer = new System.Windows.Forms.Timer { Interval = 500 };
                _hotplugTimer.Tick += CheckHotplug;
            }
            Deactivate += (s,e) => SetSampling(false);

            Task initialRead = null;
            Load += (s, e) => {
                if (_previewMode) LoadPreviewData();
                else initialRead = ReadSnapshotAndBindAsync(DeviceRead.Discover, captureBackdrop: false);
            };
            Shown += async (s, e) => {
                // Show a painted frame immediately, even when discovery is still running.
                Refresh();
                Opacity = 1;
                if (initialRead != null)
                {
                    bool pending = !initialRead.IsCompleted;
                    await initialRead;
                    if (IsDisposed || Disposing) return;
                    if (pending) Refresh();
                }
                // Only composite through the first reveal of the controls under the overlay.
                _startupComplete = true;
                UpdateStyles();
            };
        }

        static string DescribeDeadzone(int v, bool zh)
        {
            if (v == 0) return zh ? "0 · 关闭" : "0 · Off";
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
            if (v == 0) return zh ? "0 · 关闭" : "0 · Off";
            if (v == 2) return zh ? "2 · V3 Pro 等效" : "2 · V3 Pro equivalent";
            if (v <= 3) return string.Format(zh ? "{0} · 低阻尼" : "{0} · Low damping", v);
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

        public void SelectTabForCapture(int idx)
        {
            SwitchTab(idx);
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
                Ui.DarkChrome(dlg);
                dlg.Text = L("支持原作者 · ", "Support the original author · ") + Program.ProductName;
                dlg.ClientSize = new Size(468, hasQr ? 496 : 312);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = C_BG; dlg.ForeColor = C_TEXT;
                dlg.Font = new Font("Microsoft YaHei UI", 9.2f);
                if (Icon != null) dlg.Icon = Icon;

                var lblH = new Label
                {
                    Text = L("支持原作者", "Support the original author"),
                    Font = Ui.Font(19, true),
                    ForeColor = Ui.Ink,
                    Location = new Point(22, 16), AutoSize = true
                };
                var lblDesc = new Label
                {
                    Text = L("原作者：Qiye-Theideamaker\n非商业开源项目，禁止商用和未经授权的转载。",
                             "Original author: Qiye-Theideamaker\nNon-commercial use only. No unauthorized reposting."),
                    ForeColor = C_MUTED,
                    Location = new Point(22, 50), Size = new Size(424, 42)
                };

                Action<string> openUrl = (u) => { if (string.IsNullOrEmpty(u)) return; try { Process.Start(new ProcessStartInfo { FileName = u, UseShellExecute = true }); } catch { } };

                var bXy = MakeMiniBtn(L("在闲鱼支持作者", "Support on Goofish"), new Point(22, 104), 278);
                bXy.Height = 38; bXy.Primary = true; bXy.Glyph = "heart";
                bXy.Click += (s, e) => openUrl(xianyuUrl);

                var bCopyXy = MakeMiniBtn(L("复制链接", "Copy link"), new Point(308, 104), 138);
                bCopyXy.Glyph = "copy";
                bCopyXy.Height = 38;
                bCopyXy.Click += (s, e) => { try { Clipboard.SetText(xianyuUrl); } catch { } SetStatus(L("✓ 已复制闲鱼支持链接", "✓ Goofish link copied"), C_ACCENT); };

                var bXyHome = MakeMiniBtn(L("作者闲鱼主页", "Goofish profile"), new Point(22, 150), 206);
                bXyHome.Glyph = "arrow-up-right";
                bXyHome.Height = 34;
                bXyHome.Click += (s, e) => openUrl(xianyuHome);

                var bGh = MakeMiniBtn(L("GitHub 仓库", "GitHub repository"), new Point(238, 150), 208);
                bGh.Height = 34; bGh.Glyph = "arrow-up-right";
                bGh.Click += (s, e) => openUrl(ghUrl);

                var bQq = MakeMiniBtn(L("复制 QQ 群号 572340722", "Copy QQ group 572340722"), new Point(22, 192), 424);
                bQq.Height = 34; bQq.Glyph = "copy";
                bQq.Click += (s, e) => { try { Clipboard.SetText(ErrorReporter.QQ_GROUP); } catch { } SetStatus(L("✓ 已复制 QQ 群号：572340722", "✓ Copied QQ Group: 572340722"), C_ACCENT); };

                var txtUrl = new TextBox
                {
                    Text = xianyuUrl, ReadOnly = true, Location = new Point(22, 234), Size = new Size(424, 22),
                    BackColor = C_INPUT, ForeColor = C_MUTED, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 8.2f)
                };

                dlg.Controls.AddRange(new Control[] { lblH, lblDesc, bXy, bCopyXy, bXyHome, bGh, bQq, txtUrl });

                if (hasQr)
                {
                    int qx = 50;
                    if (wxImg != null)
                    {
                        var pb = new PictureBox { Location = new Point(qx, 266), Size = new Size(164, 164), SizeMode = PictureBoxSizeMode.Zoom, ImageLocation = wxImg, BackColor = Color.White };
                        var lb = new Label { Text = L("微信赞赏", "WeChat Pay"), Location = new Point(qx, 434), Size = new Size(164, 18), TextAlign = ContentAlignment.MiddleCenter, ForeColor = C_ACCENT };
                        dlg.Controls.AddRange(new Control[] { pb, lb });
                        qx += 200;
                    }
                    if (aliImg != null)
                    {
                        var pb = new PictureBox { Location = new Point(qx, 266), Size = new Size(164, 164), SizeMode = PictureBoxSizeMode.Zoom, ImageLocation = aliImg, BackColor = Color.White };
                        var lb = new Label { Text = L("支付宝赞赏", "Alipay"), Location = new Point(qx, 434), Size = new Size(164, 18), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Ui.Ink };
                        dlg.Controls.AddRange(new Control[] { pb, lb });
                    }
                }

                var btnClose = MakeMiniBtn(L("关闭", "Close"), new Point(358, dlg.ClientSize.Height - 42), 88);
                btnClose.Click += (s, e) => dlg.Close();
                dlg.Controls.Add(btnClose);
                dlg.ShowDialog(this);
            }
        }

        void SetStatus(string msg, Color color)
        {
            _lblStatus.Text = msg;
            Tip(_lblStatus, msg);
            _lblStatus.ForeColor = color;
            if (color == C_ERR) ErrorReporter.Log("ERR", msg);
            else if (color == C_WARN) ErrorReporter.Log("WARN", msg);
        }

        enum DeviceRead { Current, Reconnect, Discover, LiveRegisters }

        async void CheckHotplug(object sender, EventArgs e)
        {
            _hotplugTimer.Stop();
            if (_readingDevice || _checkingHotplug || !Enabled) { _hotplugTimer.Start(); return; }
            _checkingHotplug = true;
            try
            {
                // Compare only Viper interfaces before interrupting the current page.
                var devices = await Task.Run(() => ViperTransport.Discover());
                if (IsDisposed || Disposing || _hotplugTimer == null || _hotplugTimer.Enabled) return;
                if (_readingDevice || !Enabled) { _hotplugTimer.Start(); return; }
                if (devices.Count == _cmbDevices.Items.Count &&
                    _cmbDevices.Items.Cast<DeviceEntry>().All(old => devices.Exists(d =>
                        string.Equals(d.Path, old.Path, StringComparison.OrdinalIgnoreCase)))) return;
                await ReadSnapshotAndBindAsync(DeviceRead.Discover, discovered: devices);
            }
            catch (Exception ex) { ErrorReporter.Log("WARN", "USB hotplug: " + ex.Message); }
            finally { _checkingHotplug = false; }
        }

        async void RefreshDevices()
        {
            await ReadSnapshotAndBindAsync(DeviceRead.Discover);
        }

        async void ConnectSelectedDevice()
        {
            await ReadSnapshotAndBindAsync(DeviceRead.Reconnect);
        }

        async Task<bool> ReadSnapshotAndBindAsync(DeviceRead source = DeviceRead.Current, bool captureBackdrop = true,
            List<DeviceEntry> discovered = null)
        {
            if (_readingDevice || IsDisposed) return false;
            var device = _cmbDevices.SelectedItem as DeviceEntry;
            if (!_previewMode && source == DeviceRead.Reconnect && device == null) return false;

            SetSampling(false);
            var previousFocus = ActiveControl;
            _readingDevice = true;
            try
            {
                using (var overlay = new DeviceReadOverlay(L("正在读取设备状态", "Reading device status"),
                    captureBackdrop ? this : null))
                {
                    Controls.Add(overlay);
                    overlay.BringToFront();
                    _rail.Enabled = _sidebar.Enabled = _workspace.Enabled = _foot.Enabled = false;
                    overlay.Focus();

                    if (source == DeviceRead.LiveRegisters)
                        return await ReadRegisterComparisonAsync();

                    if (_previewMode)
                    {
                        // Manual refresh previews the loading state without touching HID.
                        await Task.Delay(1500);
                        if (IsDisposed) return false;
                        LoadPreviewData();
                        return true;
                    }

                    if (source == DeviceRead.Discover)
                    {
                        var devices = discovered ?? await Task.Run(() => ViperTransport.Discover());
                        if (IsDisposed) return false;
                        _loadingUi = true;
                        try
                        {
                            _cmbDevices.Items.Clear();
                            foreach (var entry in devices) _cmbDevices.Items.Add(entry);
                            if (devices.Count > 0) _cmbDevices.SelectedIndex = 0;
                        }
                        finally { _loadingUi = false; }
                        if (devices.Count == 0)
                            return DeviceReadFailed(L("未检测到设备，请检查 USB 或接收器后刷新。", "Check the USB cable or receiver and refresh."), C_WARN);
                        device = devices[0];
                    }

                    if (source != DeviceRead.Current) _chkDbgUnlockWrite.Checked = false;
                    string migrationNotice = null;
                    var read = Task.Run(() => {
                        if (source != DeviceRead.Current && !_transport.Open(device)) return null;
                        return ReadWithFirmwareMigration(out migrationNotice);
                    });
                    _pendingRead = read;
                    var snapshot = await read;
                    if (IsDisposed) return false;
                    if (snapshot == null)
                        return DeviceReadFailed(L("无法打开设备 HID 接口", "Could not open the HID interface."), C_ERR);

                    if (source != DeviceRead.Current || !_snap.Connected || !snapshot.Connected ||
                        _snap.FirmwareVersion != snapshot.FirmwareVersion || migrationNotice != null) ClearHistory();
                    _snap = snapshot;
                    BindSnapshotToUi();
                    UpdateBadges();
                    CheckFirmwareUpdates(true);
                    if (!string.IsNullOrEmpty(migrationNotice))
                    {
                        SetStatus(migrationNotice, C_WARN);
                        MessageBox.Show(this, migrationNotice, L("固件迁移", "Firmware migration"),
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else if (_snap.Connected)
                        SetStatus("", C_MUTED);
                    else
                        SetStatus(L("当前无线接口鼠标侧未响应（可能处于休眠或已插 USB 线），请唤醒鼠标或切换至 00E5 有线接口。", "Mouse interface did not respond (sleeping or on USB cable)."), C_WARN);
                    return _snap.Connected;
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed) return false;
                return DeviceReadFailed(L("读取设备状态失败：", "Could not read device status: ") + ex.Message, C_ERR);
            }
            finally
            {
                _pendingRead = null;
                _readingDevice = false;
                if (!IsDisposed)
                {
                    _rail.Enabled = _sidebar.Enabled = _workspace.Enabled = _foot.Enabled = true;
                    if (previousFocus != null && previousFocus.CanSelect) ActiveControl = previousFocus;
                }
            }
        }

        bool DeviceReadFailed(string message, Color color)
        {
            _transport.Close();
            ClearHistory();
            _chkDbgUnlockWrite.Checked = false;
            _snap = new DeviceSnapshot();
            BindSnapshotToUi();
            UpdateBadges();
            SetStatus(message, color);
            return false;
        }

        void LoadPreviewData()
        {
            _snap = new DeviceSnapshot
            {
                Connected = true, Pid = 0x00E6, FirmwareVersion = "1.13.00", HookActive = true,
                BatteryPercent = 88, Charging = 0, PollingRateHz = 8000, ActiveStage = 2,
                LodAsymmetric = true, LodLift = 11, LodLand = 3, SleepSeconds = 300, LowBatteryPercent = 30,
                DynEnabled = false, DynMode = 3, DynThreshold = 0, RotationAngle = 0, CustomCurveValid = true,
                ButtonsValid = true, HasDongleLeds = true, DongleLeds = new byte[] { 1, 2, 3 }
            };
            _snap.Stages.Add(new DpiStage { Index = 1, X = 800, Y = 800, Extra = 400 });
            _snap.Stages.Add(new DpiStage { Index = 2, X = 1600, Y = 1600, Extra = 800 });
            for (int i = 0; i < 250; i++) _snap.CustomCurve[i] = 1.0f;
            _snap.ButtonIds = new byte[] { 1, 2, 3, 4, 5, 96, 9, 10 };
            for (int i = 0; i < 8; i++)
            {
                _snap.ButtonRecords[0, i] = ViperTransport.GetDefaultButtonRecord(_snap.ButtonIds[i]);
                _snap.ButtonRecords[1, i] = ViperTransport.GetDefaultButtonRecord(_snap.ButtonIds[i]);
            }
            _snap.Sensor = new SensorTelemetry
            {
                Valid = true, ProductId = 0x5A, Reg0_07 = 0xE7, Reg0_0F = 0x01, Reg0_10 = 0x01,
                Reg0_40 = 0x83, Reg0_56 = 0x00, Reg5_44 = 0x04,
                Reg6_53 = 0x02, Reg6_57 = 0x64, Reg6_6B = 0x00, Reg7_42 = 0x32, Reg7_51 = 0x1C, Reg7_53 = 0x00,
                Reg7_7C = 0x02, Reg7_7D = 0x02, Reg12_4D = 0x02, Reg12_6B = 0x2F,
                Reg24_40 = 0x41, Reg24_41 = 0x11, Reg24_44 = 0x0A, Reg24_46 = 0x80, Reg24_54 = 0x02,
                PersistSupported = true, PersistActive = true, PersistFlags = 1, PersistLandA = 2, PersistLandB = 2
            };
            _cmbDevices.Items.Clear();
            _cmbDevices.Items.Add("RAZER VIPER V4 PRO");
            _cmbDevices.SelectedIndex = 0;
            BindSnapshotToUi();
            UpdateBadges();
            CheckFirmwareUpdates(true);
            SetStatus("", C_MUTED);
        }

        void UpdateBadges()
        {
            _link.Text = _previewMode ? L("离线预览", "Offline preview") : !_snap.Connected ? L("未连接", "Not connected") :
                _snap.Pid == 0x00E5 ? L("USB 有线", "USB wired") : L("无线", "Wireless");
            bool hasDongle = !string.IsNullOrEmpty(_snap.DongleVersion) && _snap.DongleVersion != "-";
            _lblFwBadge.Text = "FW " + _snap.FirmwareVersion;
            if (_snap.HookActive)
            {
                _lblHookBadge.Text = _snap.Sensor.PersistSupported ? "Livehook Flash" : "Livehook";
            }
            else
            {
                _lblHookBadge.Text = _snap.Connected ? L("原厂固件", "Stock") : "";
            }
            _lblBatBadge.Text = _snap.BatteryPercent >= 0 ? _snap.BatteryPercent + "%" : "-";
            _lblBatBadge.Invalidate();
            _batteryPanel.Invalidate();
            Tip(_lblHookBadge, string.Format("Sensor ID: 0x{0:X2}", _snap.Sensor.ProductId));

            // 同步更新第 5 页实时固件状态卡片
            if (_lblFwCurBig != null)
            {
                string kind = !_snap.Connected ? L("未连接", "Offline") :
                    (_snap.Sensor.PersistSupported ? L("Livehook 掉电持久化版", "Livehook Persistent Flash") :
                    (_snap.HookActive ? L("Livehook 实时版", "Livehook Live") : L("原厂固件", "Stock Firmware")));
                _lblFwCurBig.Text = _snap.Connected
                    ? string.Format(L("鼠标当前版本：v{0}  ({1})", "Mouse FW: v{0}  ({1})"), _snap.FirmwareVersion, kind)
                    : L("鼠标当前版本：未检测到在线鼠标", "Mouse FW: No online mouse detected");
                _lblFwDongle.Text = hasDongle ? (L("接收器固件：v", "Dongle FW: v") + _snap.DongleVersion) :
                    IsWiredSnap() ? L("接收器固件：USB 有线模式", "Dongle FW: USB Wired") : L("接收器固件：未知", "Dongle FW: Unknown");
                _lblFwConnHint.Text = _snap.Connected
                    ? string.Format(L("当前通道：PID 0x{0:X4} ({1})  |  传感器芯片：0x{2:X2}  |  轮询率：{3} Hz",
                                      "Link: PID 0x{0:X4} ({1})  |  Sensor ID: 0x{2:X2}  |  Polling: {3} Hz"),
                        _snap.Pid, _snap.Pid == 0x00E5 ? L("USB 有线 · 可直接刷写/回滚", "USB Wired · Ready to flash") : L("无线模式 · 刷写需先插 USB 线", "Wireless · Plug USB to flash"),
                        _snap.Sensor.Valid ? _snap.Sensor.ProductId : (byte)0, _snap.PollingRateHz)
                    : L("连接鼠标后刷新设备", "Connect the mouse and refresh devices.");
            }
        }

        void BindSnapshotToUi(bool rememberSettings = true)
        {
            _loadingUi = true;
            try
            {
                _selectedRate = (_snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000);
                _selectedScanHz = HwScanHz();
                HighlightRateButtons();

                _stageCount = Math.Max(1, Math.Min(5, _snap.Stages.Count));
                _multiCount = 2;
                _multiActive = 0;
                bool split = false;
                for (int i = 0; i < _snap.Stages.Count && i < 5; i++)
                {
                    _dpiX[i].Value = Math.Max(100, Math.Min(50000, _snap.Stages[i].X));
                    _dpiY[i].Value = Math.Max(100, Math.Min(50000, _snap.Stages[i].Y));
                    if (_snap.Stages[i].X != _snap.Stages[i].Y) split = true;
                    if (_snap.Stages[i].X % 50 != 0 || _snap.Stages[i].Y % 50 != 0) _fineDpi.Checked = true;
                }
                _activeStage = Math.Max(0, Math.Min(_stageCount - 1, _snap.ActiveStage - 1));
                _chkSplitXY.Checked = split;
                UpdateDpiSplitUi();

                SetLodSettings(_snap.LodAsymmetric, _snap.LodPreset, _snap.LodLift, _snap.LodLand);

                _numSleep.Value = Math.Max(0, Math.Min(65535, _snap.SleepSeconds));
                _numLowBat.Value = Math.Max(5, Math.Min(100, _snap.LowBatteryPercent));

                for (int i = 0; i < 3; i++)
                {
                    _cmbLeds[i].Enabled = _snap.HasDongleLeds;
                    _cmbLeds[i].SelectedIndex = _snap.DongleLeds[i] <= 4 ? _snap.DongleLeds[i] : -1;
                }
                _ledStatus.Text = _snap.HasDongleLeds ? L("已连接", "Connected") : L("需连接无线接收器", "Wireless receiver required");

                _trkAngle.Value = Math.Max(-44, Math.Min(44, _snap.RotationAngle));
                _chkDynEn.Checked = _snap.DynEnabled;
                _cmbDynMode.SelectedIndex = Math.Max(0, Math.Min(3, _snap.DynMode));
                _numDynThresh.Value = Math.Max(0, Math.Min(250, _snap.DynThreshold));
                _curveCanvas.LoadFrom250(_snap.CustomCurve);

                var t = _snap.Sensor;
                UpdateSideBySideRegUi(t, null, _snap.PollingRateHz, 0, 0);
                bool hookOn = _snap.Connected && _snap.HookActive && t.Valid;
                foreach (var button in _presetBtns) button.Enabled = hookOn;
                if (!hookOn) _chkDbgUnlockWrite.Checked = false;
                bool isV7 = ViperTransport.IsPersistV7(_snap.FirmwareVersion);
                if (!hookOn)
                {
                    _lblHookNotice.Text = L("需 Livehook 固件", "Livehook required");
                    _lblHookNotice.ForeColor = C_WARN;
                }
                else if (isV7)
                {
                    _lblHookNotice.Text = L("板载保存", "Onboard memory");
                    _lblHookNotice.ForeColor = C_ACCENT;
                }
                else if (t.PersistSupported)
                {
                    _lblHookNotice.Text = L("仅保存死区与平滑", "Deadzone & smoothing saved");
                    _lblHookNotice.ForeColor = C_ACCENT;
                }
                else
                {
                    _lblHookNotice.Text = L("重启后重置", "Resets on restart");
                    _lblHookNotice.ForeColor = C_WARN;
                }
                _chkDisableRest.Enabled = _chkAngleSnap.Enabled = _chkDownshift.Enabled =
                    _sldDeadzone.Enabled = _sldLanding.Enabled = _btnRestoreSensor.Enabled =
                    _tglFrameSync.Enabled = _btnLiveSpi.Enabled = _btnDbgRead.Enabled = _chkDbgUnlockWrite.Enabled = hookOn;
                _btnDbgWrite.Enabled = hookOn && _chkDbgUnlockWrite.Checked;

                if (hookOn)
                {
                    _chkDisableRest.Checked = t.DisableRest;
                    _chkAngleSnap.Checked = (t.AngleSnapping == 1);
                    _chkDownshift.Checked = t.CpiDownshift;
                    int dz = Math.Max(0, Math.Min(63, t.DeadzoneRaw));
                    _sldDeadzone.SetValue(dz, _presetBusy);
                    _lblDzVal.Text = DescribeDeadzone(dz, _zh);
                    int lv = RegsToLandingSlider(t.Reg12_4D, t.Reg24_54);
                    _sldLanding.SetValue(lv, _presetBusy);
                    _lblLandVal.Text = DescribeLanding(lv, _zh);
                }
                UpdateFrameSyncControlsState();
                HighlightSmoothingPreset();

                _lvButtons.Items.Clear();
                _emptyBindings.Visible = !_snap.ButtonsValid;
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
            if (rememberSettings) RememberSettings();
        }

        void UpdateHistoryButtons()
        {
            _btnUndo.Visible = _btnUndo.Enabled = _undoStack.Count > 0;
            _btnRedo.Visible = _btnRedo.Enabled = _redoStack.Count > 0;
            _btnUndo.Left = _redoStack.Count > 0 ? 0 : 40;
            Tip(_btnUndo, L("撤销", "Undo") + " (" + _undoStack.Count + ")");
            Tip(_btnRedo, L("重做", "Redo") + " (" + _redoStack.Count + ")");
        }

        void ClearHistory()
        {
            _undoStack.Clear();
            _redoStack.Clear();
            UpdateHistoryButtons();
        }

        void PushHistory(string desc, DeviceSnapshot before, DeviceSnapshot after)
        {
            if (before.Pid != after.Pid || before.FirmwareVersion != after.FirmwareVersion) return;
            _undoStack.Push(new HistoryItem { Desc = desc, Before = before, After = after });
            _redoStack.Clear();
            UpdateHistoryButtons();
        }

        async void PerformUndo()
        {
            if (_undoStack.Count == 0 || _previewMode || !_snap.Connected) return;
            var item = _undoStack.Pop();
            string sum;
            bool ok = _transport.ApplySnapshotDiff(_snap, item.Before, out sum);
            _redoStack.Push(item);
            UpdateHistoryButtons();
            if (!await ReadSnapshotAndBindAsync()) return;
            SetStatus(ok ? L("已撤销", "Undone") : L("部分更改未撤销", "Some changes could not be undone"), ok ? C_ACCENT : C_WARN);
            Tip(_lblStatus, item.Desc + " (" + sum + ")");
        }

        async void PerformRedo()
        {
            if (_redoStack.Count == 0 || _previewMode || !_snap.Connected) return;
            var item = _redoStack.Pop();
            string sum;
            bool ok = _transport.ApplySnapshotDiff(_snap, item.After, out sum);
            _undoStack.Push(item);
            UpdateHistoryButtons();
            if (!await ReadSnapshotAndBindAsync()) return;
            SetStatus(ok ? L("已重做", "Redone") : L("部分更改未重做", "Some changes could not be redone"), ok ? C_ACCENT : C_WARN);
            Tip(_lblStatus, item.Desc + " (" + sum + ")");
        }

        bool WriteSensorEdits(byte fpsMode, bool high, bool syncOff)
        {
            byte dz = (byte)_sldDeadzone.Value;
            byte landA, landB;
            LandingSliderToRegs(_sldLanding.Value, out landA, out landB);
            var t = _snap.Sensor;
            if (t.PersistSupported && high && syncOff)
                return _transport.WritePersistentSensor16KAsync(_chkDisableRest.Checked, _chkAngleSnap.Checked,
                    _chkDownshift.Checked, dz, landA, landB, fpsMode);
            if (t.PersistSupported)
                return _transport.WritePersistentSensor(_chkDisableRest.Checked, _chkAngleSnap.Checked, _chkDownshift.Checked,
                    dz, landA, landB, high, syncOff, fpsMode);

            bool ok = _transport.SpiModifyBits(0, 0x40, 0x80, _chkDisableRest.Checked ? (byte)0x80 : (byte)0x00);
            ok &= _transport.SpiWriteVerified(0, 0x56, _chkAngleSnap.Checked ? (byte)0x0D : (byte)0x00);
            ok &= _transport.SpiModifyBits(5, 0x44, 0x40, _chkDownshift.Checked ? (byte)0x40 : (byte)0x00);
            ok &= _transport.SpiModifyBits(6, 0x6B, 0x3F, dz);
            ok &= _transport.WriteLandingSmoothing(landA, landB);
            return ok;
        }

        async void ApplyCurrentPage()
        {
            if (_previewMode) { PreviewNotice(); return; }
            if (!_snap.Connected) { SetStatus(L("请先连接设备", "No device connected"), C_ERR); return; }

            var beforeSnap = _snap.Clone();
            var log = new List<string>();
            bool allOk = true;
            bool powerCycle = false;
            bool verifySensor = false;
            int usb = SelectedUsbHz();
            byte fps = 0;
            bool high = false, syncOff = false;

            if (_currentTab == 0)
            {
                var sensor = _snap.Sensor;
                string reason;
                if (!IsScanAllowed(usb, _selectedScanHz, out reason))
                {
                    _selectedScanHz = ViperTransport.DefaultScanHzForPolling(usb, IsWiredSnap());
                    HighlightRateButtons();
                    UpdateFrameSyncControlsState();
                }
                ViperTransport.ResolveSensorWriteParams(usb, _selectedScanHz, IsWiredSnap(), out fps, out high);
                syncOff = _snap.HookActive && !_tglFrameSync.Checked;
                if (syncOff && !ViperTransport.CanDisableFrameSync(usb, high, _snap.HookActive,
                    sensor.PersistSupported, _snap.FirmwareVersion, _zh, out reason))
                {
                    UpdateFrameSyncControlsState();
                    SetStatus(reason, C_WARN);
                    return;
                }
                bool rateChanged = usb != _snap.PollingRateHz;
                bool scanChanged = _selectedScanHz != HwScanHz() || (rateChanged && sensor.PersistFpsOverride != fps);
                bool syncChanged = syncOff != (sensor.PersistFrameSyncOff || !sensor.FrameSyncEnabled);
                bool writeSensor = _snap.HookActive && sensor.Valid &&
                    (scanChanged || syncChanged || !Settings(Sensor).SequenceEqual(_baseline[Sensor]));
                if (writeSensor && high && syncOff && !sensor.Persist16KAsync && !ConfirmAsync16K(usb)) return;
                if (rateChanged)
                {
                    if (!_transport.SetPollingRate(usb))
                    {
                        if (await ReadSnapshotAndBindAsync())
                            SetStatus(L("切换回报率失败，已停止后续写入。", "Polling switch failed. Further writes stopped."), C_ERR);
                        return;
                    }
                    log.Add(L("回报率:OK", "Polling:OK"));
                }
                var stages = new List<DpiStage>();
                int act = _activeStage + 1;
                bool dpiChanged = _snap.Stages.Count > 0 && (act != _snap.ActiveStage || _stageCount != _snap.Stages.Count);
                for (int i = 0; i < _stageCount; i++)
                {
                    var old = i < _snap.Stages.Count ? _snap.Stages[i] : new DpiStage();
                    int x = (int)_dpiX[i].Value, y = (int)_dpiY[i].Value;
                    if (_snap.Stages.Count > 0 && (x != old.X || y != old.Y)) dpiChanged = true;
                    stages.Add(new DpiStage { Index = i + 1, X = x, Y = y, Extra = old.Extra });
                }
                if (dpiChanged)
                {
                    bool dok = _transport.SetDpiStages(stages, act);
                    allOk &= dok; log.Add("DPI:" + (dok ? "OK" : "FAIL"));
                }
                if (!Settings(Calibration).SequenceEqual(_baseline[Calibration]))
                {
                    bool lok = _transport.SetLod(_lodAsym.Selected, _lodPreset, _lodLift, _lodLand);
                    allOk &= lok; log.Add("LOD:" + (lok ? "OK" : "FAIL"));
                    powerCycle = lok;
                }

                if ((int)_numSleep.Value != _snap.SleepSeconds)
                {
                    bool sok = _transport.SetSleep((int)_numSleep.Value);
                    allOk &= sok; log.Add(L("休眠:", "Sleep:") + (sok ? "OK" : "FAIL"));
                }
                if ((int)_numLowBat.Value != _snap.LowBatteryPercent)
                {
                    bool bok = _transport.SetLowBattery((int)_numLowBat.Value);
                    allOk &= bok; log.Add(L("低电:", "Battery:") + (bok ? "OK" : "FAIL"));
                }
                if (_snap.HasDongleLeds)
                {
                    var leds = (byte[])_snap.DongleLeds.Clone();
                    for (int i = 0; i < 3; i++)
                        if (_cmbLeds[i].SelectedIndex >= 0) leds[i] = (byte)_cmbLeds[i].SelectedIndex;
                    if (!leds.SequenceEqual(_snap.DongleLeds))
                    {
                        bool ledOk = _transport.SetDongleLeds(leds[0], leds[1], leds[2]);
                        allOk &= ledOk; log.Add("LED:" + (ledOk ? "OK" : "FAIL"));
                    }
                }
                if (writeSensor)
                {
                    bool ok = WriteSensorEdits(fps, high, syncOff);
                    allOk &= ok;
                    verifySensor = ok && sensor.PersistSupported;
                    powerCycle |= ok && (scanChanged || syncChanged || rateChanged);
                    log.Add(L("传感器:", "Sensor:") + (ok ? "OK" : "FAIL"));
                }
                if (!powerCycle && (dpiChanged || writeSensor) && _snap.HookActive && !syncOff)
                    powerCycle = !_transport.CheckLockHealthy(usb, _selectedScanHz, out reason, _zh);
            }
            else if (_currentTab == 1)
            {
                if (_trkAngle.Value != _snap.RotationAngle)
                {
                    bool aok = _transport.SetRotationAngle(_trkAngle.Value);
                    allOk &= aok; log.Add(L("角度:", "Rotation:") + (aok ? "OK" : "FAIL"));
                }
                if (_chkDynEn.Checked != _snap.DynEnabled || _cmbDynMode.SelectedIndex != _snap.DynMode ||
                    (int)_numDynThresh.Value != _snap.DynThreshold)
                {
                    bool dok = _transport.SetDynSensitivity(_chkDynEn.Checked, _cmbDynMode.SelectedIndex, (int)_numDynThresh.Value);
                    allOk &= dok; log.Add(L("动态灵敏度:", "Dynamics:") + (dok ? "OK" : "FAIL"));
                }

                if (_cmbDynMode.SelectedIndex == 3 && !Settings(1).Skip(4).SequenceEqual(_baseline[1].Skip(4)))
                {
                    bool cok = _transport.WriteCustomCurve(_curveCanvas.ExportTo250());
                    allOk &= cok; log.Add(L("自定义曲线:", "Curve:") + (cok ? "OK" : "FAIL"));
                }
            }
            else if (_currentTab == 2)
            {
                SaveSixButtonsToMouse();
                return;
            }
            else return;

            if (log.Count == 0) { SetStatus(L("设置未改变", "No settings changed."), C_MUTED); return; }
            if (!await ReadSnapshotAndBindAsync()) return;
            if (verifySensor && !SensorSettingsMatch(usb, fps, high, syncOff))
            {
                allOk = false;
                log.Add(L("传感器读回校验失败", "Sensor readback mismatch"));
            }
            if (allOk) PushHistory(string.Join(" ", log), beforeSnap, _snap.Clone());
            string result = allOk ? L("已应用", "Applied") : L("部分设置未应用：", "Not applied: ") +
                string.Join("  ", log.FindAll(v => !v.EndsWith(":OK")));
            if (powerCycle) result += "  " + PowerCycleHint();
            SetStatus(result, allOk && !powerCycle ? C_ACCENT : C_WARN);
            Tip(_lblStatus, result + "\r\n" + string.Join("  ", log));
        }

        async void ApplyQuickPresetClick(int presetIdx)
        {
            if (_presetBusy) return;
            if (_previewMode)
            {
                var t = _snap.Sensor;
                t.Reg6_6B = (byte)PresetDeadzone[presetIdx];
                LandingSliderToRegs(PresetSmoothing[presetIdx], out t.Reg12_4D, out t.Reg24_54);
                t.Reg5_44 = (byte)(presetIdx == 0 ? 0x44 : 0x04);
                t.PersistDeadzone = t.Reg6_6B;
                t.PersistLandA = t.Reg12_4D;
                t.PersistLandB = t.Reg24_54;
                t.PersistFlags = (byte)((t.PersistFlags & ~4) | (t.CpiDownshift ? 4 : 0));
                _chkDownshift.Checked = t.CpiDownshift;
                _sldDeadzone.SetValue(t.DeadzoneRaw, true);
                _sldLanding.SetValue(PresetSmoothing[presetIdx], true);
                _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh);
                _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh);
                HighlightSmoothingPreset();
                UpdateSideBySideRegUi(t, null, _snap.PollingRateHz, 0, 0);
                UpdateEditIndicators();
                PreviewNotice();
                return;
            }
            if (!_snap.Connected || !_snap.HookActive) { SetStatus(L("切换预设需要 Livehook", "Presets require Livehook."), C_WARN); return; }

            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            var beforeSnap = _snap.Clone();
            string name = _presetBtns[presetIdx].Text;
            SetStatus(L("正在切换至 ", "Switching to ") + name + " ...", C_WARN);
            _lblStatus.Refresh();
            try
            {
                string detail;
                bool ok = _transport.ApplyQuickPreset(presetIdx, _snap.Sensor.PersistSupported, out detail, _snap.PollingRateHz);
                if (!await ReadSnapshotAndBindAsync()) return;
                if (ok) PushHistory(name, beforeSnap, _snap.Clone());
                SetStatus(ok ? L("已应用：", "Applied: ") + name :
                    L("写入失败，请检查设备连接。", "Write failed. Check the device connection."), ok ? C_ACCENT : C_ERR);
            }
            finally
            {
                Cursor = Cursors.Default;
                _presetBusy = false;
            }
        }

        async void RestoreSensorBaseline()
        {
            if (_previewMode || !_snap.HookActive) return;
            var beforeSnap = _snap.Clone();
            bool ok = _transport.RestoreStock8kSensorBaseline(_snap.PollingRateHz);
            if (!await ReadSnapshotAndBindAsync()) return;
            if (ok) PushHistory("恢复 V4 原厂 8K 传感器基线", beforeSnap, _snap.Clone());
            SetStatus(ok ? L("已恢复原厂 8K 基线。", "Stock 8K baseline restored. ") + PowerCycleHint() :
                L("恢复失败，请重试", "Restore failed. Please retry."), ok ? C_ACCENT : C_ERR);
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
                SetStatus(L("已导出 ", "Exported ") + Path.GetFileName(sfd.FileName), C_ACCENT);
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
                    if (!loaded.HasDongleLeds) loaded.DongleLeds = _snap.DongleLeds;
                    loaded.HasDongleLeds = _snap.HasDongleLeds;
                    // The imported profile is a draft, not a readback. Keep the hardware snapshot for diff and undo.
                    var device = _snap;
                    try { _snap = loaded; BindSnapshotToUi(false); }
                    finally { _snap = device; }
                    UpdateEditIndicators();
                    SetStatus(L("已导入配置，尚未应用", "Profile loaded, not yet applied"), C_ACCENT);
                }
                catch (Exception ex) { SetStatus(L("导入失败：", "Import failed: ") + ex.Message, C_ERR); }
            }
        }

        void SetSampling(bool enable)
        {
            if (_sampling == enable || (enable && (_view != 3 || _showBindings || _readingDevice))) return;
            var rid = new RAWINPUTDEVICE[] {
                new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = enable ? 0u : 1u, Target = enable ? Handle : IntPtr.Zero }
            };
            if (!RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))) && enable)
            {
                SetStatus(L("无法启动鼠标采样", "Could not start mouse sampling."), C_ERR);
                return;
            }
            _lastQpc = 0;
            _sampling = _rawUiTimer.Enabled = enable;
            UpdateSamplingButton();
            RefreshTimingUi();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE && _hotplugTimer != null)
            {
                int change = m.WParam.ToInt32();
                if (change == DBT_DEVNODES_CHANGED || change == DBT_DEVICEARRIVAL || change == DBT_DEVICEREMOVECOMPLETE)
                {
                    _hotplugTimer.Stop();
                    _hotplugTimer.Start();
                }
            }
            if (m.Msg == WM_INPUT && _sampling)
            {
                uint hdrSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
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
                            if (_recentIntervalsUs.Count >= 400) _recentIntervalsUs.Dequeue();
                            _recentIntervalsUs.Enqueue(us);
                            _totalPackets++;
                        }
                    }
                    _lastQpc = now;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SetSampling(false);
            // A background snapshot may be between clearing and restoring the onboard slot.
            if (_pendingRead != null && !_pendingRead.IsCompleted)
            {
                try { _pendingRead.GetAwaiter().GetResult(); }
                catch (Exception ex) { ErrorReporter.LogError("Finishing device read", ex); }
            }
            _transport.Dispose();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_hotplugTimer != null) { _hotplugTimer.Dispose(); _hotplugTimer = null; }
                if (_rawUiTimer != null) _rawUiTimer.Dispose();
                _tips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
