# Installs a public key into administrators_authorized_keys with a valid ACL.
# Must run elevated. Logs to C:\ADMIN\logs\ssh-fix.log
$ErrorActionPreference = 'Stop'
$log = 'C:\ADMIN\logs\ssh-fix.log'
New-Item -ItemType Directory -Force -Path 'C:\ADMIN\logs' | Out-Null
function Say($m) {
    $line = "[{0:u}] {1}" -f (Get-Date).ToUniversalTime(), $m
    $line | Tee-Object -FilePath $log -Append
}

try {
    $pub    = (Get-Content 'C:\ADMIN\ssh-fix\rid_248_ed25519.pub' -Raw).Trim()
    $target = "$env:ProgramData\ssh\administrators_authorized_keys"
    Say "target: $target"

    # --- read existing (strip BOM, normalise newlines) ---
    $existing = ''
    if (Test-Path $target) {
        $bytes = [IO.File]::ReadAllBytes($target)
        $text  = [Text.Encoding]::UTF8.GetString($bytes)
        $existing = $text.TrimStart([char]0xFEFF) -replace "`r`n", "`n"
        Copy-Item $target "$target.bak-$(Get-Date -Format yyyyMMdd-HHmmss)" -Force
        Say "existing file: $($existing.Length) chars, $((($existing -split "`n") | Where-Object { $_.Trim() }).Count) key line(s)"
    } else {
        Say "existing file: absent"
    }

    # --- drop any stale line from OUR key (matched by comment), keep others (e.g. the .157 key) ---
    $kept = @($existing -split "`n" | Where-Object { $_.Trim() -and ($_ -notmatch 'rid-from-192\.168\.10\.248') })
    $out = (($kept + $pub) -join "`n") + "`n"
    [IO.File]::WriteAllText($target, $out, (New-Object Text.UTF8Encoding($false)))
    Say "key installed; kept $($kept.Count) pre-existing line(s), file now holds $(($out -split "`n" | Where-Object { $_.Trim() }).Count) key line(s)"
    $kept | ForEach-Object { Say "kept: $($_.Substring(0,[Math]::Min(90,$_.Length)))" }

    # --- ACL: SYSTEM + Administrators only, no inheritance ---
    & icacls $target /inheritance:r /grant 'SYSTEM:(F)' /grant 'BUILTIN\Administrators:(F)' | Out-Null
    Say "acl: $((& icacls $target) -join ' | ')"

    # --- restart sshd so it re-reads config/keys ---
    Restart-Service sshd -Force
    Start-Sleep -Seconds 2
    $s = Get-Service sshd
    Say "sshd: $($s.Status)"
    Say 'RESULT=OK'
}
catch {
    Say "RESULT=FAIL $($_.Exception.Message)"
    exit 1
}
