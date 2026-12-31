# FEATURE INVENTORY — PLAYGROUND PORTAL (`C:\ADMIN`)

Rule 4 companion to `MASTER-DEVELOPMENT-DIRECTIVE.md`. Every existing feature is classified before anything is
modified. Built from evidence recorded on **2026-12-17** (Phase 0). Anything not exercised in that run stays at
its honest level — a button, an .exe or a route name is NOT proof of working behavior.

## Classification legend

| Label | Meaning |
|---|---|
| **VERIFIED** | Exercised at runtime on 2026-12-17 with recorded evidence (numbers/artifacts). |
| **PRESENT / UNVERIFIED** | Code, binary or UI exists; not exercised this phase. |
| **BROKEN** | A caller expects behavior the implementation does not deliver (evidence given). |
| **MISSING** | Capability referenced/expected but absent from code or disk. |
| **DEPRECATED (approved)** | Intentionally removed with explicit owner approval — none recorded yet. |

---

## A. Portal HTTP surface (runtime-probed, client via `127.0.0.1:5225`)

Source of evidence: `tools\tests\artifacts\phase0-test-output.txt`, section T6.

| Route | Status | Bytes | Payload observed | Class |
|---|---|---|---|---|
| `/` | 200 | 95,617 | `<!doctype html>` portal page | VERIFIED (served) / UNVERIFIED (UI interactions) |
| `/api/state` | 200 | 293 | keys/mouse/blocks JSON | VERIFIED |
| `/api/perf` | 200 | 949 | `{"ready":true,...}` (106.7 ms latency) | VERIFIED |
| `/api/media` | 200 | 454 | `playing/kind/loop/files[...]` | VERIFIED (served) / UNVERIFIED (playback) |
| `/api/procs` | 200 | 43,391 | process list w/ pid,name,title,session,mem | VERIFIED (listing) |
| `/api/remaps` | 200 | 137 | `{"keys":[],"mouse":[]}` | VERIFIED (state read) |
| `/api/keylog/state` | 200 | 205 | `running:false`, sink path under `logs\` | VERIFIED (state read) |
| `/api/dsp/victims` | 200 | 158 | `{"listening":true,"port":5001,"victims":[]}` | VERIFIED (bridge listening) |

## B. Screen stream feature (Phase 0 subject) — `Portal.cs` route L586-607, `ScreenStream` L3259+, `ScreenStreamVictim` L3341+

| Capability | Evidence | Class |
|---|---|---|
| `/api/screen/stream.jpg?fps=N` multipart MJPEG | T1: 16 frames / 6 s, all FFD8…FFD9, 106–112 KB each, decoded 1280x720 RGB with changing luma | VERIFIED |
| Server-side `fps` clamp (`>10 -> 10`, L3261) | Code + T2 timing (avg inter-frame 156 ms at `fps=30`) | VERIFIED |
| Stream does not starve the request pool | T3: `/api/state` 15–16 ms while streaming; +7 frames during probes | VERIFIED |
| Client disconnect releases the worker | T4: reconnect served on attempt 1 (6 frames) | VERIFIED |
| Cost during streaming | ~10.4 % of one core at `fps=3`; RAM settled 56 MB / 10 threads idle | VERIFIED |
| Browser render path (`<img src>` consumption) | headless Chrome screenshot 426 KB, content luma variance real (artifact PNG) | VERIFIED |
| `?src=victim` variant | T5: headers only, 0 frames while no victim connected | VERIFIED (behavior with zero victims) / UNVERIFIED (with a live victim) |

## C. Frontend affordances around the stream (`portal.html`)

| Affordance | Evidence | Class |
|---|---|---|
| Remote tab `<img id="rc-actual-img">` fed by `/api/screen/stream.jpg?fps=…&q=…` (L1184) | Code present; not click-tested in a browser this phase | PRESENT / UNVERIFIED |
| Presets `read{fps:12,q:92}` / `game{fps:30,q:45}` (L1194-1196) | Server honors **fps only**; `q` never parsed for the stream route | **BROKEN (quality ignored)** + label mismatch vs clamp 10 |
| `act-snap` button → `/api/screen/stream.jpg?snap=1&t=…` download (L1231-1236) | No `snap` handling anywhere in `Portal.cs`; endpoint streams forever, so the download never completes | **BROKEN** (server support MISSING) |
| Roadmap's Phase 0 "Screen tab / card" (`ss-open`) | No `ss-open`/"Live screen" match remains in `portal.html`; superseded by the Remote tab | SUPERSEDED — no explicit deprecation approval recorded; owner to classify |

## D. Auth / security gate

| Item | Evidence | Class |
|---|---|---|
| Guest mode | Read-only routes are available without login; mutations are blocked server-side and controls are greyed in the page | IMPLEMENTED |
| Operator login | First username/password setup is localhost-only; salted PBKDF2 verifier is stored in `portal-auth.dat`; browser uses an HttpOnly session cookie and CSRF header | IMPLEMENTED |

## E. Frontend tabs (`portal.html`)

Six content destinations remain: Keyboard & Mouse, Media & Commands, Processes & Monitor, Files,
Tools, **Remote Control**. Class: PRESENT / UNVERIFIED for every interaction except the Remote tab's stream URL
(which is proven server-side). `README.md` said "six tabs" — corrected during Phase 0.

## F. Natives & hooks (top-level `.cs` + `.exe`)

| Piece | Evidence | Class |
|---|---|---|
| `InputLock.exe`, `KeyBlock.exe`, `Overlay.exe`, `Player.exe`, `KeyRemap.exe` (+ matching `.cs`) | Files on disk; portal log shows `keyboardHook=True mouseHook=True` at START | PRESENT / UNVERIFIED (no block/overlay/remap exercised this phase) |

## G. Modules & shows (convention-discovered content)

`modules\` = 7 files, `shows\` = 9 files, `uploads\` = 4, `media\` = 0 per a depth-4 file scan. Class: PRESENT /
UNVERIFIED — counted only, not enumerated or run. Open question: `/api/media` returned a non-empty file list while
`C:\ADMIN\media` scanned empty → the served media roots are not that folder alone (unresolved in Phase 0).

## H. Remote-control stack (separate processes)

| Piece | Evidence | Class |
|---|---|---|
| RC relay `rc\server.py` (+ `config.json`, `index.html`) | `pythonw3.13` PID 10552 listening on 443 and 8080 | PRESENT / RUNNING, functionally UNVERIFIED this phase |
| guacd (RDP gateway) | PID 1140 listening 127.0.0.1:4822 | PRESENT / RUNNING, UNVERIFIED |
| RDPWrap | `svchost` PID 7748 on 3389; `rdpwrap\` 9 files | PRESENT / RUNNING, UNVERIFIED |

`.bak-phase1` backups exist for `Portal.cs`/`portal.html`. Remote-control protocol and
every feature family PRESENT / UNVERIFIED.

## J. Stealth keylogger (removed)

Replaced by the Live Dashboard backend: `Portal.exe` streams keyboard/mouse
events from its existing low-level hooks and XInput gamepads through
`GET /api/input/live` using an in-memory ring buffer. `stealthkeylogger\`,
`KEYLOG*.bat`, `lib\skl-build.ps1` and the `/api/keylog/*` routes were removed.

## K. Toolchain & build

| Item | Evidence | Class |
|---|---|---|
| `csc.exe` Framework64 v4.0.30319 | Present (used by every native build) | VERIFIED (existence) |
| `tools\build-all.ps1` compile list | `Portal.cs → Portal.exe.new`, refs Forms/Drawing/Management/Core, `/target:winexe`; portal updater swaps it into place | VERIFIED (read from script) |
| zig 0.17.1 (`tools\zig\zig.exe`) | Version string returned | VERIFIED |
| `dotnet --version` | Errors on this machine ("command could not be loaded") — builds do not use it | OPEN ISSUE (toolchain, not Phase 0) |
| Python for tests | 3.12.16 + Pillow installed agent-side during Phase 0 | VERIFIED |

## L. Infrastructure gaps

- **No git repository** at `C:\ADMIN` (`git status` → fatal). Checkpoint discipline is manual:
  `backup\pre-directive-20261217\` + `MANIFEST.txt` (SHA-256 per file). MISSING as tooling.
- Test harness lives in `tools\tests\` (new, Phase 0); evidence artifacts in `tools\tests\artifacts\`.

## M. Documents

| Doc | Role | Class |
|---|---|---|
| `MASTER-DEVELOPMENT-DIRECTIVE.md` | Governance rules + verified facts + phase log | NEW (Phase 0) |
| `FEATURE-INVENTORY.md` | This file | NEW (Phase 0) |
| `AGENTS.md` | Module/show contract, hard safety rules | VERIFIED (read); governance pointer added |
| `README.md` | Owner/operator manual | VERIFIED (read); tab-count drift fixed |

---

## N. Planned new locations (Phase 1 — layout structure, no behavior change yet)

Design deliverable recorded in `PHASE-REPORTS.md` § Phase 1 (2026-12-17). Cross-reference only; the full old→new map with handlers/endpoints lives there (§C of that entry). Summary per feature family:

| Family | Planned container |
|---|---|
| Brand, status pill, LAN chip, Release All, Quit | sticky header (unchanged) |
| Category navigation (`tabnav`, 7 chips) | header chips → drive `#drawer-zone`; viewer never hidden |
| Quick input locks, mouse quick buttons, desktop & power tiles | left rail (Phases 6–7) |
| Audio/display, playback strip, monitor summary, tools/status | right rail (Phases 6/8/9) |
| Actual-screen img + RDP iframe + relay/mode/preset controls | `#viewer-dock` — persistent center (Phase 2), toolbar + status row (Phase 4) |
| Screen Off/On + state badge | viewer toolbar / header safety cluster (Phase 5) |
| Keyboard grid, extra keys, remaps | kb category drawer (Phase 7) |
| Upload/dropzone, media list, PS runner, program launcher | media drawer + advanced section (Phase 8) |
| Sources strip, perf charts, process table | right-rail summary + proc drawer (Phase 9) |
| File explorer nav/list/bookmarks | full-width lower drawer / workspace (Phase 10) |
| Keystrokes, maintenance, autostart | Tools drawer + keystroke collection indicator (Phase 11) |
| Modal preview/editor/toasts/icon sprite | fixed overlay layer + body-level sprite (unchanged) |

Verification note: endpoint cross-check run during Phase 1 found all 55 `/api/…` literals referenced by portal.html present in `Portal.cs`, **including `/api/kill`** — corrects the Phase 0 feature-matrix row that claimed no kill endpoint.

## O. PowerShell console replacement (2026-12-30)

| Capability | Evidence | Class |
|---|---|---|
| Persistent Windows PowerShell runspace implementation | `PowerShellConsole.cs`; smoke checks cover variable persistence, `Out-Default` object formatting, command completion, error records, `Read-Host`, `Clear-Host`, and explicit stop | VERIFIED (component smoke) |
| Console routes `/api/ps/start`, `poll`, `complete`, `input`, `key`, `interrupt`, `stop` | `Portal.cs`; source check plus unauthenticated `POST /api/ps/start` returns HTTP 403 from the existing login gate | PRESENT / UNVERIFIED (authenticated live route) |
| Browser console and keyboard controls | `portal.html`; script passes `node --check`; live page returns HTTP 200 with console controls; start/reconnect, multiline input, history, Tab completion, Ctrl+C, clear, secure-input field and stream polling | PRESENT / UNVERIFIED (authenticated browser interaction) |
| Session lifecycle | Owner is the authenticated portal session; explicit Stop, logout and portal exit close it; five-minute disconnected-browser reap | VERIFIED (component start/stop smoke); logout/shutdown and timeout paths are PRESENT / UNVERIFIED |
| Existing program launcher and `/api/run` contract | `/api/run` mode `prog` remains intact; legacy mode `ps` remains for internal callers | Preserved by source inspection; runtime UNVERIFIED |

The UI's former one-shot PowerShell Runner was replaced. The Program Launcher and its existing contract were preserved. The portal frontend/backend integration has not been exercised in a live authenticated browser session.
