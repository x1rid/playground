# Playground Portal — Phased AI-Agent Implementation Prompt

> **Purpose:** Refactor the existing `portal.html` into a responsive control-room layout with a persistent live remote-screen preview in the center and all existing controls arranged around it. This is an incremental implementation plan, not permission to rewrite the application from scratch.

## How the agent must work

You are modifying an existing, functioning Windows desktop-control web portal. The supplied `portal.html` is the source of truth.

Follow these rules throughout every phase:

1. **Inspect before editing.** Read the complete HTML, CSS, JavaScript, backend routes, and related files before changing anything. Trace each existing control to its event handler and API endpoint.
2. **Do not hallucinate APIs.** Never invent endpoint names, payload formats, backend capabilities, process names, paths, or dependencies. Search the project for the real implementation. If a capability is not present, report that fact and propose the smallest explicit backend change.
3. **Preserve functionality.** Do not delete, rename, silently disable, or visually orphan existing controls. Keep existing IDs, data attributes, API contracts, state behavior, and feature semantics unless a change is required and documented.
4. **Make small, reviewable changes.** Implement only the current phase. Stop after it, report files changed, explain what was verified, and wait for approval before starting the next phase.
5. **No speculative rewrites.** Do not replace the app framework, rewrite the backend, change libraries, or reorganize unrelated modules just to make the layout easier.
6. **Keep a feature inventory.** Maintain a checklist mapping every original feature/control to its new location and its original handler/API route. Update it as work progresses.
7. **Test after every phase.** Use the existing project test/build/run workflow. If no automated tests exist, perform the manual checks listed in the phase and report exactly what could not be tested.
8. **Protect the operator and machine.** The portal must be used only on machines and sessions the operator owns or is explicitly authorized to administer. No stealth, persistence intended to evade the owner, covert monitoring, credential capture, data exfiltration, or bypassing OS security. Any monitoring/capture function must be visibly indicated, opt-in, and easy to stop. Do not add destructive or irreversible playgrounds.
9. **Keep an emergency escape.** The visible `Release All` action must remain accessible. Do not remove or weaken the existing recovery mechanisms. Never make a playground lock the operator out of the machine.
10. **Be honest about limitations.** A browser cannot guarantee a live screen feed if the capture service, relay, browser permissions, or host session is unavailable. Display truthful connection and stale-frame states rather than fake “LIVE” indicators.

## Existing portal: known feature inventory

The current page is a dark-themed single-page portal with a sticky header, tabs, cards, and a remote-control tab. Preserve the feature set below unless project inspection shows a feature is obsolete; if so, explain and request approval before removing it.

### Global shell
- PLAYGROUND branding and status indicator.
- LAN address chip.
- `Release All` / `Release All Inputs`.
- `Quit` portal-server action.
- Tabs: Dashboard; Keyboard & Mouse; Media & Commands; Processes & Monitor; Files; Tools; Remote Control.
- Toast notifications, modal preview/editor, saved active tab, responsive styling.

### Dashboard
- All Keyboard lock and All Mouse lock.
- Volume slider, volume down/up, mute.
- Monitor Screen Off and Screen On.
- Show Desktop, Task View, Lock Screen, Sign Out, Sleep, Restart, Shut Down.
- Active playback status and Release All Inputs.

### Keyboard & Mouse
- Full keyboard layout and extra media/browser keys.
- Mouse buttons.
- Key remapping and mouse remapping.
- Clear remaps.
- Held-input visual state and global release behavior.

### Media & Commands
- Upload media by file picker and drag/drop.
- Loop playback, media file list, preview/playback, stop playback, download/delete where currently supported.
- PowerShell command runner.
- Program launcher with optional arguments.

### Processes & Monitor
- RTSS / Afterburner / GPU source status and launch actions.
- OSD toggle.
- FPS, GPU, CPU, RAM metrics and history charts.
- Freeze/unfreeze performance monitor.
- Process list, search, GUI-only filter, sorting, refresh, freeze/unfreeze.
- Process termination and process-tree termination. Preserve confirmation and error handling.

### Files
- Drive/root selector, path navigation, bookmarks, folder search.
- Create folder and file.
- Upload, download, preview, and edit supported text files.
- Copy/cut/paste, open folder in Explorer, modal save.
- Preserve path validation and ensure the backend enforces access boundaries.

### Tools
- Live keystroke-stream controls and display.
- DuplexSpy C2 controls.
- Portal maintenance: open admin folder, show token, open logs.
- Autostart launcher.
- **Safety requirement:** any keystroke collection or screen/audio capture must be conspicuous, explicitly authorized, opt-in, scoped to a test session, and stoppable. Never conceal collection or use it to capture passwords, private messages, or third-party activity. If existing implementation cannot meet this, do not expand it; flag it for an owner-approved safety redesign.

### Remote Control
- Actual Screen (Session 1) and Virtual Desktop (RDP) modes.
- Actual-screen stream with Readability (12 FPS) and Gaming (30 FPS) presets.
- Interactive ON/OFF.
- Release Keys, Snapshot, Fullscreen.
- Text input and shortcut buttons.
- Mouse move/click/wheel and keyboard interaction on the actual-screen preview.
- RDP relay status, Start relay, Reload view, Open in new tab, iframe/canvas view.
- Preserve the current backend endpoints and relay behavior after verifying them in the project.

### Existing implementation identifiers worth preserving
The current HTML uses IDs including (not limited to):
`tabnav`, `tab-dash`, `tab-kb`, `tab-media`, `tab-proc`, `tab-files`, `tab-tools`, `tab-remote`, `release-top`, `release`, `quit`, `rc-actual-img`, `rc-frame`, `rc-actual-wrap`, `rc-rdp-wrap`, `rc-mode-actual`, `rc-mode-rdp`, `act-mode-read`, `act-mode-game`, `act-interact`, `act-release`, `act-snap`, `act-full`, `act-type-in`, `act-type-btn`, `rc-start`, `rc-reload`, `rc-open`, `screenoff`, and `screenon`.

This list is not exhaustive. Build the complete inventory from the source and backend.

---

# Target experience

## Main layout concept

The portal should feel like a desktop playground control room:

- **Center:** a large, persistent live remote desktop/screen viewer. It is the visual anchor of the page.
- **Around the center:** compact control groups/panels for the existing playground and administration options.
- **Always visible:** the screen viewer remains present while switching categories or tabs. Do not make the operator navigate to a separate Remote Control tab just to see the screen.
- **Screen power control:** provide a clearly visible Screen Off / Screen On control near the viewer, with current state and feedback. Screen Off must not hide or remove the viewer UI. The operator must still be able to issue Screen On and use Release All.
- **Live feedback:** show connection state, capture state, active mode, FPS/quality preset, last frame time, and a clear stale/offline/error state.
- **Responsive:** the layout must adapt to desktop, laptop, tablet, and phone sizes without clipping controls or making the remote preview unusable.

## Suggested desktop arrangement

Use a CSS Grid-based control-room layout rather than fixed absolute positioning:

```text
┌──────────────────────────────────────────────────────────────────────┐
│ Header: brand · host/status · Release All · Screen On/Off · Quit    │
├───────────────────┬──────────────────────────────┬───────────────────┤
│ LEFT CONTROL RAIL │                              │ RIGHT CONTROL RAIL│
│                   │       LIVE REMOTE SCREEN     │                   │
│ Quick playground       │                              │ Audio / display   │
│ Keyboard & mouse  │     persistent at all times  │ Media controls    │
│ Desktop actions   │                              │ Process monitor   │
│ Shortcut pad      │                              │ Tools / status    │
│                   │                              │                   │
├───────────────────┴──────────────────────────────┴───────────────────┤
│ Expandable category drawer / full-width detailed panels              │
└──────────────────────────────────────────────────────────────────────┘
```

This is a conceptual layout, not a demand for these exact panel dimensions. Keep the center dominant. The rails may scroll independently if necessary, but the screen viewer must not be pushed out of view by long option lists.

## Suggested tablet arrangement

- Two-column layout where possible: remote viewer takes the full top row or a dominant left column; controls become compact cards below or beside it.
- Use collapsible groups for dense controls.
- Keep Release All and Screen On available without scrolling through a long list.

## Suggested phone arrangement

- Single-column layout.
- Remote viewer appears first and remains sticky or accessible through a compact persistent mini-viewer while scrolling.
- Controls become accordions or category chips below it.
- Avoid tiny desktop-style sidebars.
- Touch targets should be comfortably sized; do not rely on hover.

---

# Implementation phases

Run these phases **one at a time**. Do not jump ahead. After each phase, stop and request approval.

## Phase 0 — Repository reconnaissance and baseline

**Goal:** Understand the current application before changing it.

Tasks:
1. Identify the actual project root and all files involved in the portal, backend, remote relay, screen capture, and packaging.
2. Read the complete `portal.html`, not just the visible snippets.
3. Find every DOM ID, event listener, button handler, fetch/XHR call, API route, polling timer, state variable, and remote-view interaction.
4. Trace the frontend endpoints to their backend implementations. Record HTTP method, path, query/body parameters, response shape, and side effects.
5. Identify how the actual-screen stream is produced and whether it is an MJPEG stream, periodically refreshed image, or another transport. Do not assume.
6. Identify how the RDP iframe/relay works and what is required for it to start.
7. Identify existing CSS breakpoints and known layout limitations.
8. Run the current portal and record baseline behavior, console errors, network errors, and screenshots at available resolutions.
9. Produce a feature matrix: feature name → original control IDs → JS handler → endpoint/backend handler → current behavior → test method.
10. Identify security-sensitive functions and document their current visibility, authorization, and stop controls.

Deliverable:
- A concise architecture summary.
- A complete feature matrix.
- A list of risks, unknowns, and dependencies.
- A baseline test report.
- **No code changes in this phase.**

Acceptance:
- Every visible interactive control has been accounted for.
- No endpoint has been guessed.
- Existing baseline is documented.

## Phase 1 — Define the layout structure without changing behavior

**Goal:** Establish the new control-room information architecture.

Tasks:
1. Propose the DOM structure for the persistent viewer and surrounding control groups.
2. Decide which existing controls belong in the left rail, right rail, header, and expandable detail drawers.
3. Keep the existing tabs as category/navigation controls if useful, but change their behavior so they switch the detailed control area rather than removing the central viewer.
4. The viewer must be outside tab panels that are hidden when categories change.
5. Place global safety controls in a persistent header or viewer toolbar:
   - Release All.
   - Screen Off / Screen On.
   - Connection status.
   - Optional pause/resume viewing control, distinct from turning the physical monitor off.
6. Define how Actual Screen and Virtual Desktop (RDP) are switched without losing the viewer's persistent location.
7. Define a fallback/empty state for unavailable remote services.
8. Document the intended desktop, tablet, and mobile layouts.

Deliverable:
- A short layout plan and a mapping of all old controls to new containers.
- **No behavior or endpoint changes yet.**

Acceptance:
- Every feature has a planned location.
- The viewer is a global shell element, not a tab-only element.
- No feature is omitted from the map.

## Phase 2 — Create the persistent remote-viewer shell

**Goal:** Make the remote viewer permanently visible in the new layout.

Tasks:
1. Move or re-parent the existing actual-screen and RDP viewer elements into the persistent center region.
2. Preserve the current viewer element IDs where possible.
3. Preserve both viewing modes and their existing mode-switch logic.
4. Keep the actual-screen `<img>` stream behavior intact unless Phase 0 proves another transport is used.
5. Keep the RDP iframe and relay controls intact.
6. Ensure switching tabs/categories does not destroy, recreate, or blank the active viewer unnecessarily.
7. Ensure the viewer survives ordinary panel expansion/collapse and browser resizing.
8. Add a robust loading placeholder, offline state, stale-frame state, and error state. Do not display “LIVE” unless a recent frame/heartbeat confirms it.
9. Do not add a second polling loop if the existing one can be reused.
10. Avoid duplicate IDs. If an ID must change, update every reference and document it.

Acceptance:
- Viewer remains visible when every category is selected.
- Actual Screen and RDP modes both still work.
- No new duplicate network streams or runaway timers.
- Existing pointer/keyboard interactions still work in the authorized session.

## Phase 3 — Build the responsive control-room grid

**Goal:** Make the viewer dominant and arrange controls around it.

Tasks:
1. Replace the old page-level layout with CSS Grid/Flexbox regions.
2. Use `minmax(0, 1fr)`, `min-width: 0`, and appropriate overflow rules to prevent grid children from forcing horizontal overflow.
3. Use CSS custom properties for rail widths, spacing, viewer aspect ratio, and breakpoints.
4. Desktop: center viewer gets the largest share of width; rails remain usable and independently scrollable if needed.
5. Laptop: reduce rail widths and allow control groups to collapse.
6. Tablet: move one or both rails below the viewer or into drawers.
7. Mobile: single-column stacking, viewer first, touch-friendly controls, no clipped buttons.
8. Avoid fixed pixel heights that assume one screen resolution.
9. Use `clamp()` for fluid sizing where appropriate.
10. Preserve the existing dark visual language, colors, icon sprite, cards, and typography unless a small refinement improves clarity.
11. Add visible focus states and keyboard navigation.
12. Respect reduced-motion preferences.

Acceptance:
- No horizontal page overflow at tested viewport widths.
- No overlapping header, rails, viewer, or floating controls.
- Viewer scales proportionally and remains usable.
- Dense controls remain reachable.

## Phase 4 — Make the viewer truly persistent and operationally useful

**Goal:** Ensure the screen is useful while operating any playground category.

Tasks:
1. Keep the active viewer mounted while switching categories.
2. Ensure category switching does not reset actual/RDP mode, selected FPS preset, or interaction toggle.
3. Add a compact viewer toolbar for:
   - Actual Screen / Virtual Desktop.
   - Readability / Gaming preset.
   - Interactive ON/OFF.
   - Snapshot.
   - Fullscreen.
   - Release remote inputs.
4. Show a small status row:
   - Selected session/mode.
   - Relay/capture connection state.
   - Last successful frame timestamp or heartbeat.
   - Configured FPS preset.
   - Whether remote interaction is enabled.
5. If the viewer feed stops updating, show “STALE” or “DISCONNECTED” and the last frame time.
6. Do not hide a stale viewer automatically; keep the last frame visible with a clear overlay.
7. Avoid changing backend streaming semantics unless necessary and separately approved.
8. Verify the browser does not start multiple copies of the same stream after repeated tab switches.

Acceptance:
- The viewer stays in place and retains its state through category changes.
- Feed failures are obvious and recoverable.
- Existing remote controls still target the selected authorized session.

## Phase 5 — Add persistent Screen Off / Screen On controls

**Goal:** Make screen power control available at all times without hiding the remote UI.

Tasks:
1. Move the existing `screenoff` and `screenon` actions into the persistent header or viewer toolbar.
2. Keep the existing API contract after verifying it in the backend.
3. Display current monitor power state using the existing state-refresh mechanism.
4. When Screen Off is activated:
   - Keep the web portal and viewer region visible.
   - Keep Screen On and Release All accessible.
   - Explain that physical monitor power state and capture-stream availability are separate concepts.
   - Do not assume the capture service will continue returning frames after the monitor is powered off; show the actual observed state.
5. Screen On must be available as a recovery action at all times.
6. Prevent accidental repeated toggles while a request is pending.
7. Show request success/failure based on the backend response, not optimistic assumptions.
8. Add an optional confirmation only if required by the existing behavior or product owner; do not make recovery unnecessarily difficult.

Acceptance:
- Screen Off and Screen On are always reachable.
- Viewer remains mounted after either action.
- UI status reflects actual backend state.
- Release All remains accessible.

## Phase 6 — Re-home Dashboard controls without losing them

**Goal:** Place quick controls around the viewer while preserving all Dashboard actions.

Tasks:
1. Move Quick Input Locks into a compact “Input” group.
2. Move volume and mute into “Audio”.
3. Move Show Desktop, Task View, Lock Screen, Sign Out, Sleep, Restart, and Shut Down into “Desktop & Power”.
4. Keep Active Playback and Release All visible in an appropriate global/status area.
5. Preserve all IDs, handlers, confirmations, state painting, and API calls.
6. Visually distinguish reversible actions from disruptive actions.
7. Keep sign-out, sleep, restart, and shutdown behind explicit confirmation.
8. Do not add surprise auto-execution, timers, or chained actions.

Acceptance:
- All Dashboard controls still work.
- Dangerous power actions remain confirmed.
- The dashboard no longer competes visually with the central viewer.

## Phase 7 — Re-home Keyboard & Mouse controls

**Goal:** Make input controls compact and easy to access.

Tasks:
1. Put common input toggles and shortcuts in a quick-access rail.
2. Put the full keyboard, extra media/browser keys, mouse buttons, and remap editors in an expandable detailed panel.
3. Preserve the keyboard grid generation and key identifiers.
4. Preserve key/mouse held-state synchronization and global Release All behavior.
5. Preserve remap add/clear behavior and existing backend contracts.
6. Ensure long keyboard rows scroll within their own container rather than expanding the page.
7. Ensure pointer/touch controls have clear pressed/held/released states.
8. Never create a playground that permanently disables all local recovery input.

Acceptance:
- All key and mouse controls still function.
- Remap state survives UI category changes.
- Release All reliably clears all held inputs.

## Phase 8 — Re-home Media & Commands

**Goal:** Keep media and command tools accessible without crowding the viewer.

Tasks:
1. Put playback status and Stop Playback in a compact persistent or easily accessible group.
2. Put media upload/list/preview controls in an expandable Media drawer.
3. Preserve drag/drop and file picker uploads.
4. Preserve loop playback, media listing, preview, download, delete, and stop behavior.
5. Keep PowerShell Runner and Program Launcher in a separate advanced section.
6. Keep command execution visibly operator-initiated. Show the exact command/program being run and report the backend result.
7. Do not run commands automatically as a side effect of opening a panel or loading the page.
8. Do not broaden command execution permissions or bypass existing validation.

Acceptance:
- All media workflows still work.
- Commands only execute after an explicit operator action.
- Errors and upload progress are understandable.

## Phase 9 — Re-home Processes & Monitor

**Goal:** Keep system telemetry visible without overwhelming the control room.

Tasks:
1. Show a compact CPU/GPU/RAM/FPS summary in a rail or status strip.
2. Put full charts and process table in an expandable Monitor drawer.
3. Preserve source status, RTSS/Afterburner launch, OSD toggle, freeze/unfreeze, chart history, process search/filter/sort/refresh.
4. Preserve process termination and tree termination with confirmation.
5. Ensure frozen state remains frozen when the user changes categories.
6. Avoid excessive polling; reuse existing intervals and pause hidden expensive rendering only when safe.
7. Ensure canvases resize correctly using device pixel ratio and container dimensions.

Acceptance:
- Metrics update correctly.
- Freeze controls behave as before.
- Process actions remain explicit and confirmed.

## Phase 10 — Re-home Files

**Goal:** Make file management available without displacing the viewer.

Tasks:
1. Move the file explorer into an expandable full-width drawer or dedicated lower workspace.
2. Preserve roots, bookmarks, path navigation, folder search, create folder/file, upload, download, preview, edit/save, copy/cut/paste, and open-in-Explorer actions.
3. Preserve modal behavior and supported file types.
4. Ensure long paths and filenames wrap or truncate without breaking layout.
5. Confirm the backend enforces path normalization, traversal protection, and allowed-root restrictions. Do not rely on frontend checks alone.
6. Do not silently add arbitrary filesystem access.

Acceptance:
- All existing file workflows remain available.
- Layout handles long paths and large file lists.
- Backend security boundaries remain intact.

## Phase 11 — Re-home Tools and add visible consent boundaries

**Goal:** Make advanced tools organized, explicit, and safe.

Tasks:
1. Move maintenance and launcher actions into an Advanced Tools drawer.
2. Preserve portal maintenance, logs, token viewer, autostart, and relay controls as supported by the existing backend.
3. Clearly label any feature that collects input, screen, or audio data.
4. Require explicit operator opt-in before starting collection or capture.
5. Show a persistent recording/collection indicator while active.
6. Provide a prominent Stop action and verify it stops the relevant process/service.
7. Do not conceal the indicator, auto-start collection, capture passwords, or send captured content to an undisclosed destination.
8. Keep tokens and secrets out of ordinary status text, URLs, logs, and screenshots. Mask them by default.
9. If the existing keylogger/C2 implementation is covert, lacks clear consent, or cannot be reliably stopped, do not expand it. Report the issue and ask for owner approval to replace it with a transparent, session-scoped diagnostic tool.

Acceptance:
- Advanced tools remain discoverable.
- Monitoring/capture is visibly active only after explicit opt-in.
- Stop behavior is verified.
- No secret is exposed in the interface.

## Phase 12 — Add playground quality-of-life features (optional, safe, separate)

**Goal:** Improve usability without adding harmful behavior.

Only implement these after the core refactor is stable and approved. Keep each optional feature behind a separate toggle and do not make it run automatically.

Recommended ideas:
1. **Playground presets:** named groups of harmless, reversible effects; preview the actions in a preset before running it.
2. **One-click Undo / Restore:** reverse the last supported action or restore a saved baseline for volume, remaps, held inputs, and UI settings.
3. **Playground timeline:** local event history showing timestamp, action name, target session, result, and Undo availability. Do not record typed content or private screen contents.
4. **Safety countdown:** optional short countdown with Cancel for disruptive-but-reversible actions.
5. **Test Mode:** simulate the visual result in a preview without sending commands to the host.
6. **Scene builder:** arrange safe actions into a manually started sequence with a visible step list, per-step delay, Stop, and rollback.
7. **Random harmless effect:** choose only from a user-approved allowlist; never randomize power, file, process, or input-lock actions.
8. **Soundboard:** play selected media through the existing media system with a visible volume and Stop control.
9. **Status badges:** show which actions are active, which are temporary, and which can be undone.
10. **Keyboard shortcut legend:** show the available remote shortcuts and their current enabled/disabled state.
11. **Connection quality indicator:** latency, last frame age, and stream FPS where the backend can provide real measurements.
12. **Layout presets:** save compact, balanced, and wide control-room arrangements.
13. **Emergency restore strip:** always visible Release All, Screen On, Stop Playback, Stop Scene, and reconnect controls.
14. **Operator notes:** optional local notes for a playground session, without collecting target-user data.
15. **Preview-before-run:** show what a selected action will do and which machine/session it targets.

Do not implement fake system alerts that could cause panic, data loss, or mistaken emergency responses. Keep playgrounds clearly reversible and restricted to consenting participants and authorized test machines.

Acceptance:
- Each optional feature is separately toggleable.
- No feature starts automatically.
- Stop/Undo behavior is clear and tested.
- No harmful or covert capability is introduced.

## Phase 13 — Accessibility, responsive QA, and performance

**Goal:** Validate the complete experience across screen sizes and input methods.

Test at minimum:
- 1920×1080
- 1600×900
- 1366×768
- 1280×720
- 1024×768
- 768×1024
- 390×844
- 360×800

Tasks:
1. Check horizontal overflow, clipped content, sticky header behavior, and nested scrolling.
2. Check viewer aspect ratio, minimum usable size, and fullscreen behavior.
3. Check controls with mouse, keyboard, and touch.
4. Check visible focus, labels, contrast, and reduced motion.
5. Check long process names, file paths, and status text.
6. Check browser zoom at 80%, 100%, 125%, and 150%.
7. Check repeated navigation for duplicate streams, timers, event listeners, or memory leaks.
8. Check remote relay offline/reconnect behavior.
9. Check Screen Off/On state and recovery.
10. Check Release All from every category and while a remote interaction is in progress.
11. Check errors and slow network responses.
12. Confirm no feature has disappeared from the feature matrix.

Acceptance:
- No blocking layout defects at listed viewports.
- All existing features pass their regression checks.
- No console errors introduced by the refactor.
- Any known limitations are listed honestly.

## Phase 14 — Final regression, cleanup, and handoff

**Goal:** Deliver a stable, documented result.

Tasks:
1. Run the complete feature matrix.
2. Compare before/after behavior for every original feature.
3. Confirm all original API routes and payloads are preserved unless explicitly approved.
4. Remove only genuinely unused CSS/JS after proving it is unused.
5. Check for duplicate IDs, orphaned event handlers, stale timers, and redundant polling.
6. Confirm the remote viewer remains visible across all categories.
7. Confirm Screen Off/On and Release All remain persistently reachable.
8. Document changed files, key layout decisions, test results, known limitations, and rollback steps.
9. Provide before/after screenshots at desktop, laptop, tablet, and phone widths if the environment supports screenshots.
10. Do not claim a test passed unless it was actually run.

Final deliverables:
- Updated portal source.
- Any necessary, explicitly documented supporting changes.
- Updated feature matrix.
- Regression test report.
- Known limitations and rollback instructions.

---

# Global design and engineering requirements

## Layout behavior
- Prefer CSS Grid and Flexbox; do not position major panels with absolute coordinates.
- Use a clear hierarchy: persistent viewer first, quick controls second, detailed controls third.
- Keep global actions in one predictable place.
- Allow independent scrolling for dense rails and drawers.
- Avoid nested scroll areas where they make touch interaction confusing.
- Keep the viewer's intrinsic aspect ratio; use `object-fit: contain` for screen content unless the existing transport requires another approach.
- Never stretch the remote screen non-proportionally.
- Do not let the viewer collapse to zero height when a panel is expanded.

## Remote-view behavior
- Keep the actual-screen and RDP modes distinct and label the selected mode.
- Preserve Readability and Gaming presets and their existing values unless measured testing justifies a separately approved change.
- Do not claim a frame rate the client has not measured.
- Do not automatically enable interactive control after reconnect unless that is the existing, explicitly approved behavior.
- Provide a clear interactive ON/OFF state.
- Release held inputs on disconnect, mode switch, and explicit Release All where supported by the existing backend.
- Prevent pointer coordinates from being distorted by letterboxing or `object-fit: contain`; map clicks against the actual rendered image content, not merely the outer container.
- Keep fullscreen controls and keyboard focus behavior functional.

## Screen power behavior
- Physical monitor power state, screen capture availability, and browser viewer visibility are separate states.
- Never remove the viewer when the monitor is turned off.
- Screen On must remain accessible.
- If the feed becomes unavailable, show the last frame with a stale/offline overlay and a recovery hint.

## State and API behavior
- Reuse existing state refresh and polling functions where possible.
- Do not create duplicate polling loops during tab changes.
- Handle rejected fetches, non-2xx responses, malformed JSON, timeouts, and unavailable services.
- Disable only the control whose request is pending; do not freeze the whole portal.
- Show success only after a successful backend response.
- Preserve the existing backend as the source of truth for host state.

## Security and safety
- Assume the portal may be reachable over a LAN. Verify authentication/authorization and do not expose sensitive operations to unauthenticated clients.
- Do not expose tokens or secrets in the DOM, logs, URLs, or screenshots.
- Do not add stealth, hidden persistence, covert surveillance, credential capture, or exfiltration.
- Keep host actions explicit and operator initiated.
- Require confirmation for disruptive actions.
- Keep recovery controls available even when the viewer is offline.
- Do not add playground actions that damage files, disable security tools, lock out the owner, or impair system recovery.

---

# Required response format after each phase

When you finish a phase, respond with exactly these sections:

1. **Phase completed** — phase number and name.
2. **Files changed** — exact paths.
3. **What changed** — concise summary.
4. **Functionality preserved** — list the relevant feature-matrix rows verified.
5. **Tests run** — commands, viewport sizes, and manual checks actually performed.
6. **Not tested / blocked** — anything not verified and why.
7. **Risks or decisions needed** — only real issues, not guesses.
8. **Next phase** — name only; do not begin it until approval.

If a phase reveals that the existing backend cannot support a requested behavior, stop and explain the missing capability. Do not fake it in the frontend.

# Start now

Begin with **Phase 0 only**. Inspect the project and produce the architecture summary, complete feature matrix, risks/unknowns, and baseline test report. Make no code changes until I approve Phase 1.
