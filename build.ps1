$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wv = Join-Path $root 'lib\webview2'
$refs = @(
  'System.Windows.Forms.dll',
  'System.Drawing.dll',
  'System.Web.Extensions.dll',
  (Join-Path $fx 'WPF\UIAutomationClient.dll'),
  (Join-Path $fx 'WPF\UIAutomationTypes.dll'),
  (Join-Path $fx 'WPF\WindowsBase.dll'),
  (Join-Path $wv 'Microsoft.Web.WebView2.Core.dll'),
  (Join-Path $wv 'Microsoft.Web.WebView2.WinForms.dll')
)
$cargs = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', "/out:$out\VModeHost.exe")
foreach ($r in $refs) { $cargs += "/r:$r" }
foreach ($f in (Get-ChildItem $src -Filter *.cs | Sort-Object Name)) { $cargs += $f.FullName }
& $csc @cargs
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
# WebView2 managed assemblies + native loader must sit next to VModeHost.exe.
foreach ($n in @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll')) {
  Copy-Item -LiteralPath (Join-Path $wv $n) -Destination (Join-Path $out $n) -Force
}
Write-Host "Built $out\VModeHost.exe"
