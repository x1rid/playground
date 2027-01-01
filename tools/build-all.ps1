$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path $csc)) { throw "csc not found: $csc" }

function Build($src, $outFile, [string[]]$refs, [string]$target) {
    $a = @('/nologo', "/target:$target", '/optimize+', "/out:$outFile")
    foreach ($r in $refs) { $a += "/r:$r" }
    foreach ($f in @($src)) { $a += (Join-Path $root $f) }
    & $csc $a
    if (-not (Test-Path $outFile)) { throw "compile failed: $src" }
    Write-Output ("built {0} ({1} bytes)" -f (Split-Path $outFile -Leaf), (Get-Item $outFile).Length)
}

$wf = "$fw\System.Windows.Forms.dll"
$wd = "$fw\System.Drawing.dll"
$sc = "$fw\System.Core.dll"
$sec = "$fw\System.Security.dll"
$mg = "$fw\System.Management.dll"
$psGac = Join-Path $env:SystemRoot 'Microsoft.NET\assembly\GAC_MSIL\System.Management.Automation'
$ps = Get-ChildItem -LiteralPath $psGac -Directory -ErrorAction Stop | Sort-Object Name -Descending | ForEach-Object {
    $candidate = Join-Path $_.FullName 'System.Management.Automation.dll'
    if (Test-Path -LiteralPath $candidate) { return $candidate }
} | Select-Object -First 1
if (-not $ps) { throw "Windows PowerShell automation assembly not found under: $psGac" }
$wpf = "$fw\WPF"

Build 'InputLock.cs' (Join-Path $root 'InputLock.exe') @($wf, $wd) 'winexe'
Build 'KeyBlock.cs'  (Join-Path $root 'KeyBlock.exe')  @($wf, $wd) 'winexe'
Build 'KeyRemap.cs'  (Join-Path $root 'KeyRemap.exe')  @($wf, $wd) 'winexe'
Build 'Overlay.cs'   (Join-Path $root 'Overlay.exe')   @($wf, $wd) 'winexe'
Build 'Player.cs'    (Join-Path $root 'Player.exe')    @("$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$fw\System.Xaml.dll") 'winexe'
Build @('Portal.cs', 'SessionManager.cs', 'PowerShellConsole.cs') (Join-Path $root 'Portal.exe.new') @($wf, $wd, $mg, $sc, $sec, $ps, "$wpf\UIAutomationClient.dll", "$wpf\UIAutomationTypes.dll", "$wpf\WindowsBase.dll") 'winexe'
Build 'Restore.cs'   (Join-Path $root 'Restore.exe')   @($mg, $wf, $sc) 'exe'
