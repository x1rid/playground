param($Phase, $Context, $Opts)

$Meta = @{ Name = 'video'; NeedsAdmin = $false; Restorable = $true; Description = 'fullscreen kiosk video (native player, loops, self-healing)' }

function ExtKind([string]$path) {
    switch ([IO.Path]::GetExtension($path).ToLowerInvariant()) {
        '.png'  { 'image' } '.jpg' { 'image' } '.jpeg' { 'image' }
        '.gif'  { 'image' } '.bmp' { 'image' } '.webp' { 'image' } '.avif' { 'image' }
        '.mp3'  { 'audio' } '.wav' { 'audio' } '.m4a' { 'audio' } '.aac' { 'audio' }
        '.flac' { 'audio' } '.ogg' { 'audio' } '.oga' { 'audio' } '.opus' { 'audio' }
        default { 'video' }
    }
}

switch ($Phase) {
    'Meta' { return $Meta }
    'Start' {
        $file = [string]$Opts.file
        if (-not [IO.Path]::IsPathRooted($file)) { $file = Join-Path $Context.Root $file }
        if (-not (Test-Path -LiteralPath $file)) {
            # Shows often reference a clip that was uploaded through the portal
            # (uploads\) instead of being copied into media\.
            $alt = Join-Path (Join-Path $Context.Root 'uploads') (Split-Path $file -Leaf)
            if (Test-Path -LiteralPath $alt) { $file = $alt }
        }
        if (-not (Test-Path -LiteralPath $file)) { throw "video: file not found: $file" }

        $title = if ($Opts.title) { [string]$Opts.title } else { 'NEVER GONNA GIVE YOU UP' }
        $loopArg = if ($Opts.loop -eq $false) { '0' } else { '1' }
        $kind = ExtKind $file
        $player = Join-Path $Context.Root 'Player.exe'

        if (Test-Path -LiteralPath $player) {
            $p = Start-Process -FilePath $player -ArgumentList @("`"$file`"", $loopArg, $kind) -PassThru
            $Context.State['video.pid'] = $p.Id
            $Context.State['video.title'] = $title
            Add-ManifestPid $Context $p.Id
            Add-ManifestImage $Context 'Player'

            $watch = Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -PassThru -ArgumentList @(
                '-NoProfile', '-ExecutionPolicy', 'Bypass',
                '-File', ('"{0}"' -f (Join-Path $Context.Root 'lib\player-watch.ps1')),
                '-File', ('"{0}"' -f $file),
                '-Loop', $loopArg,
                '-Kind', $kind,
                '-Player', ('"{0}"' -f $player),
                '-EnginePid', $PID
            )
            $Context.State['video.watch'] = $watch.Id
            Add-ManifestPid $Context $watch.Id
            if ($Context.Log) { $Context.Log("video: native player pid $($p.Id), watcher pid $($watch.Id), kind=$kind loop=$loopArg") }
            return
        }

        # Fallback: kiosk browser page (used only if Player.exe is missing).
        $html = New-PlayerHtml -VideoFile $file -OutDir $Context.TempDir -Title $title
        $profileDir = Join-Path $Context.TempDir 'profile'
        $browser = Get-Browser
        $bargs = @(
            '--kiosk', ([uri]$html).AbsoluteUri,
            '--autoplay-policy=no-user-gesture-required',
            "--user-data-dir=$profileDir",
            '--no-first-run', '--no-default-browser-check', '--start-fullscreen',
            '--disable-pinch', '--overscroll-history-navigation=0',
            '--disable-session-crashed-bubble'
        )
        $p = Start-Process -FilePath $browser -ArgumentList $bargs -PassThru
        $Context.State['video.pid'] = $p.Id
        $Context.State['video.title'] = $title
        Add-ManifestPid $Context $p.Id
        Add-ManifestCmdline $Context $profileDir
        $until = (Get-Date).AddSeconds(8)
        while ((Get-Date) -lt $until) {
            if (Get-Process -Name msedge, chrome -ErrorAction SilentlyContinue |
                Where-Object { $_.MainWindowTitle -like "*$title*" }) { break }
            Start-Sleep -Milliseconds 100
        }
    }
    'Stop' {
        $watch = $Context.State['video.watch']
        if ($watch) { Stop-ProcessSafe ([int]$watch) }
        $pid0 = $Context.State['video.pid']
        if ($pid0) { Stop-ProcessSafe ([int]$pid0) }
        $prof = Join-Path $Context.TempDir 'profile'
        Get-CimInstance Win32_Process -Filter "Name='msedge.exe' OR Name='chrome.exe'" -ErrorAction SilentlyContinue |
            Where-Object { $_.CommandLine -like "*$prof*" } |
            ForEach-Object { Stop-ProcessSafe $_.ProcessId }
    }
}
