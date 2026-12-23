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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ViperConfig4
{
    /// <summary>
    /// 方案 C（Aero Telemetry）× PCL2 主题自适应配色引擎、壁纸主色提取与边框流光系统。
    /// 纯 .NET Framework 4.8 + C# 5 零外部依赖。
    /// </summary>
    public static class UiTheme
    {
        // 基础深午夜蓝灰表面色（静态基色）
        public static readonly Color Bg         = Color.FromArgb(9, 13, 22);      // #090D16
        public static readonly Color Side       = Color.FromArgb(13, 19, 33);     // #0D1321
        public static readonly Color Card       = Color.FromArgb(17, 25, 41);     // #111929
        public static readonly Color Card2      = Color.FromArgb(23, 34, 54);     // #172236
        public static readonly Color Input      = Color.FromArgb(20, 30, 48);     // #141E30
        public static readonly Color BorderBase = Color.FromArgb(34, 48, 74);     // #22304A
        public static readonly Color BorderSoft = Color.FromArgb(26, 38, 60);     // #1A263C

        // 动态派生主题色（参考 PCL2：换壁纸或换主题色时全局即时刷新）
        public static Color Accent     = Color.FromArgb(16, 185, 129);   // 主强调色（默认翡翠绿）
        public static Color AccentSoft = Color.FromArgb(16, 54, 48);     // 主色深底
        public static Color AccentBd   = Color.FromArgb(24, 138, 102);   // 主色高亮描边
        public static Color Border     = Color.FromArgb(34, 56, 76);     // 融合主题微光的卡片边框
        public static Color HeroStart  = Color.FromArgb(14, 24, 43);     // 顶栏渐变起点（微融主题色）
        public static Color HeroMid    = Color.FromArgb(18, 32, 56);
        public static Color HeroEnd    = Color.FromArgb(12, 20, 36);

        // 语义辅助色
        public static readonly Color Cyan       = Color.FromArgb(56, 189, 248);   // #38BDF8 冰蓝
        public static readonly Color CyanSoft   = Color.FromArgb(16, 44, 68);
        public static readonly Color Warn       = Color.FromArgb(245, 158, 11);   // #F59E0B 琥珀
        public static readonly Color WarnSoft   = Color.FromArgb(46, 34, 18);
        public static readonly Color Err        = Color.FromArgb(239, 68, 68);    // #EF4444 告警红
        public static readonly Color ErrSoft    = Color.FromArgb(56, 22, 28);
        public static readonly Color Pink       = Color.FromArgb(244, 114, 182);  // 赞助粉
        public static readonly Color PinkSoft   = Color.FromArgb(50, 22, 42);

        // 文本色
        public static readonly Color Text       = Color.FromArgb(240, 246, 255);  // #F0F6FF
        public static readonly Color Muted      = Color.FromArgb(141, 162, 194);  // #8DA2C2
        public static readonly Color Dim        = Color.FromArgb(92, 112, 144);

        // 全局自定义背景缓存与全维度透明度控制（0..255）
        public static Bitmap CachedWallpaper;
        public static int CardOpacity = 255;     // 卡片透明度
        public static int BorderAlpha = 220;     // 边框透明度 (0..255)
        public static int ControlAlpha = 220;    // 选项/按钮/内部控件透明度 (80..255)

        // 8 套 PCL2 风格精选主题色预设
        public static readonly string[] PresetNamesZh = { "翡翠毒蝰", "科技天蓝", "樱花猫粉", "幻影电紫", "落日炽橙", "鎏金琥珀", "绯红战意", "极简霜白" };
        public static readonly string[] PresetNamesEn = { "Emerald", "Sky Blue", "Sakura", "Violet", "Sunset", "Amber", "Crimson", "Frost" };
        public static readonly Color[] PresetColors = {
            Color.FromArgb(16, 185, 129),   // 翡翠绿
            Color.FromArgb(56, 189, 248),   // 科技蓝
            Color.FromArgb(244, 114, 182),  // 樱花粉
            Color.FromArgb(168, 85, 247),   // 幻影紫
            Color.FromArgb(249, 115, 22),   // 落日橙
            Color.FromArgb(245, 158, 11),   // 鎏金黄
            Color.FromArgb(244, 63, 94),    // 绯红
            Color.FromArgb(226, 232, 240)   // 极简霜白
        };

        public static Color Blend(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            int r = (int)(a.R + (b.R - a.R) * t);
            int g = (int)(a.G + (b.G - a.G) * t);
            int bl = (int)(a.B + (b.B - a.B) * t);
            return Color.FromArgb(r, g, bl);
        }

        /// <summary>
        /// 应用主题强调色，并自动派生深底、高亮描边、PCL2 风格微光边框与顶栏氛围渐变。
        /// </summary>
        public static void ApplyAccent(Color accent, int borderTintPct)
        {
            Accent = accent;
            AccentSoft = Blend(Bg, accent, 0.20f);
            AccentBd = Blend(BorderBase, accent, 0.62f);
            float bt = Math.Max(0, Math.Min(100, borderTintPct)) / 100.0f;
            Border = Blend(BorderBase, accent, bt * 0.42f);
            HeroStart = Blend(Color.FromArgb(14, 22, 38), accent, 0.08f + bt * 0.08f);
            HeroMid = Blend(Color.FromArgb(17, 27, 46), accent, 0.05f + bt * 0.05f);
            HeroEnd = Color.FromArgb(12, 19, 34);
        }

        /// <summary>
        /// 参考 PCL2 主题色自适应算法：从自定义壁纸中提取鲜活主色，并校准 HSL 饱和度与明度以适配暗黑界面。
        /// </summary>
        public static Color ExtractAdaptiveAccent(Image img)
        {
            if (img == null) return PresetColors[0];
            try
            {
                using (var small = new Bitmap(48, 48))
                {
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        g.DrawImage(img, 0, 0, 48, 48);
                    }
                    double[] bucketWeight = new double[12];
                    double[] bucketR = new double[12];
                    double[] bucketG = new double[12];
                    double[] bucketB = new double[12];

                    for (int y = 0; y < 48; y++)
                    {
                        for (int x = 0; x < 48; x++)
                        {
                            Color c = small.GetPixel(x, y);
                            float h, s, l;
                            RgbToHsl(c, out h, out s, out l);
                            if (l < 0.16f || l > 0.88f || s < 0.18f) continue;
                            int idx = ((int)(h / 30.0f)) % 12;
                            if (idx < 0) idx += 12;
                            double w = s * (1.0 - Math.Abs(l - 0.52) * 1.4);
                            if (w <= 0) continue;
                            bucketWeight[idx] += w;
                            bucketR[idx] += c.R * w;
                            bucketG[idx] += c.G * w;
                            bucketB[idx] += c.B * w;
                        }
                    }

                    int best = -1;
                    double maxW = 0;
                    for (int i = 0; i < 12; i++)
                    {
                        if (bucketWeight[i] > maxW) { maxW = bucketWeight[i]; best = i; }
                    }
                    if (best < 0 || maxW < 0.5) return PresetColors[1];

                    Color avg = Color.FromArgb(
                        Math.Max(0, Math.Min(255, (int)(bucketR[best] / maxW))),
                        Math.Max(0, Math.Min(255, (int)(bucketG[best] / maxW))),
                        Math.Max(0, Math.Min(255, (int)(bucketB[best] / maxW))));
                    float ah, asat, al;
                    RgbToHsl(avg, out ah, out asat, out al);
                    // 校准至暗黑高对比甜点区（PCL2 风格通透主色）
                    asat = Math.Max(0.56f, Math.Min(0.86f, asat));
                    al = Math.Max(0.56f, Math.Min(0.68f, al));
                    return HslToRgb(ah, asat, al);
                }
            }
            catch
            {
                return PresetColors[0];
            }
        }

        static void RgbToHsl(Color c, out float h, out float s, out float l)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            l = (max + min) * 0.5f;
            if (Math.Abs(max - min) < 0.0001f) { h = 0f; s = 0f; return; }
            float d = max - min;
            s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6f : 0f);
            else if (max == g) h = (b - r) / d + 2f;
            else h = (r - g) / d + 4f;
            h *= 60f;
        }

        static float Hue2Rgb(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }

        static Color HslToRgb(float h, float s, float l)
        {
            float r, g, b;
            if (s <= 0.0001f) { r = g = b = l; }
            else
            {
                float q = l < 0.5f ? l * (1f + s) : l + s - l * s;
                float p = 2f * l - q;
                float hk = h / 360f;
                r = Hue2Rgb(p, q, hk + 1f / 3f);
                g = Hue2Rgb(p, q, hk);
                b = Hue2Rgb(p, q, hk - 1f / 3f);
            }
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, (int)Math.Round(r * 255f))),
                Math.Max(0, Math.Min(255, (int)Math.Round(g * 255f))),
                Math.Max(0, Math.Min(255, (int)Math.Round(b * 255f))));
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            return RoundRect(new RectangleF(r.X, r.Y, r.Width, r.Height), (float)radius);
        }

        /// <summary>
        /// 按指定比例模式（0=保持比例填充Cover / 1=保持比例完整Contain / 2=拉伸铺满）、
        /// 自定义缩放百分比（50%..250%）及水平/垂直构图偏移预合成单帧壁纸缓存。
        /// </summary>
        public static Bitmap BuildCoverWallpaper(Image src, Size target, int dimAlpha, int fitMode, int zoomPct, int offsetX, int offsetY)
        {
            if (src == null || target.Width <= 4 || target.Height <= 4) return null;
            int w = target.Width;
            int h = target.Height;
            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Bg);

                float zoom = Math.Max(50, Math.Min(250, zoomPct)) / 100.0f;
                float drawW, drawH;
                if (fitMode == 2)
                {
                    // 拉伸铺满
                    drawW = w * zoom;
                    drawH = h * zoom;
                }
                else
                {
                    float scaleX = (float)w / Math.Max(1, src.Width);
                    float scaleY = (float)h / Math.Max(1, src.Height);
                    // 0 = 保持比例填充 (Cover), 1 = 保持比例完整显示 (Contain)
                    float baseScale = (fitMode == 1) ? Math.Min(scaleX, scaleY) : Math.Max(scaleX, scaleY);
                    drawW = src.Width * baseScale * zoom;
                    drawH = src.Height * baseScale * zoom;
                }

                float ox = Math.Max(-100, Math.Min(100, offsetX)) / 100.0f;
                float oy = Math.Max(-100, Math.Min(100, offsetY)) / 100.0f;
                float drawX = (w - drawW) * 0.5f + ox * w * 0.5f;
                float drawY = (h - drawH) * 0.5f + oy * h * 0.5f;

                g.DrawImage(src, drawX, drawY, drawW, drawH);

                int a = Math.Max(40, Math.Min(245, dimAlpha));
                using (var br = new SolidBrush(Color.FromArgb(a, Bg)))
                    g.FillRectangle(br, 0, 0, w, h);
            }
            return bmp;
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true)]
        static extern int SetPreferredAppMode(int preferredAppMode);

        [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true)]
        static extern void FlushMenuThemes();

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        static bool _appDarkModeInited;

        /// <summary>
        /// 在进程级启用 Windows 10 1903+ / Windows 11 暗黑控件主题（ForceDark），确保即便系统处于浅色模式滚动条也保持深色。
        /// </summary>
        public static void EnsureAppDarkMode()
        {
            if (_appDarkModeInited) return;
            _appDarkModeInited = true;
            try
            {
                SetPreferredAppMode(2); // ForceDark
                FlushMenuThemes();
            }
            catch { }
        }

        /// <summary>
        /// 为 WinForms 原生滚动容器/列表启用 Windows 10/11 原生暗黑滚动条（老系统自动静默忽略）。
        /// </summary>
        public static void ApplyDarkScrollbars(Control c)
        {
            if (c == null) return;
            EnsureAppDarkMode();
            if (c.IsHandleCreated)
            {
                try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
            }
            else
            {
                c.HandleCreated += (s, e) => {
                    EnsureAppDarkMode();
                    try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
                };
            }
        }

        /// <summary>
        /// 启用 DWM 暗黑窗体框架属性（Windows 10 1903+ / Windows 11），避免系统绘制浅色边条。
        /// </summary>
        public static void ApplyDarkWindowFrame(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            try
            {
                int val = 1;
                DwmSetWindowAttribute(f.Handle, 20, ref val, sizeof(int));
                DwmSetWindowAttribute(f.Handle, 19, ref val, sizeof(int));
            }
            catch { }
        }
    }

    /// <summary>
    /// Windows 系统「提高指针精确度（Enhance Pointer Precision / 鼠标加速）」原生 Win32 读写工具。
    /// </summary>
    public static class WinPointerPrecision
    {
        const uint SPI_GETMOUSE = 0x0003;
        const uint SPI_SETMOUSE = 0x0004;
        const uint SPIF_UPDATEINIFILE = 0x01;
        const uint SPIF_SENDCHANGE = 0x02;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SystemParametersInfo(uint uiAction, uint uiParam, int[] pvParam, uint fWinIni);

        public static bool TryGetEnabled(out bool enabled)
        {
            enabled = false;
            try
            {
                int[] p = new int[3];
                if (!SystemParametersInfo(SPI_GETMOUSE, 0, p, 0)) return false;
                enabled = (p[2] != 0);
                return true;
            }
            catch { return false; }
        }

        public static bool SetEnabled(bool enable)
        {
            try
            {
                int[] p = new int[3];
                if (!SystemParametersInfo(SPI_GETMOUSE, 0, p, 0))
                {
                    p[0] = 6; p[1] = 10; p[2] = 0;
                }
                if (enable)
                {
                    if (p[0] == 0 && p[1] == 0) { p[0] = 6; p[1] = 10; }
                    p[2] = 1;
                }
                else
                {
                    p[0] = 0;
                    p[1] = 0;
                    p[2] = 0;
                }
                return SystemParametersInfo(SPI_SETMOUSE, 0, p, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// 轻量本地 UI 偏好持久化（ui_prefs.cfg）：保存壁纸、PCL2 主题自适应、自定义色、边框染色与窗口大小。
    /// </summary>
    public class UiPrefs
    {
        public string BgImagePath = "";
        public int BgDimAlpha = 165;
        public int CardAlpha = 212;
        public int BorderAlpha = 215;     // 边框透明度 (0..255)
        public int ControlAlpha = 220;    // 选项/控件透明度 (90..255)
        public int BgFitMode = 0;         // 0=保持比例填充(Cover), 1=保持比例完整(Contain), 2=拉伸铺满
        public int BgZoomPct = 100;       // 50..250 (%)
        public int BgOffsetX = 0;         // -100..100 (%)
        public int BgOffsetY = 0;         // -100..100 (%)
        public bool AutoAccentFromBg = true;
        public int AccentRgb = Color.FromArgb(16, 185, 129).ToArgb();
        public int BorderTintPct = 36;
        public int WinWidth = 1220;
        public int WinHeight = 770;
        public string LastSeenFwVersion = "";

        static string PrefsPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViperConfig4");
                return Path.Combine(dir, "ui_prefs.cfg");
            }
        }

        public static UiPrefs Load()
        {
            var p = new UiPrefs();
            try
            {
                string path = PrefsPath;
                if (!File.Exists(path))
                {
                    string legacy = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui_prefs.cfg");
                    if (File.Exists(legacy)) path = legacy;
                    else return p;
                }
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    int iv;
                    if (k == "BgImagePath") p.BgImagePath = v;
                    else if (k == "BgDimAlpha" && int.TryParse(v, out iv)) p.BgDimAlpha = Math.Max(60, Math.Min(240, iv));
                    else if (k == "CardAlpha" && int.TryParse(v, out iv)) p.CardAlpha = Math.Max(80, Math.Min(255, iv));
                    else if (k == "BorderAlpha" && int.TryParse(v, out iv)) p.BorderAlpha = Math.Max(0, Math.Min(255, iv));
                    else if (k == "ControlAlpha" && int.TryParse(v, out iv)) p.ControlAlpha = Math.Max(90, Math.Min(255, iv));
                    else if (k == "BgFitMode" && int.TryParse(v, out iv)) p.BgFitMode = Math.Max(0, Math.Min(2, iv));
                    else if (k == "BgZoomPct" && int.TryParse(v, out iv)) p.BgZoomPct = Math.Max(50, Math.Min(250, iv));
                    else if (k == "BgOffsetX" && int.TryParse(v, out iv)) p.BgOffsetX = Math.Max(-100, Math.Min(100, iv));
                    else if (k == "BgOffsetY" && int.TryParse(v, out iv)) p.BgOffsetY = Math.Max(-100, Math.Min(100, iv));
                    else if (k == "AutoAccentFromBg") p.AutoAccentFromBg = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    else if (k == "AccentRgb" && int.TryParse(v, out iv)) p.AccentRgb = iv;
                    else if (k == "BorderTintPct" && int.TryParse(v, out iv)) p.BorderTintPct = Math.Max(0, Math.Min(100, iv));
                    else if (k == "WinWidth" && int.TryParse(v, out iv)) p.WinWidth = Math.Max(960, Math.Min(3840, iv));
                    else if (k == "WinHeight" && int.TryParse(v, out iv)) p.WinHeight = Math.Max(640, Math.Min(2160, iv));
                    else if (k == "LastSeenFwVersion") p.LastSeenFwVersion = v;
                }
            }
            catch { }
            return p;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("BgImagePath=" + (BgImagePath ?? ""));
                sb.AppendLine("BgDimAlpha=" + BgDimAlpha);
                sb.AppendLine("CardAlpha=" + CardAlpha);
                sb.AppendLine("BorderAlpha=" + BorderAlpha);
                sb.AppendLine("ControlAlpha=" + ControlAlpha);
                sb.AppendLine("BgFitMode=" + BgFitMode);
                sb.AppendLine("BgZoomPct=" + BgZoomPct);
                sb.AppendLine("BgOffsetX=" + BgOffsetX);
                sb.AppendLine("BgOffsetY=" + BgOffsetY);
                sb.AppendLine("AutoAccentFromBg=" + (AutoAccentFromBg ? "1" : "0"));
                sb.AppendLine("AccentRgb=" + AccentRgb);
                sb.AppendLine("BorderTintPct=" + BorderTintPct);
                sb.AppendLine("WinWidth=" + WinWidth);
                sb.AppendLine("WinHeight=" + WinHeight);
                sb.AppendLine("LastSeenFwVersion=" + (LastSeenFwVersion ?? ""));
                string p = PrefsPath;
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(p, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
