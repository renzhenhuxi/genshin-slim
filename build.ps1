# 一键构建：编译源码 -> 生成校验值 -> 打包安装程序
# 用法：powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "找不到 csc.exe（需要 .NET Framework 4.x）" }

Write-Host "[1/3] 编译 原神瘦身.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /utf8output `
  "/win32icon:$root\installer\app.ico" "/out:$root\原神瘦身.exe" `
  /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
  "$root\src\GenshinSlim.cs"
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

Write-Host "[2/3] 生成校验值"
$hash = (Get-FileHash "$root\原神瘦身.exe" -Algorithm SHA256).Hash
$kv = "原神瘦身.exe`r`nSHA256: $hash`r`n大小: $([math]::Round((Get-Item "$root\原神瘦身.exe").Length/1KB,1)) KB`r`n"
[System.IO.File]::WriteAllText("$root\installer\校验值.txt", $kv, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item "$root\原神瘦身.exe","$root\docs\使用说明.txt" -Destination "$root\installer" -Force

Write-Host "[3/3] 编译安装包"
# Inno Setup 可能不在默认位置：先按目录猜，再查卸载注册表
$cands = @()
foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, "$env:LOCALAPPDATA\Programs")) {
  if ($base) {
    $cands += Get-ChildItem "$base\Inno Setup*" -Directory -EA SilentlyContinue |
      ForEach-Object { Join-Path $_.FullName "ISCC.exe" }
  }
}
$keys = @(
  "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*",
  "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*",
  "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*"
)
$reg = Get-ItemProperty $keys -EA SilentlyContinue | Where-Object { $_.DisplayName -like "Inno Setup*" }
foreach ($r in $reg) { if ($r.InstallLocation) { $cands += Join-Path $r.InstallLocation "ISCC.exe" } }
$hit = @($cands | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique)
$iscc = $hit | Select-Object -First 1
if (-not $iscc) { Write-Host "未找到 Inno Setup，跳过安装包（只生成了 exe）"; exit 0 }
Write-Host "使用编译器: $iscc"
& $iscc "$root\installer\setup.iss"
Write-Host "完成，产物在 dist\"
