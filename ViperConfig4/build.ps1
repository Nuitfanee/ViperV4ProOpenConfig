# ============================================================================
# ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
# Original Author: Qiye-Theideamaker (https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)
# Upstream co-author: loannes
# 【严禁商用 · 严禁转载 · 允许署名二次开发（二次产物亦不得商用）】详见 LICENSE。
# ============================================================================

$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$buildInfo = Join-Path $dir '..\BuildInfo.cs'
$build = Add-Type -Path $buildInfo -PassThru
$outExe = Join-Path $dir ($build::ClientName + $build::ExeSuffix)

$ico = Join-Path $dir 'app.ico'
$png = Join-Path $dir 'app_icon.png'
$extraArgs = @()
if (Test-Path $ico) { $extraArgs += "/win32icon:$ico" }
if (Test-Path $png) { $extraArgs += "/resource:$png,ViperConfig4.app_icon.png" }

& $csc /nologo /optimize+ /platform:x64 /target:winexe `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/resource:$dir\lucide.png,ViperConfig4.lucide.png" `
    "/resource:$dir\lucide-LICENSE.txt,ViperConfig4.lucide-LICENSE.txt" `
    "/resource:$dir\viper.png,ViperConfig4.viper.png" `
    "/resource:$dir\receiver.png,ViperConfig4.receiver.png" `
    @extraArgs `
    /out:$outExe `
    $buildInfo `
    (Join-Path $dir 'Program.cs') `
    (Join-Path $dir 'ViperProtocol.cs') `
    (Join-Path $dir 'FirmwareManager.cs') `
    (Join-Path $dir 'ErrorReporter.cs') `
    (Join-Path $dir 'MacroEngine.cs') `
    (Join-Path $dir 'Ui.cs') `
    (Join-Path $dir 'MainForm.Layout.cs') `
    (Join-Path $dir 'MainForm.Performance.cs') `
    (Join-Path $dir 'MainForm.Analytics.cs') `
    (Join-Path $dir 'SensitivityMatcherDialog.cs') `
    (Join-Path $dir 'UiTheme.cs') `
    (Join-Path $dir 'MainForm.cs') `
    (Join-Path $dir 'MainForm.Sensor.cs') `
    (Join-Path $dir 'MainForm.Recovery.cs') `
    (Join-Path $dir 'MainForm.KeysAndTools.cs')

if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

# 运行双语离线自检
$pZh = Start-Process -FilePath $outExe -ArgumentList '--selftest','--zh' -Wait -PassThru -NoNewWindow
if ($pZh.ExitCode -ne 0) { throw "Selftest ZH failed ($($pZh.ExitCode))" }
$pEn = Start-Process -FilePath $outExe -ArgumentList '--selftest','--en' -Wait -PassThru -NoNewWindow
if ($pEn.ExitCode -ne 0) { throw "Selftest EN failed ($($pEn.ExitCode))" }

# Keep the local preview command independent of the release version.
Copy-Item -LiteralPath $outExe -Destination (Join-Path $dir ($build::ClientName + '.exe'))

$hash = (Get-FileHash $outExe -Algorithm SHA256).Hash
$size = (Get-Item $outExe).Length
Write-Output ("BUILD & SELFTEST PASS: {0} ({1} bytes) SHA256={2}" -f $outExe, $size, $hash)
