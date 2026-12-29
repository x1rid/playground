param($Phase, $Context, $Opts)

$Meta = @{ Name = 'keyremap'; NeedsAdmin = $false; Restorable = $true; Description = 'remap specific keys or mouse buttons for N seconds (e.g. W=S,S=W or LMB=RMB)' }

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $map = 'W=S,S=W,A=D,D=A'
        if ($Opts.map) { $map = [string]$Opts.map }
        $sec = 30
        if ($null -ne $Opts.seconds) { $sec = [int]$Opts.seconds }
        if ($sec -lt 0) { $sec = 0 }
        if ($sec -gt 300) { $sec = 300 }
        if ($map -match '(?i)(LMB|LEFTCLICK|RMB|RIGHTCLICK)') {
            $Context.Manifest.mouse_swap_back = $true
            Write-Manifest $Context
        }
        $p = Start-Process -FilePath (Join-Path $Context.Root 'KeyRemap.exe') `
            -ArgumentList @($map, $sec, 'system') -PassThru -WindowStyle Hidden
        $Context.State['keyremap.pid'] = $p.Id
        Add-ManifestPid $Context $p.Id
        Add-ManifestImage $Context 'KeyRemap'
    }
    'Stop' {
        if ($Context.State['keyremap.pid']) { Stop-ProcessSafe ([int]$Context.State['keyremap.pid']) }
        Get-Process -Name KeyRemap -ErrorAction SilentlyContinue | ForEach-Object { Stop-ProcessSafe $_.Id }
        & (Join-Path $Context.Root 'Restore.exe') -restore-remap
    }
}
