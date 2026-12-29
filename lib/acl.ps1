param(
    [ValidateSet('Lock', 'Unlock')]
    [string]$Mode = 'Lock'
)

# ACL for the install folder.
#   Lock  : Administrators + SYSTEM full, Users read/execute, logs writable by Users.
#   Unlock: also give the current user full control (for editing/building).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$logs = Join-Path $root 'logs'

$system = '*S-1-5-18'
$admins = '*S-1-5-32-544'
$users = '*S-1-5-32-545'
$me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value

& icacls.exe $root /inheritance:r 2>&1 | Out-Null

if ($Mode -eq 'Unlock') {
    & icacls.exe $root /grant:r "$system`:(OI)(CI)F" 2>&1 | Out-Null
    & icacls.exe $root /grant:r "$admins`:(OI)(CI)F" 2>&1 | Out-Null
    & icacls.exe $root /grant:r "$users`:(OI)(CI)RX" 2>&1 | Out-Null
    & icacls.exe $root /grant:r "$me`:(OI)(CI)F" 2>&1 | Out-Null
    if (Test-Path -LiteralPath $logs) { & icacls.exe $logs /grant:r "$users`:(OI)(CI)M" 2>&1 | Out-Null }
    Write-Output "ACL unlocked for $me (development mode)"
} else {
    & icacls.exe $root /grant:r "$system`:(OI)(CI)F" 2>&1 | Out-Null
    & icacls.exe $root /grant:r "$admins`:(OI)(CI)F" 2>&1 | Out-Null
    & icacls.exe $root /grant:r "$users`:(OI)(CI)RX" 2>&1 | Out-Null
    if (Test-Path -LiteralPath $logs) { & icacls.exe $logs /grant:r "$users`:(OI)(CI)M" 2>&1 | Out-Null }
    Write-Output 'ACL locked (Administrators+SYSTEM full, Users read/execute, logs writable)'
}
