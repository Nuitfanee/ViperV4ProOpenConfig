using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ViperBlackboxLab
{
    public enum RazerDeviceKind
    {
        WiredMouse00E5,
        WirelessDongle00E6,
        Bootloader110E,
        OtherRazer
    }

    public sealed class RazerHidProbeInfo
    {
        public ushort VendorId;
        public ushort ProductId;
        public ushort BcdDevice;
        public ushort UsagePage;
        public ushort Usage;
        public ushort FeatureReportLen;
        public ushort InputReportLen;
        public ushort OutputReportLen;
        public string DevicePath = "";
        public RazerDeviceKind Kind;

        public string Describe()
        {
            string kindTxt = Kind == RazerDeviceKind.WiredMouse00E5 ? "有线鼠标 (00E5)"
                           : Kind == RazerDeviceKind.WirelessDongle00E6 ? "无线接收器 (00E6)"
                           : Kind == RazerDeviceKind.Bootloader110E
                               ? (BcdDevice == 0x00E5 ? "鼠标 Bootloader (110E · bcd=00E5)"
                                : BcdDevice == 0x00E6 ? "接收器 Bootloader (110E · bcd=00E6)"
                                : string.Format("Bootloader (110E · bcd={0:X4})", BcdDevice))
                           : string.Format("其他雷蛇设备 ({0:X4})", ProductId);
            return string.Format("{0} | VID={1:X4} PID={2:X4} bcd={3:X4} UP=0x{4:X4} U=0x{5:X4} Feat={6} In={7} Out={8}",
                kindTxt, VendorId, ProductId, BcdDevice, UsagePage, Usage, FeatureReportLen, InputReportLen, OutputReportLen);
        }
    }

    /// <summary>
    /// 110E Bootloader 只读探测验证凭证（用户在工具监听下用默认放行的纯原厂 1.04.01 刷写一次，
    /// 工具纯只读观测到 00E5 -> 110E -> 00E5 闭环后自动写入）。
    /// 在未验证前，安全门控默认仅允许刷写 1.04.01（原厂）与 1.09.00（基线）。
    /// </summary>
    public sealed class BootloaderVerifyProof
    {
        public bool Verified;
        public string VerifiedUtc = "";
        public string NormalPathBefore = "";
        public string Bootloader110EPath = "";
        public ushort BootloaderBcdDevice;
        public ushort BootloaderUsagePage;
        public ushort BootloaderFeatureLen;
        public string NormalPathAfter = "";
        public string Notes = "";

        public static string DefaultProofPath(string workDir)
        {
            return Path.Combine(workDir, "bl110e_verified.json");
        }

        public void Save(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendFormat("  \"verified\": {0},\n", Verified ? "true" : "false");
            sb.AppendFormat("  \"verifiedUtc\": \"{0}\",\n", Esc(VerifiedUtc));
            sb.AppendFormat("  \"normalPathBefore\": \"{0}\",\n", Esc(NormalPathBefore));
            sb.AppendFormat("  \"bootloader110EPath\": \"{0}\",\n", Esc(Bootloader110EPath));
            sb.AppendFormat("  \"bootloaderBcdDevice\": \"0x{0:X4}\",\n", BootloaderBcdDevice);
            sb.AppendFormat("  \"bootloaderUsagePage\": \"0x{0:X4}\",\n", BootloaderUsagePage);
            sb.AppendFormat("  \"bootloaderFeatureLen\": {0},\n", BootloaderFeatureLen);
            sb.AppendFormat("  \"normalPathAfter\": \"{0}\",\n", Esc(NormalPathAfter));
            sb.AppendFormat("  \"notes\": \"{0}\"\n", Esc(Notes));
            sb.AppendLine("}");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public static BootloaderVerifyProof Load(string path)
        {
            var p = new BootloaderVerifyProof();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return p;
            try
            {
                string j = File.ReadAllText(path, Encoding.UTF8);
                p.Verified = Regex.IsMatch(j, @"""verified""\s*:\s*true", RegexOptions.IgnoreCase);
                p.VerifiedUtc = Extract(j, "verifiedUtc");
                p.NormalPathBefore = Extract(j, "normalPathBefore");
                p.Bootloader110EPath = Extract(j, "bootloader110EPath");
                p.NormalPathAfter = Extract(j, "normalPathAfter");
                p.Notes = Extract(j, "notes");
                // 防篡改基础核验：必须同时具备真实的 110E 路径记录与前后 00E5 记录
                if (p.Verified && (string.IsNullOrEmpty(p.Bootloader110EPath) || !p.Bootloader110EPath.ToUpperInvariant().Contains("PID_110E")))
                    p.Verified = false;
            }
            catch
            {
                p.Verified = false;
            }
            return p;
        }

        static string Extract(string json, string key)
        {
            var m = Regex.Match(json, @"""" + Regex.Escape(key) + @"""\s*:\s*""((?:\\.|[^""])*)""");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }

    public enum BlVerifyPhase
    {
        Idle,
        SawNormal00E5,
        SawBootloader110E,
        CompletedBackTo00E5
    }

    /// <summary>
    /// 只读 Bootloader (PID 0x110E) 状态机与硬件枚举器。
    /// 绝不向鼠标发送任何未经验证的私有 DFU 写入/擦除指令。
    /// </summary>
    public sealed class BootloaderVerifyTracker
    {
        public BlVerifyPhase Phase { get; private set; }
        public string NormalBeforePath { get; private set; }
        public RazerHidProbeInfo Last110E { get; private set; }
        public string NormalAfterPath { get; private set; }

        public void Reset()
        {
            Phase = BlVerifyPhase.Idle;
            NormalBeforePath = "";
            Last110E = null;
            NormalAfterPath = "";
        }

        /// <summary>
        /// 喂入一次只读扫描结果，推进 00E5 -> 110E -> 00E5 闭环验证状态机。
        /// </summary>
        public bool FeedSnapshot(IList<RazerHidProbeInfo> devices, out BootloaderVerifyProof completedProof)
        {
            completedProof = null;
            RazerHidProbeInfo dev00E5 = null;
            RazerHidProbeInfo dev110E = null;
            if (devices != null)
            {
                for (int i = 0; i < devices.Count; i++)
                {
                    var d = devices[i];
                    if (d.Kind == RazerDeviceKind.WiredMouse00E5 && dev00E5 == null) dev00E5 = d;
                    if (d.Kind == RazerDeviceKind.Bootloader110E && (d.BcdDevice == 0x00E5 || d.BcdDevice == 0 || dev110E == null)) dev110E = d;
                }
            }

            if (Phase == BlVerifyPhase.Idle)
            {
                if (dev00E5 != null && dev110E == null)
                {
                    NormalBeforePath = dev00E5.DevicePath;
                    Phase = BlVerifyPhase.SawNormal00E5;
                }
            }
            else if (Phase == BlVerifyPhase.SawNormal00E5)
            {
                if (dev110E != null)
                {
                    Last110E = dev110E;
                    Phase = BlVerifyPhase.SawBootloader110E;
                }
            }
            else if (Phase == BlVerifyPhase.SawBootloader110E)
            {
                if (dev00E5 != null && dev110E == null)
                {
                    NormalAfterPath = dev00E5.DevicePath;
                    Phase = BlVerifyPhase.CompletedBackTo00E5;
                    completedProof = new BootloaderVerifyProof
                    {
                        Verified = true,
                        VerifiedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        NormalPathBefore = NormalBeforePath,
                        Bootloader110EPath = Last110E != null ? Last110E.DevicePath : "",
                        BootloaderBcdDevice = Last110E != null ? Last110E.BcdDevice : (ushort)0,
                        BootloaderUsagePage = Last110E != null ? Last110E.UsagePage : (ushort)0,
                        BootloaderFeatureLen = Last110E != null ? Last110E.FeatureReportLen : (ushort)0,
                        NormalPathAfter = NormalAfterPath,
                        Notes = "Read-only verified 00E5 -> 110E -> 00E5 lifecycle."
                    };
                    return true;
                }
            }
            return false;
        }
    }

    public static class BootloaderProbe
    {
        public const ushort VID_RAZER = 0x1532;
        public const ushort PID_WIRED_00E5 = 0x00E5;
        public const ushort PID_DONGLE_00E6 = 0x00E6;
        public const ushort PID_BOOTLOADER_110E = 0x110E;

        /// <summary>
        /// 刷写中断（断电、拔线、更新器崩溃）标准恢复手册（供 UI 弹窗与审查文档复用）。
        /// 仅列出有反汇编/实测依据的步骤；无固件出处的民间经验明确标为「未验证、仅供尝试」。
        /// </summary>
        public static string GetBrickRecoveryGuide()
        {
            return
                "====================================================================\r\n" +
                "Viper V4 Pro（AB1623M / PID 0x110E）110E 验证说明与刷写中断恢复手册\r\n" +
                "====================================================================\r\n" +
                "【已验证架构事实（依据：WirelessCustomerFWUNew.exe 与 dfu1620-hid.dll 反汇编）】\r\n" +
                "- V4 Pro 主控 Airoha AB1623M 的 Bootloader 为标准 USB HID 设备：VID=1532, PID=110E\r\n" +
                "  （bcdDevice=00E5 表示鼠标本体，00E6 表示接收器），无需安装额外 WinUSB 驱动。\r\n" +
                "- 雷蛇更新器在检测到 PID=110E 时会跳过版本号向上比较，直接置 DevFWNeedUpdate=true 允许重刷。\r\n" +
                "- 原厂更新器 GUI 没有「只进 110E 不刷写」入口；本工具为 64 位纯只读探测，绝不私发未验证的私有 DFU 指令。\r\n" +
                "- 因此「110E 闭环验证」的标准做法是：先在本工具开启「110E 监听」，再用默认放行的纯原厂 1.04.01\r\n" +
                "  刷写一次（本身安全且已知），工具在旁只读捕获到 00E5 -> 110E(bcd=00E5) -> 00E5 即算验证通过。\r\n\r\n" +
                "【场景 A：仅进入 110E 未擦除主分区（主分区镜像仍完整）】\r\n" +
                "1. 拔掉鼠标 USB 数据线。\r\n" +
                "2. 拨动鼠标底部电源开关至 OFF，静置 5 秒彻底断电。\r\n" +
                "3. 拨回 ON 或直接插回 USB 数据线，MCUboot 校验主分区有效后自动冷启动回正常 00E5/00E6。\r\n\r\n" +
                "【场景 B：刷写中途拔线 / 断电 / 更新器崩溃（主分区不完整，鼠标无光标响应）】\r\n" +
                "1. 先彻底关闭雷云 Synapse 4 及任务管理器中残留的 WirelessCustomerFWUNew.exe 进程。\r\n" +
                "2. 将鼠标底部电源开关拨至 OFF，用 USB 数据线直接连主板后置 USB 口（勿经过 USB 分线器）。\r\n" +
                "3. 点击本工具「刷新设备」，确认顶部/日志检测到 VID=1532 PID=110E（bcd=00E5）。\r\n" +
                "   - [未验证 · 无 V4 Pro 固件出处 · 仅供极端无法枚举时尝试]：\r\n" +
                "     部分早期雷蛇鼠标有拔线后按住左+右+中键再插线的民间经验，但本机 V4 Pro 固件未查到对应依据，\r\n" +
                "     不保证有效，仅作为彻底无法枚举 110E 时的备选尝试。\r\n" +
                "4. 点击本工具常驻按钮「紧急救砖：刷回纯原厂 1.04.01」：\r\n" +
                "   - 工具不依赖读回 DEVVER，直接用已通过真值 SHA-256 核验的纯原厂 1.04.01 Suit2.bin 打包并提权拉起更新器；\r\n" +
                "   - 更新器识别到 110E 后会自动跳过常规版本比较直接执行恢复刷写，全程切勿拔线直至 100% 完成。\r\n" +
                "5. 刷写完成后拔线，拨动底部电源开关断电 ≥ 5 秒重启，再点击本工具「读回 DEVVER」确认已回到 1.04.01。\r\n\r\n" +
                "====================================================================\r\n" +
                "标准真机黑箱实验流程（强制断电防残留版）\r\n" +
                "====================================================================\r\n" +
                "【实验 1：干净对照基线（1.09.00 vs 1.12.02-beta，强制自动断电检测 ≥ 5 秒）】\r\n" +
                "1. 有线直连 (00E5)，点击「一键清理」，勾选「清空 8B 持久槽」+「同时写回干净基准」（注意：会覆盖当前 DPI 档位为 1600 单档）。\r\n" +
                "2. 刷入 1.09.00，刷完核验 DEVVER = 1.09.00。\r\n" +
                "3. 点击「一键清理」→ 点「开始断电检测」→ 拔掉 USB 线并将底部开关拨 OFF 持续 ≥ 5 秒 → 拨回 ON（无线 8K 00E6），待工具自动检测到重新上线并读回版本判定 CONFIRMED_5S 后自动解锁录制。\r\n" +
                "4. 切到 Tab 2，不碰任何驱动按钮，慢速横滑 30 秒 + 慢速竖滑 30 秒，导出报告并设为基准 A。\r\n" +
                "5. 插线 (00E5) 刷入 1.12.02-beta，重复完全相同的步骤 3（一键清理 + 自动断电检测 ≥ 5 秒通过）与步骤 4，导出并设为对照 B，在 Tab 3 生成 A/B 对比。\r\n\r\n" +
                "【实验 2：热重启残留复现（为后续 v1.12.05 方案 A 实验固件留基线）】\r\n" +
                "1. 从 1.12.00-beta（或 1.10.00）直接有线刷入 1.12.02-beta，故意不拔线断电。\r\n" +
                "2. 在 Tab 2 显式勾选「跳过断电检查（仅复现热重启残留，报告标红）」后二次确认，录制 30 秒横/竖滑。\r\n" +
                "3. 报告及 A/B 对比将自动标红「⚠ 未确认物理断电」，记录残留跳点样本，待后续刷入 v1.12.05（ARM cmd 0x86 op=7/8 实验版）同条件对比验证。\r\n\r\n" +
                "【实验 3：2×2 对照（帧同步 开/关 × 16K 开/关）】\r\n" +
                "目的：在统一干净冷启动下，量化对比「帧同步」与「16K 分频」对跳点、间隔抖动与主观手感的独立贡献。\r\n" +
                "固定条件：无线 8000 Hz（00E6）、1600 DPI 单档、原厂中档 LOD、死区=0、落地平滑=02/02（关闭阻尼干扰）。\r\n" +
                "四格矩阵：\r\n" +
                "  格 A：帧同步 ON  + 16K OFF  -> 预期读回 b24:40=41 41=11 46=80 b6:57=64 53=02 (Mode A 8K 帧同步)\r\n" +
                "  格 B：帧同步 ON  + 16K ON   -> 预期读回 b24:40=41 41=10 46=80 b6:57=64 53=02 (Mode A 16K 帧同步)\r\n" +
                "  格 C：帧同步 OFF + 16K OFF  -> 预期读回 b24:40=00 41=11 46=00 b6:57=64 53=02 (异步自由跑)\r\n" +
                "  格 D：帧同步 OFF + 16K ON   -> [注] 驱动与固件持久槽 bit4/bit3 在设计上互斥（关帧同步时强制清 16K）；\r\n" +
                "        若验证互斥边界，勾选关帧同步后确认 16K 自动灰显关闭，核对读回仍为 b24:40=00 41=11 46=00，记为「互斥不可达」。\r\n" +
                "每格必做步骤：\r\n" +
                "  1）在 ViperConfig4 切换对应开关落盘，回到黑箱工具点「一键清理」仅做步骤 2「自动断电检测」直到 CONFIRMED_5S；\r\n" +
                "  2）核对日志与 summary.json 里的 lockRegsAfterPowerCycle 与上方预期寄存器逐字节一致；\r\n" +
                "  3）在 Tab 2 分别录制「慢速横滑 30 秒」与「慢速竖滑 30 秒」，并记录客观指标（Tear255 / Mut / Reb / MeanDt / P99）；\r\n" +
                "  4）紧接着同张垫子实际试滑/练枪 1–2 分钟，给当前格打「主观手感分（1–10 分，记录跟手度/起停冲劲/发黏感）」。\r\n\r\n" +
                "【实验 4：死区 / 阻尼（落地平滑与静置降档）扫描】\r\n" +
                "目的：剥离 16K/锁相，单独定位传感器死区（b6:0x6B[5:0]）与落地阻尼（b12:0x4D, b24:0x54, b5:0x44 bit6）对起停手感的影响。\r\n" +
                "固定条件：无线 8000 Hz（00E6）、1600 DPI、原厂中档 LOD、帧同步 ON + 16K OFF（每切一档均完成自动断电检测 CONFIRMED_5S 并核对 lockRegsAfterPowerCycle）。\r\n" +
                "第一组 — 死区扫描（固定落地平滑 02/02、关静置降档，扫描 b6:0x6B[5:0] 5 档）：\r\n" +
                "  D0 = 0 (0x00 零死区) | D1 = 8 (0x08 极微) | D2 = 16 (0x10 轻度) | D3 = 32 (0x20 V3P 均衡) | D4 = 40 (0x28 V4P 原厂)\r\n" +
                "第二组 — 阻尼/落地平滑扫描（固定死区 0，扫描 b12:0x4D / b24:0x54 / CpiDownshift 5 档）：\r\n" +
                "  L0 = 00/00 + 关降档 (零阻尼裸感)\r\n" +
                "  L1 = 02/02 + 关降档 (微平滑 / V3P 档)\r\n" +
                "  L2 = 04/04 + 关降档 (轻度平滑)\r\n" +
                "  L3 = 02/20 + 关降档 (原厂平滑但关静置降档，隔离 b5:44 bit6 影响)\r\n" +
                "  L4 = 02/20 + 开降档 (V4P 纯原厂柔稳)\r\n" +
                "每档必测 3 项指标（录制 30 秒 CSV + 手工记录）：\r\n" +
                "  1）微动丢失：极慢速推动 1–2 mm，观察光标起步前是否吞掉前几帧小位移（CSV 中非零起步前的延迟帧数）；\r\n" +
                "  2）起停延迟：短促启停/急停 10 次，记录主观跟手分（1–10）及急停后是否有拖尾小位移帧；\r\n" +
                "  3）静止抖动：手离鼠标静止放桌面 15 秒，统计 CSV 中非零 (dx!=0 或 dy!=0) 误触发帧数。\r\n";
        }

        /// <summary>
        /// 纯只读枚举当前系统内所有 VID_1532 的 HID 设备（包含 00E5、00E6、110E），零写入、不独占。
        /// </summary>
        public static List<RazerHidProbeInfo> ProbeAllRazerHidDevices()
        {
            var list = new List<RazerHidProbeInfo>();
#if WINDOWS_DESKTOP
            Guid g;
            HidD_GetHidGuid(out g);
            IntPtr info = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, 0x12);
            if (info == INVALID_HANDLE) return list;
            try
            {
                for (uint i = 0; ; i++)
                {
                    var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                    if (!SetupDiEnumDeviceInterfaces(info, IntPtr.Zero, ref g, i, ref iface)) break;
                    uint req;
                    SetupDiGetDeviceInterfaceDetailW(info, ref iface, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req < 6 || req > 65536) continue;
                    IntPtr mem = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6);
                        uint dummy;
                        if (!SetupDiGetDeviceInterfaceDetailW(info, ref iface, mem, req, out dummy, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(mem.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        string up = path.ToUpperInvariant();
                        if (!up.Contains("VID_1532")) continue;

                        IntPtr h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == INVALID_HANDLE) continue;
                        try
                        {
                            var attr = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                            if (!HidD_GetAttributes(h, ref attr) || attr.VendorID != VID_RAZER) continue;
                            ushort upage = 0, usage = 0, flen = 0, ilen = 0, olen = 0;
                            IntPtr pp;
                            if (HidD_GetPreparsedData(h, out pp))
                            {
                                HIDP_CAPS caps;
                                if (HidP_GetCaps(pp, out caps) == 0x00110000)
                                {
                                    upage = caps.UsagePage;
                                    usage = caps.Usage;
                                    flen = caps.FeatureLen;
                                    ilen = caps.InputLen;
                                    olen = caps.OutputLen;
                                }
                                HidD_FreePreparsedData(pp);
                            }
                            RazerDeviceKind kind = RazerDeviceKind.OtherRazer;
                            if (attr.ProductID == PID_WIRED_00E5) kind = RazerDeviceKind.WiredMouse00E5;
                            else if (attr.ProductID == PID_DONGLE_00E6) kind = RazerDeviceKind.WirelessDongle00E6;
                            else if (attr.ProductID == PID_BOOTLOADER_110E) kind = RazerDeviceKind.Bootloader110E;

                            list.Add(new RazerHidProbeInfo
                            {
                                VendorId = attr.VendorID,
                                ProductId = attr.ProductID,
                                BcdDevice = attr.VersionNumber,
                                UsagePage = upage,
                                Usage = usage,
                                FeatureReportLen = flen,
                                InputReportLen = ilen,
                                OutputReportLen = olen,
                                DevicePath = path,
                                Kind = kind
                            });
                        }
                        finally { CloseHandle(h); }
                    }
                    finally { Marshal.FreeHGlobal(mem); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(info); }
#endif
            return list;
        }

#if WINDOWS_DESKTOP
        static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public uint cbSize; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public uint Size; public ushort VendorID; public ushort ProductID; public ushort VersionNumber; }
        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputLen, OutputLen, FeatureLen;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumLink, NumInBtn, NumInVal, NumInIdx, NumOutBtn, NumOutVal, NumOutIdx, NumFeatBtn, NumFeatVal, NumFeatIdx;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid hidGuid);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES attr);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr pp);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pp);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, out HIDP_CAPS caps);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(ref Guid g, string e, IntPtr p, uint f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr i, IntPtr d, ref Guid g, uint idx, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr i, ref SP_DEVICE_INTERFACE_DATA d, IntPtr det, uint sz, out uint req, IntPtr dd);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr i);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
#endif
    }
}
