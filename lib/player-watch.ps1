param(
    [Parameter(Mandatory = $true)][string]$File,
    [string]$Loop = '1',
    [string]$Kind = 'video',
    [string]$Player = '',
    [int]$EnginePid = 0
)

# Keeps a native Player.exe alive for the current show. Player.exe already
# refuses Alt+F4 and loops internally; this covers hard kills (task manager,
# crash, display reset). The engine's Stop phase kills this watcher, and the
# manifest lets Restore.exe kill it if the engine dies.
$ErrorActionPreference = 'SilentlyContinue'
if (-not $Player) { $Player = Join-Path (Split-Path -Parent $PSScriptRoot) 'Player.exe' }

while ($true) {
    if ($EnginePid -gt 0) {
        if (-not (Get-Process -Id $EnginePid -ErrorAction SilentlyContinue)) { break }
    }
    $alive = Get-CimInstance Win32_Process -Filter "Name='Player.exe'" |
        Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($File, [StringComparison]::OrdinalIgnoreCase) -ge 0 } |
        Select-Object -First 1
    if (-not $alive) {
        Start-Process -FilePath $Player -ArgumentList @("`"$File`"", $Loop, $Kind) -WindowStyle Hidden
    }
    Start-Sleep -Seconds 2
}
