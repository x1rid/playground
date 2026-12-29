# CATALOG â€” installed modules and shows

## Modules

| Name | Admin | Restorable | Description |
|---|---|---|---|
| video | no | yes | fullscreen native playback (`Player.exe`): unbreakable loop, all-screen, High priority, self-healing (watcher relaunches it) |
| audio | no | yes | set system volume (restored on stop) |
| inputlock | yes (best) | yes | block keyboard and/or mouse for N seconds (`mode`: `both`, `keyboard`, `mouse`) |
| keyblock | no | yes | block listed keys for N seconds (`W`, `W,A,S,D`) |
| keyremap | no | yes | remap listed keys or mouse buttons for N seconds (`W=S,S=W`, `LMB=RMB`); keyboard hooks are best effort in games, left/right click swap also uses the Windows system setting |
| reveal | no | yes | fullscreen text splash |
| countdown | no | yes | corner "ends in Ns" timer |

## Shows

| Show | Duration | Modules |
|---|---|---|
| rickroll10 | 14s | video, audio, inputlock, reveal |
| rickroll10-noinput | 14s | video, audio, reveal |
| dametucosita20 | 20s | video, audio, inputlock |
| catlaugh5 | 5s | video, audio, inputlock |
| catfull7 | 7.5s | video, audio |
| wblock30 | 31s | keyblock (W), countdown |
| wblock120 | 121s | keyblock (W), countdown |
| wasd-flip30 | 31s | keyremap (W=S,S=W,A=D,D=A), countdown |
| empty | 2s | none (test) |

Add a module: drop `modules\<name>.ps1` following `AGENTS.md`.
Add a show: drop `shows\<name>.json`. Run with `PLAY.bat -Show <name>`.

## Tools

| Tool | Purpose |
|---|---|
| Portal.exe | input-control portal; `Portal.exe [port] [bind]` (manual, persistent). Blocks keys/mouse (including full keyboard or full mouse disable), volume/mute, monitor off/on, live PC telemetry (FPS/temps/CPU/GPU/RAM/Disk/Net + corner OSD), media upload/play, live process list + kill, PowerShell command runner and background program launcher. |
| logs\portal-token.txt | shared secret for LAN access. Requests from 127.0.0.1 need nothing; any other peer must send `?t=TOKEN` (the startup log prints the ready-made LAN URL), an `X-Portal-Token` header, or the `portal_t` cookie. Missing or wrong token = 401, logged as `DENIED`. If the file cannot be created, LAN access is refused (fail closed). |
| lib\portal-update.ps1 | swaps a freshly built `Portal.exe.new` into place: stops only the portal in this folder, replaces the binary, relaunches via `portal-launch.ps1`. Use it because the running portal holds `Portal.exe` open. |
| portal.html | editable portal page (served live; fallback is built into Portal.exe) |
| PORTAL-AUTOSTART.bat / lib\autostart.ps1 | one-time install of the pre-approved portal launcher: a highest-privileges at-logon scheduled task (`PlaygroundPortalLogon`) + firewall rule, so later portal starts need no UAC. `PORTAL-AUTOSTART.bat remove` deletes it. |
| lib\portal-launch.ps1 | what PORTAL.bat / the Input Portal shortcut call: runs the pre-approved task if installed, else elevates once with UAC |
| uploads\ | files uploaded from the portal; shown fullscreen (video/audio/image) |
| SETUP.bat | one-time setup on a new PC: build, folders, shortcuts, ACL |
| PLAY-HIDDEN.vbs / PORTAL-HIDDEN.vbs / STOP-HIDDEN.vbs / PORTAL-STOP-HIDDEN.vbs | silent self-elevating launchers used by the desktop shortcuts (no console) |
| lib\portal-start.ps1 / portal-stop.ps1 / stop-show.ps1 / setup.ps1 | the logic behind the hidden launchers and `SETUP.bat` |
| lib\acl.ps1 | `-Mode Lock` / `-Mode Unlock` folder permissions |
| KeyBlock.exe | block listed keys for N seconds (`KeyBlock.exe W,A,S,D 30`) |
| KeyRemap.exe | remap listed keys/mouse buttons for N seconds (`KeyRemap.exe W=S,S=W 30`) |
| InputLock.exe | block all keyboard and/or mouse for N seconds (`InputLock.exe 10 [both\|keyboard\|mouse]`) |
| Overlay.exe | reveal splash / corner countdown |
| Player.exe | native fullscreen player; `Player.exe "<file>" [loop] [kind] [fallbackUrl] [profileDir]` |
| lib\player-watch.ps1 | relaunches `Player.exe` if it is killed during a show (used by the `video` module) |
| Restore.exe | watchdog + `-now`, `-getvol`, `-setvol` |
| DuplexSpyCS.exe + config.ini | remote-admin C2 server (`duplexspy\c2\`); listens TCP 5001, default listener auto-starts; launched by `DUPLEX.bat` / `DUPLEX-HIDDEN.vbs` |
| winclient48.exe | .NET 4.8 payload baked for `192.168.10.172:5001` (`duplexspy\payload\`) |
| lib\duplex-build.ps1 | rebuilds server + payload, bakes C2 IP/port into the payload's Form1.cs, deploys to `duplexspy\c2` and `\payload` |
| keylogger.exe | stealth keystroke logger (`stealthkeylogger\payload\`): WH_KEYBOARD_LL hook, appends to `%TEMP%\xxxxxxxx.tmp`, flush on ENTER/right-click; `-tag <path>` sets the classic text sink; **`-live <path>`** adds a JSONL live stream (one record per keypress, flushed immediately) consumed by the portal's Tools tab |
| KEYLOG.bat / KEYLOG-STOP.bat | start/stop the keylogger (release build has no console window) |
| lib\skl-build.ps1 | rebuilds the keylogger (`-Mode Release\Debug`) with the bundled zig toolchain, deploys `payload\` |
