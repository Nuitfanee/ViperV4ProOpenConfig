using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ViperBlackboxLab
{
    public sealed class LabSessionSummary
    {
        public string ToolVersion = "ViperBlackboxLab v1.0-stage1";
        public string SessionId = "";
        public string CreatedLocal = "";
        public string Label = "";
        public string TestMode = "";
        public LabSettingsSnapshot Settings = new LabSettingsSnapshot();
        public DetectorConfig Detector = new DetectorConfig();
        public RecordingStats Stats = new RecordingStats();
        public string CsvFileName = "";
    }

    public static class ReportAndCompare
    {
        /// <summary>
        /// 导出全量原始逐帧 CSV + 机器可读摘要 JSON + 人类可读摘要 TXT。
        /// 文件名自动带上固件版本、连接方式与时间戳。
        /// </summary>
        public static void ExportSession(
            string outputDir,
            IList<RawFrameRecord> rawFrames,
            LabSessionSummary summary,
            out string csvPath,
            out string jsonPath,
            out string txtPath)
        {
            Directory.CreateDirectory(outputDir);
            string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string fw = Sanitize(summary.Settings != null ? summary.Settings.FirmwareVersion : "unknown");
            string conn = Sanitize(summary.Settings != null ? summary.Settings.ConnectionMode : "NA");
            string hz = (summary.Settings != null && summary.Settings.PollingRateHz > 0) ? (summary.Settings.PollingRateHz + "Hz") : "NA";
            string mode = summary.Detector != null ? summary.Detector.Mode.ToString() : "FreeMove";
            string prefix = string.Format("{0}_FW{1}_{2}_{3}_{4}", ts, fw, conn, hz, mode);

            csvPath = Path.Combine(outputDir, prefix + "_frames.csv");
            jsonPath = Path.Combine(outputDir, prefix + "_summary.json");
            txtPath = Path.Combine(outputDir, prefix + "_report.txt");

            summary.SessionId = prefix;
            summary.CreatedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            summary.TestMode = mode;
            summary.CsvFileName = Path.GetFileName(csvPath);

            // 重新分析并写回每帧标志，确保统计和 CSV 完全一致
            summary.Stats = JumpAnalyzer.AnalyzeFrames(rawFrames, summary.Detector, true);

            // 1. 导出全量原始逐帧 CSV（保留完整原始 dx/dy/qpc_us，便于事后任意调阈值重分析）
            using (var sw = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
            {
                sw.WriteLine("seq,qpc_us,dt_us,dx,dy,buttons,active_seg,flags");
                for (int i = 0; i < rawFrames.Count; i++)
                {
                    RawFrameRecord r = rawFrames[i];
                    sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:F2},{2:F2},{3},{4},{5},{6},{7}",
                        r.Seq, r.QpcUs, r.DtUs, r.Dx, r.Dy, r.Buttons, r.ActiveSeg, FormatFlags(r.Flags)));
                }
            }

            // 2. 导出摘要 JSON
            File.WriteAllText(jsonPath, SerializeSummaryJson(summary), new UTF8Encoding(false));

            // 3. 导出人类可读报告 TXT
            File.WriteAllText(txtPath, FormatSummaryText(summary), new UTF8Encoding(false));
        }

        /// <summary>
        /// 从已导出的原始逐帧 CSV 重新读取并用新的可调阈值重跑分析。
        /// </summary>
        public static List<RawFrameRecord> LoadFramesFromCsv(string csvPath)
        {
            var list = new List<RawFrameRecord>(65536);
            using (var sr = new StreamReader(csvPath, Encoding.UTF8))
            {
                string header = sr.ReadLine();
                if (header == null) return list;
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] p = line.Split(',');
                    if (p.Length < 6) continue;
                    var r = new RawFrameRecord
                    {
                        Seq = long.Parse(p[0], CultureInfo.InvariantCulture),
                        QpcUs = double.Parse(p[1], CultureInfo.InvariantCulture),
                        DtUs = double.Parse(p[2], CultureInfo.InvariantCulture),
                        Dx = int.Parse(p[3], CultureInfo.InvariantCulture),
                        Dy = int.Parse(p[4], CultureInfo.InvariantCulture),
                        Buttons = ushort.Parse(p[5], CultureInfo.InvariantCulture)
                    };
                    list.Add(r);
                }
            }
            return list;
        }

        public static RecordingStats ReanalyzeCsv(string csvPath, DetectorConfig newConfig)
        {
            var frames = LoadFramesFromCsv(csvPath);
            return JumpAnalyzer.AnalyzeFrames(frames, newConfig, true);
        }

        public static LabSessionSummary LoadSummaryJson(string jsonPath)
        {
            string j = File.ReadAllText(jsonPath, Encoding.UTF8);
            var s = new LabSessionSummary();
            s.ToolVersion = JStr(j, "toolVersion");
            s.SessionId = JStr(j, "sessionId");
            s.CreatedLocal = JStr(j, "createdLocal");
            s.Label = JStr(j, "label");
            s.TestMode = JStr(j, "testMode");
            s.CsvFileName = JStr(j, "csvFileName");

            s.Settings.FirmwareVersion = JStr(j, "firmwareVersion");
            s.Settings.DongleVersion = JStr(j, "dongleVersion");
            s.Settings.ConnectionMode = JStr(j, "connectionMode");
            s.Settings.PollingRateHz = JInt(j, "pollingRateHz");
            s.Settings.ActiveDpiX = JInt(j, "activeDpiX");
            s.Settings.ActiveDpiY = JInt(j, "activeDpiY");
            s.Settings.LodAsymmetric = JBool(j, "lodAsymmetric");
            s.Settings.LodPreset = JInt(j, "lodPreset");
            s.Settings.LodLift = JInt(j, "lodLift");
            s.Settings.LodLand = JInt(j, "lodLand");
            s.Settings.DynEnabled = JBool(j, "dynEnabled");
            s.Settings.RotationAngle = JInt(j, "rotationAngle");
            s.Settings.PersistSupported = JBool(j, "persistSupported");
            s.Settings.PersistActive = JBool(j, "persistActive");
            s.Settings.PersistFlags = JHexByte(j, "persistFlags");
            s.Settings.PersistDeadzone = (byte)JInt(j, "persistDeadzone");
            s.Settings.PersistLandA = JHexByte(j, "persistLandA");
            s.Settings.PersistLandB = JHexByte(j, "persistLandB");
            s.Settings.PersistFpsOverride = (byte)JInt(j, "persistFpsOverride");
            s.Settings.PowerCycledConfirmed = JBool(j, "powerCycledConfirmed");
            s.Settings.Clean8BExecuted = JBool(j, "clean8BExecuted");
            s.Settings.PowerCycleSkipped = JBool(j, "powerCycleSkipped");
            s.Settings.OfflineSeconds = JDouble(j, "offlineSeconds");
            s.Settings.LockRegsAfterPowerCycle = JStr(j, "lockRegsAfterPowerCycle");
            s.Settings.OptionalSpiLockRead = JBool(j, "optionalSpiLockRead");
            s.Settings.OptionalSpiLockHex = JStr(j, "optionalSpiLockHex");

            s.Stats.TotalFrames = JLong(j, "totalFrames");
            s.Stats.ActiveFrames = JLong(j, "activeFrames");
            s.Stats.ActiveDurationSec = JDouble(j, "activeDurationSec");
            s.Stats.EffectivePollingHz = JDouble(j, "effectivePollingHz");
            s.Stats.Tear255Count = JLong(j, "tear255Count");
            s.Stats.MutationCount = JLong(j, "mutationCount");
            s.Stats.ReboundCount = JLong(j, "reboundCount");
            s.Stats.OrthoSpikeCount = JLong(j, "orthoSpikeCount");
            s.Stats.GapDropCount = JLong(j, "gapDropCount");
            s.Stats.DtMeanUs = JDouble(j, "dtMeanUs");
            s.Stats.DtStdDevUs = JDouble(j, "dtStdDevUs");
            s.Stats.DtP50Us = JDouble(j, "dtP50Us");
            s.Stats.DtP95Us = JDouble(j, "dtP95Us");
            s.Stats.DtP99Us = JDouble(j, "dtP99Us");
            s.Stats.DtP999Us = JDouble(j, "dtP999Us");
            s.Stats.DtMaxUs = JDouble(j, "dtMaxUs");
            s.Stats.DropRatePercent = JDouble(j, "dropRatePercent");
            return s;
        }

        /// <summary>
        /// 判断两份对照样本中是否任意一方未确认物理断电 ≥ 5 秒（用于在报告与 UI 标红警示）。
        /// </summary>
        public static bool HasUnconfirmedPowerCycle(LabSessionSummary a, LabSessionSummary b)
        {
            if (a != null && a.Settings != null && !a.Settings.PowerCycledConfirmed) return true;
            if (b != null && b.Settings != null && !b.Settings.PowerCycledConfirmed) return true;
            return false;
        }

        /// <summary>
        /// 生成 A/B 并排对照报告，并自动审计两份记录的配置一致性（不一致项标出 WARNING；任一方未确认物理断电标红告警）。
        /// </summary>
        public static string BuildAbComparisonReport(LabSessionSummary a, LabSessionSummary b, out List<string> configWarnings)
        {
            configWarnings = new List<string>();
            if (a == null || b == null) return "缺少基准 A 或对照 B 记录。";

            var sa = a.Settings; var sbCfg = b.Settings;
            bool unconfirmedA = !sa.PowerCycledConfirmed;
            bool unconfirmedB = !sbCfg.PowerCycledConfirmed;
            if (unconfirmedA)
                configWarnings.Add("⚠ 未确认物理断电：基准 A 未完成拔线 + 底部开关 OFF ≥5秒确认" + (sa.PowerCycleSkipped ? "（用户主动跳过）" : ""));
            if (unconfirmedB)
                configWarnings.Add("⚠ 未确认物理断电：对照 B 未完成拔线 + 底部开关 OFF ≥5秒确认" + (sbCfg.PowerCycleSkipped ? "（用户主动跳过）" : ""));
            if (sa.ConnectionMode != sbCfg.ConnectionMode) configWarnings.Add("连接方式不同: A=" + sa.ConnectionMode + " vs B=" + sbCfg.ConnectionMode);
            if (sa.PollingRateHz != sbCfg.PollingRateHz) configWarnings.Add("回报率不同: A=" + sa.PollingRateHz + "Hz vs B=" + sbCfg.PollingRateHz + "Hz");
            if (sa.ActiveDpiX != sbCfg.ActiveDpiX || sa.ActiveDpiY != sbCfg.ActiveDpiY)
                configWarnings.Add(string.Format("DPI 不同: A={0}x{1} vs B={2}x{3}", sa.ActiveDpiX, sa.ActiveDpiY, sbCfg.ActiveDpiX, sbCfg.ActiveDpiY));
            if (sa.LodAsymmetric != sbCfg.LodAsymmetric || sa.LodPreset != sbCfg.LodPreset || sa.LodLift != sbCfg.LodLift || sa.LodLand != sbCfg.LodLand)
                configWarnings.Add("LOD 设置不同");
            if (sa.DynEnabled != sbCfg.DynEnabled || sa.RotationAngle != sbCfg.RotationAngle)
                configWarnings.Add("动态灵敏度/角度设置不同");
            if (sa.PersistActive != sbCfg.PersistActive || sa.PersistFlags != sbCfg.PersistFlags ||
                sa.PersistDeadzone != sbCfg.PersistDeadzone || sa.PersistLandA != sbCfg.PersistLandA ||
                sa.PersistLandB != sbCfg.PersistLandB || sa.PersistFpsOverride != sbCfg.PersistFpsOverride)
                configWarnings.Add("板载 8 字节高级设置不同: A=[" + sa.PersistSlotSummary() + "] vs B=[" + sbCfg.PersistSlotSummary() + "]");
            if (sa.PowerCycledConfirmed != sbCfg.PowerCycledConfirmed)
                configWarnings.Add("断电重启状态不同: A=" + sa.PowerCycleStatusCode() + " vs B=" + sbCfg.PowerCycleStatusCode());
            if (a.TestMode != b.TestMode)
                configWarnings.Add("测试滑动模式不同: A=" + a.TestMode + " vs B=" + b.TestMode);

            var sb = new StringBuilder();
            sb.AppendLine("========================================================================");
            sb.AppendLine("ViperBlackboxLab A/B 黑箱对照报告");
            sb.AppendLine("========================================================================");
            if (unconfirmedA || unconfirmedB)
            {
                sb.AppendLine("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
                sb.AppendLine("【⚠ 未确认物理断电】以下样本未执行拔线 + 底部开关 OFF ≥5秒冷启动确认：");
                if (unconfirmedA) sb.AppendLine("  * 基准 A：" + sa.PowerCycleDisplayText());
                if (unconfirmedB) sb.AppendLine("  * 对照 B：" + sbCfg.PowerCycleDisplayText());
                sb.AppendLine("  （数据可能受刷写热重启残留污染；若为专门复现热重启残留实验请注明。）");
                sb.AppendLine("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
                sb.AppendLine();
            }
            sb.AppendFormat(CultureInfo.InvariantCulture, "基准 A: FW {0} ({1}) | {2} | 断电={3} ({4:F1}s) | {5}\r\n", sa.FirmwareVersion, sa.ConnectionMode, a.TestMode, sa.PowerCycleStatusCode(), sa.OfflineSeconds, a.SessionId);
            sb.AppendFormat(CultureInfo.InvariantCulture, "对照 B: FW {0} ({1}) | {2} | 断电={3} ({4:F1}s) | {5}\r\n", sbCfg.FirmwareVersion, sbCfg.ConnectionMode, b.TestMode, sbCfg.PowerCycleStatusCode(), sbCfg.OfflineSeconds, b.SessionId);
            sb.AppendLine();
            if (configWarnings.Count == 0)
            {
                sb.AppendLine("[配置一致性核验] PASS — A 与 B 的连接方式、回报率、DPI、LOD、8B 槽与冷启动标记完全一致。");
            }
            else
            {
                sb.AppendLine("[配置一致性核验] ⚠ WARNING — 检测到以下变量不一致（对照结论可能受污染）：");
                for (int i = 0; i < configWarnings.Count; i++)
                    sb.AppendLine("  - " + configWarnings[i]);
            }
            sb.AppendLine();
            sb.AppendLine("指标                      | 基准 A                    | 对照 B                    | 差值 (B - A)");
            sb.AppendLine("--------------------------+---------------------------+---------------------------+--------------------");
            var xa = a.Stats; var xb = b.Stats;
            double tearRateA = xa.ActiveFrames > 0 ? xa.Tear255Count * 10000.0 / xa.ActiveFrames : 0;
            double tearRateB = xb.ActiveFrames > 0 ? xb.Tear255Count * 10000.0 / xb.ActiveFrames : 0;
            double mutRateA = xa.ActiveFrames > 0 ? xa.MutationCount * 10000.0 / xa.ActiveFrames : 0;
            double mutRateB = xb.ActiveFrames > 0 ? xb.MutationCount * 10000.0 / xb.ActiveFrames : 0;

            Row(sb, "总帧数 / 活跃帧", string.Format("{0} / {1}", xa.TotalFrames, xa.ActiveFrames), string.Format("{0} / {1}", xb.TotalFrames, xb.ActiveFrames), "-");
            Row(sb, "有效回报率 (Hz)", string.Format("{0:F1}", xa.EffectivePollingHz), string.Format("{0:F1}", xb.EffectivePollingHz), string.Format("{0:+0.0;-0.0;0.0}", xb.EffectivePollingHz - xa.EffectivePollingHz));
            Row(sb, "±255 撕裂跳点 (次)", xa.Tear255Count.ToString(), xb.Tear255Count.ToString(), string.Format("{0:+0;-0;0}", xb.Tear255Count - xa.Tear255Count));
            Row(sb, "±255 撕裂率 (/万帧)", string.Format("{0:F2}", tearRateA), string.Format("{0:F2}", tearRateB), string.Format("{0:+0.00;-0.00;0.00}", tearRateB - tearRateA));
            Row(sb, "相邻帧位移突变 (次)", xa.MutationCount.ToString(), xb.MutationCount.ToString(), string.Format("{0:+0;-0;0}", xb.MutationCount - xa.MutationCount));
            Row(sb, "突变率 (/万帧)", string.Format("{0:F2}", mutRateA), string.Format("{0:F2}", mutRateB), string.Format("{0:+0.00;-0.00;0.00}", mutRateB - mutRateA));
            Row(sb, "反向抵消回弹 (次)", xa.ReboundCount.ToString(), xb.ReboundCount.ToString(), string.Format("{0:+0;-0;0}", xb.ReboundCount - xa.ReboundCount));
            Row(sb, "正交轴尖峰 (次)", xa.OrthoSpikeCount.ToString(), xb.OrthoSpikeCount.ToString(), string.Format("{0:+0;-0;0}", xb.OrthoSpikeCount - xa.OrthoSpikeCount));
            Row(sb, "间隔均值 (us)", string.Format("{0:F2}", xa.DtMeanUs), string.Format("{0:F2}", xb.DtMeanUs), string.Format("{0:+0.00;-0.00;0.00}", xb.DtMeanUs - xa.DtMeanUs));
            Row(sb, "间隔抖动 StdDev (us)", string.Format("{0:F2}", xa.DtStdDevUs), string.Format("{0:F2}", xb.DtStdDevUs), string.Format("{0:+0.00;-0.00;0.00}", xb.DtStdDevUs - xa.DtStdDevUs));
            Row(sb, "间隔 P99 / Max (us)", string.Format("{0:F1} / {1:F1}", xa.DtP99Us, xa.DtMaxUs), string.Format("{0:F1} / {1:F1}", xb.DtP99Us, xb.DtMaxUs), string.Format("{0:+0.0;-0.0;0.0}", xb.DtP99Us - xa.DtP99Us));
            Row(sb, "疑丢帧/长尾占比 (%)", string.Format("{0:F3}% ({1})", xa.DropRatePercent, xa.GapDropCount), string.Format("{0:F3}% ({1})", xb.DropRatePercent, xb.GapDropCount), string.Format("{0:+0.000;-0.000;0.000}%", xb.DropRatePercent - xa.DropRatePercent));
            return sb.ToString();
        }

        static void Row(StringBuilder sb, string k, string va, string vb, string vd)
        {
            sb.AppendFormat("{0,-25} | {1,-25} | {2,-25} | {3}\r\n", k, va, vb, vd);
        }

        static string SerializeSummaryJson(LabSessionSummary s)
        {
            var st = s.Stats;
            var d = s.Detector;
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendFormat("  \"toolVersion\": \"{0}\",\n", Esc(s.ToolVersion));
            sb.AppendFormat("  \"sessionId\": \"{0}\",\n", Esc(s.SessionId));
            sb.AppendFormat("  \"createdLocal\": \"{0}\",\n", Esc(s.CreatedLocal));
            sb.AppendFormat("  \"label\": \"{0}\",\n", Esc(s.Label));
            sb.AppendFormat("  \"testMode\": \"{0}\",\n", Esc(s.TestMode));
            sb.AppendFormat("  \"csvFileName\": \"{0}\",\n", Esc(s.CsvFileName));
            sb.Append("  \"settings\": ");
            sb.AppendLine((s.Settings ?? new LabSettingsSnapshot()).ToJsonObject("  ") + ",");
            sb.AppendLine("  \"detector\": {");
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"expectedPollingHz\": {0},\n", d.ExpectedPollingHz);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"tearRange\": [{0}, {1}],\n", d.TearMinAbs, d.TearMaxAbs);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"mutationDeltaThreshold\": {0},\n", d.MutationDeltaThreshold);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"mutationRatioThreshold\": {0:F2},\n", d.MutationRatioThreshold);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"reboundMinJumpAbs\": {0},\n", d.ReboundMinJumpAbs);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"reboundCancelRatio\": {0:F2},\n", d.ReboundCancelRatio);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"orthoAxisThreshold\": {0},\n", d.OrthoAxisThreshold);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"gapDropMultiplier\": {0:F2}\n", d.GapDropMultiplier);
            sb.AppendLine("  },");
            sb.AppendLine("  \"stats\": {");
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"totalFrames\": {0},\n", st.TotalFrames);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"activeFrames\": {0},\n", st.ActiveFrames);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"activeDurationSec\": {0:F3},\n", st.ActiveDurationSec);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"effectivePollingHz\": {0:F2},\n", st.EffectivePollingHz);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"tear255Count\": {0},\n", st.Tear255Count);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"mutationCount\": {0},\n", st.MutationCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"reboundCount\": {0},\n", st.ReboundCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"orthoSpikeCount\": {0},\n", st.OrthoSpikeCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"gapDropCount\": {0},\n", st.GapDropCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtMeanUs\": {0:F2},\n", st.DtMeanUs);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtStdDevUs\": {0:F2},\n", st.DtStdDevUs);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtP50Us\": {0:F2},\n", st.DtP50Us);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtP95Us\": {0:F2},\n", st.DtP95Us);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtP99Us\": {0:F2},\n", st.DtP99Us);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtP999Us\": {0:F2},\n", st.DtP999Us);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dtMaxUs\": {0:F2},\n", st.DtMaxUs);
            sb.AppendFormat(CultureInfo.InvariantCulture, "    \"dropRatePercent\": {0:F4}\n", st.DropRatePercent);
            sb.AppendLine("  }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static string FormatSummaryText(LabSessionSummary s)
        {
            var st = s.Stats;
            var cfg = s.Settings;
            var sb = new StringBuilder();
            sb.AppendLine("========================================================================");
            sb.AppendLine("ViperBlackboxLab 黑箱测试摘要报告");
            sb.AppendLine("========================================================================");
            if (!cfg.PowerCycledConfirmed)
            {
                sb.AppendLine("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
                sb.AppendLine("【⚠ 未确认物理断电】本次采样未完成「拔线 + 底部开关 OFF ≥5秒」确认！");
                sb.AppendLine("  状态: " + cfg.PowerCycleDisplayText());
                sb.AppendLine("  提示: 刷完固件未彻底断电可能残留旧版传感器/RAM 状态，结果仅供残留复现分析。");
                sb.AppendLine("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!");
            }
            sb.AppendFormat("记录 ID    : {0} ({1})\r\n", s.SessionId, s.CreatedLocal);
            sb.AppendFormat("固件 / 连接: FW {0} (接收器 {1}) | {2} | {3} Hz | 物理断电={4}\r\n",
                cfg.FirmwareVersion, cfg.DongleVersion, cfg.ConnectionMode, cfg.PollingRateHz, cfg.PowerCycleDisplayText());
            sb.AppendFormat(CultureInfo.InvariantCulture, "一键清理   : 清8B执行={0} | 断电状态码={1} | 实测离线={2:F1}s\r\n",
                cfg.Clean8BExecuted ? "YES" : "NO", cfg.PowerCycleStatusCode(), cfg.OfflineSeconds);
            if (!string.IsNullOrEmpty(cfg.LockRegsAfterPowerCycle))
                sb.AppendFormat("断电后锁相 : {0}\r\n", cfg.LockRegsAfterPowerCycle);
            sb.AppendFormat("基础设置   : DPI={0}x{1} | LOD={2} | DynSens={3} | Angle={4}\r\n",
                cfg.ActiveDpiX, cfg.ActiveDpiY,
                cfg.LodAsymmetric ? ("非对称 " + cfg.LodLift + "/" + cfg.LodLand) : ("对称档 " + cfg.LodPreset),
                cfg.DynEnabled ? "ON" : "OFF", cfg.RotationAngle);
            sb.AppendFormat("板载 8B 槽 : {0}\r\n", cfg.PersistSlotSummary());
            if (cfg.OptionalSpiLockRead) sb.AppendFormat("可选 SPI 锁相: {0}\r\n", cfg.OptionalSpiLockHex);
            sb.AppendFormat("原始 CSV   : {0}\r\n", s.CsvFileName);
            sb.AppendLine();
            sb.AppendFormat("总帧 / 活跃帧 : {0} / {1} ({2:F2}s, 有效回报率 {3:F1} Hz)\r\n",
                st.TotalFrames, st.ActiveFrames, st.ActiveDurationSec, st.EffectivePollingHz);
            sb.AppendFormat("异常跳点统计  : ±255撕裂={0} | 相邻突变={1} | 反向回弹={2} | 正交尖峰={3}\r\n",
                st.Tear255Count, st.MutationCount, st.ReboundCount, st.OrthoSpikeCount);
            sb.AppendFormat("间隔分布 (us) : Mean={0:F2} Std={1:F2} P50={2:F1} P95={3:F1} P99={4:F1} P99.9={5:F1} Max={6:F1} | 疑丢帧={7} ({8:F3}%)\r\n",
                st.DtMeanUs, st.DtStdDevUs, st.DtP50Us, st.DtP95Us, st.DtP99Us, st.DtP999Us, st.DtMaxUs, st.GapDropCount, st.DropRatePercent);
            sb.AppendLine();
            sb.AppendFormat("前 {0} 条异常帧上下文窗口 (星号 * 为命中帧):\r\n", Math.Min(50, st.TopAnomalies.Count));
            for (int i = 0; i < Math.Min(50, st.TopAnomalies.Count); i++)
            {
                var a = st.TopAnomalies[i];
                sb.AppendFormat("  #{0,-7} t={1,7:F3}s dt={2,6:F1}us [{3,-22}] axis={4,-2} ctx: {5}\r\n",
                    a.Seq, a.TimeSec, a.DtUs, a.Detail, a.Axis, a.ContextWindow);
            }
            return sb.ToString();
        }

        static string FormatFlags(FrameAnomalyFlags f)
        {
            if (f == FrameAnomalyFlags.None) return "OK";
            var parts = new List<string>();
            if ((f & FrameAnomalyFlags.Tear255) != 0) parts.Add("TEAR_255");
            if ((f & FrameAnomalyFlags.Mutation) != 0) parts.Add("MUT");
            if ((f & FrameAnomalyFlags.Rebound) != 0) parts.Add("REBOUND");
            if ((f & FrameAnomalyFlags.OrthoSpike) != 0) parts.Add("ORTHO");
            if ((f & FrameAnomalyFlags.GapDrop) != 0) parts.Add("GAP");
            return string.Join("|", parts.ToArray());
        }

        static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "NA";
            return Regex.Replace(s, @"[^A-Za-z0-9._-]", "_");
        }

        static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        static string JStr(string j, string k)
        {
            var m = Regex.Match(j, @"""" + Regex.Escape(k) + @"""\s*:\s*""((?:\\.|[^""])*)""");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }
        static int JInt(string j, string k)
        {
            var m = Regex.Match(j, @"""" + Regex.Escape(k) + @"""\s*:\s*(-?\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }
        static long JLong(string j, string k)
        {
            var m = Regex.Match(j, @"""" + Regex.Escape(k) + @"""\s*:\s*(-?\d+)");
            return m.Success ? long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }
        static double JDouble(string j, string k)
        {
            var m = Regex.Match(j, @"""" + Regex.Escape(k) + @"""\s*:\s*(-?\d+(?:\.\d+)?)");
            return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0.0;
        }
        static bool JBool(string j, string k)
        {
            var m = Regex.Match(j, @"""" + Regex.Escape(k) + @"""\s*:\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success && m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        static byte JHexByte(string j, string k)
        {
            string s = JStr(j, k);
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            byte v;
            return byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v : (byte)0;
        }
    }
}
