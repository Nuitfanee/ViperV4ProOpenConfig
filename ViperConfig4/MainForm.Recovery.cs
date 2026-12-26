// ViperV4Pro-OpenConfig, non-commercial derivative. See LICENSE.
// Original author: Qiye-Theideamaker. Upstream co-author: loannes.
// https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig
using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        UiButton _btnReturnPrevStable;

        void BuildRecoveryActions(Panel p)
        {
            _flashNotice.SetBounds(0, 526, 500, 38);
            ActionButton(p, L("清空板载高级设置", "Clear advanced settings"), "list-x", 0, 477, 273,
                RunClearPersistentSensor, L("保留 DPI、回报率、LOD 和按键映射", "Keeps DPI, polling, LOD and button mappings.")).Height = 38;
            _btnReturnPrevStable = ActionButton(p, L("回到上一正式版", "Return to previous stable"), "undo-2",
                510, 526, 370, RunReturnToPreviousStable);
            _btnReturnPrevStable.Height = 38;
            _btnReturnPrevStable.Visible = false;
        }

        void CheckFirmwareUpdates(bool silent)
        {
            try
            {
                _manifest = FirmwareManager.LoadManifest(_txtManifestUrl.Text);
                DisplayManifest(silent);
            }
            catch (Exception ex)
            {
                // A failed refresh must not leave the previous source's recovery actions available.
                _manifest = new FirmwareManifest();
                DisplayManifest(true);
                _lblFwCheckResult.ForeColor = C_ERR;
                _lblFwCheckResult.Text = L("检查更新失败：", "Update check failed: ") + ex.Message;
                Tip(_lblFwCheckResult, _lblFwCheckResult.Text);
            }
        }

        void DisplayManifest(bool silent)
        {
            _cmbReleases.Items.Clear();
            foreach (var r in _manifest.Releases) _cmbReleases.Items.Add(r);
            if (_cmbReleases.Items.Count > 0) _cmbReleases.SelectedIndex = 0;

            string curVer = _snap.Connected ? _snap.FirmwareVersion : "";
            FirmwareRelease latest = _manifest.Releases.Count > 0 ? _manifest.Releases[0] : null;
            _hasNewFirmware = latest != null && !string.IsNullOrEmpty(curVer) && FirmwareManager.CompareVersion(latest.Version, curVer) > 0;
            if (latest == null)
            {
                _lblFwCheckResult.ForeColor = C_MUTED;
                _lblFwCheckResult.Text = _txtManifestUrl.TextLength == 0 ? @"patched\firmware_manifest.json" : "";
            }
            else if (_hasNewFirmware)
            {
                _lblFwCheckResult.ForeColor = C_ACCENT;
                _lblFwCheckResult.Text = L("有新版本：", "Update available: ") + latest.Version;
                if (!silent) SetStatus(_lblFwCheckResult.Text, C_ACCENT);
            }
            else if (!string.IsNullOrEmpty(curVer))
            {
                _lblFwCheckResult.ForeColor = C_ACCENT;
                _lblFwCheckResult.Text = string.Format(L("当前已是最新版本（鼠标 {0}，通道最新 {1}，官方基准 {2}）",
                    "Up to date (Mouse: {0}, Latest: {1}, Stock: {2})"), curVer, latest.Version, _manifest.OfficialStockVersion);
                if (!silent) SetStatus(L("固件检查完成：当前已是最新版本 ", "Firmware up to date: ") + curVer, C_ACCENT);
            }
            else
            {
                _lblFwCheckResult.ForeColor = C_MUTED;
                _lblFwCheckResult.Text = string.Format(L("已载入更新清单（共 {0} 个版本，最新 {1}）", "Loaded manifest ({0} release(s), latest {1})"),
                    _manifest.Releases.Count, latest.Version);
            }
            Tip(_lblFwCheckResult, _lblFwCheckResult.Text);
            ShowSelectedReleaseDetails();
            UpdateReturnPreviousStableButton();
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
            if (rollback)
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

        bool ConfirmWiredConnection()
        {
            if (!_snap.Connected || _snap.Pid != 0x00E6) return true;
            MessageBox.Show(this, L("当前为无线连接。请用 USB 线直连鼠标 (00E5)，刷新设备后重试。",
                "Wireless receiver selected. Connect the mouse directly via USB (00E5), refresh and retry."),
                L("需要 USB 连接", "USB required"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        void RunSelectedFirmwareUpdate()
        {
            if (_previewMode) { PreviewNotice(); return; }
            var rel = _cmbReleases.SelectedItem as FirmwareRelease;
            if (rel == null || !ConfirmWiredConnection()) return;
            string cur = _snap.FirmwareVersion;
            if (_snap.Connected && FirmwareManager.CompareVersion(rel.Version, cur) <= 0)
            {
                if (MessageBox.Show(this, string.Format(L("当前版本 {0} 不低于所选版本 {1}。降级需先回滚原厂 1.04.01。\n仍要启动更新器？",
                    "Installed version {0} is not older than {1}. Downgrading requires restoring stock 1.04.01 first.\nLaunch the updater anyway?"), cur, rel.Version),
                    L("版本提示", "Version check"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            }
            string notes = string.Join("\n• ", rel.Notes);
            if (MessageBox.Show(this, string.Format(L("确认更新至 {0}？\n\n• {1}\n\n刷写期间请勿拔下 USB 线。",
                "Update to {0}?\n\n• {1}\n\nDo not unplug USB while flashing."), rel.Title, notes),
                L("确认固件更新", "Confirm update"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            string err;
            if (FirmwareManager.LaunchUpdaterElevated(rel, out err))
                SetStatus(L("已启动更新器 ", "Updater started: ") + rel.Version, C_ACCENT);
            else SetStatus(err, C_ERR);
        }

        bool PatchOnline()
        {
            return _snap.Connected && (_snap.HookActive || (_snap.Sensor != null && _snap.Sensor.PersistSupported));
        }

        bool TryClearPersistentSensor()
        {
            bool cleared = false;
            try { cleared = _transport.ClearPersistentSensor(); }
            catch (Exception ex) { ErrorReporter.LogError("ClearPersistentSensor", ex); }
            if (cleared) ClearHistory();
            ErrorReporter.Log(cleared ? "INFO" : "WARN", "Clear persistent sensor slot: " + (cleared ? "OK" : "FAIL"));
            return cleared;
        }

        bool ClearBeforeRollback()
        {
            if (!PatchOnline() || TryClearPersistentSensor()) return true;
            if (MessageBox.Show(this, L(
                "清空板载高级设置失败。原厂固件会忽略这些设置，但重刷补丁后旧的死区、16K 或帧率设置可能重新生效。\n\n仍要继续启动更新器吗？",
                "Failed to clear the advanced slot. Stock firmware ignores it, but old deadzone, 16K or FPS settings may return if patched firmware is installed again.\n\nLaunch the updater anyway?"),
                L("清空板载高级设置失败", "Could not clear advanced settings"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes) return true;
            SetStatus(L("已取消回滚，请检查有线连接后重试", "Rollback cancelled. Check the USB connection and retry."), C_WARN);
            return false;
        }

        void RunRollbackToStock()
        {
            if (_previewMode) { PreviewNotice(); return; }
            var rb = _manifest == null ? null : _manifest.Rollback;
            if (rb == null || !rb.FileExists || !System.IO.File.Exists(rb.ResolvedPath) ||
                (!string.IsNullOrEmpty(rb.ExpectedSha256) && !rb.Sha256Valid))
            {
                SetStatus(L("未找到原厂回滚包或校验失败", "Stock rollback package missing or checksum mismatch."), C_ERR);
                return;
            }
            if (!ConfirmWiredConnection()) return;
            if (MessageBox.Show(this, string.Format(L(
                "确认回滚至原厂固件 v{0}？\n\n• {1}\n\n在线补丁固件的 8 字节高级设置槽将先被清空，包括死区、落地平滑、帧同步、16K 和独立刷新率。DPI、回报率、LOD、角度和按键映射会保留。\n\n刷写时请勿拔线。完成后拔下 USB 线并关机至少 5 秒再开机。",
                "Restore stock firmware v{0}?\n\n• {1}\n\nIf patched firmware is online, the 8-byte advanced slot (deadzone, landing, Frame Sync, 16K and sensor FPS) will be cleared first. DPI, polling, LOD, angle and buttons are preserved.\n\nKeep USB connected during flashing. Afterwards, unplug USB and switch the mouse off for at least 5 seconds before restarting."),
                rb.Version, string.Join("\n• ", rb.Notes)), L("确认回滚", "Confirm rollback"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!ClearBeforeRollback()) return;
            string err;
            if (FirmwareManager.LaunchUpdaterElevated(rb, out err))
                SetStatus(L("已启动回滚工具。刷完后拔线并关机至少 5 秒再开机。", "Rollback started. After flashing, unplug USB and power off for at least 5 seconds."), C_WARN);
            else SetStatus(err, C_ERR);
        }

        void UpdateReturnPreviousStableButton()
        {
            var prev = FirmwareManager.FindPreviousStableRelease(_manifest);
            bool show = prev != null && prev.FileExists && prev.Sha256Valid;
            if (show) _btnReturnPrevStable.Text = L("回到上一正式版 v", "Return to previous stable v") + prev.Version;
            _btnReturnPrevStable.Visible = show;
        }

        async void RunReturnToPreviousStable()
        {
            if (_previewMode) { PreviewNotice(); return; }
            if (_presetBusy || _readingDevice) return;
            // Discovery refreshes the manifest and selects the wired interface first.
            if (!await ReadSnapshotAndBindAsync(DeviceRead.Discover)) return;
            var plan = FirmwareManager.PlanReturnToPreviousStable(_snap.FirmwareVersion, _snap.Connected, _snap.Pid, _manifest, _zh);
            if (plan.Action == ReturnToPreviousAction.Unavailable || plan.Action == ReturnToPreviousAction.Blocked)
            {
                SetStatus(plan.Message, C_ERR);
                MessageBox.Show(this, plan.Message, L("无法回到上一正式版", "Cannot return to previous stable"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (plan.Action == ReturnToPreviousAction.AlreadyTarget)
            {
                SetStatus(plan.Message, C_ACCENT);
                return;
            }
            string targetVer = plan.TargetStable.Version;
            if (MessageBox.Show(this, plan.Message + L("\n\n请确认已使用 USB 有线直连 (00E5) 并退出雷云。是否继续？",
                "\n\nEnsure USB (00E5) is connected and Synapse is closed. Continue?"),
                L("回到上一正式版 v", "Return to stable v") + targetVer, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            _presetBusy = true;
            try
            {
                if ((plan.Action == ReturnToPreviousAction.FullThreeStep || plan.Action == ReturnToPreviousAction.DirectUpgradeTarget)
                    && !ClearBeforeRollback()) return;

                _transport.Close();
                string err;
                if (plan.Action == ReturnToPreviousAction.FullThreeStep)
                {
                    if (!FirmwareManager.LaunchUpdaterElevated(plan.RollbackToStock, out err))
                    {
                        await ReadSnapshotAndBindAsync(DeviceRead.Discover);
                        if (!IsDisposed) SetStatus(err, C_ERR);
                        return;
                    }
                    if (!await VerifyStockAfterRollback())
                    {
                        if (!IsDisposed) await ReadSnapshotAndBindAsync(DeviceRead.Discover);
                        return;
                    }
                }

                if (!FirmwareManager.LaunchUpdaterElevated(plan.TargetStable, out err))
                {
                    await ReadSnapshotAndBindAsync(DeviceRead.Discover);
                    if (!IsDisposed) SetStatus(err, C_ERR);
                    return;
                }
                string message = string.Format(L("已启动 v{0} 更新器。刷完后拔下 USB 线并关机至少 5 秒，再开机刷新。",
                    "Started the v{0} updater. After flashing, unplug USB and power off for at least 5 seconds, then restart and refresh."), targetVer);
                SetStatus(message, C_ACCENT);
                MessageBox.Show(this, message, Program.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally { _presetBusy = false; }
        }

        async Task<bool> VerifyStockAfterRollback()
        {
            while (MessageBox.Show(this, L(
                "请先在原厂回滚更新器中完成刷写并关闭窗口。\n\n拔下 USB 线，关闭底部开关至少 5 秒，再开机并接回 USB 线。点「确定」核实有线原厂 v1.04.01 并继续刷入目标版本。",
                "Finish the stock rollback and close the updater.\n\nUnplug USB, switch off for at least 5 seconds, then switch on and reconnect USB. Click OK to verify wired stock v1.04.01 and continue to the target version."),
                L("等待原厂回滚完成", "Waiting for stock rollback"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
            {
                SetStatus(L("正在核实有线原厂固件 v1.04.01", "Checking wired stock firmware v1.04.01"), C_MUTED);
                Enabled = false;
                string seenVer = "-";
                try
                {
                    // This is a read-only probe. Do not trigger migration on an intermediate firmware.
                    using (var probe = new ViperTransport())
                    {
                        for (int attempt = 0; attempt < 10; attempt++)
                        {
                            var snapshot = await Task.Run(() => {
                                var wired = ViperTransport.Discover().Find(d => d.Pid == 0x00E5);
                                return wired != null && probe.Open(wired) ? probe.ReadFullSnapshot() : null;
                            });
                            if (IsDisposed) return false;
                            if (snapshot != null && snapshot.Connected && snapshot.Pid == 0x00E5)
                            {
                                seenVer = snapshot.FirmwareVersion;
                                if (FirmwareManager.CompareVersion(seenVer, "1.04.01") == 0) return true;
                            }
                            await Task.Delay(500);
                            if (IsDisposed) return false;
                        }
                    }
                }
                catch (Exception ex) { ErrorReporter.LogError("Verify stock firmware", ex); }
                finally { if (!IsDisposed) Enabled = true; }
                if (IsDisposed || MessageBox.Show(this, string.Format(L(
                    "尚未检测到有线原厂 v1.04.01（当前：{0}）。请检查电源和 USB 连接后重试。",
                    "Wired stock v1.04.01 not confirmed (current: {0}). Check power and USB before retrying."), seenVer),
                    L("核实原厂固件", "Verify stock firmware"), MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return false;
            }
            return false;
        }

        async void RunClearPersistentSensor()
        {
            if (_previewMode) { PreviewNotice(); return; }
            if (!_snap.Connected)
            {
                SetStatus(L("请连接鼠标并刷新设备", "Connect the mouse and refresh devices."), C_WARN);
                return;
            }
            if (!PatchOnline())
            {
                SetStatus(L("当前固件没有需要清空的高级设置槽", "This firmware has no custom advanced slot to clear."), C_MUTED);
                return;
            }
            if (MessageBox.Show(this, L(
                "确认清空板载高级设置（死区、落地平滑、帧同步、16K、独立传感器刷新率）？\n\n传感器将恢复原厂开机策略。DPI、回报率、LOD、角度和按键映射会保留。\n\n完成后请拔下 USB 线并关机至少 5 秒再开机。",
                "Clear custom onboard settings (deadzone, landing, Frame Sync, 16K and sensor FPS)?\n\nThis restores stock sensor boot behavior. DPI, polling, LOD, angle and buttons are preserved.\n\nAfter clearing, unplug USB and power off for at least 5 seconds before restarting."),
                L("确认清空板载高级设置", "Clear advanced settings"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!TryClearPersistentSensor())
            {
                SetStatus(L("清空失败，请唤醒鼠标或改用 USB 有线连接后重试", "Clear failed. Wake the mouse or connect via USB and retry."), C_ERR);
                return;
            }
            await ReadSnapshotAndBindAsync();
            if (!IsDisposed) SetStatus(L("已清空板载高级设置。请拔线并关机至少 5 秒再开机。",
                "Advanced settings cleared. Unplug USB and power off for at least 5 seconds."), C_ACCENT);
        }
    }
}
