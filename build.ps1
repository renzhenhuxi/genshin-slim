# 一键构建：编译主程序 -> 编译单文件安装包 -> 产物在 dist\
# 用法：powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "找不到 csc.exe（需要 .NET Framework 4.x）" }

$appOut = Join-Path $root "dist\原神瘦身_v2.1.exe"
$setupOut = Join-Path $root "dist\原神瘦身_Setup_v2.1.exe"
New-Item -ItemType Directory -Force (Join-Path $root "dist") | Out-Null

Write-Host "[1/2] 编译 原神瘦身_v2.1.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /utf8output /codepage:65001 `
  "/win32icon:$root\installer\app.ico" "/out:$appOut" `
  /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
  "$root\src\GenshinSlim.cs"
if ($LASTEXITCODE -ne 0) { throw "编译主程序失败" }

Write-Host "[2/2] 编译 原神瘦身_Setup_v2.1.exe"
& $csc /nologo /target:winexe /codepage:65001 /utf8output `
  "/win32icon:$root\installer\setup.ico" "/out:$setupOut" `
  /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
  "/resource:$appOut,APPBIN" `
  "/resource:$root\docs\使用说明.txt,README" `
  "$root\src\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw "编译安装包失败" }

$hash = (Get-FileHash $setupOut -Algorithm SHA256).Hash
Write-Host "完成，产物在 dist\"
Write-Host "Setup SHA256: $hash"