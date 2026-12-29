param($Phase, $Context, $Opts)

$Meta = @{ Name = 'audio'; NeedsAdmin = $false; Restorable = $true; Description = 'set system volume (restored on stop)' }

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $exe = Join-Path $Context.Root 'Restore.exe'
        $prev = (& $exe -getvol | Out-String).Trim()
        if ($prev) {
            $Context.State['audio.prev'] = $prev
            $Context.Manifest.volume = $prev
            Write-Manifest $Context
        }
        $level = '1'
        if ($null -ne $Opts.level) { $level = [string]$Opts.level }
        & $exe -setvol $level | Out-Null
    }
    'Stop' {
        $exe = Join-Path $Context.Root 'Restore.exe'
        $prev = $Context.State['audio.prev']
        if ($prev) { & $exe -setvol ([string]$prev) | Out-Null }
    }
}
