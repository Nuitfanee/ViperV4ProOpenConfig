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
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ViperConfig4
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            UiTheme.EnsureAppDarkMode();

            bool selftest = false, preview = false;
            bool zh = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            string exeName = System.IO.Path.GetFileNameWithoutExtension(Application.ExecutablePath);
            if (exeName.EndsWith("_EN", StringComparison.OrdinalIgnoreCase) || exeName.EndsWith("-EN", StringComparison.OrdinalIgnoreCase))
                zh = false;
            string shotDir = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)) selftest = true;
                else if (a.Equals("--preview", StringComparison.OrdinalIgnoreCase)) preview = true;
                else if (a.Equals("--en", StringComparison.OrdinalIgnoreCase)) zh = false;
                else if (a.Equals("--zh", StringComparison.OrdinalIgnoreCase)) zh = true;
                else if (a.Equals("--screenshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) shotDir = args[++i];
            }

            if (selftest) return RunSelfTest(zh);
            if (!string.IsNullOrEmpty(shotDir)) return CaptureScreenshots(shotDir, zh);

            ErrorReporter.InstallGlobalHandlers(zh);
            Application.AddMessageFilter(new WheelGuardFilter());
            Application.Run(new MainForm(preview, zh));
            return 0;
        }

        static int CaptureScreenshots(string dir, bool zh)
        {
            System.IO.Directory.CreateDirectory(dir);
            using (var f = new MainForm(true, zh))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(-3000, -3000);
                f.Show();
                Application.DoEvents();
                for (int i = 0; i < 7; i++)
                {
                    f.SelectTabForCapture(i);
                    Application.DoEvents();
                    using (var bmp = new System.Drawing.Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(System.IO.Path.Combine(dir, "page" + i + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                f.Close();
            }
            return 0;
        }

        static int RunSelfTest(bool zh)
        {
            try
            {
                // 1. 测试轮询率编码/解码
                int[] hzList = new[] { 8000, 4000, 2000, 1000, 500, 250, 125 };
                foreach (int hz in hzList)
                {
                    byte c = ViperTransport.HzToCode(hz);
                    if (c == 0 || ViperTransport.CodeToHz(c) != hz) throw new Exception("Rate codec fail: " + hz);
                }

                // 2. 测试 1-DPI 步进精准保留、50-step 可选取整与 50K 上下限
                if (ViperTransport.NormalizeDpi(1624) != 1624) throw new Exception("1-DPI step precision fail");
                if (ViperTransport.NormalizeDpi(1624, 50) != 1600) throw new Exception("50-DPI step rounding fail");
                if (ViperTransport.NormalizeDpi(1626, 50) != 1650) throw new Exception("50-DPI step rounding up fail");
                if (ViperTransport.NormalizeDpi(60000) != 50000) throw new Exception("DPI max clamp fail");
                if (ViperTransport.NormalizeDpi(50) != 100) throw new Exception("DPI min clamp fail");

                // 3. 测试 CRC XOR 计算
                byte[] pkt = new byte[ViperTransport.REPORT_BYTES];
                pkt[6] = 4; pkt[7] = 11; pkt[8] = 0x86; pkt[9] = 2; pkt[10] = 0; pkt[11] = 0;
                byte expectedXor = (byte)(4 ^ 11 ^ 0x86 ^ 2);
                if (ViperTransport.PacketXor(pkt) != expectedXor) throw new Exception("CRC XOR fail");

                // 4. 测试 .v4p 配置文件无损往返序列化
                var s = new DeviceSnapshot
                {
                    PollingRateHz = 8000, ActiveStage = 2, LodAsymmetric = true, LodLift = 11, LodLand = 3,
                    SleepSeconds = 300, LowBatteryPercent = 30, DynEnabled = true, DynMode = 3, DynThreshold = 15,
                    RotationAngle = -6, HasDongleLeds = true, CustomCurveValid = true
                };
                s.DongleLeds[0] = 1; s.DongleLeds[1] = 2; s.DongleLeds[2] = 3;
                s.Stages.Add(new DpiStage { Index = 1, X = 800, Y = 800 });
                s.Stages.Add(new DpiStage { Index = 2, X = 1600, Y = 1650 });
                for (int i = 0; i < 250; i++) s.CustomCurve[i] = 1.0f + (i / 250.0f) * 0.5f;
                string txt = ViperTransport.SerializeProfile(s);
                var s2 = ViperTransport.ParseProfile(txt);
                if (s2.PollingRateHz != 8000 || s2.Stages.Count != 2 || s2.Stages[1].Y != 1650 ||
                    s2.RotationAngle != -6 || !s2.CustomCurveValid || Math.Abs(s2.CustomCurve[249] - s.CustomCurve[249]) > 0.01f)
                    throw new Exception("Profile roundtrip mismatch");

                // 5. 测试传感器模式识别与落地平滑预设映射
                var t = new SensorTelemetry { Valid = true, ProductId = 0x5A, Reg24_41 = 0x11, Reg24_46 = 0x80, Reg6_57 = 0x64, Reg12_4D = 0x02, Reg24_54 = 0x20 };
                if (!t.ModeSummary(zh).Contains("Mode A")) throw new Exception("Mode A detect fail");
                if (t.LandingPresetIndex() != 0) throw new Exception("Stock landing detect fail");

                // 6. 测试固件版本比较与 Manifest 解析（自包含临时清单，兼容无 patched 目录的干净开源仓库）
                if (FirmwareManager.CompareVersion("1.06.00", "1.05.00") <= 0) throw new Exception("Version compare fail");
                if (FirmwareManager.CompareVersion("1.04.01", "1.04.01") != 0) throw new Exception("Version eq fail");
                string tmpMf = System.IO.Path.GetTempFileName();
                try
                {
                    System.IO.File.WriteAllText(tmpMf,
                        "{\"channel\":\"test\",\"officialStockVersion\":\"1.04.01\"," +
                        "\"releases\":[{\"version\":\"1.06.00\",\"title\":\"v1.06.00\",\"file\":\"a.exe\",\"sha256\":\"00\"}]," +
                        "\"rollback\":{\"targetStockVersion\":\"1.04.01\",\"updaterCompareVersion\":\"1.06.01\",\"title\":\"rb\",\"file\":\"b.exe\",\"sha256\":\"00\"}}");
                    var mf = FirmwareManager.LoadManifest(tmpMf);
                    if (mf.Releases.Count == 0 || mf.Rollback == null) throw new Exception("Manifest load fail");
                }
                finally { try { System.IO.File.Delete(tmpMf); } catch { } }

                // 6b. 测试底部键 (0x60) DPI 判定与低回报率独立帧率防呆规则
                if (!ViperTransport.IsDpiButtonRecord(ViperTransport.GetDefaultButtonRecord(0x60)))
                    throw new Exception("Default 0x60 must be DPI record");
                if (ViperTransport.IsDpiButtonRecord(ViperTransport.GetDefaultButtonRecord(0x01)))
                    throw new Exception("Left click must not be DPI record");
                if (!ViperTransport.IsIndependentFpsAllowed(8000, 3) || !ViperTransport.IsIndependentFpsAllowed(8000, 4))
                    throw new Exception("8K polling should allow 8K/16K FPS");
                if (ViperTransport.IsIndependentFpsAllowed(8000, 1) || ViperTransport.IsIndependentFpsAllowed(8000, 2))
                    throw new Exception("8K polling must block 2K/4K FPS");
                if (ViperTransport.IsIndependentFpsAllowed(1000, 3) || ViperTransport.IsIndependentFpsAllowed(1000, 4) ||
                    ViperTransport.IsIndependentFpsAllowed(4000, 3) || ViperTransport.IsIndependentFpsAllowed(4000, 4))
                    throw new Exception("Polling < 8K must block independent FPS override");
                if (!ViperTransport.IsIndependentFpsAllowed(1000, 0) || !ViperTransport.IsIndependentFpsAllowed(4000, 0))
                    throw new Exception("Auto-follow (0) must always be allowed");
                // 6c. 测试纯只读锁相健康判定 IsLockHealthy (Mode A..D + 16K + 异步失锁)
                if (!ViperTransport.IsLockHealthy(8000, 0x41, 0x11, 0x80, 0x64, 0x02))
                    throw new Exception("Mode A 8K healthy check failed");
                if (!ViperTransport.IsLockHealthy(16000, 0x41, 0x10, 0x80, 0x64, 0x02))
                    throw new Exception("Mode A 16K healthy check failed");
                if (ViperTransport.IsLockHealthy(16000, 0x41, 0x11, 0x80, 0x64, 0x02))
                    throw new Exception("16K must reject 0x11");
                if (!ViperTransport.IsLockHealthy(4000, 0x41, 0x12, 0x00, 0x32, 0x02))
                    throw new Exception("Mode B 4K healthy check failed");
                if (!ViperTransport.IsLockHealthy(2000, 0x41, 0x13, 0x00, 0x19, 0x02))
                    throw new Exception("Mode C 2K healthy check failed");
                if (!ViperTransport.IsLockHealthy(1000, 0x41, 0x14, 0x00, 0x19, 0x02))
                    throw new Exception("Mode D 1K healthy check failed");
                if (ViperTransport.IsLockHealthy(8000, 0x00, 0x11, 0x00, 0x64, 0x01))
                    throw new Exception("Async state must report unhealthy");

                // 6d. 测试正式版 16K 异步 (flags & 0x18 == 0x18) 推导、门禁与版本兼容
                var t16a8k = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x1D, PersistDeadzone = 0x00, PersistLandA = 0x02, PersistLandB = 0x02 };
                ViperTransport.PopulateTelemetryFromPersist(t16a8k, 8000);
                if (t16a8k.Reg24_40 != 0x00 || t16a8k.Reg24_41 != 0x10 || t16a8k.Reg24_46 != 0x00 || t16a8k.Reg6_57 != 0x64 || t16a8k.Reg6_53 != 0x01)
                    throw new Exception("flags=0x18 @ 8000Hz must derive 00 10 00 64 01");
                if (!t16a8k.Is16KAsyncActive || !t16a8k.Persist16KAsync || t16a8k.ActualSensorFps() != 16000)
                    throw new Exception("flags=0x18 @ 8000Hz FPS/status mismatch");
                if (!t16a8k.ModeSummary(zh).Contains(zh ? "16K 异步" : "16K Async"))
                    throw new Exception("ModeSummary must indicate 16K Async");
                var t16a4k = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x1D };
                ViperTransport.PopulateTelemetryFromPersist(t16a4k, 4000);
                if (t16a4k.Reg24_40 != 0x41 || t16a4k.Reg24_41 != 0x12 || t16a4k.Reg6_53 != 0x02 || t16a4k.Is16KAsyncActive)
                    throw new Exception("flags=0x18 @ 4000Hz must stay Mode B");
                string rej;
                if (!ViperTransport.CanEnable16KAsync(8000, true, true, "1.10.00", zh, out rej))
                    throw new Exception("1.10.00 @ 8000Hz must allow 16K Async: " + rej);
                if (ViperTransport.CanEnable16KAsync(4000, true, true, "1.10.00", zh, out rej))
                    throw new Exception("4000Hz must reject 16K Async");
                if (ViperTransport.CanEnable16KAsync(8000, true, true, "1.09.00", zh, out rej))
                    throw new Exception("Legacy 1.09.00 FW must reject 16K Async");
                if (ErrorReporter.APP_VERSION.ToUpperInvariant().Contains("EXP"))
                    throw new Exception("Release candidate APP_VERSION must not contain EXP");

                // 6e. 测试可选「回到上一正式版」通用状态机
                var singleMf = new FirmwareManifest();
                singleMf.Releases.Add(new FirmwareRelease { Version = "1.10.00", FileExists = true, Sha256Valid = true });
                singleMf.Rollback = new FirmwareRelease { Version = "1.04.01", FileExists = true, Sha256Valid = true };
                if (FirmwareManager.PlanReturnToPreviousStable("1.10.00", true, 0x00E5, singleMf, zh).Action != ReturnToPreviousAction.Unavailable)
                    throw new Exception("Single-release manifest must report Unavailable");
                singleMf.Releases.Add(new FirmwareRelease { Version = "1.09.00", FileExists = true, Sha256Valid = true });
                if (FirmwareManager.PlanReturnToPreviousStable("1.10.00", true, 0x00E5, singleMf, zh).Action != ReturnToPreviousAction.FullThreeStep)
                    throw new Exception("Dual-release manifest @ 1.10.00 wired must plan FullThreeStep");
                if (FirmwareManager.PlanReturnToPreviousStable("1.04.01", true, 0x00E5, singleMf, zh).Action != ReturnToPreviousAction.SkipRollbackFlashTarget)
                    throw new Exception("Dual-release manifest @ 1.04.01 wired must plan SkipRollbackFlashTarget");
                if (FirmwareManager.PlanReturnToPreviousStable("1.10.00", true, 0x00E6, singleMf, zh).Action != ReturnToPreviousAction.Blocked)
                    throw new Exception("Wireless 00E6 must be blocked");

                // 7. 测试 UI 窗体构建与诊断报告（离线，不访问 HID）
                using (var f = new MainForm(true, zh))
                {
                    f.CreateControl();
                    string diag = ErrorReporter.BuildDiagnosticBundle("selftest", null);
                    if (!diag.Contains("RateFpsPair") || !diag.Contains("SensorFps"))
                        throw new Exception("Diagnostic bundle missing RateFpsPair/SensorFps");
                }

                Console.WriteLine("SELFTEST PASS ({0})", zh ? "ZH" : "EN");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("SELFTEST FAIL: " + ex);
                return 1;
            }
        }
    }
}
