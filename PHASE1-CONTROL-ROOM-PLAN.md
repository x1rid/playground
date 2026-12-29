# Phase 1 — Control-room layout plan (scoped, design only)

Date: 2026-12-20. No code, behavior, or endpoint changes in this phase. This supersedes the unscoped 2026-12-17 draft for layout purposes: components that perform covert collection or remote "victim" relay are **out of scope for re-homing and are to be removed** (see §6). They get no container in the target layout.

## 1. Target shell (proposed DOM)

```
body
├─ svg sprite (unchanged; i-* symbols)
├─ header.hdr (sticky; present at every viewport)
│   ├─ brand logo · #hdr-status / #hdr-stat-txt · #lan-chip / #lan-ip
│   ├─ safety cluster: #release-top · [#screenstate #screenoff #screenon] · #quit
│   └─ nav#tabnav  7 category chips (data-tab values unchanged)
├─ main#cr-shell  (CSS Grid)
│   ├─ aside#rail-left     quick controls (independent scroll on desktop)
│   ├─ section#viewer-dock PERSISTENT VIEWER — outside every tab panel
│   │   ├─ div#viewer-toolbar
│   │   ├─ #rc-actual-wrap > img#rc-actual-img
│   │   ├─ #rc-rdp-wrap   > iframe#rc-frame + #rc-cover / #rc-msg
│   │   └─ div#viewer-status   (new status row)
│   ├─ aside#rail-right    audio · playback · compact monitor summary
│   └─ section#drawer-zone category detail panels; one open at a time
├─ #modal   (fixed overlay, unchanged)
└─ #toasts  (fixed overlay, unchanged)
```

New IDs above (`cr-shell`, `rail-left`, `viewer-dock`, `viewer-toolbar`, `viewer-status`, `rail-right`, `drawer-zone`) are **proposed** — none exist in the DOM yet. They are created in Phases 2–3. All existing IDs are reused verbatim; nothing is renamed in Phases 1–2.

## 2. Old control → new container map

### Header (always visible, sticky)
| Existing IDs | Handler / endpoint (unchanged) | New container / note |
|---|---|---|
| `hdr-status`, `hdr-stat-txt` | 600 ms `refresh()` → `GET /api/state` | header status pill — unchanged |
| `lan-chip`, `lan-ip` | static; `__LAN__` substituted server-side | header — **currently displays token URLs; propose masking (D5)** |
| `release-top` | `releaseAll()` → `GET /api/releaseall` | header — primary emergency control, stays |
| `quit` | confirm → `GET /api/quit` | header — stays |
| `screenstate`, `screenoff`, `screenon` | `GET /api/screen?state=off\|on` → `SysJson` | **header safety cluster** (moved from dash in Phase 5); badge shows actual state; Screen On always reachable |
| `tabnav` + 7 `.tabbtn` (`data-tab` dash/kb/media/proc/files/tools/remote) | `showTab()`; localStorage `ps-tab` | chips now switch **`#drawer-zone` only**; viewer never hidden; same keys/values |

### Left rail (`#rail-left`)
| Group | Existing IDs | Handler / endpoint | Note |
|---|---|---|---|
| Input (quick) | `tile-allkb`, `tile-allms` | `GET /api/input?k=keyboard\|mouse`; held state from `paint()` | moved from dash |
| Desktop & Power (collapsible, danger styling) | `act-desktop`, `act-taskbar`, `act-lock`, `act-logout`, `act-sleep`, `act-restart`, `act-shutdown` | `GET /api/action?do=` → `RunSystemAction`; confirms unchanged | moved from dash; disruptive items separated and confirmed |
| Mouse shortcut strip (Phase 7) | generated from existing `MOUSE` table | `GET /api/mouse?k=` | dynamic `.mbtn` nodes, no IDs; full set stays in kb drawer |

### Right rail (`#rail-right`)
| Group | Existing IDs | Handler / endpoint | Note |
|---|---|---|---|
| Audio | `vol`, `volnum`, `voldown`, `volup`, `mute`, `mutestate` | `GET /api/volume?…`; 3 s `GET /api/sys` | moved from dash |
| Playback strip | `playbar`, `stopmedia` | 1.5 s `GET /api/media`; `GET /api/stopmedia` | `playbar` moved from media drawer; `dash-play` stays in dash panel — both painted by `renderMedia()` |
| Monitor summary | new compact read-only nodes (Phase 9) | painted from existing `renderPerf()` data — no new polling | full charts remain in `tab-proc`; no duplicated IDs |

### Persistent viewer (`#viewer-dock`)
| Part | Existing IDs | Handler / endpoint | Note |
|---|---|---|---|
| Mode switch | `rc-mode-actual`, `rc-mode-rdp` | `setRcMode()` | segmented control; both wraps are siblings inside the dock |
| Presets | `act-mode-read`, `act-mode-game` | `setActPreset()` (`read 12/92`, `game 30/45`) | labels must be honest: measured ~6.6 fps, `q` ignored (D6) |
| Interaction | `act-interact`, `act-release` | local `actInteract` flag; `/api/releaseall` | state variables are global; category changes never reset them |
| Snapshot / fullscreen | `act-snap`, `act-full` | snap endpoint **missing server-side**; `requestFullscreen()` | snapshot stays broken until backend single-frame route is approved (D6) |
| RDP relay cluster | `rc-rdp-btns` (`rc-start`, `rc-reload`, `rc-open`), `rc-rdp-pill`, `rc-dot`, `rc-stat` | `rcStartRelay()` → `POST /api/run`; 3 s `GET :8080/health`; `rcLoadFrame()` | shown only in RDP mode (existing display logic preserved) |
| Optional pause | new control (Phase 4) | frontend-only: suspend `img.src` — **no backend endpoint exists** | decision D4; distinct from monitor power |
| Actual body | `rc-actual-wrap`, `rc-actual-img` | `<img src="/api/screen/stream.jpg?fps=&q=">` (MJPEG) | re-parented as-is in Phase 2 |
| RDP body | `rc-rdp-wrap`, `rc-frame`, `rc-cover`, `rc-msg` | iframe `src = RC_BASE + '/'`; existing cover fallback | disabled when relay offline (`rcProbe`) |
| Status row (new) | none yet | fed by existing state/probe results; frame-age measurement to be validated in Phase 4 | never shows fake "LIVE" |

### Detail drawers (`#drawer-zone`, opened by category chips)
| Panel | Existing IDs | Endpoint(s) | Note |
|---|---|---|---|
| `tab-dash` | `dash-play`, `release` | `/api/media`, `/api/releaseall` | Playback status + secondary Release All Inputs; quick cards moved to rails |
| `tab-kb` | `kbgrid`, `extrakg`, `mousegrid`, `rkfrom`, `rkto`, `rkadd`, `rkclear`, `rmfrom`, `rmto`, `rmadd`, `remaplist` | `/api/toggle`, `/api/mouse`, `/api/remap*` | keyboard rows scroll inside `.kbwrap`; remap list 2 s poll unchanged |
| `tab-media` | `dz`, `dzfile`, `loop`, `pickfiles`, `medialist`; advanced: `pscmd`, `runps`, `progname`, `progargs`, `runprog` | upload XHR, `/api/play`, `/api/delete`, `/api/fs/download`; `POST /api/run` | commands only on explicit click; no auto-run on panel open |
| `tab-proc` | `src-rtss`, `src-ab`, `src-nv`, `launch-rtss`, `launch-ab`, `osdbtn`, `perf-live`, `perf-updated`, `freeze-perf`; charts `c-fps`, `m-fps`, `m-fps-meta`, `m-ft`, `m-fps-api`, `c-gpu`, `m-gpu-util`, `m-gpu-meta`, `m-gpu-name`, `m-gpu-temp`, `c-cpu`, `m-cpu-util`, `m-cpu-meta`, `m-cpu-name`, `m-cpu-temp`, `c-ram`, `m-ram-util`, `m-ram-meta`, `m-ram-used`, `m-ram-total`; processes `psearch`, `pgui`, `prefresh`, `proc-live`, `proc-updated`, `freeze-proc`, `proc-tbl`, `proctbody` | 1 s `/api/perf`, 2 s `/api/procs`, `/api/monlaunch`, `/api/osd`, `/api/kill` | all charts, process table, confirms preserved |
| `tab-files` | `fsroot`, `fspath`, `fsgo`, `fsq`, `fsgo2`, `fsbmarks`, `fsmkdir`, `fsnewfile`, `fsuppick`, `fsupinput`, `fsclipbar`, `fslist`, `fssearchres` | `/api/fs/*` | full-width lower workspace; long paths wrap/truncate; backend path checks remain a known gap (not changed here) |
| `tab-tools` | `pm-edit`, `pm-logs`, `pm-token` | `/api/fs/open`, `/api/fs/preview` | **Maintenance only** after removal; `pm-token` should be masked by default (D5) |
| `tab-remote` | `rc-act-bar` (`act-type-in`, `act-type-btn`, 7 `[data-hk]` buttons), `rc-rdp-desc`, `rc-url` | `/api/rc/key` | text-inject + hotkeys + RDP explainer live here; mode/preset/relay controls live in the viewer toolbar; the viewer itself is never in this panel |

### Overlays / assets (unchanged)
`modal`, `modaltitle`, `msave`, `mclose`, `modalbody` (+ dynamic `modaltext`), `toasts`, and all 29 `i-*` sprite symbols keep their current markup and placement.

## 3. Viewer persistence rules

- `#viewer-dock` is a sibling of `#drawer-zone`, outside every `#tab-*` section. Category chips toggle only the drawer panels.
- Both wraps are re-parented into the dock in Phase 2 with IDs and handler bindings intact. `setRcMode()` keeps toggling visibility only.
- Stream initialization and relay probing move from "Remote tab opened" (`rcOnTab`) to dock mount/first activation. One-shot auto-relay-start (`rcAutoTried`) and the single `rcTimer` keep their creation-once semantics. No second polling loop.
- `rcMode`, `actPreset`, `actInteract` are page-level variables — unaffected by category switching. The iframe is not reloaded by tab switches; only `Reload view` calls `rcLoadFrame(true)`.

## 4. Fallback / empty states

| Service | State | Presentation |
|---|---|---|
| Actual screen | no stream yet | placeholder in dock "Stream idle — select a preset / reconnect"; retry control in toolbar |
| Actual screen | stream stalled or errored | keep last frame visible; overlay STALE / DISCONNECTED with last frame time; honest — no unmeasured "LIVE" |
| RDP relay | offline | reuse `#rc-cover` / `#rc-msg` message and Start relay hint |
| RDP relay | starting | pill text "starting relay…" (existing) |
| RDP relay | guacd / rdpwrap unavailable | preserve existing pill tail strings from `/health` |
| Monitor powered off | `screenOff` true | viewer stays mounted; `#screenstate` shows OFF; Screen On reachable in header |
| Victim feed (`?src=victim`) | n/a | no UI entry point; removed from scope |
| Process/Perf panels hidden | n/a | existing polls may keep running unchanged in Phase 2; no new intervals |

## 5. Safety controls summary

1. **Release All** — header `#release-top` (primary), dash `#release`, viewer toolbar `#act-release`. All three preserved.
2. **Screen Off / Screen On** — header safety cluster with `#screenstate`; physical monitor state never removes the viewer or the controls.
3. **Connection status** — header pill (portal liveness); viewer status row (stream/capture); RDP pill (relay).
4. **Pause / resume viewing** — optional Phase 4 toolbar control, frontend-only (suspend/restore `img.src`); no backend claim; distinct from Screen Off (D4).
5. **Pending requests** — Phase 5: disable only the control whose request is in flight; show success only after a successful backend response.

## 6. Out of scope — remove, do not re-home

These existing controls get **no container** in the target layout and must be deleted/disabled from the portal in a separate remediation step (not part of Phase 1):

| Feature | Existing IDs | Endpoint / backend | Why |
|---|---|---|---|
| Live keystrokes | `kl-start`, `kl-stop`, `kl-state`, `kl-clear`, `kl-count`, `klog`, `kautoscroll` | `/api/keylog/*` → launches `stealthkeylogger\payload\keylogger.exe`; 700 ms tail poll | covert keystroke capture |
| DuplexSpy C2 | `ds-start`, `ds-stop`, `ds-folder` | `/api/run` (DuplexSpyCS.exe), `/api/fs/open` | remote C2 server |
| Autostart & Launchers | `as-run`, `as-out` | `/api/run` (PORTAL-AUTOSTART.bat) | hidden launchers / persistence trigger |
| Victim stream / C2 status | none in UI | `/api/screen/stream.jpg?src=victim`, `/api/dsp/victims`, DspBridge :5001 | remote "victim" screen relay |
| Hidden launchers | n/a | `PORTAL-HIDDEN.vbs`, `DUPLEX-HIDDEN.vbs`, `PLAY-HIDDEN.vbs`, `PORTAL-AUTOSTART.bat` | out of the UI scope; remove/disable in remediation |

Related cleanup in remediation: delete/purge `logs\keystrokes-live.jsonl` (~3.2 MB of captured keys already on disk) and `logs\keystrokes.log`; remove `/api/keylog/*` and `/api/dsp/victims` routes and the DspBridge startup thread. Not done in Phase 1.

## 7. Responsive layout documentation (target)

- **Desktop ≥1280 px:** grid `rail-left │ viewer-dock │ rail-right` with viewer dominant (`minmax(0, 1fr)`); rails have clamped widths and independent vertical scroll; `#drawer-zone` spans full width below when open. Viewer keeps intrinsic aspect ratio (`object-fit: contain`), never stretched, never zero-height.
- **Laptop 1000–1279 px:** narrower rails via CSS custom properties; control groups collapsible; viewer remains center/anchor.
- **Tablet ≤1000 px:** viewer spans the full width first; rails reflow beneath as two columns or collapsible cards; detail panels below. Header safety cluster (Release All, Screen On) stays visible.
- **Mobile ≤760 px:** single column; viewer first (sticky compact toolbar or compact mini-viewer while scrolling); category chips act as accordions; touch targets ≥44 px; no hover-only affordances; avoid nested scroll regions.
- CSS variables for rail widths, spacing, viewer aspect and breakpoints; `min-width: 0` on grid children; `clamp()` for fluid sizing. Existing dark palette, cards and icon sprite retained.
- Accessibility: visible focus states, keyboard-operable categories, `prefers-reduced-motion` respected. No overflow at 390/360 px; LAN chip must wrap or truncate instead of clipping (baseline shows clipping at 390×844).

## 8. Decisions requested before Phase 2+

| # | Decision | Recommendation |
|---|---|---|
| D1 | Screen Off/On home: header safety cluster vs viewer toolbar | **Header** (sticky, always reachable; state badge travels with them) |
| D2 | `tab-remote` content | `rc-act-bar` text/hotkeys + `rc-rdp-desc`/`rc-url` explainer in the drawer; mode/presets/interact/snap/fullscreen/release/relay cluster in the dock toolbar |
| D3 | Tools chip after removal | Keep as a minimal **Maintenance** panel (`pm-edit`, `pm-logs`, masked `pm-token`); approve removal of keylog/C2/autostart cards as remediation |
| D4 | Optional frontend-only "Pause viewer" control | Optional; if included, label viewer-local and distinct from monitor power |
| D5 | Mask token in `#lan-ip` and `#pm-token` | Approve display change in a later phase (do not show token by default) |
| D6 | Snapshot (`act-snap`) and FPS/quality labels | Snapshot needs a new backend single-frame route or the button should be removed; presets must show measured fps (~6.6) or be relabeled; `q` currently ignored |

## 9. Coverage check

- 184 IDs in `portal.html`: 29 `i-*` sprite symbols (unchanged) + 155 functional IDs.
- 143 functional IDs mapped to the containers above (header, left rail, right rail, viewer dock, drawers, overlays).
- 12 functional IDs are out-of-scope removal controls: 7 keylog (`kl-*`, `klog`, `kautoscroll`) + 3 DuplexSpy (`ds-*`) + 2 autostart (`as-run`, `as-out`).

## 10. Acceptance for this phase

- Every in-scope feature has a planned location. ✔
- Viewer is a global shell element, not a tab-only element. ✔
- No behavior or endpoint change. ✔
- Out-of-scope covert components have no planned location and are listed for removal. ✔
- Phase 2 code work remains gated on removal/disablement of those components and owner approval of decisions D1–D6.
