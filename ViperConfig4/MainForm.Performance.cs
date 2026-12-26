// ViperV4Pro-OpenConfig, non-commercial derivative. See LICENSE.
// Original authors: Qiye-Theideamaker and loannes
// https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        readonly SmoothSlider[,] _axis = new SmoothSlider[5,2];
        readonly Label[,] _axisLabels = new Label[5,2];
        readonly Panel[] _stageRows = new Panel[5];
        Label _liftTitle, _landTitle, _latency, _scanHint;
        Label _lblLiveRegsCol, _lblPersistRegsCol;
        int _lodPreset, _lodLift, _lodLand;
        Panel _batteryPanel, _sleepPanel, _alertPanel, _dpiSurface, _rateSurface;
        SmoothSlider _minutesTrack, _lowTrack;
        UiCheck _multiple, _fineDpi;
        int _multiCount = 2, _multiActive;

        Panel SettingsPanel(Panel page, int y, int height, string title, string help)
        {
            var p = Surface(page, 0, y, SettingsWidth, height, null);
            Caption(p, title, 36, 31, 204, 38, 20).ForeColor = Ui.Green;
            var detail = Caption(p, help, 246, 22, 456, 56, 14, false, true, true);
            detail.Visible = false;
            var hint = ActionButton(p, "", "circle-help", SettingsWidth-39, 8, 30, null);
            hint.AccessibleName = L("帮助", "Help");
            hint.AccessibleDescription = help;
            hint.ForeColor = Ui.Muted;
            hint.IconSize = 20;
            Action<bool> showHelp = open => hint.Selected = detail.Visible = open;
            hint.Click += (s,e) => showHelp(!hint.Selected);
            hint.Leave += (s,e) => showHelp(false);
            hint.KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) showHelp(false); };
            p.MouseDown += (s,e) => showHelp(false);
            return p;
        }

        void BuildPagePerformance(Panel p)
        {
            var dpi = _dpiSurface = SettingsPanel(p, 0, 326, L("灵敏度", "Sensitivity"),
                L("100 至 50,000 DPI。步进为 50 或 1，手动输入保留整数。", "100 to 50,000 DPI. Step by 50 or 1. Typed values stay exact."));
            _fineDpi = Switch(dpi, L("1 DPI 精调", "1 DPI step"), 350, 87, 144);
            _fineDpi.LabelFirst = true;
            _fineDpi.Font = Ui.Font(16);
            _fineDpi.CheckedChanged += (s,e) => {
                int step = _fineDpi.Checked ? 1 : 50;
                for (int i = 0; i < 5; i++)
                {
                    _dpiX[i].Increment = _dpiY[i].Increment = step;
                    _axis[i,0].Step = _axis[i,1].Step = step;
                }
            };
            var split = Switch(dpi, L("独立 X / Y", "Split X / Y"), 574, 87, 136);
            split.LabelFirst = true;
            split.Font = Ui.Font(16);
            _chkSplitXY = split;
            _chkSplitXY.CheckedChanged += (s,e) => UpdateDpiSplitUi();
            _multiple = Switch(dpi, L("灵敏度等级", "DPI stages"), 40, 87, 140);
            _multiple.LabelFirst = true;
            _multiple.Font = Ui.Font(16);
            _multiple.Click += (s,e) => ToggleStages(_multiple.Checked);
            _btnDelStage = ActionButton(dpi, "", "minus", 199, 85, 32, () => {
                if (_stageCount <= 2) { ToggleStages(false); return; }
                _stageCount--;
                if (_activeStage >= _stageCount) _activeStage = _stageCount - 1;
                ShowDpiStage();
            }, L("删除末档", "Remove last stage"));
            _btnAddStage = ActionButton(dpi, "", "plus", 239, 85, 32, () => {
                if (_stageCount == 5) return;
                int next = _stageCount;
                if (_dpiX[next].Value == _dpiX[next-1].Value)
                {
                    _dpiX[next].Value = Math.Min(50000, _dpiX[next-1].Value * 2);
                    _dpiY[next].Value = _dpiX[next].Value;
                }
                _stageCount++;
                ShowDpiStage();
            }, L("增加档位", "Add stage"));
            Caption(dpi, "DPI", 93, 140, 88, 24, 15, false, true).TextAlign = ContentAlignment.MiddleCenter;
            Caption(dpi, "100", 236, 140, 89, 24, 15, false, true);
            Caption(dpi, "50000", 597, 140, 116, 24, 15, false, true, true);
            for (int i = 0; i < 5; i++)
            {
                int id = i;
                var row = _stageRows[i] = new Panel { Width = 680, Left = 36, BackColor = Ui.Panel };
                dpi.Controls.Add(row);
                var stage = _stages[i] = ActionButton(row, (i+1).ToString(), null, 0, 2, 41, () => {
                    _activeStage = id;
                    for (int j = 0; j < 5; j++) _stages[j].Selected = j == id;
                });
                stage.Stage = true;
                Tip(stage, L("设为当前档位", "Set active stage"));
                stage.Font = Ui.Number(17);
                stage.Height = 41;
                int initial = 400 << i;
                for (int a = 0; a < 2; a++)
                {
                    int axis = a;
                    int y = 6 + 54*a;
                    var input = new UiNumber(100, 50000, initial, 50, 87, 33, true) { Location = new Point(57,y) };
                    if (axis == 0) _dpiX[id] = input; else _dpiY[id] = input;
                    var label = _axisLabels[i,a] = Caption(row, a == 0 ? "X" : "Y", 157, y, 22, 33, 15, false, true);
                    string name = L("档位 ", "Stage ") + (i+1) + " · DPI " + label.Text;
                    var track = _axis[i,a] = new SmoothSlider { Bounds = new Rectangle(193, y+3, 485, 46),
                        Minimum = 100, Maximum = 50000, Step = 50, LogScale = true, Ticks = true, AccessibleName = name };
                    input.AccessibleName = name;
                    track.SetValueImmediate(initial);
                    track.ValueChanged += (s,e) => input.Value = track.Value;
                    input.ValueChanged += (s,e) => {
                        if (axis == 0 && !_loadingUi && !_chkSplitXY.Checked) _dpiY[id].Value = input.Value;
                        track.SetValueImmediate((int)input.Value);
                    };
                    row.Controls.AddRange(new Control[] { input, track });
                }
            }
            var rate = _rateSurface = SettingsPanel(p, 356, 216, L("回报率与刷新率", "Polling & refresh"),
                L("USB 回报率决定报告间隔，传感器刷新率决定每秒扫描次数。",
                  "USB polling sets the report interval. Sensor refresh sets the number of scans per second."));
            Caption(rate, L("USB 回报率 (Hz)", "USB polling (Hz)"), 36, 80, 160, 34, 16);
            Caption(rate, L("传感器刷新率", "Sensor refresh"), 36, 126, 160, 34, 16);
            _latency = Caption(rate, "", 36, 166, 160, 34, 14, false, true);
            _scanHint = Caption(rate, "", 201, 166, 510, 34, 13, false, true);
            var dots = new[] { Color.Lime, Color.Yellow, Color.DarkOrange, Color.FromArgb(255,43,36) };
            for (int i = 0; i < _rateBtns.Length; i++)
            {
                int hz = _rateVals[i];
                var b = ActionButton(rate, hz.ToString(), null, 201 + i * 130, 80, 120,
                    () => OnUsbRatePicked(hz), string.Format("{0} Hz   /   {1:0.###} ms", hz, 1000.0/hz));
                b.Font = Ui.Number(17);
                b.Dot = dots[i];
                b.Height = 34;
                _rateBtns[i] = b;
            }
            for (int i = 0; i < _scanBtns.Length; i++)
            {
                int hz = _scanVals[i];
                // Disabled buttons cannot receive mouse events. Their hosts show the reason.
                var host = new Panel { Bounds = new Rectangle(201 + i * 104, 126, 94, 34) };
                rate.Controls.Add(host);
                var b = ActionButton(host, FormatScanK(hz), null, 0, 0, host.Width, () => OnScanHzPicked(hz));
                b.Font = Ui.Number(17);
                b.Height = host.Height;
                _scanBtns[i] = b;
            }
            HighlightRateButtons();
            UpdateDpiSplitUi();

            BuildCalibration(_pages[Calibration]);
        }

        void BuildCalibration(Panel page)
        {
            var lod = SettingsPanel(page, 0, 318, L("工作高度", "Tracking distance"),
                L("抬升高度决定何时停止追踪，落地高度决定何时恢复。", "Lift-off stops tracking. Landing resumes it."));
            _lodSym = ActionButton(lod, L("对称", "Symmetric"), null, 40, 92, 128, () => SetLodMode(false));
            _lodAsym = ActionButton(lod, L("非对称", "Asymmetric"), null, 180, 92, 142, () => SetLodMode(true));
            _liftTitle = Caption(lod, "", 36, 167, 94, 34, 16);
            _landTitle = Caption(lod, L("落地", "Landing"), 36, 234, 94, 34, 16);
            _sldLodLift = new SmoothSlider { Bounds = new Rectangle(140, 167, 420, 34) };
            _sldLodLand = new SmoothSlider { Minimum = 1, Maximum = 25, Bounds = new Rectangle(140, 234, 420, 34), AccessibleName = _landTitle.Text };
            lod.Controls.AddRange(new Control[] { _sldLodLift, _sldLodLand });
            _lblLodLiftVal = Caption(lod, "", 564, 167, 150, 34, 15, false, true, true);
            _lblLodLandVal = Caption(lod, "", 564, 234, 150, 34, 15, false, true, true);
            _sldLodLift.ValueChanged += OnLodSliderChanged;
            _sldLodLand.ValueChanged += OnLodSliderChanged;
            SetLodSettings(true, 1, 11, 3);
            var match = SettingsPanel(page, 348, 171, L("灵敏度匹配", "Sensitivity matcher"),
                L("比较两只鼠标的实际移动距离，换算 DPI。", "Compare mouse movements to find a matching DPI."));
            Caption(match, L("以另一只鼠标的移动速度为基准", "Match the movement of a reference mouse"), 36, 89, 450, 40, 16);
            ActionButton(match, L("开始匹配", "Match DPI"), "crosshair", 541, 91, 168, OpenSensitivityMatcherWizard, null, true).Height = 38;
        }

        void ToggleStages(bool multiple)
        {
            if (multiple == (_stageCount > 1)) return;
            if (!multiple)
            {
                _multiCount = _stageCount;
                _multiActive = _activeStage;
            }
            // Single-stage edits follow the active preset back to its original slot.
            if (_multiActive != 0)
            {
                // X already updates Y when both axes are linked.
                foreach (var axis in _chkSplitXY.Checked ? new[] { _dpiX, _dpiY } : new[] { _dpiX })
                {
                    decimal first = axis[0].Value;
                    axis[0].Value = axis[_multiActive].Value;
                    axis[_multiActive].Value = first;
                }
            }
            _stageCount = multiple ? _multiCount : 1;
            _activeStage = multiple ? _multiActive : 0;
            ShowDpiStage();
        }

        void ShowDpiStage()
        {
            bool split = _chkSplitXY.Checked;
            int rowHeight = split ? 115 : _shortWindow ? 56 : 61;
            int first = _shortWindow ? 166 : 176;
            _multiple.Checked = _stageCount > 1;
            _dpiSurface.SuspendLayout();
            for (int i = 0; i < 5; i++)
            {
                _stageRows[i].SetBounds(36, first + rowHeight*i, 680, rowHeight);
                _stageRows[i].Visible = i < _stageCount;
                _stages[i].Selected = i == _activeStage;
                _stages[i].Top = split ? 28 : 2;
                _stages[i].AccessibleName = L("档位 ", "Stage ") + (i+1);
                _axisLabels[i,0].Visible = _axisLabels[i,1].Visible = _dpiY[i].Visible = _axis[i,1].Visible = split;
                for (int a = 0; a < 2; a++)
                {
                    var track = _axis[i,a];
                    track.Marks = i == _stageCount - 1 && a == (split ? 1 : 0)
                        ? new[] { 100, 400, 1600, 6400, 15000, 50000 } : null;
                    track.Height = track.Marks == null ? 27 : 46;
                    track.Invalidate();
                }
            }
            _dpiSurface.Height = first + rowHeight*_stageCount + (_shortWindow ? 31 : 38);
            _rateSurface.Top = _dpiSurface.Bottom + (_shortWindow ? 18 : 30);
            _dpiSurface.ResumeLayout();
            _btnAddStage.Visible = _btnDelStage.Visible = _multiple.Checked;
            _btnAddStage.Enabled = _stageCount < 5;
            _btnDelStage.Enabled = _stageCount > 1;
        }

        void UpdateDpiSplitUi()
        {
            if (!_chkSplitXY.Checked)
                for (int i = 0; i < 5; i++) _dpiY[i].Value = _dpiX[i].Value;
            ShowDpiStage();
        }

        bool IsScanAllowed(int usb, int scan, out string reason)
        {
            return ViperTransport.IsSensorRefreshAllowed(usb, scan, IsWiredSnap(),
                _previewMode || _snap.HookActive, _previewMode || (_snap.Sensor != null && _snap.Sensor.PersistSupported),
                _previewMode ? "1.13.00" : _snap.FirmwareVersion, _zh, out reason);
        }

        void OnUsbRatePicked(int hz)
        {
            int previous = _selectedScanHz;
            _selectedRate = hz;
            string reason;
            if (!IsScanAllowed(hz, previous, out reason))
                _selectedScanHz = ViperTransport.DefaultScanHzForPolling(hz, IsWiredSnap());
            RefreshRateSelection(previous != _selectedScanHz ? previous : 0);
        }

        void OnScanHzPicked(int hz)
        {
            string reason;
            if (!IsScanAllowed(SelectedUsbHz(), hz, out reason)) { SetStatus(reason, C_WARN); return; }
            _selectedScanHz = hz;
            RefreshRateSelection(0);
        }

        void RefreshRateSelection(int adjustedFrom)
        {
            HighlightRateButtons();
            UpdateFrameSyncControlsState();
            if (adjustedFrom != 0)
                SetStatus(string.Format(L("{0} Hz 下刷新率已从 {1} 自动调整为 {2}。",
                    "At {0} Hz, refresh was adjusted from {1} to {2}."),
                    SelectedUsbHz(), FormatScanK(adjustedFrom), FormatScanK(_selectedScanHz)), C_WARN);
            else if (SelectedUsbHz() != _snap.PollingRateHz || _selectedScanHz != HwScanHz())
                SetStatus(string.Format(L("待应用：{0} Hz 回报率，{1} 刷新率", "Pending: {0} Hz polling, {1} refresh"),
                    SelectedUsbHz(), FormatScanK(_selectedScanHz)), Ui.Muted);
            else SetStatus("", Ui.Muted);
        }

        void HighlightRateButtons()
        {
            int usb = SelectedUsbHz();
            int nativeHz = ViperTransport.DefaultScanHzForPolling(usb, IsWiredSnap());
            bool higherAvailable = false;
            for (int i = 0; i < _rateBtns.Length; i++) _rateBtns[i].Selected = _rateVals[i] == usb;
            for (int i = 0; i < _scanBtns.Length; i++)
            {
                int hz = _scanVals[i];
                var b = _scanBtns[i];
                string reason;
                // The read overlay temporarily disables the entire workspace while binding.
                bool allowed = IsScanAllowed(usb, hz, out reason);
                if (allowed && hz > nativeHz) higherAvailable = true;
                b.Enabled = allowed;
                b.Selected = allowed && hz == _selectedScanHz;
                b.AccessibleDescription = reason;
                Tip(b.Parent, reason);
                Tip(b, allowed ? string.Format(L("每秒扫描 {0} 次，间隔 {1:0.###} ms", "{0} scans/s, {1:0.###} ms interval"),
                    hz, 1000.0 / hz) : reason);
            }
            _latency.Text = string.Format(L("报告间隔 {0:0.###} ms", "Interval: {0:0.###} ms"), 1000.0 / usb);
            if (!higherAvailable)
                _scanHint.Text = string.Format(L("当前固件仅支持 {0}，更高刷新率需持久化 Livehook 固件。",
                    "Native {0} only. Higher rates require persistent Livehook firmware."), FormatScanK(nativeHz));
            else
                _scanHint.Text = (IsWiredSnap() ? L("有线模式最低为 8K。", "Wired mode requires at least 8K. ") :
                    usb == 1000 ? L("1000 Hz 下不支持 2K。", "2K is unavailable at 1000 Hz. ") :
                    L("刷新率不能低于回报率。", "Refresh must match or exceed polling. ")) +
                    L("应用后请断电至少 5 秒。", "Power off for 5+ seconds after applying.");
            if (_batteryPanel != null && !_batteryPanel.IsDisposed) _batteryPanel.Invalidate();
        }

        void UpdateLodLabels()
        {
            if (_lodAsym.Selected)
            {
                _lblLodLiftVal.Text = string.Format("{0}   ≈ {1:0.0} mm", _lodLift, 0.8 + (_lodLift - 1) * 0.088);
                _lblLodLandVal.Text = string.Format("{0}   ≈ {1:0.0} mm", _lodLand, 0.8 + (_lodLand - 1) * 0.088);
            }
            else
            {
                string level = _lodPreset == 0 ? L("低", "Low") : _lodPreset == 1 ? L("中", "Medium") : L("高", "High");
                _lblLodLiftVal.Text = string.Format("{0} · {1} mm", level, _lodPreset + 1);
            }
        }

        void SetLodSettings(bool asym, int preset, int lift, int land)
        {
            _lodPreset = Math.Max(0, Math.Min(2, preset));
            _lodLift = Math.Max(2, Math.Min(26, lift));
            _lodLand = Math.Max(1, Math.Min(_lodLift - 1, land));
            SetLodMode(asym);
        }

        void SetLodMode(bool asym)
        {
            _lodSym.Selected = !asym;
            _lodAsym.Selected = asym;
            _sldLodLift.AccessibleName = _liftTitle.Text = asym ? L("抬升", "Lift-off") : L("高度", "Distance");
            _landTitle.Visible = _sldLodLand.Visible = _lblLodLandVal.Visible = asym;
            _sldLodLift.Minimum = asym ? 2 : 1;
            _sldLodLift.Maximum = asym ? 26 : 3;
            _sldLodLift.SetValueImmediate(asym ? _lodLift : _lodPreset + 1);
            _sldLodLand.SetValueImmediate(_lodLand);
            UpdateLodLabels();
        }

        void OnLodSliderChanged(object sender, EventArgs e)
        {
            var slider = (SmoothSlider)sender;
            if (!_lodAsym.Selected)
            {
                if (slider != _sldLodLift) return;
                _lodPreset = slider.Value - 1;
            }
            else
            {
                _lodLift = _sldLodLift.Value;
                _lodLand = _sldLodLand.Value;
                if (_lodLand >= _lodLift)
                {
                    if (slider == _sldLodLift) _sldLodLand.SetValueImmediate(_lodLand = _lodLift - 1);
                    else _sldLodLift.SetValueImmediate(_lodLift = _lodLand + 1);
                }
            }
            UpdateLodLabels();
        }

        string BatteryIcon()
        {
            return _snap.Charging == 1 ? "battery-charging" : _snap.BatteryPercent < 0 ? "battery" :
                _snap.BatteryPercent < 25 ? "battery-low" : _snap.BatteryPercent < 70 ? "battery-medium" : "battery-full";
        }

        void FitPowerControls()
        {
            _sleepPanel.Height = _alertPanel.Height = _shortWindow ? 168 : 200;
            _minutesTrack.Top = _lowTrack.Top = _shortWindow ? 77 : 92;
            _batteryPanel.Top = _sleepPanel.Bottom + (_shortWindow ? 18 : 28);
        }

        void BuildPagePower(Panel p)
        {
            var sleep = _sleepPanel = Surface(p, 0, 0, 426, 200, null);
            var alert = _alertPanel = Surface(p, 454, 0, 426, 200, null);
            Caption(sleep, L("自动休眠", "Sleep timer"), 28, 27, 200, 36, 19).ForeColor = Ui.Green;
            Caption(alert, L("低电量提醒", "Low battery alert"), 28, 27, 200, 36, 19).ForeColor = Ui.Green;
            _numSleep = Number(sleep, 242, 29, 116, 0, 65535, 300, 60);
            _numLowBat = Number(alert, 242, 29, 116, 5, 100, 30, 5);
            Caption(sleep, L("秒", "sec"), 364, 29, 50, 32, 14, false, true);
            Caption(alert, "%", 364, 29, 50, 32, 14, false, true);
            var mins = _minutesTrack = new SmoothSlider { Bounds = new Rectangle(23, 92, 380, 74), Minimum = 1, Maximum = 15,
                Marks = new[] { 1, 15 }, Format = v => v + L(" 分钟", " min"), AccessibleName = L("休眠分钟", "Sleep minutes") };
            var low = _lowTrack = new SmoothSlider { Bounds = mins.Bounds, Minimum = 5, Maximum = 100, Step = 5,
                Marks = new[] { 5, 100 }, Format = v => v + "%", AccessibleName = L("电量", "Battery") };
            sleep.Controls.Add(mins); alert.Controls.Add(low);
            mins.SetValueImmediate(5); low.SetValueImmediate(30);
            mins.ValueChanged += (s,e) => _numSleep.Value = mins.Value * 60;
            low.ValueChanged += (s,e) => _numLowBat.Value = low.Value;
            _numSleep.ValueChanged += (s,e) => {
                int seconds = (int)_numSleep.Value;
                mins.Format = v => seconds % 60 == 0 ? (seconds / 60) + L(" 分钟", " min") : seconds + " s";
                mins.SetValueImmediate((int)Math.Round(seconds / 60.0));
            };
            _numLowBat.ValueChanged += (s,e) => { low.SetValueImmediate((int)_numLowBat.Value); _batteryPanel.Invalidate(); };
            _batteryPanel = Surface(p, 0, 228, CARD_W, 345, null);
            FitPowerControls();
            Caption(_batteryPanel, L("接收器指示灯", "Receiver LEDs"), 28, 27, 320, 36, 19).ForeColor = Ui.Green;
            _ledStatus = Caption(_batteryPanel, "", 464, 27, 385, 36, 14, false, true, true);
            _batteryPanel.Paint += (s,e) => {
                var g = e.Graphics;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Ui.ReceiverImage, 320, 65, 240, 144);
                Color[] light = { Ui.Gray(69), Ui.Green, _snap.BatteryPercent > _numLowBat.Value ? Ui.Green : Ui.Error,
                    _rateBtns[Math.Max(0, Array.IndexOf(_rateVals, SelectedUsbHz()))].Dot, Ui.Error };
                for (int i = 0; i < 3; i++)
                {
                    int cx = 417 + i*23;
                    Color color = light[Math.Max(0, _cmbLeds[i].SelectedIndex)];
                    using (var b = new SolidBrush(Color.FromArgb(72, color))) g.FillEllipse(b, cx-9, 161, 18, 18);
                    using (var b = new SolidBrush(color)) g.FillEllipse(b, cx-4, 166, 8, 8);
                }
            };
            for (int i = 0; i < 3; i++)
            {
                Caption(_batteryPanel, "LED " + (i+1), 29+i*279, 232, 220, 24, 16);
                var c = _cmbLeds[i] = Combo(_batteryPanel, 32+i*279, 268, 258, L("关闭", "Off"), L("连接状态", "Connection"),
                    L("电量", "Battery"), L("回报率", "Polling rate"), L("低电量提醒", "Low battery alert"));
                c.SelectedIndexChanged += (s,e) => _batteryPanel.Invalidate();
                c.Enabled = false;
            }
        }

        sealed class RegisterToggle : UiButton
        {
            public bool Expanded;

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (var font = Ui.Font(14))
                    Ui.DrawText(e.Graphics, AccessibleDescription ?? "", font,
                        new Rectangle(200, 0, Width - 254, Height), Ui.Muted, StringAlignment.Far);
                Ui.Icon(e.Graphics, Expanded ? "chevron-up" : "chevron-down", Width - 32, (Height - 20) / 2, 20, Ui.Ink);
            }
        }

        void BuildPageSensor(Panel page)
        {
            const int inset = 32, inner = CARD_W - 2 * inset;
            var p = Surface(page, 0, 0, CARD_W, 394, null);
            var title = Caption(p, L("平滑组合", "Smoothing presets"), 28, 0, 220, 32, 19);
            title.ForeColor = Ui.Green;
            var immediate = Caption(p, L("预设与帧同步即时写入", "Presets and frame sync write immediately"),
                400, 0, 452, 32, 14, false, true, true);
            string[] presets = { L("V4P 原厂柔稳", "V4P stock"), L("V3P 经典均衡", "V3P balanced"),
                L("零死区微平滑", "Zero deadzone"), L("零阻尼裸感", "Raw") };
            string[] glyphs = { "mouse", "target", "waves", "zap" };
            for (int i = 0; i < 4; i++)
            {
                int id = i;
                string tip = string.Format(L("死区 {0} · 落地平滑 {1} · 静置降档{2}", "Deadzone {0} · Smoothing {1} · Idle downshift {2}"),
                    PresetDeadzone[i], PresetSmoothing[i], i == 0 ? L("开", "on") : L("关", "off"));
                var b = ActionButton(p, presets[i], glyphs[i], inset + 207*i, 0, 195, () => ApplyQuickPresetClick(id), tip);
                b.Font = Ui.Font(16);
                b.IconSize = 22;
                b.TextImageRelation = TextImageRelation.ImageAboveText;
                b.Enabled = false;
                _presetBtns[i] = b;
            }
            _tglFrameSync = Switch(p, L("帧同步", "Frame sync"), inset, 0, 166);
            _tglFrameSync.Font = Ui.Font(16);
            _tglFrameSync.Enabled = false;
            _lblFsPersist = Caption(p, "", 204, 0, 648, 42, 14, false, true, true);
            _tglFrameSync.CheckedChanged += (s,e) => { if (!_loadingUi) OnFrameSyncOr16KToggled(); };

            var tuningLine = Rule(p, inset, 0, inner);
            var tuning = Caption(p, L("精细调节", "Fine tuning"), 28, 0, 115, 34, 19);
            tuning.ForeColor = Ui.Green;
            _lblHookNotice = Caption(p, L("需 Livehook 固件", "Livehook required"), 146, 0, 486, 34, 14, false, true);
            _btnRestoreSensor = ActionButton(p, L("恢复原厂基线", "Restore baseline"), "rotate-ccw", 668, 0, 180, RestoreSensorBaseline,
                L("立即恢复 8K 基线并清除持久覆盖", "Immediately restore 8K defaults and clear overrides."));
            _btnRestoreSensor.Height = 34;
            _btnRestoreSensor.Enabled = false;
            var dz = Caption(p, L("静止死区", "Deadzone"), 28, 0, 115, 28, 16);
            var land = Caption(p, L("落地平滑", "Smoothing"), 460, 0, 115, 28, 16);
            _lblDzVal = Caption(p, "", 146, 0, 274, 28, 14, false, true, true);
            _lblLandVal = Caption(p, "", 578, 0, 274, 28, 14, false, true, true);
            Tip(dz, L("值越大，越能过滤微小抖动", "Higher values filter more jitter."));
            Tip(land, L("鼠标落回垫面时的阻尼", "Damping when landing the mouse."));
            _sldDeadzone = new SmoothSlider { Maximum = 63, Marks = new[] { 0, 20, 32, 40, 63 }, Enabled = false,
                Bounds = new Rectangle(20, 0, 408, 45), AccessibleName = dz.Text };
            _sldLanding = new SmoothSlider { Maximum = 32, Marks = new[] { 0, 2, 8, 16, 32 }, Enabled = false,
                Bounds = new Rectangle(452, 0, 408, 45), AccessibleName = land.Text };
            p.Controls.AddRange(new Control[] { _sldDeadzone, _sldLanding });
            _sldDeadzone.ValueChanged += (s,e) => _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh);
            _sldLanding.ValueChanged += (s,e) => _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh);
            Func<string, int, UiCheck> tuningSwitch = (text, column) => {
                var font = Ui.Font(16);
                int width;
                // Match Ui.DrawText's typographic metrics, including for the longer English labels.
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                using (var format = StringFormat.GenericTypographic)
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    width = (int)Math.Ceiling(g.MeasureString(text, font, int.MaxValue, format).Width) + 16 + 38;
                }
                var toggle = Switch(p, text, inset + (inner - width) * column / 2, 0, width);
                toggle.LabelFirst = true;
                toggle.Font = font;
                return toggle;
            };
            _chkDisableRest = tuningSwitch(L("禁用休眠", "Disable rest"), 0);
            _chkAngleSnap = tuningSwitch(L("直线修正", "Angle snapping"), 1);
            _chkDownshift = tuningSwitch(L("静置降档", "Idle downshift"), 2);
            _sldDeadzone.ValueChanged += (s,e) => HighlightSmoothingPreset();
            _sldLanding.ValueChanged += (s,e) => HighlightSmoothingPreset();
            _chkDownshift.CheckedChanged += (s,e) => HighlightSmoothingPreset();
            _chkDisableRest.Enabled = _chkAngleSnap.Enabled = _chkDownshift.Enabled = false;
            var registersLine = Rule(p, inset, 0, inner);
            _btnToggleDev = new RegisterToggle {
                Bounds = new Rectangle(20, 0, inner + 24, 44), Quiet = true, Glyph = "cpu", IconSize = 19,
                Text = L("传感器寄存器", "Sensor registers"), TextAlign = ContentAlignment.MiddleLeft, Font = Ui.Font(16)
            };
            p.Controls.Add(_btnToggleDev);
            var registers = new Panel { Bounds = new Rectangle(inset, 0, inner, 248), Visible = false };
            p.Controls.Add(registers);
            BuildSensorRegisters(registers);

            // Tighten the gaps first so the expanded comparison fits on a standard screen.
            EventHandler fit = (s,e) => {
                int extra = _btnToggleDev.Expanded ? registers.Height : 0;
                int gap = Math.Max(0, Math.Min(22, (page.ClientSize.Height - extra - 394) / 11));
                p.SuspendLayout();
                title.Top = immediate.Top = 12 + gap;
                foreach (var b in _presetBtns) b.SetBounds(b.Left, 52 + 2*gap, b.Width, 56 + gap);
                _tglFrameSync.Top = 118 + 4*gap;
                _lblFsPersist.Top = _tglFrameSync.Top - 7;
                tuningLine.Top = 159 + 5*gap;
                tuning.Top = _lblHookNotice.Top = _btnRestoreSensor.Top = 169 + 6*gap;
                dz.Top = land.Top = _lblDzVal.Top = _lblLandVal.Top = 209 + 7*gap;
                _sldDeadzone.Top = _sldLanding.Top = 239 + 7*gap;
                _chkDisableRest.Top = _chkAngleSnap.Top = _chkDownshift.Top = 294 + 8*gap;
                registersLine.Top = 334 + 9*gap;
                _btnToggleDev.Top = 340 + 10*gap;
                registers.Top = _btnToggleDev.Bottom + 6;
                p.Height = 394 + 11*gap + extra;
                p.ResumeLayout();
                p.Invalidate();
            };
            _btnToggleDev.Click += (s,e) => {
                bool expanded = _btnToggleDev.Expanded = !_btnToggleDev.Expanded;
                if (!expanded) _chkDbgUnlockWrite.Checked = false;
                registers.Visible = expanded;
                _btnToggleDev.Invalidate();
                fit(s,e);
                if (expanded && p.Height > page.ClientSize.Height) page.ScrollControlIntoView(registers);
                else page.AutoScrollPosition = Point.Empty;
            };
            page.Resize += fit;
            p.Disposed += (s,e) => page.Resize -= fit;
            fit(null, EventArgs.Empty);
        }

        static readonly int[] PresetDeadzone = { 40, 32, 0, 0 };
        static readonly int[] PresetSmoothing = { 32, 2, 2, 0 };

        void HighlightSmoothingPreset()
        {
            for (int i = 0; i < _presetBtns.Length; i++)
                _presetBtns[i].Selected = _snap.Connected && _snap.HookActive && _snap.Sensor.Valid &&
                    _sldDeadzone.Value == PresetDeadzone[i] && _sldLanding.Value == PresetSmoothing[i] && _chkDownshift.Checked == (i == 0);
        }

        void ShowSensorRegisters(SensorTelemetry t)
        {
            if (t.LiveSpiRead)
                _lblSensorRegs.Text = string.Format("SPI  PID:{0:X2}  SQUAL:{1:X2}  b24:40/41/46:{2:X2}/{3:X2}/{4:X2}  b6:53:{5:X2}  b12:4D:{6:X2}  b24:54:{7:X2}  b0:40:{8:X2}",
                    t.ProductId, t.Reg0_07, t.Reg24_40, t.Reg24_41, t.Reg24_46, t.Reg6_53, t.Reg12_4D, t.Reg24_54, t.Reg0_40);
            else
                _lblSensorRegs.Text = string.Format(L("RAM  {0}  标志:{1:X2}  死区:{2}  平滑:{3:X2}/{4:X2}  FPS:{5}",
                    "RAM  {0}  Flags:{1:X2}  Deadzone:{2}  Smoothing:{3:X2}/{4:X2}  FPS:{5}"),
                    t.PersistActive ? L("板载", "Onboard") : L("原厂", "Stock"), t.PersistFlags, t.DeadzoneRaw,
                    t.Reg12_4D, t.Reg24_54, t.PersistFpsOverride == 0 ? L("自动", "Auto") : ViperTransport.FpsModeToHz(t.PersistFpsOverride).ToString());
        }

        void BuildSensorRegisters(Panel registers)
        {
            _lblSensorRegs = Caption(registers, "", 0, 0, registers.Width - 212, 36, 13, false, true);
            _lblSensorRegs.Font = new Font("Consolas", 13, GraphicsUnit.Pixel);
            _btnLiveSpi = ActionButton(registers, L("读取实时 SPI", "Read live SPI"), "activity", registers.Width - 200, 2, 160,
                async () => {
                    if (_previewMode || (_snap.Connected && _snap.HookActive)) await ReadSnapshotAndBindAsync(DeviceRead.LiveRegisters);
                });
            _btnLiveSpi.Enabled = false;
            ActionButton(registers, "", "copy", registers.Width - 32, 2, 32, () => {
                try
                {
                    Clipboard.SetText(_lblLiveRegsCol.Text + "\r\n---\r\n" + _lblPersistRegsCol.Text);
                    SetStatus(L("已复制寄存器核对结果", "Register comparison copied."), C_ACCENT);
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    SetStatus(L("剪贴板正忙，请重试。", "Clipboard busy. Try again."), C_ERR);
                }
            }, L("复制寄存器核对结果", "Copy register comparison"));
            int width = (registers.Width - 20) / 2;
            _lblLiveRegsCol = Caption(registers, L("[实时 SPI 寄存器 · op=2]\r\n尚未读取", "[Live SPI Regs · op=2]\r\nNot read yet"),
                0, 44, width, 134, 13, false, true);
            _lblPersistRegsCol = Caption(registers, L("[板载持久槽 · op=4]\r\n尚未读取", "[Onboard Persist Slot · op=4]\r\nNot read yet"),
                width + 20, 44, width, 134, 13, false, true);
            _lblLiveRegsCol.TextAlign = _lblPersistRegsCol.TextAlign = ContentAlignment.TopLeft;
            Rule(registers, width + 10, 44, 1, 128);
            Rule(registers, 0, 180, registers.Width);
            Caption(registers, L("寄存器组", "Bank"), 0, 185, 110);
            Caption(registers, L("地址 (HEX)", "Reg (hex)"), 120, 185, 110);
            Caption(registers, L("值 (HEX)", "Val (hex)"), 240, 185, 110);
            _numDbgBank = Number(registers, 0, 213, 100, 0, 31, 0);
            _numDbgReg = Number(registers, 120, 213, 100, 0, 0x7E, 0);
            _numDbgVal = Number(registers, 240, 213, 100, 0, 0xFF, 0);
            _numDbgReg.Hexadecimal = _numDbgVal.Hexadecimal = true;
            _lblDbgOut = Caption(registers, "", 352, 213, 128, 32);
            _btnDbgRead = ActionButton(registers, L("读取", "Read"), null, 488, 213, 80, () => {
                if (_previewMode) { PreviewNotice(); return; }
                byte v;
                if (_transport.SpiRead((byte)_numDbgBank.Value, (byte)_numDbgReg.Value, out v))
                {
                    _numDbgVal.Value = v;
                    _lblDbgOut.ForeColor = C_ACCENT;
                    _lblDbgOut.Text = string.Format("= 0x{0:X2} ({0})", v);
                }
                else { _lblDbgOut.ForeColor = C_ERR; _lblDbgOut.Text = "READ FAIL"; }
            });
            _chkDbgUnlockWrite = Switch(registers, L("解锁写入", "Unlock"), 588, 215, 132);
            _btnDbgWrite = ActionButton(registers, L("写入", "Write"), null, 736, 213, 80, async () => {
                if (_previewMode) { PreviewNotice(); return; }
                byte b = (byte)_numDbgBank.Value, r = (byte)_numDbgReg.Value, v = (byte)_numDbgVal.Value;
                if (_transport.SpiWriteVerified(b, r, v))
                {
                    _lblDbgOut.ForeColor = C_ACCENT;
                    _lblDbgOut.Text = string.Format("OK -> 0x{0:X2}", v);
                    await ReadSnapshotAndBindAsync();
                }
                else { _lblDbgOut.ForeColor = C_ERR; _lblDbgOut.Text = "WRITE FAIL"; }
            });
            _btnDbgWrite.ForeColor = Ui.Error;
            _btnDbgRead.Enabled = _chkDbgUnlockWrite.Enabled = _btnDbgWrite.Enabled = false;
            _chkDbgUnlockWrite.CheckedChanged += (s,e) => _btnDbgWrite.Enabled = _chkDbgUnlockWrite.Checked && _snap.HookActive;
        }

        void UpdateFrameSyncControlsState()
        {
            if (_tglFrameSync == null || _tglFrameSync.IsDisposed) return;
            var t = _snap.Sensor;
            bool hookOn = _snap.Connected && _snap.HookActive && t != null && t.Valid;
            string reason = L("未连接或原厂固件：帧同步保持开启。", "Offline or stock firmware: frame sync stays on.");
            bool canToggle = hookOn && ViperTransport.CanDisableFrameSync(SelectedUsbHz(), SelectedWants16K(),
                _snap.HookActive, t.PersistSupported, _snap.FirmwareVersion, _zh, out reason);
            bool syncOn = !canToggle || (!t.PersistFrameSyncOff && t.FrameSyncEnabled);
            bool loading = _loadingUi;
            _loadingUi = true;
            try { _tglFrameSync.Checked = syncOn; }
            finally { _loadingUi = loading; }
            _tglFrameSync.Enabled = canToggle;
            if (!canToggle)
            {
                _lblFsPersist.Text = reason;
                _lblFsPersist.ForeColor = hookOn ? C_WARN : Ui.Muted;
                Tip(_tglFrameSync, reason);
                return;
            }
            _lblFsPersist.Text = string.Format(L("{0} Hz 回报率 · {1} 刷新率 · {2}", "{0} Hz polling · {1} refresh · {2}"),
                SelectedUsbHz(), FormatScanK(_selectedScanHz), syncOn ? L("帧同步开", "Frame sync on") : L("异步", "Async"));
            _lblFsPersist.ForeColor = syncOn ? C_ACCENT : C_WARN;
            Tip(_tglFrameSync, syncOn ? L("切换后请断电至少 5 秒。充电或低电时可能暂时恢复原厂同步。",
                "Power off for at least 5 seconds after changing sync. Charging or low battery can temporarily restore stock sync.") :
                L("紧急恢复：Ctrl+Shift+R 清空板载高级设置", "Emergency recovery: Ctrl+Shift+R clears onboard advanced settings."));
        }
    }
}
