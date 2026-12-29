# Playground engine.
#   Playground.ps1                      run default show from config.json
#   Playground.ps1 -Show rickroll10     run a named show
#   Playground.ps1 -Duration 20         override the show length (0 = until STOP)
#   Playground.ps1 -DryRun              print the resolved timeline, change nothing
#   Playground.ps1 -Unelevated          allow running without admin (reduced control)
#
# Everything it starts is tracked in logs\manifest.txt. Restore.exe restores the
# machine at the deadline, or immediately if this engine dies.

param(
    [string]$Show,
    [int]$Duration = -1,
    [switch]$DryRun,
    [switch]$Unelevated,
    [switch]$NoCountdown,
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
. (Join-Path $Root 'lib\common.ps1')

$config = Get-Content (Join-Path $Root 'config.json') -Raw | ConvertFrom-Json
if (-not $Show) { $Show = $config.default_show }
$showPath = Join-Path $Root "shows\$Show.json"
if (-not (Test-Path -LiteralPath $showPath)) { throw "show not found: $showPath" }
$showDef = Get-Content $showPath -Raw | ConvertFrom-Json

# --- module discovery -----------------------------------------------------
$modules = @{}
$moduleDocs = @()
foreach ($f in Get-ChildItem (Join-Path $Root 'modules') -Filter '*.ps1' | Sort-Object Name) {
    try {
        $meta = & $f.FullName -Phase Meta
        if ($meta -and $meta.Name) {
            $modules[$meta.Name] = @{ Meta = $meta; Path = $f.FullName }
            $moduleDocs += [pscustomobject]@{ Name = $meta.Name; Admin = $meta.NeedsAdmin; Restorable = $meta.Restorable; Description = $meta.Description }
        }
    } catch { Write-Warning "module $($f.Name) failed to load: $($_.Exception.Message)" }
}

# --- duration -------------------------------------------------------------
$d = if ($Duration -ge 0) { [double]$Duration } else { [double]$showDef.duration }
if ($d -gt 0 -and $config.max_duration -gt 0 -and $d -gt $config.max_duration) {
    Write-Warning "duration $d clamped to max_duration $($config.max_duration)"
    $d = [double]$config.max_duration
}
$limit = if ($d -gt 0) { $d } else { 3600 }
$countdown = ($d -gt 0) -and $config.countdown -and (-not $NoCountdown)

# --- dry run --------------------------------------------------------------
if ($DryRun) {
    Write-Host "show      : $($showDef.name)  (file: $showPath)"
    Write-Host "duration  : $(if ($d -gt 0) { "$d s" } else { 'until STOP (cap 3600 s)' })"
    Write-Host "elevated  : $((New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))"
    Write-Host ''
    Write-Host 'modules:'
    $moduleDocs | Format-Table -AutoSize | Out-String | Write-Host
    Write-Host 'timeline:'
    foreach ($e in ($showDef.timeline | Sort-Object at)) {
        $ok = $modules.ContainsKey($e.module)
        Write-Host ("  {0,6:N2}s  {1,-12} {2}  {3}" -f [double]$e.at, $e.module, $(if ($ok) { 'ok' } else { 'MISSING' }), ($e.args | ConvertTo-Json -Compress -Depth 4))
    }
    return
}

# --- sanity ---------------------------------------------------------------
foreach ($e in $showDef.timeline) {
    if (-not $modules.ContainsKey($e.module)) { throw "show '$Show' uses unknown module '$($e.module)'" }
}

$isAdmin = (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin -and -not $Unelevated) {
    Write-Warning 'not elevated: input lock falls back to hooks and cannot stop elevated windows. Run through PLAY.bat for full control.'
}

[void][Playground.Win]::SetThreadExecutionState([uint32]2147483651)

# --- session state --------------------------------------------------------
$stamp = (Get-Date).ToString('yyyyMMdd-HHmmss')
$tempDir = Join-Path $env:TEMP "Playground-$stamp"
New-Item -ItemType Directory -Force $tempDir | Out-Null
$logs = Join-Path $Root 'logs'
New-Item -ItemType Directory -Force $logs | Out-Null
$logPath = Join-Path $logs "show-$stamp.log"
$manifestPath = Join-Path $logs 'manifest.txt'
$stopFile = Join-Path $env:TEMP 'playground.stop'
Remove-Item $stopFile -Force -ErrorAction SilentlyContinue

function Log($msg) {
    $line = '{0} {1}' -f (Get-Date).ToString('HH:mm:ss.fff'), $msg
    Add-Content -Path $logPath -Value $line
    Write-Host $line
}

$manifest = [pscustomobject]@{
    deadline     = (Get-Date).AddSeconds($limit).ToString('o')
    engine_pid   = $PID
    done         = 0
    volume       = $null
    swap_back    = $false
    mouse_swap_back = $false
    taskbar_show = $false
    kill_pids     = New-Object 'System.Collections.Generic.List[int]'
    kill_cmdlines = New-Object 'System.Collections.Generic.List[string]'
    kill_images   = New-Object 'System.Collections.Generic.List[string]'
}

$Context = @{
    Root         = $Root
    TempDir      = $tempDir
    ManifestPath = $manifestPath
    State        = @{}
    Manifest     = $manifest
    Log          = $Log
    Title        = 'NEVER GONNA GIVE YOU UP'
    Admin        = $isAdmin
}
Write-Manifest $Context

$restoreProc = $null
if (-not $NoRestore) {
    $restoreProc = Start-Process -FilePath (Join-Path $Root 'Restore.exe') -ArgumentList "`"$manifestPath`"" -PassThru -WindowStyle Hidden
    Log "watchdog started (pid $($restoreProc.Id)), deadline $($manifest.deadline)"
}

$countdownProc = $null
if ($countdown) {
    $countdownProc = Start-Process -FilePath (Join-Path $Root 'Overlay.exe') `
        -ArgumentList @('-mode', 'countdown', '-seconds', ([int][math]::Ceiling($limit))) -PassThru
    Add-ManifestPid $Context $countdownProc.Id
}

# --- run ------------------------------------------------------------------
$entries = @($showDef.timeline | Sort-Object { [double]$_.at })
$active = New-Object 'System.Collections.Generic.List[object]'
$start = Get-Date
$i = 0

Log "show '$($showDef.name)' started, limit ${limit}s"

try {
    while ($true) {
        $elapsed = ((Get-Date) - $start).TotalSeconds
        if ($elapsed -ge $limit) { break }
        if (Test-Path -LiteralPath $stopFile) { Log 'stop file seen'; break }

        while ($i -lt $entries.Count -and [double]$entries[$i].at -le $elapsed) {
            $e = $entries[$i]
            $mod = $modules[$e.module]
            try {
                Log "start module $($e.module)"
                & $mod.Path -Phase Start -Context $Context -Opts $e.args
                $active.Add($e)
            } catch {
                Log "module $($e.module) failed: $($_.Exception.Message)"
            }
            $i++
        }

        if ($active | Where-Object { $_.module -eq 'video' }) {
            Set-TopMostByTitle $Context.Title
        }
        Start-Sleep -Milliseconds 100
    }
}
finally {
    Log 'stopping modules'
    for ($k = $active.Count - 1; $k -ge 0; $k--) {
        $e = $active[$k]
        try { & $modules[$e.module].Path -Phase Stop -Context $Context -Opts $e.args }
        catch { Log "stop $($e.module) failed: $($_.Exception.Message)" }
    }
    if ($countdownProc) { Stop-ProcessSafe $countdownProc.Id }
    if ($restoreProc) {
        $manifest.done = 1
        Write-Manifest $Context
        try { if (-not $restoreProc.WaitForExit(3000)) { Stop-ProcessSafe $restoreProc.Id } } catch { }
    }
    [void][Playground.Win]::SetThreadExecutionState([uint32]2147483648)
    Remove-Item $stopFile -Force -ErrorAction SilentlyContinue
    Log 'done'
}
