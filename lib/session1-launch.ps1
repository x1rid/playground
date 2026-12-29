param(
    [Parameter(Mandatory = $true)][string]$Script,
    [string]$Arguments = ''
)

# Runs inside the session-1 scheduled task. Starts the target detached and exits
# immediately, so deleting the task does not kill the target.
$cmd = '-NoProfile -ExecutionPolicy Bypass -File "' + $Script + '" ' + $Arguments
Start-Process -FilePath 'powershell.exe' -ArgumentList $cmd -WindowStyle Hidden
