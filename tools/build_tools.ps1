# ============================================================================
# ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
# Original Author: Qiye-Theideamaker (https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)
# 【严禁商用 · 严禁转载 · 允许署名二次开发（二次产物亦不得商用）】详见 LICENSE。
# ============================================================================

param([switch]$PatchBuilderOnly)

$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$pbOut = Join-Path $dir 'PatchBuilderV7.exe'
$pbSrc = Join-Path $dir 'PatchBuilderV7.cs'
Write-Output 'Building PatchBuilderV7.exe...'
& $csc /nologo /optimize+ /platform:x64 `
    /r:System.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    "/out:$pbOut" (Join-Path $dir '..\BuildInfo.cs') $pbSrc
if ($LASTEXITCODE -ne 0) { throw "PatchBuilderV7 build failed ($LASTEXITCODE)" }
Write-Output ("Built PatchBuilderV7.exe v{0}" -f (Get-Item $pbOut).VersionInfo.ProductVersion)
if ($PatchBuilderOnly) { return }

$labOut = Join-Path $dir 'ViperV4Lab.exe'
$labSrc = Join-Path $dir 'ViperV4Lab.cs'
Write-Output 'Building ViperV4Lab.exe...'
& $csc /nologo /optimize+ /platform:x64 /target:winexe `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/out:$labOut" $labSrc
if ($LASTEXITCODE -ne 0) { throw "ViperV4Lab build failed ($LASTEXITCODE)" }

$hkOut = Join-Path $dir 'v4hook.exe'
$hkSrc = Join-Path $dir 'v4hook.cs'
Write-Output 'Building v4hook.exe...'
& $csc /nologo /optimize+ /platform:x64 `
    /r:System.dll `
    "/out:$hkOut" $hkSrc
if ($LASTEXITCODE -ne 0) { throw "v4hook build failed ($LASTEXITCODE)" }

Write-Output 'ALL TOOLS BUILT SUCCESSFULLY.'
