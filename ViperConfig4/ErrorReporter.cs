// ============================================================================
// ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
// Original Author: Qiye-Theideamaker
// Co-author:       loannes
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
        const int MAX_RING_LINES = 200;

        static readonly object _lock = new object();
        static readonly List<string> _ring = new List<string>();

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

#if !VIPER_LOG_ONLY
        public const string APP_VERSION = "v" + Program.Version;
        public const string REPO_ISSUES_NEW = "https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig/issues/new";
        public const string QQ_GROUP = "572340722";
        static Func<string> _contextProvider;
        static bool _installed;
        static bool _zh = true;
        static bool _dialogOpen;

        public static void SetContextProvider(Func<string> provider)
        {
            _contextProvider = provider;
        }

        public static void InstallGlobalHandlers(bool zh)
        {
            _zh = zh;
            if (_installed) return;
            _installed = true;
            Log("INFO", Program.ProductName + " " + APP_VERSION + " started.");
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

        public static string BuildDiagnosticBundle(string userNote, Exception triggerEx)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== " + Program.ProductName + " Error / Diagnostic Report ===");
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
                    Ui.DarkChrome(dlg);
                    Color bg = Ui.Canvas, inputBg = Ui.Field, txt = Ui.Ink, muted = Ui.Muted, errCol = Ui.Error;

                    dlg.Text = (zh ? "提交错误日志 · " : "Submit Error Log · ") + Program.ProductName;
                    dlg.ClientSize = new Size(640, 500);
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.StartPosition = (owner != null) ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                    dlg.BackColor = bg;
                    dlg.ForeColor = txt;
                    dlg.Font = Ui.Font(14);

                    var lblTop = new Label
                    {
                        Text = string.IsNullOrEmpty(banner)
                            ? (zh ? "问题反馈" : "Report an issue")
                            : banner,
                        Location = new Point(18, 14), Size = new Size(604, 34),
                        ForeColor = (triggerEx != null) ? errCol : txt,
                        Font = Ui.Font(triggerEx != null ? 13 : 19, true)
                    };

                    var lblNote = new Label
                    {
                        Text = zh ? "问题描述（选填）" : "Description (optional)",
                        Location = new Point(18, 52), AutoSize = true, ForeColor = muted, Font = Ui.Font(13)
                    };
                    var txtNote = new TextBox
                    {
                        Location = new Point(18, 72), Size = new Size(604, 52),
                        Multiline = true, BackColor = inputBg, ForeColor = txt, BorderStyle = BorderStyle.None
                    };

                    var lblPrev = new Label
                    {
                        Text = zh ? "脱敏日志预览 · 打开 GitHub 时将附带问题描述和日志" : "Sanitized log · Opening GitHub includes your description and log",
                        Location = new Point(18, 132), AutoSize = true, ForeColor = muted, Font = Ui.Font(13)
                    };
                    // Capture hardware once. Export exactly the snapshot the user reviewed.
                    string report = BuildDiagnosticBundle("", triggerEx);
                    var txtLog = new TextBox
                    {
                        Location = new Point(18, 152), Size = new Size(604, 276),
                        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                        BackColor = Ui.Panel, ForeColor = Ui.Ink,
                        BorderStyle = BorderStyle.None, Font = new Font("Consolas", 13, GraphicsUnit.Pixel),
                        Text = report
                    };
                    txtNote.TextChanged += (s, e) => {
                        txtLog.Text = string.IsNullOrWhiteSpace(txtNote.Text) ? report :
                            "--- User Description ---\r\n" + txtNote.Text.Trim() + "\r\n\r\n" + report;
                    };

                    var btnGh = new UiButton { Text = zh ? "打开 GitHub" : "Open GitHub", Glyph = "external-link",
                        Primary = true, Bounds = new Rectangle(18, 442, 175, 38) };
                    btnGh.Click += (s, e) =>
                    {
                        string full = txtLog.Text;
                        try { Clipboard.SetText(full); } catch { }
                        string title = triggerEx != null ? ("[Bug] " + triggerEx.GetType().Name + ": " + triggerEx.Message) :
                            "[Bug] " + Program.ProductName + (zh ? " 错误报告" : " Error report");
                        if (title.Length > 90) title = title.Substring(0, 90);
                        string snippet = full.Length > 1800 ? (full.Substring(0, 1800) + "\n...(完整日志已复制到剪贴板，请直接 Ctrl+V 替换/粘贴)...") : full;
                        string body = "### 问题描述\n" + (string.IsNullOrWhiteSpace(txtNote.Text) ? "(请简述复现步骤)" : txtNote.Text.Trim()) + "\n\n### 诊断日志\n```text\n" + snippet + "\n```";
                        string url = REPO_ISSUES_NEW + "?title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body);
                        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
                        lblPrev.Text = zh ? "完整日志已复制，长日志可能需要手动粘贴" : "Full log copied. Long logs may need to be pasted.";
                    };

                    var btnCopy = new UiButton { Text = zh ? "复制日志" : "Copy log", Glyph = "copy", Bounds = new Rectangle(203, 442, 140, 38) };
                    btnCopy.Click += (s, e) =>
                    {
                        try {
                            Clipboard.SetText(txtLog.Text);
                            lblPrev.Text = (zh ? "已复制 · QQ 群 " : "Copied · QQ group ") + QQ_GROUP;
                        } catch (Exception ex) { lblPrev.Text = ex.Message; }
                    };

                    var btnSave = new UiButton { Text = zh ? "导出 .txt" : "Save .txt", Glyph = "download", Bounds = new Rectangle(353, 442, 133, 38) };
                    btnSave.Click += (s, e) =>
                    {
                        using (var sfd = new SaveFileDialog { Filter = "Log (*.txt)|*.txt", FileName = Program.ProductName + "_ErrorLog_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt" })
                        {
                            if (sfd.ShowDialog(dlg) == DialogResult.OK)
                            {
                                try
                                {
                                    File.WriteAllText(sfd.FileName, txtLog.Text, Encoding.UTF8);
                                    lblPrev.Text = zh ? "已导出日志" : "Log exported";
                                }
                                catch (Exception ex) { MessageBox.Show(dlg, ex.Message, Program.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                            }
                        }
                    };

                    var btnClose = new UiButton { Text = zh ? "关闭" : "Close", Bounds = new Rectangle(530, 442, 92, 38) };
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
#endif
    }
}
