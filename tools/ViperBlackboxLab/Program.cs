using System;
using System.Collections.Generic;
using System.IO;
using ViperConfig4;

namespace ViperBlackboxLab
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].Trim().ToLowerInvariant();
                if (cmd == "--self-test" && args.Length >= 2)
                    return RunStage1SelfTest(args[1]);
                if (cmd == "--verify-catalog" && args.Length >= 2)
                    return RunVerifyCatalog(args[1]);
                if (cmd == "--probe")
                    return RunProbeOnly();
                if (cmd == "--recovery-guide")
                {
                    Console.WriteLine(BootloaderProbe.GetBrickRecoveryGuide());
                    return 0;
                }
                if (cmd == "--compare" && args.Length >= 3)
                {
                    var a = ReportAndCompare.LoadSummaryJson(args[1]);
                    var b = ReportAndCompare.LoadSummaryJson(args[2]);
                    List<string> warns;
                    Console.WriteLine(ReportAndCompare.BuildAbComparisonReport(a, b, out warns));
                    return 0;
                }
            }

#if WINDOWS_DESKTOP
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            System.Windows.Forms.Application.Run(new LabMainForm());
            return 0;
#else
            Console.WriteLine("ViperBlackboxLab Stage 2 Core/CLI");
            Console.WriteLine("Usage:");
            Console.WriteLine("  ViperBlackboxLab --self-test <stock_v1.04.01_updater.exe>");
            Console.WriteLine("  ViperBlackboxLab --verify-catalog <stock_v1.04.01_updater.exe>");
            Console.WriteLine("  ViperBlackboxLab --probe");
            Console.WriteLine("  ViperBlackboxLab --recovery-guide");
            Console.WriteLine("  ViperBlackboxLab --compare <summaryA.json> <summaryB.json>");
            return 0;
#endif
        }

        static int RunProbeOnly()
        {
            Console.WriteLine("=== Read-Only Razer HID & 110E Bootloader Probe ===");
            var devs = BootloaderProbe.ProbeAllRazerHidDevices();
            Console.WriteLine("Detected VID_1532 HID interfaces: " + devs.Count);
            foreach (var d in devs) Console.WriteLine("  " + d.Describe());
            return 0;
        }

        static int RunVerifyCatalog(string stockExe)
        {
            var cat = FirmwareRecipes.CreateCatalog();
            FirmwareRecipes.BuildAndVerifyCatalog(stockExe, cat);
            int pass = 0;
            foreach (var c in cat)
            {
                bool ok = c.Status == FirmwareVerifyStatus.Verified;
                if (ok) pass++;
                Console.WriteLine("  [{0,-16}] {1,-12} | expected={2} | actual={3} | pre110E={4}",
                    c.Status, c.VersionId,
                    c.ExpectedSuit2Sha256.Length >= 12 ? c.ExpectedSuit2Sha256.Substring(0, 12) : "-",
                    c.ActualSuit2Sha256.Length >= 12 ? c.ActualSuit2Sha256.Substring(0, 12) : "-",
                    c.AllowedBefore110EVerified ? "ALLOW" : "LOCKED");
            }
            Console.WriteLine("Catalog verified: {0}/{1}", pass, cat.Count);
            return pass == cat.Count ? 0 : 2;
        }

        /// <summary>
        /// 阶段 1 全链路离线自检：
        /// 1) 重建 9 个历史版本并强制逐字节比对 Ground-Truth SHA-256；
        /// 2) 校验 110E 未验证前的安全门控（仅放行 1.04.01 与 1.09.00）及 00E5->110E->00E5 解锁状态机；
        /// 3) 校验 Mismatch / 无真值版本的硬禁止刷写机制；
        /// 4) 校验动态比较版本重打包（从 1.12.02 刷回 1.09.00 -> DevFWVer2=1.99.00）；
        /// 5) 校验跳点检测器（±255 撕裂、相邻帧突变、下一帧反向回弹、正常快甩零误报、CSV 重分析、A/B 对比与配置告警）。
        /// </summary>
        static int RunStage1SelfTest(string stockExe)
        {
            Console.WriteLine("=== [1/5] Historical Firmware Catalog Exact Ground-Truth Verification ===");
            var cat = FirmwareRecipes.CreateCatalog();
            FirmwareRecipes.BuildAndVerifyCatalog(stockExe, cat);
            int verifiedCnt = 0;
            foreach (var c in cat)
            {
                Console.WriteLine("  {0,-13} | {1,-8} | SHA256={2} | pre110E={3}",
                    c.VersionId, c.Status, c.ActualSuit2Sha256, c.AllowedBefore110EVerified ? "ALLOW" : "LOCKED");
                if (c.Status == FirmwareVerifyStatus.Verified) verifiedCnt++;
                else Console.WriteLine("    !! " + c.StatusMessage);
            }
            if (verifiedCnt != cat.Count)
            {
                Console.WriteLine("FAIL: Not all catalog versions matched ground truth ({0}/{1})", verifiedCnt, cat.Count);
                return 1;
            }

            Console.WriteLine("\n=== [2/5] Pre-110E Safety Gate & 00E5->110E->00E5 Tracker Test ===");
            var emptyProof = new BootloaderVerifyProof { Verified = false };
            foreach (var c in cat)
            {
                string reason;
                bool can = FirmwareRecipes.CanFlash(c, emptyProof, out reason);
                bool expect = (c.VersionId == "1.04.01" || c.VersionId == "1.09.00");
                if (can != expect) throw new Exception("Safety gate bug on " + c.VersionId);
            }
            Console.WriteLine("  Pre-110E safety gate OK: ONLY 1.04.01 and 1.09.00 allowed; all other 7 versions blocked.");

            // 验证 Mismatch 强制标红禁刷（即使 110E 已解锁也不允许刷写！）
            var badItem = new FirmwareCatalogItem {
                VersionId = "9.99.99", BuiltSuit2 = new byte[942080],
                Status = FirmwareVerifyStatus.MismatchBlocked, AllowedBefore110EVerified = true
            };
            var tracker = new BootloaderVerifyTracker();
            BootloaderVerifyProof proof;
            tracker.FeedSnapshot(new List<RazerHidProbeInfo> {
                new RazerHidProbeInfo { Kind = RazerDeviceKind.WiredMouse00E5, ProductId = 0x00E5, DevicePath = @"\\?\hid#vid_1532&pid_00e5#test" }
            }, out proof);
            if (tracker.Phase != BlVerifyPhase.SawNormal00E5) throw new Exception("Tracker phase 1 fail");
            tracker.FeedSnapshot(new List<RazerHidProbeInfo> {
                new RazerHidProbeInfo { Kind = RazerDeviceKind.Bootloader110E, ProductId = 0x110E, BcdDevice = 0x00E5, DevicePath = @"\\?\hid#vid_1532&pid_110e#test" }
            }, out proof);
            if (tracker.Phase != BlVerifyPhase.SawBootloader110E) throw new Exception("Tracker phase 2 fail");
            bool done = tracker.FeedSnapshot(new List<RazerHidProbeInfo> {
                new RazerHidProbeInfo { Kind = RazerDeviceKind.WiredMouse00E5, ProductId = 0x00E5, DevicePath = @"\\?\hid#vid_1532&pid_00e5#test" }
            }, out proof);
            if (!done || proof == null || !proof.Verified) throw new Exception("Tracker phase 3 fail");
            string badReason;
            if (FirmwareRecipes.CanFlash(badItem, proof, out badReason)) throw new Exception("Mismatch item must be blocked!");
            Console.WriteLine("  110E tracker lifecycle OK (00E5 -> 110E -> 00E5) & Mismatch hard-block verified.");

            Console.WriteLine("\n=== [3/5] Dynamic Jump-Version Updater Repack Test (1.12.02 -> 1.09.00) ===");
            string tmpOut = Path.Combine(Path.GetTempPath(), "viperlab_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(tmpOut);
            try
            {
                FirmwareCatalogItem item109 = cat.Find(x => x.VersionId == "1.09.00");
                string cmpVer, exeSha;
                string dynExe = FirmwareRecipes.BuildDynamicUpdater(stockExe, item109, "1.12.02", tmpOut, out cmpVer, out exeSha);
                Console.WriteLine("  Dynamic updater built & verified: {0} (DevFWVer2={1}, SHA256={2})",
                    Path.GetFileName(dynExe), cmpVer, exeSha.Substring(0, 16));
                if (cmpVer != "1.99.00") throw new Exception("Unexpected jump compare version: " + cmpVer);

                string catalogJson = Path.Combine(tmpOut, "firmware_catalog.json");
                FirmwareRecipes.WriteCatalogJson(catalogJson, cat);
                Console.WriteLine("  Catalog JSON exported: " + new FileInfo(catalogJson).Length + " bytes");

                Console.WriteLine("\n=== [4/5] JumpDetector Unit Tests (Tear255 / Mutation / Rebound / FastFlick) ===");
                var frames = new List<RawFrameRecord>();
                double tUs = 1000000.0;
                for (int i = 0; i < 400; i++)
                {
                    int dx = 2; int dy = (i % 5 == 0) ? 1 : 0;
                    if (i == 50) { dy = -255; }                         // 注入 1: 典型 ±255 垂直轴字节撕裂
                    else if (i == 120) { dy = 65; }                     // 注入 2: 非 255 相邻帧位移突变
                    else if (i == 180) { dy = 48; }                     // 注入 3: 突跳 + 下一帧反向抵消回弹
                    else if (i == 181) { dy = -46; }
                    else if (i >= 250 && i <= 290) { dx = 35; dy = 0; } // 注入 4: 连续平滑快速横甩（不应误报 TEAR_255/REBOUND）
                    if (i == 320) tUs += 400.0;                         // 注入 5: 一次 400us 长尾丢帧 (> 2.2 * 125us)
                    else tUs += 125.0;
                    frames.Add(new RawFrameRecord { Seq = i + 1, QpcUs = tUs, Dx = dx, Dy = dy });
                }

                var cfg = new DetectorConfig { Mode = SlideTestMode.SlowHorizontal, ExpectedPollingHz = 8000 };
                var sumA = new LabSessionSummary {
                    Label = "Baseline_1.09.00",
                    Detector = cfg,
                    Settings = new LabSettingsSnapshot { FirmwareVersion = "1.09.00", ConnectionMode = "00E6_WIRELESS", PollingRateHz = 8000, ActiveDpiX = 1600, ActiveDpiY = 1600, PowerCycledConfirmed = true, OfflineSeconds = 5.6, LockRegsAfterPowerCycle = "b24:40=41 41=11 46=80 b6:57=64 53=02 (healthy=True, desiredFps=8000, actualFps=8000)" }
                };
                string csvA, jsonA, txtA;
                ReportAndCompare.ExportSession(tmpOut, frames, sumA, out csvA, out jsonA, out txtA);
                Console.WriteLine("  Session A stats: Tear255={0}, Mut={1}, Rebound={2}, Ortho={3}, GapDrop={4}, MeanDt={5:F1}us",
                    sumA.Stats.Tear255Count, sumA.Stats.MutationCount, sumA.Stats.ReboundCount, sumA.Stats.OrthoSpikeCount, sumA.Stats.GapDropCount, sumA.Stats.DtMeanUs);
                if (sumA.Stats.Tear255Count != 1 || sumA.Stats.ReboundCount < 1 || sumA.Stats.MutationCount < 3 || sumA.Stats.GapDropCount != 1)
                    throw new Exception("JumpDetector assertion failed!");

                // 验证离线 CSV 重分析（调高阈值后突变计数减少）
                var stricter = new DetectorConfig { Mode = SlideTestMode.SlowHorizontal, ExpectedPollingHz = 8000, MutationDeltaThreshold = 100 };
                var reStats = ReportAndCompare.ReanalyzeCsv(csvA, stricter);
                if (reStats.MutationCount >= sumA.Stats.MutationCount)
                    throw new Exception("CSV reanalysis threshold adjustment had no effect!");
                Console.WriteLine("  CSV offline reanalysis OK (threshold 40 -> 100 reduced MutationCount {0} -> {1})",
                    sumA.Stats.MutationCount, reStats.MutationCount);

                Console.WriteLine("\n=== [5/5] A/B Comparison, Auto PowerCycleMonitor & OfflineSeconds Test ===");
                // 5a. PowerCycleMonitor 状态机单测（短于 5s 失败 / >= 5s 确认 / 3 分钟超时）
                var pcmShort = new PowerCycleMonitor(5.0, 180.0);
                pcmShort.Start(0.0);
                pcmShort.FeedSample(0.5, true, 0x00E5, "1.12.02");
                pcmShort.FeedSample(1.0, false, 0, "");
                pcmShort.FeedSample(3.5, true, 0x00E6, "1.12.02"); // 仅 2.5s -> 必须失败
                if (pcmShort.State != PowerCycleState.FailedTooShort || pcmShort.IsConfirmed)
                    throw new Exception("PowerCycleMonitor failed to reject <5s power cycle!");

                var pcmOk = new PowerCycleMonitor(5.0, 180.0);
                pcmOk.Start(0.0);
                pcmOk.FeedSample(0.5, true, 0x00E5, "1.12.02");
                pcmOk.FeedSample(1.0, false, 0, "");
                pcmOk.FeedSample(6.6, true, 0x00E6, "1.12.02"); // 5.6s -> 必须通过
                if (pcmOk.State != PowerCycleState.Confirmed || Math.Abs(pcmOk.OfflineSeconds - 5.6) > 0.05)
                    throw new Exception("PowerCycleMonitor failed to confirm 5.6s power cycle!");

                var pcmTo = new PowerCycleMonitor(5.0, 180.0);
                pcmTo.Start(0.0);
                pcmTo.FeedSample(181.0, true, 0x00E5, "1.12.02");
                if (pcmTo.State != PowerCycleState.TimedOut || pcmTo.IsConfirmed)
                    throw new Exception("PowerCycleMonitor failed to timeout at 180s!");
                Console.WriteLine("  PowerCycleMonitor state machine OK (2.5s->FailedTooShort, 5.6s->Confirmed, 181s->TimedOut)");

                // 5b. 验证 summary.json 的 offlineSeconds 与 lockRegsAfterPowerCycle 往返读写及未确认断电标红
                var sumB = ReportAndCompare.LoadSummaryJson(jsonA);
                if (Math.Abs(sumB.Settings.OfflineSeconds - 5.6) > 0.05)
                    throw new Exception("summary.json offlineSeconds round-trip mismatch!");
                if (string.IsNullOrEmpty(sumB.Settings.LockRegsAfterPowerCycle) || !sumB.Settings.LockRegsAfterPowerCycle.Contains("b24:40=41"))
                    throw new Exception("summary.json lockRegsAfterPowerCycle round-trip mismatch!");
                sumB.Settings.FirmwareVersion = "1.12.02";
                sumB.Settings.ActiveDpiX = 800; // 故意制造配置差异以验证自动告警
                sumB.Settings.PowerCycledConfirmed = false;
                sumB.Settings.PowerCycleSkipped = true;
                sumB.Settings.OfflineSeconds = 0.0;
                List<string> warns;
                string abReport = ReportAndCompare.BuildAbComparisonReport(sumA, sumB, out warns);
                if (warns.Count == 0) throw new Exception("Expected config mismatch warning!");
                if (!ReportAndCompare.HasUnconfirmedPowerCycle(sumA, sumB))
                    throw new Exception("Expected HasUnconfirmedPowerCycle == true!");
                if (!abReport.Contains("未确认物理断电"))
                    throw new Exception("Expected unconfirmed power-cycle banner in A/B report!");
                Console.WriteLine("  A/B comparison & offlineSeconds OK, detected {0} warning(s) incl. unconfirmed power-cycle red alert: {1}", warns.Count, warns[0]);
                // 5c. 核验与驱动共用的 ClassifyLiveRegs 能精确识别 16K 异步与 4K/2K/1K 异步
                var c16a = ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x10, B24_46 = 0x00, B6_57 = 0x64, B6_53 = 0x01 }, true);
                var c4a  = ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x12, B24_46 = 0x00, B6_57 = 0x32, B6_53 = 0x01 }, true);
                var c2a  = ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x13, B24_46 = 0x00, B6_57 = 0x19, B6_53 = 0x01 }, true);
                var c1a  = ViperTransport.ClassifyLiveRegs(new LiveLockRegs { Valid = true, B24_40 = 0x00, B24_41 = 0x14, B24_46 = 0x00, B6_57 = 0x19, B6_53 = 0x01 }, true);
                if (c16a.Code != "16K_ASYNC" || c4a.Code != "4K_ASYNC" || c2a.Code != "2K_ASYNC" || c1a.Code != "1K_ASYNC")
                    throw new Exception("Unified ClassifyLiveRegs failed for 16K/4K/2K/1K async!");
                Console.WriteLine("  Unified ClassifyLiveRegs OK: {0}, {1}, {2}, {3}", c16a.Code, c4a.Code, c2a.Code, c1a.Code);
                Console.WriteLine("\n=== ALL 5 STAGE-1 SELF-TESTS PASSED ===");
                return 0;
            }
            finally
            {
                try { Directory.Delete(tmpOut, true); } catch { }
            }
        }
    }
}
