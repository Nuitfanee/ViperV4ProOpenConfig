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
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        static readonly Color C_CYAN = Ui.Ink;
        Button _btnBugReport;

        // === 6 键板载定义控件 ===
        ComboBox[] _cmbBtnCat = new ComboBox[6];
        ComboBox[] _cmbBtnAct = new ComboBox[6];
        bool _suppressBtnUi;

        // === 软件宏引擎与控件 ===
        readonly MacroEngine _macroEngine = new MacroEngine();
        UiCheck _tglMacroMaster;
        Panel _macroEditor, _emptyMacros, _macroLibrary;
        UiButton _duplicateMacro, _deleteMacro;
        Label _lblMacroMaster;
        CheckBox _chkMacroAdv;
        CheckBox _chkMacroRealDelay;
        UiButton _btnMacroRec;
        ListBox _lbMacros;
        ListBox _lbSteps;
        TextBox _txtMacroName;
        ComboBox _cmbMacroTrig;
        ComboBox _cmbMacroMode;
        UiNumber _numMacroRepeat;
        CheckBox _chkMacroSuppress;
        Panel _pnlMacroAdv;
        ComboBox _cmbAdvKind;
        UiNumber _numAdvJitter;
        ComboBox _cmbAddKey;
        UiNumber _numAddDelay;
        bool _suppressMacroUi;
        NotifyIcon _trayIcon;
        bool _trayBalloonShown;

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

        void InitKeysAndMacrosLifecycle()
        {
            ErrorReporter.SetContextProvider(() =>
            {
                if (_snap == null) return "Device      : <null>";
                return string.Format("Connected   : {0}\nPID         : 0x{1:X4}\nFirmware    : {2}\nLivehook    : {3}\nPollingHz   : {4}\nLanguage    : {5}\nTabIndex    : {6}\nMacrosON    : {7} (count={8})",
                    _snap.Connected, _snap.Pid, _snap.FirmwareVersion ?? "-", _snap.HookActive, _snap.PollingRateHz, _zh ? "zh" : "en", _currentTab, _macroEngine.Enabled, _macroEngine.Macros.Count);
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
                _trayIcon = new NotifyIcon { Visible = false, Text = Program.ProductName };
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
                            _trayIcon.ShowBalloonTip(2000, Program.ProductName, L("软件宏已在系统托盘后台运行，双击图标恢复窗口。", "Macros running in tray. Double-click to restore."), ToolTipIcon.Info);
                        }
                    }
                };
            }
            FormClosing += (s, e) =>
            {
                SetSampling(false);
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

        readonly UiButton[] _pins = new UiButton[8];
        int _selectedKey;
        bool _hyper;
        Label _keyLabel;
        Panel _diagram;

        string ReadBinding(int index)
        {
            if (!_hyper && index < 6) return _cmbBtnAct[index].Text;
            if (!_snap.ButtonsValid) return L("未读取", "Unavailable");
            int slot = Array.IndexOf(_snap.ButtonIds, ViperTransport.ValidButtonIds[index]);
            if (slot < 0) return "-";
            var rec = _snap.ButtonRecords[_hyper ? 1 : 0, slot];
            if (rec == null || rec.Length < 4) return "-";
            for (int i = 0; i < 5; i++)
                foreach (var a in GetCategoryActions(i))
                    if (a.Rec[0] == rec[0] && a.Rec[2] == rec[2] && a.Rec[3] == rec[3]) return a.Label(_zh);
            return BitConverter.ToString(rec);
        }

        void SelectBinding(int key)
        {
            _selectedKey = key;
            var names = _zh ? new[] { "左键", "右键", "中键", "侧键 4", "侧键 5", "底部 DPI", "向上滚动", "向下滚动" }
                : new[] { "Left button", "Right button", "Middle button", "Button 4", "Button 5", "DPI button", "Scroll up", "Scroll down" };
            for (int i = 0; i < 8; i++)
            {
                _pins[i].Selected = i == key;
                _pins[i].Text = ReadBinding(i);
                _pins[i].Glyph = i >= 6 && !_hyper ? "lock-keyhole" : null;
                _pins[i].Invalidate();
                Tip(_pins[i], names[i] + " · " + _pins[i].Text);
                if (i < 6) _cmbBtnCat[i].Visible = _cmbBtnAct[i].Visible = !_hyper && i == key;
            }
            bool locked = key >= 6 || _hyper;
            _keyLabel.Width = locked ? 489 : 138;
            _keyLabel.Text = locked ? names[key] + "   /   " + ReadBinding(key) + L("  ·  只读", "  ·  Read only") : names[key];
            _diagram.Invalidate();
        }

        void BuildPageKeysAndMacros(Panel p, Panel macros)
        {
            var map = _diagram = new BufferedPanel { Bounds = new Rectangle(0, 0, CARD_W, 346) };
            p.Controls.Add(map);
            int[] order = { 0, 2, 4, 3, 1, 6, 7, 5 };
            var anchors = new[] { new Point(401,58), new Point(477,58), new Point(440,88), new Point(365,199),
                new Point(365,146), new Point(502,232), new Point(449,73), new Point(449,103) };
            int hover = -1;
            map.Paint += (s,e) => {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawImage(Ui.MouseImage, new Rectangle(363,17,155,308), 0, 0, 155, 308, GraphicsUnit.Pixel);
                for (int j = 0; j < 8; j++)
                {
                    int i = order[j];
                    bool left = j < 4;
                    int y = 37 + (j%4)*75;
                    Point a = anchors[i], b = new Point(left ? 235 : 645, y);
                    Color color = hover == i || _selectedKey == i ? Ui.Green : Ui.Gray(113);
                    using (var pen = new Pen(color, hover == i || _selectedKey == i ? 1.6f : 1f))
                        g.DrawLines(pen, new[] { a, new Point(left ? 302 : 578, y), b });
                    using (var brush = new SolidBrush(color))
                    {
                        g.FillEllipse(brush, a.X-3, a.Y-3, 6, 6);
                        g.FillEllipse(brush, b.X-3, b.Y-3, 6, 6);
                    }
                }
            };
            Func<Point,int> hit = pt => {
                for (int i = 0; i < anchors.Length; i++)
                    if (Math.Abs(anchors[i].X-pt.X) < 13 && Math.Abs(anchors[i].Y-pt.Y) < 13) return i;
                if (pt.X > 368 && pt.X < 513 && pt.Y > 23 && pt.Y < 159) return pt.X < 440 ? 0 : 1;
                return -1;
            };
            Action<int> highlight = id => {
                if (hover == id) return;
                hover = id;
                map.Cursor = id < 0 ? Cursors.Default : Cursors.Hand;
                map.Invalidate();
            };
            map.MouseMove += (s,e) => highlight(hit(e.Location));
            map.MouseLeave += (s,e) => highlight(-1);
            map.MouseClick += (s,e) => { int id = hit(e.Location); if (id >= 0) SelectBinding(id); };
            for (int j = 0; j < 8; j++)
            {
                int i = order[j];
                var b = ActionButton(map, "", null, j < 4 ? 0 : 661, 16 + (j%4)*75, 219, () => SelectBinding(i));
                b.Height = 42;
                b.Font = Ui.Font(16);
                b.TextAlign = j < 4 ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                b.MouseEnter += (s,e) => highlight(i);
                b.MouseLeave += (s,e) => highlight(-1);
                _pins[i] = b;
            }
            var layers = new Panel { Bounds = new Rectangle(316, 354, 248, 48) };
            layers.Paint += (s,e) => Ui.Box(e.Graphics, layers.ClientRectangle, 24, Ui.Canvas, Ui.Gray(92));
            p.Controls.Add(layers);
            var standard = MakeMiniBtn(L("标准", "Standard"), new Point(5, 5), 103);
            var hyper = MakeMiniBtn("Hypershift", new Point(111, 5), 132);
            standard.Segment = hyper.Segment = true;
            standard.Height = hyper.Height = 38;
            standard.Font = hyper.Font = Ui.Font(16);
            hyper.Glyph = "lock-keyhole";
            standard.Selected = !_hyper;
            hyper.Selected = _hyper;
            layers.Controls.AddRange(new Control[] { standard, hyper });
            var editor = Surface(p, 0, 446, CARD_W, 98, null);
            _keyLabel = Caption(editor, "", 16, 32, 138, 32, 14, true);
            _keyLabel.ForeColor = Ui.Green;
            var groups = new[] { L("鼠标", "Mouse"), "DPI", L("键盘", "Keyboard"), L("媒体", "Media"), L("特殊", "Special") };
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                var cat = Combo(editor, 158, 33, 139, groups);
                var act = Combo(editor, 308, 33, 195);
                _cmbBtnCat[i] = cat; _cmbBtnAct[i] = act;
                cat.SelectedIndexChanged += (s,e) => { if (!_suppressBtnUi) PopulateActionCombo(idx, cat.SelectedIndex, null); };
                act.SelectedIndexChanged += (s,e) => { if (!_loadingUi && !_suppressBtnUi && act.SelectedIndex >= 0) SelectBinding(idx); };
            }
            ActionButton(editor, "", "refresh-cw", 516, 33, 36, ConnectSelectedDevice, L("重新读取", "Read device"));
            var reset = ActionButton(editor, L("恢复默认", "Defaults"), "rotate-ccw", 563, 33, 115, ResetSixButtonsToDefaultUi);
            var save = ActionButton(editor, L("写入板载", "Save to Flash"), "save", 690, 30, 170, SaveSixButtonsToMouse,
                L("写入配置 1，至少保留一个左键", "Profile 1 must retain at least one left click."), true);
            save.Height = 38;
            Action<bool> layer = shift => {
                hyper.Selected = _hyper = shift;
                standard.Selected = save.Enabled = reset.Enabled = !shift;
                SelectBinding(_selectedKey);
            };
            standard.Click += (s,e) => layer(false);
            hyper.Click += (s,e) => layer(true);
            BindButtonsToUi();
            layer(_hyper);
            BuildMacros(macros);
        }

        static ListBox List(Control parent, int x, int y, int w, int h)
        {
            var list = new ListBox { Bounds = new Rectangle(x,y,w,h), BorderStyle = BorderStyle.None,
                BackColor = Ui.Panel, ForeColor = Ui.Ink, Font = Ui.Font(13), IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 34 };
            list.DrawItem += (s,e) => {
                if (e.Index < 0) return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using (var br = new SolidBrush(selected ? Ui.Tint : Ui.Panel)) e.Graphics.FillRectangle(br, e.Bounds);
                TextRenderer.DrawText(e.Graphics, list.Items[e.Index].ToString(), list.Font,
                    Rectangle.Inflate(e.Bounds, -10, 0), selected ? Ui.Green : Ui.Ink, Ui.TextFlags);
            };
            parent.Controls.Add(list);
            return list;
        }

        void BuildMacros(Panel p)
        {
            _tglMacroMaster = Switch(p, "", 0, 2, 42, _macroEngine.Enabled);
            _tglMacroMaster.AccessibleName = L("宏引擎", "Macro engine");
            _tglMacroMaster.CheckedChanged += (s,e) => { _macroEngine.SetEnabled(_tglMacroMaster.Checked); SyncMacroMasterUi(); };
            _lblMacroMaster = Caption(p, "", 50, 0, 340, 32, 14, true);
            ActionButton(p, L("导入雷云宏", "Import Synapse"), "file-text", 402, 0, 182, () => ImportMacros(true),
                L("雷云 3 / 4 宏文件 (.xml)", "Synapse 3 / 4 macros (.xml)"));
            ActionButton(p, "", "folder-open", 598, 0, 34, () => ImportMacros(false), L("导入宏 (.v4m / .xml)", "Import macros (.v4m / .xml)"));
            ActionButton(p, "", "download", 641, 0, 34, ExportMacros, L("导出宏", "Export macros"));
            ActionButton(p, L("保存宏", "Save macros"), "save", 714, 0, 166, () => {
                _macroEngine.SaveToDefault();
                SetStatus(L("已保存宏配置", "Macros saved"), C_ACCENT);
            }, null, true);
            Rule(p, 0, 54, CARD_W);
            Action create = () => {
                _macroEngine.Macros.Add(new MacroDef { Name = L("宏 ", "Macro ") + (_macroEngine.Macros.Count + 1) });
                RefreshMacroList(_macroEngine.Macros.Count - 1);
                _txtMacroName.Focus();
                _txtMacroName.SelectAll();
            };
            _macroLibrary = new Panel { Bounds = new Rectangle(0, 76, 206, 435) };
            p.Controls.Add(_macroLibrary);
            ActionButton(_macroLibrary, L("新建", "New"), "plus", 0, 0, 108, create);
            _duplicateMacro = ActionButton(_macroLibrary, "", "copy", 130, 0, 34, () => {
                var cur = CurrentMacro(); if (cur == null) return;
                var cp = cur.Clone(); cp.Name += " (2)"; cp.TriggerButton = 0;
                _macroEngine.Macros.Add(cp);
                RefreshMacroList(_macroEngine.Macros.Count - 1);
            }, L("复制宏", "Duplicate macro"));
            _deleteMacro = ActionButton(_macroLibrary, "", "trash-2", 171, 0, 34, () => {
                int i = _lbMacros.SelectedIndex; if (i < 0) return;
                _macroEngine.Macros.RemoveAt(i);
                RefreshMacroList(Math.Min(i, _macroEngine.Macros.Count - 1));
            }, L("删除宏", "Delete macro"));
            _deleteMacro.ForeColor = Ui.Error;
            _lbMacros = List(_macroLibrary, 0, 50, 206, 385);
            _lbMacros.SelectedIndexChanged += (s,e) => { if (!_suppressMacroUi) BindSelectedMacroToUi(); };
            _emptyMacros = new Panel { Bounds = new Rectangle(116, 70, 649, 435) };
            _emptyMacros.Paint += (s,e) => Ui.Icon(e.Graphics, "keyboard", 296, 119, 56, Ui.Muted);
            Caption(_emptyMacros, L("暂无宏", "No macros"), 100, 186, 450, 30, 16, true).TextAlign = ContentAlignment.MiddleCenter;
            ActionButton(_emptyMacros, L("新建宏", "Create macro"), "plus", 244, 239, 162, create, null, true).Height = 38;
            var ed = _macroEditor = new Panel { Bounds = new Rectangle(234, 70, 646, 466) };
            p.Controls.AddRange(new Control[] { ed, _emptyMacros });
            Caption(ed, L("名称", "Name"), 0, 0, 143, 24, 13, false, true);
            Caption(ed, L("触发键", "Trigger"), 195, 0, 132, 24, 13, false, true);
            Caption(ed, L("模式", "Playback"), 360, 0, 146, 24, 13, false, true);
            Caption(ed, L("次数", "Count"), 533, 0, 108, 24, 13, false, true);
            _txtMacroName = Field(ed, 0, 31, 182);
            _cmbMacroTrig = Combo(ed, 195, 31, 152, L("不绑定", "None"), L("中键", "Middle"), L("侧键后退", "Back"), L("侧键前进", "Forward"));
            _cmbMacroMode = Combo(ed, 360, 31, 160, L("定次", "Repeat"), L("按住循环", "While held"), L("切换", "Toggle"));
            _numMacroRepeat = Number(ed, 533, 31, 113, 1, 999, 1);
            _chkMacroSuppress = Switch(ed, L("屏蔽原键", "Block original"), 0, 84, 167);
            _chkMacroRealDelay = Switch(ed, L("真实间隔", "Real timing"), 195, 84, 159, true);
            _txtMacroName.TextChanged += (s,e) => ApplyMacroMetaFromUi();
            _cmbMacroTrig.SelectedIndexChanged += (s,e) => ApplyMacroMetaFromUi();
            _cmbMacroMode.SelectedIndexChanged += (s,e) => ApplyMacroMetaFromUi();
            _numMacroRepeat.ValueChanged += (s,e) => ApplyMacroMetaFromUi();
            _chkMacroSuppress.CheckedChanged += (s,e) => ApplyMacroMetaFromUi();
            _btnMacroRec = ActionButton(ed, "", null, 414, 82, 116, ToggleMacroRecording);
            _btnMacroRec.Quiet = false;
            RecordingButton(_macroEngine.Recording);
            ActionButton(ed, L("测试", "Test"), "play", 542, 82, 104, () => {
                var cur = CurrentMacro(); if (cur != null) _macroEngine.TestPlay(cur);
            });
            _lbSteps = List(ed, 0, 132, 598, 169);
            ActionButton(ed, "", "arrow-up", 610, 132, 36, () => MoveStep(-1), L("上移", "Move up"));
            ActionButton(ed, "", "arrow-down", 610, 172, 36, () => MoveStep(1), L("下移", "Move down"));
            ActionButton(ed, "", "trash-2", 610, 212, 36, DeleteStep, L("删除步骤", "Delete step"));
            ActionButton(ed, "", "list-x", 610, 252, 36, () => {
                var cur = CurrentMacro(); if (cur != null) { cur.Steps.Clear(); RefreshStepsList(-1); }
            }, L("清空步骤", "Clear all steps")).ForeColor = Ui.Error;
            _cmbAddKey = Combo(ed, 0, 319, 103);
            PopulateVkCombo(_cmbAddKey);
            ActionButton(ed, L("按键", "Key"), "plus", 110, 319, 92, AddKeyStep);
            _numAddDelay = Number(ed, 224, 319, 108, 1, 30000, 50);
            ActionButton(ed, L("延迟 (ms)", "Delay (ms)"), "plus", 339, 319, 134, AddDelayStep);
            _chkMacroAdv = Switch(ed, L("高级", "Advanced"), 508, 321, 138);
            var adv = _pnlMacroAdv = new Panel { Bounds = new Rectangle(0, 371, 646, 88), Visible = false };
            ed.Controls.Add(adv);
            _chkMacroAdv.CheckedChanged += (s,e) => adv.Visible = _chkMacroAdv.Checked;
            _cmbAdvKind = Combo(adv, 0, 5, 146, L("单击", "Key tap"), L("按下", "Key down"), L("松开", "Key up"),
                L("鼠标左键", "Mouse left"), L("鼠标右键", "Mouse right"));
            Caption(adv, L("抖动 ±ms", "Jitter ±ms"), 162, 5, 88, 32, 13, false, true);
            _numAdvJitter = Number(adv, 246, 5, 98, 0, 500, 0);
            ActionButton(adv, "×0.8", null, 360, 5, 62, () => ScaleAllDelays(0.8), L("缩短全部延迟", "Shorten all delays"));
            ActionButton(adv, "×1.2", null, 428, 5, 62, () => ScaleAllDelays(1.2), L("延长全部延迟", "Extend all delays"));
            ActionButton(adv, L("添加事件", "Add event"), "plus", 508, 5, 138, AddAdvancedStep);
            SyncMacroMasterUi();
            RefreshMacroList(_macroEngine.Macros.Count > 0 ? 0 : -1);
        }

        void RecordingButton(bool active)
        {
            _btnMacroRec.Glyph = active ? "square" : "circle";
            _btnMacroRec.ForeColor = active ? Ui.Error : Ui.Ink;
            _btnMacroRec.Text = active ? L("停止", "Stop") : L("录制", "Record");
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
                }
            }
            finally { _suppressBtnUi = false; }
            SelectBinding(_selectedKey);
        }

        void ResetSixButtonsToDefaultUi()
        {
            _suppressBtnUi = true;
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    byte[] rec = ViperTransport.GetDefaultButtonRecord(ViperTransport.SixButtonIds[i]);
                    int cat = (rec[0] == 0x06) ? 1 : 0;
                    _cmbBtnCat[i].SelectedIndex = cat;
                    PopulateActionCombo(i, cat, rec);
                }
            }
            finally { _suppressBtnUi = false; }
            SelectBinding(_selectedKey);
            SetStatus(L("默认映射 · 尚未写入", "Defaults loaded · Not saved"), C_CYAN);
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
                    Program.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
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
                ConnectSelectedDevice();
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
                _lblMacroMaster.Text = _macroEngine.Enabled ? L("宏引擎 · Pause 紧急停止", "Macros on · Pause to stop") : L("宏引擎", "Macro engine");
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
                _macroEditor.Visible = _duplicateMacro.Enabled = _deleteMacro.Enabled = has;
                _macroLibrary.Visible = _lbMacros.Items.Count > 0;
                _emptyMacros.Visible = !has;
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
                RecordingButton(true);
                _macroEngine.StartRecording(_chkMacroRealDelay.Checked, (int)_numAddDelay.Value);
            }
        }

        void OnMacroRecordingDone(List<MacroStep> steps)
        {
            RecordingButton(false);
            var m = CurrentMacro();
            if (m != null && steps != null && steps.Count > 0)
            {
                for (int i = 0; i < steps.Count; i++) m.Steps.Add(steps[i]);
                RefreshStepsList(m.Steps.Count - 1);
            }
        }

        void ImportMacros(bool synapseFirst)
        {
            using (var ofd = new OpenFileDialog {
                Title = synapseFirst ? L("导入雷云 3 / 4 宏", "Import Synapse 3 / 4 macros") : L("导入宏", "Import macros"),
                Filter = L("宏文件", "Macro files") + " (*.v4m;*.xml)|*.v4m;*.xml|Razer Synapse (*.xml)|*.xml|" +
                    Program.ProductName + " (*.v4m)|*.v4m|" + L("所有文件", "All files") + " (*.*)|*.*",
                FilterIndex = synapseFirst ? 2 : 1, Multiselect = true
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var loaded = new List<MacroDef>();
                    int skipped = 0;
                    foreach (var path in ofd.FileNames)
                    {
                        int moves;
                        loaded.AddRange(MacroEngine.ParseAuto(File.ReadAllText(path, Encoding.UTF8),
                            Path.GetFileNameWithoutExtension(path), out moves));
                        skipped += moves;
                    }
                    if (loaded.Count == 0)
                    {
                        SetStatus(L("未找到有效的宏步骤", "No valid macro steps found."), C_WARN);
                        return;
                    }
                    _macroEngine.Macros.AddRange(loaded);
                    _macroEngine.SaveToDefault();
                    RefreshMacroList(_macroEngine.Macros.Count - 1);
                    var message = string.Format(L("已导入 {0} 个宏", "Imported {0} macro(s)"), loaded.Count);
                    if (skipped > 0) message += string.Format(L("，跳过 {0} 条鼠标移动事件", "; skipped {0} mouse movements"), skipped);
                    SetStatus(message, C_ACCENT);
                }
                catch (Exception ex) { SetStatus("✗ " + ex.Message, C_ERR); }
            }
        }

        void ExportMacros()
        {
            using (var sfd = new SaveFileDialog { Filter = Program.ProductName + " Macro (*.v4m)|*.v4m", FileName = "macros.v4m" })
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
        void OpenSensitivityMatcherWizard()
        {
            int curDpi = GetCurrentV4Dpi();
            using (var dlg = new SensitivityMatcherDialog(curDpi, _zh, Icon))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ShouldApply)
                    ApplyTargetDpiValue(dlg.AppliedDpi);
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
