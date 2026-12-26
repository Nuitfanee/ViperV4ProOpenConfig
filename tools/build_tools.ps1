# ============================================================================
# ViperV4Pro-OpenConfig — 非盈利开源研究项目 / Non-Profit Research Project
# Original Author: Qiye-Theideamaker (https://github.com/Qiye-Theideamaker/ViperV4Pro-OpenConfig)
# 【严禁商用 · 严禁转载 · 允许署名二次开发（二次产物亦不得商用）】详见 LICENSE。
# ============================================================================

param([switch]$PatchBuilderOnly)

$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$buildInfo = Join-Path $dir '..\BuildInfo.cs'
$build = Add-Type -Path $buildInfo -PassThru
$pbName = $build::BuilderName + $build::ExeSuffix
$pbOut = Join-Path $dir $pbName
$pbSrc = Join-Path $dir 'PatchBuilderV7.cs'
Write-Output "Building $pbName..."
& $csc /nologo /optimize+ /platform:x64 `
    /r:System.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    "/out:$pbOut" $buildInfo $pbSrc
if ($LASTEXITCODE -ne 0) { throw "$pbName build failed ($LASTEXITCODE)" }
Write-Output "Built $pbOut"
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
