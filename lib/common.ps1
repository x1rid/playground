# Shared helpers for Playground. Dot-sourced by the engine; visible to modules.

function Write-Manifest {
    param($Context)
    $m = $Context.Manifest
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add("deadline=$($m.deadline)")
    $lines.Add("engine_pid=$($m.engine_pid)")
    $lines.Add("done=$($m.done)")
    if ($m.volume) { $lines.Add("volume=$($m.volume)") }
    if ($m.swap_back) { $lines.Add("swap_back=1") }
    if ($m.mouse_swap_back) { $lines.Add("mouse_swap_back=1") }
    if ($m.taskbar_show) { $lines.Add("taskbar_show=1") }
    foreach ($p in $m.kill_pids) { $lines.Add("kill_pid=$p") }
    foreach ($c in $m.kill_cmdlines) { $lines.Add("kill_cmdline=$c") }
    foreach ($i in $m.kill_images) { $lines.Add("kill_image=$i") }
    $tmp = $Context.ManifestPath + '.tmp'
    [IO.File]::WriteAllLines($tmp, $lines)
    Remove-Item -LiteralPath $Context.ManifestPath -Force -ErrorAction SilentlyContinue
    Move-Item -LiteralPath $tmp -Destination $Context.ManifestPath -Force
}

function Add-ManifestPid {
    param($Context, [int]$ProcessId)
    $Context.Manifest.kill_pids.Add($ProcessId)
    Write-Manifest $Context
}

function Add-ManifestCmdline {
    param($Context, [string]$Token)
    $Context.Manifest.kill_cmdlines.Add($Token)
    Write-Manifest $Context
}

function Add-ManifestImage {
    param($Context, [string]$Name)
    $Context.Manifest.kill_images.Add($Name)
    Write-Manifest $Context
}

function Get-Browser {
    foreach ($p in @(
        'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
        'C:\Program Files\Microsoft\Edge\Application\msedge.exe',
        'C:\Program Files\Google\Chrome\Application\chrome.exe',
        'C:\Program Files (x86)\Google\Chrome\Application\chrome.exe')) {
        if (Test-Path -LiteralPath $p) { return $p }
    }
    throw 'no Edge or Chrome found'
}

function New-PlayerHtml {
    param([string]$VideoFile, [string]$OutDir, [string]$Title = 'NEVER GONNA GIVE YOU UP')
    $uri = ([uri]$VideoFile).AbsoluteUri
    $html = @"
<!doctype html><html><head><meta charset="utf-8"><title>$Title</title>
<style>html,body{margin:0;height:100%;background:#000;overflow:hidden;cursor:none}
video{position:fixed;inset:0;width:100vw;height:100vh;object-fit:contain}</style></head>
<body><video id="v" src="$uri" autoplay loop playsinline preload="auto"></video>
<script>
var v=document.getElementById('v');
function k(){var p=v.play();if(p&&p.catch)p.catch(function(){})}k();
setInterval(function(){if(v.paused)k()},500);
document.addEventListener('keydown',function(e){e.preventDefault();e.stopPropagation()},true);
document.addEventListener('keyup',function(e){e.preventDefault();e.stopPropagation()},true);
document.addEventListener('contextmenu',function(e){e.preventDefault()},true);
v.addEventListener('timeupdate',function(){var lim=parseFloat(location.hash.slice(1))||0;if(lim>0&&v.currentTime>=lim)v.pause()});
</script></body></html>
"@
    $path = Join-Path $OutDir 'player.html'
    [IO.File]::WriteAllText($path, $html)
    return $path
}

function Stop-ProcessSafe {
    param([int]$ProcessId)
    try {
        $p = Get-Process -Id $ProcessId -ErrorAction Stop
        & taskkill.exe /PID $ProcessId /T /F 2>&1 | Out-Null
    } catch { }
}

Add-Type -Namespace Playground -Name Win -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter, int x, int y, int cx, int cy, uint flags);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
[DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
'@

function Set-TopMostByTitle {
    param([string]$TitleLike)
    foreach ($proc in Get-Process -Name msedge, chrome -ErrorAction SilentlyContinue) {
        if ($proc.MainWindowHandle -eq [IntPtr]::Zero) { continue }
        try {
            if ($proc.MainWindowTitle -like "*$TitleLike*") {
                [void][Playground.Win]::ShowWindow($proc.MainWindowHandle, 3)
                [void][Playground.Win]::SetForegroundWindow($proc.MainWindowHandle)
                [void][Playground.Win]::SetWindowPos($proc.MainWindowHandle, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002 -bor 0x0040)
            }
        } catch { }
    }
}
