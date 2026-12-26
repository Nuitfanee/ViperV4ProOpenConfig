// ViperV4Pro-OpenConfig, non-commercial derivative. See LICENSE.
// Original author: Qiye-Theideamaker. Upstream co-author: loannes.
// https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        string PowerCycleHint()
        {
            return L("请拔下 USB 线，将底部开关关闭至少 5 秒后再开机。",
                "Unplug USB and switch the mouse off for at least 5 seconds, then back on.");
        }

        DeviceSnapshot ReadWithFirmwareMigration(out string notice)
        {
            notice = null;
            var snapshot = _transport.ReadFullSnapshot();
            if (snapshot == null || !snapshot.Connected || string.IsNullOrEmpty(snapshot.FirmwareVersion)
                || snapshot.FirmwareVersion == "-") return snapshot;

            var prefs = UiPrefs.Load();
            var plan = ViperTransport.PlanFirmwareMigration(prefs.LastSeenFwVersion, snapshot.FirmwareVersion, snapshot, _zh);
            if (plan.NeedCleanAndRewrite)
            {
                bool ok = _transport.ExecuteFirmwareMigration(plan);
                ErrorReporter.Log(ok ? "INFO" : "WARN", string.Format("Firmware migration {0} -> {1}: {2}",
                    prefs.LastSeenFwVersion, snapshot.FirmwareVersion, ok ? "OK" : "FAIL"));
                if (!ok)
                {
                    notice = L("板载设置迁移失败，请检查 USB 连接并刷新。", "Onboard migration failed. Check USB and refresh.");
                    return _transport.ReadFullSnapshot();
                }
                notice = plan.Reason + "\r\n\r\n" + PowerCycleHint();
            }
            if (prefs.LastSeenFwVersion != snapshot.FirmwareVersion)
            {
                prefs.LastSeenFwVersion = snapshot.FirmwareVersion;
                prefs.Save();
            }
            return plan.NeedCleanAndRewrite ? _transport.ReadFullSnapshot() : snapshot;
        }

        async void EmergencyClearPersistSlot()
        {
            if (_previewMode) { PreviewNotice(); return; }
            if (!_snap.Connected || !_snap.HookActive || !_snap.Sensor.PersistSupported)
            {
                SetStatus(L("未检测到支持持久槽的设备。", "No device with persistent storage detected."), C_ERR);
                return;
            }
            bool ok = TryClearPersistentSensor();
            if (ok) await ReadSnapshotAndBindAsync();
            if (IsDisposed) return;
            string message = ok ? L("已清空板载高级设置。", "Onboard advanced settings cleared. ") + PowerCycleHint()
                : L("清空失败，请改用 USB 直连或运行：", "Clear failed. Connect via USB or run: ") + Program.ProductName + ".exe --clear-persist";
            SetStatus(message, ok ? C_ACCENT : C_ERR);
            MessageBox.Show(this, message, L("紧急恢复", "Emergency recovery"), MessageBoxButtons.OK,
                ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        }

        bool ConfirmAsync16K(int usb)
        {
            return MessageBox.Show(this, string.Format(L(
                "确认将 {0} Hz 回报率和 16K 异步模式写入板载存储？其他手感设置将保留。\r\n\r\n{1}\r\n\r\n若光标不动，单独断电不会清空板载设置。按 Ctrl+Shift+R 清槽，用 Tab 和空格重新开启帧同步，或运行 {2}.exe --clear-persist，再断电至少 5 秒。",
                "Save {0} Hz polling with 16K async to onboard memory? Other sensor settings are preserved.\r\n\r\n{1}\r\n\r\nIf the pointer freezes, power cycling alone cannot clear these settings. Press Ctrl+Shift+R, use Tab and Space to turn frame sync back on, or run {2}.exe --clear-persist. Then power off for at least 5 seconds."),
                usb, PowerCycleHint(), Program.ProductName), L("确认 16K 异步", "Confirm 16K async"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        async void OnFrameSyncOr16KToggled()
        {
            if (_presetBusy || _readingDevice || !_snap.Connected || !_snap.HookActive) return;
            int usb = SelectedUsbHz();
            bool sync = _tglFrameSync.Checked;
            string reason;
            if (!IsScanAllowed(usb, _selectedScanHz, out reason) ||
                (!sync && !ViperTransport.CanDisableFrameSync(usb, SelectedWants16K(), _snap.HookActive,
                    _snap.Sensor.PersistSupported, _snap.FirmwareVersion, _zh, out reason)))
            {
                UpdateFrameSyncControlsState();
                SetStatus(reason, C_WARN);
                return;
            }
            if (_previewMode)
            {
                _snap.Sensor = PreviewSensorSettings();
                _snap.PollingRateHz = usb;
                UpdateFrameSyncControlsState();
                UpdateSideBySideRegUi(_snap.Sensor, null, usb, 0, 0);
                UpdateBadges();
                PreviewNotice();
                return;
            }

            byte fps;
            bool high;
            ViperTransport.ResolveSensorWriteParams(usb, _selectedScanHz, IsWiredSnap(), out fps, out high);
            bool async16 = high && !sync;
            if (async16 && !ConfirmAsync16K(usb)) { UpdateFrameSyncControlsState(); return; }
            _presetBusy = true;
            Cursor = Cursors.WaitCursor;
            try
            {
                var before = _snap.Clone();
                string detail;
                bool rateOk = usb == _snap.PollingRateHz || _transport.SetPollingRate(usb);
                bool ok = rateOk && _transport.ApplyFrameSyncAnd16K(_snap.Sensor, sync, high, ViperTransport.IsPersistV7(_snap.FirmwareVersion),
                        _zh, out detail, usb, ViperTransport.Is16KAsyncFirmware(_snap.FirmwareVersion), fps);
                if (!await ReadSnapshotAndBindAsync()) return;
                if (!rateOk || !ok || !SensorSettingsMatch(usb, fps, high, !sync))
                {
                    SetStatus(!rateOk ? L("回报率切换失败，未写入帧同步。", "Polling switch failed. Frame sync was not written.") :
                        L("帧同步写入或读回校验失败，请刷新后重试。", "Frame sync write or verification failed. Refresh and retry."), C_ERR);
                    return;
                }
                PushHistory(L("帧同步", "Frame sync"), before, _snap.Clone());
                SetStatus(L("帧同步已保存。", "Frame sync saved. ") + PowerCycleHint(), C_ACCENT);
                if (async16)
                    MessageBox.Show(this, PowerCycleHint() + L("\r\n重启后在「高级」核对实时 SPI：00 10 00 64 01。",
                        "\r\nAfter restarting, check live SPI in Advanced: 00 10 00 64 01."),
                        L("已保存 16K 异步", "16K async saved"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally { Cursor = Cursors.Default; _presetBusy = false; }
        }

        bool SensorSettingsMatch(int usb, byte fps, bool high, bool syncOff)
        {
            var t = _snap.Sensor;
            return _snap.PollingRateHz == usb && t.PersistActive && t.PersistFpsOverride == fps &&
                t.PersistOc16K == high && t.PersistFrameSyncOff == syncOff;
        }

        SensorTelemetry PreviewSensorSettings()
        {
            var t = _snap.Sensor.Clone();
            bool high;
            ViperTransport.ResolveSensorWriteParams(SelectedUsbHz(), _selectedScanHz, IsWiredSnap(), out t.PersistFpsOverride, out high);
            t.PersistActive = true;
            t.PersistFlags = (byte)((t.PersistFlags & 7) | (high ? 8 : 0) | (_tglFrameSync.Checked ? 0 : 16));
            ViperTransport.PopulateTelemetryFromPersist(t, SelectedUsbHz(), _snap.FirmwareVersion, IsWiredSnap());
            return t;
        }

        internal void CheckPreviewRateSelection()
        {
            if (!_previewMode) throw new InvalidOperationException("Preview mode required");
            LoadPreviewData();
            OnUsbRatePicked(1000);
            if (_scanBtns[1].Enabled || !_scanBtns[0].Enabled)
                throw new Exception("Wireless 1000 Hz must allow 1K but not 2K");
            OnScanHzPicked(1000);
            OnUsbRatePicked(4000);
            if (!_scanBtns[2].Selected || _selectedScanHz != 4000)
                throw new Exception("Sensor refresh did not follow higher polling");
            OnScanHzPicked(16000);
            OnUsbRatePicked(2000);
            UpdateEditIndicators();
            if (!_navBtns[0].Pending || _selectedScanHz != 16000 || _snap.PollingRateHz != 8000)
                throw new Exception("Rate draft was lost or applied prematurely");
            _tglFrameSync.Checked = false;
            if (!SensorSettingsMatch(2000, 4, true, true) || !LockRegisters(_snap.Sensor).Is16KAsync())
                throw new Exception("Frame sync lost independent 16K refresh");
            _zh = !_zh;
            RebuildAllPagesForLanguage();
            if (_tglFrameSync.Checked || !_scanBtns[4].Selected || !_rateBtns[1].Selected)
                throw new Exception("Language switch lost polling, refresh or sync");
            _tglFrameSync.Checked = true;
            if (!SensorSettingsMatch(2000, 4, true, false) || !LockRegisters(_snap.Sensor).Is16KLock())
                throw new Exception("Frame sync recovery failed");
            _zh = !_zh;
            RebuildAllPagesForLanguage();
        }

        static LiveLockRegs LockRegisters(SensorTelemetry t)
        {
            return new LiveLockRegs {
                Valid = t.Valid, B24_40 = t.Reg24_40, B24_41 = t.Reg24_41, B24_46 = t.Reg24_46,
                B6_57 = t.Reg6_57, B6_53 = t.Reg6_53
            };
        }

        async Task<bool> ReadRegisterComparisonAsync()
        {
            if (_previewMode)
            {
                var sim = PreviewSensorSettings();
                int hz = SelectedUsbHz();
                var regs = LockRegisters(sim);
                UpdateSideBySideRegUi(sim, regs, hz, hz, hz);
                SetStatus(L("模拟读回：", "Simulated: ") + regs.Classify(_zh, hz), C_MUTED);
                return true;
            }

            // Read into a separate sample: a probe must not overwrite edits or their undo baseline.
            if (!_snap.Connected || !_snap.HookActive) return false;
            var t = new SensorTelemetry();
            int liveHz = 0, profileHz = 0, usb = 0;
            LiveLockRegs live = null;
            var probe = Task.Run(() => {
                usb = _transport.ReadLivePollingRateDetail(out liveHz, out profileHz);
                t.PersistSupported = _transport.ReadPersistentSensor(out t.PersistActive, out t.PersistFlags,
                    out t.PersistDeadzone, out t.PersistLandA, out t.PersistLandB, out t.PersistFpsOverride);
                if (t.PersistSupported && usb > 0)
                {
                    t.Valid = true;
                    ViperTransport.PopulateTelemetryFromPersist(t, usb, _snap.FirmwareVersion, IsWiredSnap());
                }
                _transport.ReadLiveLockRegs(out live);
            });
            _pendingRead = probe;
            await probe;
            if (IsDisposed) return false;
            UpdateSideBySideRegUi(t, live, usb, liveHz, profileHz);
            if (!live.Valid) SetStatus(L("读取 SPI 失败，请唤醒鼠标后重试。", "SPI read failed. Wake the mouse and retry."), C_ERR);
            else if (usb <= 0) SetStatus(L("未读到 USB 回报率。", "USB polling rate unavailable."), C_WARN);
            else SetStatus(live.Classify(_zh, usb), _lblLiveRegsCol.ForeColor);
            return live.Valid && usb > 0;
        }

        void UpdateSideBySideRegUi(SensorTelemetry t, LiveLockRegs live, int usb, int liveHz, int profileHz)
        {
            string usbText = usb > 0 ? usb + " Hz" : L("未知", "Unknown");
            if (t.Valid) ShowSensorRegisters(t);
            else _lblSensorRegs.Text = live == null ? L("需 Livehook 固件", "Livehook firmware required") :
                L("未能读取完整板载状态", "Onboard data unavailable");
            var classification = live != null && live.Valid ? live.ClassifyInfo(_zh, usb) : null;
            string mode = classification != null ? classification.Label : t.Valid ? t.ModeSummary(_zh, usb) : "";
            _samplingMode.Text = mode;
            _btnToggleDev.AccessibleDescription = mode;
            _btnToggleDev.Invalidate();
            string left = L("实时 SPI", "Live SPI") + " (op=2)";
            _lblLiveRegsCol.ForeColor = C_MUTED;
            if (live == null) left += L("\r\n尚未读取", "\r\nNot read yet");
            else
            {
                left += "  " + DateTime.Now.ToString("HH:mm:ss") + (_previewMode ? L("  模拟", "  Simulated") : "");
                left += string.Format("\r\nUSB: {0}  (live: {1} / profile: {2})", usbText, liveHz, profileHz);
                left += live.Valid ? "\r\n" + live.ToLabeledHex() + "\r\n" + mode : L("\r\n读取失败", "\r\nRead failed");
                _lblLiveRegsCol.ForeColor = !live.Valid ? C_ERR :
                    usb <= 0 || liveHz != profileHz || !classification.IsValidKnownMode ? C_WARN : C_ACCENT;
            }
            _lblLiveRegsCol.Text = left;

            string right = L("板载持久槽", "Onboard slot") + " (op=4)";
            _lblPersistRegsCol.ForeColor = C_MUTED;
            if (!t.PersistSupported) right += L("\r\n未读取到持久槽", "\r\nOnboard slot unavailable");
            else
            {
                right += string.Format("\r\nmagic={0}  flags=0x{1:X2}  fpsOverride={2}\r\nDZ={3}  Land={4:X2}/{5:X2}",
                    t.PersistActive ? "0xA5" : "0x00", t.PersistFlags, t.PersistFpsOverride, t.PersistDeadzone, t.PersistLandA, t.PersistLandB);
                if (t.Valid && usb > 0)
                {
                    var expected = LockRegisters(t);
                    right += "\r\n" + expected.Classify(_zh, usb);
                    if (live != null && live.Valid)
                    {
                        bool same = live.B24_40 == expected.B24_40 && live.B24_41 == expected.B24_41 &&
                            live.B24_46 == expected.B24_46 && live.B6_57 == expected.B6_57 && live.B6_53 == expected.B6_53;
                        right += same ? L("\r\n与实时 SPI 一致", "\r\nMatches live SPI") :
                            L("\r\n与实时 SPI 不一致，请拔线断电至少 5 秒。", "\r\nMismatch. Unplug USB and power off for 5+ seconds.");
                        _lblPersistRegsCol.ForeColor = same ? C_ACCENT : C_WARN;
                    }
                }
            }
            _lblPersistRegsCol.Text = right;
        }
    }
}
