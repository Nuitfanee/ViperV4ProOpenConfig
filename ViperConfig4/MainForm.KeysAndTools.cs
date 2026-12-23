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
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        static readonly Color C_CYAN = Color.FromArgb(56, 189, 248);
        static readonly Color C_AMBER = Color.FromArgb(255, 183, 77);
        Button _btnBugReport;

        // === 6 键板载定义控件 ===
        CardPanel _cardKeys, _cardMac;
        Button _btnKeysRead, _btnKeysDef, _btnKeysSave;
        Label[] _lblBtnNames = new Label[6];
        ComboBox[] _cmbBtnCat = new ComboBox[6];
        ComboBox[] _cmbBtnAct = new ComboBox[6];
        CheckBox _chkUnlockDpiBtnRemap;
        Button _btnResetDpiBtn;
        Label _lblDpiBtnWarn;
        bool _suppressBtnUi;

        // === 软件宏引擎与控件 ===
        readonly MacroEngine _macroEngine = new MacroEngine();
        ToggleSwitch _tglMacroMaster;
        Label _lblMacroMaster;
        CheckBox _chkMacroAdv;
        CheckBox _chkMacroRealDelay;
        Button _btnMacroRec, _btnMacImp, _btnMacExp, _btnMacSave, _btnMacTest;
        Label _lblMacNote;
        CardPanel _cardMatcher;
        Label _lblMatcherHint;
        Button _btnOpenMatcher;
        ListBox _lbMacros;
        ListBox _lbSteps;
        TextBox _txtMacroName;
        ComboBox _cmbMacroTrig;
        ComboBox _cmbMacroMode;
        NumericUpDown _numMacroRepeat;
        CheckBox _chkMacroSuppress;
        Panel _pnlMacroAdv;
        ComboBox _cmbAdvKind;
        NumericUpDown _numAdvJitter;
        ComboBox _cmbAddKey;
        NumericUpDown _numAddDelay;
        bool _suppressMacroUi;
        NotifyIcon _trayIcon;
        bool _trayBalloonShown;

        // === 鼠标灵敏度配对（已迁移至独立向导 SensitivityMatcherDialog） ===
        CheckBox _chkMatchActive = null;

        // === 按钮动作定义项 ===
        sealed class BtnActionItem
        {
            public string LabelZh;
            public string LabelEn;
            public byte[] Rec;
            public BtnActionItem(string zh, string en, params byte[] rec)
            {
                LabelZh = zh; LabelEn = en;
                Rec = new byte[7];
                if (rec != null) Array.Copy(rec, Rec, Math.Min(7, rec.Length));
            }
            public string Label(bool zh) { return zh ? LabelZh : LabelEn; }
        }

        static readonly BtnActionItem[] ACT_MOUSE = {
            new BtnActionItem("鼠标左键", "Left Click", 0x01, 0x01, 0x01),
            new BtnActionItem("鼠标右键", "Right Click", 0x01, 0x01, 0x02),
            new BtnActionItem("鼠标中键", "Middle Click", 0x01, 0x01, 0x03),
            new BtnActionItem("侧键后退 (X1)", "Back (X1)", 0x01, 0x01, 0x04),
            new BtnActionItem("侧键前进 (X2)", "Forward (X2)", 0x01, 0x01, 0x05),
            new BtnActionItem("滚轮向上", "Scroll Up", 0x01, 0x01, 0x09),
            new BtnActionItem("滚轮向下", "Scroll Down", 0x01, 0x01, 0x0A),
        };

        static readonly BtnActionItem[] ACT_DPI = {
            new BtnActionItem("DPI 循环切换", "DPI Cycle", 0x06, 0x01, 0x06),
            new BtnActionItem("DPI 提高 (+)", "DPI Up", 0x06, 0x01, 0x01),
            new BtnActionItem("DPI 降低 (-)", "DPI Down", 0x06, 0x01, 0x02),
        };

        static readonly BtnActionItem[] ACT_MEDIA = {
            new BtnActionItem("静音切换", "Mute", 0x0A, 0x02, 0xE2, 0x00),
            new BtnActionItem("音量 +", "Volume Up", 0x0A, 0x02, 0xE9, 0x00),
            new BtnActionItem("音量 -", "Volume Down", 0x0A, 0x02, 0xEA, 0x00),
            new BtnActionItem("播放 / 暂停", "Play / Pause", 0x0A, 0x02, 0xCD, 0x00),
            new BtnActionItem("下一曲", "Next Track", 0x0A, 0x02, 0xB5, 0x00),
            new BtnActionItem("上一曲", "Prev Track", 0x0A, 0x02, 0xB6, 0x00),
        };

        static readonly BtnActionItem[] ACT_KEY = BuildKeyActions();
        static readonly BtnActionItem[] ACT_SPECIAL = {
            new BtnActionItem("禁用此按键", "Disabled", 0x00, 0x00, 0x00),
            new BtnActionItem("HyperShift 切换键", "HyperShift Layer", 0x0D, 0x00, 0x00),
        };

        static BtnActionItem[] BuildKeyActions()
        {
            var list = new List<BtnActionItem>();
            for (int i = 0; i < 26; i++)
            {
                string ch = ((char)('A' + i)).ToString();
                list.Add(new BtnActionItem("键盘 " + ch, "Key " + ch, 0x02, 0x02, 0x00, (byte)(0x04 + i)));
            }
            for (int i = 1; i <= 9; i++)
                list.Add(new BtnActionItem("键盘 " + i, "Key " + i, 0x02, 0x02, 0x00, (byte)(0x1D + i)));
            list.Add(new BtnActionItem("键盘 0", "Key 0", 0x02, 0x02, 0x00, 0x27));
            list.Add(new BtnActionItem("Space 空格", "Space", 0x02, 0x02, 0x00, 0x2C));
            list.Add(new BtnActionItem("Enter 回车", "Enter", 0x02, 0x02, 0x00, 0x28));
            list.Add(new BtnActionItem("Esc 退出", "Escape", 0x02, 0x02, 0x00, 0x29));
            list.Add(new BtnActionItem("Tab 制表", "Tab", 0x02, 0x02, 0x00, 0x2B));
            list.Add(new BtnActionItem("Left Ctrl", "Left Ctrl", 0x02, 0x02, 0x01, 0x00));
            list.Add(new BtnActionItem("Left Shift", "Left Shift", 0x02, 0x02, 0x02, 0x00));
            list.Add(new BtnActionItem("Left Alt", "Left Alt", 0x02, 0x02, 0x04, 0x00));
            for (int i = 1; i <= 12; i++)
                list.Add(new BtnActionItem("F" + i, "F" + i, 0x02, 0x02, 0x00, (byte)(0x39 + i)));
            return list.ToArray();
        }

        static BtnActionItem[] GetCategoryActions(int cat)
        {
            switch (cat)
            {
                case 0: return ACT_MOUSE;
                case 1: return ACT_DPI;
                case 2: return ACT_KEY;
                case 3: return ACT_MEDIA;
                default: return ACT_SPECIAL;
            }
        }

        static ComboBox MakeDarkCombo(Point loc, int w)
        {
            return new DarkComboBox
            {
                Location = loc, Width = w,
                Font = new Font("Microsoft YaHei UI", 8.8f)
            };
        }

        void InitKeysAndMacrosLifecycle()
        {
            ErrorReporter.SetContextProvider(() =>
            {
                if (_snap == null) return "Device      : <null>";
                string lodInfo = _snap.LodAsymmetric
                    ? string.Format("Asym (Lift={0}, Land={1})", _snap.LodLift, _snap.LodLand)
                    : string.Format("Sym (Preset={0})", _snap.LodPreset);
                string lockRegs = "N/A";
                string sensorFpsInfo = "N/A";
                string rateFpsPair = string.Format("USB {0}Hz + Sensor Stock/Unknown", _snap.PollingRateHz);
                if (_snap.Sensor != null && _snap.Sensor.Valid)
                {
                    byte b40 = _snap.Sensor.Reg24_40;
                    byte b41 = _snap.Sensor.Reg24_41;
                    byte b46 = _snap.Sensor.Reg24_46;
                    bool live = _snap.Sensor.LiveSpiRead;
                    // 打开错误诊断报告时按需直读一次 b24:40/41/46（绝不在待机时轮询，零驻留；加 try/catch 失败则退回缓存值）
                    if (!_previewMode && _snap.Connected && _snap.HookActive)
                    {
                        try
                        {
                            byte r40, r41, r46;
                            if (_transport.SpiRead(24, 0x40, out r40) && _transport.SpiRead(24, 0x41, out r41) && _transport.SpiRead(24, 0x46, out r46))
                            {
                                b40 = r40; b41 = r41; b46 = r46; live = true;
                            }
                        }
                        catch { }
                    }
                    lockRegs = string.Format("b24:40=0x{0:X2}, b24:41=0x{1:X2}, b24:46=0x{2:X2} ({3})",
                        b40, b41, b46, live ? "LiveSPI" : "RAM");

                    // 诊断报告记录 USB 回报率 + 具体传感器刷新率数值（仅对非法残留标记告警）
                    int actFps = _snap.Sensor.ActualSensorFps();
                    byte rawOv = _snap.Sensor.PersistActive ? _snap.Sensor.PersistFpsOverride : (byte)0;
                    int ovHz = ViperTransport.FpsModeToHz(rawOv);
                    int nativeScanHz = ViperTransport.DefaultScanHzForPolling(_snap.PollingRateHz, _snap.Pid == 0x00E5);
                    string ovTxt = ovHz > 0 ? ((ovHz / 1000) + "K (ov=" + rawOv + ")") : ((nativeScanHz / 1000) + "K (ov=0)");
                    bool illegalFpsCombo = _snap.Sensor.PersistActive &&
                                           !ViperTransport.IsLegalPersistentFpsCombo(_snap.PollingRateHz, rawOv, _snap.Sensor.PersistOc16K);
                    sensorFpsInfo = string.Format("actual={0}K ({1} FPS), persistTarget={2}, oc16k={3}, frameSync={4}",
                        actFps / 1000, actFps, ovTxt, _snap.Sensor.Is16KActive || _snap.Sensor.PersistOc16K,
                        _snap.Sensor.PersistFrameSyncOff ? "OFF(persist)" : (_snap.Sensor.FrameSyncEnabled ? "ON" : "OFF(live)"));
                    rateFpsPair = string.Format("{0} Hz + {1}K Refresh (persist={2}{3})",
                        _snap.PollingRateHz, actFps / 1000, ovTxt,
                        illegalFpsCombo ? ", WARN:ILLEGAL_PERSIST_FPS_COMBO" : "");
                }
                return string.Format("Connected   : {0}\nPID         : 0x{1:X4}\nFirmware    : {2}\nLivehook    : {3}\nPollingHz   : {4}\nSensorFps   : {5}\nRateFpsPair : {6}\nLOD         : {7}\nLockRegs    : {8}\nLanguage    : {9}\nTabIndex    : {10}\nMacrosON    : {11} (count={12})",
                    _snap.Connected, _snap.Pid, _snap.FirmwareVersion ?? "-", _snap.HookActive, _snap.PollingRateHz, sensorFpsInfo, rateFpsPair, lodInfo, lockRegs, _zh ? "zh" : "en", _currentTab, _macroEngine.Enabled, _macroEngine.Macros.Count);
            });
            _macroEngine.LoadFromDefault();
            _macroEngine.StatusChanged += msg =>
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    try { BeginInvoke((Action)(() => SetStatus(msg, C_CYAN))); } catch { }
                }
            };
            _macroEngine.RecordingFinished += steps =>
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    try { BeginInvoke((Action)(() => OnMacroRecordingDone(steps))); } catch { }
                }
            };

            // 系统托盘（仅在开启软件宏总开关且最小化时使用）
            if (!_previewMode)
            {
                _trayIcon = new NotifyIcon { Visible = false, Text = "ViperConfig 4" };
                try { if (Icon != null) _trayIcon.Icon = Icon; else _trayIcon.Icon = SystemIcons.Application; } catch { }
                var menu = new ContextMenuStrip();
                menu.Items.Add(L("显示主界面", "Show Window"), null, (s, e) => RestoreFromTray());
                menu.Items.Add(L("暂停/停止全部宏", "Stop All Macros"), null, (s, e) => { _macroEngine.SetEnabled(false); SyncMacroMasterUi(); });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(L("彻底退出", "Exit"), null, (s, e) => { _macroEngine.SetEnabled(false); Close(); });
                _trayIcon.ContextMenuStrip = menu;
                _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
                Resize += (s, e) =>
                {
                    if (WindowState == FormWindowState.Minimized && _macroEngine.Enabled && _trayIcon != null)
                    {
                        Hide();
                        _trayIcon.Visible = true;
                        if (!_trayBalloonShown)
                        {
                            _trayBalloonShown = true;
                            _trayIcon.ShowBalloonTip(2000, "ViperConfig 4", L("软件宏已在系统托盘后台运行，双击图标恢复窗口。", "Macros running in tray. Double-click to restore."), ToolTipIcon.Info);
                        }
                    }
                };
            }
            FormClosing += (s, e) =>
            {
                ToggleRawInput(false);
                _macroEngine.SaveToDefault();
                _macroEngine.Dispose();
                if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); _trayIcon = null; }
            };
        }

        void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            if (_trayIcon != null) _trayIcon.Visible = false;
        }

        // ====================================================================
        // 页面 2：6 键板载定义 + 基础/高级软件宏
        // ====================================================================
        void BuildPageKeysAndMacros(Panel p)
        {
            // Card 1: 6 键板载定义
            var cKeys = new CardPanel
            {
                Location = new Point(0, 0), Size = new Size(CARD_W, 286),
                CardTitle = L("6 键板载自定义（断电/换电脑生效）", "6-Button Onboard Remap (Flash Persistent)"),
                CardSubtitle = L("直接写入 Profile 1 板载 Flash · 至少保留一个左键防锁死 · 底部键 0x60 默认限 DPI 类防无法关机", "Writes Profile 1 onboard Flash · Keeps Left Click · Bottom 0x60 DPI-only by default")
            };
            _cardKeys = cKeys;
            var btnRead = MakeMiniBtn(L("重新读取", "Read"), new Point(CARD_W - 332, 42), 86);
            btnRead.Click += (s, e) => { if (_previewMode) LoadPreviewData(); else ConnectSelectedDevice(); BindButtonsToUi(); };
            var btnDef = MakeMiniBtn(L("恢复默认", "Defaults"), new Point(CARD_W - 238, 42), 86);
            btnDef.Click += (s, e) => ResetSixButtonsToDefaultUi();
            var btnSave = MakeMiniBtn(L("写入板载 Flash", "Save to Flash"), new Point(CARD_W - 144, 42), 128);
            btnSave.BackColor = C_ACCENTD; btnSave.ForeColor = C_ACCENT;
            btnSave.FlatAppearance.BorderColor = C_ACCENT;
            btnSave.Click += (s, e) => SaveSixButtonsToMouse();
            _btnKeysRead = btnRead; _btnKeysDef = btnDef; _btnKeysSave = btnSave;
            cKeys.Controls.AddRange(new Control[] { btnRead, btnDef, btnSave });

            string[] btnNames = {
                L("① 左键 (0x01)", "1. Left (0x01)"),
                L("② 右键 (0x02)", "2. Right (0x02)"),
                L("③ 中键 (0x03)", "3. Middle (0x03)"),
                L("④ 侧键后退 (0x04)", "4. Back (0x04)"),
                L("⑤ 侧键前进 (0x05)", "5. Forward (0x05)"),
                L("⑥ 底部 DPI (0x60)", "6. DPI Btn (0x60)"),
            };
            string[] cats = { L("鼠标按键", "Mouse"), L("DPI 切换", "DPI"), L("键盘单键", "Keyboard"), L("多媒体", "Media"), L("禁用/特殊", "Special") };

            int colW = (CARD_W - 44) / 2;
            for (int i = 0; i < 6; i++)
            {
                int row = i % 3;
                int col = i / 3;
                int x = 16 + col * (colW + 12);
                int y = 84 + row * 48;
                var lblName = new Label
                {
                    Text = btnNames[i], Location = new Point(x, y + 6), Size = new Size(126, 22),
                    ForeColor = C_TEXT, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold)
                };
                _lblBtnNames[i] = lblName;
                cKeys.Controls.Add(lblName);
                int idx = i;
                var cbCat = MakeDarkCombo(new Point(x + 128, y + 2), 96);
                cbCat.Items.AddRange(cats);
                var cbAct = MakeDarkCombo(new Point(x + 230, y + 2), colW - 236);
                cbCat.SelectedIndexChanged += (s, e) => {
                    if (_suppressBtnUi) return;
                    // Bug ②：底部键 (0x60, idx==5) 同时承担长按关机功能，默认只允许 DPI 类 (cat==1)；
                    // 若用户试图在未解锁状态下改为其他类别，弹明确警告确认后再放行
                    if (idx == 5 && cbCat.SelectedIndex != 1 && (_chkUnlockDpiBtnRemap == null || !_chkUnlockDpiBtnRemap.Checked))
                    {
                        var ans = MessageBox.Show(this,
                            L("⚠ 警告：底部 DPI 键 (0x60) 在原厂固件中同时负责长按关机。\n\n将它改为非 DPI 类功能「可能导致鼠标无法关机」！\n\n确认要解锁并改为其他功能吗？（随时可点击下方「一键恢复底部键默认」还原）",
                              "⚠ Warning: The bottom DPI button (0x60) also controls long-press power-off in stock firmware.\n\nRemapping it to a non-DPI function MAY PREVENT POWERING OFF THE MOUSE!\n\nUnlock non-DPI mapping anyway? (You can restore default with one click below.)"),
                            L("底部键 (0x60) 关机风险警告", "Bottom Button (0x60) Power-Off Warning"),
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                        if (ans != DialogResult.Yes)
                        {
                            _suppressBtnUi = true;
                            try { cbCat.SelectedIndex = 1; PopulateActionCombo(5, 1, ViperTransport.GetDefaultButtonRecord(0x60)); }
                            finally { _suppressBtnUi = false; }
                            UpdateBottomDpiBtnWarningUi();
                            return;
                        }
                        if (_chkUnlockDpiBtnRemap != null)
                        {
                            _suppressBtnUi = true;
                            try { _chkUnlockDpiBtnRemap.Checked = true; }
                            finally { _suppressBtnUi = false; }
                        }
                    }
                    PopulateActionCombo(idx, cbCat.SelectedIndex, null);
                    if (idx == 5) UpdateBottomDpiBtnWarningUi();
                };
                _cmbBtnCat[i] = cbCat;
                _cmbBtnAct[i] = cbAct;
                cKeys.Controls.AddRange(new Control[] { cbCat, cbAct });
            }

            // Bug ②：底部键 (0x60) 防无法关机保护行（默认仅 DPI 类 + 显式解锁警告 + 一键恢复底部键默认）
            _chkUnlockDpiBtnRemap = new CheckBox
            {
                Text = L("允许底部键 (0x60) 改为非 DPI 功能（警告：可能导致无法关机）", "Allow non-DPI remap for bottom 0x60 (Warn: may disable power-off)"),
                Location = new Point(16, 228), AutoSize = true, Checked = false,
                ForeColor = C_AMBER, Font = new Font("Microsoft YaHei UI", 8.1f, FontStyle.Bold)
            };
            _chkUnlockDpiBtnRemap.CheckedChanged += (s, e) => {
                if (_suppressBtnUi) return;
                if (_chkUnlockDpiBtnRemap.Checked)
                {
                    var ans = MessageBox.Show(this,
                        L("⚠ 警告：将底部键 (0x60) 改为非 DPI 功能可能导致鼠标无法长按关机（原厂固件限制）。\n\n确认要解锁非 DPI 选项吗？",
                          "⚠ Warning: Remapping bottom button (0x60) to a non-DPI action may prevent powering off the mouse.\n\nUnlock non-DPI actions?"),
                        L("底部键 (0x60) 关机风险警告", "Bottom Button (0x60) Power-Off Warning"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (ans != DialogResult.Yes)
                    {
                        _suppressBtnUi = true;
                        try { _chkUnlockDpiBtnRemap.Checked = false; }
                        finally { _suppressBtnUi = false; }
                    }
                }
                else if (_cmbBtnCat[5] != null && _cmbBtnCat[5].SelectedIndex != 1)
                {
                    // 重新加锁时自动把底部键草稿归位为默认 DPI 循环
                    _suppressBtnUi = true;
                    try { _cmbBtnCat[5].SelectedIndex = 1; PopulateActionCombo(5, 1, ViperTransport.GetDefaultButtonRecord(0x60)); }
                    finally { _suppressBtnUi = false; }
                }
                UpdateBottomDpiBtnWarningUi();
            };

            _btnResetDpiBtn = MakeMiniBtn(L("一键恢复底部键默认", "Reset 0x60 Default"), new Point(CARD_W - 180, 224), 164);
            _btnResetDpiBtn.Height = 26;
            _btnResetDpiBtn.BackColor = UiTheme.WarnSoft;
            _btnResetDpiBtn.ForeColor = UiTheme.Warn;
            _btnResetDpiBtn.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnResetDpiBtn.Click += (s, e) => ResetBottomDpiButtonToDefault();

            _lblDpiBtnWarn = new Label
            {
                Text = L("提示：底部键 (0x60) 默认仅限 DPI 类功能以保障正常关机；软件宏绑定中键/侧键时请保持默认鼠标码。",
                         "Tip: Bottom 0x60 is limited to DPI functions by default to keep power-off working; keep default mouse codes for macros."),
                Location = new Point(16, 256), Size = new Size(CARD_W - 32, 20),
                ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 7.8f)
            };
            cKeys.Controls.AddRange(new Control[] { _chkUnlockDpiBtnRemap, _btnResetDpiBtn, _lblDpiBtnWarn });
            p.Controls.Add(cKeys);

            // Card 2: 基础 + 高级软件宏
            var cMac = new CardPanel
            {
                Location = new Point(0, 298), Size = new Size(CARD_W, 456),
                CardTitle = L("基础 + 高级软件宏（驱动端 · 支持托盘运行）", "Basic & Advanced Macros (Software · Tray Mode)"),
                CardSubtitle = L("支持录制/编辑/随机抖动 · 按 Pause 急停 · 8K FPS 竞技建议关闭总开关以保零钩子延迟",
                                 "Record/edit/jitter · Pause to stop · Keep OFF during 8K FPS play for zero hook overhead")
            };
            _cardMac = cMac;
            _tglMacroMaster = new ToggleSwitch { Location = new Point(16, 48), Size = new Size(46, 24), Checked = _macroEngine.Enabled };
            _tglMacroMaster.CheckedChanged += (s, e) => { _macroEngine.SetEnabled(_tglMacroMaster.Checked); SyncMacroMasterUi(); };
            _lblMacroMaster = new Label { Location = new Point(68, 50), Size = new Size(150, 20), Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold) };
            _chkMacroAdv = new CheckBox { Text = L("高级模式", "Advanced"), Location = new Point(226, 49), AutoSize = true, ForeColor = C_CYAN, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold) };
            _chkMacroAdv.CheckedChanged += (s, e) => { if (_pnlMacroAdv != null) _pnlMacroAdv.Visible = _chkMacroAdv.Checked; };
            _chkMacroRealDelay = new CheckBox { Text = L("录制真实间隔", "Real Delay"), Location = new Point(320, 49), AutoSize = true, Checked = true, ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 8.5f) };

            _btnMacroRec = MakeMiniBtn(L("● 开始录制", "● Record"), new Point(CARD_W - 418, 44), 104);
            _btnMacroRec.BackColor = Color.FromArgb(62, 22, 28); _btnMacroRec.ForeColor = C_ERR;
            _btnMacroRec.FlatAppearance.BorderColor = C_ERR;
            _btnMacroRec.Click += (s, e) => ToggleMacroRecording();

            var btnImp = MakeMiniBtn(L("导入", "Import"), new Point(CARD_W - 306, 44), 68);
            btnImp.Click += (s, e) => ImportMacros(false);
            var btnExp = MakeMiniBtn(L("导出", "Export"), new Point(CARD_W - 230, 44), 68);
            btnExp.Click += (s, e) => ExportMacros();
            var btnSaveM = MakeMiniBtn(L("保存宏配置", "Save Macros"), new Point(CARD_W - 154, 44), 138);
            btnSaveM.BackColor = C_ACCENTD; btnSaveM.ForeColor = C_ACCENT; btnSaveM.FlatAppearance.BorderColor = C_ACCENT;
            btnSaveM.Click += (s, e) => { _macroEngine.SaveToDefault(); SetStatus(L("✓ 已保存宏配置到 macros.v4m", "✓ Saved macros.v4m"), C_ACCENT); };
            _btnMacImp = btnImp; _btnMacExp = btnExp; _btnMacSave = btnSaveM;
            cMac.Controls.AddRange(new Control[] { _tglMacroMaster, _lblMacroMaster, _chkMacroAdv, _chkMacroRealDelay, _btnMacroRec, btnImp, btnExp, btnSaveM });

            // 左侧：宏列表
            _lbMacros = new ListBox
            {
                Location = new Point(16, 86), Size = new Size(192, 260),
                BackColor = C_BG, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9.0f), IntegralHeight = false
            };
            UiTheme.ApplyDarkScrollbars(_lbMacros);
            _lbMacros.SelectedIndexChanged += (s, e) => { if (!_suppressMacroUi) BindSelectedMacroToUi(); };
            var btnNewM = MakeMiniBtn(L("+ 新建", "+ New"), new Point(16, 352), 62);
            btnNewM.Click += (s, e) => {
                _macroEngine.Macros.Add(new MacroDef { Name = L("宏 ", "Macro ") + (_macroEngine.Macros.Count + 1) });
                RefreshMacroList(_macroEngine.Macros.Count - 1);
            };
            var btnDupM = MakeMiniBtn(L("复制", "Dup"), new Point(82, 352), 60);
            btnDupM.Click += (s, e) => {
                var cur = CurrentMacro(); if (cur == null) return;
                var cp = cur.Clone(); cp.Name += " (2)"; cp.TriggerButton = 0;
                _macroEngine.Macros.Add(cp);
                RefreshMacroList(_macroEngine.Macros.Count - 1);
            };
            var btnDelM = MakeMiniBtn(L("删除", "Del"), new Point(146, 352), 62);
            btnDelM.Click += (s, e) => {
                int i = _lbMacros.SelectedIndex; if (i < 0) return;
                _macroEngine.Macros.RemoveAt(i);
                RefreshMacroList(Math.Min(i, _macroEngine.Macros.Count - 1));
            };
            var btnImpSynapse = MakeMiniBtn(L("⚡ 导入雷云宏 (.xml)", "⚡ Import Synapse (.xml)"), new Point(16, 388), 192);
            btnImpSynapse.BackColor = Color.FromArgb(18, 44, 42);
            btnImpSynapse.ForeColor = C_ACCENT;
            btnImpSynapse.FlatAppearance.BorderColor = C_ACCENT;
            btnImpSynapse.Click += (s, e) => ImportMacros(true);
            cMac.Controls.AddRange(new Control[] { _lbMacros, btnNewM, btnDupM, btnDelM, btnImpSynapse });

            // 右侧：宏属性
            int rx = 222;
            int rw = CARD_W - rx - 16;
            cMac.Controls.Add(new Label { Text = L("名称", "Name"), Location = new Point(rx, 88), Size = new Size(40, 20), ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 8.2f) });
            _txtMacroName = new TextBox { Location = new Point(rx + 42, 85), Width = 148, BackColor = C_INPUT, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle };
            _txtMacroName.TextChanged += (s, e) => ApplyMacroMetaFromUi();

            cMac.Controls.Add(new Label { Text = L("触发键", "Trigger"), Location = new Point(rx + 200, 88), Size = new Size(48, 20), ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 8.2f) });
            _cmbMacroTrig = MakeDarkCombo(new Point(rx + 248, 84), 108);
            _cmbMacroTrig.Items.AddRange(new object[] { L("不绑定", "None"), L("中键", "Middle"), L("侧键后退", "Side Back"), L("侧键前进", "Side Fwd") });
            _cmbMacroTrig.SelectedIndexChanged += (s, e) => ApplyMacroMetaFromUi();

            cMac.Controls.Add(new Label { Text = L("模式", "Mode"), Location = new Point(rx + 366, 88), Size = new Size(38, 20), ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 8.2f) });
            _cmbMacroMode = MakeDarkCombo(new Point(rx + 404, 84), 98);
            _cmbMacroMode.Items.AddRange(new object[] { L("单次/定次", "Repeat N"), L("按住循环", "Hold Loop"), L("切换开/关", "Toggle") });
            _cmbMacroMode.SelectedIndexChanged += (s, e) => ApplyMacroMetaFromUi();

            _numMacroRepeat = new NumericUpDown { Location = new Point(rx + 510, 85), Width = 52, Minimum = 1, Maximum = 999, Value = 1, BackColor = C_INPUT, ForeColor = C_TEXT };
            _numMacroRepeat.ValueChanged += (s, e) => ApplyMacroMetaFromUi();
            _chkMacroSuppress = new CheckBox { Text = L("屏蔽原键", "Block Orig"), Location = new Point(rx, 114), AutoSize = true, ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 8.2f) };
            _chkMacroSuppress.CheckedChanged += (s, e) => ApplyMacroMetaFromUi();
            cMac.Controls.AddRange(new Control[] { _txtMacroName, _cmbMacroTrig, _cmbMacroMode, _numMacroRepeat, _chkMacroSuppress });

            // 步骤列表
            _lbSteps = new ListBox
            {
                Location = new Point(rx, 138), Size = new Size(rw, 174),
                BackColor = C_BG, ForeColor = C_TEXT, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.0f), IntegralHeight = false
            };
            UiTheme.ApplyDarkScrollbars(_lbSteps);
            cMac.Controls.Add(_lbSteps);

            // 基础步骤工具栏
            _cmbAddKey = MakeDarkCombo(new Point(rx, 318), 96);
            PopulateVkCombo(_cmbAddKey);
            var btnAddK = MakeMiniBtn(L("+ 按键", "+ Key"), new Point(rx + 100, 316), 66);
            btnAddK.Click += (s, e) => AddKeyStep();
            _numAddDelay = new NumericUpDown { Location = new Point(rx + 172, 319), Width = 62, Minimum = 1, Maximum = 30000, Value = 50, BackColor = C_INPUT, ForeColor = C_TEXT };
            var btnAddD = MakeMiniBtn(L("+ 延迟ms", "+ Delay"), new Point(rx + 238, 316), 74);
            btnAddD.Click += (s, e) => AddDelayStep();
            var btnUp = MakeMiniBtn("↑", new Point(rx + 318, 316), 34);
            btnUp.Click += (s, e) => MoveStep(-1);
            var btnDn = MakeMiniBtn("↓", new Point(rx + 356, 316), 34);
            btnDn.Click += (s, e) => MoveStep(1);
            var btnDelS = MakeMiniBtn(L("删步", "Del"), new Point(rx + 394, 316), 52);
            btnDelS.Click += (s, e) => DeleteStep();
            var btnClrS = MakeMiniBtn(L("清空", "Clr"), new Point(rx + 450, 316), 50);
            btnClrS.Click += (s, e) => { var cur = CurrentMacro(); if (cur != null) { cur.Steps.Clear(); RefreshStepsList(-1); } };
            var btnTest = MakeMiniBtn(L("测试", "Test"), new Point(rx + 504, 316), rw - 504);
            btnTest.ForeColor = C_CYAN;
            btnTest.Click += (s, e) => { var cur = CurrentMacro(); if (cur != null) _macroEngine.TestPlay(cur); };
            _btnMacTest = btnTest;
            cMac.Controls.AddRange(new Control[] { _cmbAddKey, btnAddK, _numAddDelay, btnAddD, btnUp, btnDn, btnDelS, btnClrS, btnTest });

            // 高级工具栏（默认隐藏，勾选高级模式展开）
            _pnlMacroAdv = new Panel { Location = new Point(rx, 352), Size = new Size(rw, 36), BackColor = UiTheme.Card2, Visible = false };
            _cmbAdvKind = MakeDarkCombo(new Point(6, 5), 112);
            _cmbAdvKind.Items.AddRange(new object[] { "Key Tap", "Key Down", "Key Up", "Mouse Left", "Mouse Right" });
            _cmbAdvKind.SelectedIndex = 0;
            _pnlMacroAdv.Controls.Add(new Label { Text = L("抖动±ms", "Jitter"), Location = new Point(126, 9), Size = new Size(54, 18), ForeColor = C_CYAN, Font = new Font("Microsoft YaHei UI", 8.0f) });
            _numAdvJitter = new NumericUpDown { Location = new Point(182, 6), Width = 54, Minimum = 0, Maximum = 500, Value = 0, BackColor = C_INPUT, ForeColor = C_TEXT };
            var btnFast = MakeMiniBtn("×0.8", new Point(246, 3), 50);
            btnFast.Click += (s, e) => ScaleAllDelays(0.8);
            var btnSlow = MakeMiniBtn("×1.2", new Point(300, 3), 50);
            btnSlow.Click += (s, e) => ScaleAllDelays(1.2);
            var btnAddM = MakeMiniBtn(L("+ 按此类型添加", "+ Add Event"), new Point(358, 3), 120);
            btnAddM.ForeColor = C_CYAN;
            btnAddM.Click += (s, e) => AddAdvancedStep();
            _pnlMacroAdv.Controls.AddRange(new Control[] { _cmbAdvKind, _numAdvJitter, btnFast, btnSlow, btnAddM });
            cMac.Controls.Add(_pnlMacroAdv);

            _lblMacNote = new Label
            {
                Text = L("合规提示：软件宏仅限常规办公及允许宏的合法场景，需保持驱动运行（最小化可收进托盘）。部分内核反作弊游戏会拦截或禁止软件宏。",
                         "Note: Software macros are for office/permitted scenarios only (runs in tray). Kernel anti-cheat games may block or prohibit them."),
                Location = new Point(16, 426), Size = new Size(CARD_W - 32, 20),
                ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 7.8f)
            };
            cMac.Controls.Add(_lblMacNote);
            p.Controls.Add(cMac);

            SyncMacroMasterUi();
            RefreshMacroList(_macroEngine.Macros.Count > 0 ? 0 : -1);
            BindButtonsToUi();
        }

        // === 6 键读写与 UI 绑定 ===
        void PopulateActionCombo(int btnIdx, int cat, byte[] selectRec)
        {
            var cb = _cmbBtnAct[btnIdx];
            if (cb == null) return;
            cb.Items.Clear();
            var acts = GetCategoryActions(cat);
            int sel = 0;
            for (int i = 0; i < acts.Length; i++)
            {
                cb.Items.Add(acts[i].Label(_zh));
                if (selectRec != null && selectRec.Length >= 4 &&
                    acts[i].Rec[0] == selectRec[0] && acts[i].Rec[2] == selectRec[2] && acts[i].Rec[3] == selectRec[3])
                    sel = i;
            }
            if (cb.Items.Count > 0) cb.SelectedIndex = sel;
        }

        void BindButtonsToUi()
        {
            if (_cmbBtnCat[0] == null) return;
            _suppressBtnUi = true;
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    byte id = ViperTransport.SixButtonIds[i];
                    byte[] rec = ViperTransport.GetDefaultButtonRecord(id);
                    if (_snap != null && _snap.ButtonsValid)
                    {
                        for (int k = 0; k < _snap.ButtonIds.Length; k++)
                        {
                            if (_snap.ButtonIds[k] == id && _snap.ButtonRecords[0, k] != null)
                            {
                                rec = _snap.ButtonRecords[0, k];
                                break;
                            }
                        }
                    }
                    int cat = 0;
                    if (rec[0] == 0x06) cat = 1;
                    else if (rec[0] == 0x02) cat = 2;
                    else if (rec[0] == 0x0A) cat = 3;
                    else if (rec[0] == 0x00 || rec[0] == 0x0D) cat = 4;
                    _cmbBtnCat[i].SelectedIndex = cat;
                    PopulateActionCombo(i, cat, rec);
                    if (i == 5 && _chkUnlockDpiBtnRemap != null)
                    {
                        // 若鼠标硬件里原本就写着非 DPI 功能，勾选解锁以如实展示并标红警示
                        _chkUnlockDpiBtnRemap.Checked = !ViperTransport.IsDpiButtonRecord(rec);
                    }
                }
            }
            finally { _suppressBtnUi = false; }
            UpdateBottomDpiBtnWarningUi();
        }

        void RelayoutKeysAndMacrosPage(int w)
        {
            if (_cardKeys != null)
            {
                _cardKeys.Width = w;
                if (_btnKeysSave != null) _btnKeysSave.Left = w - 144;
                if (_btnKeysDef != null) _btnKeysDef.Left = w - 238;
                if (_btnKeysRead != null) _btnKeysRead.Left = w - 332;
                int colW = Math.Max(260, (w - 44) / 2);
                int nameW = Math.Min(126, Math.Max(96, colW - 210));
                int catW = Math.Min(96, Math.Max(74, (colW - nameW - 14) * 42 / 100));
                int actW = Math.Max(80, colW - nameW - catW - 12);
                for (int i = 0; i < 6; i++)
                {
                    int row = i % 3;
                    int col = i / 3;
                    int x = 16 + col * (colW + 12);
                    int y = 84 + row * 48;
                    if (_lblBtnNames[i] != null) { _lblBtnNames[i].Location = new Point(x, y + 6); _lblBtnNames[i].Width = nameW; }
                    if (_cmbBtnCat[i] != null) { _cmbBtnCat[i].Location = new Point(x + nameW + 4, y + 2); _cmbBtnCat[i].Width = catW; }
                    if (_cmbBtnAct[i] != null) { _cmbBtnAct[i].Location = new Point(x + nameW + catW + 10, y + 2); _cmbBtnAct[i].Width = actW; }
                }
                if (_btnResetDpiBtn != null) _btnResetDpiBtn.Left = w - 180;
                if (_lblDpiBtnWarn != null) _lblDpiBtnWarn.Width = Math.Max(200, w - 32);
            }
            if (_cardMac != null)
            {
                _cardMac.Width = w;
                int rightEdge = w - 16;
                if (_btnMacSave != null) { _btnMacSave.Left = rightEdge - _btnMacSave.Width; rightEdge = _btnMacSave.Left - 8; }
                if (_btnMacExp != null) { _btnMacExp.Left = rightEdge - _btnMacExp.Width; rightEdge = _btnMacExp.Left - 8; }
                if (_btnMacImp != null) { _btnMacImp.Left = rightEdge - _btnMacImp.Width; rightEdge = _btnMacImp.Left - 8; }
                if (_btnMacroRec != null) { _btnMacroRec.Left = rightEdge - _btnMacroRec.Width; }
                int rw = Math.Max(360, w - 222 - 16);
                if (_lbSteps != null) _lbSteps.Width = rw;
                if (_pnlMacroAdv != null) _pnlMacroAdv.Width = rw;
                if (_btnMacTest != null)
                {
                    int tw = Math.Max(52, rw - 504);
                    _btnMacTest.Left = 222 + 504;
                    _btnMacTest.Width = Math.Min(tw, Math.Max(52, w - 16 - _btnMacTest.Left));
                }
                if (_lblMacNote != null) _lblMacNote.Width = Math.Max(200, w - 32);
            }
        }

        void UpdateBottomDpiBtnWarningUi()
        {
            if (_lblDpiBtnWarn == null || _cmbBtnCat[5] == null) return;
            bool nonDpi = (_cmbBtnCat[5].SelectedIndex != 1);
            if (nonDpi)
            {
                _lblDpiBtnWarn.Text = L(
                    "⚠ 警告：底部键 (0x60) 当前为非 DPI 映射，写入后可能导致鼠标无法长按关机！随时可点右侧「一键恢复底部键默认」还原。",
                    "⚠ WARNING: Bottom button (0x60) is set to a non-DPI action and may prevent powering off! Click 'Reset 0x60 Default' to restore.");
                _lblDpiBtnWarn.ForeColor = C_ERR;
            }
            else
            {
                _lblDpiBtnWarn.Text = L(
                    "提示：底部键 (0x60) 默认仅限 DPI 类功能以保障正常关机；软件宏绑定中键/侧键时请保持默认鼠标码。",
                    "Tip: Bottom 0x60 is limited to DPI functions by default to keep power-off working; keep default mouse codes for macros.");
                _lblDpiBtnWarn.ForeColor = C_MUTED;
            }
        }

        // Bug ②：一键恢复底部键 (0x60) 为原厂默认 DPI 循环（在线时直接单键写回板载，不动其他 5 键）
        void ResetBottomDpiButtonToDefault()
        {
            byte[] defRec = ViperTransport.GetDefaultButtonRecord(0x60);
            _suppressBtnUi = true;
            try
            {
                if (_chkUnlockDpiBtnRemap != null) _chkUnlockDpiBtnRemap.Checked = false;
                if (_cmbBtnCat[5] != null) _cmbBtnCat[5].SelectedIndex = 1;
                PopulateActionCombo(5, 1, defRec);
            }
            finally { _suppressBtnUi = false; }
            UpdateBottomDpiBtnWarningUi();

            if (!_previewMode && _transport != null && _snap != null && _snap.Connected)
            {
                if (_transport.SetButtonRecord(0x60, 0, defRec, true))
                {
                    ErrorReporter.Log("INFO", "Bottom button 0x60 reset to default DPI cycle (06 01 06): OK");
                    ConnectSelectedDevice();
                    BindButtonsToUi();
                    SetStatus(L("✓ 底部键 (0x60) 已一键恢复默认（DPI 循环 / 正常关机）并写入板载 Flash！", "✓ Bottom button (0x60) restored to default DPI Cycle & saved to Flash!"), C_ACCENT);
                }
                else
                {
                    ErrorReporter.Log("WARN", "Bottom button 0x60 reset write failed");
                    SetStatus(L("⚠ 已重置界面上的底部键草稿，但写入鼠标失败，请检查连接后重试。", "⚠ UI reset to default, but writing 0x60 to mouse failed. Check connection."), C_ERR);
                }
            }
            else
            {
                SetStatus(L("✓ 已将底部键 (0x60) 恢复为默认 DPI 循环（连接鼠标后可一键写入板载）。", "✓ Bottom button (0x60) reset to default DPI Cycle (connect mouse to write)."), C_CYAN);
            }
        }

        void ResetSixButtonsToDefaultUi()
        {
            _suppressBtnUi = true;
            try
            {
                if (_chkUnlockDpiBtnRemap != null) _chkUnlockDpiBtnRemap.Checked = false;
                for (int i = 0; i < 6; i++)
                {
                    byte[] rec = ViperTransport.GetDefaultButtonRecord(ViperTransport.SixButtonIds[i]);
                    int cat = (rec[0] == 0x06) ? 1 : 0;
                    _cmbBtnCat[i].SelectedIndex = cat;
                    PopulateActionCombo(i, cat, rec);
                }
            }
            finally { _suppressBtnUi = false; }
            UpdateBottomDpiBtnWarningUi();
            SetStatus(L("已恢复 6 键默认草稿，点击「写入板载 Flash」生效。", "Defaults loaded. Click Save to Flash to apply."), C_CYAN);
        }

        void SaveSixButtonsToMouse()
        {
            var recs = new byte[6][];
            for (int i = 0; i < 6; i++)
            {
                var acts = GetCategoryActions(Math.Max(0, _cmbBtnCat[i].SelectedIndex));
                int ai = Math.Max(0, Math.Min(acts.Length - 1, _cmbBtnAct[i].SelectedIndex));
                recs[i] = (byte[])acts[ai].Rec.Clone();
            }
            if (!ViperTransport.HasLeftClickBinding(ViperTransport.SixButtonIds, recs))
            {
                MessageBox.Show(L("为防止鼠标无法点击，至少需要保留一个「鼠标左键」！", "At least one button must remain mapped to Left Click."),
                    "ViperConfig 4", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // Bug ②：写入前若底部键 (0x60) 不是 DPI 类，二次强警告确认
            if (!ViperTransport.IsDpiButtonRecord(recs[5]))
            {
                var confirm = MessageBox.Show(this,
                    L("⚠ 二次确认：底部键 (0x60) 即将被写入非 DPI 功能，这「可能导致鼠标无法长按关机」（原厂固件限制）。\n\n确定要写入板载 Flash 吗？（可随时点「一键恢复底部键默认」恢复）",
                      "⚠ Final Confirmation: Bottom button (0x60) is mapped to a non-DPI function, which MAY PREVENT POWERING OFF the mouse.\n\nWrite to onboard Flash anyway?"),
                    L("底部键 (0x60) 关机风险确认", "Confirm Bottom Button (0x60) Remap"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (confirm != DialogResult.Yes) return;
            }
            if (_previewMode || _transport == null || !_snap.Connected)
            {
                SetStatus(L("预览/未连接模式：已校验 6 键合法，连接鼠标后可写入板载。", "Preview/offline: validated. Connect mouse to write."), C_WARN);
                return;
            }
            string err;
            if (_transport.SetSixButtons(recs, _zh, out err))
            {
                SetStatus(L("✓ 6 键映射已写入 Profile 1 板载 Flash（断电/换电脑生效）！", "✓ 6 buttons saved to onboard Flash!"), C_ACCENT);
                if (_previewMode) LoadPreviewData(); else ConnectSelectedDevice();
                BindButtonsToUi();
            }
            else
            {
                SetStatus("✗ " + err, C_ERR);
            }
        }

        // === 宏 UI 逻辑 ===
        sealed class VkItem
        {
            public ushort Vk; public string Name;
            public VkItem(ushort vk, string name) { Vk = vk; Name = name; }
            public override string ToString() { return Name; }
        }

        static void PopulateVkCombo(ComboBox cb)
        {
            cb.Items.Clear();
            for (int i = 0; i < 26; i++) cb.Items.Add(new VkItem((ushort)('A' + i), ((char)('A' + i)).ToString()));
            for (int i = 0; i <= 9; i++) cb.Items.Add(new VkItem((ushort)('0' + i), i.ToString()));
            cb.Items.Add(new VkItem(0x20, "Space"));
            cb.Items.Add(new VkItem(0x0D, "Enter"));
            cb.Items.Add(new VkItem(0x09, "Tab"));
            cb.Items.Add(new VkItem(0x1B, "Esc"));
            cb.Items.Add(new VkItem(0xA0, "LShift"));
            cb.Items.Add(new VkItem(0xA2, "LCtrl"));
            cb.Items.Add(new VkItem(0xA4, "LAlt"));
            for (int i = 1; i <= 12; i++) cb.Items.Add(new VkItem((ushort)(0x6F + i), "F" + i));
            cb.SelectedIndex = 0;
        }

        MacroDef CurrentMacro()
        {
            int i = (_lbMacros != null) ? _lbMacros.SelectedIndex : -1;
            return (i >= 0 && i < _macroEngine.Macros.Count) ? _macroEngine.Macros[i] : null;
        }

        void SyncMacroMasterUi()
        {
            if (_tglMacroMaster != null && _tglMacroMaster.Checked != _macroEngine.Enabled)
                _tglMacroMaster.Checked = _macroEngine.Enabled;
            if (_lblMacroMaster != null)
            {
                _lblMacroMaster.Text = _macroEngine.Enabled ? L("● 宏引擎已开启", "● Macros ON") : L("○ 宏引擎已关闭", "○ Macros OFF");
                _lblMacroMaster.ForeColor = _macroEngine.Enabled ? C_ACCENT : C_MUTED;
            }
        }

        void RefreshMacroList(int selectIdx)
        {
            if (_lbMacros == null) return;
            _suppressMacroUi = true;
            try
            {
                _lbMacros.Items.Clear();
                for (int i = 0; i < _macroEngine.Macros.Count; i++)
                {
                    var m = _macroEngine.Macros[i];
                    string tag = (m.TriggerButton == 0) ? "" : (" [" + MacroStep.MouseBtnName(m.TriggerButton, _zh) + "]");
                    _lbMacros.Items.Add(m.Name + tag);
                }
                if (selectIdx >= 0 && selectIdx < _lbMacros.Items.Count) _lbMacros.SelectedIndex = selectIdx;
            }
            finally { _suppressMacroUi = false; }
            BindSelectedMacroToUi();
        }

        void BindSelectedMacroToUi()
        {
            var m = CurrentMacro();
            _suppressMacroUi = true;
            try
            {
                bool has = (m != null);
                _txtMacroName.Enabled = _cmbMacroTrig.Enabled = _cmbMacroMode.Enabled = _numMacroRepeat.Enabled = _chkMacroSuppress.Enabled = has;
                if (has)
                {
                    _txtMacroName.Text = m.Name;
                    _cmbMacroTrig.SelectedIndex = (m.TriggerButton == 3) ? 1 : (m.TriggerButton == 4 ? 2 : (m.TriggerButton == 5 ? 3 : 0));
                    _cmbMacroMode.SelectedIndex = Math.Max(0, Math.Min(2, m.PlayMode));
                    _numMacroRepeat.Value = Math.Max(1, Math.Min(999, m.RepeatCount));
                    _numMacroRepeat.Enabled = (m.PlayMode == 0);
                    _chkMacroSuppress.Checked = m.SuppressOriginal;
                }
            }
            finally { _suppressMacroUi = false; }
            RefreshStepsList(-1);
        }

        void ApplyMacroMetaFromUi()
        {
            if (_suppressMacroUi) return;
            var m = CurrentMacro();
            if (m == null) return;
            m.Name = _txtMacroName.Text;
            int ti = _cmbMacroTrig.SelectedIndex;
            m.TriggerButton = (byte)(ti == 1 ? 3 : (ti == 2 ? 4 : (ti == 3 ? 5 : 0)));
            m.PlayMode = Math.Max(0, _cmbMacroMode.SelectedIndex);
            m.RepeatCount = (int)_numMacroRepeat.Value;
            _numMacroRepeat.Enabled = (m.PlayMode == 0);
            m.SuppressOriginal = _chkMacroSuppress.Checked;
            int curIdx = _lbMacros.SelectedIndex;
            if (curIdx >= 0)
            {
                _suppressMacroUi = true;
                string tag = (m.TriggerButton == 0) ? "" : (" [" + MacroStep.MouseBtnName(m.TriggerButton, _zh) + "]");
                _lbMacros.Items[curIdx] = m.Name + tag;
                _suppressMacroUi = false;
            }
        }

        void RefreshStepsList(int selectIdx)
        {
            if (_lbSteps == null) return;
            _lbSteps.Items.Clear();
            var m = CurrentMacro();
            if (m == null) return;
            for (int i = 0; i < m.Steps.Count; i++)
                _lbSteps.Items.Add(string.Format("{0:D2}. {1}", i + 1, m.Steps[i].Format(_zh)));
            if (selectIdx >= 0 && selectIdx < _lbSteps.Items.Count) _lbSteps.SelectedIndex = selectIdx;
        }

        MacroDef EnsureMacroSelected()
        {
            var m = CurrentMacro();
            if (m != null) return m;
            m = new MacroDef { Name = L("宏 1", "Macro 1") };
            _macroEngine.Macros.Add(m);
            RefreshMacroList(0);
            return m;
        }

        void AddKeyStep()
        {
            var m = EnsureMacroSelected();
            var vk = _cmbAddKey.SelectedItem as VkItem;
            if (vk == null) return;
            int jit = (_chkMacroAdv.Checked) ? (int)_numAdvJitter.Value : 0;
            m.Steps.Add(new MacroStep { Kind = MacroStepKind.KeyTap, VkCode = vk.Vk, DelayMs = 30, JitterMs = jit });
            RefreshStepsList(m.Steps.Count - 1);
        }

        void AddDelayStep()
        {
            var m = EnsureMacroSelected();
            int jit = (_chkMacroAdv.Checked) ? (int)_numAdvJitter.Value : 0;
            m.Steps.Add(new MacroStep { Kind = MacroStepKind.Delay, DelayMs = (int)_numAddDelay.Value, JitterMs = jit });
            RefreshStepsList(m.Steps.Count - 1);
        }

        void AddAdvancedStep()
        {
            var m = EnsureMacroSelected();
            var vk = _cmbAddKey.SelectedItem as VkItem;
            ushort code = vk != null ? vk.Vk : (ushort)0x41;
            int jit = (int)_numAdvJitter.Value;
            int k = _cmbAdvKind.SelectedIndex;
            if (k == 0) m.Steps.Add(new MacroStep { Kind = MacroStepKind.KeyTap, VkCode = code, DelayMs = 30, JitterMs = jit });
            else if (k == 1) m.Steps.Add(new MacroStep { Kind = MacroStepKind.KeyDown, VkCode = code });
            else if (k == 2) m.Steps.Add(new MacroStep { Kind = MacroStepKind.KeyUp, VkCode = code });
            else if (k == 3) m.Steps.Add(new MacroStep { Kind = MacroStepKind.MouseClick, MouseButton = 1, DelayMs = 30, JitterMs = jit });
            else if (k == 4) m.Steps.Add(new MacroStep { Kind = MacroStepKind.MouseClick, MouseButton = 2, DelayMs = 30, JitterMs = jit });
            RefreshStepsList(m.Steps.Count - 1);
        }

        void MoveStep(int delta)
        {
            var m = CurrentMacro();
            int i = _lbSteps.SelectedIndex;
            if (m == null || i < 0 || i + delta < 0 || i + delta >= m.Steps.Count) return;
            var tmp = m.Steps[i];
            m.Steps.RemoveAt(i);
            m.Steps.Insert(i + delta, tmp);
            RefreshStepsList(i + delta);
        }

        void DeleteStep()
        {
            var m = CurrentMacro();
            int i = _lbSteps.SelectedIndex;
            if (m == null || i < 0) return;
            m.Steps.RemoveAt(i);
            RefreshStepsList(Math.Min(i, m.Steps.Count - 1));
        }

        void ScaleAllDelays(double factor)
        {
            var m = CurrentMacro();
            if (m == null) return;
            for (int i = 0; i < m.Steps.Count; i++)
                if (m.Steps[i].Kind == MacroStepKind.Delay || m.Steps[i].Kind == MacroStepKind.KeyTap || m.Steps[i].Kind == MacroStepKind.MouseClick)
                    m.Steps[i].DelayMs = Math.Max(5, (int)Math.Round(m.Steps[i].DelayMs * factor));
            RefreshStepsList(_lbSteps.SelectedIndex);
        }

        void ToggleMacroRecording()
        {
            if (_macroEngine.Recording)
            {
                _macroEngine.StopRecording();
            }
            else
            {
                EnsureMacroSelected();
                _btnMacroRec.Text = L("■ 停止录制", "■ Stop");
                _macroEngine.StartRecording(_chkMacroRealDelay.Checked, (int)_numAddDelay.Value);
            }
        }

        void OnMacroRecordingDone(List<MacroStep> steps)
        {
            _btnMacroRec.Text = L("● 开始录制", "● Record");
            var m = CurrentMacro();
            if (m != null && steps != null && steps.Count > 0)
            {
                for (int i = 0; i < steps.Count; i++) m.Steps.Add(steps[i]);
                RefreshStepsList(m.Steps.Count - 1);
            }
        }

        void ImportMacros(bool synapseFirst)
        {
            string filter = synapseFirst
                ? "Razer Synapse Macro (*.xml)|*.xml|ViperConfig4 Macro (*.v4m)|*.v4m|All (*.*)|*.*"
                : "Macro Files (*.v4m;*.xml)|*.v4m;*.xml|Razer Synapse Macro (*.xml)|*.xml|ViperConfig4 Macro (*.v4m)|*.v4m|All (*.*)|*.*";
            using (var ofd = new OpenFileDialog
            {
                Title = synapseFirst
                    ? L("选择雷云 3 / 雷云 4 导出的宏文件 (.xml，可多选)", "Select Razer Synapse 3/4 Macro XML (multi-select)")
                    : L("导入宏文件 (.v4m / 雷云 .xml，可多选)", "Import Macro Files (.v4m / Synapse .xml)"),
                Filter = filter,
                Multiselect = true
            })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                try
                {
                    int totalMacros = 0;
                    int totalSkippedMoves = 0;
                    foreach (string path in ofd.FileNames)
                    {
                        string content = File.ReadAllText(path, Encoding.UTF8);
                        string baseName = Path.GetFileNameWithoutExtension(path);
                        int skipped;
                        var loaded = MacroEngine.ParseAuto(content, baseName, out skipped);
                        totalSkippedMoves += skipped;
                        if (loaded.Count > 0)
                        {
                            _macroEngine.Macros.AddRange(loaded);
                            totalMacros += loaded.Count;
                        }
                    }
                    if (totalMacros == 0)
                    {
                        SetStatus(L("⚠ 未在所选文件中识别到有效宏步骤（请确认是从雷云「宏」页面导出的 .xml 文件）", "⚠ No valid macro steps found in selected file(s)."), C_WARN);
                        return;
                    }
                    _macroEngine.SaveToDefault();
                    RefreshMacroList(_macroEngine.Macros.Count - 1);
                    string extra = totalSkippedMoves > 0
                        ? string.Format(L("（已自动跳过 {0} 条坐标移动事件）", " ({0} mouse-move events skipped)"), totalSkippedMoves)
                        : "";
                    SetStatus(string.Format(L("✓ 已导入 {0} 个宏并自动保存{1}，可在右侧绑定触发键", "✓ Imported & saved {0} macro(s){1}"), totalMacros, extra), C_ACCENT);
                }
                catch (Exception ex) { SetStatus("✗ " + ex.Message, C_ERR); }
            }
        }

        void ExportMacros()
        {
            using (var sfd = new SaveFileDialog { Filter = "ViperConfig4 Macro (*.v4m)|*.v4m", FileName = "macros.v4m" })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(sfd.FileName, MacroEngine.Serialize(_macroEngine.Macros), Encoding.UTF8);
                    SetStatus(L("✓ 已导出宏文件", "✓ Macros exported"), C_ACCENT);
                }
                catch (Exception ex) { SetStatus("✗ " + ex.Message, C_ERR); }
            }
        }

        // ====================================================================
        // 鼠标灵敏度配对入口卡片（点击打开雷云风格独立可视化向导弹窗）
        // ====================================================================
        void BuildSensitivityMatcherCard(Panel p, int topY)
        {
            var c = new CardPanel
            {
                Location = new Point(0, topY), Size = new Size(CARD_W, 128),
                CardTitle = L("🎯 鼠标灵敏度配对（Sensitivity Matcher）", "🎯 Sensitivity Matcher"),
                CardSubtitle = L("把毒蝰 V4 Pro 的实际移动手感，一键调成和你的旧鼠标一模一样",
                                 "Match your Viper V4 Pro's real-world feel to your old mouse in seconds")
            };
            _cardMatcher = c;
            var lblHint = new Label
            {
                Text = L("两只鼠标并排一起滑一下（也支持单手先后滑），自动对比快慢并算出最接近的 DPI。\n全程可视化双轨引导，无需懂任何参数，算完一键应用！",
                         "Slide both mice together (or one by one) to compare speed visually and auto-calculate your matched DPI.\nNo technical jargon — just slide and click Apply!"),
                Location = new Point(16, 54), Size = new Size(CARD_W - 240, 50),
                ForeColor = C_MUTED, Font = new Font("Microsoft YaHei UI", 8.8f)
            };
            var btnOpen = MakeMiniBtn(L("▶ 启动灵敏度配对", "▶ Launch Matcher"), new Point(CARD_W - 204, 56), 186);
            btnOpen.Height = 46;
            btnOpen.BackColor = C_ACCENTD;
            btnOpen.ForeColor = C_ACCENT;
            btnOpen.FlatAppearance.BorderColor = C_ACCENT;
            btnOpen.FlatAppearance.BorderSize = 2;
            btnOpen.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold);
            btnOpen.Click += (s, e) => OpenSensitivityMatcherWizard();
            _lblMatcherHint = lblHint;
            _btnOpenMatcher = btnOpen;
            c.Controls.AddRange(new Control[] { lblHint, btnOpen });
            p.Controls.Add(c);
        }

        void OpenSensitivityMatcherWizard()
        {
            bool wasRaw = (_chkRawMeasure != null && _chkRawMeasure.Checked);
            if (wasRaw) ToggleRawInput(false);
            try
            {
                int curDpi = GetCurrentV4Dpi();
                using (var dlg = new SensitivityMatcherDialog(curDpi, _zh, Icon))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ShouldApply)
                    {
                        ApplyTargetDpiValue(dlg.AppliedDpi);
                    }
                }
            }
            finally
            {
                if (wasRaw) ToggleRawInput(true);
            }
        }

        void ApplyTargetDpiValue(int target)
        {
            if (_previewMode || _transport == null || !_snap.Connected || _snap.Stages.Count == 0)
            {
                SetStatus(string.Format(L("预览/未连接：建议匹配 DPI = {0}。", "Preview/offline: Matched DPI = {0}."), target), C_CYAN);
                return;
            }
            int idx = Math.Max(0, Math.Min(_snap.Stages.Count - 1, _snap.ActiveStage - 1));
            var stages = new List<DpiStage>();
            for (int i = 0; i < _snap.Stages.Count; i++)
                stages.Add(new DpiStage { X = (i == idx ? target : _snap.Stages[i].X), Y = (i == idx ? target : _snap.Stages[i].Y) });
            if (_transport.SetDpiStages(stages, _snap.ActiveStage))
            {
                SetStatus(string.Format(L("✓ 已将毒蝰 V4 Pro 当前档位调整为 {0} DPI！", "✓ Updated active DPI stage to {0}!"), target), C_ACCENT);
                ConnectSelectedDevice();
            }
            else
            {
                SetStatus(L("✗ 写入 DPI 失败，请检查鼠标连接。", "✗ Failed writing DPI."), C_ERR);
            }
        }

        void ProcessSensMatcherPacket(IntPtr lParam, uint hdrSize) { }

        void UpdateMatcherUi() { }

        int GetCurrentV4Dpi()
        {
            if (_snap != null && _snap.Stages != null && _snap.Stages.Count > 0)
            {
                int idx = Math.Max(0, Math.Min(_snap.Stages.Count - 1, _snap.ActiveStage - 1));
                return Math.Max(100, _snap.Stages[idx].X);
            }
            return 800;
        }
    }
}
