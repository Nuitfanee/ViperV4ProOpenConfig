using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ViperConfig4;

namespace ViperBlackboxLab
{
    /// <summary>
    /// 统一黑箱测试基准配置（保证不同历史版本在同一份鼠标设置下对比）。
    /// </summary>
    public sealed class BaselineTestProfile
    {
        public string Name = "默认干净基准 (8K / 1600 DPI / 原厂LOD / 清空8B槽)";
        public int PollingRateHz = 8000;
        public int Dpi = 1600;
        public bool LodAsymmetric = false;
        public int LodPreset = 1;      // 对称 LOD: 0=低, 1=中(原厂默认), 2=高
        public int LodLift = 11;       // 非对称起抬
        public int LodLand = 3;        // 非对称落地
        public bool ClearPersistent8B = true;
        public bool DisableDynamicSens = true;
        public bool ZeroRotationAngle = true;
    }

    /// <summary>
    /// 可序列化的硬件配置快照（附带在每次固件切换与每次录制日志里）。
    /// </summary>
    public sealed class LabSettingsSnapshot
    {
        public string CapturedUtc = "";
        public string FirmwareVersion = "-";
        public string DongleVersion = "-";
        public string ConnectionMode = "UNKNOWN"; // 00E5_WIRED / 00E6_WIRELESS
        public ushort Pid;
        public int PollingRateHz;
        public int ActiveDpiX;
        public int ActiveDpiY;
        public int ActiveStage;
        public bool LodAsymmetric;
        public int LodPreset;
        public int LodLift;
        public int LodLand;
        public bool DynEnabled;
        public int DynMode;
        public int RotationAngle;
        public bool HookActive;
        public bool PersistSupported;
        public bool PersistActive;
        public byte PersistFlags;
        public byte PersistDeadzone;
        public byte PersistLandA;
        public byte PersistLandB;
        public byte PersistFpsOverride;
        public bool PowerCycledConfirmed;
        public bool Clean8BExecuted;
        public bool PowerCycleSkipped;
        public double OfflineSeconds;
        public string LockRegsAfterPowerCycle = "";
        // 仅当用户显式勾选「测试结束后读一次 SPI 锁相寄存器」时才采集，默认 false 绝不触碰 SPI
        public bool OptionalSpiLockRead;
        public string OptionalSpiLockHex = "";

        public string PowerCycleStatusCode()
        {
            if (PowerCycledConfirmed) return "CONFIRMED_5S";
            if (PowerCycleSkipped) return "UNCONFIRMED_SKIPPED";
            return "UNCONFIRMED";
        }

        public string PowerCycleDisplayText()
        {
            if (PowerCycledConfirmed)
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "已自动检测通过 CONFIRMED_5S（实测连续掉线 {0:F1} 秒 ≥ 5.0 秒）", OfflineSeconds);
            if (PowerCycleSkipped) return "⚠ 未确认物理断电（用户跳过断电检查）";
            return "⚠ 未确认物理断电";
        }

        public string PersistSlotSummary()
        {
            if (!PersistSupported) return "N/A (原厂/无持久槽)";
            if (!PersistActive) return "CLEARED (未激活)";
            string tag = ((PersistFlags & 0x18) == 0x18) ? " [16K_ASYNC]"
                : (((PersistFlags & 0x10) != 0) ? " [FS_OFF/ASYNC]"
                : (((PersistFlags & 0x08) != 0) ? " [16K_LOCK]" : ""));
            return string.Format("ACTIVE flags=0x{0:X2}{5} dz={1} landA=0x{2:X2} landB=0x{3:X2} fpsOv={4}",
                PersistFlags, PersistDeadzone, PersistLandA, PersistLandB, PersistFpsOverride, tag);
        }

        public static LabSettingsSnapshot FromDeviceSnapshot(DeviceSnapshot s, bool powerCycled)
        {
            return FromDeviceSnapshot(s, powerCycled, false, false, 0.0);
        }

        public static LabSettingsSnapshot FromDeviceSnapshot(DeviceSnapshot s, bool powerCycled, bool clean8BExecuted, bool powerCycleSkipped)
        {
            return FromDeviceSnapshot(s, powerCycled, clean8BExecuted, powerCycleSkipped, 0.0);
        }

        public static LabSettingsSnapshot FromDeviceSnapshot(DeviceSnapshot s, bool powerCycled, bool clean8BExecuted, bool powerCycleSkipped, double offlineSeconds)
        {
            return FromDeviceSnapshot(s, powerCycled, clean8BExecuted, powerCycleSkipped, offlineSeconds, "");
        }

        public static LabSettingsSnapshot FromDeviceSnapshot(DeviceSnapshot s, bool powerCycled, bool clean8BExecuted, bool powerCycleSkipped, double offlineSeconds, string lockRegsAfterPowerCycle)
        {
            var snap = new LabSettingsSnapshot
            {
                CapturedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                PowerCycledConfirmed = powerCycled,
                Clean8BExecuted = clean8BExecuted,
                PowerCycleSkipped = !powerCycled && powerCycleSkipped,
                OfflineSeconds = powerCycled ? Math.Round(Math.Max(0.0, offlineSeconds), 1) : 0.0,
                LockRegsAfterPowerCycle = powerCycled ? (lockRegsAfterPowerCycle ?? "") : ""
            };
            if (s == null || !s.Connected) return snap;

            snap.FirmwareVersion = s.FirmwareVersion ?? "-";
            snap.DongleVersion = s.DongleVersion ?? "-";
            snap.Pid = s.Pid;
            snap.ConnectionMode = s.Pid == 0x00E5 ? "00E5_WIRED" : (s.Pid == 0x00E6 ? "00E6_WIRELESS" : string.Format("0x{0:X4}", s.Pid));
            snap.PollingRateHz = s.PollingRateHz;
            snap.ActiveStage = s.ActiveStage;
            if (s.Stages != null && s.ActiveStage >= 1 && s.ActiveStage <= s.Stages.Count)
            {
                snap.ActiveDpiX = s.Stages[s.ActiveStage - 1].X;
                snap.ActiveDpiY = s.Stages[s.ActiveStage - 1].Y;
            }
            snap.LodAsymmetric = s.LodAsymmetric;
            snap.LodPreset = s.LodPreset;
            snap.LodLift = s.LodLift;
            snap.LodLand = s.LodLand;
            snap.DynEnabled = s.DynEnabled;
            snap.DynMode = s.DynMode;
            snap.RotationAngle = s.RotationAngle;
            snap.HookActive = s.HookActive;
            if (s.Sensor != null)
            {
                snap.PersistSupported = s.Sensor.PersistSupported;
                snap.PersistActive = s.Sensor.PersistActive;
                snap.PersistFlags = s.Sensor.PersistFlags;
                snap.PersistDeadzone = s.Sensor.PersistDeadzone;
                snap.PersistLandA = s.Sensor.PersistLandA;
                snap.PersistLandB = s.Sensor.PersistLandB;
                snap.PersistFpsOverride = s.Sensor.PersistFpsOverride;
            }
            return snap;
        }

        public string ToJsonObject(string indent)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendFormat("{0}  \"capturedUtc\": \"{1}\",\n", indent, Esc(CapturedUtc));
            sb.AppendFormat("{0}  \"firmwareVersion\": \"{1}\",\n", indent, Esc(FirmwareVersion));
            sb.AppendFormat("{0}  \"dongleVersion\": \"{1}\",\n", indent, Esc(DongleVersion));
            sb.AppendFormat("{0}  \"connectionMode\": \"{1}\",\n", indent, Esc(ConnectionMode));
            sb.AppendFormat("{0}  \"pid\": \"0x{1:X4}\",\n", indent, Pid);
            sb.AppendFormat("{0}  \"pollingRateHz\": {1},\n", indent, PollingRateHz);
            sb.AppendFormat("{0}  \"activeDpiX\": {1},\n", indent, ActiveDpiX);
            sb.AppendFormat("{0}  \"activeDpiY\": {1},\n", indent, ActiveDpiY);
            sb.AppendFormat("{0}  \"lodAsymmetric\": {1},\n", indent, LodAsymmetric ? "true" : "false");
            sb.AppendFormat("{0}  \"lodPreset\": {1},\n", indent, LodPreset);
            sb.AppendFormat("{0}  \"lodLift\": {1},\n", indent, LodLift);
            sb.AppendFormat("{0}  \"lodLand\": {1},\n", indent, LodLand);
            sb.AppendFormat("{0}  \"dynEnabled\": {1},\n", indent, DynEnabled ? "true" : "false");
            sb.AppendFormat("{0}  \"rotationAngle\": {1},\n", indent, RotationAngle);
            sb.AppendFormat("{0}  \"hookActive\": {1},\n", indent, HookActive ? "true" : "false");
            sb.AppendFormat("{0}  \"persistSupported\": {1},\n", indent, PersistSupported ? "true" : "false");
            sb.AppendFormat("{0}  \"persistActive\": {1},\n", indent, PersistActive ? "true" : "false");
            sb.AppendFormat("{0}  \"persistFlags\": \"0x{1:X2}\",\n", indent, PersistFlags);
            sb.AppendFormat("{0}  \"persistDeadzone\": {1},\n", indent, PersistDeadzone);
            sb.AppendFormat("{0}  \"persistLandA\": \"0x{1:X2}\",\n", indent, PersistLandA);
            sb.AppendFormat("{0}  \"persistLandB\": \"0x{1:X2}\",\n", indent, PersistLandB);
            sb.AppendFormat("{0}  \"persistFpsOverride\": {1},\n", indent, PersistFpsOverride);
            sb.AppendFormat("{0}  \"powerCycledConfirmed\": {1},\n", indent, PowerCycledConfirmed ? "true" : "false");
            sb.AppendFormat("{0}  \"clean8BExecuted\": {1},\n", indent, Clean8BExecuted ? "true" : "false");
            sb.AppendFormat("{0}  \"powerCycleSkipped\": {1},\n", indent, PowerCycleSkipped ? "true" : "false");
            sb.AppendFormat("{0}  \"powerCycleStatus\": \"{1}\",\n", indent, PowerCycleStatusCode());
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0}  \"offlineSeconds\": {1:F1},\n", indent, OfflineSeconds);
            sb.AppendFormat("{0}  \"lockRegsAfterPowerCycle\": \"{1}\",\n", indent, Esc(LockRegsAfterPowerCycle));
            sb.AppendFormat("{0}  \"optionalSpiLockRead\": {1},\n", indent, OptionalSpiLockRead ? "true" : "false");
            sb.AppendFormat("{0}  \"optionalSpiLockHex\": \"{1}\"\n", indent, Esc(OptionalSpiLockHex));
            sb.AppendFormat("{0}}}", indent);
            return sb.ToString();
        }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }
    }

    public static class SettingsManager
    {
        /// <summary>
        /// 切换固件版本前自动保存硬件快照到 snapshots/ 目录，便于事后追溯配置漂移。
        /// </summary>
        public static string ArchiveSnapshotBeforeFlash(string workDir, string tag, LabSettingsSnapshot snap)
        {
            string dir = Path.Combine(workDir, "snapshots");
            Directory.CreateDirectory(dir);
            string safeTag = (tag ?? "unknown").Replace(" ", "_").Replace("/", "_").Replace("\\", "_");
            string file = Path.Combine(dir, string.Format("{0}_{1}_FW{2}.json",
                DateTime.Now.ToString("yyyyMMdd_HHmmss"), safeTag, (snap != null ? snap.FirmwareVersion : "unknown")));
            File.WriteAllText(file, (snap ?? new LabSettingsSnapshot()).ToJsonObject(""), new UTF8Encoding(false));
            return file;
        }

        /// <summary>
        /// 仅在非运动期由用户显式勾选时，附加读取一次 SPI 锁相/异步寄存器，与驱动共用 ViperTransport.ClassifyLiveRegs 判定。
        /// </summary>
        public static bool TryReadOptionalSpiLock(ViperTransport transport, LabSettingsSnapshot target)
        {
            if (transport == null || target == null) return false;
            try
            {
                LiveLockRegs regs;
                if (transport.ReadLiveLockRegs(out regs) && regs.Valid)
                {
                    var cls = ViperTransport.ClassifyLiveRegs(regs, true);
                    target.OptionalSpiLockRead = true;
                    target.OptionalSpiLockHex = string.Format("b24:40={0:X2} b24:41={1:X2} b24:46={2:X2} b6:57={3:X2} b6:53={4:X2} [{5}] {6}",
                        regs.B24_40, regs.B24_41, regs.B24_46, regs.B6_57, regs.B6_53, cls.Code, cls.Label);
                    return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 一键清理软件阶段：清空板载 8B 持久槽（补丁固件时执行，原厂自动跳过）+ 可选写回统一干净基准。
        /// 绝不触发固件内热路径或运行时重训；调用后需配合强制物理断电 ≥ 5 秒确认。
        /// </summary>
        public static bool ExecuteOneClickClean(
            ViperTransport transport,
            DeviceSnapshot curSnap,
            bool clearPersist8B,
            bool applyBaseline,
            BaselineTestProfile profile,
            out bool cleared8B,
            out string report)
        {
            cleared8B = false;
            var logs = new List<string>();
            if (transport == null || curSnap == null || !curSnap.Connected)
            {
                report = "设备未连接，跳过软件写入（仍可直接执行物理断电 ≥ 5 秒）。";
                return false;
            }

            bool allOk = true;
            bool hasPersistSlot = curSnap.HookActive || (curSnap.Sensor != null && curSnap.Sensor.PersistSupported);
            if (clearPersist8B)
            {
                if (hasPersistSlot)
                {
                    bool ok8 = transport.ClearPersistentSensor();
                    cleared8B = ok8;
                    allOk &= ok8;
                    logs.Add("清空 8B 持久槽 (Block_A102 +0x34): " + (ok8 ? "OK" : "FAIL"));
                }
                else
                {
                    logs.Add("清空 8B 持久槽: SKIP (原厂固件无自定义 8B 槽)");
                }
            }
            else
            {
                logs.Add("清空 8B 持久槽: SKIP (未勾选)");
            }

            if (applyBaseline)
            {
                var baseProfile = profile ?? new BaselineTestProfile();
                baseProfile.ClearPersistent8B = false; // 避免重复写一次 Flash
                string baseRep;
                bool okBase = ApplyBaselineProfile(transport, curSnap, baseProfile, out baseRep);
                allOk &= okBase;
                logs.Add("写回统一基准 => " + baseRep);
            }

            report = string.Join(" | ", logs.ToArray());
            return allOk;
        }

        /// <summary>
        /// 将鼠标统一归一化到指定测试基准（绝不自动切档重训），完成后提醒用户断电重启 5 秒。
        /// </summary>
        public static bool ApplyBaselineProfile(ViperTransport transport, DeviceSnapshot curSnap, BaselineTestProfile profile, out string report)
        {
            var logs = new List<string>();
            if (transport == null || curSnap == null || !curSnap.Connected || profile == null)
            {
                report = "设备未连接或配置为空";
                return false;
            }
            bool allOk = true;
            if (profile.ClearPersistent8B && (curSnap.HookActive || (curSnap.Sensor != null && curSnap.Sensor.PersistSupported)))
            {
                bool ok = transport.ClearPersistentSensor();
                allOk &= ok;
                logs.Add("清空8B持久槽: " + (ok ? "OK" : "FAIL"));
            }
            if (profile.PollingRateHz > 0 && curSnap.PollingRateHz != profile.PollingRateHz)
            {
                bool ok = transport.SetPollingRate(profile.PollingRateHz);
                allOk &= ok;
                logs.Add(string.Format("回报率->{0}Hz: {1}", profile.PollingRateHz, ok ? "OK" : "FAIL"));
            }
            if (profile.Dpi > 0)
            {
                var stages = new List<DpiStage> { new DpiStage { Index = 1, X = profile.Dpi, Y = profile.Dpi, Extra = 0 } };
                bool ok = transport.SetDpiStages(stages, 1);
                allOk &= ok;
                logs.Add(string.Format("DPI->{0}: {1}", profile.Dpi, ok ? "OK" : "FAIL"));
            }
            {
                bool ok = transport.SetLod(profile.LodAsymmetric, profile.LodPreset, profile.LodLift, profile.LodLand);
                allOk &= ok;
                logs.Add(string.Format("LOD->({0}): {1}",
                    profile.LodAsymmetric ? ("非对称 " + profile.LodLift + "/" + profile.LodLand) : ("对称档 " + profile.LodPreset),
                    ok ? "OK" : "FAIL"));
            }
            if (profile.DisableDynamicSens)
            {
                bool ok = transport.SetDynSensitivity(false, 0, 0);
                allOk &= ok;
                logs.Add("关闭动态灵敏度: " + (ok ? "OK" : "FAIL"));
            }
            if (profile.ZeroRotationAngle)
            {
                bool ok = transport.SetRotationAngle(0);
                allOk &= ok;
                logs.Add("角度归零: " + (ok ? "OK" : "FAIL"));
            }
            report = string.Join(" | ", logs.ToArray());
            return allOk;
        }
    }

    public enum PowerCycleState
    {
        Idle,
        WaitingOffline,
        OfflineCounting,
        Confirmed,
        FailedTooShort,
        TimedOut
    }

    /// <summary>
    /// 硬件级物理断电自动检测状态机：必须连续观测到鼠标无响应 >= 5.0 秒再重新上线读回固件版本，才判定为 CONFIRMED_5S。
    /// </summary>
    public sealed class PowerCycleMonitor
    {
        public const double DEFAULT_MIN_OFFLINE_SEC = 5.0;
        public const double DEFAULT_TIMEOUT_SEC = 180.0;

        readonly double _minOfflineSec;
        readonly double _timeoutSec;
        double _startSec;
        double _offlineStartSec;

        public PowerCycleState State { get; private set; }
        public double OfflineSeconds { get; private set; }
        public double ElapsedTotalSeconds { get; private set; }
        public ushort InitialPid { get; private set; }
        public string InitialVersion { get; private set; }
        public ushort ReconnectedPid { get; private set; }
        public string ReconnectedVersion { get; private set; }
        public string StatusMessage { get; private set; }

        public bool IsConfirmed { get { return State == PowerCycleState.Confirmed; } }
        public bool IsTerminal
        {
            get
            {
                return State == PowerCycleState.Confirmed ||
                       State == PowerCycleState.FailedTooShort ||
                       State == PowerCycleState.TimedOut;
            }
        }

        public PowerCycleMonitor(double minOfflineSec = DEFAULT_MIN_OFFLINE_SEC, double timeoutSec = DEFAULT_TIMEOUT_SEC)
        {
            _minOfflineSec = minOfflineSec > 0 ? minOfflineSec : DEFAULT_MIN_OFFLINE_SEC;
            _timeoutSec = timeoutSec > 0 ? timeoutSec : DEFAULT_TIMEOUT_SEC;
            Reset();
        }

        public void Reset()
        {
            State = PowerCycleState.Idle;
            OfflineSeconds = 0.0;
            ElapsedTotalSeconds = 0.0;
            InitialPid = 0;
            InitialVersion = "";
            ReconnectedPid = 0;
            ReconnectedVersion = "";
            StatusMessage = "尚未开始自动断电检测。";
        }

        public void Start(double nowSec)
        {
            Reset();
            _startSec = nowSec;
            State = PowerCycleState.WaitingOffline;
            StatusMessage = "等待掉线… 请拔掉鼠标 USB 线并将底部电源开关拨至 OFF。";
        }

        public PowerCycleState FeedSample(double nowSec, bool mouseOnline, ushort pid, string fwVersion)
        {
            if (State == PowerCycleState.Idle || IsTerminal) return State;

            ElapsedTotalSeconds = Math.Max(0.0, nowSec - _startSec);
            if (ElapsedTotalSeconds >= _timeoutSec)
            {
                State = PowerCycleState.TimedOut;
                StatusMessage = string.Format("检测超时（已满 {0:F0} 秒 / 3 分钟）未完成断电重启，已自动停止并保持锁定，请重新点击「开始断电检测」。", _timeoutSec);
                return State;
            }

            bool validOnline = mouseOnline && !string.IsNullOrEmpty(fwVersion);

            if (State == PowerCycleState.WaitingOffline)
            {
                if (validOnline)
                {
                    if (string.IsNullOrEmpty(InitialVersion)) { InitialPid = pid; InitialVersion = fwVersion; }
                    StatusMessage = string.Format("等待掉线…（当前仍在线：PID 0x{0:X4} / FW {1}，请拔掉 USB 线并将底部开关拨到 OFF）", pid, fwVersion);
                }
                else
                {
                    _offlineStartSec = nowSec;
                    OfflineSeconds = 0.0;
                    State = PowerCycleState.OfflineCounting;
                    StatusMessage = string.Format("已掉线 0.0 秒 / {0:F1} 秒（请保持拔线且底部开关 OFF，勿提前开机）", _minOfflineSec);
                }
            }
            else if (State == PowerCycleState.OfflineCounting)
            {
                double off = Math.Max(0.0, nowSec - _offlineStartSec);
                if (!validOnline)
                {
                    OfflineSeconds = Math.Round(off, 1);
                    if (off < _minOfflineSec)
                        StatusMessage = string.Format("已掉线 {0:F1} 秒 / {1:F1} 秒（请保持拔线且底部开关 OFF…）", off, _minOfflineSec);
                    else
                        StatusMessage = string.Format("已掉线 {0:F1} 秒（已满 {1:F1} 秒！请将底部开关拨回 ON 或插回 USB 线，等待重新上线…）", off, _minOfflineSec);
                }
                else
                {
                    OfflineSeconds = Math.Round(off, 1);
                    if (off < _minOfflineSec)
                    {
                        State = PowerCycleState.FailedTooShort;
                        StatusMessage = string.Format("✗ 检测失败：掉线仅 {0:F1} 秒（不足 {1:F1} 秒）即重新上线（PID 0x{2:X4} / FW {3}），请重新点击「开始断电检测」并确保断电满 5 秒！",
                            off, _minOfflineSec, pid, fwVersion);
                    }
                    else
                    {
                        ReconnectedPid = pid;
                        ReconnectedVersion = fwVersion;
                        State = PowerCycleState.Confirmed;
                        StatusMessage = string.Format("✓ 已重新上线并读回版本 FW {0}（PID 0x{1:X4}），实测连续掉线 {2:F1} 秒 ≥ {3:F1} 秒 — 判定 CONFIRMED_5S！",
                            fwVersion, pid, OfflineSeconds, _minOfflineSec);
                    }
                }
            }

            return State;
        }
    }
}
