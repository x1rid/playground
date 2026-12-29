param(
    [switch]$SkipBuild,
    [switch]$NoShortcuts,
    [switch]$NoLock,
    [switch]$NoStartup,
    [switch]$RemoveStartup
)

# One-shot setup for a fresh machine. Run by SETUP.bat (elevated).
#   * checks the folder is complete and creates missing folders
#   * compiles the native helpers from the .cs sources (no SDK needed)
#   * creates desktop shortcuts (silent launchers)
#   * registers an At-Logon (Any User) scheduled task for Portal.exe
#   * locks the folder ACL
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$autostart = Join-Path $PSScriptRoot 'autostart.ps1'

# Take all the permissions this install needs up front: if setup was launched
# without elevation (directly, not through SETUP.bat), re-run it elevated. One
# UAC prompt, then everything below runs with full rights.
$isAdmin = (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Output 'setup: requesting administrator rights (one UAC prompt)...'
    $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"'
    if ($SkipBuild) { $argLine += ' -SkipBuild' }
    if ($NoShortcuts) { $argLine += ' -NoShortcuts' }
    if ($NoLock) { $argLine += ' -NoLock' }
    if ($NoStartup) { $argLine += ' -NoStartup' }
    if ($RemoveStartup) { $argLine += ' -RemoveStartup' }
    Start-Process -FilePath $ps -ArgumentList $argLine -Verb RunAs -Wait | Out-Null
    return
}

if ($RemoveStartup) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $autostart -Mode Remove
    Write-Output 'removed pre-approved portal task (PlaygroundPortalLogon)'
    return
}

Write-Output "Playground setup in $root"

$dirs = @('logs', 'uploads', 'media', 'tools', 'modules', 'shows', 'lib')
foreach ($d in $dirs) {
    $p = Join-Path $root $d
    if (-not (Test-Path -LiteralPath $p)) { New-Item -ItemType Directory -Path $p | Out-Null; Write-Output "created $d\" }
}

$missing = @()
foreach ($f in @('Playground.ps1', 'config.json', 'portal.html')) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $f))) { $missing += $f }
}
if ($missing.Count -gt 0) { Write-Output ('note: missing ' + ($missing -join ', ') + ' (copy the whole folder)') }

if (-not $SkipBuild) {
    $build = Join-Path $root 'tools\build-all.ps1'
    if (Test-Path -LiteralPath $build) {
        Write-Output 'building native helpers...'
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $build
    } else {
        Write-Output 'tools\build-all.ps1 missing; skipping build'
    }
}

foreach ($exe in @('Portal.exe', 'Restore.exe', 'InputLock.exe', 'KeyBlock.exe', 'Overlay.exe')) {
    $p = Join-Path $root $exe
    if (Test-Path -LiteralPath $p) { Write-Output ("ok   {0} ({1:n0} bytes)" -f $exe, (Get-Item $p).Length) }
    else { Write-Output ("MISS {0} - build failed" -f $exe) }
}

$browser = @(
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    "${env:ProgramFiles(x86)}\Google\Chrome\Application\chrome.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($browser) { Write-Output "ok   player browser: $browser" }
else { Write-Output 'warn no Edge/Chrome found - media playback needs one of them' }

if (-not $NoShortcuts) {
    $ws = New-Object -ComObject WScript.Shell
    $desktop = [Environment]::GetFolderPath('Desktop')
    function Make-Link([string]$name, [string]$vbs, [string]$desc) {
        $target = Join-Path $root $vbs
        if (-not (Test-Path -LiteralPath $target)) { Write-Output "skip shortcut $name ($vbs missing)"; return }
        $lnk = Join-Path $desktop $name
        $s = $ws.CreateShortcut($lnk)
        $s.TargetPath = 'wscript.exe'
        $s.Arguments = '"' + $target + '"'
        $s.WorkingDirectory = $root
        $s.Description = $desc
        $s.Save()
        Write-Output "ok   shortcut: $name"
    }
    Make-Link 'Playground.lnk' 'PLAY-HIDDEN.vbs' 'Run the default Playground show (no console)'
    Make-Link 'Input Portal.lnk' 'PORTAL-HIDDEN.vbs' 'Input portal: block keys/mouse, media, volume, screen (no console)'
    Make-Link 'Stop Playground.lnk' 'STOP-HIDDEN.vbs' 'Stop the show and restore now'
    Make-Link 'Stop Portal.lnk' 'PORTAL-STOP-HIDDEN.vbs' 'Stop the input portal and remove its firewall rule'
}

if (-not $NoStartup) {
    # Installs the pre-approved (no-UAC) portal launcher: an at-logon scheduled
    # task with highest privileges, plus the firewall rule for LAN access.
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $autostart -Mode Install -NoStart
    if ($LASTEXITCODE -ne 0) { Write-Output 'warn failed to install the pre-approved portal task' }
    else { Write-Output 'ok   startup task: PlaygroundPortalLogon (any user, at logon, highest privileges)' }
}

if (-not $NoLock) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'acl.ps1') -Mode Lock
}

Write-Output ''
Write-Output 'done. Open the portal with the "Input Portal" desktop shortcut.'
if (-not $NoLock) { Write-Output 'note: C:\ADMIN is locked; edit files through an elevated editor (or lib\acl.ps1 -Mode Unlock).' }
