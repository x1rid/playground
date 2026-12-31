# PHASE REPORTS — Playground Portal Roadmap (portalroad.md)

Cumulative per-phase record. Newest phase first. Source of truth for feature matrix, risks and baseline tests referenced by later phases.

---

## Phase 8 — Replace the one-shot PowerShell runner (2026-12-30)

Scope: Phase 8 tasks 5–7 for the PowerShell runner only. The Program Launcher and its `/api/run` mode `prog` remain in place. Overall Phase 8 stays open for the other media acceptance items.

1. **Phase objective:** Replace per-command process execution in the UI with a persistent, interactive Windows PowerShell console and proper formatted output.
2. **Files inspected:** `AGENTS.md`, `portalroad.md`, `PHASE-REPORTS.md`, `FEATURE-INVENTORY.md`, `CATALOG.md`, `Portal.cs`, `portal.html`, `tools\build-all.ps1`, `lib\portal-update.ps1`, `docs\api-contracts.md`, and the existing Phase 0 test artifacts.
3. **Files modified:** `Portal.cs`, new `PowerShellConsole.cs`, `portal.html`, `tools\build-all.ps1`, new `tools\tests\PowerShellConsoleSmoke.cs`, `FEATURE-INVENTORY.md`, `CATALOG.md`, and this report. The existing build script rebuilt native helper binaries and the updater installed `Portal.exe`.
4. **Changes implemented:** Added an authenticated persistent PowerShell 5.1 runspace, formatted pipeline output through `Out-Default`, output/error/warning/progress/debug records, command history, Tab completion, multiline input, Ctrl+C, `Read-Host`, secure prompt input, `Clear-Host`, explicit Start/Stop, logout/portal-exit cleanup, and a five-minute disconnected-browser reap. The runner continues to require explicit operator input. Existing `/api/run` remains and its program-launch mode is unchanged.
5. **Existing functionality preserved:** Program Launcher (`mode=prog`), legacy `/api/run` PowerShell mode for existing backend callers, existing portal authentication + CSRF enforcement, safe-mode block, media and other page controls. Preservation is established by source/build inspection; the entire portal feature set was not runtime-regression-tested.
6. **Tests performed:** Built all native helpers; separately compiled and ran `tools\tests\PowerShellConsoleSmoke.cs` against the installed Windows PowerShell automation assembly; checked the edited browser script with `node --check`; fetched the live portal page and sent an unauthenticated console-start request.
7. **Actual test results:** Build completed successfully; smoke checks passed for session start, banner, persistent variables, Tab command completion, formatted process objects, error stream, `Read-Host` prompt/response, `Clear-Host`, and explicit Stop. `node --check` passed. Live page returned HTTP 200 and included console controls; unauthenticated start returned HTTP 403 as required.
8. **Known problems:** No live authenticated browser-to-console test was run. The new portal is active in session 1, and the UI route serves successfully; an unauthenticated start request is correctly rejected with HTTP 403 before reaching the console handler. This is a Windows PowerShell console surface, not PowerShell ISE/Windows Terminal UI; native console programs and nested prompts are not exposed through the browser host.
9. **Remaining work:** Exercise the console through an authenticated browser, confirm logout and timeout cleanup, and run the remaining Phase 8 media/upload/playback checks before closing Phase 8. Manual pre-change checkpoint: `backup\powershell-console-20261230-212118\` (includes original source files and Portal.exe).
10. **Acceptance status:** Runner-specific criteria (explicit execution, persistent output, understandable error/output behavior) are satisfied by implementation and component smoke tests. **Overall Phase 8 acceptance is not satisfied yet** because browser integration and the remaining media workflow checks are outstanding.

---

## Phase 1 — Define the layout structure without changing behavior (2026-12-17)

Scope: **design/documentation only.** No code changes; `portal.html` untouched (sha256 verified identical before/after, §I). Sources read in full this phase: `portalroad.md` (33,255 chars), `portal.html` (94,072 chars / 1,302 CRLF lines / sha256 `253b4967…c2c`), `AGENTS.md`, `MASTER-DEVELOPMENT-DIRECTIVE.md`, `FEATURE-INVENTORY.md`.

### A. Evidence base (inspect-before-edit)

- **ID audit (script):** 184 `id="…"` occurrences in source, **184 unique, zero duplicates** — matches the Phase 0 count exactly.
- **Endpoint cross-check (script):** all **55 distinct `/api/…` URL literals** referenced by portal.html were found as strings in `Portal.cs`. Includes **`/api/kill?pid=&tree=`** → *correction to the Phase 0 feature-matrix row "process table … no kill endpoint"*: `renderProcs()` does emit per-row **Kill** and **Tree** buttons calling `/api/kill`, and the route exists server-side. The roadmap's own inventory ("Process termination and process-tree termination") agrees. No endpoint in this map is guessed.
- **Repo state:** no `.git` at `C:\ADMIN` (re-confirms FEATURE-INVENTORY §L) → checkpoint discipline stays manual (`backup\pre-directive-20261217\` + MANIFEST.txt). Phase 1 modifies only the two documents below, so no portal.html backup is required this phase; the "back up portal.html before each code phase" obligation lands on Phase 2.
- **Byte-vs-char reconciliation:** 94,072 chars (text) vs 95,374 bytes on disk (UTF-8 multibyte). The live-probe Content-Length of 95,491 recorded in Phase 0 differs from the on-disk size because `Page()` substitutes the server-side `__LAN__` placeholder inside `<code id="lan-ip">` at serve time. Harmless; relevant for diff tooling later.

### B. Proposed control-room DOM structure (target of Phases 2–3)

```text
body
├─ svg icon sprite (i-* symbols, unchanged — referenced by ic()/use href)
├─ header.hdr  (sticky; global bar — always visible)
│   ├─ row: logo · brand · #hdr-status/#hdr-stat-txt · #lan-chip/#lan-ip
│   │        · [Release All #release-top] · [Screen Off/On cluster + state chip (Phase 5)] · [Quit]
│   └─ nav#tabnav → 7 category chips (same data-tab values; behavior retargeted in Phase 3+
│       so a chip switches the DETAIL DRAWER, never the viewer)
├─ main.cr-shell  (CSS Grid: rail-left | viewer-dock | rail-right ; drawer-zone spans below)
│   ├─ aside#rail-left    quick playground/input controls + shortcut pad        (independent scroll)
│   ├─ section#viewer-dock  ← PERSISTENT VIEWER — outside every tab panel
│   │   ├─ div.rc-toolbar      mode segmented control · presets · interact · snap · fullscreen ·
│   │   │                       release-remote-inputs · [Screen Off/On] · [pause/resume view (D4)]
│   │   ├─ #rc-actual-wrap > img#rc-actual-img     (re-parented as-is; IDs preserved)
│   │   ├─ #rc-rdp-wrap > iframe#rc-frame + #rc-cover/#rc-msg  (existing cover = fallback pattern)
│   │   └─ div.viewer-status    mode · preset · relay/capture state · last frame time · interact (Phase 4)
│   ├─ aside#rail-right   audio/display · playback strip · monitor summary · tools/status (independent scroll)
│   └─ section#drawer-zone   category detail panels — the seven tab-* sections keep their IDs;
│                            one open at a time; viewer never hidden while any is open/closed
├─ #modal (.mbox: modaltitle/msave/mclose/modalbody [+dynamic modaltext])  (fixed overlay, unchanged)
└─ #toasts                                                        (fixed overlay, unchanged)
```

New container IDs above (`cr-shell`, `rail-left`, `viewer-dock`, `rc-toolbar`, `viewer-status`, `drawer-zone`) are **proposed** — not yet in the DOM; created in Phases 2–3. Existing element IDs are preserved verbatim (Phase 1 renames nothing).

### C. Complete old → new control map (every feature accounted for)

Handlers/endpoints below were re-read from source this phase; all resolve server-side (§A).

| Old location | Controls (IDs) | Handler / endpoint (verified in source + Portal.cs) | New home |
|---|---|---|---|
| **Header shell** | `hdr-status`, `hdr-stat-txt` | painted by 600 ms `/api/state` poll | header status pill (unchanged); connection/stale semantics extended in Phase 4 |
| | `lan-chip`, `lan-ip` (`__LAN__` server-substituted) | static markup | unchanged |
| | `release-top` | `releaseAll()` → `/api/releaseall` | **stays header — primary emergency control (Rule 9 invariant)** |
| | `quit` | confirm → `/api/quit` | stays header |
| | `tabnav` + 7 `.tabbtn[data-tab]` (dash/kb/media/proc/files/tools/remote) | `showTab()` + localStorage `ps-tab`; `rcOnTab()` hook on remote | category chips driving `#drawer-zone`; viewer never hidden; same key/values, no migration |
| **tab-dash** | Quick Input Locks: `tile-allkb`, `tile-allms` | `/api/input?k=keyboard\|mouse`; held-glow via `paint()` | left rail "Input" quick group (Phase 6/7) |
| | Audio & Display: `vol`, `volnum`, `voldown`, `volup`, `mute`, `mutestate` | `/api/volume?level=\|step=\|mute=1`; `refreshSys()` 3 s | right rail "Audio" group (Phase 6) |
| | Monitor power: `screenstate`, `screenoff`, `screenon` | `/api/screen?state=off\|on`; disabled-state logic in `renderSys()` | **viewer toolbar / header safety cluster** (Phase 5 move); state badge travels with them |
| | Desktop & Power tiles: `act-desktop`, `act-taskbar`, `act-lock`, `act-logout`, `act-sleep`, `act-restart`, `act-shutdown` | `sysAct()` → `/api/action?do=`; confirms on logout/sleep/restart/shutdown | left rail "Desktop & Power" group; danger styling + confirms preserved (Phase 6) |
| | Active Playback & Safety: `dash-play` (render target), `release` | painted by `renderMedia()`; `releaseAll()` → `/api/releaseall` | playback status → right-rail compact strip (shared semantics with `playbar`); `release` stays in dash drawer panel; header `release-top` remains primary |
| **tab-kb** | Keyboard card: `kbgrid` (+`.kbwrap`) | built by `buildKb()`/`KB_ROWS`/`keyBtn()` → `/api/toggle?k=`; held-state via `paint()` | kb drawer "Full keyboard" detail panel; rows keep own horizontal scroll (min-width 1080 px, Phase 7 task 6) |
| | Media & Browser Keys: `extrakg` | `EXTRA_KEYS` → `/api/toggle?k=` | same drawer, second row group |
| | Mouse Buttons: `mousegrid` | `MOUSE` → `/api/mouse?k=` | common buttons on left rail quick strip; full set in kb drawer (Phase 7) |
| | Remaps card: `rkfrom`, `rkto`, `rkadd`, `rkclear`, `rmfrom`, `rmto`, `rmadd`, `remaplist` | `/api/remap?type=key\|mouse&from=&to=`, `/api/remapclear`; `refreshRemaps()` 2 s | kb drawer "Remaps" section; state survives category changes (Phase 7) |
| **tab-media** | Upload Media: `dz`, `dzfile`, `loop`, `pickfiles` | XHR `POST /api/upload?name=`; drag/drop + picker handlers | media drawer (expandable); dropzone semantics preserved (Phase 8) |
| | Active Playback: `playbar`, `stopmedia` | `/api/stopmedia`; painted by `refreshMedia()` 1.5 s | right-rail compact strip, always visible (Phase 8 task 1) |
| | Media Files: `medialist` | rows built in `renderMedia()`: Play → `/api/play?name=&loop=`, DL → `/api/fs/download?path=`, Delete (confirm) → `/api/delete?name=` | media drawer list |
| | PowerShell Runner: `pscmd`, `runps` | `post('/api/run',{mode:'ps',…})`; operator-initiated only | advanced section of media drawer; exact command shown before run (Phase 8 task 6) |
| | Program Launcher: `progname`, `progargs`, `runprog` | `post('/api/run',{mode:'prog',…})` | same advanced section |
| **tab-proc** | Sources card: `src-rtss`, `src-ab`, `src-nv`, `launch-rtss`, `launch-ab`, `osdbtn`, `perf-live`, `perf-updated`, `freeze-perf` | badges painted by `renderPerf()`; `/api/monlaunch?app=\|afterburner`, `/api/osd?state=`; freeze via `paintFreeze()` | compact summary strip in right rail (badges + freeze); launch buttons live in monitor drawer (Phase 9) |
| | Perf charts: `m-fps`,`c-fps`,`m-fps-meta`,`m-ft`,`m-fps-api`; `m-gpu-util`,`c-gpu`,`m-gpu-meta`,`m-gpu-name`,`m-gpu-temp`; `m-cpu-util`,`c-cpu`,`m-cpu-meta`,`m-cpu-name`,`m-cpu-temp`; `m-ram-util`,`c-ram`,`m-ram-meta`,`m-ram-used`,`m-ram-total` | `renderPerf()` + `drawChart()`/`perfHist` (DPR-aware canvas) | full charts stay in proc category drawer; resize handling per Phase 9 task 7 |
| | Processes card: `psearch`, `pgui`, `prefresh`, `proc-live`, `proc-updated`, `freeze-proc`, `proc-tbl` (sortable `th[data-sort]`), `proctbody` (+dynamic row Kill/Tree buttons) | `/api/procs` 2 s; **Kill** `/api/kill?pid=&tree=0`; **Tree** (confirm) `/api/kill?pid=&tree=1` | proc drawer; table scrolls in `.tblwrap`; confirms preserved |
| **tab-files** | Nav card: `fsroot`, `fspath`, `fsgo`, `fsq`, `fsgo2`, `fsbmarks` (BOOKMARKS), `fsmkdir`, `fsnewfile`, `fsuppick`, `fsupinput`, `fsclipbar` | `/api/fs/roots`, `/api/fs/list?path=`, `/api/fs/search?dir=&q=`, `/api/fs/mkdir?path=`, `/api/fs/write` (POST), `/api/fs/upload?dir=&name=`; boot `fsGo('C:\ADMIN')` unchanged | files category = **full-width lower drawer / dedicated workspace** (Phase 10 task 1) |
| | List card: `fslist`, `fssearchres` (+dynamic row actions Preview/DL/Edit/Cut/Open-PC/Copy, paste bar) | `/api/fs/download?path=`, `/api/fs/preview?path=`, `/api/fs/open?path=`, `/api/fs/copy\|move?from=&to=`; modal preview/edit via `#modal` | same drawer; long paths wrap/truncate (Phase 10 task 4); backend boundary note: **not enforced server-side** (Phase 0 risk 5 — document, don't fake) |
| **tab-tools** | Live keystrokes card: `kl-start`, `kl-stop`, `kl-state`, `kautoscroll`, `kl-clear`, `kl-count`, `klog` | `/api/keylog/start\|stop\|clear`, tail poll 700 ms `/api/keylog/live?since=` | tools drawer; **collection indicator becomes a persistent header badge while running** (Phase 11 safety requirement — today the only signal is the in-card `kl-state` badge) |
| | DuplexSpy C2: `ds-start`, `ds-stop`, `ds-folder` | `/api/run` prog `DuplexSpyCS.exe`; stop via runPs `Stop-Process -Name DuplexSpyCS`; `/api/fs/open?path=` | tools drawer + capture-station labeling (Phase 11 — its own copy says "Screen / audio capture station") |
| | Portal Maintenance: `pm-edit`, `pm-token`, `pm-logs` | `/api/fs/open?path=`; token via modal ← `/api/fs/preview?path=…portal-token.txt` | tools drawer advanced section; token stays in modal, never status text (security rule) |
| | Autostart: `as-run`, `as-out` | `post('/api/run',{mode:'prog',prog:'…PORTAL-AUTOSTART.bat'})` | tools drawer |
| **tab-remote** | Mode switch: `rc-mode-actual`, `rc-mode-rdp` | `setRcMode()` toggles wrap/btns/pill/desc display + `rcOnTab()` | **viewer toolbar segmented control — lives in the dock, persistent across categories (§D)** |
| | RDP status/buttons: `rc-rdp-btns` (wrapper), `rc-rdp-pill`, `rc-dot`, `rc-stat`; `rc-start` (`/api/run` pythonw `rc\server.py` wd=`C:\ADMIN\rc`), `rc-reload` (`rcLoadFrame(true)`), `rc-open` (`window.open`) | probe every 3 s `RC_BASE /health` via `rcTimer` (created in `rcOnTab()`) | toolbar right cluster, visible only in RDP mode (existing display-toggle logic unchanged) |
| | Actual buttons (`rc-act-btns`): `act-mode-read`, `act-mode-game` (`setActPreset` read 12/92 · game 30/45; server honors fps only), `act-interact`, `act-release` (`/api/releaseall`), `act-snap` (**BROKEN** — `snap=1` unserver-side, Phase 0 risk 2), `act-full` (fullscreen on `rc-actual-wrap`) | as listed | viewer toolbar row |
| | Text-inject + hotkeys: `rc-act-bar`, `act-type-in`, `act-type-btn` (`/api/rc/key?text=`), 7 `[data-hk]` buttons Esc / Win+D / Alt+Tab / Alt+F4 / Win+R / Ctrl+C / Ctrl+V (down/up, 60 ms release) | `/api/rc/key?act=down\|up&vk=` | toolbar second row inside the dock; wraps on narrow screens (**decision D3**) |
| | RDP explainer: `rc-rdp-desc`, `rc-url` (`RC_BASE` text) | static + JS-set text | collapsible `<details>` in RDP wrap area or drawer (**D5**) |
| | **Viewer bodies:** `rc-actual-wrap` > `img#rc-actual-img` (src set by `rcOnTab()`/`setActPreset()` with `&t=` cache-bust; pointer handlers: mousemove 35 ms-throttled / mousedown / mouseup / contextmenu / wheel / keydown / keyup → `/api/rc/mouse\|key`, normalized via `norm()`) and `rc-rdp-wrap` > `iframe#rc-frame` + `#rc-cover`/`#rc-msg` | MJPEG stream; relay iframe | **the persistent viewer itself — center of `#viewer-dock`; re-parented in Phase 2, IDs preserved** |
| **Global overlays** | `modal`, `modaltitle`, `msave`, `mclose`, `modalbody` (+ dynamic `modaltext`) | preview/editor/token modal; Esc + backdrop close | fixed overlay layer — unchanged placement |
| | `toasts` | `toast()` helper | fixed overlay — unchanged |
| **Icon sprite** | `i-mask`, `i-key`, `i-mouse`, `i-vol`, `i-monitor`, `i-power`, `i-play`, `i-stop`, `i-upload`, `i-term`, `i-app`, `i-cpu`, `i-gauge`, `i-folder`, `i-file`, `i-search`, `i-tools`, `i-wrench`, `i-trash`, `i-edit`, `i-plus`, `i-x`, `i-copy`, `i-cut`, `i-paste`, `i-open`, `i-dl`, `i-zip`, `i-eye` | `<symbol>` defs used by `ic()` / `<use href>` | unchanged; sprite stays first child of body |

Coverage: every one of the 184 source IDs appears above (script-verified, §I). Nothing omitted.

### D. Actual Screen ↔ Virtual Desktop switching inside the persistent viewer

- Both wraps (`#rc-actual-wrap`, `#rc-rdp-wrap`) become siblings inside `#viewer-dock`; `setRcMode()` keeps its existing display-toggle logic verbatim — only the elements' parent changes (Phase 2).
- Category chips no longer gate the viewer: with the dock always mounted, stream initialization moves from "remote tab opened" (`rcOnTab()`) to boot/dock-mount. The 3 s `rcTimer` probe and its one-shot auto-relay-start (`rcAutoTried`, 1.5 s) keep their existing creation-once semantics — re-wired to dock mount, not duplicated (Phase 2/4 rewiring note; **no second polling loop**).
- Mode label + selected preset stay visible in the toolbar at all times → switching categories can no longer reset mode/preset/interact state (they were never per-tab DOM anyway once re-parented).

### E. Fallback / empty states (design)

| Service | State | Presentation (no fake "LIVE") |
|---|---|---|
| Actual screen | stream not yet started / no frames | placeholder in dock: "Stream idle — start from toolbar"; `<img>` keeps last frame when feed stalls; **STALE/DISCONNECTED overlay + last-frame time** (Phase 4) |
| Actual screen | offline/error | same overlay family, recovery hint ("re-open stream from toolbar") |
| RDP relay | offline | existing `#rc-cover`/`#rc-msg` pattern reused verbatim as the canonical fallback template (relay-offline text preserved) |
| RDP relay | starting / guacd or rdpwrap missing | pill tail strings already produced by `rcProbe()` ("guacd offline", "rdpwrap not loaded") — kept |
| Victim stream (`?src=victim`) | `victims=[]` (Phase 0 risk 8: socket held, no timeout) | **no UI control selects the victim feed today** — endpoint exists, frontend entry point absent; documented, not invented |
| Monitor powered off | `screenOff=true` | viewer UI stays mounted; `#screenstate` badge shows OFF; Screen On reachable in toolbar (Phase 5); capture availability is a separate concept (roadmap "Screen power behavior") |

### F. Responsive layout documentation (intended)

- **Desktop ≥1280 px:** grid `rail-left │ viewer-dock │ rail-right`, rails independently scrollable (`overflow-y:auto`), drawer zone full-width below when open; viewer keeps intrinsic aspect ratio (`object-fit:contain`), never stretched, never zero-height.
- **Laptop 1000–1279 px:** narrower rails via CSS custom properties (`--rail-l`, `--rail-r`, spacing, viewer aspect); control groups collapsible.
- **Tablet ≤1000 px** (existing breakpoint — current CSS collapses `.g2/.g3` to one column here): rails move below the viewer or into drawers; Release All + Screen On stay reachable without long-list scrolling.
- **Mobile ≤760 px** (existing header/wrap/tiles breakpoint): single column, viewer first; sticky compact mini-viewer while scrolling (**D6**); category chips become accordions; touch targets ≥40 px, no hover dependence.
- Container widths today: `.hdr-in`/`.wrap` capped at 1280 px — the shell replaces this cap with fluid grid + `clamp()` sizing in Phase 3 (documented here, implemented there).

### G. Global safety controls placement

1. **Release All** — header (`release-top`) always visible; secondary `release` stays in dash drawer; remote-side `act-release` in toolbar. Three entry points preserved (never weakened).
2. **Screen Off / On + state badge** — viewer toolbar cluster (Phase 5 move from tab-dash); disabled-state logic of `renderSys()` travels with the buttons.
3. **Connection status** — header pill (`hdr-status`) for portal liveness; viewer status row (Phase 4) for stream/relay health; `rc-rdp-pill` semantics unchanged in RDP mode.
4. **Pause/resume viewing** — optional toolbar control, distinct from monitor power. **No backend pause endpoint exists**; frontend-only candidate semantics = suspend the MJPEG `<img>` src and restore on resume (documented honestly as frontend-level). Owner decision **D4**.

### H. Decisions needed from owner (before/at Phase 2–4)

| # | Decision | Recommendation |
|---|---|---|
| D1 | Fate of the `remote` category chip once RC controls live in the toolbar/drawer | Keep as a chip that opens RC detail controls (text-inject bar, relay buttons, explainer) in the drawer; viewer stays put |
| D2 | Rail split confirmation: left = playground/input quick actions + shortcut pad; right = audio/display, playback strip, monitor summary, tools/status (per roadmap sketch) | Approve as sketched |
| D3 | `#rc-act-bar` (text-inject + 7 hotkey buttons) placement | Toolbar second row inside the dock (wraps on narrow screens); fallback to drawer if toolbar gets crowded |
| D4 | Include pause/resume viewing control in Phase 4? Frontend-only semantics (no backend support — must not be claimed otherwise) | Deem optional; implement src-suspend only if owner wants it, labeled as viewer-local pause |
| D5 | `#rc-rdp-desc` explainer: collapsible `<details>` inside RDP wrap vs tools/drawer section | Collapsible in-place (RDP mode only), keeps toolbar lean |
| D6 | Mobile sticky mini-viewer behavior while scrolling | Sticky compact viewer at top of single column |

### I. Verification performed this phase (docs-only)

- Full reads: `portalroad.md`, `portal.html` (all 94,072 chars across 7 chunks), `AGENTS.md`, `MASTER-DEVELOPMENT-DIRECTIVE.md`, `FEATURE-INVENTORY.md`.
- Script checks: ID audit **184/184 unique**; endpoint cross-check **55/55 literals found in Portal.cs** (incl. `/api/kill`); map-coverage check — every source ID appears in §C; `portal.html` sha256 identical before/after this phase (`253b4967…c2c`, 95,374 bytes).
- No git repo → manual checkpoint discipline confirmed (FEATURE-INVENTORY §L).

### J. Acceptance criteria

1. Every feature has a planned location — **§C covers all 184 IDs, script-verified.** ✔
2. Viewer is a global shell element, not tab-only — `#viewer-dock` sits outside the seven panels; wraps re-parented there in Phase 2. ✔
3. No feature omitted from the map — coverage check empty-diff (§I). ✔

### K. Corrections to earlier records (no code change)

- **Phase 0 matrix:** "process table … display+sort only — no kill endpoint" → corrected: Kill/Tree buttons exist in `renderProcs()` and `/api/kill` exists server-side (confirmed by string presence + frontend call sites).
- FEATURE-INVENTORY.md gains §N (planned-location cross-reference); the detailed map lives here.

---

## Phase 0 — Inspection & baseline (2026-12-17)

Scope: read-only inspection + live HTTP probes against the running stack. **No code changes.**

### A. Architecture summary

**Root:** `C:\ADMIN` (Windows desktop control room; also holds shows/, modules/, duplexspy/, stealthkeylogger/, rc/, tools/, lib/, uploads/, logs/).

| Piece | File | Role |
|---|---|---|
| Frontend | `portal.html` (94,072 chars / 1,302 lines; CSS ~15.5 KB, HTML body 6 tabs + modal/toasts, JS ~49 KB) | Served from disk by `Page()` at `GET /`; falls back to built-in "Input Control" page if missing/empty. Edit live: edit file → refresh browser (no rebuild). |
| Backend | `Portal.cs` (189 KB / 4,244 lines) → compiled `Portal.exe` | Single-file C# HTTP server: raw `TcpListener`, hand-rolled request parser, **no keep-alive** (`Connection: close` on every response), single 64 KB read per connection. MJPEG via `multipart/x-mixed-replace`. Win32 hooks (keyboard/mouse), GDI capture, SendKeys/keybd_event/SetCursorPos input injection. |
| Runtime state | from `logs\portal.log` | `START port=5225 bind=0.0.0.0 session=1 keyboardHook=True mouseHook=True auth=token tokenFile=C:\ADMIN\logs\portal-token.txt`; DspBridge C2 listener on **:5001**. LAN URLs embed `?t=<token>`. |
| RC relay | `rc\server.py` (python.exe PID 2936, listening :8080 + :443) | Guacamole/RDP bridge: `/health`, operator sessions; guacd via cygwin bash (`C:\cygwin64`) on :4822 autostart. `rc\config.json`: listen_http 8080, listen_https 443, max_operators 2, view_only_second true, logoff_on_disconnect true. RDP: 1600×900 @16-bit, user RID, password in `rc\rdp_password.txt`. |
| Victim stream | DspBridge (`/api/screen/stream.jpg?src=victim`) | Frames pushed by duplexspy clients on victim machines (PNG); currently `victims=[]`. Endpoint holds the socket open when no frames exist. |

**Topology:** Browser → `:5225` Portal.exe (portal HTTP + MJPEG local GDI capture of VirtualScreen) ← DspBridge `:5001`; RC relay python `:8080/:443` → guacd `:4822` → RDP session 2. Frontend polls 7 intervals (600 ms state, 1 s perf, 1.5 s media, 2 s procs, 2 s remaps, 3 s sys, 700 ms keylog) + RC probe every 3 s when Remote tab open in RDP mode (`rcTimer`, created once).

**Frontend identifiers preserved:** 184 element IDs (no dupes), 6 tabs (`dash kb media proc files tools remote`) via `showTab` + localStorage `ps-tab`; helpers `$id esc ic toast jget post fmtB fmtRate`; state: `media, perfFrozen, procFrozen, klOff, rcLoaded/rcOnline/rcProbing/rcTimer/rcAutoTried`, `perfHist`.

### B. Endpoint table (60 unique routes; all verified present in dispatch)

| Area | Route(s) | Handler / behavior |
|---|---|---|
| State/health | `/api/state` | StateJson: keys[], mouse flags, allKeyboard/allMouse, dsp{port 5001, listening, victims[]} |
| | `/api/sys` | SysJson: volume (0..1), muted, screenOff (+perf? no — perf separate) |
| | `/api/perf` | PerfJson: cpu/gpu/ram + fps block {cur,ft,api,res,app,min,avg,max,low1} from RTSS/NVAPI when available |
| Input | `/api/toggle?k=` | ToggleKey by VK name (down/up toggle) |
| | `/api/mouse?k=` | Mouse button hold toggle (left/right/middle/wheel) |
| | `/api/input?k=keyboard\|mouse` | ToggleAllInput (all-keys / all-mouse lock) |
| | `/api/releaseall` | ReleaseAll: clears active/blockVks/mouse flags |
| | `/api/quit` | Self-terminate Portal.exe |
| Volume/screen | `/api/volume?level= \| step=up/down \| mute=1` | SetVolume / StepVolume / ToggleMute (endpoint-audio) |
| | `/api/screen?state=off\|on` | MonitorPower via `SendMessage(HWND_BROADCAST, WM_SYSCOMMAND, SC_MONITORPOWER)` |
| Actions | `/api/action?do=` | RunSystemAction: desktop (Win+D), taskbar, lock, logout, sleep, restart, shutdown (shutdown.exe /s /t 0 delayed 250 ms) |
| Media | `/api/media`, `/api/play?name=&loop=`, `/api/stopmedia`, `/api/delete?name=` | TrackPlayer/MonitorPlayback engine; files[] from uploads dir |
| Upload | `POST/PUT /api/upload?name=` (≤2 GB, Content-Length required) | Writes raw body to media folder |
| Keylog | `/api/keylog/start\|stop\|state\|live?since=\|clear` | Launches/kills `keylogger(.exe)` + `keylogger_debug`; sink `logs\keystrokes-live.jsonl`; live tail incremental by byte offset; clear truncates |
| Remaps | `/api/remaps`, `/api/remap?type=key\|mouse&from=&to=`, `/api/remapclear` | Key/mouse remap table (keyremap module) |
| DSP/C2 | `/api/dsp/victims` | DspBridge.VictimsJson() |
| Screen stream | `GET /api/screen/stream.jpg` (+`?fps=&q=`, `?src=victim`) | **MJPEG** multipart/x-mixed-replace; GDI `CopyFromScreen(VirtualScreen)` loop, JPEG default quality ~75; **fps clamped 1–10**; `q=` ignored; victim variant serves DspBridge frames |
| RC input | `/api/rc/mouse?act=move\|down\|up\|wheel&x=&y=&btn=&delta=` | HandleRcMouse: normalized x/y → SetCursorPos across VirtualScreen + mouse_event flags |
| | `/api/rc/key?text=\|vk=&act=down/up` | HandleRcKey: text→SendKeys.SendWait; vk→keybd_event down/up/click (0..255) |
| Files | `/api/fs/list?path=`, `roots`, `search?q=&dir=`, `preview?path=`, `download?path=`, `open?path=`, `mkdir/rename/delete/copy/move`, `write` (POST), `upload` (POST), `zip` | FsListJson/FsServeFile/... — **any absolute path accepted; no server-side root restriction** (SafeName only for name-only params) |
| Run | `POST /api/run {mode:ps\|prog, cmd\|prog+args+wd}` | RunPowerShellCmd / LaunchProgram (UseShellExecute=false). Used by Tools autostart card + RC "Start relay" (`pythonw.exe C:\ADMIN\rc\server.py`, wd=`C:\ADMIN\rc`) |
| Misc | `/api/osd` (SetOsd overlay), `/api/monlaunch` (player window launcher, used by built-in page) | |

**Auth gate:** `localPeer` (127.0.0.1) exempt; else token via `?t=` query, `X-Portal-Token` header, or cookie `portal_t`; set-cookie issued on auth success. Token file: `logs\portal-token.txt`. RC relay (:8080) is a separate auth domain (guacamole session password).

### C. Feature matrix (UI → endpoint)

**Header/nav:** status pill + offline dot ← `/api/state` poll; 7 tab buttons (`data-tab`) → showTab + localStorage.
**Dashboard:** quick input-lock tiles (all keyboard/mouse → `/api/input?k=`), release-all, volume slider/steps/mute, monitor off/on, system actions desktop/taskbar/lock/logout/sleep/restart/shutdown (confirm dialogs) → `/api/action?do=`.
**Keyboard & Mouse:** VK grid (buildKb) per-key down/up (`/api/toggle?k=`), mouse buttons (`/api/mouse?k=`), key+mouse remap add/list/clear (`/api/remap*`).
**Media & Commands:** dropzone + picker → `POST /api/upload?name=`, file list (1.5 s poll `/api/media`) with play/loop/delete, stop playback.
**Processes & Monitor:** perf charts c-cpu/c-gpu/c-ram (+freeze toggle), FPS chart from RTSS block, process table (2 s poll `/api/procs`; display+sort only — **no kill endpoint**), freeze-proc toggle.
**Files:** roots (`/api/fs/roots`), list/search, row actions: preview modal (images/video/text + save→`/api/fs/write`), download, open-on-PC, rename/mkdir/copy/move forms, upload-here, zip; clipboard bar state. Boot does `fsGo('C:\ADMIN')` unconditionally.
**Tools:** live keystrokes card — start/stop keylogger (`/api/keylog/start|stop`), 700 ms tail poll `/api/keylog/live?since=klOff`, pretty-format, clear; autostart card (as-run → `/api/run` mode=ps); conditional launch-rtss / launch-ab links.
**Remote Control:** rc pill + Start relay (`/api/run` prog pythonw) ; probe every 3 s `RC_BASE /health` (fields ok/operators/guacd/rdpwrap_installed — all present in live health); **actual screen viewer** = `<img>` MJPEG `stream.jpg?fps=&q=` with presets act-mode-read (fps=12) / act-mode-game (fps=30), snapshot (`snap=1` download link), fullscreen toggle, interact (pointer-events) toggle, text-inject `/api/rc/key?text=`, hotkey bars `data-hk` combos; **RDP mode**: iframe `rc-frame` src=`RC_BASE/`, auto-start relay once 1.5 s after tab open if offline; pointer/keyboard interaction on actual img → `/api/rc/mouse|key` with normalized coords (norm() divides by full img bounding rect).

### D. Baseline test report (live probes, 2026-12-17)

Environment: Portal.exe PID 15960 (`port=5225 bind=0.0.0.0 session=1`, hooks installed), relay python PID 2936 (:8080/:443), DspBridge :5001 victims=[]. Probes from loopback (token-exempt).

| Test | Result |
|---|---|
| `GET /` | 200 text/html, Content-Length 95,491 (portal.html served from disk; UTF-8 bytes > char count) |
| `/api/state` | 200 JSON, 13 ms — keys[], mouse flags, dsp.listening=true victims=[] |
| `/api/sys` | 200 — volume 0.45, muted false, screenOff false (64 ms) |
| `/api/media` | 200 — playing "", files[] present (1 ms) |
| `/api/perf`, `/api/procs`, `/api/remaps` | 200 JSON shapes confirmed |
| `/api/fs/list?path=C:\ADMIN` (+limit), `roots` | 200; roots include C:\ADMIN + places |
| `/api/keylog/live?since=-1` | 200 — running:false, offset 262,102 / size 3,206,045 (stale sink data), text dump works |
| **MJPEG fps=5** | ~15 frames / 4.2 s → **3.6 fps actual**; 1.31 MB total (~85 KB/frame) |
| **MJPEG fps=12** | ~26 frames / 4.15 s → **6.3 fps actual**; 2.21 MB |
| **MJPEG fps=30** | ~27 frames / 4.1 s → **6.6 fps actual** (backend clamp ≤10 + GDI capture cost) |
| Victim stream `src=victim` | 0 frames in 4 s, socket held open (no timeout) — expected with victims=[] |
| Relay `/health` :8080 | 200 — ok:true, operators:0, agents:0, guacd:true, rdpwrap_installed:true, rdp_password_set:true, user RID, 1600×900@16 |

**Untested / blocked (no browser in this environment):** tab switching + localStorage restore, modal/preview flows, drag-drop upload, media playback loop, fullscreen, RC iframe operator session, pointer-injection end-to-end (would move the live cursor), keylog tail during real typing, fs write/rename/move/delete side effects. All documented rather than guessed — per plan rule 10.

### E. Risks & unknowns

1. **FPS presets over-report** — backend clamps fps to 1–10 and ignores `q=`; measured actual: read(12)→6.3, game(30)→6.6 fps on this machine (GDI capture ~85 KB/frame dominates). Plan requires measurement-based decisions in Phases 4/5 — numbers recorded above.
2. **`snap=1` unimplemented server-side** — snapshot builds a download link to the MJPEG endpoint; browser downloads an endless multipart stream instead of one JPEG. Effectively broken today (code-path analysis; browser behavior unconfirmed here). Fix candidate: single-frame handler (backend change) — decide in Phase 4/5, do not fake frontend-only.
3. **Letterbox coordinate distortion** — RC pointer `norm()` uses the img bounding rect while viewer likely letterboxes (`object-fit`), so edge coordinates skew. Verify CSS + measure in Phase 4/5 QA before changing mapping.
4. **Unconditional polling** — klogPoll(700 ms)/media/remaps run regardless of visible tab; keylog sink already 3.2 MB stale. Baseline behavior to preserve during refactor; optimization candidates noted for Phases 7–13 (don't silently change).
5. **FS boundaries** — `/api/fs/*` accept arbitrary absolute paths; no server-side allowed-root/traversal enforcement (auth + OS perms only). Phase 10's "confirm backend enforces" → answer recorded: **not enforced**; document, don't fake.
6. **Auth/token surface** — token in LAN URL query (`?t=`), header, cookie `portal_t`; loopback exempt; relay is separate auth domain; plaintext `rdp_password.txt`. Security-sensitive inventory below.
7. **No keep-alive / one TCP conn per request** — MJPEG holds a socket until closed; browser 6-conn-per-host limits could interact with streams+polling during persistence work (Phase 4/5).
8. **Victim stream has no timeout** when no victim frames exist (socket held) — minor resource note.
9. **Timers never cleared** (`rcTimer`, klogPoll etc.) — must survive the layout refactor intact; catalogued for Phase 1 DOM move.
10. `/api/quit` self-terminates the server if called from UI — keep wired carefully during re-home.
11. Byte-vs-char size note (95,491 served vs 94,072 chars) = UTF-8 multibyte; harmless but relevant for any diff tooling later.

**Security-sensitive inventory:** `/api/run` arbitrary prog/ps exec (elevated process); keylogger start/stop + live tail with window titles; DspBridge C2 :5001 + victim frame stream; FS read/write/delete/move across disk; system actions (lock/logout/sleep/restart/shutdown/taskbar/desktop); monitor power broadcast; RC input injection (SetCursorPos/keybd_event/SendKeys) via relay (max 2 operators, view-only second); token files `logs\portal-token.txt`, `rc\rdp_password.txt`.

### F. Files relevant to the refactor

`C:\ADMIN\portal.html` (frontend), `Portal.cs`/`Portal.exe` (backend), `AGENTS.md` + `MASTER-DEVELOPMENT-DIRECTIVE.md` (governance), `FEATURE-INVENTORY.md`, `README.md`, `DEDUPLEX.md`, `rc\server.py|config.json|index.html|certs\rdp_password.txt`, `modules\*.ps1` (effects), `shows\*.json`, `tools\`, `lib\portal-*.ps1` (launch/stop/update helpers), `logs\portal.log`, `uploads\`.

**Rollback:** Phase 0 changed nothing. (Future phases: back up portal.html before each phase; backend untouched unless a documented capability gap requires it.)
