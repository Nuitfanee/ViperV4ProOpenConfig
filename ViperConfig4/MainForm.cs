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
        readonly int[] _rateVals = new[] { 125, 250, 500, 1000, 2000, 4000, 8000 };
        readonly UiButton[] _rateBtns = new UiButton[7];
        int _selectedRate = 8000;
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
        Label _lblSensorRegs, _lblHookNotice, _lblFsPersist, _lbl16kPersist;
        Label _lblDzVal, _lblLandVal;
        RegisterToggle _btnToggleDev;
        readonly UiButton[] _presetBtns = new UiButton[4];
        bool _presetBusy = false;
        UiCheck _tglFrameSync, _tglOc16k;
        readonly UiButton[] _fpsBtns = new UiButton[5];
        Label _lblFpsCompare, _lblFpsHint;
        byte _selectedFpsMode = 0;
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
        Label _samplingState, _emptyBindings;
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

        public MainForm(bool previewMode, bool startChinese)
        {
            _previewMode = previewMode;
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
                if (_readingDevice) return;
                if (e.Control && e.KeyCode == Keys.Z) { PerformUndo(); e.Handled = true; }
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

            // Prepare the first frame before native controls become visible.
            Load += async (s, e) => {
                if (_previewMode) LoadPreviewData();
                else await ReadSnapshotAndBindAsync(DeviceRead.Discover, captureBackdrop: false);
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

        void CheckFirmwareUpdates(bool silent)
        {
            try
            {
                _manifest = FirmwareManager.LoadManifest(_txtManifestUrl != null ? _txtManifestUrl.Text : "");
                DisplayManifest(silent);
            }
            catch (Exception ex)
            {
                _lblFwCheckResult.ForeColor = C_ERR;
                _lblFwCheckResult.Text = L("检查更新失败：", "Update check failed: ") + ex.Message;
            }
        }

        void DisplayManifest(bool silent)
        {
                _cmbReleases.Items.Clear();
                foreach (var r in _manifest.Releases) _cmbReleases.Items.Add(r);
                if (_cmbReleases.Items.Count > 0) _cmbReleases.SelectedIndex = 0;

                string curVer = _snap.Connected ? _snap.FirmwareVersion : "";
                FirmwareRelease latest = _manifest.Releases.Count > 0 ? _manifest.Releases[0] : null;
                _hasNewFirmware = (latest != null && !string.IsNullOrEmpty(curVer) && FirmwareManager.CompareVersion(latest.Version, curVer) > 0);

                if (latest == null)
                {
                    _lblFwCheckResult.ForeColor = C_MUTED;
                    _lblFwCheckResult.Text = _txtManifestUrl.TextLength == 0 ? @"patched\firmware_manifest.json" : "";
                    Tip(_lblFwCheckResult, @"patched\firmware_manifest.json");
                }
                else if (_hasNewFirmware)
                {
                    _lblFwCheckResult.ForeColor = C_ACCENT;
                    _lblFwCheckResult.Text = L("有新版本：", "Update available: ") + latest.Version;
                    if (!silent)
                        SetStatus(string.Format(L("发现可用固件更新 {0}，请在「固件与更新」页查看详情并确认是否更新。", "Firmware update {0} available. Open Firmware tab to review."), latest.Version), C_ACCENT);
                }
                else if (!string.IsNullOrEmpty(curVer))
                {
                    _lblFwCheckResult.ForeColor = C_ACCENT;
                    _lblFwCheckResult.Text = string.Format(L("✓ 当前已是最新版本（鼠标 {0}，通道最新 {1}，官方基准 {2}）", "✓ Up to date (Mouse: {0}, Latest: {1}, Stock: {2})"), curVer, latest.Version, _manifest.OfficialStockVersion);
                    if (!silent) SetStatus(L("固件检查完成：当前已是最新版本 ", "Firmware up to date: ") + curVer, C_ACCENT);
                }
                else
                {
                    _lblFwCheckResult.ForeColor = C_MUTED;
                    _lblFwCheckResult.Text = string.Format(L("已载入更新清单（共 {0} 个版本，最新 {1} · {2}）", "Loaded manifest ({0} release(s), latest {1})"), _manifest.Releases.Count, latest.Version, _manifest.SourceDesc);
                }
                ShowSelectedReleaseDetails();
                LayoutShell();
        }

        void ShowSelectedReleaseDetails()
        {
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            bool rollback = _manifest != null && _manifest.Rollback != null;
            _noRelease.Visible = rel == null;
            _cmbReleases.Visible = _txtChangelog.Parent.Visible = _btnDoUpdate.Visible = rel != null;
            _flashNotice.Visible = _btnDoRollback.Visible = rollback || rel != null;
            _btnDoRollback.Enabled = rollback;
            _btnDoRollback.Left = rel != null ? 510 : CARD_W - _btnDoRollback.Width;
            _btnDoUpdate.Enabled = rel != null;
            if (rel == null) { _txtChangelog.Text = ""; _lblFwSha.Text = ""; return; }
            var sb = new StringBuilder();
            sb.AppendLine(rel.Title + "   " + rel.Date);
            sb.AppendLine(rel.FileName);
            sb.AppendLine();
            for (int i = 0; i < rel.Notes.Count; i++) sb.AppendLine("  " + (i + 1) + ". " + rel.Notes[i]);
            if (_manifest != null && _manifest.Rollback != null)
            {
                sb.AppendLine();
                sb.AppendLine(string.Format(L("回滚至原厂 {1}：{0}", "Restore stock {1}: {0}"),
                    _manifest.Rollback.FileName, _manifest.Rollback.Version));
            }
            _txtChangelog.Text = sb.ToString();

            if (!rel.FileExists) { _lblFwSha.ForeColor = C_WARN; _lblFwSha.Text = L("未找到安装包", "Package not found"); }
            else if (string.IsNullOrEmpty(rel.ExpectedSha256)) { _lblFwSha.ForeColor = C_WARN; _lblFwSha.Text = L("未提供 SHA-256", "SHA-256 not provided"); }
            else if (rel.Sha256Valid) { _lblFwSha.ForeColor = C_ACCENT; _lblFwSha.Text = L("SHA-256 校验通过", "SHA-256 verified"); }
            else { _lblFwSha.ForeColor = C_ERR; _lblFwSha.Text = L("SHA-256 不匹配", "SHA-256 mismatch"); }
        }

        void RunSelectedFirmwareUpdate()
        {
            if (_previewMode) { PreviewNotice(); return; }
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            if (rel == null) return;
            if (_snap.Connected && _snap.Pid == 0x00E6)
            {
                if (MessageBox.Show(L("当前为无线连接。请先用 USB 线直连鼠标 (00E5)。\n确认已连接并启动更新器？",
                    "Wireless receiver detected. Connect the mouse directly via USB (00E5).\nIs the cable connected and ready to continue?"),
                    L("需要 USB 连接", "USB required"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string cur = _snap.Connected ? _snap.FirmwareVersion : "未知";
            if (_snap.Connected && FirmwareManager.CompareVersion(rel.Version, cur) <= 0)
            {
                if (MessageBox.Show(string.Format(L("当前版本 {0} 不低于所选版本 {1}。降级需先回滚原厂 1.04.01。\n仍要启动更新器？",
                    "Installed version {0} is not older than {1}. Downgrading requires restoring stock 1.04.01 first.\nLaunch the updater anyway?"), cur, rel.Version),
                    L("版本提示", "Version check"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            }
            string notes = string.Join("\n• ", rel.Notes);
            if (MessageBox.Show(string.Format(L("确认更新至 {0}？\n\n• {1}\n\n刷写期间请勿拔下 USB 线。",
                "Update to {0}?\n\n• {1}\n\nDo not unplug USB while flashing."), rel.Title, notes),
                L("确认固件更新", "Confirm update"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string err;
            if (FirmwareManager.LaunchUpdaterElevated(rel, out err))
                SetStatus(L("已启动更新器 ", "Updater started: ") + rel.Version, C_ACCENT);
            else
                SetStatus("✗ " + err, C_ERR);
        }

        void RunRollbackToStock()
        {
            if (_previewMode) { PreviewNotice(); return; }
            if (_manifest == null || _manifest.Rollback == null)
            {
                SetStatus(L("未找到回滚包配置", "No rollback package configured"), C_ERR);
                return;
            }
            var rb = _manifest.Rollback;
            if (_snap.Connected && _snap.Pid == 0x00E6)
            {
                if (MessageBox.Show(L("当前为无线连接。回滚前请用 USB 线直连鼠标 (00E5)。\n确认已连接并继续？",
                    "Wireless receiver detected. Connect the mouse directly via USB (00E5) before rollback.\nReady to continue?"),
                    L("需要 USB 连接", "USB required"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string notes = string.Join("\n• ", rb.Notes);
            if (MessageBox.Show(string.Format(L("确认回滚至原厂固件 v{0}？\n\n• {1}\n\n回滚会移除 Livehook。请勿拔下 USB 线。",
                "Restore stock firmware v{0}?\n\n• {1}\n\nThis removes Livehook. Do not unplug USB."), rb.Version, notes),
                L("确认回滚", "Confirm rollback"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            string err;
            if (FirmwareManager.LaunchUpdaterElevated(rb, out err))
                SetStatus(L("已启动回滚工具", "Rollback started"), C_WARN);
            else
                SetStatus("✗ " + err, C_ERR);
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

                    if (_previewMode)
                    {
                        // Manual refresh previews the loading state without touching HID.
                        await Task.Delay(1500);
                        if (IsDisposed) return false;
                        LoadPreviewData();
                        return true;
                    }

                    if (source == DeviceRead.LiveRegisters)
                    {
                        // A probe updates telemetry only, not pending edits on the other pages.
                        var live = _snap.Sensor.Clone();
                        var probe = Task.Run(() => _transport.ReadLiveSensorRegisters(live));
                        _pendingRead = probe;
                        bool ok = await probe;
                        if (IsDisposed) return false;
                        if (ok) ShowSensorRegisters(live);
                        SetStatus(ok ? L("已读取实时 SPI 寄存器", "Live SPI registers read.") :
                            L("读取实时 SPI 失败", "Could not read live SPI registers."), ok ? C_ACCENT : C_ERR);
                        return ok;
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
                    var read = Task.Run(() => {
                        if (source != DeviceRead.Current && !_transport.Open(device)) return null;
                        return _transport.ReadFullSnapshot();
                    });
                    _pendingRead = read;
                    var snapshot = await read;
                    if (IsDisposed) return false;
                    if (snapshot == null)
                        return DeviceReadFailed(L("无法打开设备 HID 接口", "Could not open the HID interface."), C_ERR);

                    _snap = snapshot;
                    BindSnapshotToUi();
                    UpdateBadges();
                    CheckFirmwareUpdates(true);
                    if (_snap.Connected)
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
                Connected = true, Pid = 0x00E5, FirmwareVersion = "1.09.00", HookActive = true,
                BatteryPercent = 100, Charging = 1, PollingRateHz = 8000, ActiveStage = 2,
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
                _lblFwDongle.Text = hasDongle ? (L("接收器固件：v", "Dongle FW: v") + _snap.DongleVersion) : L("接收器固件：USB 有线模式", "Dongle FW: USB Wired");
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
                    _cmbLeds[i].SelectedIndex = Math.Min(4, (int)_snap.DongleLeds[i]);
                }
                _ledStatus.Text = _snap.HasDongleLeds ? L("已连接", "Connected") : L("需连接无线接收器", "Wireless receiver required");

                _trkAngle.Value = Math.Max(-44, Math.Min(44, _snap.RotationAngle));
                _chkDynEn.Checked = _snap.DynEnabled;
                _cmbDynMode.SelectedIndex = Math.Max(0, Math.Min(3, _snap.DynMode));
                _numDynThresh.Value = Math.Max(0, Math.Min(250, _snap.DynThreshold));
                _curveCanvas.LoadFrom250(_snap.CustomCurve);

                var t = _snap.Sensor;
                ShowSensorRegisters(t);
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
                    int actFps = t.ActualSensorFps();
                    bool canSync = _snap.PollingRateHz >= 8000 || actFps >= 8000;
                    bool fsOn = canSync && t.FrameSyncEnabled;
                    bool ocOn = t.Is16KActive && fsOn;
                    _tglFrameSync.Enabled = canSync;
                    _tglFrameSync.Checked = fsOn;
                    _tglOc16k.Checked = ocOn;
                    _tglOc16k.Enabled = fsOn;
                    _lblFsPersist.Text = !canSync ? L("需 8K 帧率", "Requires 8K FPS") :
                                             isV7 ? (t.PersistFrameSyncOff ? L("● 重启保持关闭", "● Reboot: OFF") : L("● 重启保持开启", "● Reboot: ON"))
                                              : (fsOn ? L("8K 锁相中", "Locked") : L("需 v1.07 持久", "v1.07 to save"));
                    _lbl16kPersist.Text = !canSync ? L("需 8K 帧率", "Requires 8K FPS") : !fsOn ? L("需先开帧同步", "Need Sync ON")
                                                : (isV7 ? (t.PersistOc16K ? L("● 重启保持 16K", "● Reboot: 16K") : L("重启为 8K", "Reboot: 8K"))
                                                        : (ocOn ? L("需 v1.07 持久", "v1.07 to save") : ""));

                    _chkDisableRest.Checked = t.DisableRest;
                    _chkAngleSnap.Checked = (t.AngleSnapping == 1);
                    _chkDownshift.Checked = t.CpiDownshift;
                    int dz = Math.Max(0, Math.Min(63, t.DeadzoneRaw));
                    _sldDeadzone.SetValue(dz, _presetBusy);
                    _lblDzVal.Text = DescribeDeadzone(dz, _zh);
                    int lv = RegsToLandingSlider(t.Reg12_4D, t.Reg24_54);
                    _sldLanding.SetValue(lv, _presetBusy);
                    _lblLandVal.Text = DescribeLanding(lv, _zh);

                    _selectedFpsMode = (isV7 && t.PersistActive) ? t.PersistFpsOverride : (byte)0;
                    HighlightFpsButtons(hookOn && isV7, actFps);
                }
                else
                {
                    _tglOc16k.Enabled = false;
                    _tglFrameSync.Checked = _tglOc16k.Checked = false;
                    _selectedFpsMode = 0;
                    _lblFsPersist.Text = _lbl16kPersist.Text = "";
                    HighlightFpsButtons(false, 0);
                    _lblFpsCompare.Text = "";
                }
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

        void PushHistory(string desc, DeviceSnapshot before, DeviceSnapshot after)
        {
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

        bool WriteSensorEdits(byte fpsMode)
        {
            byte dz = (byte)_sldDeadzone.Value;
            byte landA, landB;
            LandingSliderToRegs(_sldLanding.Value, out landA, out landB);
            var t = _snap.Sensor;
            // The sync controls are immediate and may be disabled at lower rates.
            // Keep their saved values, not the temporary state of the switches.
            if (t.PersistSupported)
                return _transport.WritePersistentSensor(_chkDisableRest.Checked, _chkAngleSnap.Checked, _chkDownshift.Checked,
                    dz, landA, landB, t.PersistOc16K, t.PersistFrameSyncOff, fpsMode);

            bool ok = _transport.SpiModifyBits(0, 0x40, 0x80, _chkDisableRest.Checked ? (byte)0x80 : (byte)0x00);
            ok &= _transport.SpiWriteVerified(0, 0x56, _chkAngleSnap.Checked ? (byte)0x0D : (byte)0x00);
            ok &= _transport.SpiModifyBits(5, 0x44, 0x40, _chkDownshift.Checked ? (byte)0x40 : (byte)0x00);
            ok &= _transport.SpiModifyBits(6, 0x6B, 0x3F, dz);
            ok &= _transport.WriteLandingSmoothing(landA, landB);
            return ok;
        }

        bool NeedsAutoFps()
        {
            var t = _snap.Sensor;
            int locked = ViperTransport.FpsModeToHz(t.PersistFpsOverride);
            return _snap.HookActive && t.Valid && t.PersistSupported && t.PersistActive && locked > 0 && locked < _selectedRate;
        }

        async void ApplyCurrentPage()
        {
            if (_previewMode) { PreviewNotice(); return; }
            if (!_snap.Connected) { SetStatus(L("请先连接设备", "No device connected"), C_ERR); return; }

            var beforeSnap = _snap.Clone();
            var log = new List<string>();
            bool allOk = true;

            if (_currentTab == 0)
            {
                bool resetFps = NeedsAutoFps();
                if (resetFps)
                {
                    if (!WriteSensorEdits(0))
                    {
                        SetStatus(L("无法解除传感器帧率锁定，已中止应用。", "Could not reset sensor FPS. Changes stopped."), C_ERR);
                        return;
                    }
                    log.Add(L("帧率跟随:OK", "Auto FPS:OK"));
                }
                if (_selectedRate != _snap.PollingRateHz)
                {
                    bool ok = _transport.SetPollingRate(_selectedRate);
                    allOk &= ok; log.Add(L("轮询率:", "Polling:") + (ok ? "OK" : "FAIL"));
                }
                var stages = new List<DpiStage>();
                int act = _activeStage + 1;
                for (int i = 0; i < _stageCount; i++)
                {
                    ushort ex = (i < _snap.Stages.Count) ? _snap.Stages[i].Extra : (ushort)0;
                    stages.Add(new DpiStage { Index = i + 1, X = (int)_dpiX[i].Value, Y = (int)_dpiY[i].Value, Extra = ex });
                }
                bool dok = _transport.SetDpiStages(stages, act);
                allOk &= dok; log.Add("DPI:" + (dok ? "OK" : "FAIL"));

                bool lok = _transport.SetLod(_lodAsym.Selected, _lodPreset, _lodLift, _lodLand);
                allOk &= lok; log.Add("LOD:" + (lok ? "OK" : "FAIL"));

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
                    bool ledOk = _transport.SetDongleLeds((byte)_cmbLeds[0].SelectedIndex, (byte)_cmbLeds[1].SelectedIndex, (byte)_cmbLeds[2].SelectedIndex);
                    allOk &= ledOk; log.Add("LED:" + (ledOk ? "OK" : "FAIL"));
                }
                if (_snap.HookActive && _snap.Sensor.Valid && !resetFps && !Settings(Sensor).SequenceEqual(_baseline[Sensor]))
                {
                    bool ok = WriteSensorEdits(_snap.Sensor.PersistFpsOverride);
                    allOk &= ok;
                    log.Add(L("传感器:", "Sensor:") + (ok ? "OK" : "FAIL"));
                }
            }
            else if (_currentTab == 1)
            {
                bool aok = _transport.SetRotationAngle(_trkAngle.Value);
                allOk &= aok; log.Add(L("角度:", "Rotation:") + (aok ? "OK" : "FAIL"));

                bool dok = _transport.SetDynSensitivity(_chkDynEn.Checked, _cmbDynMode.SelectedIndex, (int)_numDynThresh.Value);
                allOk &= dok; log.Add(L("动态灵敏度:", "Dynamics:") + (dok ? "OK" : "FAIL"));

                if (_cmbDynMode.SelectedIndex == 3)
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

            if (!await ReadSnapshotAndBindAsync()) return;
            if (allOk) PushHistory(string.Join(" ", log), beforeSnap, _snap.Clone());
            SetStatus(allOk ? L("已应用", "Applied") : L("部分设置未应用：", "Not applied: ") +
                string.Join("  ", log.FindAll(v => !v.EndsWith(":OK"))), allOk ? C_ACCENT : C_WARN);
            Tip(_lblStatus, string.Join("  ", log));
        }

        async void OnSensorFpsClick(byte fpsMode)
        {
            if (_presetBusy) return;
            int fps = ViperTransport.FpsModeToHz(fpsMode);
            if (fps > 0 && fps < _selectedRate)
            {
                SetStatus(L("传感器帧率不能低于轮询率", "Sensor FPS cannot be lower than the polling rate."), C_WARN);
                return;
            }
            if (_previewMode)
            {
                _selectedFpsMode = fpsMode;
                int actual = fps == 0 ? Math.Max(2000, _selectedRate) : fps;
                _tglFrameSync.Enabled = actual >= 8000;
                _tglOc16k.Enabled = _tglFrameSync.Enabled && _tglFrameSync.Checked;
                HighlightFpsButtons(true, actual);
                return;
            }
            if (!_snap.Connected || !_snap.HookActive) return;
            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            var beforeSnap = _snap.Clone();
            SetStatus(L("正在写入独立传感器内部 FPS 并重新校准模式...", "Applying independent sensor FPS..."), C_WARN);
            _lblStatus.Refresh();
            try
            {
                // An immediate FPS change must not save unrelated pending edits.
                if (_currentTab == 0 && _selectedRate > 0 && _selectedRate <= 8000 && _selectedRate != _snap.PollingRateHz)
                {
                    var t = _snap.Sensor;
                    if (NeedsAutoFps() && !_transport.WritePersistentSensor(t.DisableRest, t.AngleSnapping == 1, t.CpiDownshift,
                        (byte)t.DeadzoneRaw, t.Reg12_4D, t.Reg24_54, t.PersistOc16K, t.PersistFrameSyncOff, 0))
                    {
                        SetStatus(L("无法解除传感器帧率锁定", "Could not reset sensor FPS."), C_ERR);
                        return;
                    }
                    if (!_transport.SetPollingRate(_selectedRate))
                    {
                        if (await ReadSnapshotAndBindAsync())
                            SetStatus(L("轮询率切换失败，已中止帧率修改。", "Polling rate change failed. FPS change cancelled."), C_ERR);
                        return;
                    }
                    System.Threading.Thread.Sleep(160);
                    _snap.PollingRateHz = _selectedRate;
                }
                string detail;
                bool ok = _transport.ApplySensorFpsOverride(_snap, fpsMode, _zh, out detail);
                if (!await ReadSnapshotAndBindAsync()) return;
                if (ok) PushHistory("传感器 FPS", beforeSnap, _snap.Clone());
                SetStatus((ok ? "✓ " : "⚠ ") + detail, ok ? C_ACCENT : C_ERR);
            }
            finally
            {
                Cursor = Cursors.Default;
                _presetBusy = false;
            }
        }

        async void OnFrameSyncOr16KToggled()
        {
            if (_presetBusy) return;
            bool fsOn = _tglFrameSync.Checked;
            if (!fsOn)
            {
                _loadingUi = true;
                try { _tglOc16k.Checked = false; }
                finally { _loadingUi = false; }
                _tglOc16k.Enabled = false;
            }
            if (_previewMode)
            {
                _tglOc16k.Enabled = fsOn;
                PreviewNotice();
                return;
            }
            if (!_snap.Connected || !_snap.HookActive) return;

            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            var beforeSnap = _snap.Clone();
            bool oc16k = fsOn && _tglOc16k.Checked;
            bool isV7 = ViperTransport.IsPersistV7(_snap.FirmwareVersion);
            SetStatus(L("正在切换帧同步 / 16K 状态...", "Applying Frame Sync / 16K..."), C_WARN);
            _lblStatus.Refresh();
            try
            {
                string detail;
                bool ok = _transport.ApplyFrameSyncAnd16K(_snap.Sensor, fsOn, oc16k, isV7, _zh, out detail, _snap.PollingRateHz);
                if (!await ReadSnapshotAndBindAsync()) return;
                if (ok) PushHistory(fsOn ? (oc16k ? "开启 16K" : "开启帧同步") : "关闭帧同步", beforeSnap, _snap.Clone());
                SetStatus((ok ? "✓ " : "⚠ ") + detail, ok ? C_ACCENT : C_ERR);
            }
            finally
            {
                Cursor = Cursors.Default;
                _presetBusy = false;
            }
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
                _chkDownshift.Checked = t.CpiDownshift;
                _sldDeadzone.SetValue(t.DeadzoneRaw, true);
                _sldLanding.SetValue(PresetSmoothing[presetIdx], true);
                _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh);
                _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh);
                HighlightSmoothingPreset();
                ShowSensorRegisters(t);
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
            SetStatus(ok ? L("已恢复原厂 8K 基线", "Stock 8K baseline restored") : L("恢复失败，请重试", "Restore failed. Please retry."), ok ? C_ACCENT : C_ERR);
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
                    _snap = loaded;
                    BindSnapshotToUi(false);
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
            // A background open/read must finish before the shared HID handle is released.
            if (_pendingRead != null && !_pendingRead.IsCompleted)
                _pendingRead.ContinueWith(t => _transport.Dispose(), TaskScheduler.Default);
            else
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
