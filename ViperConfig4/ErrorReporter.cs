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
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ViperConfig4
{
    /// <summary>
    /// 全局异常捕获、脱敏诊断日志记录与一键提交弹窗（零外部依赖，C# 5.0 兼容）。
    /// 不上传任何个人隐私；用户可先预览全部脱敏内容，再选择去 GitHub 提交 Issue、复制发 QQ 群或导出 .txt。
    /// </summary>
    public static class ErrorReporter
    {
        // === 驱动版本占位常量（正式定号时只需修改此处 1 行） ===
        public const string APP_VERSION = "v1.16.00-rc1";
        public const string REPO_ISSUES_NEW = "https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig/issues/new";
        public const string QQ_GROUP = "572340722";
        const int MAX_RING_LINES = 200;

        static readonly object _lock = new object();
        static readonly List<string> _ring = new List<string>();
        static Func<string> _contextProvider;
        static bool _installed;
        static bool _zh = true;
        static bool _dialogOpen;

        public static string LogFilePath
        {
            get
            {
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViperConfig4", "logs");
                    Directory.CreateDirectory(dir);
                    return Path.Combine(dir, "viper_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                }
                catch
                {
                    return Path.Combine(Path.GetTempPath(), "viperconfig4_" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                }
            }
        }

        public static void SetContextProvider(Func<string> provider)
        {
            _contextProvider = provider;
        }

        public static void InstallGlobalHandlers(bool zh)
        {
            _zh = zh;
            if (_installed) return;
            _installed = true;
            Log("INFO", "ViperConfig 4 " + APP_VERSION + " started.");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                LogError("UI ThreadException", e.Exception);
                ShowReportDialog(null, zh, e.Exception, zh ? "程序遇到未处理错误，您可以查看并提交以下错误日志帮助修复。" : "An unhandled UI error occurred. You can review and submit the log below.");
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                LogError("AppDomain UnhandledException", ex);
                try
                {
                    ShowReportDialog(null, zh, ex, zh ? "后台线程发生未处理错误，您可以复制或导出以下日志反馈给作者。" : "An unhandled background error occurred.");
                }
                catch { }
            };
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                LogError("Task UnobservedException", e.Exception);
                e.SetObserved();
            };
        }

        public static void Log(string level, string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            string line = string.Format("[{0}] [{1}] {2}", DateTime.Now.ToString("HH:mm:ss.fff"), level, message.Replace("\r", "").Replace("\n", " | "));
            lock (_lock)
            {
                _ring.Add(line);
                if (_ring.Count > MAX_RING_LINES) _ring.RemoveAt(0);
                try { File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8); } catch { }
            }
        }

        public static void LogError(string context, Exception ex)
        {
            if (ex == null) { Log("ERR", context); return; }
            Log("ERR", context + ": " + ex.GetType().Name + " - " + ex.Message);
            if (!string.IsNullOrEmpty(ex.StackTrace))
                Log("TRACE", ex.StackTrace);
        }

        public static string BuildDiagnosticBundle(string userNote, Exception triggerEx)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== ViperConfig 4 Error / Diagnostic Report ===");
            sb.AppendLine("App Version : " + APP_VERSION);
            sb.AppendLine("Time (Local): " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("OS          : " + Environment.OSVersion + (Environment.Is64BitOperatingSystem ? " (x64)" : " (x86)"));
            sb.AppendLine(".NET CLR    : " + Environment.Version);
            sb.AppendLine("Log File    : " + Path.GetFileName(LogFilePath));
            if (_contextProvider != null)
            {
                try
                {
                    string ctx = _contextProvider();
                    if (!string.IsNullOrEmpty(ctx)) sb.AppendLine(ctx.TrimEnd());
                }
                catch { }
            }
            if (!string.IsNullOrWhiteSpace(userNote))
            {
                sb.AppendLine();
                sb.AppendLine("--- User Description ---");
                sb.AppendLine(userNote.Trim());
            }
            if (triggerEx != null)
            {
                sb.AppendLine();
                sb.AppendLine("--- Unhandled Exception ---");
                sb.AppendLine(triggerEx.ToString());
            }
            sb.AppendLine();
            sb.AppendLine("--- Recent Logs (last " + MAX_RING_LINES + " lines) ---");
            lock (_lock)
            {
                for (int i = 0; i < _ring.Count; i++)
                    sb.AppendLine(_ring[i]);
            }
            return sb.ToString();
        }

        public static void ShowReportDialog(IWin32Window owner, bool zh, Exception triggerEx, string banner)
        {
            if (_dialogOpen) return;
            _dialogOpen = true;
            try
            {
                using (var dlg = new Form())
                {
                    Color bg = Color.FromArgb(17, 20, 24);
                    Color inputBg = Color.FromArgb(24, 29, 36);
                    Color txt = Color.FromArgb(236, 242, 248);
                    Color muted = Color.FromArgb(148, 162, 178);
                    Color green = Color.FromArgb(0, 230, 118);
                    Color cyan = Color.FromArgb(56, 189, 248);
                    Color errCol = Color.FromArgb(239, 83, 80);

                    dlg.Text = zh ? "提交错误日志 · ViperConfig 4" : "Submit Error Log · ViperConfig 4";
                    dlg.ClientSize = new Size(640, 500);
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.StartPosition = (owner != null) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                    dlg.BackColor = bg;
                    dlg.ForeColor = txt;
                    dlg.Font = new Font("Microsoft YaHei UI", 9.0f);

                    var lblTop = new Label
                    {
                        Text = string.IsNullOrEmpty(banner)
                            ? (zh ? "遇到报错或异常时，可在此预览并提交脱敏诊断日志（不含任何个人隐私/密码）。"
                                  : "Review and submit a sanitized diagnostic log (no personal data or secrets).")
                            : banner,
                        Location = new Point(18, 14), Size = new Size(604, 34),
                        ForeColor = (triggerEx != null) ? errCol : txt,
                        Font = new Font("Microsoft YaHei UI", 9.2f, (triggerEx != null) ? FontStyle.Bold : FontStyle.Regular)
                    };

                    var lblNote = new Label
                    {
                        Text = zh ? "问题描述（可选，例如：刚才点击了哪个按钮/做了什么操作）："
                                  : "What were you doing? (optional):",
                        Location = new Point(18, 52), AutoSize = true, ForeColor = muted, Font = new Font("Microsoft YaHei UI", 8.4f)
                    };
                    var txtNote = new TextBox
                    {
                        Location = new Point(18, 72), Size = new Size(604, 52),
                        Multiline = true, BackColor = inputBg, ForeColor = txt, BorderStyle = BorderStyle.FixedSingle
                    };

                    var lblPrev = new Label
                    {
                        Text = zh ? "将要提交的脱敏日志预览：" : "Sanitized log preview:",
                        Location = new Point(18, 132), AutoSize = true, ForeColor = muted, Font = new Font("Microsoft YaHei UI", 8.4f)
                    };
                    var txtLog = new TextBox
                    {
                        Location = new Point(18, 152), Size = new Size(604, 276),
                        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                        BackColor = Color.FromArgb(12, 15, 19), ForeColor = Color.FromArgb(204, 218, 232),
                        BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 8.4f),
                        Text = BuildDiagnosticBundle("", triggerEx)
                    };
                    txtNote.TextChanged += (s, e) => { txtLog.Text = BuildDiagnosticBundle(txtNote.Text, triggerEx); };

                    Func<string, int, int, Color, Button> mkBtn = (label, x, w, accent) =>
                    {
                        var b = new Button
                        {
                            Text = label, Location = new Point(x, 442), Size = new Size(w, 38),
                            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(28, 34, 42),
                            ForeColor = accent, Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                            Cursor = Cursors.Hand
                        };
                        b.FlatAppearance.BorderColor = accent;
                        b.FlatAppearance.BorderSize = 1;
                        return b;
                    };

                    var btnGh = mkBtn(zh ? "去 GitHub 提交 Issue" : "Open GitHub Issue", 18, 196, green);
                    btnGh.BackColor = Color.FromArgb(20, 56, 40);
                    btnGh.Click += (s, e) =>
                    {
                        string full = BuildDiagnosticBundle(txtNote.Text, triggerEx);
                        try { Clipboard.SetText(full); } catch { }
                        string title = triggerEx != null ? ("[Bug] " + triggerEx.GetType().Name + ": " + triggerEx.Message) : "[Bug] ViperConfig 4 错误报告";
                        if (title.Length > 90) title = title.Substring(0, 90);
                        string snippet = full.Length > 1800 ? (full.Substring(0, 1800) + "\n...(完整日志已复制到剪贴板，请直接 Ctrl+V 替换/粘贴)...") : full;
                        string body = "### 问题描述\n" + (string.IsNullOrWhiteSpace(txtNote.Text) ? "(请简述复现步骤)" : txtNote.Text.Trim()) + "\n\n### 诊断日志\n```text\n" + snippet + "\n```";
                        string url = REPO_ISSUES_NEW + "?title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body);
                        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
                        MessageBox.Show(dlg,
                            zh ? "完整日志已复制到剪贴板，并已打开 GitHub Issue 页面！\n如果日志较长被截断，直接在页面里 Ctrl+V 粘贴完整日志即可。"
                               : "Full log copied to clipboard and GitHub Issue page opened!",
                            "ViperConfig 4", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    };

                    var btnCopy = mkBtn(zh ? "复制日志 (QQ群 572340722)" : "Copy Log (QQ 572340722)", 224, 210, cyan);
                    btnCopy.Click += (s, e) =>
                    {
                        try { Clipboard.SetText(BuildDiagnosticBundle(txtNote.Text, triggerEx)); } catch { }
                        MessageBox.Show(dlg,
                            zh ? "✓ 已复制完整脱敏日志！\n欢迎直接粘贴发送到官方 QQ 交流群：" + QQ_GROUP
                               : "✓ Full log copied! You can paste it in QQ Group: " + QQ_GROUP,
                            "ViperConfig 4", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    };

                    var btnSave = mkBtn(zh ? "导出 .txt" : "Save .txt", 444, 96, txt);
                    btnSave.Click += (s, e) =>
                    {
                        using (var sfd = new SaveFileDialog { Filter = "Log (*.txt)|*.txt", FileName = "ViperConfig4_ErrorLog_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt" })
                        {
                            if (sfd.ShowDialog(dlg) == DialogResult.OK)
                            {
                                try
                                {
                                    File.WriteAllText(sfd.FileName, BuildDiagnosticBundle(txtNote.Text, triggerEx), Encoding.UTF8);
                                    MessageBox.Show(dlg, zh ? "✓ 已导出日志文件！" : "✓ Log exported!", "ViperConfig 4", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                }
                                catch (Exception ex) { MessageBox.Show(dlg, ex.Message, "ViperConfig 4", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                            }
                        }
                    };

                    var btnClose = mkBtn(zh ? "关闭" : "Close", 548, 74, muted);
                    btnClose.Click += (s, e) => dlg.Close();

                    dlg.Controls.AddRange(new Control[] { lblTop, lblNote, txtNote, lblPrev, txtLog, btnGh, btnCopy, btnSave, btnClose });
                    dlg.ShowDialog(owner);
                }
            }
            finally
            {
                _dialogOpen = false;
            }
        }
    }
}
