<div align="center">

# Playground

**A local desktop control room and reversible show engine for Windows.**

[![Platform: Windows](https://img.shields.io/badge/platform-Windows-0078D4?logo=windows&logoColor=white)](#requirements)
[![PowerShell: 5.1](https://img.shields.io/badge/PowerShell-5.1-5391FE?logo=powershell&logoColor=white)](#requirements)
[![Runs locally](https://img.shields.io/badge/runtime-local-2ea44f)](#safety-model)

</div>

Playground combines an interactive control-room portal with a modular show
engine. It is designed to run from one folder, with desktop shortcuts as the only
outside files.

> [!IMPORTANT]
> Input hooks and desktop windows work in the logged-in **Session 1**. A service
> or background agent in **Session 0** cannot control that desktop. Start the
> desktop shortcuts directly, or use `lib\run-in-session1.ps1` from an elevated
> shell.

## Contents

- [Quick start](#quick-start)
- [Install](#install-on-another-machine)
- [Portal](#portal-control-room)
- [Portal API](#portal-api)
- [Shows and modules](#shows)
- [Safety](#safety-model)
- [LAN remote control](#lan-remote-control-separate-session)
- [Logs](#logs)
- [Build](#rebuilding-the-natives)

## Requirements

- Windows with Windows PowerShell 5.1.
- Microsoft Edge or Google Chrome for browser-based media playback.
- Administrator access for setup and elevated system controls.

## Quick start

| Action | Double-click | Or |
|---|---|---|
| Run default show | Desktop **Playground** / `PLAY-HIDDEN.vbs` | `PLAY.bat` |
| Run a named show | – | `PLAY.bat -Show <name>` |
| Stop everything | Desktop **Stop Playground** / `STOP-HIDDEN.vbs` | `STOP.bat` |
| Control-room portal | Desktop **Input Portal** / `PORTAL-HIDDEN.vbs` | `PORTAL.bat` |
| Stop portal | Desktop **Stop Portal** / `PORTAL-STOP-HIDDEN.vbs` | **Panic** button or `PORTAL-STOP.bat` |
| Preview a show | – | `powershell -File Playground.ps1 -Show <name> -DryRun` |

One UAC prompt per launch, and **no console window**: every desktop shortcut
runs a `.vbs` launcher that starts PowerShell hidden. The `.bat` files are the
visible equivalents, for when you need to read the output.

## Install on another machine

1. Copy the whole `C:\ADMIN` folder (or the zip) to the target PC. Keep the name
   `C:\ADMIN` — paths in the docs and shortcuts assume it, but any folder works
   because the launchers resolve their own location.
2. Double-click **`SETUP.bat`** and accept the UAC prompt. It:
   - creates missing folders (`logs`, `uploads`, `media`, ...),
   - compiles all native `.exe` helpers from the `.cs` sources with the built-in
     .NET Framework compiler (no SDK, no downloads),
   - checks that Edge or Chrome is installed (needed for media playback),
   - creates the desktop shortcuts (silent launchers),
   - registers the at-logon portal task (`lib\portal-start.ps1`),
   - locks the folder permissions.
3. (Optional) Install the elevated sensor bridge for temperatures, fans, power
   and storage SMART readings:
   `powershell -File C:\ADMIN\lib\install-sensor-bridge.ps1 -Mode Install`.
   This registers the `PlaygroundSensorBridge` scheduled task; the portal reads
   `logs\sensors.json` from it.
4. Open the portal with the **Input Portal** shortcut. Everything runs from the
   folder; no services and no installer.

If a smart screen or antivirus warns about the locally-built `.exe` files, allow
them — they are compiled on that machine from the included sources.

---

## Portal (control room)

- Local: <http://localhost:5225/>
- LAN: `http://<lan-ip>:5225/` — the page header shows the current URL(s).
  `Portal.exe` binds `0.0.0.0` by default; `PORTAL.bat` also adds the TCP 5225
  firewall rule (`PORTAL-STOP.bat` removes it).
- **Anyone on your LAN who can reach the page can view the portal.** Controls
  require an operator login; server-side writes are blocked for guests. Only run
  on a network you trust. For localhost-only, start `Portal.exe 5225 127.0.0.1`.

### Layout

The page is a three-part control room:

- **Left: persistent *Live Screens* viewer** — a sticky pane showing the Actual
  Screen (Session 1) MJPEG stream, the Virtual Desktop (RDP) relay, or both at
  once (`Screen` / `RDP` / `Both` segmented switch). A resizable column splitter
  separates it from the controls.
  - Compact icon toolbar: readability/gaming presets, interactive input toggle,
    release all keys, snapshot, fullscreen, pop out.
  - The **i** button opens a popover with session, link, last-frame, preset,
    interact and playing state, without moving the header row.
  - Hold (or keyboard-focus) a control for ~0.5 s to see its tooltip.
  - RDP mode adds relay start/reload/open-in-new-tab and a resolution picker
    (Fit, 16:9 presets, or custom width×height).
- **Ribbon tabs** — **Input Wizard**, **Live Dashboard**, **Screen Wizard**,
  **Janitor**, **Terminal**, **Explorer**. The active category renders in the
  lower drawer; the live viewer stays visible on every tab.
- **Header** — brand, **Quick actions** command palette (`Ctrl+K`), **Panic**
  button (stop media and capture, release input, clear remaps, restore monitor
  and taskbar), and the account menu (log in/out, manage users, idle timeout).

### Accounts and access

The portal opens in **read-only guest mode**: everything is visible, but
controls are greyed and mutations return `403` server-side. Create the first
username and password from `http://localhost:5225/` (localhost-only setup).
Usernames/passwords are verified against salted PBKDF2 hashes in
`portal-auth.dat`; sessions use an HttpOnly cookie plus a CSRF header and expire
after 12 hours (the idle timeout is configurable from the account menu).
Administrators can add users, reset passwords and delete users.

### Input Wizard

Combines keyboard and mouse control, remapping, and remote text input:

- **Keyboard** / **Mouse** / **Remap Keys** open as floating, draggable windows.
  - Keyboard: full key grid (click to hold/release), media/browser keys.
  - Mouse: left/right/middle/wheel/cursor-move zones.
  - Remap Keys: key→key and mouse-button remaps (in-memory until restart).
  - **Release all** lets go of every held input.
- **Remote Input — Session 1**: type text and send it to Session 1, or fire
  hotkeys (`Esc`, `Win+D`, `Alt+Tab`, `Alt+F4`, `Win+R`, `Ctrl+C`, `Ctrl+V`).
  Active while the viewer includes the Actual Screen.
- Header quick controls: block all keyboard/mouse, quick keys, Show Desktop,
  Task View, Lock Screen, Sign Out, Sleep, Restart, Shut Down.

### Screen Wizard

- Drop or choose media files, upload them, and manage the uploaded library
  (thumbnails, preview, play, delete).
- **Loop** option; **Screen Off/On** toggles monitor power; **Stop Screen Wizard**
  halts playback, previews and active uploads.
- Native playback uses `Player.exe`; formats the Windows stack cannot decode
  fall back to the portal's fullscreen browser player.

### Janitor

A floating window with seven sections:

- **Processes** — live list, search, sort, window filter, kill/tree-kill,
  properties/details, and per-process actions.
- **Performance** — CPU/GPU/RAM usage, FPS, charts; Freeze/Unfreeze.
- **Temperatures** — sensor cards and table (temperatures, fans, power, clocks,
  load, voltage, FPS) with source labels.
- **Details** — hardware, OS, battery, GPU and bridge status.
- **Startup apps**, **Users**, **Services** — enumerate and toggle/manage entries.

Sensor data comes from `logs\sensors.json` written every ~2 s by the elevated
`PlaygroundSensorBridge` task (`lhm\bridge\`), supplemented by nvidia-smi, MSI
Afterburner shared memory, ACPI and WMI fallbacks. See
`lib\install-sensor-bridge.ps1` and `logs\sensor-bridge.log`.

### Explorer

A full file browser: drive and known-folder roots with free/total space,
bookmarks, breadcrumbs, back/forward/up, search, multi-select, clipboard
copy/cut/paste, drag-and-drop or picker uploads, new folder/file with in-page
text editor, rename, delete, zip download, extract, properties, SHA-256 hash,
and *open on PC*.

### Terminal

- **Windows PowerShell** — an interactive Windows PowerShell 5.1 console hosted
  in the portal. Start it after logging in. It keeps variables and the current
  location between commands, formats pipeline objects, and shows error,
  warning, verbose, debug and progress output.
- Enter runs the current command. Shift+Enter inserts a newline for multiline
  commands. Tab completes commands and parameters; Up/Down recall commands from
  the current page session. `Read-Host`, secure input and key prompts are sent
  back through the terminal.
- **Ctrl+C** interrupts the active command; **Ctrl+L** clears the visible
  output; **Clear** clears the view; **Stop** closes the PowerShell runspace.
  The **Start** button reconnects to the active runspace for the same login.
- The console closes on Stop, logout, portal shutdown, or after five minutes
  without a connected browser. Commands run with the Windows account and
  privileges of `Portal.exe`; use the console only from an authorized operator
  session. Safe mode disables command execution.

The **Live Dashboard** is a separate ribbon tab. It displays keyboard, mouse
and XInput gamepad events in memory; it does not use the PowerShell console.

### Keyboard shortcuts

- `Ctrl+K` — command palette (search pages, controls and actions).
- `Enter` — run the current PowerShell command in Terminal.
- `Shift+Enter` — add a line to a multiline PowerShell command.
- `Tab` — PowerShell completion; `Up` / `Down` — command history.
- `Ctrl+C` — interrupt; `Ctrl+L` — clear the terminal view.

---

## Portal API

The page talks to `Portal.exe` over local HTTP. Keep routes stable.

### State, input and system

| Endpoint | Meaning |
|---|---|
| `GET /api/state` | held keys/mouse parts, `allKeyboard`, `allMouse` |
| `GET /api/toggle?k=NAME` | toggle one key hold |
| `GET /api/mouse?k=left\|right\|middle\|wheel\|move` | toggle a mouse part |
| `GET /api/input?k=keyboard\|mouse&state=` | block/unblock whole keyboard or mouse |
| `GET /api/action?do=<act>` | `desktop`, `taskbar`, `lock`, `logout`, `sleep`, `restart`, `shutdown` |
| `GET /api/releaseall` | release every held input and clear latches |
| `POST /api/panic` | stop capture + media, clear remaps, restore monitor and taskbar |
| `GET /api/sys` | `{volume, muted, screenOff}` |
| `GET /api/volume?level=0.5` / `?step=up\|down` / `?mute=1` | volume control |
| `GET /api/screen?state=off\|on` | monitor power |
| `GET /api/screen/stream.jpg?fps=&q=` | MJPEG stream of Session 1 (server clamps fps) |
| `GET /api/perf` | performance snapshot and sensor data |
| `GET /api/procs` / `GET /api/kill?pid=&tree=` | process list / terminate |
| `GET /api/remaps` / `POST /api/remap` / `POST /api/remapclear` | key and mouse remaps |
| `POST /api/run` | legacy one-shot `{mode:"ps",cmd}` or program launch `{mode:"prog",prog,args,wd}` |
| `GET /api/osd?state=on\|off` | PC-screen OSD overlay |
| `GET /api/monlaunch?app=rtss\|afterburner` | launch a monitor app if installed |
| `GET /api/quit` | shut down the portal |

### Interactive PowerShell console

The Terminal uses these authenticated `POST` routes. They require the portal
session cookie and its CSRF header; guests are rejected, and safe mode disables
them.

| Endpoint | Meaning |
|---|---|
| `/api/ps/start` | Start or reconnect to the caller's persistent runspace |
| `/api/ps/poll` | Fetch output records and prompt / busy state after a record cursor |
| `/api/ps/complete` | Return command-line completion matches |
| `/api/ps/input` / `/api/ps/key` | Answer text, secure or key prompts |
| `/api/ps/interrupt` | Interrupt the current pipeline and release a waiting prompt |
| `/api/ps/stop` | Stop the caller's runspace |

`/api/run` is retained for one-shot commands used by existing portal actions;
the Terminal uses `/api/ps/*` so state and output survive between commands.

### Media

| Endpoint | Meaning |
|---|---|
| `POST /api/upload?name=<file>` | raw body upload into `uploads\` |
| `GET /api/media` | `{playing, kind, loop, files:[{name,size,kind}]}` |
| `GET /api/media/thumb?name=<file>` | media thumbnail |
| `GET /api/play?name=<file>&loop=1` | start or replace playback |
| `GET /api/stopmedia` | stop playback and close the player |
| `GET /api/delete?name=<file>` | delete an uploaded file |
| `GET /media?name=<file>` | stream the file (HTTP Range supported) |
| `GET /play?name=<file>&loop=1` | fullscreen browser player page |

### Local remote input

| Endpoint | Meaning |
|---|---|
| `POST /api/rc/mouse` | pointer input into Session 1 (normalized coordinates) |
| `POST /api/rc/key` | keyboard input / text into Session 1 |

### Task Manager (Janitor)

| Endpoint | Meaning |
|---|---|
| `GET /api/tm/proc?pid=` | process details |
| `POST /api/tm/proc-action` | per-process actions (kill, tree, priority …) |
| `GET/POST /api/tm/startup` | list startup items; enable/disable |
| `GET /api/tm/services` / `POST /api/tm/service` | list services; start/stop/restart |
| `GET /api/tm/users` | logged-on users |

### File-system API (`/api/fs/*`)

| Endpoint | Meaning |
|---|---|
| `GET /api/fs/roots` | drives + known places with free/total bytes |
| `GET /api/fs/list?path=<dir>` | directory listing (dirs first) |
| `GET /api/fs/search?dir=&q=` | search under a directory |
| `GET /api/fs/download?path=<file>` | raw file bytes |
| `GET /api/fs/preview?path=<file>` | text preview payload |
| `POST /api/fs/upload?dir=&name=` | raw-body upload into a directory |
| `GET /api/fs/mkdir?path=<dir>` | create folder |
| `GET /api/fs/rename?path=&to=<newname>` | rename in place |
| `GET /api/fs/delete?path=` | delete file or tree |
| `GET /api/fs/copy?from=&to=<dir>` / `move` | copy or move into a directory |
| `POST /api/fs/write` | `{path, text}` create/overwrite a text file |
| `GET /api/fs/open?path=` | open with the default handler on the PC |
| `GET /api/fs/zip?path=<file>` | zip one file and return it |
| `GET /api/fs/extract?path=<zip>` | extract an archive |
| `GET /api/fs/props?path=` | file/folder properties |
| `GET /api/fs/hash?path=` | SHA-256 hash |

### Live input dashboard

| Endpoint | Meaning |
|---|---|
| `GET /api/input/live?since=<seq>&wait=1` | in-memory input event stream (long-poll friendly) plus held keys, mouse state and connected gamepads |

### Auth

| Endpoint | Meaning |
|---|---|
| `GET /api/auth/status` | current session, guest/operator/admin state |
| `POST /api/auth/setup` | create the first account (localhost only) |
| `POST /api/auth/login` / `logout` | session cookie login/logout |
| `GET /api/auth/users` | list users (admin) |
| `POST /api/auth/user/add` / `password` / `delete` | manage users (admin) |

### Editing the page (`portal.html`)

The page is a real file, `C:\ADMIN\portal.html`, served live from disk on every
request. Double-click **`EDIT-PORTAL.bat`** (opens it elevated in Notepad),
change it, save, then refresh the browser tab — no rebuild, no restart.

- `__LAN__` in the file is replaced at request time with the current URL(s).
- If the file is missing or empty, `Portal.exe` serves its built-in copy.
- `C:\ADMIN` is read-only for normal users, which is why the editor is elevated.
- `Portal.cs` also contains a built-in copy; `tools\build-all.ps1` recompiles it.
- `Portal.exe.new` is built by `tools\build-all.ps1` (and `lib\portal-update.ps1`
  can swap it in).

---

## Shows

A show is a JSON timeline; the engine runs each entry at `at` seconds and stops
modules in reverse order at the end.

```json
{
  "name": "example",
  "duration": 12,
  "timeline": [
    { "at": 0,   "module": "video",     "args": { "file": "media/clip.mp4" } },
    { "at": 0,   "module": "audio",     "args": { "level": 1.0 } },
    { "at": 0.5, "module": "inputlock", "args": { "seconds": 10 } },
    { "at": 9,   "module": "reveal",    "args": { "text": "GOTCHA", "seconds": 3 } }
  ]
}
```

Installed shows: `rickroll10`, `rickroll10-noinput`, `dametucosita20`,
`catlaugh5`, `catfull7`, `wblock30`, `wblock120`, `wasd-flip30`, `empty` (test).
Run one with `PLAY.bat -Show <name>`.

## Modules

`modules\<name>.ps1` with `-Phase Meta|Start|Stop`, `-Context`, `-Opts`.
See `AGENTS.md` for the contract and hard safety rules. Installed:
`video`, `audio`, `inputlock`, `keyblock`, `keyremap`, `reveal`, `countdown`.

---

## Safety model

- `Restore.exe` starts before the show and restores at the deadline **or**
  immediately if the engine dies.
- Every module is reversible; `Stop` runs in reverse start order.
- Ctrl+Alt+Del is never touched — it is the guaranteed escape.
- The **Panic** button on the portal stops capture, stops media, releases input,
  clears remaps, and restores monitor and taskbar in one action.
- No services are created by the show system. The portal adds its own firewall
  rule while running, and registers two opt-in scheduled tasks:
  `PlaygroundPortalLogon` (starts portal + relay at logon) and
  `PlaygroundSensorBridge` (elevated sensor readings).
- The portal serves a local page; media and uploads stay on disk.
- `C:\ADMIN` is ACL-locked: **Administrators + SYSTEM full, Users read/execute**.
  `logs\` is writable by Users so runs can log without elevation.
  Editing modules/shows therefore needs an elevated editor.

---

## LAN remote control (separate session)

The relay (`C:\ADMIN\rc\`) serves an operator console on HTTPS `:443` (HTTP
`:8080` kept for the portal embed and `/health`). The viewer's `RDP` mode embeds
this console and drives it from the page.

- **Separate session architecture.** RDPWrap lets a second logon session open on
  the same account while session 1 keeps running on the console. `guacd`
  connects to `127.0.0.1:3389` with `width=1600, height=900, color-depth=16,
  disable-audio=true, security=nla`. RDP supplies session 2's display and input;
  session 2 shares GPU/RAM with session 1.
- **guacd** — guacamole-server 1.5.5 built under `C:\cygwin64` with an
  in-process patch (`rc\guacd-build\`); binary at
  `C:\cygwin64\usr\local\sbin\guacd.exe`, plugin
  `C:\cygwin64\usr\local\lib\cygguac-client-rdp.dll`. `logs\guacd.log` holds
  output; rebuild notes in `rc\guacd-build\README.md`.
- **Relay (`rc\server.py`)** — serves the Guacamole client, allocates up to two
  operator slots (`POST /api/session`), makes the second operator view-only,
  tracks and releases key/mouse state on disconnect, starts `guacd` once, and
  logs off orphaned RDP sessions (`logoff_on_disconnect`).
- **UI (`rc\index.html`)** — canvas scaled to stage, normalized pointer mapping,
  `event.code` → X11 keysyms, release-all on blur/hide/unload, fullscreen and
  reconnect.
- **Config (`rc\config.json`)** — RDP connection params and credentials (or
  `password_file`, default `C:\ADMIN\rc\rdp_password.txt`); guacd host/port and
  autostart; top-level `max_operators`, `view_only_second`,
  `logoff_on_disconnect`. Winlogon `AutoAdminLogon` keeps the console logging
  in at boot; update both password and config if the account password changes.
- **Start/stop** — `lib\portal-start.ps1` (also run by the desktop shortcut and
  the `PlaygroundPortalLogon` task) starts the portal and relay together
  (`pythonw.exe C:\ADMIN\rc\server.py --no-firewall`). `logs\rc-relay.log`
  records the boot line (`URLs: https://<lan-ip>/`).

---

## Logs

| File | Contents |
|---|---|
| `logs\show-*.log` | one per show run |
| `logs\manifest.txt` | live watchdog state |
| `logs\restore.log` | watchdog actions |
| `logs\inputlock.log` | input-lock start/release |
| `logs\keyblock.log` | key-block start/release |
| `logs\portal.log` | portal start, toggles, volume/monitor, uploads, playback, quits, remaps |
| `logs\sensor-bridge.log` | elevated sensor bridge output |
| `logs\sensors.json` | latest sensor snapshot read by Janitor |
| `logs\rc-relay.log` | LAN relay: operator slots, roles, guacd tunnel lifecycle |
| `logs\guacd.log` | guacd daemon output |

---

## Session note (important for agents)

This machine's agent shell may run in **session 0** (services). Processes started
there get no visible window and install hooks that never see the user's input.
To run something in the logged-on desktop, use:

```
powershell -File C:\ADMIN\lib\run-in-session1.ps1 -Script C:\ADMIN\Playground.ps1 -Arguments '-Show rickroll10'
```

It creates a one-shot interactive scheduled task, launches the target detached in
the console session, then deletes the task. Requires an elevated shell.
`lib\session1-launch.ps1` is the small spawner the task runs.

---

## Rebuilding the natives

```
powershell -File C:\ADMIN\tools\build-all.ps1
```

Compiles `InputLock.exe`, `KeyBlock.exe`, `KeyRemap.exe`, `Overlay.exe`,
`Player.exe`, `Restore.exe` and `Portal.exe.new` (from `Portal.cs`,
`SessionManager.cs` and `PowerShellConsole.cs`) with the built-in .NET Framework
compiler. No SDK is needed. The portal references `System.Management.dll` for
process / player-browser inspection and the installed Windows PowerShell
`System.Management.Automation.dll` from the .NET Framework GAC for its hosted
PowerShell runspace. The build stops with an error if that assembly is missing.

The sensor bridge is a separate .NET project under `lhm\bridge\`
(`SensorBridge.csproj`), published to `lhm\bridge\out\`; the scheduled task runs
`tools\dotnet\dotnet.exe` against that DLL.

---

## Live input capture backend

The Live Dashboard is fed directly by `Portal.exe`: the existing
`WH_KEYBOARD_LL` / `WH_MOUSE_LL` hooks (plus an `xinput1_4.dll` polling thread
for gamepads) push events into an in-memory ring buffer. `/api/input/live`
serves incremental events and a held-state snapshot with a short long-poll, so
the page never reads a keystroke file and no separate keylogger process is
spawned. Stop `Portal.exe` (or enable SafeMode) and capture stops; nothing
survives a restart.

Agent notes: the old `stealthkeylogger\`, `KEYLOG*.bat`, `lib\skl-build.ps1`
and `/api/keylog/*` routes were removed with this replacement.


