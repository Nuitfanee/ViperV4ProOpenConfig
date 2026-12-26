// ============================================================================
// ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Author: Qiye-Theideamaker
// Co-author:       loannes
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

[assembly: System.Reflection.AssemblyProduct(ViperConfig4.Program.ProductName)]
[assembly: System.Reflection.AssemblyTitle(ViperConfig4.Program.ProductName)]

namespace ViperConfig4
{
    static class Program
    {
        public const string ProductName = BuildInfo.ClientName;
        public const string Version = BuildInfo.Version;
        public static string ClearPersistCommand
        {
            get { return @".\" + System.IO.Path.GetFileName(Application.ExecutablePath) + " --clear-persist"; }
        }

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            UiTheme.EnsureAppDarkMode();

            bool selftest = false, preview = false, clearPersist = false;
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
                else if (a.Equals("--clear-persist", StringComparison.OrdinalIgnoreCase)) clearPersist = true;
                else if (a.Equals("--en", StringComparison.OrdinalIgnoreCase)) zh = false;
                else if (a.Equals("--zh", StringComparison.OrdinalIgnoreCase)) zh = true;
                else if (a.Equals("--screenshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) shotDir = args[++i];
            }

            if (selftest) return RunSelfTest(zh);
            if (!string.IsNullOrEmpty(shotDir)) return CaptureScreenshots(shotDir, zh);
            if (clearPersist && !preview) return RunClearPersistCli(zh);

            ErrorReporter.InstallGlobalHandlers(zh);
            Application.AddMessageFilter(new WheelGuardFilter());
            Application.Run(new MainForm(preview, zh));
            return 0;
        }

        static int RunClearPersistCli(bool zh)
        {
            string title = ClearPersistCommand;
            try
            {
                var devs = ViperTransport.Discover();
                if (devs == null || devs.Count == 0)
                {
                    string msg = zh
                        ? "未检测到在线的 Razer Viper V4 Pro（00E5/00E6），请先用 USB 线直连电脑或唤醒鼠标后重试。"
                        : "No Razer Viper V4 Pro (00E5/00E6) detected. Connect USB or wake the mouse and retry.";
                    Console.Error.WriteLine(msg);
                    MessageBox.Show(msg, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
                devs.Sort((a, b) => (a.Pid == 0x00E5 ? 0 : 1).CompareTo(b.Pid == 0x00E5 ? 0 : 1));
                for (int i = 0; i < devs.Count; i++)
                {
                    using (var tr = new ViperTransport())
                    {
                        if (!tr.Open(devs[i])) continue;
                        if (tr.ClearPersistentSensor())
                        {
                            string okMsg = zh
                                ? string.Format("✓ 已成功清空 Viper V4 Pro (0x{0:X4}) 板载 8B 高级设置持久槽！\r\n\r\n请立即拔掉 USB 线，并将鼠标底部开关拨至 OFF 断电 ≥ 5 秒后重新开机，即可恢复纯原厂帧同步与默认传感器态。", devs[i].Pid)
                                : string.Format("Cleared onboard 8B persistent slot on Viper V4 Pro (0x{0:X4}).\r\n\r\nUnplug USB and switch bottom power OFF for 5+ seconds to restore stock state.", devs[i].Pid);
                            Console.WriteLine(okMsg);
                            MessageBox.Show(okMsg, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return 0;
                        }
                    }
                }
                string failMsg = zh
                    ? "✗ 清空失败：已检测到设备但鼠标未响应 op=3（可能处于休眠、未刷持久化固件，或被雷云占用）。请退出雷云、插有线并重试。"
                    : "Failed to clear persistent slot (mouse sleeping, stock FW, or Synapse busy).";
                Console.Error.WriteLine(failMsg);
                MessageBox.Show(failMsg, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex.Message);
                MessageBox.Show("ERROR: " + ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 3;
            }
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
                for (int i = 0; i < MainForm.PageCount; i++)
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
                s.Stages.Add(new DpiStage { Index = 2, X = 1601, Y = 1624 });
                for (int i = 0; i < 250; i++) s.CustomCurve[i] = 1.0f + (i / 250.0f) * 0.5f;
                string txt = ViperTransport.SerializeProfile(s);
                var s2 = ViperTransport.ParseProfile(txt);
                if (s2.PollingRateHz != 8000 || s2.Stages.Count != 2 || s2.Stages[1].X != 1601 || s2.Stages[1].Y != 1624 ||
                    s2.RotationAngle != -6 || !s2.CustomCurveValid || Math.Abs(s2.CustomCurve[249] - s.CustomCurve[249]) > 0.01f)
                    throw new Exception("Profile roundtrip mismatch");

                // 5. 测试传感器模式识别与落地平滑预设映射
                var t = new SensorTelemetry { Valid = true, ProductId = 0x5A, Reg24_40 = 0x41, Reg24_41 = 0x11, Reg24_46 = 0x80, Reg6_57 = 0x64, Reg6_53 = 0x02, Reg12_4D = 0x02, Reg24_54 = 0x20 };
                if (ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x41, B24_41 = 0x11, B24_46 = 0x80, B6_57 = 0x64, B6_53 = 0x02 }, zh).Code != "8K_LOCK"
                    || t.ModeSummary(zh).StartsWith("Custom")) throw new Exception("Mode A (8K lock) detect fail");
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

                // 6b. 测试底部键 (0x60) DPI 判定与独立传感器刷新率五档防呆规则（照搬 1.09 + 对齐 v1.13.00 固件实证能力）
                if (!ViperTransport.IsDpiButtonRecord(ViperTransport.GetDefaultButtonRecord(0x60)))
                    throw new Exception("Default 0x60 must be DPI record");
                if (ViperTransport.IsDpiButtonRecord(ViperTransport.GetDefaultButtonRecord(0x01)))
                    throw new Exception("Left click must not be DPI record");
                if (!ViperTransport.IsIndependentFpsAllowed(8000, 3) || !ViperTransport.IsIndependentFpsAllowed(8000, 4))
                    throw new Exception("8K polling should allow 8K/16K FPS");
                if (ViperTransport.IsIndependentFpsAllowed(8000, 1) || ViperTransport.IsIndependentFpsAllowed(8000, 2))
                    throw new Exception("8K polling must block 2K/4K FPS");
                if (ViperTransport.IsIndependentFpsAllowed(4000, 1) || !ViperTransport.IsIndependentFpsAllowed(4000, 2) ||
                    !ViperTransport.IsIndependentFpsAllowed(4000, 3) || !ViperTransport.IsIndependentFpsAllowed(4000, 4))
                    throw new Exception("4K polling must block 2K and allow 4K/8K/16K");
                if (!ViperTransport.IsIndependentFpsAllowed(2000, 1) || !ViperTransport.IsIndependentFpsAllowed(2000, 2) ||
                    !ViperTransport.IsIndependentFpsAllowed(2000, 3) || !ViperTransport.IsIndependentFpsAllowed(2000, 4))
                    throw new Exception("2K polling should allow 2K/4K/8K/16K");
                if (ViperTransport.IsIndependentFpsAllowed(1000, 1) || !ViperTransport.IsIndependentFpsAllowed(1000, 2) ||
                    !ViperTransport.IsIndependentFpsAllowed(1000, 3) || !ViperTransport.IsIndependentFpsAllowed(1000, 4))
                    throw new Exception("1K polling must block 2K (FW v1.13.00 no 1K->2K redirect) and allow 4K/8K/16K");
                if (!ViperTransport.IsIndependentFpsAllowed(1000, 0) || !ViperTransport.IsIndependentFpsAllowed(4000, 0))
                    throw new Exception("Same-tier default (0) must always be allowed");

                string srRej;
                if (!ViperTransport.IsSensorRefreshAllowed(1000, 1000, false, true, true, "1.13.00", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(1000, 2000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(1000, 4000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(1000, 8000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(1000, 16000, false, true, true, "1.13.00", zh, out srRej))
                    throw new Exception("1000Hz wireless sensor refresh matrix fail: " + srRej);
                if (ViperTransport.IsSensorRefreshAllowed(2000, 1000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(2000, 2000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(2000, 4000, false, true, true, "1.13.00", zh, out srRej))
                    throw new Exception("2000Hz wireless sensor refresh matrix fail: " + srRej);
                if (ViperTransport.IsSensorRefreshAllowed(4000, 1000, false, true, true, "1.13.00", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(4000, 2000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(4000, 4000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(4000, 8000, false, true, true, "1.13.00", zh, out srRej))
                    throw new Exception("4000Hz wireless sensor refresh matrix fail: " + srRej);
                if (ViperTransport.IsSensorRefreshAllowed(8000, 1000, false, true, true, "1.13.00", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(8000, 2000, false, true, true, "1.13.00", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(8000, 4000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(8000, 8000, false, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(8000, 16000, false, true, true, "1.13.00", zh, out srRej))
                    throw new Exception("8000Hz wireless sensor refresh matrix fail: " + srRej);
                if (ViperTransport.IsSensorRefreshAllowed(2000, 1000, true, true, true, "1.13.00", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(2000, 2000, true, true, true, "1.13.00", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(2000, 4000, true, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(1000, 8000, true, true, true, "1.13.00", zh, out srRej) ||
                    !ViperTransport.IsSensorRefreshAllowed(1000, 16000, true, true, true, "1.13.00", zh, out srRej))
                    throw new Exception("Wired 00E5 sensor refresh matrix fail: " + srRej);
                if (!ViperTransport.IsSensorRefreshAllowed(4000, 4000, false, false, false, "1.04.01", zh, out srRej) ||
                    ViperTransport.IsSensorRefreshAllowed(4000, 8000, false, false, false, "1.04.01", zh, out srRej))
                    throw new Exception("Stock FW must allow same-tier only");

                byte wOv; bool w16;
                // 同档统一写 fpsOverride=0（含 1000+1K, 2000+2K, 4000+4K, 8000+8K 与有线 8K）
                ViperTransport.ResolveSensorWriteParams(1000, 1000, false, out wOv, out w16);
                if (wOv != 0 || w16) throw new Exception("1K+1K must resolve to ov=0, oc16k=false");
                ViperTransport.ResolveSensorWriteParams(2000, 2000, false, out wOv, out w16);
                if (wOv != 0 || w16) throw new Exception("2K+2K must resolve to ov=0, oc16k=false");
                ViperTransport.ResolveSensorWriteParams(4000, 4000, false, out wOv, out w16);
                if (wOv != 0 || w16) throw new Exception("4K+4K must resolve to ov=0, oc16k=false");
                ViperTransport.ResolveSensorWriteParams(8000, 8000, false, out wOv, out w16);
                if (wOv != 0 || w16) throw new Exception("8K+8K must resolve to ov=0, oc16k=false");
                ViperTransport.ResolveSensorWriteParams(1000, 8000, true, out wOv, out w16);
                if (wOv != 0 || w16) throw new Exception("Wired 1K+8K must resolve to ov=0, oc16k=false");
                // 高于同档写对应 fpsOverride
                ViperTransport.ResolveSensorWriteParams(2000, 4000, false, out wOv, out w16);
                if (wOv != 2 || w16) throw new Exception("2K+4K must resolve to ov=2, oc16k=false");
                ViperTransport.ResolveSensorWriteParams(1000, 8000, false, out wOv, out w16);
                if (wOv != 3 || w16) throw new Exception("1K+8K must resolve to ov=3, oc16k=false");
                ViperTransport.ResolveSensorWriteParams(4000, 16000, false, out wOv, out w16);
                if (wOv != 4 || !w16) throw new Exception("4K+16K must resolve to ov=4, oc16k=true");
                ViperTransport.ResolveSensorWriteParams(8000, 16000, false, out wOv, out w16);
                if (wOv != 0 || !w16) throw new Exception("8K+16K must resolve to ov=0, oc16k=true");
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

                // 6d. 测试 v1.13.00 全五档帧同步/异步推导、分级固件门禁、统一寄存器判定与迁移清槽
                var t16a8k = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x1D, PersistDeadzone = 0x00, PersistLandA = 0x02, PersistLandB = 0x02 };
                ViperTransport.PopulateTelemetryFromPersist(t16a8k, 8000, "1.13.00", false);
                if (t16a8k.Reg24_40 != 0x00 || t16a8k.Reg24_41 != 0x10 || t16a8k.Reg24_46 != 0x00 || t16a8k.Reg6_57 != 0x64 || t16a8k.Reg6_53 != 0x01)
                    throw new Exception("flags=0x18 @ 8000Hz must derive 00 10 00 64 01");
                if (!t16a8k.Is16KAsyncActive || !t16a8k.Persist16KAsync || t16a8k.ActualSensorFps() != 16000)
                    throw new Exception("flags=0x18 @ 8000Hz FPS/status mismatch");
                if (!t16a8k.ModeSummary(zh).Contains(zh ? "16K 异步" : "16K Async"))
                    throw new Exception("ModeSummary must indicate 16K Async");

                // v1.13.00 新固件在 4K/2K/1K 下的异步推导
                var t4kAsync = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15 };
                ViperTransport.PopulateTelemetryFromPersist(t4kAsync, 4000, "1.13.00", false);
                if (t4kAsync.Reg24_40 != 0x00 || t4kAsync.Reg24_41 != 0x12 || t4kAsync.Reg6_57 != 0x32 || t4kAsync.Reg6_53 != 0x01)
                    throw new Exception("v1.13.00 @ 4000Hz FS=OFF must derive 00 12 00 32 01");
                var t2kAsync = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15 };
                ViperTransport.PopulateTelemetryFromPersist(t2kAsync, 2000, "1.13.00", false);
                if (t2kAsync.Reg24_40 != 0x00 || t2kAsync.Reg24_41 != 0x13 || t2kAsync.Reg6_57 != 0x19 || t2kAsync.Reg6_53 != 0x01)
                    throw new Exception("v1.13.00 @ 2000Hz FS=OFF must derive 00 13 00 19 01");
                var t1kAsync = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15 };
                ViperTransport.PopulateTelemetryFromPersist(t1kAsync, 1000, "1.13.00", false);
                if (t1kAsync.Reg24_40 != 0x00 || t1kAsync.Reg24_41 != 0x14 || t1kAsync.Reg6_57 != 0x19 || t1kAsync.Reg6_53 != 0x01)
                    throw new Exception("v1.13.00 @ 1000Hz FS=OFF must derive 00 14 00 19 01");

                // 旧固件 1.09.00 在 4K 下维持原厂锁相推导
                var tOld4k = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15 };
                ViperTransport.PopulateTelemetryFromPersist(tOld4k, 4000, "1.09.00", false);
                if (tOld4k.Reg24_40 != 0x41 || tOld4k.Reg24_41 != 0x12 || tOld4k.Reg6_53 != 0x02)
                    throw new Exception("Legacy 1.09.00 @ 4000Hz must stay Mode B locked");

                // 统一实时寄存器分类器全态校验（含带实际 USB 回报率的组合描述，严禁误把低回报率+16K 写成 8K+16K）
                var r16Async = new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x10, B24_46 = 0x00, B6_57 = 0x64, B6_53 = 0x01 };
                var c16NoHz = ViperTransport.ClassifyLiveRegs(r16Async, zh);
                if (c16NoHz.Code != "16K_ASYNC" || c16NoHz.Label.Contains("8K"))
                    throw new Exception("ClassifyLiveRegs 16K_ASYNC without pollingHz must not hardcode 8K: " + c16NoHz.Label);
                var c4k16Async = ViperTransport.ClassifyLiveRegs(r16Async, zh, 4000);
                if (c4k16Async.Code != "16K_ASYNC" || !c4k16Async.Label.Contains("4000 Hz") || !c4k16Async.Label.Contains("16K") || c4k16Async.Label.Contains("8K"))
                    throw new Exception("ClassifyLiveRegs 4000Hz + 16K async label mismatch: " + c4k16Async.Label);
                var c1k8kLock = ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x41, B24_41 = 0x11, B24_46 = 0x80, B6_57 = 0x64, B6_53 = 0x02 }, zh, 1000);
                if (c1k8kLock.Code != "8K_LOCK" || !c1k8kLock.Label.Contains("1000 Hz") || !c1k8kLock.Label.Contains("8K"))
                    throw new Exception("ClassifyLiveRegs 1000Hz + 8K lock label mismatch: " + c1k8kLock.Label);
                var c2k4kAsync = ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x12, B24_46 = 0x00, B6_57 = 0x32, B6_53 = 0x01 }, zh, 2000);
                if (c2k4kAsync.Code != "4K_ASYNC" || !c2k4kAsync.Label.Contains("2000 Hz") || !c2k4kAsync.Label.Contains("4K"))
                    throw new Exception("ClassifyLiveRegs 2000Hz + 4K async label mismatch: " + c2k4kAsync.Label);
                if (ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x13, B24_46 = 0x00, B6_57 = 0x19, B6_53 = 0x01 }, zh).Code != "2K_ASYNC")
                    throw new Exception("ClassifyLiveRegs 2K_ASYNC fail");
                if (ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x14, B24_46 = 0x00, B6_57 = 0x19, B6_53 = 0x01 }, zh).Code != "1K_ASYNC")
                    throw new Exception("ClassifyLiveRegs 1K_ASYNC fail");
                if (ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x41, B24_41 = 0x14, B24_46 = 0x00, B6_57 = 0x0D, B6_53 = 0x02 }, zh).Code != "1K_LP_MODE_E")
                    throw new Exception("ClassifyLiveRegs 1K_LP_MODE_E fail");

                // 分级固件门禁校验
                string rej;
                if (!ViperTransport.CanDisableFrameSync(1000, false, true, true, "1.13.00", zh, out rej) ||
                    !ViperTransport.CanDisableFrameSync(2000, false, true, true, "1.13.00", zh, out rej) ||
                    !ViperTransport.CanDisableFrameSync(4000, false, true, true, "1.13.00", zh, out rej) ||
                    !ViperTransport.CanDisableFrameSync(8000, false, true, true, "1.13.00", zh, out rej) ||
                    !ViperTransport.CanDisableFrameSync(8000, true, true, true, "1.13.00", zh, out rej))
                    throw new Exception("v1.13.00 must allow Frame Sync OFF at all 5 tiers: " + rej);
                if (ViperTransport.CanDisableFrameSync(4000, false, true, true, "1.09.00", zh, out rej))
                    throw new Exception("Legacy 1.09.00 must block 4K Frame Sync OFF");
                if (ViperTransport.CanDisableFrameSync(4000, false, true, true, "1.09.90", zh, out rej))
                    throw new Exception("1.09.90 must block 4K Frame Sync OFF");
                if (ViperTransport.CanEnable16KAsync(8000, true, true, "1.09.00", zh, out rej))
                    throw new Exception("Legacy 1.09.00 must block 16K Async");
                if (ErrorReporter.APP_VERSION != "v" + typeof(Program).Assembly.GetName().Version.ToString(3))
                    throw new Exception("Unexpected APP_VERSION: " + ErrorReporter.APP_VERSION);

                // 6d-2. 低回报率 + 独立传感器刷新率（4K / 8K / 16K）推导、门禁与升级迁移放行
                var t2k4kLock = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x05, PersistFpsOverride = 2 };
                ViperTransport.PopulateTelemetryFromPersist(t2k4kLock, 2000, "1.13.00", false);
                if (t2k4kLock.Reg24_40 != 0x41 || t2k4kLock.Reg24_41 != 0x12 || t2k4kLock.Reg6_57 != 0x32 || t2k4kLock.Reg6_53 != 0x02)
                    throw new Exception("2000Hz + 4K (FS=ON) must derive 41 12 00 32 02");
                var t2k4kAsync = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15, PersistFpsOverride = 2 };
                ViperTransport.PopulateTelemetryFromPersist(t2k4kAsync, 2000, "1.13.00", false);
                if (t2k4kAsync.Reg24_40 != 0x00 || t2k4kAsync.Reg24_41 != 0x12 || t2k4kAsync.Reg6_57 != 0x32 || t2k4kAsync.Reg6_53 != 0x01)
                    throw new Exception("2000Hz + 4K (FS=OFF) must derive 00 12 00 32 01");
                var t1k8kAsync = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15, PersistFpsOverride = 3 };
                ViperTransport.PopulateTelemetryFromPersist(t1k8kAsync, 1000, "1.13.00", false);
                if (t1k8kAsync.Reg24_40 != 0x00 || t1k8kAsync.Reg24_41 != 0x11 || t1k8kAsync.Reg6_57 != 0x64 || t1k8kAsync.Reg6_53 != 0x01)
                    throw new Exception("1000Hz + 8K (FS=OFF) must derive 00 11 00 64 01");
                var t1kOv1Noop = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x05, PersistFpsOverride = 1 };
                ViperTransport.PopulateTelemetryFromPersist(t1kOv1Noop, 1000, "1.13.00", false);
                if (t1kOv1Noop.Reg24_41 != 0x14 || t1kOv1Noop.Reg6_57 != 0x19)
                    throw new Exception("1000Hz + fpsOverride=1 must stay Mode D (0x14) matching FW No-Op");
                var t4k16Lock = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x0D, PersistFpsOverride = 4 };
                ViperTransport.PopulateTelemetryFromPersist(t4k16Lock, 4000, "1.13.00", false);
                if (t4k16Lock.Reg24_40 != 0x41 || t4k16Lock.Reg24_41 != 0x10 || t4k16Lock.Reg24_46 != 0x80 || t4k16Lock.Reg6_57 != 0x64 || t4k16Lock.Reg6_53 != 0x02)
                    throw new Exception("v1.13.01 @ 4000Hz + 16K (FS=ON) must derive 41 10 80 64 02");
                var t4k16Async = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x1D, PersistFpsOverride = 4 };
                ViperTransport.PopulateTelemetryFromPersist(t4k16Async, 4000, "1.13.00", false);
                if (t4k16Async.Reg24_40 != 0x00 || t4k16Async.Reg24_41 != 0x10 || t4k16Async.Reg24_46 != 0x00 || t4k16Async.Reg6_57 != 0x64 || t4k16Async.Reg6_53 != 0x01 || !t4k16Async.Is16KAsyncActive)
                    throw new Exception("v1.13.01 @ 4000Hz + 16K (FS=OFF) must derive 00 10 00 64 01");
                if (!ViperTransport.CanDisableFrameSync(1000, true, true, true, "1.13.00", zh, out rej) ||
                    !ViperTransport.CanDisableFrameSync(2000, true, true, true, "1.13.00", zh, out rej) ||
                    !ViperTransport.CanDisableFrameSync(4000, true, true, true, "1.13.00", zh, out rej))
                    throw new Exception("v1.13.00 FW must allow low polling + 16K Frame Sync OFF: " + rej);
                if (ViperTransport.CanDisableFrameSync(4000, true, true, true, "1.09.00", zh, out rej))
                    throw new Exception("Legacy 1.09.00 must block low polling + 16K Frame Sync OFF");

                // 升级安全迁移判定（放行合法独立刷新率组合 4K/8K/16K，继续拦截版本变更与非法倒挂/冲突残留）
                var migSnap = new DeviceSnapshot { Connected = true, HookActive = true, FirmwareVersion = "1.13.00", PollingRateHz = 4000 };
                migSnap.Sensor = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x1D, PersistDeadzone = 0x00, PersistLandA = 0x02, PersistLandB = 0x02, PersistFpsOverride = 3 }; // 4K 下 fpsOverride=3 与 oc16k 冲突
                var migVer = ViperTransport.PlanFirmwareMigration("1.12.02", "1.13.00", migSnap, zh);
                if (!migVer.NeedCleanAndRewrite || migVer.Deadzone != 0x00)
                    throw new Exception("Version change 1.12.02->1.13.00 must trigger migration clean & rewrite");
                var migHaz = ViperTransport.PlanFirmwareMigration("", "1.13.00", migSnap, zh);
                if (!migHaz.NeedCleanAndRewrite)
                    throw new Exception("Conflicting fpsOverride=3 + oc16k hazard must trigger migration clean");
                var badInvertedSnap = new DeviceSnapshot { Connected = true, HookActive = true, FirmwareVersion = "1.13.00", PollingRateHz = 8000 };
                badInvertedSnap.Sensor = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x05, PersistFpsOverride = 2 };
                if (!ViperTransport.PlanFirmwareMigration("", "1.13.00", badInvertedSnap, zh).NeedCleanAndRewrite)
                    throw new Exception("Inverted 8K polling + fpsOverride=2 must trigger hazard clean");
                var legal1k8kSnap = new DeviceSnapshot { Connected = true, HookActive = true, FirmwareVersion = "1.13.00", PollingRateHz = 1000 };
                legal1k8kSnap.Sensor = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15, PersistFpsOverride = 3 };
                if (ViperTransport.PlanFirmwareMigration("", "1.13.00", legal1k8kSnap, zh).NeedCleanAndRewrite)
                    throw new Exception("Legal 1K + 8K (fpsOverride=3, oc16k=0) must pass migration check");
                var legal2k4kSnap = new DeviceSnapshot { Connected = true, HookActive = true, FirmwareVersion = "1.13.00", PollingRateHz = 2000 };
                legal2k4kSnap.Sensor = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x15, PersistFpsOverride = 2 };
                if (ViperTransport.PlanFirmwareMigration("", "1.13.00", legal2k4kSnap, zh).NeedCleanAndRewrite)
                    throw new Exception("Legal 2K + 4K (fpsOverride=2, oc16k=0) must pass migration check");
                var legalLow16Snap = new DeviceSnapshot { Connected = true, HookActive = true, FirmwareVersion = "1.13.00", PollingRateHz = 4000 };
                legalLow16Snap.Sensor = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x1D, PersistFpsOverride = 4 };
                if (ViperTransport.PlanFirmwareMigration("1.13.00", "1.13.00", legalLow16Snap, zh).NeedCleanAndRewrite)
                    throw new Exception("Legal low-rate 16K (fpsOverride=4 + oc16k) must pass migration check");
                if (ViperTransport.PlanFirmwareMigration("", "1.13.00", legalLow16Snap, zh).NeedCleanAndRewrite)
                    throw new Exception("First-connect legal low-rate 16K (fpsOverride=4 + oc16k) must not trigger hazard clean");
                var cleanSnap = new DeviceSnapshot { Connected = true, HookActive = true, FirmwareVersion = "1.13.00", PollingRateHz = 8000 };
                cleanSnap.Sensor = new SensorTelemetry { Valid = true, PersistSupported = true, PersistActive = true, PersistFlags = 0x18, PersistFpsOverride = 0 };
                if (ViperTransport.PlanFirmwareMigration("1.13.00", "1.13.00", cleanSnap, zh).NeedCleanAndRewrite)
                    throw new Exception("Same version clean slot must not trigger migration");

                // 键盘可聚焦自救断言
                using (var tglTest = new UiCheck())
                {
                    if (!tglTest.TabStop) throw new Exception("UiCheck must have TabStop=true for keyboard recovery");
                }

                // 6e. 测试可选「回到上一正式版」通用状态机
                var singleMf = new FirmwareManifest();
                singleMf.Releases.Add(new FirmwareRelease { Version = "1.13.00", FileExists = true, Sha256Valid = true });
                singleMf.Rollback = new FirmwareRelease { Version = "1.04.01", FileExists = true, Sha256Valid = true };
                if (FirmwareManager.PlanReturnToPreviousStable("1.13.00", true, 0x00E5, singleMf, zh).Action != ReturnToPreviousAction.Unavailable)
                    throw new Exception("Single-release manifest must report Unavailable");
                singleMf.Releases.Add(new FirmwareRelease { Version = "1.09.00", FileExists = true, Sha256Valid = true });
                if (FirmwareManager.PlanReturnToPreviousStable("1.13.00", true, 0x00E5, singleMf, zh).Action != ReturnToPreviousAction.FullThreeStep)
                    throw new Exception("Dual-release manifest @ 1.13.00 wired must plan FullThreeStep");
                if (FirmwareManager.PlanReturnToPreviousStable("1.04.01", true, 0x00E5, singleMf, zh).Action != ReturnToPreviousAction.SkipRollbackFlashTarget)
                    throw new Exception("Dual-release manifest @ 1.04.01 wired must plan SkipRollbackFlashTarget");
                if (FirmwareManager.PlanReturnToPreviousStable("1.13.00", true, 0x00E6, singleMf, zh).Action != ReturnToPreviousAction.Blocked)
                    throw new Exception("Wireless 00E6 must be blocked");

                // 7. 离线检查雷云 XML 宏转换，不启用宏引擎。
                int skipped;
                var macros = MacroEngine.ParseAuto("<Macro><Name>Test</Name><MacroEvents>" +
                    "<MacroEvent><KeyEvent><Makecode>30</Makecode><State>0</State></KeyEvent><Delay>0.05</Delay></MacroEvent>" +
                    "<MacroEvent><KeyEvent><Makecode>30</Makecode><State>1</State></KeyEvent></MacroEvent>" +
                    "<MacroEvent><MouseMovement /></MacroEvent></MacroEvents></Macro>", "test", out skipped);
                if (macros.Count != 1 || skipped != 1 || macros[0].Steps.Count != 3 ||
                    macros[0].Steps[0].Kind != MacroStepKind.KeyDown || macros[0].Steps[0].VkCode != 0x41 ||
                    macros[0].Steps[1].DelayMs != 50 || macros[0].Steps[2].Kind != MacroStepKind.KeyUp)
                    throw new Exception("Synapse macro import mismatch");

                // 8. 测试 UI 窗体构建与诊断报告（离线，不访问 HID）
                using (var f = new MainForm(true, zh))
                {
                    f.CreateControl();
                    f.CheckPreviewRateSelection();
                    string diag = ErrorReporter.BuildDiagnosticBundle("selftest", null);
                    if (!diag.Contains("RateFpsPair") || !diag.Contains("SensorFps"))
                        throw new Exception("Diagnostic bundle missing RateFpsPair/SensorFps");
                }

                Console.WriteLine("SELFTEST PASS ({0}) | APP={1}", zh ? "ZH" : "EN", ErrorReporter.APP_VERSION);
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
