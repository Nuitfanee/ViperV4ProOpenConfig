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
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ViperConfig4
{
    public class FirmwareRelease
    {
        public string Version = "";
        public string Title = "";
        public string Date = "";
        public string Type = "custom";
        public string FileName = "";
        public string ExpectedSha256 = "";
        public List<string> Notes = new List<string>();
        public string ResolvedPath = "";
        public bool FileExists;
        public bool Sha256Valid;

        public override string ToString()
        {
            return string.Format("{0}  —  {1}", Version, Title);
        }
    }

    public class FirmwareManifest
    {
        public string Channel = "";
        public string OfficialSupportUrl = "https://mysupport.razer.com/app/answers/detail/a_id/20803/";
        public string OfficialStockVersion = "1.04.01";
        public string SourceDesc = "";
        public List<FirmwareRelease> Releases = new List<FirmwareRelease>();
        public FirmwareRelease Rollback;
    }

    public enum ReturnToPreviousAction
    {
        Unavailable = 0,
        Blocked = 1,
        AlreadyTarget = 2,
        SkipRollbackFlashTarget = 3,
        DirectUpgradeTarget = 4,
        FullThreeStep = 5
    }

    public class ReturnToPreviousPlan
    {
        public ReturnToPreviousAction Action = ReturnToPreviousAction.Unavailable;
        public string Message = "";
        public FirmwareRelease RollbackToStock;
        public FirmwareRelease TargetStable;
    }

    public static class FirmwareManager
    {
        public static int CompareVersion(string a, string b)
        {
            int[] pa = ParseVer(a), pb = ParseVer(b);
            for (int i = 0; i < 3; i++)
                if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            return 0;
        }

        static int[] ParseVer(string v)
        {
            int[] res = new int[3];
            if (string.IsNullOrEmpty(v)) return res;
            var m = Regex.Match(v, @"(\d+)\.(\d+)\.(\d+)");
            if (m.Success)
            {
                res[0] = int.Parse(m.Groups[1].Value);
                res[1] = int.Parse(m.Groups[2].Value);
                res[2] = int.Parse(m.Groups[3].Value);
            }
            return res;
        }

        public static string FindDefaultPatchDir()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new[] {
                Path.Combine(exeDir, "patched"),
                Path.GetFullPath(Path.Combine(exeDir, @"..\patched")),
                exeDir
            };
            foreach (string c in candidates)
                if (Directory.Exists(c) && File.Exists(Path.Combine(c, "firmware_manifest.json")))
                    return c;
            foreach (string c in candidates)
                if (Directory.Exists(c)) return c;
            return exeDir;
        }

        public static FirmwareManifest LoadManifest(string customUrlOrPath)
        {
            string json = null;
            string baseDir = FindDefaultPatchDir();
            string srcDesc = "";

            if (!string.IsNullOrWhiteSpace(customUrlOrPath))
            {
                string trimmed = customUrlOrPath.Trim();
                if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                    using (var wc = new WebClient { Encoding = Encoding.UTF8 })
                    {
                        wc.Headers.Add("User-Agent", "ViperConfig4/1.0");
                        json = wc.DownloadString(trimmed);
                        srcDesc = "在线更新源: " + trimmed;
                    }
                }
                else if (File.Exists(trimmed))
                {
                    json = File.ReadAllText(trimmed, Encoding.UTF8);
                    baseDir = Path.GetDirectoryName(trimmed);
                    srcDesc = "本地清单: " + trimmed;
                }
            }

            if (json == null)
            {
                string localManifest = Path.Combine(baseDir, "firmware_manifest.json");
                if (File.Exists(localManifest))
                {
                    json = File.ReadAllText(localManifest, Encoding.UTF8);
                    srcDesc = "本地固件仓库: " + baseDir;
                }
            }

            var mf = new FirmwareManifest { SourceDesc = srcDesc };
            if (json == null) return mf;

            mf.Channel = ExtractJsonString(json, "channel");
            string sup = ExtractJsonString(json, "officialSupportUrl");
            if (!string.IsNullOrEmpty(sup)) mf.OfficialSupportUrl = sup;
            string stk = ExtractJsonString(json, "officialStockVersion");
            if (!string.IsNullOrEmpty(stk)) mf.OfficialStockVersion = stk;

            // 解析 releases 数组中的对象
            int relIdx = json.IndexOf("\"releases\"", StringComparison.Ordinal);
            int rbIdx = json.IndexOf("\"rollback\"", StringComparison.Ordinal);
            if (relIdx >= 0)
            {
                string relPart = (rbIdx > relIdx) ? json.Substring(relIdx, rbIdx - relIdx) : json.Substring(relIdx);
                foreach (Match m in Regex.Matches(relPart, @"\{[^{}]*""version""[^{}]*\}"))
                {
                    var r = ParseReleaseObj(m.Value, baseDir);
                    if (!string.IsNullOrEmpty(r.Version)) mf.Releases.Add(r);
                }
                mf.Releases.Sort((a, b) => CompareVersion(b.Version, a.Version));
            }
            if (rbIdx >= 0)
            {
                var m = Regex.Match(json.Substring(rbIdx), @"\{[^{}]*""targetStockVersion""[^{}]*\}");
                if (m.Success)
                {
                    var rb = ParseReleaseObj(m.Value, baseDir);
                    rb.Version = ExtractJsonString(m.Value, "targetStockVersion");
                    rb.Type = "rollback";
                    mf.Rollback = rb;
                }
            }
            return mf;
        }

        static FirmwareRelease ParseReleaseObj(string obj, string baseDir)
        {
            var r = new FirmwareRelease
            {
                Version = ExtractJsonString(obj, "version"),
                Title = ExtractJsonString(obj, "title"),
                Date = ExtractJsonString(obj, "date"),
                Type = ExtractJsonString(obj, "type"),
                FileName = ExtractJsonString(obj, "file"),
                ExpectedSha256 = ExtractJsonString(obj, "sha256")
            };
            var nm = Regex.Match(obj, @"""notes""\s*:\s*\[([^\]]*)\]");
            if (nm.Success)
            {
                foreach (Match sm in Regex.Matches(nm.Groups[1].Value, @"""((?:\\.|[^""])*)"""))
                    r.Notes.Add(Regex.Unescape(sm.Groups[1].Value));
            }
            if (!string.IsNullOrEmpty(r.FileName))
            {
                string p = Path.Combine(baseDir, r.FileName);
                r.ResolvedPath = p;
                r.FileExists = File.Exists(p);
                if (r.FileExists && !string.IsNullOrEmpty(r.ExpectedSha256))
                    r.Sha256Valid = ComputeSha256(p).Equals(r.ExpectedSha256, StringComparison.OrdinalIgnoreCase);
            }
            return r;
        }

        static string ExtractJsonString(string json, string key)
        {
            var m = Regex.Match(json, @"""" + Regex.Escape(key) + @"""\s*:\s*""((?:\\.|[^""])*)""");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }

        public static string ComputeSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(filePath))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }

        /// <summary>
        /// 从 manifest.Releases 中查找“上一正式稳定版”（严格低于最新条目且文件存在、SHA-256 校验通过的最高版本）。
        /// 常规单版本清单仅含当前最新版时返回 null，固件页自动隐藏可选回退按钮，不占用包体。
        /// </summary>
        public static FirmwareRelease FindPreviousStableRelease(FirmwareManifest mf)
        {
            if (mf == null || mf.Releases == null || mf.Releases.Count < 2) return null;
            FirmwareRelease latest = mf.Releases[0];
            FirmwareRelease best = null;
            for (int i = 1; i < mf.Releases.Count; i++)
            {
                var r = mf.Releases[i];
                if (r == null || string.IsNullOrEmpty(r.Version)) continue;
                if (CompareVersion(r.Version, latest.Version) >= 0) continue;
                if (best == null || CompareVersion(r.Version, best.Version) > 0)
                    best = r;
            }
            return best;
        }

        /// <summary>
        /// 通用「回到上一正式版」纯函数状态机（manifest 驱动，幂等可断点续接）：
        /// 仅当 manifest 附带上一正式版且安装包 SHA-256 有效时激活；每步失败停在安全态。
        /// </summary>
        public static ReturnToPreviousPlan PlanReturnToPreviousStable(
            string curFwVer,
            bool connected,
            ushort pid,
            FirmwareManifest mf,
            bool zh)
        {
            var plan = new ReturnToPreviousPlan();
            if (mf == null)
            {
                plan.Action = ReturnToPreviousAction.Unavailable;
                return plan;
            }
            var target = FindPreviousStableRelease(mf);
            var rb = mf.Rollback;
            plan.TargetStable = target;
            plan.RollbackToStock = rb;

            if (target == null || !target.FileExists || !target.Sha256Valid)
            {
                plan.Action = ReturnToPreviousAction.Unavailable;
                plan.Message = zh
                    ? "当前固件包未附带上一正式版安装包（如需回退，请先用「撤销更新」回滚至原厂 1.04.01，再刷入目标版本）。"
                    : "No previous stable updater bundled in manifest (use Stock Rollback to 1.04.01 first).";
                return plan;
            }
            if (!connected || string.IsNullOrEmpty(curFwVer) || curFwVer == "-")
            {
                plan.Action = ReturnToPreviousAction.Blocked;
                plan.Message = zh
                    ? "未检测到在线鼠标。请用 USB 有线直连鼠标（PID 0x00E5）并点击右上角「刷新」后重试。"
                    : "No online mouse detected. Connect via USB cable (00E5) and click Scan.";
                return plan;
            }
            int cmpTarget = CompareVersion(curFwVer, target.Version);
            if (cmpTarget == 0)
            {
                plan.Action = ReturnToPreviousAction.AlreadyTarget;
                plan.Message = string.Format(zh
                    ? "当前鼠标已经是目标正式版固件 v{0}，无需再刷。"
                    : "Mouse is already running v{0}.", target.Version);
                return plan;
            }
            if (pid != 0x00E5)
            {
                plan.Action = ReturnToPreviousAction.Blocked;
                plan.Message = zh
                    ? "当前检测到的是无线接收器 (00E6)。刷写鼠标固件必须使用 USB 有线直连 (00E5)。"
                    : "Wireless dongle (00E6) detected. Connect via USB cable (00E5) first.";
                return plan;
            }
            if (CompareVersion(curFwVer, "1.04.01") == 0)
            {
                plan.Action = ReturnToPreviousAction.SkipRollbackFlashTarget;
                plan.Message = string.Format(zh
                    ? "检测到鼠标已在原厂 v1.04.01，将自动跳过回滚步骤，直接启动 v{0} 更新器。"
                    : "Mouse is already on stock v1.04.01 — launching v{0} directly.", target.Version);
                return plan;
            }
            if (cmpTarget < 0)
            {
                plan.Action = ReturnToPreviousAction.DirectUpgradeTarget;
                plan.Message = string.Format(zh
                    ? "当前固件 v{0} 低于 v{1}，将清槽后直接升级至 v{1}。"
                    : "Current FW v{0} < v{1} — clearing slot and upgrading directly.", curFwVer, target.Version);
                return plan;
            }
            if (rb == null || !rb.FileExists || !rb.Sha256Valid)
            {
                plan.Action = ReturnToPreviousAction.Blocked;
                plan.Message = zh
                    ? "缺少原厂回滚包或其 SHA-256 校验未通过，无法执行降级回归。"
                    : "Stock rollback updater missing or SHA-256 invalid.";
                return plan;
            }
            plan.Action = ReturnToPreviousAction.FullThreeStep;
            plan.Message = string.Format(zh
                ? "将从 v{0} 安全回归至上一正式版 v{1}：① 清空 8B 持久槽 → ② 回滚原厂 1.04.01 → ③ 核实读到 1.04.01 后刷入 v{1}。"
                : "Safe 3-step return from v{0} to v{1}: 1) Clear 8B slot -> 2) Rollback to 1.04.01 -> 3) Verify 1.04.01 & flash v{1}.",
                curFwVer, target.Version);
            return plan;
        }

        public static bool LaunchUpdaterElevated(FirmwareRelease rel, out string err)
        {
            err = "";
            if (rel == null || string.IsNullOrEmpty(rel.ResolvedPath) || !File.Exists(rel.ResolvedPath))
            {
                err = "找不到固件更新器文件：" + (rel != null ? rel.FileName : "");
                return false;
            }
            if (!string.IsNullOrEmpty(rel.ExpectedSha256))
            {
                string actual = ComputeSha256(rel.ResolvedPath);
                if (!actual.Equals(rel.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    err = "安全拦截：更新器文件 SHA-256 校验不匹配，已阻止运行！";
                    return false;
                }
            }
            // 规避雷蛇官方 SFX 自解压包已知 Bug：若源文件或 %TEMP% 残留带 ReadOnly 属性的同名临时文件/目录，
            // SFX.Program.Main 调用 File.Delete 会直接抛 UnauthorizedAccessException 静默闪退。
            int removed, remaining;
            CleanAllUpdaterTempResidue(rel.ResolvedPath, out removed, out remaining);
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = rel.ResolvedPath,
                    Verb = "runas",
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                err = "启动更新器失败（可能取消了管理员授权）：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 清理雷蛇固件 SFX 更新器在 %TEMP% 的全部只读残留（.exe / .zip / 临时目录），
        /// 并清除程序目录、patched 目录、桌面及指定路径下更新器源文件的只读属性，避免下次副本再次继承只读。
        /// </summary>
        public static void CleanAllUpdaterTempResidue(string extraTargetPath, out int removedCount, out int remainingCount)
        {
            removedCount = 0;
            remainingCount = 0;
            try
            {
                // 1. 清除源更新器 .exe 的只读属性（避免 SFX 复制到 %TEMP% 时继承 ReadOnly）
                var sourceDirs = new List<string>();
                try
                {
                    string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                    if (!string.IsNullOrEmpty(exeDir))
                    {
                        sourceDirs.Add(exeDir);
                        string patchedDir = Path.Combine(exeDir, "patched");
                        if (Directory.Exists(patchedDir)) sourceDirs.Add(patchedDir);
                    }
                }
                catch { }
                try
                {
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop)) sourceDirs.Add(desktop);
                }
                catch { }

                if (!string.IsNullOrEmpty(extraTargetPath) && File.Exists(extraTargetPath))
                {
                    ClearReadOnly(extraTargetPath);
                }
                foreach (string sdir in sourceDirs)
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(sdir, "ViperV4Pro_00E600E5_FirmwareUpdater_*.exe", SearchOption.TopDirectoryOnly))
                            ClearReadOnly(f);
                    }
                    catch { }
                }

                // 2. 清理 %TEMP% 下所有 ViperV4Pro_00E600E5_FirmwareUpdater_* 及 extraTargetPath 同名临时残留
                string tempDir = Path.GetTempPath();
                var targetFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var targetDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                try
                {
                    foreach (string f in Directory.GetFiles(tempDir, "ViperV4Pro_00E600E5_FirmwareUpdater_*.exe")) targetFiles.Add(f);
                    foreach (string f in Directory.GetFiles(tempDir, "ViperV4Pro_00E600E5_FirmwareUpdater_*.zip")) targetFiles.Add(f);
                    foreach (string d in Directory.GetDirectories(tempDir, "ViperV4Pro_00E600E5_FirmwareUpdater_*")) targetDirs.Add(d);
                }
                catch { }

                if (!string.IsNullOrEmpty(extraTargetPath))
                {
                    string baseName = Path.GetFileNameWithoutExtension(extraTargetPath);
                    if (!string.IsNullOrEmpty(baseName))
                    {
                        string fExe = Path.Combine(tempDir, baseName + ".exe");
                        string fZip = Path.Combine(tempDir, baseName + ".zip");
                        string dDir = Path.Combine(tempDir, baseName);
                        if (File.Exists(fExe)) targetFiles.Add(fExe);
                        if (File.Exists(fZip)) targetFiles.Add(fZip);
                        if (Directory.Exists(dDir)) targetDirs.Add(dDir);
                    }
                }

                foreach (string f in targetFiles)
                {
                    if (!File.Exists(f)) continue;
                    try
                    {
                        ClearReadOnly(f);
                        File.Delete(f);
                        removedCount++;
                    }
                    catch
                    {
                        if (File.Exists(f)) remainingCount++;
                    }
                }

                foreach (string d in targetDirs)
                {
                    if (!Directory.Exists(d)) continue;
                    try
                    {
                        foreach (string sub in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                            ClearReadOnly(sub);
                        foreach (string subDir in Directory.GetDirectories(d, "*", SearchOption.AllDirectories))
                            ClearDirReadOnly(subDir);
                        ClearDirReadOnly(d);
                        Directory.Delete(d, true);
                        removedCount++;
                    }
                    catch
                    {
                        if (Directory.Exists(d)) remainingCount++;
                    }
                }
            }
            catch { }
        }

        static void ClearReadOnly(string filePath)
        {
            try
            {
                var attr = File.GetAttributes(filePath);
                if ((attr & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(filePath, attr & ~FileAttributes.ReadOnly);
            }
            catch { }
        }

        static void ClearDirReadOnly(string dirPath)
        {
            try
            {
                var di = new DirectoryInfo(dirPath);
                if ((di.Attributes & FileAttributes.ReadOnly) != 0)
                    di.Attributes = di.Attributes & ~FileAttributes.ReadOnly;
            }
            catch { }
        }
    }
}
