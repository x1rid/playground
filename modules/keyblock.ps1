param($Phase, $Context, $Opts)

$Meta = @{ Name = 'keyblock'; NeedsAdmin = $false; Restorable = $true; Description = 'block specific keys for N seconds (e.g. W)' }

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $keys = 'W'
        if ($Opts.keys) { $keys = [string]$Opts.keys }
        $sec = 30
        if ($Opts.seconds) { $sec = [int]$Opts.seconds }
        if ($sec -lt 1) { $sec = 1 }
        if ($sec -gt 300) { $sec = 300 }
        $p = Start-Process -FilePath (Join-Path $Context.Root 'KeyBlock.exe') `
            -ArgumentList @($keys, $sec) -PassThru -WindowStyle Hidden
        $Context.State['keyblock.pid'] = $p.Id
        Add-ManifestPid $Context $p.Id
        Add-ManifestImage $Context 'KeyBlock'
    }
    'Stop' {
        if ($Context.State['keyblock.pid']) { Stop-ProcessSafe ([int]$Context.State['keyblock.pid']) }
        Get-Process -Name KeyBlock -ErrorAction SilentlyContinue | ForEach-Object { Stop-ProcessSafe $_.Id }
    }
}
