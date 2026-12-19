# Bing V 模式扩展 - 卸载脚本
param(
    [switch]$KeepData   # 保留配置 config.json / 剪贴板历史 / 日志
)
$ErrorActionPreference = 'Continue'

$installDir = Join-Path $env:LOCALAPPDATA 'BingKeyboardVMode'
$exe = Join-Path $installDir 'VModeHost.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$valueName = 'BingKeyboardVMode'

Write-Host '[1/4] 停止进程...' -ForegroundColor Cyan
Get-Process -Name 'VModeHost' -ErrorAction SilentlyContinue | ForEach-Object {
    try { $_.Kill(); $_.WaitForExit(3000) | Out-Null } catch { }
}
Start-Sleep -Milliseconds 400

Write-Host '[2/4] 删除开机启动项...' -ForegroundColor Cyan
Remove-ItemProperty -Path $runKey -Name $valueName -ErrorAction SilentlyContinue
$startupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Bing V 模式.lnk'
Remove-Item -LiteralPath $startupShortcut -Force -ErrorAction SilentlyContinue

Write-Host '[3/4] 删除开始菜单快捷方式...' -ForegroundColor Cyan
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Bing V 模式设置.lnk'
Remove-Item -LiteralPath $startMenu -Force -ErrorAction SilentlyContinue

Write-Host '[4/4] 清理文件...' -ForegroundColor Cyan
if ($KeepData) {
    Remove-Item -LiteralPath $exe -Force -ErrorAction SilentlyContinue
    Write-Host '  已删除主程序，保留配置与数据。'
}
else {
    Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host '  已删除安装目录与全部数据。'
}

Write-Host ''
Write-Host '卸载完成。Bing 输入法本体未做任何修改。' -ForegroundColor Green
