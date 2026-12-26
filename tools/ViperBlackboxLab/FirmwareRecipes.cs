using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Resources;
using System.Security.Cryptography;
using System.Text;

namespace ViperBlackboxLab
{
    public enum FirmwareVerifyStatus
    {
        NotBuilt = 0,
        /// <summary>重建 Suit2.bin 与原始发布包/测试包逐字节 100% 匹配</summary>
        Verified = 1,
        /// <summary>缺少原始发布物对照真值，禁止刷写</summary>
        UnverifiedNoGroundTruth = 2,
        /// <summary>重建结果与原始发布物 SHA-256 不一致，界面标红禁止刷写</summary>
        MismatchBlocked = 3,
        /// <summary>构建出错，禁止刷写</summary>
        BuildError = 4
    }

    public sealed class FirmwareCatalogItem
    {
        public string VersionId = "";
        public string DisplayName = "";
        public string Summary = "";
        public string GroundTruthSource = "";
        /// <summary>原始真实发布包/测试包内嵌 Suit2.bin 的精确 SHA-256（小写 64 位）</summary>
        public string ExpectedSuit2Sha256 = "";
        public string ActualSuit2Sha256 = "";
        public byte DevVerMajor, DevVerMinor, DevVerPatch;
        /// <summary>在 110E 救砖链路尚未经真机只读验证前，是否属于默认安全白名单（仅 1.04.01 与 1.09.00 为 true）</summary>
        public bool AllowedBefore110EVerified;
        public FirmwareVerifyStatus Status = FirmwareVerifyStatus.NotBuilt;
        public string StatusMessage = "";
        public byte[] BuiltSuit2;
    }

    /// <summary>
    /// 历史固件版本开源重建、真值 SHA-256 强制校验、110E 安全门控与动态比较版本重打包引擎。
    /// 仓库不存放任何雷蛇二进制；所有版本均以本地官方 v1.04.01_r1.exe 为母本即时合成并强校验。
    /// </summary>
    public static class FirmwareRecipes
    {
        const int HDR_SIZE = 0x200;
        const int ORIG_IMG_SIZE = 0xC95D8;
        const int PAYLOAD_FILE_OFF = HDR_SIZE + ORIG_IMG_SIZE; // 0xC97D8
        const uint FLASH_BASE = 0x0801C000;
        const uint PAYLOAD_RT_ADDR = FLASH_BASE + PAYLOAD_FILE_OFF; // 0x080E57D8
        const int CMD86_TBH_OFF = 0x395C6;
        const int CMD8E_OFF = 0x396E2;
        const uint CMD8E_RT_ADDR = FLASH_BASE + CMD8E_OFF;
        const int DEVVER_OFF = 0xC2125;

        const uint ADDR_SENSOR_WRITE  = 0x08079AE0;
        const uint ADDR_SENSOR_WAKE   = 0x08079B5C;
        const uint ADDR_SENSOR_SLEEP  = 0x08079C3C;
        const uint ADDR_SENSOR_READ   = 0x08079D0C;
        const uint ADDR_FLASH_SAVE    = 0x08055F24;
        const uint ADDR_MEMCPY        = 0x080CE3A0;
        const uint ADDR_RV_MEMCPY_SITE = 0x0807281C;
        const uint ADDR_HANDLE_PTR    = 0x0400AA9C;
        const uint ADDR_PERSIST_SLOT  = 0x04008BE4;

        const uint ADDR_MODE_A_8K = 0x08079DE8;
        const uint ADDR_MODE_B_4K = 0x0807A09C;
        const uint ADDR_MODE_C_2K = 0x0807A340;
        const uint ADDR_MODE_D_1K = 0x0807A5E4;
        const uint ADDR_MODE_E_LP = 0x0807A888;

        const uint RV_FLASH_BASE      = 0x080CF560;
        const uint RV_RAM_BASE        = 0x84064000;
        const uint RV_LOCK_HOOK_VA    = 0x84067D32;
        const uint RV_LOCK_PATCH_DST  = 0x8406B730;
        const uint RV_DMA_PATCH_VA    = 0x84069A9E;
        const uint RV_DMA_PART2_VA    = 0x84069AEE;
        const uint RV_DMA_BGEU_VA     = 0x84069B06;
        const uint RV_ISLAND_RAM_BASE = 0x8406B730;
        const uint RV_DIAG_RAM_BASE   = 0x8406B7D0;
        const int  RV_ISLAND_TOTAL_LEN = 200;

        static readonly uint[] MODE_ENTRIES = new uint[] { ADDR_MODE_A_8K, ADDR_MODE_B_4K, ADDR_MODE_C_2K, ADDR_MODE_D_1K, ADDR_MODE_E_LP };
        static readonly uint[] MODE_SLEEP_5 = new uint[] { 0x0807A080, 0x0807A31E, 0x0807A5C4, 0x0807A868, 0x0807AB0C };
        static readonly uint[] MODE_SLEEP_4 = new uint[] { 0x0807A080, 0x0807A31E, 0x0807A5C4, 0x0807A868 };
        static readonly uint[,] MODE_CALLS_8 = new uint[,] {
            { 0x08052AA0, 0 }, { 0x08052B00, 0 },
            { 0x08052B38, 1 }, { 0x08052B4E, 2 },
            { 0x08052B7C, 3 }, { 0x08052BA8, 3 },
            { 0x08052B68, 4 }, { 0x08052B96, 4 }
        };
        static readonly uint[,] MODE_CALLS_6 = new uint[,] {
            { 0x08052AA0, 0 }, { 0x08052B00, 0 },
            { 0x08052B38, 1 }, { 0x08052B4E, 2 },
            { 0x08052B7C, 3 }, { 0x08052BA8, 3 }
        };

        /// <summary>
        /// 返回全部历史版本目录，每个版本均绑定原始真实发布物/测试包的 Ground-Truth Suit2.bin SHA-256。
        /// </summary>
        public static List<FirmwareCatalogItem> CreateCatalog()
        {
            return new List<FirmwareCatalogItem>
            {
                new FirmwareCatalogItem {
                    VersionId = "1.04.01", DisplayName = "v1.04.01 纯原厂 Stock",
                    Summary = "雷蛇官方纯原厂基线，0 补丁，用于确认原厂是否存在跳点",
                    GroundTruthSource = "官方 ViperV4Pro_00E600E5_FirmwareUpdater_v1.04.01_r1.exe",
                    ExpectedSuit2Sha256 = "069b584a7e4d49fbc27cc44cf2704b933694f71c1b8f01006e53baa1ba7a3472",
                    DevVerMajor = 1, DevVerMinor = 4, DevVerPatch = 1,
                    AllowedBefore110EVerified = true
                },
                new FirmwareCatalogItem {
                    VersionId = "1.06.00", DisplayName = "v1.06.00 初代持久化 (V6)",
                    Summary = "ARM 460B 初代持久化，挂 5 Mode 结尾，无独立 FPS 调用点挂钩，RISC-V 0 改动",
                    GroundTruthSource = "viper-v4-pro/patched/ViperV4Pro_00E600E5_FirmwareUpdater_v1.06.00_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "735a61a619eadb022ee4b69b92bfb472d77bc43473e8d259f272a070acb56482",
                    DevVerMajor = 1, DevVerMinor = 6, DevVerPatch = 0,
                    AllowedBefore110EVerified = false
                },
                new FirmwareCatalogItem {
                    VersionId = "1.07.00", DisplayName = "v1.07.00 独立 FPS 初版",
                    Summary = "ARM 732B，早期 5 Mode 含 Mode E 挂钩，无 b24:41==0x11 校验，RISC-V 0 改动",
                    GroundTruthSource = "test_pack_v1.07.00/patched/ViperV4Pro_00E600E5_FirmwareUpdater_v1.07.00_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "8c3c4fd888a39b36d4547865855b46f7901761eb7ac05ce05a3c0aca379374c2",
                    DevVerMajor = 1, DevVerMinor = 7, DevVerPatch = 0,
                    AllowedBefore110EVerified = false
                },
                new FirmwareCatalogItem {
                    VersionId = "1.07.06", DisplayName = "v1.07.06 (v1.08.06 测试版)",
                    Summary = "ARM 748B，Mode A..D 4+6 挂钩不含 Mode E，与 1.09.00 仅 DEVVER 不同，RISC-V 0 改动",
                    GroundTruthSource = "test_pack_v1.08.06/patched/ViperV4Pro_00E600E5_FirmwareUpdater_v1.07.06_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "0c650492d4a15fd82d9581f4973809c2765f8918c221fb327b823864e2a3f0b0",
                    DevVerMajor = 1, DevVerMinor = 7, DevVerPatch = 6,
                    AllowedBefore110EVerified = false
                },
                new FirmwareCatalogItem {
                    VersionId = "1.09.00", DisplayName = "v1.09.00 稳定基线 ★",
                    Summary = "公开发布稳定基线 (main 3625326)，ARM 748B，Mode A..D，RISC-V 0 改动",
                    GroundTruthSource = "ViperConfig4_v1.09.00_OpenRelease.zip/PatchBuilderV7.exe (16fb79a3...)",
                    ExpectedSuit2Sha256 = "c344f065894575ced23a91291ffa776c3dd658649c817c705315e41be6d57648",
                    DevVerMajor = 1, DevVerMinor = 9, DevVerPatch = 0,
                    AllowedBefore110EVerified = true
                },
                new FirmwareCatalogItem {
                    VersionId = "1.10.00", DisplayName = "v1.10.00 锁回报率测试版",
                    Summary = "ARM 0x0807281C 挂钩 + RISC-V 0x84067D32 跳板 + 116B 补丁（已知垂直轴跳点对照）",
                    GroundTruthSource = "test_build_v1.10.00/ViperV4Pro_00E600E5_FirmwareUpdater_v1.10.00_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "de096238f10b3ed64c64f2940c80fcd3325fa6e5955a448348acf97b736ef16e",
                    DevVerMajor = 1, DevVerMinor = 10, DevVerPatch = 0,
                    AllowedBefore110EVerified = false
                },
                new FirmwareCatalogItem {
                    VersionId = "1.11.00-beta", DisplayName = "v1.11.00-beta 64圈等待版",
                    Summary = "原地 74B SPIM0 64 圈轮询（超时返 -8 丢帧）+ 32-bit c.lw，0 ARM 额外挂钩",
                    GroundTruthSource = "test_build_v1.11.00/ViperV4Pro_00E600E5_FirmwareUpdater_v1.11.00_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "8eca9ea79d6e03ac7782bcb0becf998b70e1440285a4f3e54e1239c2cea7db1c",
                    DevVerMajor = 1, DevVerMinor = 11, DevVerPatch = 0,
                    AllowedBefore110EVerified = false
                },
                new FirmwareCatalogItem {
                    VersionId = "1.12.00-beta", DisplayName = "v1.12.00-beta 1MHz计时+诊断",
                    Summary = "1MHz 计时 16/31us 等待 + 极短关中断窗口 + 200B 安全岛 + 全 8B 清空修复",
                    GroundTruthSource = "test_build_v1.12.00-beta/ViperV4Pro_00E600E5_FirmwareUpdater_v1.12.00_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "d12c3eaa19e095dfaa612dea2649486452b02f31e759340f7ca0fec5ed4a27ac",
                    DevVerMajor = 1, DevVerMinor = 12, DevVerPatch = 0,
                    AllowedBefore110EVerified = false
                },
                new FirmwareCatalogItem {
                    VersionId = "1.12.02-beta", DisplayName = "v1.12.02-beta 零等待对照版",
                    Summary = "RISC-V 100% 恢复纯原厂零等待，相对 1.09.00 仅增全 8B 清空修复 (+2B) 与 DEVVER",
                    GroundTruthSource = "test-build-v1.12.02-beta/ViperV4Pro_00E600E5_FirmwareUpdater_v1.12.02_livehook_persist.exe",
                    ExpectedSuit2Sha256 = "0f0ee35ab0cc2d8fe92776b17a81e470e1b31e3036e613bf3f597f7643413f86",
                    DevVerMajor = 1, DevVerMinor = 12, DevVerPatch = 2,
                    AllowedBefore110EVerified = false
                }
            };
        }

        /// <summary>
        /// 双重安全门控检查（供 UI 与刷写入口强制调用，不可绕过）：
        /// 1) 必须通过 Ground-Truth SHA-256 逐字节比对 (Verified)，否则标红禁止刷写；
        /// 2) 在 110E Bootloader 只读验证完成前，仅允许刷写 1.04.01 与 1.09.00。
        /// </summary>
        public static bool CanFlash(FirmwareCatalogItem item, BootloaderVerifyProof blProof, out string blockReason)
        {
            blockReason = "";
            if (item == null || item.BuiltSuit2 == null)
            {
                blockReason = "未构建该版本固件（请先选择官方 v1.04.01_r1.exe 母本并校验目录）。";
                return false;
            }
            if (item.Status != FirmwareVerifyStatus.Verified)
            {
                blockReason = "硬拦截：该版本未通过原始发布物 SHA-256 逐字节比对（状态=" + item.Status + "），禁止刷写！";
                return false;
            }
            bool blOk = (blProof != null && blProof.Verified);
            if (!blOk && !item.AllowedBefore110EVerified)
            {
                blockReason = "安全锁拦截：尚未完成真机 110E Bootloader 只读验证，当前仅允许刷写原厂 1.04.01 与基线 1.09.00！";
                return false;
            }
            return true;
        }

        /// <summary>
        /// 基于官方母本 v1.04.01_r1.exe 重建全部目录版本的 Suit2.bin，并与 Ground-Truth SHA-256 逐一比对。
        /// </summary>
        public static void BuildAndVerifyCatalog(string stockUpdaterExe, IList<FirmwareCatalogItem> catalog)
        {
            byte[] stockRes, stockSuit2;
            ExtractFromUpdaterExe(stockUpdaterExe, out stockRes, out stockSuit2);
            VerifyStockSuit2(stockSuit2);

            for (int i = 0; i < catalog.Count; i++)
            {
                var item = catalog[i];
                try
                {
                    byte[] built = BuildSuit2ForVersion(stockSuit2, item.VersionId);
                    item.BuiltSuit2 = built;
                    item.ActualSuit2Sha256 = Sha256Lower(built);
                    if (string.IsNullOrEmpty(item.ExpectedSuit2Sha256))
                    {
                        item.Status = FirmwareVerifyStatus.UnverifiedNoGroundTruth;
                        item.StatusMessage = "无原始发布物 SHA-256 对照，禁止刷写";
                    }
                    else if (string.Equals(item.ActualSuit2Sha256, item.ExpectedSuit2Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        item.Status = FirmwareVerifyStatus.Verified;
                        item.StatusMessage = "已通过原始发布物逐字节 SHA-256 核验";
                    }
                    else
                    {
                        item.Status = FirmwareVerifyStatus.MismatchBlocked;
                        item.StatusMessage = string.Format("SHA-256 不匹配！期望={0} 实际={1}（已禁止刷写）",
                            item.ExpectedSuit2Sha256.Substring(0, 12), item.ActualSuit2Sha256.Substring(0, 12));
                    }
                }
                catch (Exception ex)
                {
                    item.BuiltSuit2 = null;
                    item.Status = FirmwareVerifyStatus.BuildError;
                    item.StatusMessage = "重建失败: " + ex.Message;
                }
            }
        }

        /// <summary>
        /// 计算动态跳板比较版本 DevFWVer2（解决雷蛇更新器只允许向上刷的限制）：
        /// 保证严格大于鼠标当前 DEVVER 且满足 D.D2.D2 字典序比较规则。
        /// </summary>
        public static string ComputeJumpCompareVersion(string currentDevVer)
        {
            // 常规恒取 "1.99.00"（按 String.Compare 严格大于 1.00.00..1.98.99）
            // 若当前固件异常 >= 1.99.00，则自动取 cur + 0.00.01
            int maj = 1, min = 0, pat = 0;
            if (!string.IsNullOrEmpty(currentDevVer))
            {
                string[] p = currentDevVer.Trim().Split('.');
                if (p.Length >= 3)
                {
                    int.TryParse(p[0], out maj);
                    int.TryParse(p[1], out min);
                    int.TryParse(p[2], out pat);
                }
            }
            if (maj < 1 || (maj == 1 && min < 99)) return "1.99.00";
            pat++;
            if (pat >= 100) { pat = 0; min++; }
            if (min >= 100) { min = 0; maj++; }
            return string.Format("{0}.{1:D2}.{2:D2}", maj, min, pat);
        }

        /// <summary>
        /// 为目标版本动态生成一个一次性可任意升降级的雷蛇更新器（随机文件名防 %TEMP% 残留冲突），
        /// 并执行完整 PE Checksum、ZIP 17 项、DevFWVer2 与内嵌 Suit2.bin 逐字节校验。
        /// </summary>
        public static string BuildDynamicUpdater(
            string stockUpdaterExe,
            FirmwareCatalogItem item,
            string currentMouseDevVer,
            string outputDir,
            out string usedCompareVer,
            out string outExeSha256)
        {
            if (item == null || item.BuiltSuit2 == null || item.Status != FirmwareVerifyStatus.Verified)
                throw new InvalidOperationException("拒绝为未通过真值校验的固件生成更新器！");

            usedCompareVer = ComputeJumpCompareVersion(currentMouseDevVer);
            Directory.CreateDirectory(outputDir);
            string nonce = Guid.NewGuid().ToString("N").Substring(0, 6);
            string safeVer = item.VersionId.Replace("-", "_");
            string outExe = Path.Combine(outputDir, string.Format("ViperLab_Flash_v{0}_cmp{1}_{2}.exe",
                safeVer, usedCompareVer.Replace(".", ""), nonce));

            string tmpDir = Path.Combine(Path.GetTempPath(), "viperlab_pack_" + nonce);
            Directory.CreateDirectory(tmpDir);
            try
            {
                string stockResPath = Path.Combine(tmpDir, "stock.resources");
                string newResPath = Path.Combine(tmpDir, "new.resources");
                byte[] stockResBytes, dummySuit2;
                ExtractFromUpdaterExe(stockUpdaterExe, out stockResBytes, out dummySuit2);
                File.WriteAllBytes(stockResPath, stockResBytes);

                RebuildResources(stockResPath, item.BuiltSuit2, newResPath, usedCompareVer);
                RepackUpdaterExe(stockUpdaterExe, newResPath, outExe);
                VerifyPackedUpdaterExe(outExe, item.BuiltSuit2, usedCompareVer);
                outExeSha256 = Sha256Lower(File.ReadAllBytes(outExe));
                return outExe;
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        /// <summary>
        /// 将已核验的目录（含各版本 Ground-Truth 与实测 SHA-256）导出为 firmware_catalog.json。
        /// </summary>
        public static void WriteCatalogJson(string outPath, IList<FirmwareCatalogItem> catalog)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendFormat("  \"generatedUtc\": \"{0}\",\n", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"));
            sb.AppendLine("  \"versions\": [");
            for (int i = 0; i < catalog.Count; i++)
            {
                var c = catalog[i];
                sb.AppendLine("    {");
                sb.AppendFormat("      \"versionId\": \"{0}\",\n", c.VersionId);
                sb.AppendFormat("      \"displayName\": \"{0}\",\n", c.DisplayName.Replace("\"", "\\\""));
                sb.AppendFormat("      \"groundTruthSource\": \"{0}\",\n", c.GroundTruthSource.Replace("\\", "\\\\").Replace("\"", "\\\""));
                sb.AppendFormat("      \"expectedSuit2Sha256\": \"{0}\",\n", c.ExpectedSuit2Sha256);
                sb.AppendFormat("      \"actualSuit2Sha256\": \"{0}\",\n", c.ActualSuit2Sha256);
                sb.AppendFormat("      \"status\": \"{0}\",\n", c.Status);
                sb.AppendFormat("      \"allowedBefore110EVerified\": {0}\n", c.AllowedBefore110EVerified ? "true" : "false");
                sb.AppendLine(i + 1 < catalog.Count ? "    }," : "    }");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
        }

        // ====================================================================
        // 各历史版本 Suit2.bin 精确配方合成（零版权二进制，纯开源代码）
        // ====================================================================
        static byte[] BuildSuit2ForVersion(byte[] stockSuit2, string versionId)
        {
            byte[] s2 = (byte[])stockSuit2.Clone();
            if (versionId == "1.04.01") return s2;

            if (versionId == "1.06.00")
                return BuildV6Suit2(s2);

            if (versionId == "1.07.00")
                return BuildV7FamilySuit2(s2, 1, 7, 0, true, false, false, false, 0);
            if (versionId == "1.07.06")
                return BuildV7FamilySuit2(s2, 1, 7, 6, false, true, true, false, 0);
            if (versionId == "1.09.00")
                return BuildV7FamilySuit2(s2, 1, 9, 0, false, true, true, false, 0);
            if (versionId == "1.10.00")
                return BuildV7FamilySuit2(s2, 1, 10, 0, false, true, true, false, 10);
            if (versionId == "1.11.00-beta")
                return BuildV7FamilySuit2(s2, 1, 11, 0, false, true, true, false, 11);
            if (versionId == "1.12.00-beta")
                return BuildV7FamilySuit2(s2, 1, 12, 0, false, true, true, true, 12);
            if (versionId == "1.12.02-beta")
                return BuildV7FamilySuit2(s2, 1, 12, 2, false, true, true, true, 0);

            throw new Exception("Unknown recipe version: " + versionId);
        }

        static void FinalizeSuit2(byte[] s2, byte maj, byte min, byte pat, byte[] payload)
        {
            s2[DEVVER_OFF + 0] = maj;
            s2[DEVVER_OFF + 1] = min;
            s2[DEVVER_OFF + 2] = pat;
            s2[DEVVER_OFF + 3] = 0x00;

            Array.Copy(payload, 0, s2, PAYLOAD_FILE_OFF, payload.Length);
            int newImgSize = ORIG_IMG_SIZE + payload.Length;
            int newTlvOff = HDR_SIZE + newImgSize;
            Array.Copy(BitConverter.GetBytes((uint)newImgSize), 0, s2, 12, 4);

            byte[] sha256;
            using (var sha = SHA256.Create()) sha256 = sha.ComputeHash(s2, 0, newTlvOff);
            s2[newTlvOff + 0] = 0x07; s2[newTlvOff + 1] = 0x69;
            s2[newTlvOff + 2] = 0x28; s2[newTlvOff + 3] = 0x00;
            s2[newTlvOff + 4] = 0x10; s2[newTlvOff + 5] = 0x00;
            s2[newTlvOff + 6] = 0x20; s2[newTlvOff + 7] = 0x00;
            Array.Copy(sha256, 0, s2, newTlvOff + 8, 32);
        }

        static void PatchCmd86Tramp(byte[] s2)
        {
            s2[CMD86_TBH_OFF] = 0x94; s2[CMD86_TBH_OFF + 1] = 0x00;
            byte[] tramp = EncodeBW(CMD8E_RT_ADDR, PAYLOAD_RT_ADDR);
            Array.Copy(tramp, 0, s2, CMD8E_OFF, 4);
            for (int i = 4; i < 12; i += 2) { s2[CMD8E_OFF + i] = 0x00; s2[CMD8E_OFF + i + 1] = 0xBF; }
        }

        static byte[] BuildV6Suit2(byte[] s2)
        {
            uint modeHookRt;
            byte[] payload = AssembleV6Payload(PAYLOAD_RT_ADDR, out modeHookRt);
            PatchCmd86Tramp(s2);
            foreach (uint callRt in MODE_SLEEP_5)
            {
                int off = (int)(callRt - FLASH_BASE);
                Array.Copy(EncodeBL(callRt, modeHookRt), 0, s2, off, 4);
            }
            FinalizeSuit2(s2, 1, 6, 0, payload);
            return s2;
        }

        // rvVariant: 0=无RV改动, 10=v1.10锁回报率, 11=v1.11 64圈原地等, 12=v1.12 1MHz安全岛+诊断
        static byte[] BuildV7FamilySuit2(byte[] s2, byte maj, byte min, byte pat, bool hookModeE, bool checkB24_41, bool preventDownclock, bool clearFull8B, int rvVariant)
        {
            byte[] rv12Island = null, rv12Ip1 = null, rv12Ip2 = null;
            if (rvVariant == 12) BuildRvV12Patches(out rv12Island, out rv12Ip1, out rv12Ip2);

            uint applyAndSleepRt, rvStageHookRt;
            uint[] modeDispatchRts;
            byte[] payload = AssembleV7Payload(PAYLOAD_RT_ADDR, checkB24_41, preventDownclock, clearFull8B, rvVariant, rv12Island, out applyAndSleepRt, out modeDispatchRts, out rvStageHookRt);

            PatchCmd86Tramp(s2);
            uint[] sleepCalls = hookModeE ? MODE_SLEEP_5 : MODE_SLEEP_4;
            foreach (uint callRt in sleepCalls)
            {
                int off = (int)(callRt - FLASH_BASE);
                Array.Copy(EncodeBL(callRt, applyAndSleepRt), 0, s2, off, 4);
            }
            uint[,] modeCalls = hookModeE ? MODE_CALLS_8 : MODE_CALLS_6;
            for (int ci = 0; ci < modeCalls.GetLength(0); ci++)
            {
                uint callRt = modeCalls[ci, 0];
                uint mIdx = modeCalls[ci, 1];
                int off = (int)(callRt - FLASH_BASE);
                Array.Copy(EncodeBL(callRt, modeDispatchRts[mIdx]), 0, s2, off, 4);
            }

            if (rvVariant == 10)
            {
                int mOff = (int)(ADDR_RV_MEMCPY_SITE - FLASH_BASE);
                Array.Copy(EncodeBL(ADDR_RV_MEMCPY_SITE, rvStageHookRt), 0, s2, mOff, 4);
                int rvHookOff = (int)((RV_FLASH_BASE + (RV_LOCK_HOOK_VA - RV_RAM_BASE)) - FLASH_BASE);
                uint jal = EncodeRvJ(0, unchecked((int)(RV_LOCK_PATCH_DST - RV_LOCK_HOOK_VA)));
                Array.Copy(BitConverter.GetBytes(jal), 0, s2, rvHookOff, 4);
                s2[rvHookOff + 4] = 0x01; s2[rvHookOff + 5] = 0x00; // c.nop
            }
            else if (rvVariant == 11)
            {
                int dmaOff = (int)((RV_FLASH_BASE + (RV_DMA_PATCH_VA - RV_RAM_BASE)) - FLASH_BASE);
                byte[] antiTear = BuildRvV11AntiTearPatch();
                Array.Copy(antiTear, 0, s2, dmaOff, 74);
                int bgeuOff = (int)((RV_FLASH_BASE + (RV_DMA_BGEU_VA - RV_RAM_BASE)) - FLASH_BASE);
                uint bgeuNew = EncodeRvB(7, 6, 14, unchecked((int)(0x84069ACAu - RV_DMA_BGEU_VA)));
                Array.Copy(BitConverter.GetBytes(bgeuNew), 0, s2, bgeuOff, 4);
            }
            else if (rvVariant == 12)
            {
                int mOff = (int)(ADDR_RV_MEMCPY_SITE - FLASH_BASE);
                Array.Copy(EncodeBL(ADDR_RV_MEMCPY_SITE, rvStageHookRt), 0, s2, mOff, 4);
                int dmaOff = (int)((RV_FLASH_BASE + (RV_DMA_PATCH_VA - RV_RAM_BASE)) - FLASH_BASE);
                Array.Copy(rv12Ip1, 0, s2, dmaOff, 74);
                int p2Off = (int)((RV_FLASH_BASE + (RV_DMA_PART2_VA - RV_RAM_BASE)) - FLASH_BASE);
                Array.Copy(rv12Ip2, 0, s2, p2Off, 28);
            }

            FinalizeSuit2(s2, maj, min, pat, payload);
            return s2;
        }

        // --- V6 (1.06.00) ARM Thumb-2 Payload ---
        static byte[] AssembleV6Payload(uint baseAddr, out uint modeHookRtAddr)
        {
            var code = new List<byte>();
            var labels = new Dictionary<string, int>();
            var fixups = new List<Tuple<int, string, string>>();
            Action<ushort> emit16 = (hw) => { code.Add((byte)(hw & 0xFF)); code.Add((byte)((hw >> 8) & 0xFF)); };
            Action<uint> emitBL = (tgt) => { code.AddRange(EncodeBL(baseAddr + (uint)code.Count, tgt)); };
            Action<uint> emitBW = (tgt) => { code.AddRange(EncodeBW(baseAddr + (uint)code.Count, tgt)); };
            Action<string> label = (n) => { labels[n] = code.Count; };
            Action<string, string> br16 = (kind, tgt) => { fixups.Add(Tuple.Create(code.Count, kind, tgt)); emit16(0xBF00); };
            Action<string> blLocal = (tgt) => { fixups.Add(Tuple.Create(code.Count, "bl_local", tgt)); emit16(0xBF00); emit16(0xBF00); };

            emit16(0x7A20); emit16(0x2801); br16("beq", "op_rw");
            emit16(0x2802); br16("beq", "op_rw");
            emit16(0x2803); br16("beq", "op_persist_write");
            emit16(0x2804); br16("beq", "op_persist_read");
            emit16(0x2305); emit16(0x7023); emit16(0xBD70);

            label("op_rw");
            br16("ldr_r3_pool", "pool_handle_ptr");
            emit16(0x681D); emit16(0x2D00); br16("bne", "rw_handle_ok");
            emit16(0x2303); emit16(0x7023); emit16(0xBD70);
            label("rw_handle_ok");
            emitBL(ADDR_SENSOR_WAKE);
            emit16(0x4628); emit16(0x217F); emit16(0x7A62); emitBL(ADDR_SENSOR_WRITE); emit16(0x4606);
            emit16(0x7A23); emit16(0x2B01); br16("bne", "rw_read");
            emit16(0x4628); emit16(0x7AA1); emit16(0x7AE2); emitBL(ADDR_SENSOR_WRITE); emit16(0x4306); br16("b", "rw_restore_bank");
            label("rw_read");
            emit16(0x4628); emit16(0x7AA1); emit16(0x1C22); emit16(0x320B); emitBL(ADDR_SENSOR_READ); emit16(0x4306);
            label("rw_restore_bank");
            emit16(0x4628); emit16(0x217F); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE); emit16(0x4306);
            emitBL(ADDR_SENSOR_SLEEP);
            emit16(0x2E00); br16("bne", "rw_fail");
            emit16(0x23AA); emit16(0x7223); emit16(0xBD70);
            label("rw_fail");
            emit16(0x2303); emit16(0x7023); emit16(0xBD70);

            label("op_persist_write");
            br16("ldr_r5_pool", "pool_persist_slot");
            emit16(0x7A63); emit16(0x2BFF); br16("bne", "pw_store");
            emit16(0x2300); emit16(0x702B); emit16(0x2002); emitBL(ADDR_FLASH_SAVE);
            emit16(0x23AA); emit16(0x7223); emit16(0xBD70);
            label("pw_store");
            emit16(0x22A5); emit16(0x702A); emit16(0x706B);
            emit16(0x7AA3); emit16(0x70AB); emit16(0x7AE3); emit16(0x70EB); emit16(0x7B23); emit16(0x712B);
            emit16(0x2002); emitBL(ADDR_FLASH_SAVE);
            emitBL(ADDR_SENSOR_WAKE); blLocal("apply_persistent_cfg"); emitBL(ADDR_SENSOR_SLEEP);
            emit16(0x23AA); emit16(0x7223); emit16(0xBD70);

            label("op_persist_read");
            br16("ldr_r5_pool", "pool_persist_slot");
            emit16(0x23AA); emit16(0x7223);
            emit16(0x782B); emit16(0x7263); emit16(0x786B); emit16(0x72A3);
            emit16(0x78AB); emit16(0x72E3); emit16(0x78EB); emit16(0x7323);
            emit16(0x792B); emit16(0x7363); emit16(0xBD70);

            label("mode_hook_and_sleep");
            emit16(0xB508); blLocal("apply_persistent_cfg"); emit16(0xE8BD); emit16(0x4008); emitBW(ADDR_SENSOR_SLEEP);

            label("apply_persistent_cfg");
            emit16(0xB5F0); emit16(0xB081);
            br16("ldr_r5_pool", "pool_persist_slot");
            emit16(0x7828); emit16(0x28A5); br16("bne", "apc_done");
            br16("ldr_r3_pool", "pool_handle_ptr");
            emit16(0x681C); emit16(0x2C00); br16("beq", "apc_done");
            emit16(0x786E);
            emit16(0x4620); emit16(0x217F); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2140); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0x227F); emit16(0x4002); emit16(0x2301); emit16(0x4233); br16("beq", "apc_40_w");
            emit16(0x2380); emit16(0x431A);
            label("apc_40_w"); emit16(0x4620); emit16(0x2140); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x2200); emit16(0x2302); emit16(0x4233); br16("beq", "apc_56_w"); emit16(0x220D);
            label("apc_56_w"); emit16(0x4620); emit16(0x2156); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2205); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2144); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0x22BF); emit16(0x4002); emit16(0x2304); emit16(0x4233); br16("beq", "apc_544_w");
            emit16(0x2340); emit16(0x431A);
            label("apc_544_w"); emit16(0x4620); emit16(0x2144); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2206); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x216B); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0x22C0); emit16(0x4002); emit16(0x78AB); emit16(0x203F); emit16(0x4003); emit16(0x431A);
            emit16(0x4620); emit16(0x216B); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x220C); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x214D); emit16(0x78EA); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2218); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2154); emit16(0x792A); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE);
            label("apc_done"); emit16(0xB001); emit16(0xBDF0);

            if ((code.Count & 3) != 0) emit16(0xBF00);
            label("pool_handle_ptr"); code.AddRange(BitConverter.GetBytes(ADDR_HANDLE_PTR));
            label("pool_persist_slot"); code.AddRange(BitConverter.GetBytes(ADDR_PERSIST_SLOT));
            ResolveThumbFixups(code, baseAddr, labels, fixups);
            modeHookRtAddr = baseAddr + (uint)labels["mode_hook_and_sleep"];
            return code.ToArray();
        }

        // --- V7 家族统一参数化 ARM Thumb-2 Payload ---
        static byte[] AssembleV7Payload(
            uint baseAddr, bool checkB24_41, bool preventDownclock, bool clearFull8B, int rvVariant, byte[] rv12Island,
            out uint modeHookRtAddr, out uint[] modeDispatchRts, out uint rvStageHookRt)
        {
            var code = new List<byte>();
            var labels = new Dictionary<string, int>();
            var fixups = new List<Tuple<int, string, string>>();
            Action<ushort> emit16 = (hw) => { code.Add((byte)(hw & 0xFF)); code.Add((byte)((hw >> 8) & 0xFF)); };
            Action<uint> emitBL = (tgt) => { code.AddRange(EncodeBL(baseAddr + (uint)code.Count, tgt)); };
            Action<uint> emitBW = (tgt) => { code.AddRange(EncodeBW(baseAddr + (uint)code.Count, tgt)); };
            Action<string> label = (n) => { labels[n] = code.Count; };
            Action<string, string> br16 = (kind, tgt) => { fixups.Add(Tuple.Create(code.Count, kind, tgt)); emit16(0xBF00); };
            Action<string> blLocal = (tgt) => { fixups.Add(Tuple.Create(code.Count, "bl_local", tgt)); emit16(0xBF00); emit16(0xBF00); };

            emit16(0x7A20); emit16(0x2801); br16("beq", "op_rw");
            emit16(0x2802); br16("beq", "op_rw");
            emit16(0x2803); br16("beq", "op_persist_write");
            emit16(0x2804); br16("beq", "op_persist_read");
            if (rvVariant == 12)
            {
                emit16(0x2805); br16("beq", "op_diag_read");
                emit16(0x2806); br16("beq", "op_diag_reset");
            }
            emit16(0x2305); emit16(0x7023); emit16(0xBD70);

            label("op_rw");
            br16("ldr_r3_pool", "pool_handle_ptr");
            emit16(0x681D); emit16(0x2D00); br16("bne", "rw_handle_ok");
            emit16(0x2303); emit16(0x7023); emit16(0xBD70);
            label("rw_handle_ok");
            emitBL(ADDR_SENSOR_WAKE);
            emit16(0x4628); emit16(0x217F); emit16(0x7A62); emitBL(ADDR_SENSOR_WRITE); emit16(0x4606);
            emit16(0x7A23); emit16(0x2B01); br16("bne", "rw_read");
            emit16(0x4628); emit16(0x7AA1); emit16(0x7AE2); emitBL(ADDR_SENSOR_WRITE); emit16(0x4306); br16("b", "rw_restore_bank");
            label("rw_read");
            emit16(0x4628); emit16(0x7AA1); emit16(0x1C22); emit16(0x320B); emitBL(ADDR_SENSOR_READ); emit16(0x4306);
            label("rw_restore_bank");
            emit16(0x4628); emit16(0x217F); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE); emit16(0x4306);
            emitBL(ADDR_SENSOR_SLEEP);
            emit16(0x2E00); br16("bne", "rw_fail");
            emit16(0x23AA); emit16(0x7223); emit16(0xBD70);
            label("rw_fail");
            emit16(0x2303); emit16(0x7023); emit16(0xBD70);

            label("op_persist_write");
            br16("ldr_r5_pool", "pool_persist_slot");
            emit16(0x7A63); emit16(0x2BFF); br16("bne", "pw_store");
            emit16(0x2300);
            if (clearFull8B) { emit16(0x602B); emit16(0x606B); }
            else { emit16(0x702B); }
            emit16(0x2002); emitBL(ADDR_FLASH_SAVE);
            emit16(0x23AA); emit16(0x7223); emit16(0xBD70);

            label("pw_store");
            emit16(0x22A5); emit16(0x702A); emit16(0x706B);
            emit16(0x7AA3); emit16(0x70AB); emit16(0x7AE3); emit16(0x70EB);
            emit16(0x7B23); emit16(0x712B); emit16(0x7B63); emit16(0x716B);
            emit16(0x2002); emitBL(ADDR_FLASH_SAVE);
            emitBL(ADDR_SENSOR_WAKE); blLocal("apply_persistent_cfg"); emitBL(ADDR_SENSOR_SLEEP);
            emit16(0x23AA); emit16(0x7223); emit16(0xBD70);

            label("op_persist_read");
            br16("ldr_r5_pool", "pool_persist_slot");
            emit16(0x23AA); emit16(0x7223);
            emit16(0x782B); emit16(0x7263); emit16(0x786B); emit16(0x72A3);
            emit16(0x78AB); emit16(0x72E3); emit16(0x78EB); emit16(0x7323);
            emit16(0x792B); emit16(0x7363); emit16(0x796B); emit16(0x73A3);
            emit16(0xBD70);

            if (rvVariant == 12)
            {
                label("op_diag_read");
                br16("ldr_r5_pool", "pool_rv_diag_base");
                emit16(0x23AA); emit16(0x7223); emit16(0x1C22); emit16(0x3209); emit16(0x2100);
                label("dr_lp");
                emit16(0x5C6B); emit16(0x5453); emit16(0x3101); emit16(0x2914); br16("bne", "dr_lp");
                emit16(0xBD70);

                label("op_diag_reset");
                br16("ldr_r5_pool", "pool_rv_diag_base");
                emit16(0x2300); emit16(0x602B); emit16(0x606B); emit16(0x60AB); emit16(0x60EB); emit16(0x612B);
                emit16(0x23AA); emit16(0x7223); emit16(0xBD70);
            }

            label("mode_hook_and_sleep");
            emit16(0xB508); blLocal("apply_persistent_cfg"); emit16(0xE8BD); emit16(0x4008); emitBW(ADDR_SENSOR_SLEEP);

            label("apc_early_ret");
            emit16(0xB001); emit16(0xBDF0);

            label("apply_persistent_cfg");
            emit16(0xB5F0); emit16(0xB081);
            br16("ldr_r5_pool", "pool_persist_slot");
            emit16(0x7828); emit16(0x28A5); br16("bne", "apc_early_ret");
            br16("ldr_r3_pool", "pool_handle_ptr");
            emit16(0x681C); emit16(0x2C00); br16("beq", "apc_early_ret");
            emit16(0x786E);

            // 1) bank 0 reg 0x40 bit7
            emit16(0x4620); emit16(0x217F); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2140); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0x227F); emit16(0x4002); emit16(0x2301); emit16(0x4233); br16("beq", "apc_40_w");
            emit16(0x2380); emit16(0x431A);
            label("apc_40_w"); emit16(0x4620); emit16(0x2140); emitBL(ADDR_SENSOR_WRITE);
            // 2) bank 0 reg 0x56
            emit16(0x2200); emit16(0x2302); emit16(0x4233); br16("beq", "apc_56_w"); emit16(0x220D);
            label("apc_56_w"); emit16(0x4620); emit16(0x2156); emitBL(ADDR_SENSOR_WRITE);
            // 3) bank 5 reg 0x44
            emit16(0x4620); emit16(0x217F); emit16(0x2205); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2144); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0x22BF); emit16(0x4002); emit16(0x2304); emit16(0x4233); br16("beq", "apc_544_w");
            emit16(0x2340); emit16(0x431A);
            label("apc_544_w"); emit16(0x4620); emit16(0x2144); emitBL(ADDR_SENSOR_WRITE);
            // 4) bank 6 reg 0x6B
            emit16(0x4620); emit16(0x217F); emit16(0x2206); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x216B); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0x22C0); emit16(0x4002); emit16(0x78AB); emit16(0x203F); emit16(0x4003); emit16(0x431A);
            emit16(0x4620); emit16(0x216B); emitBL(ADDR_SENSOR_WRITE);
            // 5) bank 12 reg 0x4D
            emit16(0x4620); emit16(0x217F); emit16(0x220C); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x214D); emit16(0x78EA); emitBL(ADDR_SENSOR_WRITE);
            // 6) bank 24 reg 0x54
            emit16(0x4620); emit16(0x217F); emit16(0x2218); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2154); emit16(0x792A); emitBL(ADDR_SENSOR_WRITE);

            // 7) frameSyncOff (bit4) & 16K (bit3)
            emit16(0x2310); emit16(0x4233); br16("beq", "apc_chk_16k");
            emit16(0x4620); emit16(0x2140); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0xB2C0); emit16(0x2841); br16("bne", "apc_b0_restore");
            if (checkB24_41)
            {
                emit16(0x4620); emit16(0x2141); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
                emit16(0x9800); emit16(0xB2C0); emit16(0x2811); br16("bne", "apc_b0_restore");
            }
            emit16(0x4620); emit16(0x2140); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2141); emit16(0x2211); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2146); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2207); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2140); emit16(0x2241); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2206); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2153); emit16(0x2201); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x217F); emit16(0x2207); emitBL(ADDR_SENSOR_WRITE);
            emit16(0x4620); emit16(0x2140); emit16(0x2240); emitBL(ADDR_SENSOR_WRITE);
            br16("b", "apc_b0_restore");

            label("apc_chk_16k");
            emit16(0x2308); emit16(0x4233); br16("beq", "apc_b0_restore");
            emit16(0x4620); emit16(0x2140); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0xB2C0); emit16(0x2841); br16("bne", "apc_b0_restore");
            emit16(0x4620); emit16(0x2141); emit16(0x466A); emitBL(ADDR_SENSOR_READ);
            emit16(0x9800); emit16(0xB2C0); emit16(0x2811); br16("bne", "apc_b0_restore");
            emit16(0x4620); emit16(0x2141); emit16(0x2210); emitBL(ADDR_SENSOR_WRITE);

            label("apc_b0_restore");
            emit16(0x4620); emit16(0x217F); emit16(0x2200); emitBL(ADDR_SENSOR_WRITE);
            label("apc_done"); emit16(0xB001); emit16(0xBDF0);

            // 函数 4: hook_mode_0..4 + dispatch_sensor_mode
            for (int mi = 0; mi < 5; mi++)
            {
                label("hook_mode_" + mi);
                emit16((ushort)(0x2000 | mi));
                br16("b", "dispatch_sensor_mode");
            }
            label("dispatch_sensor_mode");
            br16("ldr_r3_pool", "pool_persist_slot");
            emit16(0x781A); emit16(0x2AA5); br16("bne", "dsp_go");
            emit16(0x795A);
            if (!preventDownclock)
            {
                emit16(0x2A01); br16("bne", "dsp_c2"); emit16(0x2003); br16("b", "dsp_go");
                label("dsp_c2");
                emit16(0x2A02); br16("bne", "dsp_c3"); emit16(0x2001); br16("b", "dsp_go");
            }
            else
            {
                emit16(0x2A02); br16("bne", "dsp_c3"); emit16(0x2800); br16("beq", "dsp_go"); emit16(0x2001); br16("b", "dsp_go");
            }
            label("dsp_c3");
            emit16(0x2A03); br16("beq", "dsp_use_a");
            emit16(0x2A04); br16("bne", "dsp_go");
            label("dsp_use_a"); emit16(0x2000);

            label("dsp_go");
            emit16(0x2800); br16("bne", "dsp_t1"); emitBW(ADDR_MODE_A_8K);
            label("dsp_t1"); emit16(0x2801); br16("bne", "dsp_t2"); emitBW(ADDR_MODE_B_4K);
            label("dsp_t2"); emit16(0x2802); br16("bne", "dsp_t3"); emitBW(ADDR_MODE_C_2K);
            label("dsp_t3"); emit16(0x2803); br16("bne", "dsp_t4"); emitBW(ADDR_MODE_D_1K);
            label("dsp_t4"); emitBW(ADDR_MODE_E_LP);

            rvStageHookRt = 0;
            if (rvVariant == 10)
            {
                label("rv_copy_and_stage_patch");
                emit16(0xB510); emitBL(ADDR_MEMCPY);
                br16("ldr_r0_pool", "pool_rv_patch_dst");
                br16("ldr_r1_pool", "pool_rv_patch_src");
                emit16(0x2274); emitBL(ADDR_MEMCPY);
                br16("ldr_r3_pool", "pool_rv_patch_dst");
                emit16(0x33C8); emit16(0x2200); emit16(0x601A); emit16(0x605A); emit16(0xBD10);
            }
            else if (rvVariant == 12)
            {
                label("rv_copy_and_stage_diag");
                emit16(0xB510); emitBL(ADDR_MEMCPY);
                br16("ldr_r0_pool", "pool_rv_island_dst");
                br16("ldr_r1_pool", "pool_rv_island_src");
                emit16(0x22C8); emitBL(ADDR_MEMCPY); emit16(0xBD10);
            }

            if ((code.Count & 3) != 0) emit16(0xBF00);
            label("pool_handle_ptr"); code.AddRange(BitConverter.GetBytes(ADDR_HANDLE_PTR));
            label("pool_persist_slot"); code.AddRange(BitConverter.GetBytes(ADDR_PERSIST_SLOT));
            if (rvVariant == 10)
            {
                label("pool_rv_patch_dst"); code.AddRange(BitConverter.GetBytes(RV_LOCK_PATCH_DST));
                label("pool_rv_patch_src"); int srcOff = code.Count; code.AddRange(BitConverter.GetBytes(0u));
                uint blobRt = baseAddr + (uint)code.Count;
                code.AddRange(BuildRvV10LockPollingPatch(RV_LOCK_PATCH_DST));
                Array.Copy(BitConverter.GetBytes(blobRt), 0, code.ToArray(), 0, 0);
                byte[] bRt = BitConverter.GetBytes(blobRt);
                for (int k = 0; k < 4; k++) code[srcOff + k] = bRt[k];
            }
            else if (rvVariant == 12)
            {
                label("pool_rv_diag_base"); code.AddRange(BitConverter.GetBytes(RV_DIAG_RAM_BASE));
                label("pool_rv_island_dst"); code.AddRange(BitConverter.GetBytes(RV_ISLAND_RAM_BASE));
                label("pool_rv_island_src"); int srcOff = code.Count; code.AddRange(BitConverter.GetBytes(0u));
                uint blobRt = baseAddr + (uint)code.Count;
                code.AddRange(rv12Island);
                byte[] bRt = BitConverter.GetBytes(blobRt);
                for (int k = 0; k < 4; k++) code[srcOff + k] = bRt[k];
            }

            ResolveThumbFixups(code, baseAddr, labels, fixups);
            modeHookRtAddr = baseAddr + (uint)labels["mode_hook_and_sleep"];
            modeDispatchRts = new uint[5];
            for (int mi = 0; mi < 5; mi++) modeDispatchRts[mi] = baseAddr + (uint)labels["hook_mode_" + mi];
            if (rvVariant == 10) rvStageHookRt = baseAddr + (uint)labels["rv_copy_and_stage_patch"];
            else if (rvVariant == 12) rvStageHookRt = baseAddr + (uint)labels["rv_copy_and_stage_diag"];
            return code.ToArray();
        }

        static void ResolveThumbFixups(List<byte> code, uint baseAddr, Dictionary<string, int> labels, List<Tuple<int, string, string>> fixups)
        {
            foreach (var f in fixups)
            {
                int off = f.Item1;
                string kind = f.Item2;
                int target = labels[f.Item3];
                if (kind == "bl_local")
                {
                    byte[] bl = EncodeBL(baseAddr + (uint)off, baseAddr + (uint)target);
                    for (int k = 0; k < 4; k++) code[off + k] = bl[k];
                    continue;
                }
                ushort hw;
                if (kind == "ldr_r0_pool" || kind == "ldr_r1_pool" || kind == "ldr_r3_pool" || kind == "ldr_r5_pool")
                {
                    int pcAligned = (off + 4) & ~3;
                    int diff = target - pcAligned;
                    if (diff < 0 || (diff & 3) != 0 || diff > 1020) throw new Exception("pool out of range: " + diff);
                    int rt = (kind == "ldr_r0_pool") ? 0 : (kind == "ldr_r1_pool" ? 1 : (kind == "ldr_r3_pool" ? 3 : 5));
                    hw = (ushort)(0x4800 | (rt << 8) | (diff >> 2));
                }
                else if (kind == "b")
                {
                    int diff = target - (off + 4);
                    if ((diff & 1) != 0 || diff < -2048 || diff > 2046) throw new Exception("b out of range: " + diff);
                    hw = (ushort)(0xE000 | ((diff >> 1) & 0x7FF));
                }
                else
                {
                    int diff = target - (off + 4);
                    if ((diff & 1) != 0 || diff < -256 || diff > 254) throw new Exception("b.cond out of range: " + diff);
                    int cond = kind == "beq" ? 0 : 1;
                    hw = (ushort)(0xD000 | (cond << 8) | ((diff >> 1) & 0xFF));
                }
                code[off] = (byte)(hw & 0xFF);
                code[off + 1] = (byte)((hw >> 8) & 0xFF);
            }
        }

        // --- RV32EMC 编码器与 v1.10 / v1.11 / v1.12 历史补丁 ---
        static uint EncodeRvLui(int rd, uint u20) { return (u20 & 0xFFFFF000u) | ((uint)(rd & 31) << 7) | 0x37u; }
        static uint EncodeRvAuipc(int rd, uint u20) { return (u20 & 0xFFFFF000u) | ((uint)(rd & 31) << 7) | 0x17u; }
        static uint EncodeRvI(uint op, int rd, int f3, int rs1, int imm12) { return (((uint)imm12 & 0xFFFu) << 20) | ((uint)(rs1 & 31) << 15) | ((uint)(f3 & 7) << 12) | ((uint)(rd & 31) << 7) | (op & 0x7Fu); }
        static uint EncodeRvR(int f7, int rs2, int rs1, int f3, int rd) { return ((uint)(f7 & 0x7F) << 25) | ((uint)(rs2 & 31) << 20) | ((uint)(rs1 & 31) << 15) | ((uint)(f3 & 7) << 12) | ((uint)(rd & 31) << 7) | 0x33u; }
        static uint EncodeRvS(int f3, int rs1, int rs2, int imm12) { uint u = (uint)imm12 & 0xFFFu; return ((u >> 5) << 25) | ((uint)(rs2 & 31) << 20) | ((uint)(rs1 & 31) << 15) | ((uint)(f3 & 7) << 12) | ((u & 0x1Fu) << 7) | 0x23u; }
        static uint EncodeRvB(int f3, int rs1, int rs2, int off) { uint u = (uint)off; return (((u >> 12) & 1u) << 31) | (((u >> 5) & 0x3Fu) << 25) | ((uint)(rs2 & 31) << 20) | ((uint)(rs1 & 31) << 15) | ((uint)(f3 & 7) << 12) | (((u >> 1) & 0xFu) << 8) | (((u >> 11) & 1u) << 7) | 0x63u; }
        static uint EncodeRvJ(int rd, int off) { uint u = (uint)off; return (((u >> 20) & 1u) << 31) | (((u >> 1) & 0x3FFu) << 21) | (((u >> 11) & 1u) << 20) | (((u >> 12) & 0xFFu) << 12) | ((uint)(rd & 31) << 7) | 0x6Fu; }
        static uint EncodeRvCsrrci(int rd, int csr, int z5) { return (((uint)csr & 0xFFFu) << 20) | (((uint)z5 & 0x1Fu) << 15) | (7u << 12) | ((uint)(rd & 15) << 7) | 0x73u; }
        static uint EncodeRvCsrs(int csr, int rs1) { return (((uint)csr & 0xFFFu) << 20) | ((uint)(rs1 & 15) << 15) | (2u << 12) | 0x73u; }
        static ushort EncodeRvCAddi(int rd, int nz6) { uint u = (uint)nz6 & 0x3Fu; return (ushort)((((u >> 5) & 1u) << 12) | ((uint)(rd & 15) << 7) | ((u & 0x1Fu) << 2) | 1u); }
        static ushort EncodeRvCAddi16Sp(int imm) { uint u = (uint)imm & 0x3FFu; return (ushort)((3u << 13) | (((u >> 9) & 1u) << 12) | (2u << 7) | (((u >> 4) & 1u) << 6) | (((u >> 6) & 1u) << 5) | (((u >> 7) & 3u) << 3) | (((u >> 5) & 1u) << 2) | 1u); }
        static ushort EncodeRvCSwsp(int rs2, int uimm) { uint u = (uint)uimm; return (ushort)((6u << 13) | (((u >> 6) & 3u) << 7) | (((u >> 2) & 0xFu) << 9) | ((uint)(rs2 & 15) << 2) | 2u); }
        static ushort EncodeRvCLwsp(int rd, int uimm) { uint u = (uint)uimm; return (ushort)((2u << 13) | (((u >> 5) & 1u) << 12) | ((uint)(rd & 15) << 7) | (((u >> 2) & 7u) << 4) | (((u >> 6) & 3u) << 2) | 2u); }
        static ushort EncodeRvCLw(int rd, int rs1, int uimm) { uint u = (uint)uimm; return (ushort)((2u << 13) | (((u >> 3) & 7u) << 10) | ((uint)(rs1 - 8) << 7) | (((u >> 2) & 1u) << 6) | (((u >> 6) & 1u) << 5) | ((uint)(rd - 8) << 2)); }
        static ushort EncodeRvCSw(int rs2, int rs1, int uimm) { uint u = (uint)uimm; return (ushort)((6u << 13) | (((u >> 3) & 7u) << 10) | ((uint)(rs1 - 8) << 7) | (((u >> 2) & 1u) << 6) | (((u >> 6) & 1u) << 5) | ((uint)(rs2 - 8) << 2)); }
        static ushort EncodeRvCLi(int rd, int imm6) { uint u = (uint)imm6 & 0x3Fu; return (ushort)((2u << 13) | (((u >> 5) & 1u) << 12) | ((uint)(rd & 15) << 7) | ((u & 0x1Fu) << 2) | 1u); }
        static ushort EncodeRvCAndi(int rd, int imm6) { uint u = (uint)imm6 & 0x3Fu; return (ushort)((4u << 13) | (((u >> 5) & 1u) << 12) | (2u << 10) | ((uint)(rd - 8) << 7) | ((u & 0x1Fu) << 2) | 1u); }
        static ushort EncodeRvCSrai(int rd, int sh) { return (ushort)((4u << 13) | (1u << 10) | ((uint)(rd - 8) << 7) | (((uint)sh & 0x1Fu) << 2) | 1u); }
        static ushort EncodeRvCSlli(int rd, int sh) { return (ushort)(((uint)(rd & 15) << 7) | (((uint)sh & 0x1Fu) << 2) | 2u); }
        static ushort EncodeRvCSub(int rd, int rs2) { return (ushort)((4u << 13) | (3u << 10) | ((uint)(rd - 8) << 7) | ((uint)(rs2 - 8) << 2) | 1u); }
        static ushort EncodeRvCMv(int rd, int rs2) { return (ushort)((4u << 13) | ((uint)(rd & 15) << 7) | ((uint)(rs2 & 15) << 2) | 2u); }
        static ushort EncodeRvCJ(int off) { uint u = (uint)off; return (ushort)((5u << 13) | (((u >> 11) & 1u) << 12) | (((u >> 4) & 1u) << 11) | (((u >> 8) & 3u) << 9) | (((u >> 10) & 1u) << 8) | (((u >> 6) & 1u) << 7) | (((u >> 7) & 1u) << 6) | (((u >> 1) & 7u) << 3) | (((u >> 5) & 1u) << 2) | 1u); }
        static ushort EncodeRvCBeqz(int rs1, int off) { uint u = (uint)off; return (ushort)((6u << 13) | (((u >> 8) & 1u) << 12) | (((u >> 3) & 3u) << 10) | ((uint)(rs1 - 8) << 7) | (((u >> 6) & 3u) << 5) | (((u >> 1) & 3u) << 3) | (((u >> 5) & 1u) << 2) | 1u); }
        static ushort EncodeRvCBnez(int rs1, int off) { uint u = (uint)off; return (ushort)((7u << 13) | (((u >> 8) & 1u) << 12) | (((u >> 3) & 3u) << 10) | ((uint)(rs1 - 8) << 7) | (((u >> 6) & 3u) << 5) | (((u >> 1) & 3u) << 3) | (((u >> 5) & 1u) << 2) | 1u); }

        static byte[] BuildRvV10LockPollingPatch(uint patchBase)
        {
            const int X0 = 0, S0 = 8, S1 = 9, A3 = 13, A4 = 14, A5 = 15;
            var insns = new List<uint> {
                EncodeRvI(0x03, A4, 2, S0, 12),
                EncodeRvR(0x00, A4, A5, 6, A5),
                EncodeRvB(0, A5, X0, (9 - 2) * 4),
                EncodeRvLui(A4, 0x8406B000u),
                EncodeRvI(0x03, A3, 2, A4, 0x098),
                EncodeRvS(2, A4, A3, 0x7F8),
                EncodeRvI(0x13, A3, 0, X0, 1),
                EncodeRvS(2, A4, A3, 0x7FC),
                EncodeRvJ(X0, (int)(0x84067D38u - (patchBase + 8u * 4u))),
                EncodeRvLui(A4, 0x04009000u),
                EncodeRvI(0x03, A3, 4, A4, -1052),
                EncodeRvI(0x13, A5, 0, X0, 0xA5),
                EncodeRvB(1, A3, A5, (28 - 12) * 4),
                EncodeRvI(0x03, A3, 4, A4, -1051),
                EncodeRvI(0x13, A3, 7, A3, 0x20),
                EncodeRvB(0, A3, X0, (28 - 15) * 4),
                EncodeRvLui(A4, 0x8406B000u),
                EncodeRvI(0x03, A3, 2, A4, 0x7FC),
                EncodeRvB(0, A3, X0, (28 - 18) * 4),
                EncodeRvI(0x03, A3, 2, A4, 0x098),
                EncodeRvI(0x03, A5, 2, A4, 0x7F8),
                EncodeRvR(0x20, A5, A3, 0, A3),
                EncodeRvLui(A5, 0x0000F000u),
                EncodeRvB(7, A3, A5, (27 - 23) * 4),
                EncodeRvI(0x13, A5, 0, X0, 1),
                EncodeRvS(2, S1, A5, 0),
                EncodeRvJ(X0, (int)(0x84067D60u - (patchBase + 26u * 4u))),
                EncodeRvS(2, A4, X0, 0x7FC),
                EncodeRvJ(X0, (int)(0x84067D4Cu - (patchBase + 28u * 4u)))
            };
            byte[] bytes = new byte[insns.Count * 4];
            for (int i = 0; i < insns.Count; i++) Array.Copy(BitConverter.GetBytes(insns[i]), 0, bytes, i * 4, 4);
            return bytes;
        }

        static byte[] BuildRvV11AntiTearPatch()
        {
            const int X0 = 0, T1 = 6, T2 = 7, A0 = 10, A1 = 11, A4 = 14, A5 = 15;
            var buf = new List<byte>();
            Action<ushort> add16 = (h) => { buf.Add((byte)(h & 0xFF)); buf.Add((byte)(h >> 8)); };
            Action<uint> add32 = (w) => { buf.AddRange(BitConverter.GetBytes(w)); };
            add32(EncodeRvLui(T1, 0x421F0000u));
            add32(EncodeRvI(0x13, T2, 0, X0, 64));
            add32(EncodeRvI(0x03, A4, 2, T1, 0x34));
            add16(0x8B05);
            add16(EncodeRvCBeqz(A4, (int)(0x84069AB6u - 0x84069AACu)));
            add16(0x13FD);
            add32(EncodeRvB(1, T2, X0, unchecked((int)(0x84069AA6u - 0x84069AB0u))));
            add16(EncodeRvCJ((int)(0x84069B48u - 0x84069AB4u)));
            add32(EncodeRvI(0x03, A4, 4, A5, 2));
            add16(0x86BA);
            add32(EncodeRvI(0x13, A4, 7, A4, 32));
            add16(EncodeRvCBeqz(A4, (int)(0x84069AEEu - 0x84069AC0u)));
            add32(EncodeRvAuipc(A4, 0x00001000u));
            add32(EncodeRvS(0, A4, X0, (int)(0x8406B144u - 0x8406AAC2u)));
            add32(EncodeRvI(0x03, A4, 4, A5, 3));
            add32(EncodeRvI(0x13, T1, 0, X0, 183));
            add32(EncodeRvI(0x13, A4, 7, A4, 247));
            add32(EncodeRvB(1, A4, T1, (int)(0x84069B0Au - 0x84069AD6u)));
            add16(0x43D8);
            add32(EncodeRvS(1, A0, A4, 0));
            add16(0x8341);
            add32(EncodeRvS(1, A1, A4, 0));
            add16(0x4501);
            return buf.ToArray();
        }

        sealed class RvBlockAsm
        {
            public readonly uint BaseAddr;
            public readonly List<byte> Buf = new List<byte>();
            public readonly Dictionary<string, uint> Labels = new Dictionary<string, uint>();
            readonly List<Tuple<int, string, string, uint, int, int, int>> _fixups = new List<Tuple<int, string, string, uint, int, int, int>>();
            public RvBlockAsm(uint b) { BaseAddr = b; }
            public uint Pc { get { return BaseAddr + (uint)Buf.Count; } }
            public void Label(string n) { Labels[n] = Pc; }
            public void E16(ushort h) { Buf.Add((byte)(h & 0xFF)); Buf.Add((byte)(h >> 8)); }
            public void E32(uint w) { Buf.AddRange(BitConverter.GetBytes(w)); }
            public void FixC(string k, string l, uint a, int r1) { _fixups.Add(Tuple.Create(Buf.Count, k, l, a, r1, 0, 0)); E16(0); }
            public void Fix32(string k, string l, uint a, int f3, int r1, int r2) { _fixups.Add(Tuple.Create(Buf.Count, k, l, a, f3, r1, r2)); E32(0); }
            public byte[] Resolve(Dictionary<string, uint> ext)
            {
                byte[] arr = Buf.ToArray();
                foreach (var fx in _fixups)
                {
                    int pos = fx.Item1; string k = fx.Item2; string l = fx.Item3; uint tgt = fx.Item4;
                    if (l != null) tgt = Labels.ContainsKey(l) ? Labels[l] : ext[l];
                    int off = unchecked((int)(tgt - (BaseAddr + (uint)pos)));
                    if (k == "c.j") { ushort h = EncodeRvCJ(off); arr[pos] = (byte)(h & 0xFF); arr[pos + 1] = (byte)(h >> 8); }
                    else if (k == "c.beqz") { ushort h = EncodeRvCBeqz(fx.Item5, off); arr[pos] = (byte)(h & 0xFF); arr[pos + 1] = (byte)(h >> 8); }
                    else if (k == "c.bnez") { ushort h = EncodeRvCBnez(fx.Item5, off); arr[pos] = (byte)(h & 0xFF); arr[pos + 1] = (byte)(h >> 8); }
                    else if (k == "b") Array.Copy(BitConverter.GetBytes(EncodeRvB(fx.Item5, fx.Item6, fx.Item7, off)), 0, arr, pos, 4);
                    else if (k == "j") Array.Copy(BitConverter.GetBytes(EncodeRvJ(fx.Item5, off)), 0, arr, pos, 4);
                }
                return arr;
            }
        }

        static void BuildRvV12Patches(out byte[] islandBlob200, out byte[] inPlace1_74, out byte[] inPlace2_28)
        {
            const int X0 = 0, T0 = 5, T1 = 6, T2 = 7, S0 = 8, S1 = 9, A0 = 10, A1 = 11, A3 = 13, A4 = 14, A5 = 15;
            var ia = new RvBlockAsm(RV_ISLAND_RAM_BASE);
            ia.Label("entry");
            ia.E16(EncodeRvCAddi16Sp(-16)); ia.E16(EncodeRvCSwsp(S0, 0)); ia.E16(EncodeRvCSwsp(S1, 4));
            uint pcAu = ia.Pc; ia.E32(EncodeRvAuipc(S0, 0)); ia.E32(EncodeRvI(0x13, S0, 0, S0, unchecked((int)(RV_DIAG_RAM_BASE - pcAu))));
            ia.E32(EncodeRvLui(T1, 0x421F0000u)); ia.E32(EncodeRvI(0x03, A4, 2, T1, 0x34)); ia.E16(EncodeRvCAndi(A4, 1)); ia.FixC("c.bnez", "first_busy", 0, A4);
            ia.E16(EncodeRvCLw(A3, S0, 0)); ia.E16(EncodeRvCAddi(A3, 1)); ia.E16(EncodeRvCSw(A3, S0, 0)); ia.E16(EncodeRvCLi(T0, 0)); ia.FixC("c.j", "enter_crit", 0, 0);
            ia.Label("first_busy");
            ia.E16(EncodeRvCLw(A4, S0, 4)); ia.E16(EncodeRvCAddi(A4, 1)); ia.E16(EncodeRvCSw(A4, S0, 4)); ia.E16(EncodeRvCLi(T2, 0));
            ia.E32(EncodeRvLui(T0, 0x42150000u)); ia.E32(EncodeRvI(0x03, S1, 2, T0, 0x218));
            ia.Label("wait_loop");
            ia.E32(EncodeRvI(0x03, A3, 2, T0, 0x218)); ia.E16(EncodeRvCSub(A3, S1));
            ia.E32(EncodeRvI(0x03, A4, 2, T1, 0x34)); ia.E16(EncodeRvCAndi(A4, 1)); ia.FixC("c.beqz", "wait_done", 0, A4);
            ia.E16(EncodeRvCLi(A4, 16)); ia.Fix32("b", "wait_loop", 0, 7, A4, A3);
            ia.Fix32("b", "chk_cap", 0, 1, T2, X0); ia.E16(EncodeRvCLi(T2, 1));
            ia.E16(EncodeRvCLw(A4, S0, 8)); ia.E16(EncodeRvCAddi(A4, 1)); ia.E16(EncodeRvCSw(A4, S0, 8));
            ia.Label("chk_cap");
            ia.E16(EncodeRvCLi(A4, 31)); ia.Fix32("b", "wait_loop", 0, 6, A3, A4);
            ia.Label("wait_done");
            ia.E32(EncodeRvI(0x03, T2, 2, S0, 16)); ia.Fix32("b", "enter_crit", 0, 7, T2, A3); ia.E16(EncodeRvCSw(A3, S0, 16));
            ia.Label("enter_crit");
            ia.E32(EncodeRvCsrrci(T2, 0x300, 8)); ia.FixC("c.bnez", "crit_read", 0, A4);
            ia.E32(EncodeRvI(0x03, A4, 2, T1, 0x34)); ia.E16(EncodeRvCAndi(A4, 1)); ia.FixC("c.bnez", "crit_rebusy", 0, A4);
            ia.Label("crit_read");
            ia.E32(EncodeRvI(0x03, A3, 4, A5, 2)); ia.E32(EncodeRvI(0x03, T0, 4, A5, 3)); ia.E16(EncodeRvCLw(A4, A5, 4));
            ia.E32(EncodeRvI(0x13, T2, 7, T2, 8)); ia.E32(EncodeRvCsrs(0x300, T2));
            ia.E16(EncodeRvCLwsp(S0, 0)); ia.E16(EncodeRvCLwsp(S1, 4)); ia.E16(EncodeRvCAddi16Sp(16));
            ia.Fix32("j", null, 0x84069AA2u, X0, 0, 0);
            ia.Label("crit_rebusy");
            ia.E32(EncodeRvI(0x13, T2, 7, T2, 8)); ia.E32(EncodeRvCsrs(0x300, T2));
            ia.Fix32("b", "first_busy", 0, 0, T0, X0); ia.E16(EncodeRvCLi(T2, 0)); ia.FixC("c.j", "wait_loop", 0, 0);
            while (ia.Buf.Count < 160) ia.E16(0x0001);

            var ib = new RvBlockAsm(0x8406B7E4u);
            uint pcJ = ib.Pc; ib.E32(EncodeRvAuipc(T1, 0));
            ib.E32(EncodeRvI(0x03, A5, 2, T1, unchecked((int)(0x8406B7DCu - pcJ))));
            ib.E16(EncodeRvCAddi(A5, 1));
            ib.E32(EncodeRvS(2, T1, A5, unchecked((int)(0x8406B7DCu - pcJ))));
            ib.E16(EncodeRvCLi(A0, 0)); ib.Fix32("j", null, 0x84069AE8u, X0, 0, 0);

            islandBlob200 = new byte[RV_ISLAND_TOTAL_LEN];
            Array.Copy(ia.Resolve(null), 0, islandBlob200, 0, 160);
            Array.Copy(ib.Resolve(null), 0, islandBlob200, 180, 20);

            var ip1 = new RvBlockAsm(RV_DMA_PATCH_VA);
            ip1.Fix32("j", null, RV_ISLAND_RAM_BASE, X0, 0, 0);
            ip1.E32(EncodeRvI(0x13, A5, 7, A3, 32)); ip1.FixC("c.beqz", "no_motion", 0, A5);
            uint pcZ = ip1.Pc; ip1.E32(EncodeRvAuipc(T2, 0x00001000u));
            ip1.E32(EncodeRvS(0, T2, X0, unchecked((int)(0x8406B144u - (pcZ + 0x1000u)))));
            ip1.Label("chk_b7");
            ip1.E32(EncodeRvI(0x13, T0, 7, T0, 247)); ip1.E32(EncodeRvI(0x13, T1, 0, X0, 183));
            ip1.Fix32("b", null, 0x84069B0Au, 1, T0, T1);
            ip1.E32(EncodeRvS(1, A0, A4, 0));
            ip1.E16(EncodeRvCMv(A5, A4)); ip1.E16(EncodeRvCSlli(A5, 16)); ip1.E16(EncodeRvCSrai(A5, 16));
            ip1.E16(EncodeRvCSrai(A4, 16)); ip1.E32(EncodeRvS(1, A1, A4, 0));
            ip1.E16(EncodeRvCLi(A0, 2));
            ip1.Label("j255_lp"); ip1.Fix32("b", "j255_pos", 0, 5, A5, X0); ip1.E32(EncodeRvR(0x20, A5, X0, 0, A5));
            ip1.Label("j255_pos"); ip1.E32(EncodeRvI(0x13, A5, 0, A5, -248)); ip1.E32(EncodeRvI(0x13, A5, 3, A5, 16));
            ip1.FixC("c.bnez", "j255_tramp", 0, A5); ip1.E16(EncodeRvCMv(A5, A4)); ip1.E16(EncodeRvCAddi(A0, -1));
            ip1.FixC("c.bnez", "j255_lp", 0, A0); ip1.E16(0x0001);

            var ip2 = new RvBlockAsm(RV_DMA_PART2_VA);
            ip2.Label("j255_tramp"); ip2.Fix32("j", null, 0x8406B7E4u, X0, 0, 0);
            ip2.Label("no_motion");
            uint pcNm = ip2.Pc; ip2.E32(EncodeRvAuipc(T2, 0x00001000u));
            ip2.E32(EncodeRvI(0x13, T2, 0, T2, unchecked((int)(0x8406B144u - (pcNm + 0x1000u)))));
            ip2.E32(EncodeRvI(0x03, T1, 4, T2, 0)); ip2.E16(EncodeRvCAddi(T1, 1)); ip2.E32(EncodeRvS(0, T2, T1, 0));
            ip2.E16(EncodeRvCLi(T2, 2)); ip2.Fix32("b", null, ip1.Labels["chk_b7"], 7, T2, T1);

            var ext = new Dictionary<string, uint> { { "no_motion", ip2.Labels["no_motion"] }, { "j255_tramp", ip2.Labels["j255_tramp"] } };
            inPlace1_74 = ip1.Resolve(ext);
            inPlace2_28 = ip2.Resolve(null);
        }

        // --- ARM Thumb-2 分支编码与更新器 SFX 解包/重打包工具 ---
        static byte[] EncodeBL(uint pc, uint target)
        {
            int offset = (int)(target - (pc + 4));
            int s = (offset >> 24) & 1, i1 = (offset >> 23) & 1, i2 = (offset >> 22) & 1;
            int j1 = (~(i1 ^ s)) & 1, j2 = (~(i2 ^ s)) & 1;
            ushort hw1 = (ushort)(0xF000 | (s << 10) | ((offset >> 12) & 0x3FF));
            ushort hw2 = (ushort)(0xD000 | (j1 << 13) | (j2 << 11) | ((offset >> 1) & 0x7FF));
            return new byte[] { (byte)(hw1 & 0xFF), (byte)(hw1 >> 8), (byte)(hw2 & 0xFF), (byte)(hw2 >> 8) };
        }
        static byte[] EncodeBW(uint pc, uint target)
        {
            int offset = (int)(target - (pc + 4));
            int s = (offset >> 24) & 1, i1 = (offset >> 23) & 1, i2 = (offset >> 22) & 1;
            int j1 = (~(i1 ^ s)) & 1, j2 = (~(i2 ^ s)) & 1;
            ushort hw1 = (ushort)(0xF000 | (s << 10) | ((offset >> 12) & 0x3FF));
            ushort hw2 = (ushort)(0x9000 | (j1 << 13) | (j2 << 11) | ((offset >> 1) & 0x7FF));
            return new byte[] { (byte)(hw1 & 0xFF), (byte)(hw1 >> 8), (byte)(hw2 & 0xFF), (byte)(hw2 >> 8) };
        }

        public static void ExtractFromUpdaterExe(string updaterExePath, out byte[] resBytes, out byte[] suit2Bytes)
        {
            const int zipStart = 0x1FA45, zipSizeOff = 0x1FA3D;
            byte[] exe = File.ReadAllBytes(updaterExePath);
            uint zipSize = BitConverter.ToUInt32(exe, zipSizeOff);
            resBytes = null;
            using (var ms = new MemoryStream(exe, zipStart, (int)zipSize, false))
            using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                foreach (var e in za.Entries)
                {
                    if (e.FullName.Equals("DeviceUpdater.resources", StringComparison.OrdinalIgnoreCase))
                    {
                        using (var s = e.Open())
                        using (var rms = new MemoryStream()) { s.CopyTo(rms); resBytes = rms.ToArray(); }
                        break;
                    }
                }
            }
            if (resBytes == null) throw new Exception("更新器内未找到 DeviceUpdater.resources");
            string tmp = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(tmp, resBytes);
                var chunks = new byte[920][];
                using (var rr = new ResourceReader(tmp))
                {
                    var en = rr.GetEnumerator();
                    while (en.MoveNext())
                    {
                        string k = (string)en.Key;
                        if (k.StartsWith("Suit2FWData")) chunks[int.Parse(k.Substring(11))] = (byte[])en.Value;
                    }
                }
                using (var ms = new MemoryStream())
                {
                    for (int i = 0; i < 920; i++) ms.Write(chunks[i], 0, chunks[i].Length);
                    suit2Bytes = ms.ToArray();
                }
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        static void VerifyStockSuit2(byte[] s2)
        {
            if (s2.Length != 942080) throw new Exception("母本 Suit2.bin 大小非法");
            if (BitConverter.ToUInt32(s2, 0) != 0x96F3B83D) throw new Exception("母本 MCUboot magic 非法");
            if (BitConverter.ToUInt32(s2, 12) != ORIG_IMG_SIZE) throw new Exception("母本 img_size 非法");
            if (!Sha256Lower(s2).Equals("069b584a7e4d49fbc27cc44cf2704b933694f71c1b8f01006e53baa1ba7a3472", StringComparison.OrdinalIgnoreCase))
                throw new Exception("母本 Suit2.bin 与官方 v1.04.01_r1 逐字节哈希不符！");
        }

        static void RebuildResources(string srcResPath, byte[] suit2, string dstResPath, string newVer2)
        {
            const int chunkSize = 1024;
            var entries = new List<DictionaryEntry>();
            using (var rr = new ResourceReader(srcResPath))
            {
                var en = rr.GetEnumerator();
                while (en.MoveNext()) entries.Add(new DictionaryEntry(en.Key, en.Value));
            }
            using (var rw = new ResourceWriter(dstResPath))
            {
                foreach (var e in entries)
                {
                    string k = (string)e.Key;
                    if (k == "DevFWVer2") rw.AddResource(k, newVer2);
                    else if (k.StartsWith("Suit2FWData"))
                    {
                        int idx = int.Parse(k.Substring(11));
                        byte[] c = new byte[chunkSize];
                        Array.Copy(suit2, idx * chunkSize, c, 0, chunkSize);
                        rw.AddResource(k, c);
                    }
                    else rw.AddResource(k, e.Value);
                }
                rw.Generate();
            }
        }

        static void RepackUpdaterExe(string stockExePath, string newResPath, string outExePath)
        {
            const int zipStart = 0x1FA45, zipSizeOff = 0x1FA3D, secDirOff = 0x118, checksumOff = 0xD8;
            byte[] stockBytes = File.ReadAllBytes(stockExePath);
            uint origZipSize = BitConverter.ToUInt32(stockBytes, zipSizeOff);
            byte[] newResBytes = File.ReadAllBytes(newResPath);
            byte[] newZipBytes;
            using (var origZipStream = new MemoryStream(stockBytes, zipStart, (int)origZipSize, false))
            using (var origZip = new ZipArchive(origZipStream, ZipArchiveMode.Read))
            using (var outZipStream = new MemoryStream())
            {
                using (var outZip = new ZipArchive(outZipStream, ZipArchiveMode.Create, true))
                {
                    foreach (var entry in origZip.Entries)
                    {
                        var dstEntry = outZip.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                        dstEntry.LastWriteTime = entry.LastWriteTime;
                        using (var dstStream = dstEntry.Open())
                        {
                            if (entry.FullName.Equals("DeviceUpdater.resources", StringComparison.OrdinalIgnoreCase))
                                dstStream.Write(newResBytes, 0, newResBytes.Length);
                            else using (var srcStream = entry.Open()) srcStream.CopyTo(dstStream);
                        }
                    }
                }
                newZipBytes = outZipStream.ToArray();
            }
            byte[] outBytes = new byte[zipStart + newZipBytes.Length];
            Array.Copy(stockBytes, 0, outBytes, 0, zipStart);
            Array.Copy(newZipBytes, 0, outBytes, zipStart, newZipBytes.Length);
            Array.Copy(BitConverter.GetBytes((uint)newZipBytes.Length), 0, outBytes, zipSizeOff, 4);
            for (int i = 0; i < 8; i++) outBytes[secDirOff + i] = 0;
            uint newCk = CalcPeChecksum(outBytes, checksumOff);
            Array.Copy(BitConverter.GetBytes(newCk), 0, outBytes, checksumOff, 4);
            File.WriteAllBytes(outExePath, outBytes);
        }

        static void VerifyPackedUpdaterExe(string targetExePath, byte[] expectedSuit2, string expectedVer2)
        {
            byte[] exeBytes = File.ReadAllBytes(targetExePath);
            if (BitConverter.ToUInt32(exeBytes, 0xD8) != CalcPeChecksum(exeBytes, 0xD8)) throw new Exception("PE checksum invalid");
            if (BitConverter.ToUInt64(exeBytes, 0x118) != 0) throw new Exception("SecDir not zeroed");
            const int zipStart = 0x1FA45;
            uint zipSize = BitConverter.ToUInt32(exeBytes, 0x1FA3D);
            if (zipStart + zipSize != exeBytes.Length) throw new Exception("ZIP EOF mismatch");
            byte[] embeddedRes, embeddedSuit2;
            ExtractFromUpdaterExe(targetExePath, out embeddedRes, out embeddedSuit2);
            if (!Sha256Lower(embeddedSuit2).Equals(Sha256Lower(expectedSuit2), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Embedded Suit2 SHA-256 mismatch");
            string tmp = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(tmp, embeddedRes);
                string ver2 = null;
                using (var rr = new ResourceReader(tmp))
                {
                    var en = rr.GetEnumerator();
                    while (en.MoveNext())
                        if ((string)en.Key == "DevFWVer2") { ver2 = (string)en.Value; break; }
                }
                if (ver2 != expectedVer2) throw new Exception("DevFWVer2 mismatch: got " + ver2);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        static uint CalcPeChecksum(byte[] data, int checksumOff)
        {
            ulong sum = 0;
            for (int i = 0; i < data.Length; i += 2)
            {
                if (i == checksumOff || i == checksumOff + 2) continue;
                ushort w = (i + 1 < data.Length) ? (ushort)(data[i] | (data[i + 1] << 8)) : data[i];
                sum += w; sum = (sum & 0xFFFF) + (sum >> 16);
            }
            sum = (sum & 0xFFFF) + (sum >> 16);
            return (uint)((sum + (ulong)data.Length) & 0xFFFFFFFF);
        }

        public static string Sha256Lower(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
    }
}
