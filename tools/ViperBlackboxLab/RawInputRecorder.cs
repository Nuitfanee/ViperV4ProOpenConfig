using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace ViperBlackboxLab
{
    [Flags]
    public enum FrameAnomalyFlags
    {
        None = 0,
        /// <summary>±255 / ±256 典型字节撕裂（单帧落入 [240..272] 且邻帧接近 0）</summary>
        Tear255 = 1,
        /// <summary>相邻帧位移突变（单帧相对局部中位数突跳超阈值，不限于 255）</summary>
        Mutation = 2,
        /// <summary>下一帧反向抵消 / 回弹（与上一帧符号相反且显著抵消）</summary>
        Rebound = 4,
        /// <summary>慢速单轴滑动模式下的正交轴异常尖峰</summary>
        OrthoSpike = 8,
        /// <summary>活跃移动区间内报告间隔超过丢帧阈值</summary>
        GapDrop = 16
    }

    public enum SlideTestMode
    {
        FreeMove = 0,
        SlowHorizontal = 1,
        SlowVertical = 2
    }

    /// <summary>
    /// 全部跳点与间隔检测阈值（可由界面实时调节，导出时写入元数据，且支持对原始 CSV 离线重分析）。
    /// </summary>
    public sealed class DetectorConfig
    {
        public SlideTestMode Mode = SlideTestMode.SlowHorizontal;
        public int ExpectedPollingHz = 8000;

        // 1) ±255 / -256 撕裂窗口
        public int TearMinAbs = 240;
        public int TearMaxAbs = 272;
        public int TearNeighborMaxAbs = 4;

        // 2) 相邻帧位移突变（不限于 ±255，可调）
        public int MutationDeltaThreshold = 40;       // 相对前后帧中位数的最小突变幅度 (counts)
        public double MutationRatioThreshold = 4.0;   // 相对局部活跃幅度的最小倍数

        // 3) 下一帧反向抵消（回弹）判定
        public int ReboundMinJumpAbs = 25;            // 触发回弹检测的最小单帧突跳
        public double ReboundCancelRatio = 0.55;      // 下一帧反向抵消比例 (0.55 表示至少抵消 55%)

        // 4) 单轴慢滑模式下的正交轴尖峰阈值
        public int OrthoAxisThreshold = 24;

        // 5) 活跃段划分与丢帧阈值
        public double IdleGapUs = 5000.0;             // 超过 5ms 视为停手，开始新的一段活跃移动
        public double GapDropMultiplier = 2.2;        // 超过 2.2 * 预期周期视为疑似丢帧/长尾
    }

    public struct RawFrameRecord
    {
        public long Seq;
        public double QpcUs;
        public double DtUs;
        public int Dx;
        public int Dy;
        public ushort Buttons;
        public int ActiveSeg;
        public FrameAnomalyFlags Flags;
    }

    public sealed class AnomalyEvent
    {
        public long Seq;
        public double TimeSec;
        public double DtUs;
        public int Dx;
        public int Dy;
        public FrameAnomalyFlags Flags;
        public string Axis = "";
        public string Detail = "";
        public string ContextWindow = ""; // 前后各最多 3 帧的原始 (dx,dy) 上下文
    }

    public sealed class RecordingStats
    {
        public long TotalFrames;
        public long ActiveFrames;
        public double ActiveDurationSec;
        public double EffectivePollingHz;
        public long Tear255Count;
        public long MutationCount;
        public long ReboundCount;
        public long OrthoSpikeCount;
        public long GapDropCount;
        public double DtMeanUs;
        public double DtStdDevUs;
        public double DtP50Us;
        public double DtP95Us;
        public double DtP99Us;
        public double DtP999Us;
        public double DtMaxUs;
        public double DropRatePercent;
        public List<AnomalyEvent> TopAnomalies = new List<AnomalyEvent>();
    }

    /// <summary>
    /// 纯 C# 跨平台跳点与间隔分析引擎（不依赖 Win32，可用于实时录制、单元测试和 CSV 离线重分析）。
    /// </summary>
    public sealed class JumpAnalyzer
    {
        public static RecordingStats AnalyzeFrames(IList<RawFrameRecord> frames, DetectorConfig cfg, bool writeFlagsBack)
        {
            var stats = new RecordingStats();
            if (frames == null || frames.Count == 0) return stats;
            if (cfg == null) cfg = new DetectorConfig();

            double expectedPeriodUs = cfg.ExpectedPollingHz > 0 ? (1000000.0 / cfg.ExpectedPollingHz) : 125.0;
            double gapDropUs = expectedPeriodUs * cfg.GapDropMultiplier;

            int n = frames.Count;
            var activeDts = new List<double>(n);
            double sumDt = 0.0;
            double firstUs = frames[0].QpcUs;
            int seg = 1;

            // 先标活跃段和 dt，再基于前后帧窗口做突变与回弹检测
            var work = new RawFrameRecord[n];
            for (int i = 0; i < n; i++)
            {
                RawFrameRecord r = frames[i];
                r.Flags = FrameAnomalyFlags.None;
                if (i == 0)
                {
                    r.DtUs = 0.0;
                    r.ActiveSeg = 1;
                }
                else
                {
                    double dt = r.QpcUs - frames[i - 1].QpcUs;
                    if (dt < 0) dt = 0;
                    r.DtUs = dt;
                    if (dt > cfg.IdleGapUs)
                    {
                        seg++;
                    }
                    else
                    {
                        activeDts.Add(dt);
                        sumDt += dt;
                        if (dt > gapDropUs)
                        {
                            r.Flags |= FrameAnomalyFlags.GapDrop;
                            stats.GapDropCount++;
                        }
                    }
                    r.ActiveSeg = seg;
                }
                work[i] = r;
            }

            // 第 2 遍：基于相邻帧窗口检测 ±255 撕裂、相邻帧位移突变、下一帧反向抵消回弹、正交轴尖峰
            for (int i = 0; i < n; i++)
            {
                bool hasPrev = (i > 0 && work[i - 1].ActiveSeg == work[i].ActiveSeg);
                bool hasNext = (i + 1 < n && work[i + 1].ActiveSeg == work[i].ActiveSeg);
                int prevX = hasPrev ? work[i - 1].Dx : 0;
                int prevY = hasPrev ? work[i - 1].Dy : 0;
                int nextX = hasNext ? work[i + 1].Dx : 0;
                int nextY = hasNext ? work[i + 1].Dy : 0;

                int dx = work[i].Dx;
                int dy = work[i].Dy;
                int adx = Math.Abs(dx);
                int ady = Math.Abs(dy);

                // 局部邻居基准（前后最多 2 帧中位/均值）
                double baseX = LocalBaseline(work, i, true);
                double baseY = LocalBaseline(work, i, false);
                double localScaleX = Math.Max(4.0, LocalAbsScale(work, i, true));
                double localScaleY = Math.Max(4.0, LocalAbsScale(work, i, false));

                string hitAxis = "";
                var reasons = new List<string>();

                // (A) ±255 / -256 撕裂检测
                bool tearX = adx >= cfg.TearMinAbs && adx <= cfg.TearMaxAbs && Math.Abs(prevX) <= cfg.TearNeighborMaxAbs && Math.Abs(nextX) <= cfg.TearNeighborMaxAbs;
                bool tearY = ady >= cfg.TearMinAbs && ady <= cfg.TearMaxAbs && Math.Abs(prevY) <= cfg.TearNeighborMaxAbs && Math.Abs(nextY) <= cfg.TearNeighborMaxAbs;
                if (tearX || tearY)
                {
                    work[i].Flags |= FrameAnomalyFlags.Tear255;
                    stats.Tear255Count++;
                    hitAxis = (tearX && tearY) ? "XY" : (tearX ? "X" : "Y");
                    reasons.Add("TEAR_255");
                }

                // (B) 相邻帧位移突变（与前后帧基线相比单帧突跳超过可调阈值且倍数异常）
                double devX = Math.Abs(dx - baseX);
                double devY = Math.Abs(dy - baseY);
                bool mutX = hasPrev && devX >= cfg.MutationDeltaThreshold && devX >= localScaleX * cfg.MutationRatioThreshold;
                bool mutY = hasPrev && devY >= cfg.MutationDeltaThreshold && devY >= localScaleY * cfg.MutationRatioThreshold;
                if (mutX || mutY)
                {
                    work[i].Flags |= FrameAnomalyFlags.Mutation;
                    stats.MutationCount++;
                    if (string.IsNullOrEmpty(hitAxis)) hitAxis = (mutX && mutY) ? "XY" : (mutX ? "X" : "Y");
                    reasons.Add(string.Format("MUT(dev={0:F0})", Math.Max(devX, devY)));
                }

                // (C) 下一帧反向抵消 / 回弹检测
                bool rebX = IsRebound(dx, nextX, baseX, cfg);
                bool rebY = IsRebound(dy, nextY, baseY, cfg);
                if (hasNext && (rebX || rebY))
                {
                    work[i].Flags |= FrameAnomalyFlags.Rebound;
                    stats.ReboundCount++;
                    if (string.IsNullOrEmpty(hitAxis)) hitAxis = (rebX && rebY) ? "XY" : (rebX ? "X" : "Y");
                    reasons.Add("REBOUND");
                }

                // (D) 单轴慢滑模式正交轴尖峰
                bool ortho = false;
                if (cfg.Mode == SlideTestMode.SlowHorizontal && ady >= cfg.OrthoAxisThreshold) { ortho = true; if (string.IsNullOrEmpty(hitAxis)) hitAxis = "Y"; }
                else if (cfg.Mode == SlideTestMode.SlowVertical && adx >= cfg.OrthoAxisThreshold) { ortho = true; if (string.IsNullOrEmpty(hitAxis)) hitAxis = "X"; }
                if (ortho)
                {
                    work[i].Flags |= FrameAnomalyFlags.OrthoSpike;
                    stats.OrthoSpikeCount++;
                    reasons.Add("ORTHO");
                }

                if ((work[i].Flags & ~FrameAnomalyFlags.GapDrop) != FrameAnomalyFlags.None && stats.TopAnomalies.Count < 200)
                {
                    stats.TopAnomalies.Add(new AnomalyEvent
                    {
                        Seq = work[i].Seq,
                        TimeSec = (work[i].QpcUs - firstUs) / 1000000.0,
                        DtUs = work[i].DtUs,
                        Dx = dx,
                        Dy = dy,
                        Flags = work[i].Flags,
                        Axis = hitAxis,
                        Detail = string.Join("+", reasons.ToArray()),
                        ContextWindow = FormatContext(work, i, 2)
                    });
                }

                if (writeFlagsBack) frames[i] = work[i];
            }

            stats.TotalFrames = n;
            stats.ActiveFrames = activeDts.Count;
            stats.ActiveDurationSec = sumDt / 1000000.0;
            if (activeDts.Count > 0)
            {
                stats.DtMeanUs = sumDt / activeDts.Count;
                stats.EffectivePollingHz = stats.DtMeanUs > 0 ? (1000000.0 / stats.DtMeanUs) : 0.0;
                double sq = 0.0;
                for (int i = 0; i < activeDts.Count; i++)
                {
                    double d = activeDts[i] - stats.DtMeanUs;
                    sq += d * d;
                }
                stats.DtStdDevUs = Math.Sqrt(sq / activeDts.Count);
                activeDts.Sort();
                stats.DtP50Us = Percentile(activeDts, 0.50);
                stats.DtP95Us = Percentile(activeDts, 0.95);
                stats.DtP99Us = Percentile(activeDts, 0.99);
                stats.DtP999Us = Percentile(activeDts, 0.999);
                stats.DtMaxUs = activeDts[activeDts.Count - 1];
                stats.DropRatePercent = stats.GapDropCount * 100.0 / activeDts.Count;
            }
            return stats;
        }

        static bool IsRebound(int cur, int next, double localBase, DetectorConfig cfg)
        {
            double jump = cur - localBase;
            if (Math.Abs(jump) < cfg.ReboundMinJumpAbs) return false;
            double nextDev = next - localBase;
            // 下一帧与突跳方向相反，且抵消幅度达到阈值
            if ((jump > 0 && nextDev < 0) || (jump < 0 && nextDev > 0))
            {
                double cancel = Math.Abs(nextDev) / Math.Abs(jump);
                if (cancel >= cfg.ReboundCancelRatio) return true;
            }
            return false;
        }

        static double LocalBaseline(RawFrameRecord[] arr, int idx, bool isX)
        {
            int seg = arr[idx].ActiveSeg;
            var vals = new List<int>(4);
            for (int d = -2; d <= 2; d++)
            {
                if (d == 0) continue;
                int j = idx + d;
                if (j >= 0 && j < arr.Length && arr[j].ActiveSeg == seg)
                    vals.Add(isX ? arr[j].Dx : arr[j].Dy);
            }
            if (vals.Count == 0) return 0.0;
            vals.Sort();
            int m = vals.Count / 2;
            return (vals.Count % 2 == 1) ? vals[m] : (vals[m - 1] + vals[m]) * 0.5;
        }

        static double LocalAbsScale(RawFrameRecord[] arr, int idx, bool isX)
        {
            int seg = arr[idx].ActiveSeg;
            double sum = 0; int cnt = 0;
            for (int d = -2; d <= 2; d++)
            {
                if (d == 0) continue;
                int j = idx + d;
                if (j >= 0 && j < arr.Length && arr[j].ActiveSeg == seg)
                {
                    sum += Math.Abs(isX ? arr[j].Dx : arr[j].Dy);
                    cnt++;
                }
            }
            return cnt > 0 ? (sum / cnt) : 0.0;
        }

        static string FormatContext(RawFrameRecord[] arr, int idx, int radius)
        {
            var parts = new List<string>();
            for (int j = Math.Max(0, idx - radius); j <= Math.Min(arr.Length - 1, idx + radius); j++)
            {
                string mark = (j == idx) ? "*" : "";
                parts.Add(string.Format("{0}({1},{2})", mark, arr[j].Dx, arr[j].Dy));
            }
            return string.Join(" -> ", parts.ToArray());
        }

        static double Percentile(List<double> sorted, double p)
        {
            if (sorted.Count == 0) return 0.0;
            int idx = (int)Math.Floor(p * (sorted.Count - 1));
            if (idx < 0) idx = 0;
            if (idx >= sorted.Count) idx = sorted.Count - 1;
            return sorted[idx];
        }
    }

#if WINDOWS_DESKTOP
    /// <summary>
    /// Windows 专用高优先级后台 Raw Input 采集引擎：
    /// 独立线程 + 隐藏消息窗口 + GetRawInputBuffer 批量读取 + QPC 微秒时间戳 + hDevice 精确过滤 VID_1532(00E5/00E6)，
    /// 彻底避免 WinForms UI 线程卡顿污染 8000 Hz 间隔统计。
    /// </summary>
    public sealed class RawInputCaptureEngine : IDisposable
    {
        readonly object _sync = new object();
        readonly List<RawFrameRecord> _frames = new List<RawFrameRecord>(262144);
        readonly Dictionary<IntPtr, bool> _deviceFilterCache = new Dictionary<IntPtr, bool>();
        Thread _thread;
        volatile bool _running;
        IntPtr _hwnd = IntPtr.Zero;
        uint _threadId;
        long _seq;
        readonly double _qpcToUs;

        public bool IsRunning { get { return _running; } }
        public long CapturedCount { get { return Interlocked.Read(ref _seq); } }

        public RawInputCaptureEngine()
        {
            long freq;
            QueryPerformanceFrequency(out freq);
            _qpcToUs = freq > 0 ? (1000000.0 / freq) : 1.0;
        }

        public void Start()
        {
            if (_running) return;
            lock (_sync)
            {
                _frames.Clear();
                _deviceFilterCache.Clear();
            }
            Interlocked.Exchange(ref _seq, 0);
            _running = true;
            _thread = new Thread(CaptureThreadMain)
            {
                IsBackground = true,
                Priority = ThreadPriority.Highest,
                Name = "ViperBlackboxRawInput"
            };
            _thread.Start();
        }

        public List<RawFrameRecord> StopAndSnapshot()
        {
            _running = false;
            if (_threadId != 0) PostThreadMessageW(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            if (_thread != null && _thread.IsAlive) _thread.Join(1000);
            _thread = null;
            lock (_sync)
            {
                return new List<RawFrameRecord>(_frames);
            }
        }

        public List<RawFrameRecord> PeekLatestSnapshot()
        {
            lock (_sync)
            {
                return new List<RawFrameRecord>(_frames);
            }
        }

        void CaptureThreadMain()
        {
            _threadId = GetCurrentThreadId();
            var wnd = new System.Windows.Forms.NativeWindow();
            var cp = new System.Windows.Forms.CreateParams
            {
                Caption = "ViperBlackboxRawSink",
                Parent = new IntPtr(-3) // HWND_MESSAGE
            };
            wnd.CreateHandle(cp);
            _hwnd = wnd.Handle;
            try
            {
                var rid = new RAWINPUTDEVICE[]
                {
                    new RAWINPUTDEVICE
                    {
                        usUsagePage = 0x01,
                        usUsage = 0x02,
                        dwFlags = 0x00000100, // RIDEV_INPUTSINK (后台也持续采样)
                        hwndTarget = _hwnd
                    }
                };
                RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));

                IntPtr buf = Marshal.AllocHGlobal(65536);
                try
                {
                    MSG msg;
                    while (_running && GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
                    {
                        if (msg.message == WM_INPUT)
                        {
                            DrainRawInput(msg.lParam, buf, 65536);
                        }
                        else
                        {
                            TranslateMessage(ref msg);
                            DispatchMessageW(ref msg);
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally
            {
                wnd.DestroyHandle();
                _hwnd = IntPtr.Zero;
                _threadId = 0;
            }
        }

        void DrainRawInput(IntPtr hRawInput, IntPtr buf, int bufCap)
        {
            uint hdrSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
            uint sz = (uint)bufCap;
            uint res = GetRawInputData(hRawInput, RID_INPUT, buf, ref sz, hdrSize);
            if (res == 0 || res == 0xFFFFFFFFu) return;

            long qpc;
            QueryPerformanceCounter(out qpc);
            double qpcUs = qpc * _qpcToUs;

            var hdr = (RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(RAWINPUTHEADER));
            if (hdr.dwType != 0) return; // RIM_TYPEMOUSE
            if (!IsTargetViperDevice(hdr.hDevice)) return;

            // RAWMOUSE 在 64-bit 下紧跟 24-byte RAWINPUTHEADER:
            // +0 usFlags(2), +2 pad(2), +4 usButtonFlags(2), +6 usButtonData(2), +8 ulRawButtons(4), +12 lLastX(4), +16 lLastY(4)
            int mOff = (int)hdrSize;
            ushort btnFlags = (ushort)Marshal.ReadInt16(buf, mOff + 4);
            int dx = Marshal.ReadInt32(buf, mOff + 12);
            int dy = Marshal.ReadInt32(buf, mOff + 16);

            long seq = Interlocked.Increment(ref _seq);
            var rec = new RawFrameRecord
            {
                Seq = seq,
                QpcUs = qpcUs,
                Dx = dx,
                Dy = dy,
                Buttons = btnFlags
            };
            lock (_sync)
            {
                _frames.Add(rec);
            }
        }

        bool IsTargetViperDevice(IntPtr hDevice)
        {
            if (hDevice == IntPtr.Zero) return false;
            bool cached;
            if (_deviceFilterCache.TryGetValue(hDevice, out cached)) return cached;

            bool match = false;
            uint nameLen = 0;
            GetRawInputDeviceInfoW(hDevice, RIDI_DEVICENAME, IntPtr.Zero, ref nameLen);
            if (nameLen > 0 && nameLen < 2048)
            {
                IntPtr mem = Marshal.AllocHGlobal((int)(nameLen * 2 + 4));
                try
                {
                    if (GetRawInputDeviceInfoW(hDevice, RIDI_DEVICENAME, mem, ref nameLen) != 0xFFFFFFFFu)
                    {
                        string name = (Marshal.PtrToStringUni(mem) ?? "").ToUpperInvariant();
                        match = name.Contains("VID_1532") && (name.Contains("PID_00E5") || name.Contains("PID_00E6"));
                    }
                }
                finally { Marshal.FreeHGlobal(mem); }
            }
            _deviceFilterCache[hDevice] = match;
            return match;
        }

        public void Dispose() { StopAndSnapshot(); }

        const uint WM_INPUT = 0x00FF;
        const uint WM_QUIT = 0x0012;
        const uint RID_INPUT = 0x10000003;
        const uint RIDI_DEVICENAME = 0x20000007;

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort usUsagePage; public ushort usUsage; public uint dwFlags; public IntPtr hwndTarget; }
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER { public uint dwType; public uint dwSize; public IntPtr hDevice; public IntPtr wParam; }
        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int ptX; public int ptY; }

        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfoW(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);
        [DllImport("user32.dll")] static extern int GetMessageW(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG msg);
        [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long count);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long freq);
    }
#endif
}
