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
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace ViperConfig4
{
    public partial class MainForm
    {
        // 方案 C（Aero Telemetry）统一内容宽度与双栏基准
        const int CARD_W = 1040;
        const int LEFT_COL_W = 592;
        const int RIGHT_COL_X = 608;
        const int RIGHT_COL_W = CARD_W - RIGHT_COL_X; // 432px

        // 专家模式与自由缩放响应式重排所需的容器引用
        Panel _pnlExpertFpsBlock;
        CardPanel _cardFreqHub, _cardPresetHub, _cardFrameSync, _cardDpi, _cardLod, _cardPwr, _cardWinEpp;
        CardPanel _cardFeelAdv, _cardAngle, _cardDyn, _cardRaw, _cardBtnsRo, _cardFwCur, _cardFwUpd;
        CardPanel _cardAppTheme, _cardAppBg, _cardAppAlpha, _cardAppSys;
        Panel _fsSepLine;
        Label _lblFsLeftTitle, _lblFsRightTitle;
        Label _lblUsbRateTitle, _lblSensorFpsTitle;
        Label _lblSleepTitle, _lblLowBatTitle;
        readonly Label[] _lblLedTitles = new Label[3];
        readonly Label[] _dpiLblX = new Label[5];
        readonly Label[] _dpiLblY = new Label[5];
        Label _lblLodLiftTitle, _lblLodLandTitle;

        // Page 0 & Page 6 联动的 Windows「提高指针精确度」控件
        ToggleSwitch _tglWinEppPerf, _tglWinEppSys;
        Label _lblWinEppPerf, _lblWinEppSys;
        Button _btnForceOffEppPerf, _btnForceOffEppSys;

        // Page 6「设置」独立页面控件
        ToggleSwitch _tglAutoAccent;
        readonly ThemeSwatchButton[] _themeSwatches = new ThemeSwatchButton[8];
        readonly Button[] _fitModeBtns = new Button[3];
        Label _lblAppBgPath, _lblAppDimVal, _lblAppCardVal, _lblAppBorderAlphaVal, _lblAppCtlAlphaVal, _lblAppBorderVal, _lblAppZoomVal, _lblAppOffXVal, _lblAppOffYVal, _lblAppOffYTitle;
        SmoothSlider _sldAppDim, _sldAppCard, _sldAppBorderAlpha, _sldAppCtlAlpha, _sldAppBorder, _sldAppZoom, _sldAppOffX, _sldAppOffY;

        void RelayoutAllPages(int availW, int availH)
        {
            // 严格保证所有内容宽度 <= availW，彻底杜绝水平滚动条与右侧/底部白边
            int w = Math.Max(480, availW);
            int gap = 16;
            float scale = _dpiScale > 0.5f ? _dpiScale : 1.0f;

            // --- Page 0: 按真实 DPI 需求动态切换单列全宽 / 双栏 Bento，保证右栏永不被裁切 ---
            int minLeftW = Math.Max(490, (int)Math.Ceiling(490f * scale));
            int minRightW = Math.Max(400, (int)Math.Ceiling(400f * scale));
            bool singleCol = (w < minLeftW + gap + minRightW);
            int leftW = singleCol ? w : Math.Max(minLeftW, Math.Min(w - gap - minRightW, (int)(w * 0.56)));
            int rightX = singleCol ? 0 : (leftW + gap);
            int rightW = singleCol ? w : Math.Max(minRightW, w - rightX);

            if (_cardFreqHub != null)
            {
                _cardFreqHub.Left = 0;
                _cardFreqHub.Top = 0;
                _cardFreqHub.Width = leftW;

                int freqTitleW;
                using (var fCardTitle = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold))
                    freqTitleW = MeasureTextSize(_cardFreqHub.CardTitle, fCardTitle).Width + 36;
                if (_lblFpsCompare != null)
                {
                    int cmpH = Math.Max(22, MeasureTextSize("USB 8000Hz", _lblFpsCompare.Font).Height + 4);
                    int cmpW = Math.Max(160, leftW - freqTitleW - 20);
                    _lblFpsCompare.Height = cmpH;
                    _lblFpsCompare.Top = Math.Max(8, (39 - cmpH) / 2);
                    _lblFpsCompare.Width = cmpW;
                    _lblFpsCompare.Left = leftW - cmpW - 16;
                }

                int usbLblW = (_lblUsbRateTitle != null) ? MeasureTextSize(_lblUsbRateTitle.Text, _lblUsbRateTitle.Font).Width + 6 : 84;
                int fpsLblW = (_lblSensorFpsTitle != null) ? MeasureTextSize(_lblSensorFpsTitle.Text, _lblSensorFpsTitle.Font).Width + 6 : 84;
                int rLblW = Math.Max(80, Math.Max(usbLblW, fpsLblW));
                int rBtnH = Math.Max(32, (int)Math.Round(30f * scale));
                int rLeft = 16 + rLblW + 8;
                int rGap = 5;
                int rNormW = Math.Max(42, (leftW - rLeft - 16 - rGap * 6) / 7);
                if (_lblUsbRateTitle != null)
                {
                    _lblUsbRateTitle.Width = rLblW;
                    _lblUsbRateTitle.Height = Math.Max(20, MeasureTextSize(_lblUsbRateTitle.Text, _lblUsbRateTitle.Font).Height + 2);
                    _lblUsbRateTitle.Top = 48 + Math.Max(0, (rBtnH - _lblUsbRateTitle.Height) / 2);
                }
                for (int i = 0; i < _rateBtns.Length; i++)
                {
                    if (_rateBtns[i] == null) continue;
                    _rateBtns[i].Left = rLeft + i * (rNormW + rGap);
                    _rateBtns[i].Top = 48;
                    _rateBtns[i].Size = new Size(rNormW, rBtnH);
                }

                int freqBottom = 48 + rBtnH + 14;
                if (_pnlExpertFpsBlock != null)
                {
                    _pnlExpertFpsBlock.Top = 48 + rBtnH + 8;
                    _pnlExpertFpsBlock.Width = leftW;
                    int fBtnH = Math.Max(30, (int)Math.Round(29f * scale));
                    if (_lblSensorFpsTitle != null)
                    {
                        _lblSensorFpsTitle.Width = rLblW;
                        _lblSensorFpsTitle.Height = Math.Max(20, MeasureTextSize(_lblSensorFpsTitle.Text, _lblSensorFpsTitle.Font).Height + 2);
                        _lblSensorFpsTitle.Top = 4 + Math.Max(0, (fBtnH - _lblSensorFpsTitle.Height) / 2);
                    }
                    int gapF = 6;
                    int fbW = Math.Max(78, (leftW - rLeft - 16 - gapF * 3) / 4);
                    int[] order = new int[] { 1, 2, 3, 4 };
                    for (int pos = 0; pos < order.Length; pos++)
                    {
                        var b = _fpsBtns[order[pos]];
                        if (b == null) continue;
                        b.Left = rLeft + pos * (fbW + gapF);
                        b.Top = 4;
                        b.Size = new Size(fbW, fBtnH);
                    }
                    int hintTop = 4 + fBtnH + 6;
                    int hintH = 20;
                    if (_lblFpsHint != null)
                    {
                        int hintW = Math.Max(200, leftW - 32);
                        Size hsz = TextRenderer.MeasureText(_lblFpsHint.Text, _lblFpsHint.Font,
                            new Size(hintW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                        hintH = Math.Max(18, hsz.Height + 4);
                        _lblFpsHint.Location = new Point(16, hintTop);
                        _lblFpsHint.Size = new Size(hintW, hintH);
                    }
                    _pnlExpertFpsBlock.Height = hintTop + hintH + 6;
                    if (_pnlExpertFpsBlock.Visible)
                        freqBottom = _pnlExpertFpsBlock.Bottom + 4;
                }
                _cardFreqHub.Height = freqBottom;
            }

            int leftY = (_cardFreqHub != null) ? (_cardFreqHub.Bottom + 14) : 0;

            if (_cardFrameSync != null)
            {
                _cardFrameSync.Left = 0;
                _cardFrameSync.Top = leftY;
                _cardFrameSync.Width = leftW;
                if (_lblSensorMode != null)
                {
                    int fsTitleW;
                    using (var fCardTitle = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold))
                        fsTitleW = MeasureTextSize(_cardFrameSync.CardTitle, fCardTitle).Width + 36;
                    int modeH = Math.Max(22, MeasureTextSize("Mode A", _lblSensorMode.Font).Height + 4);
                    _lblSensorMode.Height = modeH;
                    _lblSensorMode.Top = Math.Max(8, (39 - modeH) / 2);
                    _lblSensorMode.Left = fsTitleW;
                    _lblSensorMode.Width = Math.Max(120, leftW - fsTitleW - 16);
                }
                int halfW = (leftW - 44) / 2;
                int titleH = (_lblFsLeftTitle != null) ? Math.Max(22, MeasureTextSize(_lblFsLeftTitle.Text, _lblFsLeftTitle.Font).Height + 2) : 22;
                int descTop = 46 + titleH + 4;
                int descW = Math.Max(120, halfW - 4);
                int fsH = (_lblFsPersist != null)
                    ? TextRenderer.MeasureText(string.IsNullOrEmpty(_lblFsPersist.Text) ? "两行占位文本\n第二行占位文本" : _lblFsPersist.Text,
                        _lblFsPersist.Font, new Size(descW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 6
                    : 36;
                int k16H = (_lbl16kPersist != null)
                    ? TextRenderer.MeasureText(string.IsNullOrEmpty(_lbl16kPersist.Text) ? "两行占位文本\n第二行占位文本" : _lbl16kPersist.Text,
                        _lbl16kPersist.Font, new Size(descW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 6
                    : 36;
                int persistH = Math.Max((int)Math.Ceiling(36f * scale), Math.Max(fsH, k16H));
                _cardFrameSync.Height = descTop + persistH + 10;

                if (_lblFsLeftTitle != null) { _lblFsLeftTitle.Location = new Point(16, 46); _lblFsLeftTitle.Width = Math.Max(100, halfW - 52); }
                if (_tglFrameSync != null) _tglFrameSync.Location = new Point(16 + halfW - 46, 44);
                if (_lblFsPersist != null) { _lblFsPersist.Location = new Point(16, descTop); _lblFsPersist.Size = new Size(descW, persistH); }
                if (_fsSepLine != null) { _fsSepLine.Location = new Point(16 + halfW + 6, 44); _fsSepLine.Height = _cardFrameSync.Height - 54; }
                int rx = 16 + halfW + 18;
                if (_lblFsRightTitle != null) { _lblFsRightTitle.Location = new Point(rx, 46); _lblFsRightTitle.Width = Math.Max(100, halfW - 52); }
                if (_lbl16kPersist != null) { _lbl16kPersist.Location = new Point(rx, descTop); _lbl16kPersist.Size = new Size(descW, persistH); }
                if (_tglOc16k != null) _tglOc16k.Location = new Point(leftW - 60, 44);
                if (_cardFrameSync.Visible) leftY = _cardFrameSync.Bottom + 14;
            }

            if (_cardPresetHub != null)
            {
                _cardPresetHub.Left = 0;
                _cardPresetHub.Top = leftY;
                _cardPresetHub.Width = leftW;
                int pCardW = Math.Max(200, (leftW - 32 - 12) / 2);
                int pCardH = Math.Max(78, (int)Math.Ceiling(76f * scale));
                _cardPresetHub.Height = 50 + 2 * pCardH + 24;
                for (int i = 0; i < 4; i++)
                {
                    if (_presetBtns[i] == null) continue;
                    int col = i % 2, row = i / 2;
                    _presetBtns[i].Location = new Point(16 + col * (pCardW + 12), 50 + row * (pCardH + 10));
                    _presetBtns[i].Size = new Size(pCardW, pCardH);
                }
                leftY = _cardPresetHub.Bottom + 14;
            }

            int rightY = singleCol ? leftY : 0;

            if (_cardDpi != null)
            {
                _cardDpi.Left = rightX;
                _cardDpi.Top = rightY;
                _cardDpi.Width = rightW;

                int btnH = Math.Max(26, (_btnAddStage != null ? MeasureTextSize(_btnAddStage.Text, _btnAddStage.Font).Height + 10 : 26));
                int delW = (_btnDelStage != null) ? Math.Max(72, MeasureTextSize(_btnDelStage.Text, _btnDelStage.Font).Width + 18) : 72;
                int addW = (_btnAddStage != null) ? Math.Max(72, MeasureTextSize(_btnAddStage.Text, _btnAddStage.Font).Width + 18) : 72;
                int chkTop = 48;
                if (_chkSplitXY != null) _chkSplitXY.Location = new Point(16, chkTop);
                if (_chkDpiStep1 != null && _chkSplitXY != null)
                    _chkDpiStep1.Location = new Point(_chkSplitXY.Right + 12, chkTop);

                int btnTop = 45;
                int addLeft = rightW - 16 - delW - 8 - addW;
                int chkRight = (_chkDpiStep1 != null) ? _chkDpiStep1.Right : 180;
                if (addLeft < chkRight + 8)
                {
                    // 极端窄宽下把增删按钮自然排到复选框下方，杜绝互相重叠
                    btnTop = chkTop + Math.Max(22, (_chkSplitXY != null ? _chkSplitXY.Height : 20)) + 6;
                }
                if (_btnDelStage != null) { _btnDelStage.Size = new Size(delW, btnH); _btnDelStage.Location = new Point(rightW - 16 - delW, btnTop); }
                if (_btnAddStage != null) { _btnAddStage.Size = new Size(addW, btnH); _btnAddStage.Location = new Point(rightW - 16 - delW - 8 - addW, btnTop); }

                int rowsTop = Math.Max(80, Math.Max(_btnDelStage != null ? _btnDelStage.Bottom : 72, _chkSplitXY != null ? _chkSplitXY.Bottom : 72) + 8);
                int rowW = rightW - 28;
                int sampleNumH = (_dpiX[0] != null) ? _dpiX[0].Height : 24;
                int sampleRadH = (_dpiRadios[0] != null) ? _dpiRadios[0].Height : 22;
                int rowH = Math.Max(32, Math.Max(sampleNumH, sampleRadH) + 8);
                int rowStep = rowH + 4;
                int radW = (_dpiRadios[0] != null) ? (MeasureTextSize(L("档位5", "S5"), _dpiRadios[0].Font).Width + 28) : 68;
                int lblW = (_dpiLblX[0] != null) ? (MeasureTextSize("X:", _dpiLblX[0].Font).Width + 4) : 22;
                int numW = Math.Max(82, Math.Min(138, (rowW - radW - lblW * 2 - 42) / 2));
                int xLx = 10 + radW + 6;
                int xNx = xLx + lblW + 2;
                int xLy = xNx + numW + 12;
                int xNy = xLy + lblW + 2;
                if (xNy + numW > rowW - 8)
                {
                    numW = Math.Max(74, (rowW - 8 - xLx - lblW * 2 - 16) / 2);
                    xNx = xLx + lblW + 2;
                    xLy = xNx + numW + 10;
                    xNy = xLy + lblW + 2;
                }
                for (int i = 0; i < 5; i++)
                {
                    if (_dpiRows[i] == null) continue;
                    _dpiRows[i].Location = new Point(14, rowsTop + i * rowStep);
                    _dpiRows[i].Size = new Size(rowW, rowH);
                    if (_dpiRadios[i] != null)
                    {
                        _dpiRadios[i].Width = radW;
                        _dpiRadios[i].Top = Math.Max(2, (rowH - _dpiRadios[i].Height) / 2);
                    }
                    if (_dpiLblX[i] != null)
                    {
                        _dpiLblX[i].Left = xLx;
                        _dpiLblX[i].Top = Math.Max(2, (rowH - _dpiLblX[i].Height) / 2);
                    }
                    if (_dpiX[i] != null)
                    {
                        _dpiX[i].Left = xNx;
                        _dpiX[i].Width = numW;
                        _dpiX[i].Top = Math.Max(2, (rowH - _dpiX[i].Height) / 2);
                    }
                    if (_dpiLblY[i] != null)
                    {
                        _dpiLblY[i].Left = xLy;
                        _dpiLblY[i].Top = Math.Max(2, (rowH - _dpiLblY[i].Height) / 2);
                    }
                    if (_dpiY[i] != null)
                    {
                        _dpiY[i].Left = xNy;
                        _dpiY[i].Width = numW;
                        _dpiY[i].Top = Math.Max(2, (rowH - _dpiY[i].Height) / 2);
                    }
                }
                _cardDpi.Height = rowsTop + 5 * rowStep + 10;
                rightY = _cardDpi.Bottom + 14;
            }

            if (_cardLod != null)
            {
                _cardLod.Left = rightX;
                _cardLod.Top = rightY;
                _cardLod.Width = rightW;

                if (_radLodSym != null) _radLodSym.Location = new Point(16, 48);
                if (_radLodAsym != null && _radLodSym != null)
                    _radLodAsym.Location = new Point(_radLodSym.Right + 16, 48);

                int titleW1 = (_lblLodLiftTitle != null) ? MeasureTextSize(_lblLodLiftTitle.Text, _lblLodLiftTitle.Font).Width : 64;
                int titleW2 = (_lblLodLandTitle != null) ? MeasureTextSize(_lblLodLandTitle.Text, _lblLodLandTitle.Font).Width : 64;
                int titleW = Math.Max(64, Math.Max(titleW1, titleW2) + 8);

                // 按最宽数值文本实测像素宽（彻底杜绝 125%/150% DPI 下「≈1.7mm / ≈3.0mm」被截断）
                Font lodValFont = (_lblLodLiftVal != null) ? _lblLodLiftVal.Font : Font;
                Size valSampleSz = MeasureTextSize(L("26 级 (≈3.0mm)", "Lv.26 (~3.0mm)"), lodValFont);
                int valW = Math.Max(128, valSampleSz.Width + 12);
                int valH = Math.Max(22, valSampleSz.Height + 4);
                int titleH = (_lblLodLiftTitle != null) ? Math.Max(20, MeasureTextSize(_lblLodLiftTitle.Text, _lblLodLiftTitle.Font).Height + 4) : 20;

                int sldX = 16 + titleW + 6;
                int valLeft = rightW - 16 - valW;
                int sldW = Math.Max(80, valLeft - sldX - 8);

                int radBottom = (_radLodSym != null) ? _radLodSym.Bottom : 70;
                int lodRowH = Math.Max(32, Math.Max(valH, titleH) + 8);
                int row1Y = Math.Max(78, radBottom + 8);
                int row2Y = row1Y + lodRowH + 4;

                if (_lblLodLiftTitle != null) { _lblLodLiftTitle.Location = new Point(16, row1Y + Math.Max(0, (lodRowH - titleH) / 2)); _lblLodLiftTitle.Size = new Size(titleW, titleH); }
                if (_lblLodLandTitle != null) { _lblLodLandTitle.Location = new Point(16, row2Y + Math.Max(0, (lodRowH - titleH) / 2)); _lblLodLandTitle.Size = new Size(titleW, titleH); }
                if (_sldLodLift != null) { _sldLodLift.Location = new Point(sldX, row1Y + Math.Max(0, (lodRowH - 30) / 2)); _sldLodLift.Size = new Size(sldW, 30); }
                if (_sldLodLand != null) { _sldLodLand.Location = new Point(sldX, row2Y + Math.Max(0, (lodRowH - 30) / 2)); _sldLodLand.Size = new Size(sldW, 30); }
                if (_lblLodLiftVal != null) { _lblLodLiftVal.Location = new Point(valLeft, row1Y + Math.Max(0, (lodRowH - valH) / 2)); _lblLodLiftVal.Size = new Size(valW, valH); }
                if (_lblLodLandVal != null) { _lblLodLandVal.Location = new Point(valLeft, row2Y + Math.Max(0, (lodRowH - valH) / 2)); _lblLodLandVal.Size = new Size(valW, valH); }
                if (_cmbLodPreset != null) { _cmbLodPreset.Top = row1Y + 2; _cmbLodPreset.Width = Math.Min(340, Math.Max(220, rightW - 32)); }

                _cardLod.Height = row2Y + lodRowH + 10;
                rightY = _cardLod.Bottom + 14;
            }

            if (_cardPwr != null)
            {
                _cardPwr.Left = rightX;
                _cardPwr.Top = rightY;
                _cardPwr.Width = rightW;
                int numH = (_numSleep != null) ? _numSleep.Height : 24;
                int pwrRowY = 48;
                int pwrNumW = Math.Max(82, Math.Min(104, (int)Math.Round(96f * Math.Min(1.2f, scale))));
                if (_lblSleepTitle != null && _numSleep != null)
                {
                    _lblSleepTitle.Location = new Point(16, pwrRowY + Math.Max(0, (numH - _lblSleepTitle.Height) / 2));
                    _numSleep.Location = new Point(_lblSleepTitle.Right + 8, pwrRowY);
                    _numSleep.Width = pwrNumW;
                }
                if (_lblLowBatTitle != null && _numLowBat != null && _numSleep != null)
                {
                    int lbX = _numSleep.Right + 22;
                    _lblLowBatTitle.Location = new Point(lbX, pwrRowY + Math.Max(0, (numH - _lblLowBatTitle.Height) / 2));
                    _numLowBat.Location = new Point(_lblLowBatTitle.Right + 8, pwrRowY);
                    _numLowBat.Width = Math.Min(pwrNumW, Math.Max(68, rightW - 16 - _numLowBat.Left));
                }
                _cardPwr.Height = Math.Max(84, pwrRowY + numH + 16);
                rightY = _cardPwr.Bottom + 14;
            }

            if (_cardWinEpp != null)
            {
                _cardWinEpp.Left = rightX;
                _cardWinEpp.Top = rightY;
                _cardWinEpp.Width = rightW;
                int forceW = (_btnForceOffEppPerf != null) ? Math.Max(86, MeasureTextSize(_btnForceOffEppPerf.Text, _btnForceOffEppPerf.Font).Width + 18) : 86;
                int forceH = (_btnForceOffEppPerf != null) ? Math.Max(28, MeasureTextSize(_btnForceOffEppPerf.Text, _btnForceOffEppPerf.Font).Height + 10) : 28;
                if (_tglWinEppPerf != null) _tglWinEppPerf.Location = new Point(rightW - 60, 51);
                if (_btnForceOffEppPerf != null) { _btnForceOffEppPerf.Size = new Size(forceW, forceH); _btnForceOffEppPerf.Location = new Point(rightW - 68 - forceW, 48); }
                int eppTextRight = (_btnForceOffEppPerf != null && _btnForceOffEppPerf.Visible) ? (_btnForceOffEppPerf.Left - 8) : (rightW - 68);
                int eppTextW = Math.Max(140, eppTextRight - 16);
                int eppTextH = Math.Max(32, (int)Math.Ceiling(32f * scale));
                if (_lblWinEppPerf != null) _lblWinEppPerf.Size = new Size(eppTextW, eppTextH);
                _cardWinEpp.Height = Math.Max(88, 48 + Math.Max(eppTextH, forceH) + 12);
            }

            // --- Page 1: 传感器精调（预设刻度滑轨 + 实时寄存器核对 + 无线 LED 纵向自适应排布） ---
            int p1Y = 0;
            if (_cardFeelAdv != null)
            {
                _cardFeelAdv.Top = p1Y;
                _cardFeelAdv.Width = w;
                if (_lblHookNotice != null) _lblHookNotice.Width = Math.Max(200, w - 380);
                if (_btnToggleDev != null) _btnToggleDev.Left = w - 348;
                if (_btnRestoreSensor != null) _btnRestoreSensor.Left = w - 206;
                if (_lblDzVal != null) _lblDzVal.Left = w - 270;
                if (_lblLandVal != null) _lblLandVal.Left = w - 270;
                if (_sldDeadzone != null) _sldDeadzone.Width = w - 32;
                if (_sldLanding != null) _sldLanding.Width = w - 32;
                p1Y = _cardFeelAdv.Bottom + 14;
            }
            if (_cardLiveCheck != null)
            {
                _cardLiveCheck.Left = 0;
                _cardLiveCheck.Top = p1Y;
                _cardLiveCheck.Width = w;
                int innerW = Math.Max(200, w - 32);
                int curY = 48;
                int btnH = Math.Max(32, (int)Math.Round(32f * scale));
                int copyW = (_btnCopyLiveRegs != null) ? Math.Max(92, MeasureTextSize(_btnCopyLiveRegs.Text, _btnCopyLiveRegs.Font).Width + 20) : 96;
                if (_btnReadLiveRegs != null) { _btnReadLiveRegs.Location = new Point(16, curY); _btnReadLiveRegs.Size = new Size(Math.Max(180, innerW - copyW - 10), btnH); }
                if (_btnCopyLiveRegs != null) { _btnCopyLiveRegs.Location = new Point(w - 16 - copyW, curY); _btnCopyLiveRegs.Size = new Size(copyW, btnH); }
                curY += btnH + 8;

                bool sideBySide = innerW >= (int)(620 * Math.Min(1.25f, scale));
                if (sideBySide)
                {
                    int colGap = 10;
                    int colW = (innerW - colGap) / 2;
                    int hL = (_lblLiveRegsCol != null) ? TextRenderer.MeasureText(_lblLiveRegsCol.Text, _lblLiveRegsCol.Font, new Size(colW - 16, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 16 : 60;
                    int hR = (_lblPersistRegsCol != null) ? TextRenderer.MeasureText(_lblPersistRegsCol.Text, _lblPersistRegsCol.Font, new Size(colW - 16, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 16 : 60;
                    int colH = Math.Max(60, Math.Max(hL, hR));
                    if (_lblLiveRegsCol != null) { _lblLiveRegsCol.Location = new Point(16, curY); _lblLiveRegsCol.Size = new Size(colW, colH); }
                    if (_lblPersistRegsCol != null) { _lblPersistRegsCol.Location = new Point(16 + colW + colGap, curY); _lblPersistRegsCol.Size = new Size(innerW - colW - colGap, colH); }
                    curY += colH + 8;
                }
                else
                {
                    int hL = (_lblLiveRegsCol != null) ? Math.Max(54, TextRenderer.MeasureText(_lblLiveRegsCol.Text, _lblLiveRegsCol.Font, new Size(innerW - 16, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 16) : 54;
                    if (_lblLiveRegsCol != null) { _lblLiveRegsCol.Location = new Point(16, curY); _lblLiveRegsCol.Size = new Size(innerW, hL); curY += hL + 6; }
                    int hR = (_lblPersistRegsCol != null) ? Math.Max(54, TextRenderer.MeasureText(_lblPersistRegsCol.Text, _lblPersistRegsCol.Font, new Size(innerW - 16, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 16) : 54;
                    if (_lblPersistRegsCol != null) { _lblPersistRegsCol.Location = new Point(16, curY); _lblPersistRegsCol.Size = new Size(innerW, hR); curY += hR + 8; }
                }

                if (_lblAsyncSafetyHint != null)
                {
                    Size hsz = TextRenderer.MeasureText(_lblAsyncSafetyHint.Text, _lblAsyncSafetyHint.Font, new Size(innerW, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    int hintH = Math.Max(28, hsz.Height + 6);
                    _lblAsyncSafetyHint.Location = new Point(16, curY);
                    _lblAsyncSafetyHint.Size = new Size(innerW, hintH);
                    curY += hintH;
                }
                _cardLiveCheck.Height = curY + 12;
                p1Y = _cardLiveCheck.Bottom + 14;
            }
            if (_cardLed != null)
            {
                _cardLed.Top = p1Y;
                _cardLed.Width = w;
                int ledColW = Math.Max(160, (w - 32 - 32) / 3);
                for (int i = 0; i < 3; i++)
                {
                    int lx = 16 + i * (ledColW + 16);
                    if (_lblLedTitles[i] != null) _lblLedTitles[i].Left = lx;
                    if (_cmbLeds[i] != null) { _cmbLeds[i].Left = lx; _cmbLeds[i].Width = ledColW; }
                }
                p1Y = _cardLed.Bottom + 14;
            }
            if (_cardTel != null)
            {
                _cardTel.Top = p1Y;
                _cardTel.Width = w;
                if (_cardTel.Visible) p1Y = _cardTel.Bottom + 14;
            }
            if (_cardDbg != null)
            {
                _cardDbg.Top = p1Y;
                _cardDbg.Width = w;
            }

            // --- Page 2: 动态与角度（曲线画布随宽高拉伸） ---
            if (_cardAngle != null)
            {
                _cardAngle.Width = w;
                if (_sldAngle != null) _sldAngle.Width = Math.Max(260, w - 252);
                if (_lblAngleVal != null) _lblAngleVal.Left = w - 224;
                if (_btnAngleZero != null) _btnAngleZero.Left = w - 134;
            }
            if (_cardDyn != null)
            {
                int dynH = Math.Max(400, availH - 156);
                _cardDyn.Size = new Size(w, dynH);
                if (_btnCurveFlat != null) _btnCurveFlat.Left = w - 134;
                if (_curveCanvas != null) _curveCanvas.Size = new Size(w - 32, Math.Max(260, dynH - 112));
            }

            // --- Page 3: 按键与宏 ---
            RelayoutKeysAndMacrosPage(w);

            // --- Page 4: 8K 实测与配对 ---
            if (_cardRaw != null)
            {
                _cardRaw.Width = w;
                if (_btnRawReset != null) _btnRawReset.Left = w - 118;
                if (_lblRawStats != null) _lblRawStats.Width = w - 32;
                if (_timingGraph != null) _timingGraph.Width = w - 32;
            }
            if (_cardMatcher != null)
            {
                _cardMatcher.Width = w;
                if (_btnOpenMatcher != null) _btnOpenMatcher.Left = w - _btnOpenMatcher.Width - 18;
                if (_lblMatcherHint != null) _lblMatcherHint.Width = Math.Max(200, w - 236);
            }
            if (_pages[4] != null)
            {
                foreach (Control c in _pages[4].Controls)
                {
                    var cp = c as CardPanel;
                    if (cp != null && cp != _cardRaw && cp != _cardBtnsRo && cp != _cardMatcher) cp.Width = w;
                }
            }
            if (_cardBtnsRo != null)
            {
                _cardBtnsRo.Width = w;
                if (_lvButtons != null) _lvButtons.Width = w - 32;
            }

            // --- Page 5: 固件与更新 ---
            if (_cardFwCur != null)
            {
                _cardFwCur.Width = w;
                if (_lblFwDongle != null) _lblFwDongle.Left = w - _lblFwDongle.Width - 16;
                if (_lblFwConnHint != null) _lblFwConnHint.Width = w - 32;
            }
            if (_cardFwUpd != null)
            {
                _cardFwUpd.Width = w;
                if (_txtManifestUrl != null) _txtManifestUrl.Width = Math.Max(220, w - 318);
                if (_btnCheckUpdate != null) _btnCheckUpdate.Left = w - 292;
                if (_btnOpenOfficial != null) _btnOpenOfficial.Left = w - 150;
                if (_lblFwCheckResult != null) _lblFwCheckResult.Width = w - 32;
                if (_cmbReleases != null) _cmbReleases.Width = Math.Max(220, Math.Min(540, w - 340));
                if (_lblFwSha != null) _lblFwSha.Left = w - _lblFwSha.Width - 16;
                if (_txtChangelog != null) _txtChangelog.Width = w - 32;
                // 4 个固件页操作按钮随卡片宽度自适应四等分，防止窄窗口溢出或重叠
                int fwBtnGap = 10;
                int fwBtnW = Math.Max(120, (w - 32 - fwBtnGap * 3) / 4);
                Button[] fwBtns = new[] { _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp };
                for (int bi = 0; bi < fwBtns.Length; bi++)
                {
                    if (fwBtns[bi] == null) continue;
                    int left = 16 + bi * (fwBtnW + fwBtnGap);
                    fwBtns[bi].Left = left;
                    fwBtns[bi].Width = (bi == fwBtns.Length - 1) ? Math.Max(120, w - 16 - left) : fwBtnW;
                }
                int warnTop = 402;
                if (_btnReturnPrevStable != null && _btnReturnPrevStable.Visible)
                {
                    _btnReturnPrevStable.Location = new Point(16, 404);
                    _btnReturnPrevStable.Size = new Size(w - 32, 38);
                    warnTop = 450;
                }
                if (_lblFwFlashWarn != null)
                {
                    _lblFwFlashWarn.Location = new Point(16, warnTop);
                    _lblFwFlashWarn.Width = w - 32;
                }
                _cardFwUpd.Height = warnTop + 32;
            }

            // --- Page 6: 独立「设置」页（宽窗双栏 / 窄窗或高缩放自动单列） ---
            if (_cardAppTheme != null)
            {
                _cardAppTheme.Width = w;
                int swW = Math.Max(96, (w - 32 - 36) / 4);
                for (int i = 0; i < 8; i++)
                {
                    if (_themeSwatches[i] == null) continue;
                    int col = i % 4, row = i / 4;
                    _themeSwatches[i].Location = new Point(16 + col * (swW + 12), 84 + row * 48);
                    _themeSwatches[i].Width = swW;
                }
            }
            bool setSingleCol = (w < (int)(860 * Math.Min(1.3f, scale)));
            int setHalfW = setSingleCol ? w : (w - gap) / 2;
            int setMidY = (_cardAppTheme != null) ? (_cardAppTheme.Bottom + 14) : 186;
            if (_cardAppBg != null)
            {
                _cardAppBg.Left = 0;
                _cardAppBg.Top = setMidY;
                _cardAppBg.Width = setHalfW;
                if (_lblAppBgPath != null) _lblAppBgPath.Width = Math.Max(120, setHalfW - 32);
                int fBtnW = Math.Max(78, (setHalfW - 32 - 12) / 3);
                for (int i = 0; i < 3; i++)
                {
                    if (_fitModeBtns[i] == null) continue;
                    _fitModeBtns[i].Left = 16 + i * (fBtnW + 6);
                    _fitModeBtns[i].Width = fBtnW;
                }
                if (_sldAppZoom != null) _sldAppZoom.Width = setHalfW - 32;
                if (_lblAppZoomVal != null) _lblAppZoomVal.Left = setHalfW - 110;
                int subHalf = Math.Max(90, (setHalfW - 32 - 14) / 2);
                if (_sldAppOffX != null) _sldAppOffX.Width = subHalf;
                if (_lblAppOffXVal != null) _lblAppOffXVal.Left = 16 + subHalf - 64;
                int rxOff = 16 + subHalf + 14;
                if (_lblAppOffYTitle != null) _lblAppOffYTitle.Left = rxOff;
                if (_sldAppOffY != null) { _sldAppOffY.Left = rxOff; _sldAppOffY.Width = subHalf; }
                if (_lblAppOffYVal != null) _lblAppOffYVal.Left = rxOff + subHalf - 64;
            }
            if (_cardAppAlpha != null)
            {
                int ax = setSingleCol ? 0 : (setHalfW + gap);
                int ay = setSingleCol && _cardAppBg != null ? (_cardAppBg.Bottom + 14) : setMidY;
                int aw = setSingleCol ? w : (w - ax);
                _cardAppAlpha.Left = ax;
                _cardAppAlpha.Top = ay;
                _cardAppAlpha.Width = aw;
                if (_sldAppDim != null) _sldAppDim.Width = aw - 32;
                if (_sldAppCard != null) _sldAppCard.Width = aw - 32;
                if (_sldAppBorderAlpha != null) _sldAppBorderAlpha.Width = aw - 32;
                if (_sldAppCtlAlpha != null) _sldAppCtlAlpha.Width = aw - 32;
                if (_sldAppBorder != null) _sldAppBorder.Width = aw - 32;
                if (_lblAppDimVal != null) _lblAppDimVal.Left = aw - 96;
                if (_lblAppCardVal != null) _lblAppCardVal.Left = aw - 96;
                if (_lblAppBorderAlphaVal != null) _lblAppBorderAlphaVal.Left = aw - 96;
                if (_lblAppCtlAlphaVal != null) _lblAppCtlAlphaVal.Left = aw - 96;
                if (_lblAppBorderVal != null) _lblAppBorderVal.Left = aw - 96;
            }
            if (_cardAppSys != null)
            {
                int sysTop = Math.Max(_cardAppBg != null ? _cardAppBg.Bottom : 0, _cardAppAlpha != null ? _cardAppAlpha.Bottom : 0) + 14;
                _cardAppSys.Left = 0;
                _cardAppSys.Top = sysTop;
                _cardAppSys.Width = w;
                if (_tglWinEppSys != null) _tglWinEppSys.Left = w - 62;
                if (_btnForceOffEppSys != null) _btnForceOffEppSys.Left = w - 200;
                if (_lblWinEppSys != null) _lblWinEppSys.Width = Math.Max(220, w - 230);
            }
        }

        void ApplyExpertModeVisibility()
        {
            bool exp = _expertMode;
            if (_pnlExpertFpsBlock != null) _pnlExpertFpsBlock.Visible = exp;
            if (_cardFreqHub != null)
            {
                _cardFreqHub.Height = exp ? 156 : 104;
            }
            if (_cardFrameSync != null)
            {
                _cardFrameSync.Visible = exp;
                if (_cardFreqHub != null) _cardFrameSync.Top = _cardFreqHub.Bottom + 14;
            }
            if (_cardPresetHub != null)
            {
                int anchorBottom = (exp && _cardFrameSync != null) ? _cardFrameSync.Bottom : (_cardFreqHub != null ? _cardFreqHub.Bottom : 120);
                _cardPresetHub.Top = anchorBottom + 14;
            }
            if (_btnToggleDev != null)
            {
                _btnToggleDev.Visible = exp;
                if (!exp)
                {
                    _showDevRegs = false;
                    if (_cardTel != null) _cardTel.Visible = false;
                    if (_cardDbg != null) _cardDbg.Visible = false;
                }
            }
            DoResponsiveRelayout();
        }

        // ====================================================================
        // Page 0 · 性能总览（双栏 Bento 布局，一屏直达核心高频设置）
        // ====================================================================
        void BuildPagePerformance(Panel p)
        {
            p.AutoScroll = true;

            // --- 左栏 Card 1：频率与响应中枢 ---
            _cardFreqHub = new CardPanel
            {
                Location = new Point(0, 0),
                Size = new Size(LEFT_COL_W, 156),
                CardTitle = L("频率与响应中枢", "Frequency & Response Hub"),
                CardSubtitle = ""
            };
            _lblFpsCompare = new Label
            {
                Location = new Point(LEFT_COL_W - 290, 12),
                Size = new Size(274, 20),
                ForeColor = UiTheme.Cyan,
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleRight,
                Text = ""
            };
            _cardFreqHub.Controls.Add(_lblFpsCompare);

            // 第 1 行：USB 轮询率（7 档 125Hz - 8KHz）
            _lblUsbRateTitle = new Label
            {
                Text = L("USB 回报率", "USB Polling"),
                Location = new Point(16, 54),
                Size = new Size(80, 20),
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Bold)
            };
            _cardFreqHub.Controls.Add(_lblUsbRateTitle);
            int rLeft = 100, rGap = 5;
            int rNormW = (LEFT_COL_W - rLeft - 16 - rGap * 6) / 7;
            for (int i = 0; i < _rateVals.Length; i++)
            {
                int hz = _rateVals[i];
                var b = new Button
                {
                    Text = (hz >= 1000 ? (hz / 1000) + "K" : hz.ToString()),
                    Location = new Point(rLeft + i * (rNormW + rGap), 48),
                    Size = new Size(rNormW, 32),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.9f, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                b.Click += (s, e) => {
                    _selectedRate = hz;
                    HighlightRateButtons();
                    bool canFps = _snap.HookActive && _snap.Sensor.Valid && ViperTransport.IsPersistV7(_snap.FirmwareVersion);
                    HighlightFpsButtons(canFps, _snap.Sensor.Valid ? _snap.Sensor.ActualSensorFps() : 0);
                    UpdateFrameSyncControlsState();
                    UpdateHeroKpi();
                    int hwRateNow = _snap.PollingRateHz > 0 ? _snap.PollingRateHz : 1000;
                    if (hz != hwRateNow)
                    {
                        SetStatus(string.Format(
                            L("已选目标回报率 {0} Hz（尚未写入，点击右下角「应用」生效；当前鼠标硬件仍运行在 {1} Hz）",
                              "Selected target {0} Hz (not applied yet — click Apply to write; hardware still at {1} Hz)"),
                            hz, hwRateNow), UiTheme.Warn);
                    }
                    MarkDirty(true);
                };
                _rateBtns[i] = b;
                _cardFreqHub.Controls.Add(b);
            }

            // 第 2 行：独立传感器内部 FPS（专家模式显示）
            _pnlExpertFpsBlock = new Panel
            {
                Location = new Point(0, 88),
                Size = new Size(LEFT_COL_W, 60),
                BackColor = Color.Transparent
            };
            _lblSensorFpsTitle = new Label
            {
                Text = L("传感器 FPS", "Sensor FPS"),
                Location = new Point(16, 10),
                Size = new Size(80, 20),
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Bold)
            };
            _pnlExpertFpsBlock.Controls.Add(_lblSensorFpsTitle);
            string[] fpsTitles = {
                "",
                "2K · 500µs",
                "4K · 250µs",
                "8K · 125µs",
                "16K · 62.5µs"
            };
            int gapF = 6;
            int fbW = (LEFT_COL_W - rLeft - 16 - gapF * 3) / 4;
            int[] order = new int[] { 1, 2, 3, 4 };
            for (int pos = 0; pos < order.Length; pos++)
            {
                byte fm = (byte)order[pos];
                int bx = rLeft + pos * (fbW + gapF);
                var b = MakeMiniBtn(fpsTitles[fm], new Point(bx, 4), fbW);
                b.Height = 30;
                b.Font = new Font("Segoe UI", 8.3f, FontStyle.Bold);
                b.Enabled = false;
                b.Click += (s, e) => OnSensorFpsClick(fm);
                _fpsBtns[fm] = b;
                _pnlExpertFpsBlock.Controls.Add(b);
            }
            _fpsBtns[0] = null;
            _lblFpsHint = new Label
            {
                Location = new Point(16, 39),
                Size = new Size(LEFT_COL_W - 32, 16),
                ForeColor = UiTheme.Dim,
                Font = new Font("Microsoft YaHei UI", 7.6f),
                Text = L("选好回报率点右下角「应用」；仅 8K 回报率下可选独立 8K/16K FPS（写入后请断电 5 秒以上重启后生效）。", "Click Apply for polling rate; independent 8K/16K FPS is 8K-only (power-cycle OFF 5+ seconds to take effect).")
            };
            _pnlExpertFpsBlock.Controls.Add(_lblFpsHint);
            _cardFreqHub.Controls.Add(_pnlExpertFpsBlock);
            p.Controls.Add(_cardFreqHub);

            // --- 左栏 Card 2：帧同步与 16K 高频开关（专家模式显示） ---
            _cardFrameSync = new CardPanel
            {
                Location = new Point(0, 170),
                Size = new Size(LEFT_COL_W, 108),
                CardTitle = L("帧同步与 16K 高频扫描", "Frame Sync & 16K High-Freq"),
                CardSubtitle = ""
            };
            _lblSensorMode = new Label
            {
                Location = new Point(236, 12),
                Size = new Size(LEFT_COL_W - 252, 20),
                Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold),
                ForeColor = UiTheme.Accent,
                TextAlign = ContentAlignment.MiddleRight,
                Text = ""
            };
            _cardFrameSync.Controls.Add(_lblSensorMode);

            int halfW = (LEFT_COL_W - 44) / 2;
            _lblFsLeftTitle = new Label
            {
                Text = L("硬件帧同步 (Frame Sync)", "Frame Sync"),
                Location = new Point(16, 46),
                Size = new Size(halfW - 52, 22),
                AutoEllipsis = true,
                ForeColor = UiTheme.Text,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold)
            };
            _cardFrameSync.Controls.Add(_lblFsLeftTitle);
            _lblFsPersist = new Label
            {
                Text = "",
                Location = new Point(16, 68),
                Size = new Size(halfW - 4, 34),
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 7.6f)
            };
            _tglFrameSync = new ToggleSwitch { Location = new Point(16 + halfW - 46, 44), OnColor = UiTheme.Accent, Enabled = false };
            _tglFrameSync.CheckedChanged += (s, e) => { if (!_loadingUi) OnFrameSyncOr16KToggled(); };

            _fsSepLine = new Panel { Location = new Point(16 + halfW + 6, 44), Size = new Size(1, 52), BackColor = UiTheme.Border };
            _cardFrameSync.Controls.Add(_fsSepLine);

            int rx = 16 + halfW + 18;
            _lblFsRightTitle = new Label
            {
                Text = L("16K 高频扫描 (OC 16K)", "16K High-Freq"),
                Location = new Point(rx, 46),
                Size = new Size(halfW - 52, 22),
                AutoEllipsis = true,
                ForeColor = UiTheme.Text,
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold)
            };
            _cardFrameSync.Controls.Add(_lblFsRightTitle);
            _lbl16kPersist = new Label
            {
                Text = "",
                Location = new Point(rx, 68),
                Size = new Size(halfW - 4, 34),
                ForeColor = UiTheme.Cyan,
                Font = new Font("Microsoft YaHei UI", 7.6f)
            };
            _tglOc16k = new ToggleSwitch { Location = new Point(LEFT_COL_W - 60, 44), OnColor = UiTheme.Cyan, Enabled = false };
            _tglOc16k.CheckedChanged += (s, e) => { if (!_loadingUi) OnFrameSyncOr16KToggled(); };
            _cardFrameSync.Controls.AddRange(new Control[] { _lblFsPersist, _tglFrameSync, _lbl16kPersist, _tglOc16k });
            p.Controls.Add(_cardFrameSync);

            // --- 左栏 Card 3：4 档一键手感组合预设（2×2 宽敞卡片网格） ---
            _cardPresetHub = new CardPanel
            {
                Location = new Point(0, 292),
                Size = new Size(LEFT_COL_W, 218),
                CardTitle = L("一键手感组合预设", "One-Click Feel Presets"),
                CardSubtitle = L("仅组合死区与落地平滑 · 写入板载 Flash 断电保留", "Combines Deadzone & Landing · Flash persistent")
            };
            string[] pTitles = {
                L("① V4P 原厂柔稳", "① V4P Stock Soft"),
                L("② V3P 经典均衡", "② V3P Balanced"),
                L("③ 零死区微平滑", "③ Zero-DZ Crisp"),
                L("④ 零阻尼极限裸感", "④ Zero-Damp Raw")
            };
            string[] pBadges = { L("默认", "Stock"), L("推荐", "Best"), L("进阶", "Crisp"), L("极限", "Raw") };
            string[] pSubs = {
                L("死区 40 + 平滑 32 (开静置降档)\n官方出厂柔稳阻尼 · 基准对比", "DZ 40 + Smooth 32 (Downshift ON)\nFactory soft feel · Baseline"),
                L("死区 32 + 平滑 2 (关静置降档)\nV3P 干脆落地 · 稳准跟手首选", "DZ 32 + Smooth 2 (Downshift OFF)\nV3P crisp landing · Balanced aim"),
                L("死区 0 + 平滑 2 (关静置降档)\n零起手门槛 · 极微抬放防抖", "DZ 0 + Smooth 2 (Downshift OFF)\nInstant start · Micro landing guard"),
                L("死区 0 + 平滑 0 (阻尼全关)\n100% 原始传感器裸感", "DZ 0 + Smooth 0 (All filters OFF)\n100% raw sensor output")
            };
            Color[] pCols = {
                UiTheme.Muted,
                UiTheme.Accent,
                UiTheme.Cyan,
                UiTheme.Warn
            };
            int pCardW = (LEFT_COL_W - 32 - 12) / 2;
            int pCardH = 74;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                int col = i % 2;
                int row = i / 2;
                var card = new QuickPresetCard
                {
                    Location = new Point(16 + col * (pCardW + 12), 50 + row * (pCardH + 10)),
                    Size = new Size(pCardW, pCardH),
                    TitleText = pTitles[i],
                    BadgeText = pBadges[i],
                    ActiveTagText = L("生效中", "ACTIVE"),
                    SubText = pSubs[i],
                    Accent = pCols[i],
                    Enabled = false
                };
                card.Click += (s, e) => ApplyQuickPresetClick(idx);
                _presetBtns[i] = card;
                _cardPresetHub.Controls.Add(card);
            }
            p.Controls.Add(_cardPresetHub);

            // --- 右栏 Card 4：板载 DPI 档位（100 - 50,000，1-DPI 精调） ---
            var cDpi = new CardPanel
            {
                Location = new Point(RIGHT_COL_X, 0),
                Size = new Size(RIGHT_COL_W, 272),
                CardTitle = L("板载 DPI 档位", "Onboard DPI Stages"),
                CardSubtitle = L("100 – 50,000 · 支持 1-DPI 步进", "100 – 50,000 · 1-DPI Step")
            };
            _cardDpi = cDpi;
            _chkSplitXY = new CheckBox { Text = L("独立 X/Y", "Split X/Y"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Muted };
            _chkSplitXY.CheckedChanged += (s, e) => UpdateDpiSplitUi();
            _chkDpiStep1 = new CheckBox { Text = L("1 步进", "1-Step"), Location = new Point(108, 48), AutoSize = true, ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold) };
            _chkDpiStep1.CheckedChanged += (s, e) => {
                int inc = _chkDpiStep1.Checked ? 1 : 50;
                for (int k = 0; k < 5; k++)
                {
                    if (_dpiX[k] != null) _dpiX[k].Increment = inc;
                    if (_dpiY[k] != null) _dpiY[k].Increment = inc;
                }
            };
            _btnAddStage = MakeMiniBtn(L("+ 增档", "+ Add"), new Point(RIGHT_COL_W - 166, 44), 72);
            _btnDelStage = MakeMiniBtn(L("- 删档", "- Del"), new Point(RIGHT_COL_W - 88, 44), 72);
            _btnAddStage.Height = 26; _btnDelStage.Height = 26;
            _btnAddStage.Click += (s, e) => { if (_stageCount < 5) { _stageCount++; UpdateDpiRowsVisible(); } };
            _btnDelStage.Click += (s, e) => { if (_stageCount > 1) { _stageCount--; UpdateDpiRowsVisible(); } };
            cDpi.Controls.AddRange(new Control[] { _chkSplitXY, _chkDpiStep1, _btnAddStage, _btnDelStage });

            int[] defDpi = new[] { 400, 800, 1600, 3200, 6400 };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                var row = new Panel { Location = new Point(14, 80 + i * 36), Size = new Size(RIGHT_COL_W - 28, 32), BackColor = UiTheme.Bg };
                var rad = new RadioButton { Text = L("档位", "S") + (i + 1), Location = new Point(10, 6), Width = 66, ForeColor = UiTheme.Text, Checked = (i == 0) };
                rad.CheckedChanged += (s, e) => {
                    if (rad.Checked)
                    {
                        for (int j = 0; j < 5; j++) if (j != idx) _dpiRadios[j].Checked = false;
                        UpdateHeroKpi();
                    }
                };
                var lx = new Label { Text = "X:", Location = new Point(84, 7), AutoSize = true, ForeColor = UiTheme.Muted };
                var nx = MakeNum(100, 50000, defDpi[i], 50, new Point(106, 4), 104);
                var ly = new Label { Text = "Y:", Location = new Point(226, 7), AutoSize = true, ForeColor = UiTheme.Muted };
                var ny = MakeNum(100, 50000, defDpi[i], 50, new Point(248, 4), 104);
                nx.ValueChanged += (s, e) => {
                    if (!_loadingUi && !_chkSplitXY.Checked) ny.Value = nx.Value;
                    UpdateHeroKpi();
                    if (!_loadingUi) MarkDirty(true);
                };
                row.Controls.AddRange(new Control[] { rad, lx, nx, ly, ny });
                _dpiRadios[i] = rad; _dpiLblX[i] = lx; _dpiLblY[i] = ly; _dpiX[i] = nx; _dpiY[i] = ny; _dpiRows[i] = row;
                cDpi.Controls.Add(row);
            }
            p.Controls.Add(cDpi);

            // --- 右栏 Card 5：抬起落地高度 LOD ---
            var cLod = new CardPanel
            {
                Location = new Point(RIGHT_COL_X, 286),
                Size = new Size(RIGHT_COL_W, 148),
                CardTitle = L("抬起落地高度 (LOD)", "Lift-Off & Landing (LOD)"),
                CardSubtitle = L("26 级非对称精调", "26-level Asym")
            };
            _cardLod = cLod;
            _radLodSym  = new RadioButton { Text = L("对称 3 档", "Symmetric"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Text };
            _radLodAsym = new RadioButton { Text = L("非对称 26 级", "Asymmetric"), Location = new Point(126, 48), AutoSize = true, ForeColor = UiTheme.Text, Checked = true };
            _cmbLodPreset = new DarkComboBox { Location = new Point(16, 86), Width = 240 };
            _cmbLodPreset.Items.AddRange(new object[] { L("低 (约 1 mm · 极低断开)", "Low (~1 mm)"), L("中 (约 2 mm · 均衡)", "Medium (~2 mm)"), L("高 (约 3 mm · 兼容粗垫)", "High (~3 mm)") });
            _cmbLodPreset.SelectedIndex = 1;

            var lLift = new Label { Text = L("抬升断开", "Lift-Off"), Location = new Point(16, 82), Size = new Size(64, 20), ForeColor = UiTheme.Muted };
            _lblLodLiftTitle = lLift;
            _sldLodLift = new SmoothSlider { Location = new Point(82, 76), Size = new Size(206, 30), Minimum = 2, Maximum = 26, Compact = true, Accent = UiTheme.Accent };
            _sldLodLift.SetValueImmediate(11);
            _lblLodLiftVal = new Label { Text = "11", Location = new Point(294, 82), Size = new Size(124, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };

            var lLand = new Label { Text = L("落回恢复", "Landing"), Location = new Point(16, 114), Size = new Size(64, 20), ForeColor = UiTheme.Muted };
            _lblLodLandTitle = lLand;
            _sldLodLand = new SmoothSlider { Location = new Point(82, 108), Size = new Size(206, 30), Minimum = 1, Maximum = 25, Compact = true, Accent = UiTheme.Cyan };
            _sldLodLand.SetValueImmediate(3);
            _lblLodLandVal = new Label { Text = "3", Location = new Point(294, 114), Size = new Size(124, 20), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };

            Action updateLodLabels = () => {
                _lblLodLiftVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLift.Value, 0.8 + (_sldLodLift.Value - 1) * 0.088);
                _lblLodLandVal.Text = string.Format(L("{0} 级 (≈{1:0.0}mm)", "Lv.{0} (~{1:0.0}mm)"), _sldLodLand.Value, 0.8 + (_sldLodLand.Value - 1) * 0.088);
                UpdateHeroKpi();
            };
            _sldLodLift.ValueChanged += (s, e) => { if (_sldLodLand.Value >= _sldLodLift.Value) _sldLodLand.Value = _sldLodLift.Value - 1; updateLodLabels(); if (!_loadingUi) MarkDirty(true); };
            _sldLodLand.ValueChanged += (s, e) => { if (_sldLodLand.Value >= _sldLodLift.Value) _sldLodLift.Value = Math.Min(26, _sldLodLand.Value + 1); updateLodLabels(); if (!_loadingUi) MarkDirty(true); };
            updateLodLabels();

            Action syncLodVis = () => {
                bool a = _radLodAsym.Checked;
                _cmbLodPreset.Visible = !a;
                lLift.Visible = _sldLodLift.Visible = _lblLodLiftVal.Visible = lLand.Visible = _sldLodLand.Visible = _lblLodLandVal.Visible = a;
            };
            _radLodSym.CheckedChanged += (s, e) => syncLodVis();
            _radLodAsym.CheckedChanged += (s, e) => syncLodVis();
            syncLodVis();
            cLod.Controls.AddRange(new Control[] { _radLodSym, _radLodAsym, _cmbLodPreset, lLift, _sldLodLift, _lblLodLiftVal, lLand, _sldLodLand, _lblLodLandVal });
            p.Controls.Add(cLod);

            // --- 右栏 Card 6：休眠与低电量 ---
            var cPwr = new CardPanel
            {
                Location = new Point(RIGHT_COL_X, 448),
                Size = new Size(RIGHT_COL_W, 84),
                CardTitle = L("休眠与低电量", "Power Management"),
                CardSubtitle = L("板载省电策略", "Onboard")
            };
            _cardPwr = cPwr;
            _lblSleepTitle = new Label { Text = L("休眠(秒):", "Sleep(s):"), Location = new Point(16, 51), AutoSize = true, ForeColor = UiTheme.Muted };
            _numSleep = MakeNum(0, 65535, 300, 60, new Point(84, 48), 96);
            _lblLowBatTitle = new Label { Text = L("低电(%):", "LowBat(%):"), Location = new Point(214, 51), AutoSize = true, ForeColor = UiTheme.Muted };
            _numLowBat = MakeNum(5, 100, 30, 5, new Point(292, 48), 96);
            cPwr.Controls.AddRange(new Control[] { _lblSleepTitle, _numSleep, _lblLowBatTitle, _numLowBat });
            p.Controls.Add(cPwr);

            // --- 右栏 Card 7：Windows 系统「提高指针精确度（鼠标加速）」强关警示 ---
            _cardWinEpp = new CardPanel
            {
                Location = new Point(RIGHT_COL_X, 544),
                Size = new Size(RIGHT_COL_W, 88),
                CardTitle = L("Windows 提高指针精确度", "Windows Pointer Precision"),
                CardSubtitle = L("建议强行关闭 · 1:1 原始定位", "Strongly recommend OFF")
            };
            _lblWinEppPerf = new Label
            {
                Location = new Point(16, 48),
                Size = new Size(RIGHT_COL_W - 176, 32),
                Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold),
                ForeColor = UiTheme.Muted,
                Text = ""
            };
            _btnForceOffEppPerf = MakeMiniBtn(L("强行关闭", "Force OFF"), new Point(RIGHT_COL_W - 154, 48), 86);
            _btnForceOffEppPerf.Height = 28;
            _btnForceOffEppPerf.BackColor = UiTheme.ErrSoft;
            _btnForceOffEppPerf.ForeColor = UiTheme.Err;
            _btnForceOffEppPerf.FlatAppearance.BorderColor = UiTheme.Err;
            _btnForceOffEppPerf.Click += (s, e) => SetWindowsPointerPrecision(false);

            _tglWinEppPerf = new ToggleSwitch { Location = new Point(RIGHT_COL_W - 60, 51), OnColor = UiTheme.Err };
            _tglWinEppPerf.CheckedChanged += (s, e) => { if (!_loadingUi) SetWindowsPointerPrecision(_tglWinEppPerf.Checked); };
            _cardWinEpp.Controls.AddRange(new Control[] { _lblWinEppPerf, _btnForceOffEppPerf, _tglWinEppPerf });
            p.Controls.Add(_cardWinEpp);
        }

        // ====================================================================
        // Page 1 · 传感器精调（完整保留带 V3P/V4P 预设刻度锚点的 SmoothSlider 滑轨！）
        // ====================================================================
        void BuildPageSensor(Panel p)
        {
            p.AutoScroll = true;

            // Card 1：手感精细调校（全宽 1040px，预设滑轨超级舒展，绝不拥挤！）
            var cAdv = new CardPanel
            {
                Location = new Point(0, 0),
                Size = new Size(CARD_W, 276),
                CardTitle = L("手感精细调校（带 V3P / V4P 预设刻度 · 板载掉电持久化）", "Fine Feel Tuning (V3P / V4P Preset Markers · Flash Persistent)"),
                CardSubtitle = L("点击下方预设刻度文字可直接吸附，改完点右下角「应用」存入鼠标", "Click any preset marker below to snap · Click Apply to save to Flash")
            };
            _cardFeelAdv = cAdv;

            _lblHookNotice = new Label
            {
                Location = new Point(16, 48),
                Size = new Size(CARD_W - 380, 20),
                ForeColor = UiTheme.Warn,
                UseMnemonic = false,
                Font = new Font("Microsoft YaHei UI", 8.4f),
                Text = ""
            };
            _btnToggleDev = MakeMiniBtn(L("高级 / 寄存器 ▾", "Dev Regs ▾"), new Point(CARD_W - 348, 44), 132);
            _btnToggleDev.Height = 28;
            _btnToggleDev.ForeColor = UiTheme.Muted;
            _btnToggleDev.Click += (s, e) => {
                _showDevRegs = !_showDevRegs;
                if (_cardTel != null) _cardTel.Visible = _showDevRegs;
                if (_cardDbg != null) _cardDbg.Visible = _showDevRegs;
                _btnToggleDev.Text = _showDevRegs ? L("收起寄存器 ▴", "Hide Regs ▴") : L("高级 / 寄存器 ▾", "Dev Regs ▾");
            };

            _btnRestoreSensor = MakeMiniBtn(L("一键恢复 V4P 原厂基线", "Restore V4P Baseline"), new Point(CARD_W - 206, 44), 190);
            _btnRestoreSensor.Height = 28;
            _btnRestoreSensor.BackColor = UiTheme.WarnSoft;
            _btnRestoreSensor.ForeColor = UiTheme.Warn;
            _btnRestoreSensor.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnRestoreSensor.Click += (s, e) => RestoreSensorBaseline();

            // 静止死区滑轨 (0 - 63) — 完整保留全部预设刻度锚点
            cAdv.Controls.Add(new Label { Text = L("静止死区", "Rest Deadzone"), Location = new Point(16, 80), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) });
            cAdv.Controls.Add(new Label { Text = L("越小越灵敏（微动即响应）；越大越能过滤手抖与鼠标垫底噪", "Lower = instant micro-aim; higher = filters jitter & pad noise"), Location = new Point(96, 82), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.1f) });
            _lblDzVal = new Label { Text = "", Location = new Point(CARD_W - 270, 80), Size = new Size(254, 20), ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldDeadzone = new SmoothSlider
            {
                Location = new Point(16, 102),
                Size = new Size(CARD_W - 32, 48),
                Minimum = 0,
                Maximum = 63,
                Accent = UiTheme.Accent,
                FormatBubble = (v) => DescribeDeadzone(v, _zh)
            };
            _sldDeadzone.Markers.Add(new SliderMarker(0, L("0 零门槛", "0 Off"), UiTheme.Accent));
            _sldDeadzone.Markers.Add(new SliderMarker(20, L("20 轻稳", "20"), UiTheme.Muted));
            _sldDeadzone.Markers.Add(new SliderMarker(32, L("32 V3P默认", "32 V3P"), UiTheme.Warn));
            _sldDeadzone.Markers.Add(new SliderMarker(40, L("40 V4P默认", "40 V4P"), UiTheme.Err));
            _sldDeadzone.Markers.Add(new SliderMarker(63, L("63 最大", "63"), UiTheme.Muted));

            Action syncComboHighlightFromSliders = () => {
                if (_loadingUi || !_snap.HookActive) return;
                int dzCur = _sldDeadzone != null ? _sldDeadzone.Value : -1;
                int ldCur = _sldLanding != null ? _sldLanding.Value : -1;
                bool dsCur = _chkDownshift != null && _chkDownshift.Checked;
                int match = -1;
                if (dzCur == 40 && ldCur == 32 && dsCur) match = 0;
                else if (dzCur == 32 && ldCur == 2 && !dsCur) match = 1;
                else if (dzCur == 0 && ldCur == 2 && !dsCur) match = 2;
                else if (dzCur == 0 && ldCur == 0 && !dsCur) match = 3;
                for (int i = 0; i < 4; i++)
                {
                    if (_presetBtns[i] != null && _presetBtns[i].IsActive != (i == match))
                    {
                        _presetBtns[i].IsActive = (i == match);
                        _presetBtns[i].Invalidate();
                    }
                }
            };
            _sldDeadzone.ValueChanged += (s, e) => { _lblDzVal.Text = DescribeDeadzone(_sldDeadzone.Value, _zh); syncComboHighlightFromSliders(); if (!_loadingUi) MarkDirty(true); };

            // 落地平滑滑轨 (0 - 32) — 完整保留全部预设刻度锚点
            cAdv.Controls.Add(new Label { Text = L("落地平滑", "Landing Smooth"), Location = new Point(16, 158), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) });
            cAdv.Controls.Add(new Label { Text = L("控制抬鼠放回桌面时的阻尼过滤；越小越干脆，越大越柔和稳重", "Controls damping when landing the mouse; lower = crisper"), Location = new Point(96, 160), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.1f) });
            _lblLandVal = new Label { Text = "", Location = new Point(CARD_W - 270, 158), Size = new Size(254, 20), ForeColor = UiTheme.Cyan, Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
            _sldLanding = new SmoothSlider
            {
                Location = new Point(16, 180),
                Size = new Size(CARD_W - 32, 48),
                Minimum = 0,
                Maximum = 32,
                Accent = UiTheme.Cyan,
                FormatBubble = (v) => DescribeLanding(v, _zh)
            };
            _sldLanding.Markers.Add(new SliderMarker(0, L("0 零平滑", "0 Off"), UiTheme.Cyan));
            _sldLanding.Markers.Add(new SliderMarker(2, L("2 V3P默认(等效)", "2 V3P"), UiTheme.Accent));
            _sldLanding.Markers.Add(new SliderMarker(8, L("8 轻柔", "8 Light"), UiTheme.Muted));
            _sldLanding.Markers.Add(new SliderMarker(16, L("16 偏柔", "16 Soft"), UiTheme.Warn));
            _sldLanding.Markers.Add(new SliderMarker(32, L("32 V4P默认", "32 V4P"), UiTheme.Err));
            _sldLanding.ValueChanged += (s, e) => { _lblLandVal.Text = DescribeLanding(_sldLanding.Value, _zh); syncComboHighlightFromSliders(); if (!_loadingUi) MarkDirty(true); };

            // 3 个通俗开关复选框
            _chkDisableRest = new CheckBox { Text = L("禁止传感器休眠（零唤醒延迟）", "Disable Rest (Zero Wake Lag)"), Location = new Point(16, 238), AutoSize = true, ForeColor = UiTheme.Text };
            _chkAngleSnap   = new CheckBox { Text = L("直线修正（拉直抖动 · FPS 建议关）", "Angle Snapping (Keep OFF)"), Location = new Point(316, 238), AutoSize = true, ForeColor = UiTheme.Text };
            _chkDownshift   = new CheckBox { Text = L("静置降档（关掉起步更干脆）", "Idle Downshift (OFF = Crisper)"), Location = new Point(648, 238), AutoSize = true, ForeColor = UiTheme.Text };
            _chkDownshift.CheckedChanged += (s, e) => syncComboHighlightFromSliders();

            cAdv.Controls.AddRange(new Control[] {
                _lblHookNotice, _btnToggleDev, _btnRestoreSensor,
                _lblDzVal, _sldDeadzone, _lblLandVal, _sldLanding,
                _chkDisableRest, _chkAngleSnap, _chkDownshift
            });
            p.Controls.Add(cAdv);

            // Card 1b：实时 SPI 寄存器 vs 板载持久槽并排核对（用于验证 16K 异步 / 锁相 / 8K 异步断电生效状态）
            _cardLiveCheck = new CardPanel
            {
                Location = new Point(0, 290),
                Size = new Size(CARD_W, 198),
                CardTitle = L("实时寄存器与板载持久槽核对", "Live SPI vs Onboard Persist Check"),
                CardSubtitle = L("点击「读回实时寄存器」通过真实 SPI (op=2) 与持久槽 (op=4) 并排比对", "Compare live SPI registers (op=2) side-by-side against onboard Flash slot (op=4)")
            };
            _btnReadLiveRegs = MakeMiniBtn(L("🔍 读回实时寄存器（真实 SPI op=2 vs 持久槽 op=4）", "🔍 Read Live Registers (SPI op=2 vs Persist op=4)"), new Point(16, 48), CARD_W - 138);
            _btnReadLiveRegs.Height = 32;
            _btnReadLiveRegs.BackColor = UiTheme.CyanSoft;
            _btnReadLiveRegs.ForeColor = UiTheme.Cyan;
            _btnReadLiveRegs.FlatAppearance.BorderColor = UiTheme.Cyan;
            _btnReadLiveRegs.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            _btnReadLiveRegs.Click += (s, e) => RunSideBySideRegReadback();

            _btnCopyLiveRegs = MakeMiniBtn(L("复制核对", "Copy"), new Point(CARD_W - 112, 48), 96);
            _btnCopyLiveRegs.Height = 32;
            _btnCopyLiveRegs.Click += (s, e) => {
                try
                {
                    string txt = (_lblLiveRegsCol != null ? _lblLiveRegsCol.Text : "") + "\r\n---\r\n" + (_lblPersistRegsCol != null ? _lblPersistRegsCol.Text : "");
                    Clipboard.SetText(txt);
                    SetStatus(L("✓ 已复制「实时寄存器 vs 持久槽」核对结果到剪贴板", "✓ Copied Live vs Persist comparison"), UiTheme.Accent);
                }
                catch { }
            };

            _lblLiveRegsCol = new Label
            {
                Location = new Point(16, 88),
                Size = new Size((CARD_W - 42) / 2, 62),
                BackColor = UiTheme.Bg,
                ForeColor = UiTheme.Muted,
                Padding = new Padding(8, 6, 8, 6),
                Font = new Font("Consolas", 8.7f, FontStyle.Bold),
                Text = L("[实时 SPI 寄存器 · op=2]\r\n尚未读取（点击上方「读回实时寄存器」读取真实硬件值）", "[Live SPI Regs · op=2]\r\nNot read yet (click Read Live Registers above)")
            };

            _lblPersistRegsCol = new Label
            {
                Location = new Point(26 + (CARD_W - 42) / 2, 88),
                Size = new Size((CARD_W - 42) / 2, 62),
                BackColor = UiTheme.Bg,
                ForeColor = UiTheme.Muted,
                Padding = new Padding(8, 6, 8, 6),
                Font = new Font("Consolas", 8.7f, FontStyle.Bold),
                Text = L("[板载持久槽 · op=4]\r\n等待连接读取", "[Onboard Persist Slot · op=4]\r\nWaiting for connection")
            };

            _lblAsyncSafetyHint = new Label
            {
                Location = new Point(16, 158),
                Size = new Size(CARD_W - 32, 30),
                ForeColor = UiTheme.Warn,
                Font = new Font("Microsoft YaHei UI", 8.1f),
                Text = L(
                    "安全提示：在「性能」页 8K 下可同时关闭帧同步并开启 16K（即 16K 异步），改完须拔线断电 ≥5 秒生效。若个别环境出现异常/光标不动，单靠断电无法清除持久槽，请用键盘或备用鼠标重新打开帧同步/关 16K，或在「固件」页点「清空板载高级设置」后再断电 ≥5 秒，或运行原厂回滚包恢复。",
                    "Safety: At 8K in Perf tab, turning Frame Sync OFF + 16K ON enables 16K Async (power-cycle OFF 5+s to apply). If the sensor freezes, power-cycling alone will NOT clear Flash — use keyboard/backup mouse to turn it OFF, click 'Clear Adv. Settings' in FW tab + power-cycle 5+s, or run StockRollback.")
            };

            _cardLiveCheck.Controls.AddRange(new Control[] { _btnReadLiveRegs, _btnCopyLiveRegs, _lblLiveRegsCol, _lblPersistRegsCol, _lblAsyncSafetyHint });
            p.Controls.Add(_cardLiveCheck);

            // Card 2：无线接收器 3 路独立 LED
            _cardLed = new CardPanel
            {
                Location = new Point(0, 290),
                Size = new Size(CARD_W, 118),
                CardTitle = L("无线接收器 3 路独立 LED", "Wireless Dongle 3-LED Indicators"),
                CardSubtitle = L("接无线接收器 (00E6) 时自动激活", "Active on 00E6 dongle"),
                SubtitleColor = UiTheme.Warn
            };
            string[] ledNames = new[] { L("LED 1（连接状态）", "LED 1 (Connection)"), L("LED 2（电量指示）", "LED 2 (Battery)"), L("LED 3（轮询率指示）", "LED 3 (Polling Rate)") };
            object[] ledOpts = new object[] { L("0 · 关闭", "0 · Off"), L("1 · 连接", "1 · Connection"), L("2 · 电量", "2 · Battery"), L("3 · 轮询率", "3 · Polling Rate"), L("4 · 电量警告", "4 · Low-Bat Alert") };
            int ledColW = (CARD_W - 32 - 32) / 3;
            for (int i = 0; i < 3; i++)
            {
                int lx = 16 + i * (ledColW + 16);
                var lbLed = new Label { Text = ledNames[i], Location = new Point(lx, 48), AutoSize = true, ForeColor = UiTheme.Muted };
                _lblLedTitles[i] = lbLed;
                _cardLed.Controls.Add(lbLed);
                var cb = new DarkComboBox { Location = new Point(lx, 74), Width = ledColW };
                cb.Items.AddRange(ledOpts);
                cb.SelectedIndex = 0;
                _cmbLeds[i] = cb;
                _cardLed.Controls.Add(cb);
            }
            p.Controls.Add(_cardLed);

            // Card 3 & 4：开发者实时 SPI 遥测与寄存器调试器（默认折叠）
            _cardTel = new CardPanel
            {
                Location = new Point(0, 422),
                Size = new Size(CARD_W, 74),
                Visible = false,
                CardTitle = L("寄存器实时遥测（仅开发者）", "Raw Register Telemetry (Dev)"),
                CardSubtitle = L("启动时默认零 SPI 干扰，需看实时底层值请点右侧按钮", "Zero-SPI on startup; click button to probe live regs")
            };
            _lblSensorRegs = new Label { Location = new Point(16, 44), Size = new Size(CARD_W - 160, 22), Font = new Font("Consolas", 8.5f), ForeColor = UiTheme.Muted, Text = "" };
            var btnReadLiveTel = MakeMiniBtn(L("读取实时 SPI", "Probe Live SPI"), new Point(CARD_W - 134, 40), 118);
            btnReadLiveTel.Click += (s, e) => {
                if (_previewMode || !_snap.Connected || !_snap.HookActive) return;
                if (_transport.ReadLiveSensorRegisters(_snap.Sensor))
                {
                    BindSnapshotToUi();
                    SetStatus(L("✓ 已读取实时传感器 SPI 寄存器", "✓ Live sensor SPI registers read"), UiTheme.Accent);
                }
                else SetStatus(L("⚠ 读取实时 SPI 寄存器失败", "⚠ Failed to probe live SPI registers"), UiTheme.Err);
            };
            _cardTel.Controls.Add(_lblSensorRegs);
            _cardTel.Controls.Add(btnReadLiveTel);
            p.Controls.Add(_cardTel);

            _cardDbg = new CardPanel
            {
                Location = new Point(0, 508),
                Size = new Size(CARD_W, 82),
                Visible = false,
                CardTitle = L("寄存器调试器 (SPI Bank/Reg · 仅开发者)", "SPI Register Debugger (Developers Only)"),
                CardSubtitle = L("普通玩家无需操作 · 默认只读保护，避免误写未知寄存器", "Not needed for daily use · Read-only by default")
            };
            _cardDbg.Controls.Add(new Label { Text = "Bank:", Location = new Point(16, 49), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDbgBank = MakeNum(0, 31, 0, 1, new Point(62, 46), 60);
            _cardDbg.Controls.Add(new Label { Text = "Reg(Hex):", Location = new Point(136, 49), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDbgReg = MakeNum(0, 0x7E, 0, 1, new Point(208, 46), 68); _numDbgReg.Hexadecimal = true;
            _cardDbg.Controls.Add(new Label { Text = "Val(Hex):", Location = new Point(290, 49), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDbgVal = MakeNum(0, 0xFF, 0, 1, new Point(358, 46), 68); _numDbgVal.Hexadecimal = true;
            _btnDbgRead  = MakeMiniBtn(L("读取", "Read"), new Point(442, 44), 68);
            _chkDbgUnlockWrite = new CheckBox { Text = L("解锁写入", "Unlock"), Location = new Point(524, 48), AutoSize = true, ForeColor = UiTheme.Warn };
            _btnDbgWrite = MakeMiniBtn(L("写入", "Write"), new Point(614, 44), 68); _btnDbgWrite.Enabled = false;
            _chkDbgUnlockWrite.CheckedChanged += (s, e) => _btnDbgWrite.Enabled = _chkDbgUnlockWrite.Checked && _snap.HookActive;
            _lblDbgOut = new Label { Location = new Point(698, 48), Size = new Size(220, 22), Font = new Font("Consolas", 9.0f), ForeColor = UiTheme.Accent };

            _btnDbgRead.Click += (s, e) => {
                byte v;
                if (_transport.SpiRead((byte)_numDbgBank.Value, (byte)_numDbgReg.Value, out v))
                {
                    _numDbgVal.Value = v;
                    _lblDbgOut.ForeColor = UiTheme.Accent;
                    _lblDbgOut.Text = string.Format("= 0x{0:X2} ({0})", v);
                }
                else { _lblDbgOut.ForeColor = UiTheme.Err; _lblDbgOut.Text = "READ FAIL"; }
            };
            _btnDbgWrite.Click += (s, e) => {
                byte b = (byte)_numDbgBank.Value, r = (byte)_numDbgReg.Value, v = (byte)_numDbgVal.Value;
                if (_transport.SpiWriteVerified(b, r, v))
                {
                    _lblDbgOut.ForeColor = UiTheme.Accent;
                    _lblDbgOut.Text = string.Format("OK -> 0x{0:X2}", v);
                    ReadSnapshotAndBind();
                }
                else { _lblDbgOut.ForeColor = UiTheme.Err; _lblDbgOut.Text = "WRITE FAIL"; }
            };
            _cardDbg.Controls.AddRange(new Control[] { _numDbgBank, _numDbgReg, _numDbgVal, _btnDbgRead, _chkDbgUnlockWrite, _btnDbgWrite, _lblDbgOut });
            p.Controls.Add(_cardDbg);
        }

        // ====================================================================
        // Page 2 · 动态灵敏度与角度微调（升级自绘 SmoothSlider 替换原生 TrackBar）
        // ====================================================================
        void BuildPageDynamic(Panel p)
        {
            p.AutoScroll = true;

            var cAng = new CardPanel
            {
                Location = new Point(0, 0),
                Size = new Size(CARD_W, 124),
                CardTitle = L("传感器角度微调 (Rotation Angle)", "Sensor Rotation Angle"),
                CardSubtitle = L("原生硬件补偿 (-44° ~ +44°) · b5:0x77 / 0x78", "Native hardware compensation (-44° ~ +44°)")
            };
            _cardAngle = cAng;
            _sldAngle = new SmoothSlider
            {
                Location = new Point(16, 52),
                Size = new Size(CARD_W - 252, 50),
                Minimum = -44,
                Maximum = 44,
                Accent = UiTheme.Accent,
                FormatBubble = (v) => (v > 0 ? "+" : "") + v + "°"
            };
            _sldAngle.Markers.Add(new SliderMarker(-44, "-44°", UiTheme.Muted));
            _sldAngle.Markers.Add(new SliderMarker(-15, "-15°", UiTheme.Muted));
            _sldAngle.Markers.Add(new SliderMarker(0, L("0° 垂直基准", "0° Neutral"), UiTheme.Accent));
            _sldAngle.Markers.Add(new SliderMarker(15, "+15°", UiTheme.Muted));
            _sldAngle.Markers.Add(new SliderMarker(44, "+44°", UiTheme.Muted));
            _sldAngle.SetValueImmediate(0);

            _lblAngleVal = new Label
            {
                Text = "0°",
                Location = new Point(CARD_W - 224, 56),
                Size = new Size(80, 34),
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                ForeColor = UiTheme.Accent,
                TextAlign = ContentAlignment.MiddleCenter
            };
            _btnAngleZero = MakeMiniBtn(L("归零 (0°)", "Reset (0°)"), new Point(CARD_W - 134, 58), 118);
            _sldAngle.ValueChanged += (s, e) => { _lblAngleVal.Text = (_sldAngle.Value > 0 ? "+" : "") + _sldAngle.Value + "°"; if (!_loadingUi) MarkDirty(true); };
            _btnAngleZero.Click += (s, e) => _sldAngle.Value = 0;
            cAng.Controls.AddRange(new Control[] { _sldAngle, _lblAngleVal, _btnAngleZero });
            p.Controls.Add(cAng);

            var cDyn = new CardPanel
            {
                Location = new Point(0, 138),
                Size = new Size(CARD_W, 412),
                CardTitle = L("动态灵敏度与自定义曲线", "Dynamic Sensitivity & Custom Curve"),
                CardSubtitle = L("拖拽控制点调整 0.25x – 3.00x 速度倍率", "Drag nodes to adjust 0.25x – 3.00x multiplier")
            };
            _cardDyn = cDyn;
            _chkDynEn = new CheckBox { Text = L("启用动态灵敏度", "Enable Dynamic Sens"), Location = new Point(16, 54), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) };
            cDyn.Controls.Add(new Label { Text = L("曲线模式:", "Curve Mode:"), Location = new Point(206, 56), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbDynMode = new DarkComboBox { Location = new Point(292, 52), Width = 176 };
            _cmbDynMode.Items.AddRange(new object[] { L("0 · 经典 (Classic)", "0 · Classic"), L("1 · 自然 (Natural)", "1 · Natural"), L("2 · 跳跃 (Jump)", "2 · Jump"), L("3 · 自定义 (Custom)", "3 · Custom") });
            _cmbDynMode.SelectedIndex = 3;
            cDyn.Controls.Add(new Label { Text = L("起效阈值 (0-250):", "Threshold (0-250):"), Location = new Point(488, 56), AutoSize = true, ForeColor = UiTheme.Muted });
            _numDynThresh = MakeNum(0, 250, 0, 1, new Point(616, 52), 86);
            _btnCurveFlat = MakeMiniBtn(L("重置 1.00x", "Reset 1.00x"), new Point(CARD_W - 134, 50), 118);
            _btnCurveFlat.Click += (s, e) => { for (int i = 0; i < 5; i++) _curveCanvas.Nodes[i] = 1.0f; _curveCanvas.Invalidate(); };

            _curveCanvas = new CurveCanvas { Location = new Point(16, 94), Size = new Size(CARD_W - 32, 300) };
            _cmbDynMode.SelectedIndexChanged += (s, e) => { _curveCanvas.Interactive = (_cmbDynMode.SelectedIndex == 3); _curveCanvas.Invalidate(); };
            cDyn.Controls.AddRange(new Control[] { _chkDynEn, _cmbDynMode, _numDynThresh, _btnCurveFlat, _curveCanvas });
            p.Controls.Add(cDyn);
        }

        // ====================================================================
        // Page 4 · 8K 实测与灵敏度配对
        // ====================================================================
        void BuildPageLab(Panel p)
        {
            p.AutoScroll = true;

            var cRaw = new CardPanel
            {
                Location = new Point(0, 0),
                Size = new Size(CARD_W, 294),
                CardTitle = L("8000Hz Raw Input 帧间隔 & 抖动实测仪", "8000 Hz Raw Input Timing Lab"),
                CardSubtitle = L("微秒级 QPC · 绿虚线为 125 µs (8K) 标准周期 · 关闭采样零后台开销", "Microsecond QPC · Green dashed line = 125 µs (8K) · Zero idle overhead")
            };
            _cardRaw = cRaw;
            _chkRawMeasure = new CheckBox { Text = L("开启实时采样（勾选后请画圈移动鼠标）", "Enable Live Sampling (swirl mouse in circles)"), Location = new Point(16, 50), AutoSize = true, ForeColor = UiTheme.Accent, Font = new Font("Microsoft YaHei UI", 9.3f, FontStyle.Bold) };
            _chkRawMeasure.CheckedChanged += (s, e) => ToggleRawInput(_chkRawMeasure.Checked || (_chkMatchActive != null && _chkMatchActive.Checked));
            _btnRawReset = MakeMiniBtn(L("清零统计", "Reset Stats"), new Point(CARD_W - 118, 46), 102);
            _btnRawReset.Click += (s, e) => {
                _recentIntervalsHead = 0; _recentIntervalsCount = 0; _peakHz = 0; _totalPackets = 0; _lastQpc = 0;
                _timingGraph.ClearSamples(); RefreshTimingUi();
            };
            _lblRawStats = new Label { Location = new Point(16, 80), Size = new Size(CARD_W - 32, 24), Font = new Font("Consolas", 9.5f, FontStyle.Bold), ForeColor = UiTheme.Text, Text = L("当前: 0 Hz | 峰值: 0 Hz | 平均间隔: - us | 抖动(StdDev): - us | 样本: 0", "Live: 0 Hz | Peak: 0 Hz | Avg: - us | Jitter(StdDev): - us | Samples: 0") };
            _timingGraph = new TimingGraph { Location = new Point(16, 110), Size = new Size(CARD_W - 32, 168) };
            cRaw.Controls.AddRange(new Control[] { _chkRawMeasure, _btnRawReset, _lblRawStats, _timingGraph });
            p.Controls.Add(cRaw);

            BuildSensitivityMatcherCard(p, 308);

            var cBtn = new CardPanel
            {
                Location = new Point(0, 448),
                Size = new Size(CARD_W, 236),
                CardTitle = L("板载按键双层映射（只读视图）", "Onboard Button Bindings (Read-Only)"),
                CardSubtitle = L("标准层与 Hypershift 层当前板载动作码", "Current onboard action codes for Layer 0 & Hypershift")
            };
            _cardBtnsRo = cBtn;
            _lvButtons = new ListView
            {
                Location = new Point(16, 48),
                Size = new Size(CARD_W - 32, 172),
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                OwnerDraw = true,
                BackColor = UiTheme.Bg,
                ForeColor = UiTheme.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            UiTheme.ApplyDarkScrollbars(_lvButtons);
            _lvButtons.Columns.Add(L("按键 ID", "Btn ID"), 96);
            _lvButtons.Columns.Add(L("名称", "Name"), 180);
            _lvButtons.Columns.Add(L("标准层 (Layer 0)", "Standard (Layer 0)"), 360);
            _lvButtons.Columns.Add("Hypershift (Layer 1)", 360);
            _lvButtons.DrawColumnHeader += (s, e) => {
                using (var br = new SolidBrush(UiTheme.Card2)) e.Graphics.FillRectangle(br, e.Bounds);
                using (var pen = new Pen(UiTheme.Border)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                var r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height);
                using (var hf = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold))
                    TextRenderer.DrawText(e.Graphics, e.Header.Text, hf, r, UiTheme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            };
            _lvButtons.DrawSubItem += (s, e) => {
                Color bg = e.Item.Selected ? UiTheme.AccentSoft : ((e.ItemIndex % 2 == 0) ? UiTheme.Bg : Color.FromArgb(13, 20, 34));
                using (var br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
                var r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height);
                if (e.ColumnIndex >= 2)
                {
                    using (var cf = new Font("Consolas", 9f))
                        TextRenderer.DrawText(e.Graphics, e.SubItem.Text, cf, r, UiTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                }
                else
                {
                    TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Font, r, UiTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                }
            };
            cBtn.Controls.Add(_lvButtons);
            p.Controls.Add(cBtn);
        }

        // ====================================================================
        // Page 5 · 固件与更新中心
        // ====================================================================
        void BuildPageFirmware(Panel p)
        {
            p.AutoScroll = true;

            var cCur = new CardPanel
            {
                Location = new Point(0, 0),
                Size = new Size(CARD_W, 126),
                CardTitle = L("当前设备实时固件版本", "Live Device Firmware Version"),
                CardSubtitle = L("每次连接与刷新自动读取硬件真实版本 · 刷入 v1.10.00+ 固件即可支持 16K 异步（兼容旧版 v1.09.00）", "Auto-queried on connect · FW v1.10.00+ unlocks 16K Async (compatible with v1.09.00)")
            };
            _cardFwCur = cCur;
            _lblFwCurBig = new Label { Location = new Point(16, 48), Size = new Size(640, 30), Font = new Font("Segoe UI", 14f, FontStyle.Bold), ForeColor = UiTheme.Accent, Text = L("鼠标固件: 等待检测...", "Mouse FW: Detecting...") };
            _lblFwDongle = new Label { Location = new Point(664, 54), Size = new Size(CARD_W - 680, 22), Font = new Font("Microsoft YaHei UI", 9.2f), ForeColor = UiTheme.Text, TextAlign = ContentAlignment.MiddleRight, Text = L("接收器固件: -", "Dongle FW: -") };
            _lblFwConnHint = new Label { Location = new Point(16, 86), Size = new Size(CARD_W - 32, 24), Font = new Font("Microsoft YaHei UI", 8.8f), ForeColor = UiTheme.Muted, Text = L("连接方式：等待读取...", "Link: Waiting...") };
            cCur.Controls.AddRange(new Control[] { _lblFwCurBig, _lblFwDongle, _lblFwConnHint });
            p.Controls.Add(cCur);

            var cUpd = new CardPanel
            {
                Location = new Point(0, 140),
                Size = new Size(CARD_W, 434),
                CardTitle = L("检查固件更新与版本管理", "Firmware Update & Rollback"),
                CardSubtitle = L("推送完整更新内容，由你自主决定更新或撤销回滚", "Review changelog & verify SHA-256 before flashing or rolling back")
            };
            _cardFwUpd = cUpd;
            cUpd.Controls.Add(new Label { Text = L("更新源 (留空读本地仓库，或填 HTTPS 清单 URL):", "Update Source (leave empty for local patched\\ folder, or enter HTTPS manifest URL):"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Muted });
            _txtManifestUrl = new TextBox
            {
                Location = new Point(16, 70),
                Size = new Size(CARD_W - 318, 28),
                BackColor = UiTheme.Input,
                ForeColor = UiTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f)
            };
            _btnCheckUpdate = MakeMiniBtn(L("检查固件更新", "Check Updates"), new Point(CARD_W - 292, 68), 134);
            _btnCheckUpdate.BackColor = UiTheme.AccentSoft; _btnCheckUpdate.ForeColor = UiTheme.Accent;
            _btnCheckUpdate.FlatAppearance.BorderColor = UiTheme.Accent;
            _btnCheckUpdate.Click += (s, e) => CheckFirmwareUpdates(false);

            _btnOpenOfficial = MakeMiniBtn(L("雷蛇官方页", "Razer Support"), new Point(CARD_W - 150, 68), 134);
            _btnOpenOfficial.Click += (s, e) => {
                string url = (_manifest != null && !string.IsNullOrEmpty(_manifest.OfficialSupportUrl))
                    ? _manifest.OfficialSupportUrl
                    : "https://mysupport.razer.com/app/answers/detail/a_id/20803/";
                try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
            };

            _lblFwCheckResult = new Label { Location = new Point(16, 106), Size = new Size(CARD_W - 32, 22), Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold), ForeColor = UiTheme.Accent, Text = L("正在加载本地固件更新清单...", "Loading local firmware manifest...") };

            cUpd.Controls.Add(new Label { Text = L("可用固件版本:", "Available Releases:"), Location = new Point(16, 140), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbReleases = new DarkComboBox { Location = new Point(140, 136), Width = 540 };
            _cmbReleases.SelectedIndexChanged += (s, e) => ShowSelectedReleaseDetails();

            _lblFwSha = new Label { Location = new Point(692, 140), Size = new Size(CARD_W - 708, 22), Font = new Font("Microsoft YaHei UI", 8.6f), ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleRight };

            _txtChangelog = new TextBox
            {
                Location = new Point(16, 174),
                Size = new Size(CARD_W - 32, 168),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = UiTheme.Bg,
                ForeColor = UiTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9.1f)
            };
            UiTheme.ApplyDarkScrollbars(_txtChangelog);

            int fwGap = 10;
            int fwW = (CARD_W - 32 - fwGap * 3) / 4;

            _btnDoUpdate = new Button
            {
                Text = L("立即更新所选固件", "Flash Selected FW"),
                Location = new Point(16, 356),
                Size = new Size(fwW, 38),
                BackColor = UiTheme.Accent,
                ForeColor = Color.FromArgb(6, 18, 22),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 9.1f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnDoUpdate.FlatAppearance.BorderSize = 0;
            _btnDoUpdate.Click += (s, e) => RunSelectedFirmwareUpdate();

            _btnDoRollback = new Button
            {
                Text = L("撤销更新 · 回滚原厂 v1.04.01", "Rollback to Stock v1.04.01"),
                Location = new Point(16 + (fwW + fwGap), 356),
                Size = new Size(fwW, 38),
                BackColor = UiTheme.WarnSoft,
                ForeColor = UiTheme.Warn,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnDoRollback.FlatAppearance.BorderColor = UiTheme.Warn;
            _btnDoRollback.FlatAppearance.BorderSize = 1;
            _btnDoRollback.Click += (s, e) => RunRollbackToStock();

            // Bug ①：固件页独立「清空板载高级设置」按钮（仅清 8B 持久槽，保留原厂 DPI/回报率/LOD）
            _btnClearPersist = new Button
            {
                Text = L("清空板载高级设置", "Clear Adv. Settings"),
                Location = new Point(16 + 2 * (fwW + fwGap), 356),
                Size = new Size(fwW, 38),
                BackColor = UiTheme.Card2,
                ForeColor = UiTheme.Cyan,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnClearPersist.FlatAppearance.BorderColor = UiTheme.Cyan;
            _btnClearPersist.FlatAppearance.BorderSize = 1;
            _btnClearPersist.Click += (s, e) => RunClearPersistentSensor();

            _btnCleanTemp = new Button
            {
                Text = L("清理更新器残留", "Clean Updater Temp"),
                Location = new Point(16 + 3 * (fwW + fwGap), 356),
                Size = new Size(fwW, 38),
                BackColor = UiTheme.Input,
                ForeColor = UiTheme.Text,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnCleanTemp.FlatAppearance.BorderColor = UiTheme.Border;
            _btnCleanTemp.FlatAppearance.BorderSize = 1;
            _btnCleanTemp.Click += (s, e) => {
                int removed, remaining;
                FirmwareManager.CleanAllUpdaterTempResidue(null, out removed, out remaining);
                if (remaining > 0)
                    SetStatus(L(string.Format("已清理 {0} 项残留，仍有 {1} 项被占用（请先关闭所有更新器窗口后再点一次）。", removed, remaining),
                                string.Format("Cleaned {0} item(s), {1} still locked (close open updater windows and retry).", removed, remaining)), UiTheme.Warn);
                else if (removed > 0)
                    SetStatus(L(string.Format("✓ 已彻底清理 {0} 项更新器只读临时残留，并去除源文件只读属性，现在可正常打开更新器。", removed),
                                string.Format("✓ Cleaned {0} updater temp residue item(s) and cleared read-only flags.", removed)), UiTheme.Accent);
                else
                    SetStatus(L("✓ %TEMP% 无更新器残留，且已清除更新器源文件只读属性。", "✓ No updater temp residue found; source read-only attributes cleared."), UiTheme.Accent);
            };

            _btnReturnPrevStable = new Button
            {
                Text = L("↩ 回到上一正式版固件", "↩ Return to Previous Stable FW"),
                Location = new Point(16, 404),
                Size = new Size(CARD_W - 32, 38),
                BackColor = UiTheme.CyanSoft,
                ForeColor = UiTheme.Cyan,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Visible = false
            };
            _btnReturnPrevStable.FlatAppearance.BorderColor = UiTheme.Cyan;
            _btnReturnPrevStable.FlatAppearance.BorderSize = 1;
            _btnReturnPrevStable.Click += (s, e) => RunReturnToPreviousStable();

            _lblFwFlashWarn = new Label
            {
                Location = new Point(16, 402),
                Size = new Size(CARD_W - 32, 22),
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 8.2f),
                Text = L("提示：回滚前若补丁在线会自动清空板载高级设置槽（原厂 DPI/回报率/LOD 保留），刷写请保持 USB 有线直连 (00E5)。", "Note: Rollback auto-clears the custom advanced slot if patched FW is online (DPI/polling/LOD preserved). Keep USB (00E5) plugged in.")
            };

            cUpd.Controls.AddRange(new Control[] {
                _txtManifestUrl, _btnCheckUpdate, _btnOpenOfficial, _lblFwCheckResult,
                _cmbReleases, _lblFwSha, _txtChangelog, _btnDoUpdate, _btnDoRollback, _btnClearPersist, _btnCleanTemp, _btnReturnPrevStable, _lblFwFlashWarn
            });
            p.Controls.Add(cUpd);
        }

        // ====================================================================
        // Page 6 · 独立「设置」页（双栏零滚轮：PCL2 主题 + 壁纸比例缩放 + 全维度透明度 + 系统加速）
        // ====================================================================
        void BuildPageAppearance(Panel p)
        {
            p.AutoScroll = true;

            // Card 1：PCL2 风格主题色自适应与精选预设（紧凑 186px）
            _cardAppTheme = new CardPanel
            {
                Location = new Point(0, 0),
                Size = new Size(CARD_W, 186),
                CardTitle = L("主题色与 PCL2 自适应", "Theme Color & PCL2 Adaptive"),
                CardSubtitle = L("点一下立刻生效 · 换壁纸自动取色", "Instant live apply · Auto-adapt to wallpaper")
            };
            _tglAutoAccent = new ToggleSwitch { Location = new Point(16, 48), OnColor = UiTheme.Accent };
            _tglAutoAccent.SetCheckedSilent(_prefs.AutoAccentFromBg);
            _tglAutoAccent.CheckedChanged += (s, e) => {
                _prefs.AutoAccentFromBg = _tglAutoAccent.Checked;
                RefreshAdaptiveAccentAndApply(true);
            };
            _cardAppTheme.Controls.Add(_tglAutoAccent);
            _cardAppTheme.Controls.Add(new Label
            {
                Text = L("跟随壁纸自动提取主题色（PCL2 风格）", "Auto-extract theme accent from wallpaper (PCL2 style)"),
                Location = new Point(70, 50),
                AutoSize = true,
                ForeColor = UiTheme.Text,
                Font = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Bold)
            });

            var btnCustomColor = MakeMiniBtn(L("自定义取色...", "Pick Color..."), new Point(CARD_W - 140, 44), 124);
            btnCustomColor.Height = 28;
            btnCustomColor.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCustomColor.Click += (s, e) => {
                using (var cd = new ColorDialog { Color = UiTheme.Accent, FullOpen = true })
                {
                    if (cd.ShowDialog(this) != DialogResult.OK) return;
                    _prefs.AutoAccentFromBg = false;
                    _tglAutoAccent.SetCheckedSilent(false);
                    _prefs.AccentRgb = cd.Color.ToArgb();
                    RefreshAdaptiveAccentAndApply(true);
                }
            };
            _cardAppTheme.Controls.Add(btnCustomColor);

            int swW = (CARD_W - 32 - 36) / 4;
            for (int i = 0; i < 8; i++)
            {
                int idx = i;
                int col = i % 4, row = i / 4;
                var sw = new ThemeSwatchButton
                {
                    Location = new Point(16 + col * (swW + 12), 84 + row * 48),
                    Size = new Size(swW, 40),
                    SwatchColor = UiTheme.PresetColors[i],
                    SwatchName = _zh ? UiTheme.PresetNamesZh[i] : UiTheme.PresetNamesEn[i]
                };
                sw.Click += (s, e) => {
                    _prefs.AutoAccentFromBg = false;
                    _tglAutoAccent.SetCheckedSilent(false);
                    _prefs.AccentRgb = UiTheme.PresetColors[idx].ToArgb();
                    RefreshAdaptiveAccentAndApply(true);
                };
                _themeSwatches[i] = sw;
                _cardAppTheme.Controls.Add(sw);
            }
            p.Controls.Add(_cardAppTheme);

            // 下方双栏（左：自定义壁纸与比例缩放；右：全维度透明度与边框流光）
            int setHalfW = (CARD_W - 16) / 2;

            // Card 2（左栏）：自定义壁纸、3 颗直选比例按钮与构图缩放
            _cardAppBg = new CardPanel
            {
                Location = new Point(0, 198),
                Size = new Size(setHalfW, 290),
                CardTitle = L("自定义壁纸与缩放构图", "Wallpaper & Zoom / Pan"),
                CardSubtitle = L("拖拽实时预览", "Live preview")
            };
            var btnPickBg = MakeMiniBtn(L("选择壁纸图片", "Choose Image"), new Point(16, 48), 124);
            btnPickBg.Height = 30;
            btnPickBg.BackColor = UiTheme.AccentSoft; btnPickBg.ForeColor = UiTheme.Accent; btnPickBg.FlatAppearance.BorderColor = UiTheme.Accent;
            btnPickBg.Click += (s, e) => PickCustomWallpaper();

            var btnClearBg = MakeMiniBtn(L("清除壁纸", "Clear"), new Point(148, 48), 86);
            btnClearBg.Height = 30;
            btnClearBg.Click += (s, e) => ClearCustomWallpaper();

            var btnResetBgTransform = MakeMiniBtn(L("复位 100% 居中", "Reset Zoom"), new Point(242, 48), 116);
            btnResetBgTransform.Height = 30;
            btnResetBgTransform.Click += (s, e) => {
                _prefs.BgZoomPct = 100; _prefs.BgOffsetX = 0; _prefs.BgOffsetY = 0;
                _sldAppZoom.SetValueImmediate(100);
                _sldAppOffX.SetValueImmediate(0);
                _sldAppOffY.SetValueImmediate(0);
                SyncAppearancePageUi();
                RebuildWallpaperCache();
                _prefs.Save();
            };

            _lblAppBgPath = new Label
            {
                Location = new Point(16, 84),
                Size = new Size(setHalfW - 32, 18),
                ForeColor = UiTheme.Muted,
                Font = new Font("Microsoft YaHei UI", 8.0f),
                AutoEllipsis = true,
                Text = ""
            };
            _cardAppBg.Controls.AddRange(new Control[] { btnPickBg, btnClearBg, btnResetBgTransform, _lblAppBgPath });

            // 3 颗直观比例直选按钮（告别反人类下拉框）
            _cardAppBg.Controls.Add(new Label { Text = L("比例模式（一键切换）", "Aspect Ratio Mode"), Location = new Point(16, 108), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) });
            string[] fitLabels = {
                L("填充裁切 (保比例)", "Cover (Ratio)"),
                L("完整显示 (保比例)", "Contain (Ratio)"),
                L("拉伸铺满", "Stretch")
            };
            int fBtnW = (setHalfW - 32 - 12) / 3;
            for (int i = 0; i < 3; i++)
            {
                int modeIdx = i;
                var fb = MakeMiniBtn(fitLabels[i], new Point(16 + i * (fBtnW + 6), 128), fBtnW);
                fb.Height = 30;
                fb.Font = new Font("Microsoft YaHei UI", 8.1f, FontStyle.Bold);
                fb.Click += (s, e) => {
                    _prefs.BgFitMode = modeIdx;
                    SyncAppearancePageUi();
                    RebuildWallpaperCache();
                    _prefs.Save();
                };
                _fitModeBtns[i] = fb;
                _cardAppBg.Controls.Add(fb);
            }

            // 图像缩放滑轨 (50% - 250%)
            _cardAppBg.Controls.Add(new Label { Text = L("图像缩放比例", "Image Zoom"), Location = new Point(16, 170), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.5f) });
            _lblAppZoomVal = new Label { Location = new Point(setHalfW - 110, 170), Size = new Size(94, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 9.0f, FontStyle.Bold) };
            _sldAppZoom = new SmoothSlider { Location = new Point(16, 190), Size = new Size(setHalfW - 32, 26), Minimum = 50, Maximum = 250, Compact = true, Accent = UiTheme.Accent };
            _sldAppZoom.SetValueImmediate(_prefs.BgZoomPct);
            _sldAppZoom.ValueChanged += (s, e) => {
                _prefs.BgZoomPct = _sldAppZoom.Value;
                _lblAppZoomVal.Text = _prefs.BgZoomPct + "%";
                RebuildWallpaperCache();
                _prefs.Save();
            };

            // 水平 / 垂直偏移并排双滑轨
            int subHalf = (setHalfW - 32 - 14) / 2;
            _cardAppBg.Controls.Add(new Label { Text = L("水平位置 (X)", "Pan X"), Location = new Point(16, 226), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) });
            _lblAppOffXVal = new Label { Location = new Point(16 + subHalf - 64, 226), Size = new Size(64, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _sldAppOffX = new SmoothSlider { Location = new Point(16, 246), Size = new Size(subHalf, 24), Minimum = -100, Maximum = 100, Compact = true, Accent = UiTheme.Cyan };
            _sldAppOffX.SetValueImmediate(_prefs.BgOffsetX);
            _sldAppOffX.ValueChanged += (s, e) => {
                _prefs.BgOffsetX = _sldAppOffX.Value;
                _lblAppOffXVal.Text = (_prefs.BgOffsetX > 0 ? "+" : "") + _prefs.BgOffsetX + "%";
                RebuildWallpaperCache();
                _prefs.Save();
            };

            int rxOff = 16 + subHalf + 14;
            _lblAppOffYTitle = new Label { Text = L("垂直位置 (Y)", "Pan Y"), Location = new Point(rxOff, 226), AutoSize = true, ForeColor = UiTheme.Muted, Font = new Font("Microsoft YaHei UI", 8.2f) };
            _lblAppOffYVal = new Label { Location = new Point(rxOff + subHalf - 64, 226), Size = new Size(64, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.4f, FontStyle.Bold) };
            _sldAppOffY = new SmoothSlider { Location = new Point(rxOff, 246), Size = new Size(subHalf, 24), Minimum = -100, Maximum = 100, Compact = true, Accent = UiTheme.Cyan };
            _sldAppOffY.SetValueImmediate(_prefs.BgOffsetY);
            _sldAppOffY.ValueChanged += (s, e) => {
                _prefs.BgOffsetY = _sldAppOffY.Value;
                _lblAppOffYVal.Text = (_prefs.BgOffsetY > 0 ? "+" : "") + _prefs.BgOffsetY + "%";
                RebuildWallpaperCache();
                _prefs.Save();
            };
            _cardAppBg.Controls.AddRange(new Control[] { _lblAppZoomVal, _sldAppZoom, _lblAppOffXVal, _sldAppOffX, _lblAppOffYTitle, _lblAppOffYVal, _sldAppOffY });
            p.Controls.Add(_cardAppBg);

            // Card 3（右栏）：全维度透明度与边框流光（全部 0%-100% 直观百分比）
            int alphaX = setHalfW + 16;
            int alphaW = CARD_W - alphaX;
            _cardAppAlpha = new CardPanel
            {
                Location = new Point(alphaX, 198),
                Size = new Size(alphaW, 290),
                CardTitle = L("透明度与边框精细调节", "Opacity & Border Tuning"),
                CardSubtitle = L("卡片 / 边框 / 选项全可调", "Cards · Borders · Controls")
            };

            // 1. 背景暗化
            _cardAppAlpha.Controls.Add(new Label { Text = L("壁纸暗化遮罩（越高文字越清晰）", "Wallpaper Dimming"), Location = new Point(16, 48), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppDimVal = new Label { Location = new Point(alphaW - 96, 48), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppDim = new SmoothSlider { Location = new Point(16, 66), Size = new Size(alphaW - 32, 22), Minimum = 60, Maximum = 240, Compact = true, Accent = UiTheme.Accent };
            _sldAppDim.SetValueImmediate(_prefs.BgDimAlpha);
            _sldAppDim.ValueChanged += (s, e) => {
                _prefs.BgDimAlpha = _sldAppDim.Value;
                _lblAppDimVal.Text = (int)Math.Round(_prefs.BgDimAlpha * 100.0 / 255.0) + "%";
                RebuildWallpaperCache();
                _prefs.Save();
            };

            // 2. 卡片不透明度
            _cardAppAlpha.Controls.Add(new Label { Text = L("卡片不透明度", "Card Opacity"), Location = new Point(16, 94), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppCardVal = new Label { Location = new Point(alphaW - 96, 94), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppCard = new SmoothSlider { Location = new Point(16, 112), Size = new Size(alphaW - 32, 22), Minimum = 80, Maximum = 255, Compact = true, Accent = UiTheme.Cyan };
            _sldAppCard.SetValueImmediate(_prefs.CardAlpha);
            _sldAppCard.ValueChanged += (s, e) => {
                _prefs.CardAlpha = _sldAppCard.Value;
                _lblAppCardVal.Text = (int)Math.Round(_prefs.CardAlpha * 100.0 / 255.0) + "%";
                UiTheme.CardOpacity = _prefs.CardAlpha;
                InvalidateAllPages();
                _prefs.Save();
            };

            // 3. 边框透明度 (0% ~ 100%)
            _cardAppAlpha.Controls.Add(new Label { Text = L("边框透明度（拉到 0% 隐藏所有边框）", "Border Opacity (0% = Borderless)"), Location = new Point(16, 140), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppBorderAlphaVal = new Label { Location = new Point(alphaW - 96, 140), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppBorderAlpha = new SmoothSlider { Location = new Point(16, 158), Size = new Size(alphaW - 32, 22), Minimum = 0, Maximum = 255, Compact = true, Accent = UiTheme.Accent };
            _sldAppBorderAlpha.SetValueImmediate(_prefs.BorderAlpha);
            _sldAppBorderAlpha.ValueChanged += (s, e) => {
                _prefs.BorderAlpha = _sldAppBorderAlpha.Value;
                _lblAppBorderAlphaVal.Text = (int)Math.Round(_prefs.BorderAlpha * 100.0 / 255.0) + "%";
                UiTheme.BorderAlpha = _prefs.BorderAlpha;
                Invalidate();
                InvalidateAllPages();
                _prefs.Save();
            };

            // 4. 选项 / 控件透明度 (35% ~ 100%)
            _cardAppAlpha.Controls.Add(new Label { Text = L("选项 / 按钮不透明度", "Controls / Options Opacity"), Location = new Point(16, 186), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppCtlAlphaVal = new Label { Location = new Point(alphaW - 96, 186), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Cyan, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppCtlAlpha = new SmoothSlider { Location = new Point(16, 204), Size = new Size(alphaW - 32, 22), Minimum = 90, Maximum = 255, Compact = true, Accent = UiTheme.Cyan };
            _sldAppCtlAlpha.SetValueImmediate(_prefs.ControlAlpha);
            _sldAppCtlAlpha.ValueChanged += (s, e) => {
                _prefs.ControlAlpha = _sldAppCtlAlpha.Value;
                _lblAppCtlAlphaVal.Text = (int)Math.Round(_prefs.ControlAlpha * 100.0 / 255.0) + "%";
                UiTheme.ControlAlpha = _prefs.ControlAlpha;
                InvalidateAllPages();
                _prefs.Save();
            };

            // 5. 边框主题流光染色
            _cardAppAlpha.Controls.Add(new Label { Text = L("边框主题流光染色强度（PCL2 风格）", "Border Theme Tint (PCL2)"), Location = new Point(16, 232), AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Microsoft YaHei UI", 8.3f) });
            _lblAppBorderVal = new Label { Location = new Point(alphaW - 96, 232), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight, ForeColor = UiTheme.Accent, Font = new Font("Consolas", 8.8f, FontStyle.Bold) };
            _sldAppBorder = new SmoothSlider { Location = new Point(16, 250), Size = new Size(alphaW - 32, 22), Minimum = 0, Maximum = 100, Compact = true, Accent = UiTheme.Accent };
            _sldAppBorder.SetValueImmediate(_prefs.BorderTintPct);
            _sldAppBorder.ValueChanged += (s, e) => {
                _prefs.BorderTintPct = _sldAppBorder.Value;
                _lblAppBorderVal.Text = _prefs.BorderTintPct + "%";
                RefreshAdaptiveAccentAndApply(true);
            };

            _cardAppAlpha.Controls.AddRange(new Control[] {
                _lblAppDimVal, _sldAppDim,
                _lblAppCardVal, _sldAppCard,
                _lblAppBorderAlphaVal, _sldAppBorderAlpha,
                _lblAppCtlAlphaVal, _sldAppCtlAlpha,
                _lblAppBorderVal, _sldAppBorder
            });
            p.Controls.Add(_cardAppAlpha);

            // Card 4：Windows 系统竞技设置 & 窗口大小/默认外观重置
            _cardAppSys = new CardPanel
            {
                Location = new Point(0, 500),
                Size = new Size(CARD_W, 126),
                CardTitle = L("Windows 竞技系统设置与重置", "Windows Gaming Settings & Reset"),
                CardSubtitle = L("修改系统设置即刻生效 · 无需重启电脑", "Applies immediately")
            };
            _lblWinEppSys = new Label
            {
                Location = new Point(16, 48),
                Size = new Size(CARD_W - 230, 28),
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                ForeColor = UiTheme.Text
            };
            _btnForceOffEppSys = MakeMiniBtn(L("一键强行关闭加速", "Force Disable Accel"), new Point(CARD_W - 200, 46), 128);
            _btnForceOffEppSys.Height = 28;
            _btnForceOffEppSys.BackColor = UiTheme.ErrSoft;
            _btnForceOffEppSys.ForeColor = UiTheme.Err;
            _btnForceOffEppSys.FlatAppearance.BorderColor = UiTheme.Err;
            _btnForceOffEppSys.Click += (s, e) => SetWindowsPointerPrecision(false);

            _tglWinEppSys = new ToggleSwitch { Location = new Point(CARD_W - 62, 49), OnColor = UiTheme.Err };
            _tglWinEppSys.CheckedChanged += (s, e) => { if (!_loadingUi) SetWindowsPointerPrecision(_tglWinEppSys.Checked); };

            var btnResetWin = MakeMiniBtn(L("重置窗口尺寸 (1220×770)", "Reset Window (1220×770)"), new Point(16, 84), 196);
            btnResetWin.Height = 28;
            btnResetWin.Click += (s, e) => {
                WindowState = FormWindowState.Normal;
                Size = new Size(1220, 770);
                _prefs.WinWidth = 1220; _prefs.WinHeight = 770; _prefs.Save();
                DoResponsiveRelayout();
            };

            var btnResetVisual = MakeMiniBtn(L("一键恢复默认外观与透明度", "Reset Visual Defaults"), new Point(224, 84), 204);
            btnResetVisual.Height = 28;
            btnResetVisual.Click += (s, e) => {
                _prefs.BgDimAlpha = 165; _prefs.CardAlpha = 212; _prefs.BorderAlpha = 215; _prefs.ControlAlpha = 220; _prefs.BorderTintPct = 36;
                _sldAppDim.SetValueImmediate(_prefs.BgDimAlpha);
                _sldAppCard.SetValueImmediate(_prefs.CardAlpha);
                _sldAppBorderAlpha.SetValueImmediate(_prefs.BorderAlpha);
                _sldAppCtlAlpha.SetValueImmediate(_prefs.ControlAlpha);
                _sldAppBorder.SetValueImmediate(_prefs.BorderTintPct);
                UiTheme.CardOpacity = _prefs.CardAlpha;
                UiTheme.BorderAlpha = _prefs.BorderAlpha;
                UiTheme.ControlAlpha = _prefs.ControlAlpha;
                RebuildWallpaperCache();
                RefreshAdaptiveAccentAndApply(true);
                SetStatus(L("✓ 已恢复默认透明度与边框流光设置", "✓ Visual defaults restored"), UiTheme.Accent);
            };

            _cardAppSys.Controls.AddRange(new Control[] { _lblWinEppSys, _btnForceOffEppSys, _tglWinEppSys, btnResetWin, btnResetVisual });
            p.Controls.Add(_cardAppSys);

            SyncAppearancePageUi();
            SyncWindowsEppUi();
        }
    }
}
