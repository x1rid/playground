param($Phase, $Context, $Opts)

$Meta = @{ Name = 'reveal'; NeedsAdmin = $false; Restorable = $true; Description = 'fullscreen text splash' }

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $text = 'YOU HAVE BEEN RICKROLLED'
        if ($Opts.text) { $text = [string]$Opts.text }
        $sec = 5
        if ($Opts.seconds) { $sec = [int]$Opts.seconds }
        $quoted = '"' + ($text -replace '"', '') + '"'
        $p = Start-Process -FilePath (Join-Path $Context.Root 'Overlay.exe') `
            -ArgumentList @('-mode', 'reveal', '-text', $quoted, '-seconds', $sec) -PassThru
        $Context.State['reveal.pid'] = $p.Id
        Add-ManifestPid $Context $p.Id
        Add-ManifestImage $Context 'Overlay'
    }
    'Stop' {
        if ($Context.State['reveal.pid']) { Stop-ProcessSafe ([int]$Context.State['reveal.pid']) }
    }
}
