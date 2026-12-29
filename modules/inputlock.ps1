param($Phase, $Context, $Opts)

$Meta = @{ Name = 'inputlock'; NeedsAdmin = $true; Restorable = $true; Description = 'block keyboard and/or mouse for N seconds (mode: both|keyboard|mouse)' }

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $sec = 10
        if ($Opts.seconds) { $sec = [int]$Opts.seconds }
        if ($sec -lt 1) { $sec = 1 }
        if ($sec -gt 30) { $sec = 30 }
        $mode = 'both'
        if ($Opts.mode -and ($Opts.mode -in @('both', 'keyboard', 'mouse'))) { $mode = [string]$Opts.mode }
        $p = Start-Process -FilePath (Join-Path $Context.Root 'InputLock.exe') -ArgumentList @($sec, $mode) -PassThru -WindowStyle Hidden
        $Context.State['inputlock.pid'] = $p.Id
        Add-ManifestPid $Context $p.Id
        Add-ManifestImage $Context 'InputLock'
    }
    'Stop' {
        if ($Context.State['inputlock.pid']) { Stop-ProcessSafe ([int]$Context.State['inputlock.pid']) }
        Get-Process -Name InputLock -ErrorAction SilentlyContinue | ForEach-Object { Stop-ProcessSafe $_.Id }
    }
}
