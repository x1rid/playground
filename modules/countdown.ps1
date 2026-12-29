param($Phase, $Context, $Opts)

$Meta = @{ Name = 'countdown'; NeedsAdmin = $false; Restorable = $true; Description = 'corner countdown timer' }

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $sec = 10
        if ($Opts.seconds) { $sec = [int]$Opts.seconds }
        $p = Start-Process -FilePath (Join-Path $Context.Root 'Overlay.exe') `
            -ArgumentList @('-mode', 'countdown', '-seconds', $sec) -PassThru
        $Context.State['countdown.pid'] = $p.Id
        Add-ManifestPid $Context $p.Id
    }
    'Stop' {
        if ($Context.State['countdown.pid']) { Stop-ProcessSafe ([int]$Context.State['countdown.pid']) }
    }
}
