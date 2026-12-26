// ViperV4Pro-OpenConfig, non-commercial derivative. See LICENSE.
// Original author: Qiye-Theideamaker
// Upstream co-author: loannes
// https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        const int CARD_W = 880;
        const int Macros = 5, Sensor = 6, Power = 7, Calibration = 8;
        const int SettingsWidth = 750;
        const int DrawerBreakpoint = 56 + 252 + CARD_W + 40;
        readonly ToolTip _tips = new ToolTip { InitialDelay = 400, ReshowDelay = 80, AutoPopDelay = 12000 };
        readonly int[] _navOrder = { 2, 0, 1, Power, Calibration, Sensor, Macros, 3, 4 };
        Panel _sidebar, _rail, _foot, _actionBar;
        PageViewport _workspace;
        Label _flashNotice, _link;
        UiButton _toggleSidebar;
        bool _collapsed, _drawer, _shortWindow;
        Panel _noRelease;
        int _view;

        static int PageWidth(int view) { return view == 0 || view == Calibration ? SettingsWidth : CARD_W; }

        void Tip(Control c, string text)
        {
            _tips.SetToolTip(c, text);
            if (string.IsNullOrEmpty(c.Text)) c.AccessibleName = text;
        }

        static Label Caption(Control parent, string text, int x, int y, int w, int h = 26, int size = 14,
            bool bold = false, bool muted = false, bool right = false)
        {
            var c = new UiCaption { Text = text, Bounds = new Rectangle(x, y, w, h), Font = Ui.Font(size, bold),
                UseMnemonic = false, AutoEllipsis = true, ForeColor = muted ? Ui.Muted : Ui.Ink,
                TextAlign = right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft };
            parent.Controls.Add(c);
            return c;
        }

        static Panel Rule(Control parent, int x, int y, int width, int height = 1)
        {
            var line = new Panel { Bounds = new Rectangle(x, y, width, height), BackColor = Ui.Line };
            parent.Controls.Add(line);
            return line;
        }

        static Panel Surface(Control parent, int x, int y, int w, int h, string heading)
        {
            var panel = new BufferedPanel { Bounds = new Rectangle(x, y, w, h), BackColor = Ui.Panel };
            panel.Paint += (s,e) => {
                e.Graphics.Clear(parent.BackColor);
                Ui.Box(e.Graphics, panel.ClientRectangle, 18, Ui.Panel, Ui.Panel);
            };
            parent.Controls.Add(panel);
            if (heading != null)
            {
                var title = Caption(panel, heading, 22, 15, w - 44, 31, 18);
                title.Width = TextRenderer.MeasureText(heading, title.Font).Width + 6;
                title.ForeColor = Ui.Green;
            }
            return panel;
        }

        static UiButton MakeMiniBtn(string text, Point loc, int width)
        {
            return new UiButton { Text = text, Location = loc, Size = new Size(width, 32) };
        }

        UiButton ActionButton(Control parent, string text, string glyph, int x, int y, int width,
            Action action, string tip = null, bool primary = false)
        {
            var b = MakeMiniBtn(text, new Point(x, y), width);
            b.Primary = primary;
            b.Glyph = glyph;
            b.Quiet = text.Length == 0;
            if (action != null) b.Click += (s, e) => action();
            if (tip != null) Tip(b, tip);
            parent.Controls.Add(b);
            return b;
        }

        static UiCheck Switch(Control p, string text, int x, int y, int w, bool on = false)
        {
            var c = new UiCheck { Text = text, Location = new Point(x, y), Width = w, Checked = on, AccessibleName = text };
            p.Controls.Add(c);
            return c;
        }

        static UiCombo Combo(Control p, int x, int y, int width, params string[] items)
        {
            var c = new UiCombo { Location = new Point(x, y), Width = width };
            if (items.Length > 0) { c.Items.AddRange(items); c.SelectedIndex = 0; }
            p.Controls.Add(c);
            return c;
        }

        static UiNumber Number(Control parent, int x, int y, int width, int min, int max, int value, int step = 1, int height = 32)
        {
            var c = new UiNumber(min, max, value, step, width, height) { Location = new Point(x, y) };
            parent.Controls.Add(c);
            return c;
        }

        static TextBox Field(Control parent, int x, int y, int width)
        {
            var wrap = new Panel { Bounds = new Rectangle(x, y, width, 32) };
            var box = new TextBox { BackColor = Ui.Field, ForeColor = Ui.Ink, BorderStyle = BorderStyle.None,
                Font = Ui.Font(14), Location = new Point(10, 6), Width = width - 20 };
            wrap.Paint += (s,e) => Ui.Box(e.Graphics, wrap.ClientRectangle, 9, Ui.Field, box.Focused ? Ui.Muted : Ui.Field);
            box.GotFocus += (s,e) => wrap.Invalidate();
            box.LostFocus += (s,e) => wrap.Invalidate();
            wrap.Click += (s,e) => box.Focus();
            wrap.Controls.Add(box);
            parent.Controls.Add(wrap);
            return box;
        }

        void BuildLayout()
        {
            _rail = new Panel { BackColor = Ui.Rail };
            _sidebar = new Panel { BackColor = Ui.Panel };
            _toggleSidebar = ActionButton(_rail, "", "waypoints", 7, 14, 42, () => {
                if (ClientSize.Width < DrawerBreakpoint) _drawer = !_drawer;
                else _collapsed = !_collapsed;
                LayoutShell();
            });
            _toggleSidebar.Emblem = true;
            _toggleSidebar.IconSize = 19;
            _toggleSidebar.Height = 44;
            _workspace = new PageViewport();
            _foot = new Panel();
            _actionBar = new Panel { Size = new Size(232, 40) };
            _foot.Controls.Add(_actionBar);
            for (int i = 0; i < PageCount; i++)
            {
                int id = _navOrder[i];
                var b = ActionButton(_sidebar, "", null, 23, 95 + i * 54, 230, () => SwitchTab(id));
                b.Navigation = true;
                b.ForeColor = Ui.Gray(176);
                b.Height = 44;
                _navBtns[id] = b;
                _pages[id] = _workspace.AddPage(PageWidth(id));
            }
            _btnSponsor = ActionButton(_rail, "", "heart", 7, 0, 42, ShowSponsorDialog);
            _btnBugReport = ActionButton(_rail, "", "bug", 7, 0, 42, () => ErrorReporter.ShowReportDialog(this, _zh, null, null));
            _cmbDevices = Combo(_sidebar, 26, 20, 232);
            _cmbDevices.Device = true;
            _cmbDevices.Font = Ui.Number(19);
            _cmbDevices.DropDownWidth = 420;
            _cmbDevices.SelectedIndexChanged += (s,e) => {
                if (!_loadingUi && !_previewMode) ConnectSelectedDevice();
                Tip(_cmbDevices, _cmbDevices.Text);
            };
            _link = Caption(_sidebar, "", 22, 53, 155, 24, 14, false, true);
            _btnRefresh = ActionButton(_rail, "", "refresh-cw", 7, 80, 42, RefreshDevices);
            _lblBatBadge = Caption(_sidebar, "-", 181, 49, 82, 32, 14, false, true);
            _lblBatBadge.Padding = new Padding(26, 0, 0, 0);
            _lblBatBadge.Paint += (s,e) => Ui.Icon(e.Graphics, BatteryIcon(), 0, 5, 21, Ui.Muted);
            _lblFwBadge = Caption(_sidebar, "FW -", 22, 0, 96, 30, 13, false, true);
            _lblHookBadge = Caption(_sidebar, "", 119, 0, 132, 30, 13, false, true, true);
            _btnImport = ActionButton(_rail, "", "folder-open", 7, 130, 42, ImportProfile);
            _btnExport = ActionButton(_rail, "", "download", 7, 180, 42, ExportProfile);
            _btnLang = ActionButton(_rail, "", "languages", 7, 0, 42, () => { _zh = !_zh; RebuildAllPagesForLanguage(); });
            foreach (UiButton tool in new[] { _btnSponsor, _btnBugReport, _btnRefresh, _btnImport, _btnExport, _btnLang })
            {
                tool.IconSize = 21;
                tool.Height = 42;
                tool.ForeColor = Ui.Gray(189);
            }
            _btnUndo = ActionButton(_actionBar, "", "undo-2", 0, 4, 36, PerformUndo);
            _btnRedo = ActionButton(_actionBar, "", "redo-2", 40, 4, 36, PerformRedo);
            _btnApply = ActionButton(_actionBar, L("应用", "Apply"), null, 105, 2, 127, ApplyCurrentPage);
            _btnApply.Pill = true;
            _btnApply.Height = 36;
            _btnApply.Font = Ui.Font(16);
            _lblStatus = Caption(_foot, "", 0, 0, 480, 60, 14, false, true);
            _foot.AccessibleName = "Status";
            _actionBar.AccessibleName = "Actions";
            Controls.AddRange(new Control[] { _rail, _sidebar, _workspace, _foot });
            Resize += (s,e) => LayoutShell();
            LayoutShell();
            BuildPages();
            InitKeysAndMacrosLifecycle();
            RefreshMacroList(_macroEngine.Macros.Count > 0 ? 0 : -1);
            SwitchTab(0);
        }

        void LayoutShell()
        {
            if (WindowState == FormWindowState.Minimized) return;
            int h = ClientSize.Height, width = ClientSize.Width;
            bool narrow = width < DrawerBreakpoint;
            int pane = narrow ? 288 : Math.Min(width - 56 - CARD_W - 40, Math.Min(376, (int)(width * .222)));
            bool compact = narrow ? !_drawer : _collapsed;
            int side = 56 + (compact || narrow ? 0 : pane);
            int w = PageWidth(_view);
            int left = side + (width - side - w) / 2;
            bool compactHeight = h < 695;
            int top = compactHeight ? Math.Max(12, (h - 575) / 2) : Math.Min((h - 609) / 2, 100);
            int bottom = compactHeight ? (_currentTab <= 1 ? 54 : 43) : 79;
            if (_view == Sensor)
            {
                top = Math.Min(top, 28);
                bottom = Math.Min(bottom, 64);
            }
            _rail.SetBounds(0, 0, 56, h);
            _toggleSidebar.Glyph = compact ? "panel-left-open" : "waypoints";
            _toggleSidebar.Invalidate();
            _sidebar.SetBounds(56, 0, pane, h);
            _sidebar.Visible = !compact;
            _cmbDevices.Width = pane - 38;
            _lblBatBadge.Left = pane - 102;
            _link.Width = _lblBatBadge.Left - 24;
            _lblFwBadge.Top = _lblHookBadge.Top = h - 57;
            _lblHookBadge.Left = pane - 155;
            _lblFwBadge.Width = _lblHookBadge.Left - 22;
            _btnSponsor.Top = h - 62;
            _btnBugReport.Top = h - 112;
            _btnLang.Top = h - 162;
            string[] glyphs = { "gauge", "chart-spline", "mouse", "activity", "cpu", "keyboard", "scan-line", "battery-charging", "crosshair" };
            int spacing = Math.Max(46, Math.Min(65, (h - 190) / PageCount));
            for (int i = 0; i < PageCount; i++)
            {
                int id = _navOrder[i];
                var b = _navBtns[id];
                string name = PageName(id);
                if (b.Parent != (compact ? _rail : _sidebar) || b.AccessibleName != name)
                {
                    b.Glyph = compact ? glyphs[id] : null;
                    b.Parent = compact ? _rail : _sidebar;
                    b.Text = compact ? "" : name;
                    _tips.SetToolTip(b, compact ? name : null);
                    b.AccessibleName = name;
                }
                if (compact)
                {
                    b.SetBounds(6, 62 + i * 39, 44, 37);
                }
                else
                {
                    b.SetBounds(24, 101 + spacing*i, pane - 48, 44);
                }
            }
            _btnRefresh.Visible = _btnImport.Visible = _btnExport.Visible = !compact;
            _lblFwBadge.Visible = _lblHookBadge.Visible = h >= 610;
            _workspace.SetBounds(left, top, w + PageViewport.Gutter, h - top - bottom);
            _foot.SetBounds(left, h - bottom + (compactHeight ? 0 : 4), w, compactHeight ? bottom : 60);
            _actionBar.Left = w - _actionBar.Width;
            _actionBar.Top = (_foot.Height - _actionBar.Height) / 2;
            _lblStatus.Height = _foot.Height;
            _lblStatus.Width = w - _actionBar.Width - 15;
            if (compactHeight != _shortWindow)
            {
                _shortWindow = compactHeight;
                if (_dpiSurface != null && !_dpiSurface.IsDisposed) ShowDpiStage();
                if (_batteryPanel != null && !_batteryPanel.IsDisposed) FitPowerControls();
            }
        }

        void BuildPages()
        {
            BuildPagePerformance(_pages[0]);
            BuildPointerPrecision(_pages[Calibration]);
            BuildPageSensor(_pages[Sensor]);
            BuildPagePower(_pages[Power]);
            BuildPageDynamic(_pages[1]);
            BuildPageKeysAndMacros(_pages[2], _pages[Macros]);
            BuildPageLab(_pages[3]);
            BuildPageFirmware(_pages[4]);
            WatchEdits();
        }

        // Reuse the edit baseline to skip unchanged sensor writes.
        readonly int[] _editableViews = { 0, 1, Power, Calibration, Sensor };
        readonly decimal[][] _baseline = new decimal[PageCount][];

        IEnumerable<decimal> Settings(int page)
        {
            switch (page)
            {
                case 0:
                    yield return _selectedRate;
                    yield return _selectedScanHz;
                    yield return _activeStage;
                    for (int i = 0; i < _stageCount; i++) { yield return _dpiX[i].Value; yield return _dpiY[i].Value; }
                    break;
                case 1:
                    yield return _trkAngle.Value;
                    yield return _chkDynEn.Checked ? 1 : 0;
                    yield return _cmbDynMode.SelectedIndex;
                    yield return _numDynThresh.Value;
                    if (_cmbDynMode.SelectedIndex == 3)
                        foreach (float v in _curveCanvas.Nodes) yield return float.IsNaN(v) ? 0 : (decimal)v;
                    break;
                case Power:
                    yield return _numSleep.Value;
                    yield return _numLowBat.Value;
                    foreach (var led in _cmbLeds) yield return led.SelectedIndex;
                    break;
                case Calibration:
                    yield return _lodAsym.Selected ? 1 : 0;
                    if (_lodAsym.Selected) { yield return _lodLift; yield return _lodLand; }
                    else yield return _lodPreset;
                    break;
                case Sensor:
                    yield return _sldDeadzone.Value;
                    yield return _sldLanding.Value;
                    yield return _chkDisableRest.Checked ? 1 : 0;
                    yield return _chkAngleSnap.Checked ? 1 : 0;
                    yield return _chkDownshift.Checked ? 1 : 0;
                    break;
            }
        }

        void RememberSettings()
        {
            foreach (int page in _editableViews) _baseline[page] = Settings(page).ToArray();
            UpdateEditIndicators();
        }

        void WatchEdits()
        {
            EventHandler edit = (s,e) => UpdateEditIndicators();
            foreach (var n in _dpiX.Concat(_dpiY).Concat(new[] { _numSleep, _numLowBat, _numDynThresh })) n.ValueChanged += edit;
            foreach (var b in _stages.Concat(_rateBtns).Concat(_scanBtns)) b.Click += edit;
            foreach (var b in new Button[] { _btnAddStage, _btnDelStage, _lodSym, _lodAsym, _btnCurveFlat }) b.Click += edit;
            foreach (var c in _cmbLeds) c.SelectedIndexChanged += edit;
            _cmbDynMode.SelectedIndexChanged += edit;
            foreach (var c in new[] { _chkDynEn, _chkSplitXY, _chkDisableRest, _chkAngleSnap, _chkDownshift }) c.CheckedChanged += edit;
            foreach (var s in new[] { _sldLodLift, _sldLodLand, _sldLanding, _sldDeadzone, _trkAngle }) s.ValueChanged += edit;
            _multiple.Click += edit;
            _curveCanvas.CurveChanged += edit;
        }

        void UpdateEditIndicators()
        {
            if (_loadingUi || _baseline[0] == null) return;
            bool highlight = false;
            foreach (int page in _editableViews)
            {
                bool changed = !Settings(page).SequenceEqual(_baseline[page]);
                var b = _navBtns[page];
                if (changed != b.Pending) { b.Pending = changed; b.Invalidate(); }
                if (changed && (page == 1 ? 1 : 0) == _currentTab) highlight = true;
            }
            if (_btnApply.Primary != highlight) { _btnApply.Primary = highlight; _btnApply.Invalidate(); }
        }

        string PageName(int idx)
        {
            string[] names = _zh ? new[] { "灵敏度", "动态与旋转", "自定义", "轮询测试", "固件", "宏", "高级", "电源", "校准" }
                : new[] { "Sensitivity", "Dynamics & rotation", "Customize", "Polling test", "Firmware", "Macros", "Advanced", "Power", "Calibration" };
            return names[idx] + (idx == 4 && _hasNewFirmware ? "  •" : "");
        }

        void SwitchTab(int idx)
        {
            if (idx != 3) SetSampling(false);
            if (_view != idx) _pages[_view].Visible = false;
            _view = idx;
            _drawer = false;
            // These views share the original Performance apply transaction.
            _currentTab = (idx == Sensor || idx == Power || idx == Calibration) ? 0 : idx;
            for (int i = 0; i < PageCount; i++) _navBtns[i].Selected = i == idx;
            _btnApply.Visible = _currentTab <= 1;
            _actionBar.Width = _currentTab <= 1 ? 232 : 76;
            UpdateEditIndicators();
            LayoutShell();
            _pages[idx].Visible = true;
            Tip(_btnApply, _currentTab == 0 ? L("应用性能、传感器与电源设置", "Apply performance, sensor and power settings")
                : L("应用角度与动态灵敏度", "Apply angle and sensitivity"));
            if (idx == 4 && _manifest == null) CheckFirmwareUpdates(true);
        }

        void ApplyLanguage()
        {
            for (int i = 0; i < PageCount; i++)
            {
                _navBtns[i].Font = Ui.Font(17);
                _navBtns[i].AccessibleName = null;
            }
            LayoutShell();
            _cmbDevices.Placeholder = L("未连接设备", "No device");
            Tip(_cmbDevices, _cmbDevices.Text);
            _btnApply.Font = Ui.Font(16);
            _btnApply.Text = L("应用", "Apply");
            Tip(_toggleSidebar, L("切换导航栏", "Toggle navigation"));
            string support = L("支持作者", "Support"), report = L("问题反馈", "Report an issue");
            Tip(_btnSponsor, support);
            Tip(_btnBugReport, report);
            Tip(_btnRefresh, L("刷新设备", "Refresh devices"));
            Tip(_btnImport, L("导入配置", "Import profile"));
            Tip(_btnExport, L("导出配置", "Export profile"));
            Tip(_btnLang, L("English", "中文"));
            UpdateHistoryButtons();
        }

        void RebuildAllPagesForLanguage()
        {
            SuspendLayout();
            try
            {
                var restore = CaptureDraft();
                Ui.Chinese = _zh;
                Font = Ui.Font(15);
                _tips.RemoveAll();
                foreach (var page in _pages)
                {
                    page.AutoScrollPosition = Point.Empty;
                    while (page.Controls.Count > 0) page.Controls[0].Dispose();
                }
                BuildPages();
                ApplyLanguage();
                BindSnapshotToUi(false);
                UpdateBadges();
                _loadingUi = true;
                try { restore(); } finally { _loadingUi = false; }
                if (_manifest != null) DisplayManifest(true);
                SwitchTab(_view);
                SetStatus("", Ui.Muted);
            }
            finally { ResumeLayout(true); }
        }

        // Keep drafts local: switching language must not apply settings or reset a work in progress.
        Action CaptureDraft()
        {
            int rate = _selectedRate, count = _stageCount, active = _activeStage;
            int multiCount = _multiCount, multiActive = _multiActive;
            int scanHz = _selectedScanHz;
            bool split = _chkSplitXY.Checked, fineDpi = _fineDpi.Checked, asymmetric = _lodAsym.Selected;
            var x = Array.ConvertAll(_dpiX, n => n.Value);
            var y = Array.ConvertAll(_dpiY, n => n.Value);
            int preset = _lodPreset, lift = _lodLift, land = _lodLand;
            decimal sleep = _numSleep.Value, low = _numLowBat.Value, threshold = _numDynThresh.Value;
            var leds = Array.ConvertAll(_cmbLeds, c => c.SelectedIndex);
            int angle = _trkAngle.Value, mode = _cmbDynMode.SelectedIndex, dz = _sldDeadzone.Value, smooth = _sldLanding.Value;
            bool dyn = _chkDynEn.Checked, rest = _chkDisableRest.Checked, snap = _chkAngleSnap.Checked, down = _chkDownshift.Checked;
            var curve = _curveCanvas.Nodes;
            var cats = Array.ConvertAll(_cmbBtnCat, c => c.SelectedIndex);
            var acts = Array.ConvertAll(_cmbBtnAct, c => c.SelectedIndex);
            bool unlockDpi = _chkUnlockDpiBtnRemap.Checked;
            int selectedKey = _selectedKey;
            int macro = _lbMacros.SelectedIndex;
            int step = _lbSteps.SelectedIndex, key = _cmbAddKey.SelectedIndex, kind = _cmbAdvKind.SelectedIndex;
            decimal delay = _numAddDelay.Value, jitter = _numAdvJitter.Value;
            bool adv = _chkMacroAdv.Checked, real = _chkMacroRealDelay.Checked;
            string url = _txtManifestUrl.Text;
            return () => {
                _selectedRate = rate; _selectedScanHz = scanHz;
                HighlightRateButtons();
                UpdateFrameSyncControlsState();
                _multiCount = multiCount; _multiActive = multiActive;
                _stageCount = count; _activeStage = active; _chkSplitXY.Checked = split;
                _fineDpi.Checked = fineDpi;
                for (int i = 0; i < 5; i++) { _dpiX[i].Value = x[i]; _dpiY[i].Value = y[i]; }
                UpdateDpiSplitUi();
                SetLodSettings(asymmetric, preset, lift, land);
                _numSleep.Value = sleep; _numLowBat.Value = low;
                for (int i = 0; i < 3; i++) _cmbLeds[i].SelectedIndex = leds[i];
                _trkAngle.Value = angle; _cmbDynMode.SelectedIndex = mode; _chkDynEn.Checked = dyn;
                _numDynThresh.Value = threshold; _curveCanvas.Nodes = curve; _curveCanvas.Invalidate();
                _chkDisableRest.Checked = rest; _chkAngleSnap.Checked = snap; _chkDownshift.Checked = down;
                _sldDeadzone.Value = dz; _sldLanding.Value = smooth;
                HighlightSmoothingPreset();
                for (int i = 0; i < 6; i++) { _cmbBtnCat[i].SelectedIndex = cats[i]; _cmbBtnAct[i].SelectedIndex = acts[i]; }
                _chkUnlockDpiBtnRemap.Checked = unlockDpi;
                SelectBinding(selectedKey);
                _lbMacros.SelectedIndex = macro; _chkMacroAdv.Checked = adv; _chkMacroRealDelay.Checked = real;
                _cmbAddKey.SelectedIndex = key; _cmbAdvKind.SelectedIndex = kind;
                _numAddDelay.Value = delay; _numAdvJitter.Value = jitter; _lbSteps.SelectedIndex = step;
                _txtManifestUrl.Text = url;
            };
        }

        void PreviewNotice() { SetStatus(L("离线预览 · 未写入设备", "Offline preview · No device writes"), Ui.Muted); }

        void BuildPointerPrecision(Panel page)
        {
            bool enabled;
            bool available = WinPointerPrecision.TryGetEnabled(out enabled);
            var toggle = Switch(page, L("Windows 提高指针精确度", "Windows Enhance Pointer Precision"), 36, 550, 348, enabled);
            toggle.Enabled = available && !_previewMode;
            toggle.Font = Ui.Font(16);
            var note = Caption(page, available ? L("系统鼠标加速", "System mouse acceleration") :
                L("无法读取系统设置", "System setting unavailable"), 390, 550, 324, 28, 14, false, true, true);
            note.ForeColor = enabled ? C_WARN : C_MUTED;
            toggle.Click += (s,e) => {
                if (_previewMode) return;
                bool actual;
                bool ok = WinPointerPrecision.SetEnabled(toggle.Checked);
                if (WinPointerPrecision.TryGetEnabled(out actual)) toggle.Checked = actual;
                else toggle.Enabled = false;
                note.ForeColor = toggle.Checked ? C_WARN : C_MUTED;
                SetStatus(ok ? L("已更新 Windows 指针设置", "Windows pointer setting updated.") :
                    L("无法更新 Windows 指针设置", "Could not change Windows pointer settings."), ok ? C_ACCENT : C_ERR);
            };
        }

        void BuildPageFirmware(Panel p)
        {
            _lblFwCurBig = Caption(p, "", 0, 0, 610, 36, 18, true);
            _lblFwCurBig.ForeColor = Ui.Green;
            _lblFwDongle = Caption(p, "", 620, 0, 260, 36, 14, false, true, true);
            _lblFwConnHint = Caption(p, "", 0, 38, CARD_W, 28, 13, false, true);
            Rule(p, 0, 84, CARD_W);
            Caption(p, L("更新源", "Update source"), 0, 101, 220, 28, 15, true);
            Caption(p, L("HTTPS 清单地址 · 留空使用本地文件", "HTTPS manifest URL · Empty for local files"), 274, 101, 606, 28, 13, false, true, true);
            _txtManifestUrl = Field(p, 0, 140, 561);
            _btnCheckUpdate = ActionButton(p, L("检查更新", "Check updates"), "refresh-cw", 574, 140, 154, () => CheckFirmwareUpdates(false));
            _btnOpenOfficial = ActionButton(p, L("官方支持", "Razer support"), "arrow-up-right", 738, 140, 142, () => {
                string url = _manifest != null && !string.IsNullOrEmpty(_manifest.OfficialSupportUrl)
                    ? _manifest.OfficialSupportUrl : "https://mysupport.razer.com/app/answers/detail/a_id/20803/";
                try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
            });
            _lblFwCheckResult = Caption(p, "", 0, 181, CARD_W, 30, 13, false, true);
            _cmbReleases = Combo(p, 0, 233, 560);
            _cmbReleases.Placeholder = L("暂无可用版本", "No releases");
            _cmbReleases.SelectedIndexChanged += (s,e) => ShowSelectedReleaseDetails();
            _lblFwSha = Caption(p, "", 566, 233, 314, 32, 13, false, true, true);
            var notes = new Panel { Bounds = new Rectangle(0, 278, CARD_W, 174), BackColor = Ui.Panel, Padding = new Padding(14) };
            _txtChangelog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = Ui.Panel, ForeColor = Ui.Ink, BorderStyle = BorderStyle.None, Font = Ui.Font(14) };
            notes.Controls.Add(_txtChangelog);
            p.Controls.Add(notes);
            _flashNotice = Caption(p, L("刷写时请保持 USB 有线直连", "Keep USB connected while flashing."), 0, 477, 270, 38, 13, false, true);
            ActionButton(p, L("清理更新器残留", "Clear updater cache"), "trash-2", 283, 477, 217, () => {
                if (_previewMode) { PreviewNotice(); return; }
                int removed, remaining;
                FirmwareManager.CleanAllUpdaterTempResidue(null, out removed, out remaining);
                string result = string.Format(L("已清理 {0} 项更新器残留", "Cleared {0} updater cache item(s)."), removed);
                if (remaining > 0)
                    result += string.Format(L("，{0} 项仍被占用，请关闭更新器后重试。", " {0} locked. Close the updater and retry."), remaining);
                SetStatus(result, remaining > 0 ? C_WARN : C_ACCENT);
            }).Height = 38;
            _btnDoRollback = ActionButton(p, L("回滚原厂固件", "Restore stock"), "rotate-ccw", 510, 477, 170, RunRollbackToStock);
            _btnDoUpdate = ActionButton(p, L("更新固件", "Flash firmware"), "download", 690, 477, 190, RunSelectedFirmwareUpdate, null, true);
            _btnDoRollback.Height = _btnDoUpdate.Height = 38;
            _noRelease = new Panel { Bounds = new Rectangle(0, 228, CARD_W, 218) };
            _noRelease.Paint += (s,e) => {
                Ui.Box(e.Graphics, _noRelease.ClientRectangle, 8, Ui.Panel, Ui.Field);
                Ui.Icon(e.Graphics, "cpu", 420, 55, 40, Ui.Muted);
            };
            Caption(_noRelease, L("暂无可用版本", "No firmware releases"), 0, 105, CARD_W, 32, 16, true).TextAlign = ContentAlignment.MiddleCenter;
            _noRelease.BackColor = Ui.Panel;
            p.Controls.Add(_noRelease);
            BuildRecoveryActions(p);
            ShowSelectedReleaseDetails();
        }
    }
}
