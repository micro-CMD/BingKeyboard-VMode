# Bing V 模式扩展 - 安装脚本（按当前用户安装，无需管理员权限）
param(
    [switch]$NoStart,       # 只安装文件与注册表，不立即启动
    [switch]$NoAutoStart    # 不写入开机启动项
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcExe = Join-Path $root 'dist\VModeHost.exe'
if (-not (Test-Path -LiteralPath $srcExe)) {
    throw "找不到 $srcExe ，请先运行 build.ps1 编译。"
}

$installDir = Join-Path $env:LOCALAPPDATA 'BingKeyboardVMode'
$exe = Join-Path $installDir 'VModeHost.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$valueName = 'BingKeyboardVMode'

Write-Host '[1/5] 准备安装目录...' -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $installDir | Out-Null

Write-Host '[2/5] 停止正在运行的旧实例...' -ForegroundColor Cyan
Get-Process -Name 'VModeHost','VModeUi' -ErrorAction SilentlyContinue | ForEach-Object {
    try { $_.Kill(); $_.WaitForExit(3000) | Out-Null } catch { }
}
Start-Sleep -Milliseconds 400

Write-Host '[3/5] 复制程序文件...' -ForegroundColor Cyan
Copy-Item -LiteralPath $srcExe -Destination $exe -Force
# Flutter UI + runtime DLLs.
$distDir = Join-Path $root 'dist'
foreach ($n in @('VModeUi.exe', 'flutter_windows.dll', 'desktop_webview_window_plugin.dll', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll')) {
    $p = Join-Path $distDir $n
    if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $installDir $n) -Force }
}
$srcData = Join-Path $distDir 'data'
if (Test-Path -LiteralPath $srcData) {
    $dstData = Join-Path $installDir 'data'
    if (Test-Path -LiteralPath $dstData) { Remove-Item -LiteralPath $dstData -Recurse -Force }
    Copy-Item -LiteralPath $srcData -Destination $dstData -Recurse -Force
}
$ver = (Get-Item -LiteralPath $exe).VersionInfo
$size = (Get-Item -LiteralPath $exe).Length

Write-Host '[4/5] 写入开机启动项与开始菜单快捷方式...' -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey -Force | Out-Null }
$startupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Bing V 模式.lnk'
if ($NoAutoStart) {
    Remove-ItemProperty -Path $runKey -Name $valueName -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $startupShortcut -Force -ErrorAction SilentlyContinue
}
else {
    Set-ItemProperty -Path $runKey -Name $valueName -Value ('"' + $exe + '" --tray')
    try {
        $ws = New-Object -ComObject WScript.Shell
        $ss = $ws.CreateShortcut($startupShortcut)
        $ss.TargetPath = $exe
        $ss.Arguments = '--tray'
        $ss.WorkingDirectory = $installDir
        $ss.Description = 'Bing V 模式扩展（开机自启动）'
        $ss.WindowStyle = 7
        $ss.Save()
    }
    catch {
        Write-Host "  （启动文件夹快捷方式创建失败，可忽略：$($_.Exception.Message)）" -ForegroundColor Yellow
    }
}

$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Bing V 模式设置.lnk'
try {
    $ws = New-Object -ComObject WScript.Shell
    $sc = $ws.CreateShortcut($startMenu)
    $sc.TargetPath = $exe
    $sc.Arguments = '--settings'
    $sc.WorkingDirectory = $installDir
    $sc.Description = 'Bing Keyboard V 模式扩展设置'
    $sc.Save()
}
catch {
    Write-Host "  （快捷方式创建失败，可忽略：$($_.Exception.Message)）" -ForegroundColor Yellow
}

if ($NoStart) {
    Write-Host '[5/5] 已按 -NoStart 跳过启动。' -ForegroundColor Cyan
}
else {
    Write-Host '[5/5] 启动 Bing V 模式扩展...' -ForegroundColor Cyan
    Start-Process -FilePath $exe -ArgumentList '--tray' -WorkingDirectory $installDir
    Start-Sleep -Seconds 2
}

Write-Host ''
Write-Host '================ 安装结果 ================' -ForegroundColor Green
Write-Host "安装目录 : $installDir"
Write-Host "主程序   : $exe  ($size 字节)"
$runVal = $null
try { $runVal = (Get-ItemProperty -Path $runKey -Name $valueName -ErrorAction Stop).$valueName } catch { }
if ($runVal) { Write-Host "开机启动 : $runVal" } else { Write-Host '开机启动 : 未设置' }
if (Test-Path -LiteralPath $startupShortcut) { Write-Host "启动文件夹 : $startupShortcut" }
$proc = Get-Process -Name 'VModeHost' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($proc) { Write-Host "运行状态 : 正在运行 (PID $($proc.Id))" } else { Write-Host '运行状态 : 未运行' }
Write-Host ''
Write-Host '使用方法：' -ForegroundColor Cyan
Write-Host '  1. 切换到 Bing 输入法的“中文模式”（任务栏显示 “中 / 中文输入法”）。'
Write-Host '  2. 在任意可输入文本的地方按 v，弹出 V 面板；输入 12+3*4 后回车即可上屏。'
Write-Host '  3. 在 V 面板按 8 或打开开始菜单“Bing V 模式设置”可修改设置；设置窗口内可退出扩展。'
Write-Host '  数据/配置目录：' $installDir
