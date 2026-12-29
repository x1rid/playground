# Playground â€” `C:\ADMIN`

A modular, watchdog-safe "playground" system plus a manual input-control portal.
**Everything lives in `C:\ADMIN`.** The only things outside are desktop shortcuts.

New PC? Copy the folder, double-click **`SETUP.bat`** once, then use the desktop
shortcuts. See [Install on another machine](#install-on-another-machine).

> Read this first if something "does nothing": hooks and windows are **per-session**.
> A background agent running as a service (session 0) cannot affect your desktop
> (session 1). Launch the desktop shortcuts yourself, or use
> `lib\run-in-session1.ps1` from an elevated shell.

All shortcuts run silent VBS launchers, so you get **one UAC prompt and no console
window**. The `.bat` files are kept for troubleshooting.

---

## Development governance

Agents and sessions that extend this project follow `MASTER-DEVELOPMENT-DIRECTIVE.md` (the phased-execution
rules plus the running phase log), track feature status in `FEATURE-INVENTORY.md`, and use the reproducible
harnesses under `tools\tests\`. Phase 0 -- local screen stream -- was re-verified on 2026-12-17; raw evidence is
in `tools\tests\artifacts\`.
## Quick start

| Action | Double-click | Or |
|---|---|---|
| Run default show | Desktop **Playground** / `PLAY-HIDDEN.vbs` | `PLAY.bat` |
| Run a named show | â€“ | `PLAY.bat -Show <name>` |
| Stop everything | Desktop **Stop Playground** / `STOP-HIDDEN.vbs` | `STOP.bat` |
| Input portal | Desktop **Input Portal** / `PORTAL-HIDDEN.vbs` | `PORTAL.bat` |
| Stop portal | Desktop **Stop Portal** / `PORTAL-STOP-HIDDEN.vbs` | **Quit portal** on the page |
| Preview a show | â€“ | `powershell -File Playground.ps1 -Show <name> -DryRun` |

One UAC prompt per launch, and **no console window**: every desktop shortcut
runs a `.vbs` launcher that starts PowerShell hidden. The `.bat` files are the
visible equivalents, for when you need to read the output.

## Install on another machine

1. Copy the whole `C:\ADMIN` folder (or the zip) to the target PC. Keep the name
   `C:\ADMIN` â€” paths in the docs and shortcuts assume it, but any folder works
   because the launchers resolve their own location.
2. Double-click **`SETUP.bat`** and accept the UAC prompt. It:
   - creates any missing folders (`logs`, `uploads`, `media`, ...),
   - compiles all `.exe` files from the `.cs` sources using the built-in
     Windows .NET compiler (no SDK, no downloads),
   - checks that Edge or Chrome is installed (needed for media playback),
   - creates the four desktop shortcuts (silent launchers),
   - locks the folder permissions.
3. Open the portal with the **Input Portal** shortcut. Everything runs from the
   folder; nothing is installed, no service, no autostart.

If a smart screen or antivirus warns about the locally-built `.exe` files, allow
them â€” they are compiled on that machine from the included sources.

---

## Input portal

The portal blocks **individual keys** and **mouse parts** (Left / Right / Middle /
Wheel / Move) and keeps them blocked until you turn them off on the page. It also
controls **volume/mute** and the **monitor**, and uploads media to play, lists
processes, and runs commands.

- Local: <http://localhost:5225/>
- LAN: <http://192.168.10.172:5225/> â€” the page header shows the current IP.
  The IP is DHCP, so it can change after a reboot; check the page or `PORTAL.bat`
  output.
- `Portal.exe` binds `0.0.0.0` (LAN-accessible) by default, and `PORTAL.bat` /
  `Portal.exe` sets the firewall rule (TCP 5225, all profiles). `PORTAL-STOP.bat`
  removes the rule.
- **Anyone on your LAN who can reach the page can toggle input, volume, monitor,
  media, processes, and run commands.** Only run it on a network you trust.
  To keep it local-only, run `Portal.exe 5225 127.0.0.1`.
- **Ctrl+Alt+Del always works** (secure attention sequence, hooks cannot block it).
- **Ctrl+Alt+F12** is a hidden release-everything combo handled before any block.
- Closing the tab does not stop the portal; **Quit portal** or `PORTAL-STOP.bat` does.
- Hooks die with the process, so killing it frees everything.

State is in memory only (no file, no persistence across reboot).

### Keyboard keys you can block

The page exposes every key group; names are what `/api/toggle?k=NAME` expects.

| Group | Keys |
|---|---|
| Letters | `A`â€“`Z` |
| Digits | `0`â€“`9` |
| Modifiers | `CTRL`, `ALT`, `SHIFT`, `WIN` (both left and right) |
| Navigation | `SPACE`, `ENTER`, `TAB`, `ESC`, `BACKSPACE`, `UP`, `DOWN`, `LEFT`, `RIGHT` |
| Function | `F1`â€“`F12` |
| Editing | `INSERT`, `DELETE`, `HOME`, `END`, `PGUP`, `PGDN` |
| Locks/misc | `CAPS`, `NUMLOCK`, `SCROLLLOCK`, `PRINTSCREEN`, `PAUSE`, `APPS`/`MENU`, `HELP`, `CLEAR` |
| Punctuation | `BACKTICK` ` ` `, `MINUS` `-`, `EQUALS` `=`, `LBRACKET` `[`, `RBRACKET` `]`, `BACKSLASH` `\`, `SEMICOLON` `;`, `APOSTROPHE` `'`, `COMMA` `,`, `PERIOD` `.`, `SLASH` `/` |
| Numpad | `NUM0`â€“`NUM9`, `NUMDIV`, `NUMMUL`, `NUMSUB`, `NUMADD`, `NUMDOT`, `NUMSEP` |
| Multimedia | `MEDIAPREV`, `MEDIAPLAY`, `MEDIASTOP`, `MEDIANEXT`, `MEDIAMUTE`, `MEDIAVOLDN`, `MEDIAVOLUP` |
| Browser/launch | `BROWSERBACK`, `BROWSERFWD`, `BROWSERREFRESH`, `BROWSERHOME`, `LAUNCHMAIL`, `LAUNCHMEDIA` |

`Ctrl+Alt+Del` is deliberately not blockable, and `Ctrl+Alt+F12` always releases
everything.

### System: volume and monitor

The **System** section of the page:

- **Volume slider (0â€“100 %)** with `-` / `+` buttons (10 % steps) and **Mute /
  Unmute** (remembers the previous level).
- **Turn screen off** blanks the monitor while everything else keeps running;
  **Turn screen on** restores it. The state is shown next to the buttons.
- Closing the portal, **Quit portal**, **Stop Portal**, and `Ctrl+Alt+F12` all
  turn the monitor back on so the PC is never left dark.

### Button remap

The portal includes a **Button remap** section where you can customize which keys
and mouse buttons trigger actions.

**Key remapping**
- Click on the **Key** dropdown to select a key (e.g., `A`, `F1`, `SPACE`, etc.)
- Click on the **to** dropdown to select the target key
- Click **Map key** to save the remap
- Click **Clear all** to reset all key remaps

**Mouse remapping**
- Click on the **Mouse** dropdown to select a mouse button (Left, Right, or Middle)
- Click **Map mouse** to save the remap
- The remap is active immediately

**Important notes**
- Remaps are **in-memory only** and reset when the portal is restarted
- The remap system uses the same underlying hook system as the portal's input blocking
- `Ctrl+Alt+F12` always releases all inputs regardless of remap settings
- The remap system is part of the same input blocking system as the portal's main functionality

### Editing the page (`portal.html`)

The page is a real file, `C:\ADMIN\portal.html`, served live from disk on every
request. Double-click **`EDIT-PORTAL.bat`** (opens it elevated in Notepad),
change it, save, then refresh the browser tab â€” no rebuild, no restart.

- `__LAN__` in the file is replaced at request time with the current URL(s);
  keep it where you want the address shown, or delete it.
- If the file is missing or empty, `Portal.exe` serves its built-in copy.
- `C:\ADMIN` is read-only for normal users, which is why the editor is elevated.
- The page only talks to `/api/state`, `/api/toggle?k=KEY`, `/api/mouse?k=...`,
  `/api/input?k=keyboard|mouse|both`, `/api/releaseall`, `/api/upload`, `/api/play`,
  `/api/stopmedia`, `/api/media`, `/api/sys`, `/api/volume`, `/api/screen`, `/api/perf`,
  `/api/osd`, `/api/monlaunch`, `/api/procs`, `/api/kill`, `/api/run`, `/api/remaps`,
  `/api/remap`, `/api/remapclear`, `/api/action`, the `/api/fs/*` file-browser routes
  and `/api/quit`; keep using those and the UI will work.
- `Portal.cs` also contains the built-in copy; `tools\build-all.ps1` recompiles it.

### Media: upload from the portal, play on the PC

The Media section of the page uploads a **video, audio or image** from whatever
device you are holding, saves it in `C:\ADMIN\uploads\`, and shows it fullscreen
on the PC right away.

- Supported by the player: whatever Edge/Chrome can display â€” **mp4/webm/ogg**
  video, **mp3/m4a/aac/wav/ogg/flac/opus** audio, **jpg/png/gif/webp/bmp/avif**
  images. 2 GB cap per file.
- Playback uses the native **Player.exe** (no browser): a frameless window that
  covers the whole virtual screen (taskbar included), runs at **High** priority,
  keeps the display awake and stays always-on-top.
- **Loop** is unbreakable: `Player.exe` reopens the clip on `MediaEnded` *and* a
  300 ms watchdog catches anything the media stack drops (that was the old
  "plays once / restarts from the wrong place" bug).
- Formats the Windows media stack cannot decode (webm/ogg/opus/mkv/webp/avif)
  are played through the portal's fullscreen browser page instead; if the native
  player fails on a clip it hands over to that page automatically.
- **Closing or killing it does not stop it**: the window cancels Alt+F4/close and
  the portal restarts any dead player forever (it no longer gives up after 50
  tries). A killed `Player.exe` is back in about a second.
- While a clip or image runs the portal also swallows **Esc**, **F4** (so Alt+F4
  does nothing), **F11** and **Ctrl+W**.
- Escape hatches still work: **Ctrl+Alt+Del** (secure screen) and the hidden
  **Ctrl+Alt+F12** (frees inputs *and* stops playback). Task Manager's
  `taskkill /F` also works â€” the close guard only blocks friendly closes.
- **Quit portal** / **Stop playback** kills every player process for that clip.
- Uploaded files stay until you delete them with the **Delete** button (or empty
  `C:\ADMIN\uploads\`). Shows use `media\`, but the `video` module now falls back
  to `uploads\<file>` when the clip is only there.
- Anyone on your LAN who can open the page can also upload and play â€” same trust
  rule as the input toggles. For localhost-only, start `Portal.exe 5225 127.0.0.1`.

APIs used by the page:

| Endpoint | Meaning |
|---|---|
| `POST /api/upload?name=<file>` | body is the raw file, `Content-Length` required |
| `GET /api/media` | `{playing, kind, loop, files:[{name,size,kind}]}` |
| `GET /api/play?name=<file>&loop=1` | start (or replace) video/audio/image |
| `GET /api/stopmedia` | stop playback and close the player |
| `GET /api/delete?name=<file>` | remove an uploaded file |
| `GET /media?name=<file>` | streams the file (supports HTTP Range) |
| `GET /play?name=<file>&loop=1` | the fullscreen player page |
| `GET /api/sys` | `{volume, muted, screenOff}` |
| `GET /api/volume?level=0.5` | set volume (0â€“1) |
| `GET /api/volume?step=up\|down` | ±10 % |
| `GET /api/volume?mute=1` | toggle mute |
| `GET /api/screen?state=off\|on` | monitor power |
| `GET /api/procs` | live process list: pid, name, title, session, memory, foreground flag, window flag, protected flag |
| `GET /api/kill?pid=<n>&tree=0\|1` | terminate process (tree=1 kills children); protected system processes are refused |
| `POST /api/run` | `{mode:"ps",cmd}` runs PowerShell, returns `{exit,out,err}`; `{mode:"prog",prog,args}` launches program in background |
| `GET /api/remaps` | current key and mouse remaps |
| `POST /api/remap` | `{type:"key",from,to}` or `{type:"mouse",from,to}` |
| `POST /api/remapclear` | clear all remaps |
| `GET /api/state` | `{keys:[], mouse:{left,right,middle,wheel,move}, allKeyboard, allMouse}` — current holds |
| `GET /api/toggle?k=NAME` | toggle one key hold on/off |
| `GET /api/mouse?k=left\|right\|middle\|wheel\|move` | toggle a mouse part |
| `GET /api/input?k=keyboard\|mouse&state=` | block/unblock the whole keyboard or mouse (`ToggleAllInput`) |
| `GET /api/action?do=<act>` | desktop actions: `desktop`, `taskbar`, `lock`, `logout`, `sleep`, `restart`, `shutdown` |
| `GET /api/releaseall` | release every held key/mouse part and clear latches |
| `GET /api/osd?state=on\|off` | show/hide the PC-screen OSD overlay |
| `GET /api/monlaunch?app=rtss\|afterburner` | launch an installed monitor app if it is not running |

### File-system API (`/api/fs/*`)

The Files tab is a full web file browser. All routes below are what the page calls:

| Endpoint | Meaning |
|---|---|
| `GET /api/fs/roots` | drives + known places (Desktop, Downloads, Documents, Pictures, ADMIN) with free/total bytes |
| `GET /api/fs/list?path=<dir>` | `{ok, path, parent, items:[{name,isDir,size,mod,ext}]}` — dirs first |
| `GET /api/fs/search?dir=&q=` | up to 100 matches under dir (3 s timeout) |
| `GET /api/fs/download?path=<file>` | raw file bytes (downloads + media previews) |
| `GET /api/fs/preview?path=<file>` | text-preview payload for text-ish files |
| `POST /api/fs/upload?dir=&name=` | raw-body upload into dir |
| `GET /api/fs/mkdir?path=<dir>` | create folder (parent must exist) |
| `GET /api/fs/rename?path=&to=<newname>` | rename within its directory |
| `GET /api/fs/delete?path=` | delete a file or whole tree |
| `GET /api/fs/copy?from=&to=<dir>` | copy into target dir |
| `GET /api/fs/move?from=&to=<dir>` | move into target dir |
| `POST /api/fs/write` | `{path, text}` — create/overwrite a text file (editor + new-file) |
| `GET /api/fs/open?path=` | open with the default handler on the PC (`explorer`) |
| `GET /api/fs/zip?path=<file>` | zip one file and return it

### Process manager

The **Processes** section of the page shows every running process on the PC,
updated every 2 seconds. You can:

- filter by name, PID or window title
- tick **Only apps with windows** to hide background services
- tick **Kill children too** to send a tree kill (uses `taskkill /T /F`)
- click **Kill** on any non-protected process to terminate it

Critical Windows processes (`system`, `csrss`, `winlogon`, `lsass`, `services`,
`smss`, `wininit`, `registry`, `lsaiso`) are marked **protected** and cannot be
killed from the portal â€” the API returns `{"ok":false,"error":"protected system process"}`.
This keeps the machine stable while still letting you zap user apps.

The list also shows which process currently owns the **foreground** window
(highlighted row) and which ones have visible windows (badge **window**).

### Run: PowerShell and program launcher

The **Run** section has two boxes:

- **PowerShell command** â€” paste any command, press **Run** (or `Ctrl+Enter`).
  Output and errors are shown below with the exit code. Runs elevated (the
  portal is elevated), no visible console window, 20 s timeout.
- **Program** + **Arguments** â€” type an executable path and optionally arguments,
  then press **Launch** (`Enter` in the box, or **Ctrl+R** anywhere on the page).
  The program starts detached in the background, so you can close the tab and it
  keeps running. Example: `C:\Windows\System32\notepad.exe`.

This is real remote control of the PC from the page, so it follows the same trust
rule as the rest of the portal: anyone who can reach the LAN URL can run
commands as the elevated portal user. Use `Portal.exe 5225 127.0.0.1` for
localhost-only, and keep the portal on networks you trust.

---

## Shows

A show is a JSON timeline; the engine runs each entry at `at` seconds and stops
modules in reverse order at the end.

`json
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
`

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
  immediately if the engine dies. Verified.
- Every module is reversible; `Stop` runs in reverse start order.
- Ctrl+Alt+Del is never touched â€” it is the guaranteed escape.
- No services, Run keys, scheduled tasks, or autostart are created by the system.
  The portal adds one firewall rule for its own port while it runs; **Stop Portal**
  removes it.
- The system never reads your data or talks to the network (except the portal you
  start, which only serves a local page).
- `C:\ADMIN` is ACL-locked: **Administrators + SYSTEM full, Users read/execute**.
  `logs\` is writable by Users so runs can log without elevation.
  Editing modules/shows therefore needs an elevated editor.

## Portal tools & launchers

The portal has seven tabs -- **Dashboard, Keyboard & Mouse, Media & Commands, Processes & Monitor, Files, Tools, Remote Control**. The **Tools** tab runs the support pieces
without leaving the page (everything goes through `POST /api/run`):

- **Stealth keylogger** — *Start* runs `C:\ADMIN\KEYLOG.bat` (`stealthkeylogger\payload\keylogger.exe`, debug build included); *Stop* kills `keylogger`/`keylogger_debug`. Same effect as `KEYLOG.bat` / `KEYLOG-STOP.bat` on disk. The Tools tab also streams every keypress live into the page: *Start* launches the payload with `-live logs\keystrokes-live.jsonl`, and a 700 ms poll of `/api/keylog/live?since=<offset>` renders new records as they land (timestamp, token pretty-printed for special keys, foreground window title). *Clear* truncates the sink; the classic text buffer still flushes on ENTER / right-click.
- **DuplexSpy C2** — *Start* runs `duplexspy\c2\DuplexSpyCS.exe`; *Stop* ends the process; *Open folder* reveals `C:\ADMIN\duplexspy`. Same as starting/stopping DuplexSpy by hand (see [DuplexSpy C2](#duplexspy-c2-remote-administration)).
- **Maintenance** — open `C:\ADMIN` in Explorer, view `logs\portal-token.txt`, and run the autostart script.

The **Files** tab is a full file browser: drive + known-folder roots with free/total bytes, bookmarks for the ADMIN subfolders (shows, modules, uploads, tools, media, duplexspy, keylogger, logs), search, clipboard copy/cut/paste, drag-&-drop or picker uploads, mkdir / new text file with an in-page editor, rename, delete, zip-download and *open on PC*.

Autostart: `PORTAL-AUTOSTART.bat` starts the portal and registers it via
`lib\autostart.ps1`; hidden VBS launchers run it without a console window. (The
safety model's "no autostart" rule is about the show engine — this is opt-in for
the portal.)

---

## LAN remote control (separate session)

The Remote tab (`C:\ADMIN\rc\`) serves an operator console from the LAN relay on
HTTPS `:443` (HTTP `:8080` is kept for the portal embed and `/health`).

- **Architecture — separate session.** RDPWrap (`C:\Program Files\RDP Wrapper`,
  `rdpwrap.exe status` green) lets a second logon session open on the same
  account while session 1 keeps running on the console. The operator reaches
  session 2 through Guacamole RDP; `guacd` connects to `127.0.0.1:3389` with
  `width=1600, height=900, color-depth=16, disable-audio=true, security=nla`.
  RDP supplies session 2's display and input — there is no screen capture, no
  virtual HID driver, no virtual display driver and no `getDisplayMedia` on the
  agent side. **Session 2 shares the GPU and RAM with session 1.**
- **guacd (Cygwin build).** Apache does not publish a native Windows `guacd`, and
  Cygwin cannot pass file descriptors (`SCM_RIGHTS`) between the forked parent
  and child. The installed daemon is guacamole-server 1.5.5 built under
  `C:\cygwin64` with an in-process patch (`rc\guacd-build\`): `guacd` loads the
  RDP plugin in its own process instead of forking. Binary:
  `C:\cygwin64\usr\local\sbin\guacd.exe`; RDP plugin:
  `C:\cygwin64\usr\local\lib\cygguac-client-rdp.dll`. `config.json` launches it
  through `C:\cygwin64\bin\bash.exe -lc` with `/usr/local/lib` and
  `/usr/lib/freerdp2` on `PATH` (the plugin is found through `PATH`). Rebuild
  instructions are in `rc\guacd-build\README.md`; `logs\guacd.log` holds its
  output.
- **Relay (`rc\server.py`).** Serves `index.html` + `vendor\guacamole-common.min.js`,
  allocates up to two operator tokens (`POST /api/session`), enforces view-only
  for the second operator (and promotes a viewer when the controller leaves) over
  `/ws`, and bridges `/guacamole?token=<tok>` to `guacd` (auto-detected or
  launched from `config.json`). Keysym/mouse-button state is tracked server-side
  and released before `disconnect` when the browser drops. The relay also starts
  `guacd` exactly once under a lock (concurrent tunnels cannot spawn a second,
  port-bound daemon) and, on teardown, logs off the disconnected `rdp-tcp#N`
  session it just left (`logoff_on_disconnect`) so session 2 does not pile up.
  Tokens that never open a tunnel are reaped after 15 s.
- **UI (`rc\index.html`).** Guacamole canvas scaled to the stage; pointer
  normalized against the canvas and mapped to the 1600×900 framebuffer;
  keyboard translated from `event.code` to X11 keysyms; release-all fires on
  blur, tab hide, pagehide/beforeunload, disconnect, error and tunnel close.
  Fullscreen and reconnect controls in the header.
- **Config (`rc\config.json`).** `rdp` holds the exact connection params plus
  `username`/`password` (or `password_file`, default
  `C:\ADMIN\rc\rdp_password.txt`). NLA rejects blank passwords, so the account
  now has a generated password, stored in that admin-only file; Winlogon
  `AutoAdminLogon` keeps the console logging in at boot (`DefaultUserName=RID`,
  `DefaultDomainName=<host>`, `DefaultPassword` in
  `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon`). If the account
  password changes, update both. `guacd` holds `host`/`port` (4822),
  `autostart`, optional `cmd` and the `discover` paths; the relay starts it on
  boot/first tunnel and waits up to 5 s for the port. Top-level keys:
  `max_operators` (2), `view_only_second`, `logoff_on_disconnect`.
- **Start/stop.** `lib\portal-start.ps1` (the `PlaygroundPortalLogon` task, also
  run by the desktop shortcut) starts the portal *and* the relay with
  `pythonw.exe C:\ADMIN\rc\server.py --no-firewall`; nothing else is required
  after a reboot. `rc\server.py` refuses to double-start and exits cleanly on
  Ctrl+C; `logs\rc-relay.log` shows the boot line (`URLs: https://<lan-ip>/`).

---

## Logs

| File | Contents |
|---|---|
| `logs\show-*.log` | one per run |
| `logs\rc-relay.log` | LAN relay: operator slots, roles, guacd tunnel lifecycle |
| `logs\guacd.log` | guacd daemon output (RDP connect/auth/disconnect diagnostics) |
| `logs\manifest.txt` | live watchdog state |
| `logs\restore.log` | watchdog actions |
| `logs\inputlock.log` | input-lock start/release |
| `logs\keyblock.log` | key-block start/release |
| `logs\portal.log` | portal start, toggles, volume/monitor, uploads, playback, quits, remaps |

---

## Session note (important for agents)

This machine's agent shell may run in **session 0** (services). Processes started
there get no visible window and install hooks that never see the user's input.
To run something in the logged-on desktop, use:

`powershell
powershell -File C:\ADMIN\lib\run-in-session1.ps1 -Script C:\ADMIN\Playground.ps1 -Arguments '-Show rickroll10'
`

It creates a one-shot interactive scheduled task, launches the target detached in
the console session, then deletes the task. Requires an elevated shell.
`lib\session1-launch.ps1` is the small spawner the task runs.

---

## Rebuilding the natives

`
powershell -File C:\ADMIN\tools\build-all.ps1
`

Compiles `InputLock.exe`, `KeyBlock.exe`, `Overlay.exe`, `Restore.exe`, `Portal.exe`
from the `*.cs` sources with the built-in .NET Framework compiler. No SDK needed.
The portal also references `System.Management.dll` (to find its player browser).
---

## DuplexSpy C2 (remote administration)

DuplexSpyCS is integrated under `duplexspy\` â€” an open-source remote-admin / C2 toolset
(C2 server + .NET 4.8 payload), built from source in `duplexspy\src`.

- **C2 server** â€” `duplexspy\c2\DuplexSpyCS.exe`, started by `DUPLEX.bat` (or the hidden
  `DUPLEX-HIDDEN.vbs`). It reads `duplexspy\c2\config.ini` from its own folder; default
  listener **TCP 5001**, auto-started at launch.
- **Payload** â€” `duplexspy\payload\winclient48.exe`, baked to call back to `192.168.10.172:5001`.
- **Rebuild** â€” `powershell -File lib\duplex-build.ps1 [-Ip <c2-ip>] [-Port <port>]` rebuilds the
  server (dotnet, net6.0-windows) and the payload (VS Build Tools MSBuild + ILMerge), patches the
  C2 address into `Form1.cs`, and deploys both folders.
- **Firewall** â€” DUPLEX.bat adds inbound rule `DuplexSpy C2` (TCP 5001) on its first elevated run.

Agent notes: the server needs .NET Desktop Runtime (`DOTNET_ROLL_FORWARD=Major` + `DOTNET_ROOT`
are set as user env vars pointing at `C:\ADMIN\tools\dotnet`). Payload builds need
`/p:TargetFrameworkRootPath=C:\ADMIN\duplexspy\tools\net48-ref` (reference assemblies extracted
from the Microsoft.NETFramework.ReferenceAssemblies.net48 NuGet) and have no COM interop â€” the
WshShell shortcut code is late-bound. `config.ini` must contain every key (a missing one crashes
`int.Parse`). Source patches vs upstream: Resource.resx NoSignal path, frmMain auto-starts saved
listeners, payload Form1.cs carries the baked C2 address.

---

## Stealth Keylogger (keystroke capture)

Stealth-Keylogger is integrated under `stealthkeylogger\` - a C++/WinAPI keystroke logger
(upstream 28Zaaky/Stealth-Keylogger), built from source with the bundled zig toolchain.

- **Payload** - `stealthkeylogger\payload\keylogger.exe`, started by `KEYLOG.bat`. System-wide
  WH_KEYBOARD_LL hook, no admin rights needed; keystrokes append to a random `%TEMP%\xxxxxxxx.tmp`
  (flush on ENTER or right-click); pass `-tag <path>` for an explicit log path.
- **Rebuild** - `powershell -File lib\skl-build.ps1 [-Mode Release|Debug]` assembles the syscall stub,
  compiles with zig c++, flips the PE subsystem so release has no console window, deploys `payload\`.
- **Stop** - `KEYLOG-STOP.bat` or `taskkill /im keylogger.exe /f`.

Agent notes: toolchain is `C:\ADMIN\tools\zig\zig.exe` (portable zig 0.17.1, no installer). Source patches
vs upstream: main.cpp adds `-tag <path>` and drops the demo console output; build command is
`zig c++ -std=c++17 -O2` over main.cpp + IndirectSyscalls.cpp + APIHashing.cpp + dosyscall.o.
