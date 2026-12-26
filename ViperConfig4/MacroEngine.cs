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
//    且二次开发产物同样严禁商用盈利。详见仓库根目录 LICENSE 文件。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ViperConfig4
{
    public enum MacroStepKind
    {
        KeyTap = 0,
        KeyDown = 1,
        KeyUp = 2,
        MouseClick = 3,
        MouseDown = 4,
        MouseUp = 5,
        Delay = 6
    }

    public class MacroStep
    {
        public MacroStepKind Kind;
        public ushort VkCode;       // Windows 虚拟键码 (Key*)
        public byte MouseButton;    // 1=左, 2=右, 3=中, 4=X1, 5=X2
        public int DelayMs;         // Delay 时长 或 Tap/Click 按住时长
        public int JitterMs;        // 高级：随机抖动 ±ms (0=关闭)

        public MacroStep Clone()
        {
            return new MacroStep
            {
                Kind = Kind, VkCode = VkCode, MouseButton = MouseButton,
                DelayMs = DelayMs, JitterMs = JitterMs
            };
        }

        public string Format(bool zh)
        {
            string jit = JitterMs > 0 ? string.Format(" (±{0}ms)", JitterMs) : "";
            switch (Kind)
            {
                case MacroStepKind.Delay:
                    return string.Format(zh ? "延迟 {0} ms{1}" : "Delay {0} ms{1}", DelayMs, jit);
                case MacroStepKind.KeyTap:
                    return string.Format(zh ? "按键点击 [{0}] ({1}ms){2}" : "Key Tap [{0}] ({1}ms){2}", KeyName(VkCode), DelayMs, jit);
                case MacroStepKind.KeyDown:
                    return string.Format(zh ? "按键按下 [{0}]" : "Key Down [{0}]", KeyName(VkCode));
                case MacroStepKind.KeyUp:
                    return string.Format(zh ? "按键松开 [{0}]" : "Key Up [{0}]", KeyName(VkCode));
                case MacroStepKind.MouseClick:
                    return string.Format(zh ? "鼠标点击 [{0}] ({1}ms){2}" : "Mouse Click [{0}] ({1}ms){2}", MouseBtnName(MouseButton, zh), DelayMs, jit);
                case MacroStepKind.MouseDown:
                    return string.Format(zh ? "鼠标按下 [{0}]" : "Mouse Down [{0}]", MouseBtnName(MouseButton, zh));
                case MacroStepKind.MouseUp:
                    return string.Format(zh ? "鼠标松开 [{0}]" : "Mouse Up [{0}]", MouseBtnName(MouseButton, zh));
                default:
                    return "?";
            }
        }

        public static string KeyName(ushort vk)
        {
            if (vk == 0x20) return "Space";
            if (vk == 0x0D) return "Enter";
            if (vk == 0x09) return "Tab";
            if (vk == 0x1B) return "Esc";
            if (vk == 0x08) return "Backspace";
            if (vk == 0xA0 || vk == 0x10) return "LShift";
            if (vk == 0xA1) return "RShift";
            if (vk == 0xA2 || vk == 0x11) return "LCtrl";
            if (vk == 0xA3) return "RCtrl";
            if (vk == 0xA4 || vk == 0x12) return "LAlt";
            if (vk == 0xA5) return "RAlt";
            return ((Keys)vk).ToString();
        }

        public static string MouseBtnName(byte b, bool zh)
        {
            switch (b)
            {
                case 1: return zh ? "左键" : "Left";
                case 2: return zh ? "右键" : "Right";
                case 3: return zh ? "中键" : "Middle";
                case 4: return zh ? "侧键后退" : "Side Back";
                case 5: return zh ? "侧键前进" : "Side Fwd";
                default: return "Btn" + b;
            }
        }
    }

    public class MacroDef
    {
        public string Name = "新宏 / New Macro";
        public byte TriggerButton;     // 0=无, 3=中键, 4=侧键后退(X1), 5=侧键前进(X2)
        public int PlayMode;           // 0=单次, 1=按住循环, 2=切换开/关
        public int RepeatCount = 1;    // PlayMode=0 时重复次数 (1..999)
        public bool SuppressOriginal;  // 是否屏蔽原鼠标键按下事件
        public List<MacroStep> Steps = new List<MacroStep>();

        public MacroDef Clone()
        {
            var c = new MacroDef
            {
                Name = Name, TriggerButton = TriggerButton, PlayMode = PlayMode,
                RepeatCount = RepeatCount, SuppressOriginal = SuppressOriginal
            };
            for (int i = 0; i < Steps.Count; i++) c.Steps.Add(Steps[i].Clone());
            return c;
        }
    }

    /// <summary>
    /// 轻量级软件宏录制与回放引擎（零外部依赖，C# 5.0 兼容）。
    /// 仅用于常规办公及允许宏的合法场景；使用 SendInput 并附带自定义标记防止钩子递归。
    /// </summary>
    public sealed class MacroEngine : IDisposable
    {
        const int WH_KEYBOARD_LL = 13;
        const int WH_MOUSE_LL = 14;
        const int WM_KEYDOWN = 0x0100;
        const int WM_KEYUP = 0x0101;
        const int WM_SYSKEYDOWN = 0x0104;
        const int WM_SYSKEYUP = 0x0105;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONUP = 0x0202;
        const int WM_RBUTTONDOWN = 0x0204;
        const int WM_RBUTTONUP = 0x0205;
        const int WM_MBUTTONDOWN = 0x0207;
        const int WM_MBUTTONUP = 0x0208;
        const int WM_XBUTTONDOWN = 0x020B;
        const int WM_XBUTTONUP = 0x020C;
        const int VK_PAUSE = 0x13;
        const uint INPUT_MOUSE = 0;
        const uint INPUT_KEYBOARD = 1;
        const uint KEYEVENTF_KEYUP = 0x0002;
        const uint KEYEVENTF_SCANCODE = 0x0008;
        const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        const uint MOUSEEVENTF_LEFTUP = 0x0004;
        const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        const uint MOUSEEVENTF_XDOWN = 0x0080;
        const uint MOUSEEVENTF_XUP = 0x0100;
        static readonly UIntPtr MAGIC_TAG = new UIntPtr(0x56344D43u); // "V4MC"

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public UIntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")]
        static extern uint MapVirtualKey(uint uCode, uint uMapType);

        readonly object _sync = new object();
        readonly HookProc _mouseProc;
        readonly HookProc _kbdProc;
        IntPtr _hMouse = IntPtr.Zero;
        IntPtr _hKbd = IntPtr.Zero;

        volatile bool _enabled;
        volatile bool _recording;
        volatile bool _recordRealDelay = true;
        volatile int _recordFixedDelayMs = 20;
        long _lastRecTick;
        readonly List<MacroStep> _recBuffer = new List<MacroStep>();

        // 正在运行的宏控制
        readonly Dictionary<byte, CancellationTokenSource> _active = new Dictionary<byte, CancellationTokenSource>();
        CancellationTokenSource _testCts;

        public List<MacroDef> Macros = new List<MacroDef>();
        public event Action<string> StatusChanged;
        public event Action<List<MacroStep>> RecordingFinished;

        public bool Enabled { get { return _enabled; } }
        public bool Recording { get { return _recording; } }

        public MacroEngine()
        {
            _mouseProc = OnMouseHook;
            _kbdProc = OnKbdHook;
        }

        public void SetEnabled(bool enable)
        {
            if (_enabled == enable) return;
            _enabled = enable;
            if (!enable) StopAllPlayback();
            UpdateHooks();
            Notify(enable ? "宏引擎已开启（按 Pause 键可紧急停止全部宏）" : "宏引擎已关闭");
        }

        public void StartRecording(bool recordRealDelay, int fixedDelayMs)
        {
            lock (_sync)
            {
                _recBuffer.Clear();
                _lastRecTick = 0;
                _recordRealDelay = recordRealDelay;
                _recordFixedDelayMs = Math.Max(1, Math.Min(5000, fixedDelayMs));
                _recording = true;
            }
            UpdateHooks();
            Notify("正在录制宏… 请操作键盘，完成后再次点击「停止录制」或按 Pause");
        }

        public List<MacroStep> StopRecording()
        {
            List<MacroStep> res;
            lock (_sync)
            {
                _recording = false;
                res = new List<MacroStep>(_recBuffer);
                _recBuffer.Clear();
            }
            UpdateHooks();
            var cb = RecordingFinished;
            if (cb != null) cb(res);
            Notify("录制完成，共捕获 " + res.Count + " 步");
            return res;
        }

        void UpdateHooks()
        {
            bool needMouse = _enabled || _recording;
            bool needKbd = _enabled || _recording;
            IntPtr hMod = IntPtr.Zero;
            using (var proc = Process.GetCurrentProcess())
            using (var mod = proc.MainModule)
                if (mod != null) hMod = GetModuleHandle(mod.ModuleName);

            if (needMouse && _hMouse == IntPtr.Zero)
                _hMouse = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0);
            else if (!needMouse && _hMouse != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hMouse);
                _hMouse = IntPtr.Zero;
            }

            if (needKbd && _hKbd == IntPtr.Zero)
                _hKbd = SetWindowsHookEx(WH_KEYBOARD_LL, _kbdProc, hMod, 0);
            else if (!needKbd && _hKbd != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hKbd);
                _hKbd = IntPtr.Zero;
            }
        }

        void AppendRecDelay()
        {
            long now = Stopwatch.GetTimestamp();
            if (_lastRecTick != 0)
            {
                int ms = _recordRealDelay
                    ? (int)Math.Max(1, Math.Min(5000, (now - _lastRecTick) * 1000 / Stopwatch.Frequency))
                    : _recordFixedDelayMs;
                if (ms >= 5)
                    _recBuffer.Add(new MacroStep { Kind = MacroStepKind.Delay, DelayMs = ms });
            }
            _lastRecTick = now;
        }

        IntPtr OnKbdHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                if (info.dwExtraInfo != MAGIC_TAG)
                {
                    int msg = wParam.ToInt32();
                    bool down = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
                    bool up = (msg == WM_KEYUP || msg == WM_SYSKEYUP);
                    if (down && info.vkCode == VK_PAUSE)
                    {
                        if (_recording) ThreadPool.QueueUserWorkItem(_ => StopRecording());
                        else StopAllPlayback();
                        return (IntPtr)1;
                    }
                    if (_recording && (down || up))
                    {
                        lock (_sync)
                        {
                            AppendRecDelay();
                            _recBuffer.Add(new MacroStep
                            {
                                Kind = down ? MacroStepKind.KeyDown : MacroStepKind.KeyUp,
                                VkCode = (ushort)info.vkCode
                            });
                        }
                    }
                }
            }
            return CallNextHookEx(_hKbd, nCode, wParam, lParam);
        }

        IntPtr OnMouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _enabled && !_recording)
            {
                // 极速前置过滤：8000Hz 下 WM_MOUSEMOVE 每秒 8000 次，必须直接放行，绝不调用 PtrToStructure 分配内存
                int msg = wParam.ToInt32();
                if (msg == WM_MBUTTONDOWN || msg == WM_MBUTTONUP || msg == WM_XBUTTONDOWN || msg == WM_XBUTTONUP)
                {
                    var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    if (info.dwExtraInfo != MAGIC_TAG)
                    {
                        byte btn = 0;
                        bool isDown = false;
                        if (msg == WM_MBUTTONDOWN) { btn = 3; isDown = true; }
                        else if (msg == WM_MBUTTONUP) { btn = 3; isDown = false; }
                        else if (msg == WM_XBUTTONDOWN) { btn = (byte)(((info.mouseData >> 16) == 1) ? 4 : 5); isDown = true; }
                        else if (msg == WM_XBUTTONUP) { btn = (byte)(((info.mouseData >> 16) == 1) ? 4 : 5); isDown = false; }

                        if (btn >= 3)
                        {
                            MacroDef m = FindByTrigger(btn);
                            if (m != null && m.Steps.Count > 0)
                            {
                                HandleTrigger(m, isDown);
                                if (m.SuppressOriginal) return (IntPtr)1;
                            }
                        }
                    }
                }
            }
            return CallNextHookEx(_hMouse, nCode, wParam, lParam);
        }

        MacroDef FindByTrigger(byte btn)
        {
            lock (_sync)
            {
                for (int i = 0; i < Macros.Count; i++)
                    if (Macros[i].TriggerButton == btn) return Macros[i].Clone();
            }
            return null;
        }

        void HandleTrigger(MacroDef m, bool isDown)
        {
            byte btn = m.TriggerButton;
            lock (_sync)
            {
                if (m.PlayMode == 0) // 单次
                {
                    if (!isDown) return;
                    CancelButtonLocked(btn);
                    var cts = new CancellationTokenSource();
                    _active[btn] = cts;
                    RunAsync(m, Math.Max(1, m.RepeatCount), cts.Token, btn);
                }
                else if (m.PlayMode == 1) // 按住循环
                {
                    if (isDown)
                    {
                        if (_active.ContainsKey(btn)) return;
                        var cts = new CancellationTokenSource();
                        _active[btn] = cts;
                        RunAsync(m, 0, cts.Token, btn);
                    }
                    else
                    {
                        CancelButtonLocked(btn);
                    }
                }
                else if (m.PlayMode == 2) // 切换开/关
                {
                    if (!isDown) return;
                    if (_active.ContainsKey(btn))
                    {
                        CancelButtonLocked(btn);
                    }
                    else
                    {
                        var cts = new CancellationTokenSource();
                        _active[btn] = cts;
                        RunAsync(m, 0, cts.Token, btn);
                    }
                }
            }
        }

        public void TestPlay(MacroDef m)
        {
            if (m == null || m.Steps.Count == 0) return;
            lock (_sync)
            {
                if (_testCts != null) { _testCts.Cancel(); _testCts = null; }
                _testCts = new CancellationTokenSource();
                RunAsync(m.Clone(), 1, _testCts.Token, 0);
            }
        }

        void CancelButtonLocked(byte btn)
        {
            CancellationTokenSource old;
            if (_active.TryGetValue(btn, out old))
            {
                try { old.Cancel(); } catch { }
                _active.Remove(btn);
            }
        }

        public void StopAllPlayback()
        {
            lock (_sync)
            {
                foreach (var kv in _active) { try { kv.Value.Cancel(); } catch { } }
                _active.Clear();
                if (_testCts != null) { try { _testCts.Cancel(); } catch { } _testCts = null; }
            }
        }

        void RunAsync(MacroDef m, int maxLoops, CancellationToken ct, byte ownerBtn)
        {
            var th = new Thread(() =>
            {
                var rng = new Random(Environment.TickCount ^ Thread.CurrentThread.ManagedThreadId);
                try
                {
                    int done = 0;
                    while (!ct.IsCancellationRequested && (maxLoops == 0 || done < maxLoops))
                    {
                        for (int i = 0; i < m.Steps.Count && !ct.IsCancellationRequested; i++)
                            ExecStep(m.Steps[i], rng, ct);
                        done++;
                        if (maxLoops == 0 && !ct.IsCancellationRequested)
                            SleepCancel(10, ct);
                    }
                }
                finally
                {
                    if (ownerBtn != 0)
                    {
                        lock (_sync)
                        {
                            CancellationTokenSource cur;
                            if (_active.TryGetValue(ownerBtn, out cur) && cur.Token == ct)
                                _active.Remove(ownerBtn);
                        }
                    }
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        static void ExecStep(MacroStep s, Random rng, CancellationToken ct)
        {
            int jitter = (s.JitterMs > 0) ? rng.Next(-s.JitterMs, s.JitterMs + 1) : 0;
            int wait = Math.Max(1, s.DelayMs + jitter);
            switch (s.Kind)
            {
                case MacroStepKind.Delay:
                    SleepCancel(wait, ct);
                    break;
                case MacroStepKind.KeyDown:
                    SendKey(s.VkCode, true);
                    break;
                case MacroStepKind.KeyUp:
                    SendKey(s.VkCode, false);
                    break;
                case MacroStepKind.KeyTap:
                    SendKey(s.VkCode, true);
                    SleepCancel(Math.Max(10, wait), ct);
                    SendKey(s.VkCode, false);
                    break;
                case MacroStepKind.MouseDown:
                    SendMouse(s.MouseButton, true);
                    break;
                case MacroStepKind.MouseUp:
                    SendMouse(s.MouseButton, false);
                    break;
                case MacroStepKind.MouseClick:
                    SendMouse(s.MouseButton, true);
                    SleepCancel(Math.Max(10, wait), ct);
                    SendMouse(s.MouseButton, false);
                    break;
            }
        }

        static void SleepCancel(int ms, CancellationToken ct)
        {
            if (ms <= 0) return;
            ct.WaitHandle.WaitOne(ms);
        }

        static void SendKey(ushort vk, bool down)
        {
            ushort scan = (ushort)MapVirtualKey(vk, 0);
            uint flags = KEYEVENTF_SCANCODE | (down ? 0u : KEYEVENTF_KEYUP);
            var inp = new INPUT[1];
            inp[0].type = INPUT_KEYBOARD;
            inp[0].U.ki = new KEYBDINPUT { wVk = 0, wScan = scan, dwFlags = flags, dwExtraInfo = MAGIC_TAG };
            if (scan == 0)
            {
                inp[0].U.ki.wVk = vk;
                inp[0].U.ki.dwFlags = down ? 0u : KEYEVENTF_KEYUP;
            }
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        static void SendMouse(byte btn, bool down)
        {
            uint flags = 0, data = 0;
            if (btn == 1) flags = down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP;
            else if (btn == 2) flags = down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP;
            else if (btn == 3) flags = down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP;
            else if (btn == 4) { flags = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP; data = 1; }
            else if (btn == 5) { flags = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP; data = 2; }
            else return;
            var inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].U.mi = new MOUSEINPUT { dwFlags = flags, mouseData = data, dwExtraInfo = MAGIC_TAG };
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        void Notify(string msg)
        {
            var cb = StatusChanged;
            if (cb != null) cb(msg);
        }

        // === 纯文本序列化（.v4m，零第三方依赖；统一存至 %APPDATA%\ViperConfig4 避免弄脏桌面） ===
        public static string DefaultFilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViperConfig4");
            return Path.Combine(dir, "macros.v4m");
        }

        public static string Serialize(List<MacroDef> list)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ViperMacro4 1");
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                sb.AppendLine("[MACRO]");
                sb.AppendLine("Name=" + (m.Name ?? "").Replace("\r", "").Replace("\n", " "));
                sb.AppendLine("Trigger=" + m.TriggerButton);
                sb.AppendLine("Mode=" + m.PlayMode);
                sb.AppendLine("Repeat=" + m.RepeatCount);
                sb.AppendLine("Suppress=" + (m.SuppressOriginal ? 1 : 0));
                for (int j = 0; j < m.Steps.Count; j++)
                {
                    var s = m.Steps[j];
                    sb.AppendLine(string.Format("S={0},{1},{2},{3},{4}", (int)s.Kind, s.VkCode, s.MouseButton, s.DelayMs, s.JitterMs));
                }
            }
            return sb.ToString();
        }

        public static List<MacroDef> Parse(string text)
        {
            var list = new List<MacroDef>();
            MacroDef cur = null;
            if (string.IsNullOrEmpty(text)) return list;
            foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string ln = raw.Trim();
                if (ln == "[MACRO]") { cur = new MacroDef(); list.Add(cur); continue; }
                if (cur == null) continue;
                int eq = ln.IndexOf('=');
                if (eq <= 0) continue;
                string k = ln.Substring(0, eq).Trim();
                string v = ln.Substring(eq + 1).Trim();
                int iv;
                if (k == "Name") cur.Name = v;
                else if (k == "Trigger" && int.TryParse(v, out iv)) cur.TriggerButton = (byte)iv;
                else if (k == "Mode" && int.TryParse(v, out iv)) cur.PlayMode = Math.Max(0, Math.Min(2, iv));
                else if (k == "Repeat" && int.TryParse(v, out iv)) cur.RepeatCount = Math.Max(1, Math.Min(999, iv));
                else if (k == "Suppress") cur.SuppressOriginal = (v == "1");
                else if (k == "S")
                {
                    var p = v.Split(',');
                    if (p.Length >= 5)
                    {
                        int sk, vk, mb, dl, jt;
                        if (int.TryParse(p[0], out sk) && int.TryParse(p[1], out vk) && int.TryParse(p[2], out mb)
                            && int.TryParse(p[3], out dl) && int.TryParse(p[4], out jt))
                        {
                            cur.Steps.Add(new MacroStep
                            {
                                Kind = (MacroStepKind)Math.Max(0, Math.Min(6, sk)),
                                VkCode = (ushort)Math.Max(0, Math.Min(255, vk)),
                                MouseButton = (byte)Math.Max(0, Math.Min(5, mb)),
                                DelayMs = Math.Max(0, Math.Min(30000, dl)),
                                JitterMs = Math.Max(0, Math.Min(2000, jt))
                            });
                        }
                    }
                }
            }
            return list;
        }

        public static List<MacroDef> ParseAuto(string text, string defaultName, out int skippedMoves)
        {
            skippedMoves = 0;
            if (string.IsNullOrEmpty(text)) return new List<MacroDef>();
            string trimmed = text.TrimStart();
            if (trimmed.StartsWith("<") || text.IndexOf("<MacroEvents", StringComparison.OrdinalIgnoreCase) >= 0)
                return ParseSynapseXml(text, defaultName, out skippedMoves);
            return Parse(text);
        }

        /// <summary>
        /// 解析雷云 3 / 雷云 4 导出的宏 XML（支持单宏/多宏、KeyEvent/KeyboardEvent、Makecode/Key、MouseEvent、Delay）。
        /// 零第三方依赖（无需 System.Xml.dll），保持 csc.exe 零依赖编译兼容。
        /// </summary>
        public static List<MacroDef> ParseSynapseXml(string xml, string defaultName, out int skippedMoves)
        {
            skippedMoves = 0;
            var result = new List<MacroDef>();
            if (string.IsNullOrEmpty(xml)) return result;

            // 去除 XML 注释
            string clean = Regex.Replace(xml, @"<!--[\s\S]*?-->", "");
            var macroBlocks = new List<string>();
            foreach (Match mm in Regex.Matches(clean, @"<Macro\b[^>]*>([\s\S]*?)</Macro>", RegexOptions.IgnoreCase))
                macroBlocks.Add(mm.Groups[1].Value);
            if (macroBlocks.Count == 0 && clean.IndexOf("<MacroEvent", StringComparison.OrdinalIgnoreCase) >= 0)
                macroBlocks.Add(clean);

            int idx = 0;
            foreach (string block in macroBlocks)
            {
                idx++;
                string name = ExtractXmlTag(block, "Name");
                if (string.IsNullOrEmpty(name))
                    name = string.IsNullOrEmpty(defaultName) ? ("雷云宏 " + idx) : (macroBlocks.Count > 1 ? defaultName + " #" + idx : defaultName);

                var def = new MacroDef { Name = DecodeXmlEntities(name) };
                string eventsBody = ExtractXmlTag(block, "MacroEvents");
                if (string.IsNullOrEmpty(eventsBody)) eventsBody = block;

                foreach (Match em in Regex.Matches(eventsBody, @"<MacroEvent\b[^>]*>([\s\S]*?)</MacroEvent>", RegexOptions.IgnoreCase))
                {
                    string ev = em.Groups[1].Value;
                    int delayMs = ParseSynapseDelayMs(ExtractXmlTag(ev, "Delay"));

                    string keyBlock = ExtractXmlTag(ev, "KeyEvent");
                    if (string.IsNullOrEmpty(keyBlock)) keyBlock = ExtractXmlTag(ev, "KeyboardEvent");
                    string mouseBlock = ExtractXmlTag(ev, "MouseEvent");
                    bool hasMove = ev.IndexOf("<MouseMovement", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (!string.IsNullOrEmpty(keyBlock))
                    {
                        ushort vk = ParseSynapseKeyToVk(keyBlock);
                        string stStr = ExtractXmlTag(keyBlock, "State");
                        if (string.IsNullOrEmpty(stStr)) stStr = ExtractXmlTag(keyBlock, "Type");
                        int st = 0;
                        int.TryParse(stStr, out st);
                        if (vk > 0)
                        {
                            def.Steps.Add(new MacroStep
                            {
                                Kind = (st == 1) ? MacroStepKind.KeyUp : MacroStepKind.KeyDown,
                                VkCode = vk
                            });
                        }
                        if (delayMs > 0)
                            def.Steps.Add(new MacroStep { Kind = MacroStepKind.Delay, DelayMs = delayMs });
                    }
                    else if (!string.IsNullOrEmpty(mouseBlock))
                    {
                        byte btn = ParseSynapseMouseButton(mouseBlock);
                        string stStr = ExtractXmlTag(mouseBlock, "State");
                        if (string.IsNullOrEmpty(stStr)) stStr = ExtractXmlTag(mouseBlock, "Type");
                        int st = 0;
                        int.TryParse(stStr, out st);
                        if (btn >= 1 && btn <= 5)
                        {
                            def.Steps.Add(new MacroStep
                            {
                                Kind = (st == 1) ? MacroStepKind.MouseUp : MacroStepKind.MouseDown,
                                MouseButton = btn
                            });
                        }
                        if (delayMs > 0)
                            def.Steps.Add(new MacroStep { Kind = MacroStepKind.Delay, DelayMs = delayMs });
                    }
                    else if (hasMove)
                    {
                        skippedMoves++;
                        if (delayMs > 0)
                            def.Steps.Add(new MacroStep { Kind = MacroStepKind.Delay, DelayMs = delayMs });
                    }
                    else if (delayMs > 0)
                    {
                        def.Steps.Add(new MacroStep { Kind = MacroStepKind.Delay, DelayMs = delayMs });
                    }
                }

                if (def.Steps.Count > 0)
                    result.Add(def);
            }
            return result;
        }

        static string ExtractXmlTag(string src, string tag)
        {
            if (string.IsNullOrEmpty(src)) return "";
            var m = Regex.Match(src, @"<" + tag + @"\b[^>]*>([\s\S]*?)</" + tag + @">", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        static string DecodeXmlEntities(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
                    .Replace("&quot;", "\"").Replace("&apos;", "'");
        }

        static int ParseSynapseDelayMs(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            double v;
            if (!double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                return 0;
            if (v <= 0) return 0;
            // 某些版本以秒的小数存储（如 0.05），标准雷云以毫秒整数存储（如 50）
            if (raw.IndexOf('.') >= 0 && v < 1.0)
                v = v * 1000.0;
            int ms = (int)Math.Round(v);
            if (ms < 1) ms = 1;
            if (ms > 30000) ms = 30000;
            return ms;
        }

        static byte ParseSynapseMouseButton(string mouseBlock)
        {
            string mbStr = ExtractXmlTag(mouseBlock, "MouseButton");
            int val;
            if (!string.IsNullOrEmpty(mbStr) && int.TryParse(mbStr, out val))
            {
                if (val == 1) return 1; // 左键
                if (val == 2) return 2; // 右键
                if (val == 3) return 3; // 中键
                if (val == 4 || val == 8) return 4;  // 侧键后退 X1
                if (val == 5 || val == 16) return 5; // 侧键前进 X2
                return 0;
            }
            string btnStr = ExtractXmlTag(mouseBlock, "Button");
            if (!string.IsNullOrEmpty(btnStr) && int.TryParse(btnStr, out val))
            {
                // 0-based Button 格式：0=左, 1=右, 2=中, 3=X1, 4=X2
                if (val >= 0 && val <= 4) return (byte)(val + 1);
            }
            return 0;
        }

        static ushort ParseSynapseKeyToVk(string keyBlock)
        {
            string mcStr = ExtractXmlTag(keyBlock, "Makecode");
            if (!string.IsNullOrEmpty(mcStr))
            {
                int mc;
                if (int.TryParse(mcStr, out mc) && mc > 0)
                {
                    bool isExt = ExtractXmlTag(keyBlock, "IsExtended").Equals("true", StringComparison.OrdinalIgnoreCase)
                              || ExtractXmlTag(keyBlock, "IsExtended") == "1";
                    if (mc > 0xFF && (mc & 0xFF00) == 0xE000)
                    {
                        isExt = true;
                        mc &= 0xFF;
                    }
                    return ScancodeToVk(mc & 0xFF, isExt);
                }
            }
            string keyStr = ExtractXmlTag(keyBlock, "Key");
            if (string.IsNullOrEmpty(keyStr)) keyStr = ExtractXmlTag(keyBlock, "KeyCode");
            int kv;
            if (!string.IsNullOrEmpty(keyStr) && int.TryParse(keyStr, out kv) && kv > 0 && kv <= 255)
                return (ushort)kv;
            return 0;
        }

        /// <summary>
        /// PS/2 Set-1 硬件扫描码转 Windows 虚拟键码（内置完整 US 映射表 + Windows MapVirtualKey 兜底）。
        /// </summary>
        public static ushort ScancodeToVk(int sc, bool extended)
        {
            if (extended)
            {
                switch (sc)
                {
                    case 0x1C: return 0x0D; // Numpad Enter -> Enter
                    case 0x1D: return 0xA3; // RCtrl
                    case 0x35: return 0x6F; // Numpad /
                    case 0x38: return 0xA5; // RAlt
                    case 0x47: return 0x24; // Home
                    case 0x48: return 0x26; // Up
                    case 0x49: return 0x21; // PageUp
                    case 0x4B: return 0x25; // Left
                    case 0x4D: return 0x27; // Right
                    case 0x4F: return 0x23; // End
                    case 0x50: return 0x28; // Down
                    case 0x51: return 0x22; // PageDown
                    case 0x52: return 0x2D; // Insert
                    case 0x53: return 0x2E; // Delete
                    case 0x5B: return 0x5B; // LWin
                    case 0x5C: return 0x5C; // RWin
                    case 0x5D: return 0x5D; // Apps
                }
            }
            switch (sc)
            {
                case 0x01: return 0x1B; // Esc
                case 0x02: return 0x31; // 1
                case 0x03: return 0x32; // 2
                case 0x04: return 0x33; // 3
                case 0x05: return 0x34; // 4
                case 0x06: return 0x35; // 5
                case 0x07: return 0x36; // 6
                case 0x08: return 0x37; // 7
                case 0x09: return 0x38; // 8
                case 0x0A: return 0x39; // 9
                case 0x0B: return 0x30; // 0
                case 0x0C: return 0xBD; // -
                case 0x0D: return 0xBB; // =
                case 0x0E: return 0x08; // Backspace
                case 0x0F: return 0x09; // Tab
                case 0x10: return 0x51; // Q
                case 0x11: return 0x57; // W
                case 0x12: return 0x45; // E
                case 0x13: return 0x52; // R
                case 0x14: return 0x54; // T
                case 0x15: return 0x59; // Y
                case 0x16: return 0x55; // U
                case 0x17: return 0x49; // I
                case 0x18: return 0x4F; // O
                case 0x19: return 0x50; // P
                case 0x1A: return 0xDB; // [
                case 0x1B: return 0xDD; // ]
                case 0x1C: return 0x0D; // Enter
                case 0x1D: return 0xA2; // LCtrl
                case 0x1E: return 0x41; // A
                case 0x1F: return 0x53; // S
                case 0x20: return 0x44; // D
                case 0x21: return 0x46; // F
                case 0x22: return 0x47; // G
                case 0x23: return 0x48; // H
                case 0x24: return 0x4A; // J
                case 0x25: return 0x4B; // K
                case 0x26: return 0x4C; // L
                case 0x27: return 0xBA; // ;
                case 0x28: return 0xDE; // '
                case 0x29: return 0xC0; // `
                case 0x2A: return 0xA0; // LShift
                case 0x2B: return 0xDC; // \
                case 0x2C: return 0x5A; // Z
                case 0x2D: return 0x58; // X
                case 0x2E: return 0x43; // C
                case 0x2F: return 0x56; // V
                case 0x30: return 0x42; // B
                case 0x31: return 0x4E; // N
                case 0x32: return 0x4D; // M
                case 0x33: return 0xBC; // ,
                case 0x34: return 0xBE; // .
                case 0x35: return 0xBF; // /
                case 0x36: return 0xA1; // RShift
                case 0x37: return 0x6A; // Numpad *
                case 0x38: return 0xA4; // LAlt
                case 0x39: return 0x20; // Space
                case 0x3A: return 0x14; // CapsLock
                case 0x3B: return 0x70; // F1
                case 0x3C: return 0x71; // F2
                case 0x3D: return 0x72; // F3
                case 0x3E: return 0x73; // F4
                case 0x3F: return 0x74; // F5
                case 0x40: return 0x75; // F6
                case 0x41: return 0x76; // F7
                case 0x42: return 0x77; // F8
                case 0x43: return 0x78; // F9
                case 0x44: return 0x79; // F10
                case 0x45: return 0x90; // NumLock
                case 0x46: return 0x91; // ScrollLock
                case 0x47: return 0x67; // Numpad 7
                case 0x48: return 0x68; // Numpad 8
                case 0x49: return 0x69; // Numpad 9
                case 0x4A: return 0x6D; // Numpad -
                case 0x4B: return 0x64; // Numpad 4
                case 0x4C: return 0x65; // Numpad 5
                case 0x4D: return 0x66; // Numpad 6
                case 0x4E: return 0x6B; // Numpad +
                case 0x4F: return 0x61; // Numpad 1
                case 0x50: return 0x62; // Numpad 2
                case 0x51: return 0x63; // Numpad 3
                case 0x52: return 0x60; // Numpad 0
                case 0x53: return 0x6E; // Numpad .
                case 0x57: return 0x7A; // F11
                case 0x58: return 0x7B; // F12
            }
            try
            {
                uint mapped = MapVirtualKey((uint)sc, 1 /* MAPVK_VSC_TO_VK */);
                if (mapped > 0 && mapped <= 255) return (ushort)mapped;
            }
            catch { }
            return 0;
        }

        public void SaveToDefault()
        {
            try
            {
                List<MacroDef> copy;
                lock (_sync) { copy = new List<MacroDef>(Macros); }
                string p = DefaultFilePath();
                // 没有任何宏且尚未创建文件时，不生成空文件
                if (copy.Count == 0 && !File.Exists(p)) return;
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(p, Serialize(copy), Encoding.UTF8);
            }
            catch { }
        }

        public void LoadFromDefault()
        {
            try
            {
                string p = DefaultFilePath();
                if (!File.Exists(p))
                {
                    // 兼容读取旧版 exe 同目录下的 macros.v4m
                    string legacy = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "macros.v4m");
                    if (File.Exists(legacy)) p = legacy;
                    else return;
                }
                var loaded = Parse(File.ReadAllText(p, Encoding.UTF8));
                lock (_sync) { Macros = loaded; }
            }
            catch { }
        }

        public void Dispose()
        {
            _enabled = false;
            _recording = false;
            StopAllPlayback();
            if (_hMouse != IntPtr.Zero) { UnhookWindowsHookEx(_hMouse); _hMouse = IntPtr.Zero; }
            if (_hKbd != IntPtr.Zero) { UnhookWindowsHookEx(_hKbd); _hKbd = IntPtr.Zero; }
        }
    }
}
