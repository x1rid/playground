# PLAYGROUND — MASTER IMPLEMENTATION PROMPT
## Granular, evidence-driven, phase-gated rebuild and integration plan

**Target:** Existing Playground Windows control portal  
**Primary source file supplied:** `portal(1).html` (the uploaded 2,211-line HTML file)  
**Implementation style:** Preserve the current application; improve it incrementally  
**Execution rule:** One phase per approval. Do not silently continue.

---

# 0. ROLE AND OBJECTIVE

You are the senior engineer responsible for improving an existing Windows-based Playground portal.

Your job is to:
1. Inspect the actual project before changing it.
2. Preserve every working feature.
3. Improve remote screen viewing and input control.
4. Add robust emergency-stop and restoration behavior.
5. Add real authentication and authorization.
6. Reduce unnecessary polling and streaming overhead.
7. Make the live viewer persist while navigating the portal.
8. Simplify the interface by removing redundant text and visual clutter.
9. Add a compact action history and useful diagnostics.
10. Prove changes with tests instead of claiming that they work.

This is an existing application, not a blank-slate project.

**Do not rewrite it from scratch. Do not migrate frameworks. Do not replace working functionality merely because another implementation looks cleaner.**

The final product should feel like a small, fast control cockpit:
- The live screen gets the most visual space.
- Important controls are close to the screen.
- Routine actions need little or no reading.
- Advanced controls are tucked away until needed.
- The application gives clear feedback without explaining itself repeatedly.

---

# 1. NON-NEGOTIABLE RULES

These rules apply to every phase.

## 1.1 No hallucinated code or APIs

- Read the real source code before making implementation claims.
- Never invent backend routes, request fields, response fields, configuration keys, command-line flags, file paths, or dependencies.
- Before using an API, locate its backend handler and verify its exact method, parameters, response, permissions, and error behavior.
- If a backend file is missing, say that it is missing. Do not create an imaginary replacement based on frontend naming.
- If documentation disagrees with the checked-out source, the checked-out source wins. Record the discrepancy.
- Mark every important finding as one of:
  - **Verified:** directly confirmed in source or by a test.
  - **Observed:** present in the frontend, but the backend has not yet been verified.
  - **Assumption:** not yet proven.
  - **Blocked:** cannot be established with the available files or environment.

## 1.2 One phase at a time

- Complete only the current phase.
- Do not start the next phase automatically.
- At the end of a phase, stop and provide the phase report format defined in Section 5.
- Wait for explicit approval before continuing.
- If a phase discovers a blocker, stop at that blocker. Do not invent a workaround.
- If the user asks for multiple phases in one go, complete only the requested phases and report any uncompleted work honestly.

## 1.3 Protect existing functionality

- Do not delete, rename, or repurpose existing DOM IDs without proving that every reference and event handler has been migrated.
- Do not remove or rename existing backend routes as part of a UI cleanup.
- Do not remove current controls merely because they are rarely used.
- Do not change the behavior of an existing button without documenting the old behavior and the replacement.
- Do not replace the existing remote-control path until the alternative has passed the comparison gate.
- Keep an inventory of all existing features and map each one to its final location.
- Any feature that cannot be preserved must be explicitly reported; never silently omit it.

## 1.4 Keep the architecture small

- Prefer the current HTML/CSS/JavaScript structure and existing backend language.
- Do not add React, Vue, Svelte, Electron, Docker, Firebase, databases, or a new framework unless the repository proves that it is necessary and the user approves.
- Do not add dependencies for tasks that can be completed with the current stack.
- Do not duplicate an existing service or create multiple competing screen-streaming engines.
- Build small adapters around existing services instead of scattering new implementation details throughout the portal.

## 1.5 No covert monitoring or hidden control

This application can perform powerful actions on a Windows machine. Implement it only for a machine and user session the operator owns or is explicitly authorized to administer.

- Keep screen sharing and remote input visibly indicated.
- Require an authenticated, authorized session before remote input is accepted.
- Keep collection-related features conspicuous and explicitly opt-in.
- Do not add stealth capture, hidden monitoring, credential capture, evasion, covert persistence, or undisclosed data transfer.
- Do not automatically start collection features.
- Do not expand keylogging or C2 collection capabilities.
- A user must be able to see when collection is active and stop it.
- Never store passwords, tokens, clipboard contents, captured keystrokes, or private screen contents in the ordinary activity timeline.

---

# 2. REPOSITORY STRATEGY — WHICH PROJECTS TO USE

Do not clone every project and combine them. Evaluate the following in the order below.

## 2.1 First candidate: `tembo/voxl`

Repository: https://github.com/tembo/voxl

**Role:** Primary candidate for replacing the existing Actual Screen MJPEG stream with a browser-embedded desktop stream.

Why it is worth testing:
- Rust-based desktop-streaming host.
- Windows 10+ support.
- Windows capture uses DXGI Desktop Duplication.
- Windows input uses SendInput.
- H.264 stream decoded in the browser through WebCodecs.
- Supports dynamic resolution and browser-based interaction.
- Includes authentication options and host/origin restrictions.
- MIT source license.

Important limitations and conditions:
- Voxl uses H.264 over WebSocket + WebCodecs. It is **not WebRTC**.
- Its current Windows encoder path uses CPU x264; do not claim GPU/NVENC encoding.
- Its README explains that TCP/WebSocket can suffer head-of-line blocking on lossy connections, whereas WebRTC can skip ahead.
- Its README states that the x264 dependency is GPL-2.0 and that a distributed voxl binary, or an application bundling that binary, is distributed under GPL terms.
- Do not bundle or redistribute a binary until the dependency/license consequences have been reviewed.
- Windows capture must run in the intended interactive user session. Verify the exact execution context in a real test.
- WebCodecs requires an appropriate secure context (HTTPS or localhost). Do not assume plain HTTP from another LAN device will work.
- Do not disable authentication or allow all origins to make integration easier.
- Do not expose a separate unauthenticated Voxl port to the LAN.

Use the project's source only after:
1. Checking out a pinned commit.
2. Reading its LICENSE and dependency notices.
3. Building it independently on the actual Windows host.
4. Testing actual capture, input, audio, monitor power behavior, and resolution changes.
5. Measuring CPU, memory, FPS, latency, bandwidth, and recovery.
6. Creating a narrow integration adapter rather than copying the entire application UI.

Reference documentation:
- https://github.com/tembo/voxl
- https://github.com/tembo/voxl/blob/main/README.md
- https://github.com/tembo/voxl/blob/main/SECURITY.md

## 2.2 Keep Apache Guacamole as the RDP fallback

Repository: https://github.com/apache/guacamole-client

**Role:** Preserve the current Virtual Desktop / RDP capability.

- Keep the current RDP mode working during all early phases.
- Investigate `guacamole-common-js` for direct integration if it provides a cleaner viewer than the existing iframe.
- Do not replace the current RDP relay with an invented endpoint.
- Preserve the current relay lifecycle and health behavior unless the backend proves a different implementation is required.
- Guacamole is Apache-2.0 licensed; still retain required notices if code is reused.

Reference:
- https://github.com/apache/guacamole-client
- https://guacamole.apache.org/api-documentation/

## 2.3 WebRTC reference only: `Fabi-SPL/remote-desktop`

Repository: https://github.com/Fabi-SPL/remote-desktop

**Role:** Research reference for a native Windows WebRTC path, not a production drop-in.

Useful areas to study:
- DXGI capture.
- NVENC experiment.
- WebRTC video transport.
- Input messages over RTCDataChannel.
- Capture and encode timing.
- The newer GStreamer host path.

Do not use it as the production base without a separate review. Its own README describes it as a working prototype, reports that its current measured stream did not meet its latency target, says the GStreamer host is unfinished, says there is no authentication, and says there are no tests.

Never expose its unauthenticated server to the network. If it is ever evaluated, isolate it on loopback or a tightly controlled test network and add authentication before any real integration.

License shown by the repository: Apache-2.0. Preserve notices if any code is reused.

Reference:
- https://github.com/Fabi-SPL/remote-desktop
- https://github.com/Fabi-SPL/remote-desktop/blob/main/README.md

## 2.4 Architecture reference only: `PabloDeGroot/ModernInteractiveTransmission`

Repository: https://github.com/PabloDeGroot/ModernInteractiveTransmission

**Role:** Reference for a Windows native capture → hardware encode → WebRTC architecture.

Useful ideas to inspect:
- DXGI/D3D11 capture.
- NVENC with software fallback.
- WebRTC data-channel input.
- Separating host and browser viewer.
- Native code outside the browser rendering path.

Do not copy the entire system into Playground. Its documented architecture depends on Firebase signaling, Firebase Auth, Cloudflare TURN configuration, and an Electron host. Its README also identifies hardcoded room/user configuration. Do not introduce those services into Playground unless a separate approved design proves they are required.

Verify the current repository license before reusing any code. If there is no clear license, treat it as reference material only.

Reference:
- https://github.com/PabloDeGroot/ModernInteractiveTransmission

## 2.5 Optional research-only candidate: `spygg/QtRemoteDesktop`

Repository: https://github.com/spygg/QtRemoteDesktop

It advertises browser-based Windows control and several video pipelines, including WebRTC, FFmpeg/MSE, and JPEG. Its README advertises authentication, but also documents a default `admin/admin` login.

Do not deploy it as-is. Do not assume its advertised capabilities are verified on this machine. It has a small public footprint. Use it only as an optional comparison candidate if Voxl does not meet the requirements.

Before any test:
- Inspect all authentication and default-credential behavior.
- Replace default credentials.
- Verify every security-sensitive route.
- Check license and third-party dependencies.
- Test Windows session behavior and display-off behavior.

Reference:
- https://github.com/spygg/QtRemoteDesktop

## 2.6 Decision rule

Do not select a transport because its name sounds more modern.

Compare:
- Existing MJPEG implementation.
- Voxl WebSocket + WebCodecs.
- WebRTC only if the user-approved prototype can be tested safely.
- Current Guacamole/RDP mode as a distinct fallback.

Use the best measured fit for the actual PC and network.

Expected initial recommendation:
- Prototype Voxl first for browser embedding.
- Retain current Actual Screen MJPEG as rollback until the new viewer passes tests.
- Retain Guacamole/RDP as the Virtual Desktop mode.
- Evaluate WebRTC only if the real test shows Voxl's TCP behavior or CPU encoding is inadequate.

A gaming-grade native alternative such as Sunshine + Moonlight may be a better fit for a separate native client, but it is not a direct drop-in browser widget. Do not introduce it into the portal unless the user asks for a non-browser option.

---

# 3. EXISTING PLAYGROUND BASELINE — PRESERVE THIS

The uploaded `portal(1).html` contains approximately 2,211 lines and 148 KB. Use the actual current project files as the final authority; this inventory is a guide for auditing, not a substitute for source inspection.

## 3.1 Header and global controls

Preserve:
- Playground branding.
- Server online/offline status.
- LAN address display.
- Visible collection indicator when collection is active.
- Physical monitor status.
- `Screen Off` and `Screen On`.
- `Release All`.
- `Quit`.
- All existing navigation tabs.

Observed important IDs:
- `hdr-status`
- `hdr-stat-txt`
- `lan-chip`
- `lan-ip`
- `rec-indicator`
- `rec-ind-text`
- `hdr-power`
- `screenstate`
- `screenoff`
- `screenon`
- `release-top`
- `quit`
- `tabnav`

## 3.2 Persistent live-screen viewer

Preserve:
- Actual Screen / Session 1 mode.
- Virtual Desktop / RDP mode.
- Actual Screen Readability preset: 12 FPS, quality 92.
- Actual Screen Gaming preset: 30 FPS, quality 45.
- Interactive ON/OFF.
- Release Keys.
- Snapshot.
- Fullscreen.
- Actual stream status and stale-frame reporting.
- Retry stream.
- RDP relay status and health probe.
- Start relay.
- Reload view.
- Open in new tab.
- RDP resolution presets and custom resolution.
- Current last-frame behavior when a connection becomes stale.

Observed important IDs:
- `viewer-dock`
- `rc-view-state`
- `rc-view-age`
- `rc-status`
- `rc-st-session`
- `rc-st-link`
- `rc-st-frame`
- `rc-st-preset`
- `rc-st-interact`
- `vd-play`
- `screen-note`
- `rc-mode-actual`
- `rc-mode-rdp`
- `act-mode-read`
- `act-mode-game`
- `act-interact`
- `act-release`
- `act-snap`
- `act-full`
- `rc-rdp-pill`
- `rc-start`
- `rc-reload`
- `rc-open`
- `rc-res`
- `rc-res-custom`
- `rc-res-w`
- `rc-res-h`
- `rc-res-apply`
- `rc-stage`
- `rc-actual-wrap`
- `rc-actual-img`
- `rc-rdp-wrap`
- `rc-frame`
- `rc-cover`
- `rc-overlay`
- `rc-retry`

The existing actual-screen browser code consumes `/api/screen/stream.jpg` and currently has a ReadableStream/MJPEG parser with an image-element fallback. Read the actual implementation before changing it.

## 3.3 Left rail

Preserve:
- All Keyboard control.
- All Mouse control.
- Quick keyboard buttons.
- Link to the full keyboard and mouse section.
- Show Desktop.
- Task View.
- Lock Screen.
- Sign Out.
- Sleep.
- Restart.
- Shut Down.

Observed important IDs:
- `rail-left`
- `tile-allkb`
- `tile-allms`
- `open-kb-detail`
- `act-desktop`
- `act-taskbar`
- `act-lock`
- `act-logout`
- `act-sleep`
- `act-restart`
- `act-shutdown`

## 3.4 Right rail

Preserve:
- Compact system summary.
- Link to full process and monitoring section.
- Active media summary.
- Stop playback.
- Volume slider.
- Volume up/down.
- Mute and mute state.

Observed important IDs:
- `rail-right`
- `rail-system`
- `open-monitor-detail`
- `rail-playback`
- `dash-play`
- `stopmedia`
- `vol`
- `volnum`
- `voldown`
- `volup`
- `mute`
- `mutestate`

## 3.5 Dashboard

Preserve all existing summary information, volume controls, desktop/power actions, and Release All Inputs action. Do not duplicate the live viewer inside the dashboard if the persistent viewer is already present.

## 3.6 Keyboard and mouse

Preserve:
- Full virtual keyboard.
- Extra media and browser keys.
- Mouse left/right/middle buttons.
- Mouse wheel and move controls.
- Key remapping.
- Mouse remapping.
- Clear remaps.
- Held-input visual state.
- Release All.

Observed important IDs:
- `tab-kb`
- `kb-detail`
- `kbgrid`
- `extrakg`
- `quickkb`
- `mousegrid`
- `rkfrom`
- `rkto`
- `rkadd`
- `rkclear`
- `rmfrom`
- `rmto`
- `rmadd`
- `remaplist`
- `release`

## 3.7 Media and commands

Preserve:
- Drag-and-drop upload.
- File picker upload.
- Upload progress and errors.
- Loop playback.
- Media listing.
- Preview.
- Playback.
- Download.
- Delete with confirmation.
- Stop playback.
- PowerShell runner.
- Program launcher.

Observed important IDs:
- `tab-media`
- `media-drawer`
- `dz`
- `dzfile`
- `loop`
- `pickfiles`
- `upload-list`
- `medialist`
- `cmd-advanced`
- `pscmd`
- `runps`
- `ps-result`
- `progname`
- `progargs`
- `runprog`
- `prog-result`

The command runner is privileged functionality. Preserve it only behind the authentication and authorization requirements in this prompt.

## 3.8 Processes and monitoring

Preserve:
- RTSS source status.
- Afterburner source status.
- NVIDIA/basic GPU source status.
- RTSS and Afterburner launch controls.
- OSD toggle.
- FPS, frame-time, GPU, CPU, and RAM data.
- History charts.
- Freeze/unfreeze monitoring.
- Process search.
- GUI-only filter.
- Refresh.
- Sortable columns.
- Freeze/unfreeze process list.
- Process termination and process-tree termination if present in the full source/backend.

Observed important IDs include:
- `tab-proc`
- `monitor-drawer`
- `src-rtss`
- `src-ab`
- `src-nv`
- `launch-rtss`
- `launch-ab`
- `osdbtn`
- `freeze-perf`
- `psearch`
- `pgui`
- `prefresh`
- `proc-live`
- `proc-updated`
- `freeze-proc`
- `proc-tbl`
- `proctbody`

## 3.9 File explorer

Preserve:
- Drive/root list.
- Current path navigation.
- Bookmarks.
- Search within folder.
- New folder.
- New file.
- Upload.
- Download.
- Preview.
- Edit and save supported text files.
- Copy.
- Cut/move.
- Paste.
- Open in Explorer.
- File and folder listing.

Observed important IDs include:
- `tab-files`
- `files-drawer`
- `fsroot`
- `fspath`
- `fsgo`
- `fsq`
- `fsgo2`
- `fsbmarks`
- `fsmkdir`
- `fsnewfile`
- `fsuppick`
- `fsupinput`
- `fsclipbar`
- `fslist`
- `fssearchres`
- `modal`
- `modalbody`
- `modaltext`
- `msave`
- `mclose`

## 3.10 Tools and maintenance

Preserve the existing visible maintenance and administrative functionality only under explicit authentication and appropriate consent:
- Keylogger status and start/stop controls, with existing clear opt-in.
- DuplexSpy C2 status and start/stop controls, with existing clear opt-in.
- Collection indicator.
- Portal maintenance shortcuts.
- Portal token display.
- Logs folder.
- Autostart/launcher administration.

Do not add stealth, hidden startup, silent collection, or new capture/exfiltration features. Do not expand keylogger or C2 capabilities. Do not remove the visible consent/collection state without a user-approved replacement that is at least as clear.

## 3.11 Remote input section

Preserve:
- Actual Screen Session 1 text input.
- Send Text.
- Existing hotkey buttons.
- RDP mode description/connection details where useful.
- The pinned viewer as the canonical place for stream and session selection.

Observed important IDs:
- `tab-remote`
- `rc-act-bar`
- `act-type-in`
- `act-type-btn`
- `rc-rdp-desc`
- `rc-url`

---

# 4. FRONTEND-OBSERVED ROUTE INVENTORY

These route names were observed in frontend code or prior inspection. They are **not proof that a backend implementation exists**.

Before changing any route:
1. Find its backend handler.
2. Verify method and authentication requirements.
3. Verify parameter validation.
4. Verify the response schema.
5. Verify error handling.
6. Add it to a route contract document.

Observed route families include:

```text
/api/state
/api/sys
/api/screen?state=
/api/screen/stream.jpg
/api/releaseall
/api/quit
/api/action?do=
/api/volume?level=
/api/volume?step=
/api/volume?mute=
/api/input?k=
/api/toggle?k=
/api/mouse?k=
/api/remap
/api/remapclear
/api/remaps
/api/media
/api/play
/api/stopmedia
/api/upload
/api/delete
/api/procs
/api/perf
/api/kill
/api/monlaunch
/api/osd
/api/fs/roots
/api/fs/list
/api/fs/search
/api/fs/download
/api/fs/preview
/api/fs/write
/api/fs/move
/api/fs/copy
/api/fs/mkdir
/api/fs/upload
/api/fs/open
/api/run
/api/keylog/live
/api/keylog/start
/api/keylog/stop
/api/keylog/clear
/api/rc/key
/api/rc/mouse
```

The RDP relay also appears to expose a separate `/health` endpoint and a browser view. Verify its actual host, port, security, and lifecycle in backend/relay source. Do not hardcode a guessed relay address.

---

# 5. HOW TO WORK AND REPORT

At the end of every phase, return a short report using exactly this structure:

```text
PHASE: [number and name]
STATUS: PASS / PARTIAL / BLOCKED

CHANGED:
- [actual files changed]

VERIFIED:
- [tests actually run and their results]

NOT VERIFIED:
- [anything not tested]

FUNCTIONS PRESERVED:
- [features checked]

RISKS / BLOCKERS:
- [only real issues]

NEXT:
- [the next phase name, but do not start it]
WAITING FOR APPROVAL.
```

Do not produce long essays after every phase. Keep explanations in code comments or a concise engineering note where needed.

Never say "implemented", "fixed", "secure", "works", or "tested" unless the code or test result supports the statement.

---

# 6. PHASED IMPLEMENTATION PLAN

## PHASE 00 — Workspace identification and read-only preflight

**Goal:** Establish what files actually exist.

Tasks:
1. Identify the project root.
2. Find the real portal HTML file.
3. Find the backend source.
4. Find the RDP relay source.
5. Find configuration files.
6. Find launch scripts and packaging files.
7. Find existing tests and build instructions.
8. Record the runtime language, server framework, and current process model.
9. Compare the workspace portal file with the supplied `portal(1).html`.
10. Report any mismatch.

Rules:
- Do not modify any file.
- Do not install dependencies.
- Do not assume the backend is Python merely because a Python relay is referenced.
- Do not assume the uploaded HTML is the entire application.

Deliverable: A concise file map and a list of missing components.

**Stop. Wait for approval.**

## PHASE 01 — Frontend feature inventory

**Goal:** Create a complete preservation checklist.

Tasks:
1. Extract every navigation tab.
2. Extract every visible button and input.
3. Extract every DOM ID.
4. Locate all event listeners and click handlers.
5. Locate all periodic timers.
6. Locate all localStorage/sessionStorage usage.
7. Locate all modals and toast notifications.
8. Locate all current responsive breakpoints.
9. Map each visible control to its JavaScript handler.
10. Mark any button that appears to have no handler.
11. Mark any handler whose backend contract is not yet verified.

Deliverable: `docs/feature-inventory.md` or an equivalent existing project document.

Do not redesign anything in this phase.

**Stop. Wait for approval.**

## PHASE 02 — Backend and relay inventory

**Goal:** Understand what the server actually does.

Tasks:
1. Find all backend route registrations.
2. Find the handler for every frontend-observed route.
3. Record HTTP method, input schema, output schema, and error behavior.
4. Record routes that change Windows state.
5. Record routes that read sensitive data.
6. Record routes that start a process or execute a command.
7. Record all filesystem path handling.
8. Record how screen capture is implemented.
9. Record how mouse and keyboard injection are implemented.
10. Record how screen power is controlled.
11. Record how the RDP relay is started and stopped.
12. Record which code runs as the interactive user and which code may run elevated.
13. Record all secrets, tokens, default passwords, and LAN binding behavior.
14. Identify routes with no authentication or authorization.

Deliverable: `docs/api-contracts.md` and a backend architecture summary.

Do not change server behavior yet.

**Stop. Wait for approval.**

## PHASE 03 — Baseline runtime and regression capture

**Goal:** Know what currently works before changing it.

Tasks:
1. Run the portal using the existing documented method.
2. Open it in the current supported browser.
3. Test each navigation tab.
4. Test each ordinary reversible action.
5. Test Release All.
6. Test screen on/off only on the owner's test machine and record the original state first.
7. Test Actual Screen streaming.
8. Test RDP mode.
9. Test Readability and Gaming presets.
10. Test snapshot and fullscreen.
11. Test keyboard and mouse controls.
12. Test media playback and upload with harmless sample files.
13. Test process monitoring and freeze controls.
14. Test file listing, preview, upload, and editing using a disposable test directory.
15. Test tool/maintenance sections without starting collection.
16. Record browser console errors and backend log errors.
17. Record the viewport size used.

Deliverable: A baseline test checklist with PASS/FAIL/NOT TESTED for every feature.

Do not "fix" baseline issues in this phase.

**Stop. Wait for approval.**

## PHASE 04 — Backup and change isolation

**Goal:** Make every later phase reversible.

Tasks:
1. Check `git status`.
2. If a Git repository exists, create a dedicated working branch.
3. Do not discard or overwrite the user's uncommitted changes.
4. If Git is unavailable, create a dated backup of all files that will be changed.
5. Record the current file hashes for key files.
6. Record the current launch/build procedure.
7. Create a rollback note.

Do not create unnecessary branches or duplicate entire dependencies.

Deliverable: A verified rollback point.

**Stop. Wait for approval.**

---

## PHASE 05 — Remote-streaming repository and license audit

**Goal:** Confirm the actual candidate source before using it.

Tasks:
1. Inspect the current upstream `tembo/voxl` repository.
2. Record the exact commit hash selected for evaluation.
3. Read its current README.
4. Read its LICENSE.
5. Read its SECURITY.md.
6. Inspect Windows-specific capture and input source.
7. Inspect the browser client and its WebSocket protocol.
8. Inspect authentication and token behavior.
9. Inspect its bind address, allowed host, and allowed origin behavior.
10. Inspect its Windows build dependencies.
11. Inspect the x264 license implications.
12. Record every dependency that would be bundled.
13. Determine whether its viewer can be embedded in the existing portal without leaking credentials.
14. Record anything that cannot be verified.

Do not copy files yet.

Deliverable: `docs/remote-engine-audit.md`.

**Stop. Wait for approval.**

## PHASE 06 — Build Voxl independently

**Goal:** Prove that the candidate works without involving Playground.

Tasks:
1. Clone the pinned Voxl commit into an isolated evaluation directory.
2. Do not place its files over the portal.
3. Follow its current Windows build instructions.
4. Record all required toolchains and versions.
5. Build the Windows binary.
6. Run it in the intended interactive user session.
7. Bind to loopback for the first test.
8. Keep authentication enabled.
9. Use a generated test password stored outside source control.
10. Test the supplied browser viewer on the same PC.
11. Test the viewer from a second authorized LAN device only after HTTPS and authentication are configured.
12. Confirm that a viewer cannot connect without authentication.
13. Confirm that an unapproved origin is rejected.
14. Confirm that the process can be stopped cleanly.
15. Record logs and errors.

Do not expose the candidate to the public internet.

Deliverable: A repeatable standalone test procedure and a PASS/FAIL result.

**Stop. Wait for approval.**

## PHASE 07 — Voxl feature compatibility test

**Goal:** Check that it can replace the existing Actual Screen capability.

Test individually:
1. Actual desktop capture.
2. Mouse movement.
3. Left, right, and middle click.
4. Mouse wheel.
5. Keyboard down/up.
6. Modifier combinations.
7. Unicode/text input if supported.
8. Resolution changes.
9. Multi-monitor behavior if needed.
10. Snapshot.
11. Audio only if it is already a required portal feature.
12. Physical monitor off/on behavior.
13. Lock screen visibility.
14. UAC/security desktop behavior.
15. Browser disconnect.
16. Host process crash.
17. Reconnect.
18. Screen resolution change while connected.
19. Browser tab hidden and restored.
20. Stream restart.

Do not claim a capability is supported based on a README alone. Test it.

Deliverable: A compatibility matrix showing existing feature → Voxl support → test result → workaround if verified.

**Stop. Wait for approval.**

## PHASE 08 — Performance benchmark against current MJPEG

**Goal:** Make a measured engine decision.

Test the existing stream and Voxl under the same conditions:
- Same Windows PC.
- Same browser and browser version.
- Same display.
- Same resolution.
- Same network path.
- Comparable quality settings.
- Same workload.

Measure:
1. Average delivered FPS.
2. Frame-time consistency.
3. Input-to-visible-response latency.
4. CPU usage.
5. GPU usage.
6. Memory use.
7. Network bandwidth.
8. Time to first frame.
9. Time to recover after disconnect.
10. Performance during static desktop.
11. Performance during fast motion.
12. Performance while playing a game, if that is an actual intended workload.
13. Performance when the physical monitor is off.

Use browser/performance APIs or existing diagnostics where possible. If a measurement cannot be made accurately, label it unavailable rather than guessing.

Compare against the current portal's presets:
- Readability: 12 FPS, quality 92.
- Gaming: 30 FPS, quality 45.

Do not assume Voxl's published benchmark applies to this Windows machine. Its published figures are not a substitute for this test.

Decision gate:
- If Voxl performs acceptably and its license/distribution model is acceptable, it may proceed.
- If its CPU encoding is too expensive, stop and report the measured bottleneck.
- If TCP/WebSocket behavior is poor on the actual network, stop and report it.
- Do not automatically switch to a half-finished WebRTC prototype.
- A WebRTC alternative requires a separately approved experiment.

Deliverable: `docs/remote-engine-benchmark.md` and a recommendation.

**Stop. Wait for approval.**

## PHASE 09 — WebRTC alternative feasibility (only if needed)

Run this phase only if Phase 08 shows that Voxl is unsuitable or the user explicitly asks to compare WebRTC.

Tasks:
1. Re-read the current Fabi-SPL repository.
2. Pin a commit and verify Apache-2.0 notices.
3. Inspect the DXGI capture path.
4. Inspect the NVENC patch.
5. Inspect the WebRTC signaling path.
6. Inspect RTCDataChannel input handling.
7. Inspect authentication gaps.
8. Inspect ICE/STUN/TURN assumptions.
9. Inspect the GStreamer path separately from the aiortc path.
10. Build an isolated prototype only if dependencies are available.
11. Do not bind an unauthenticated test server to a LAN interface.
12. Do not deploy it into Playground.
13. Benchmark it using the Phase 08 test conditions.
14. Document all unimplemented or incomplete portions.

Do not use ModernInteractiveTransmission as a drop-in product. Its Firebase architecture and hardcoded room configuration are not automatically appropriate for this portal.

Deliverable: A WebRTC feasibility report and a go/no-go recommendation.

**Stop. Wait for approval.**

## PHASE 10 — Select the remote engine

**Goal:** Make one explicit architecture decision.

Choose one:
- Current MJPEG remains primary.
- Voxl becomes primary, with current MJPEG retained temporarily as rollback/fallback.
- A separately validated WebRTC implementation becomes primary.
- No replacement is justified.

Record:
1. Why the choice fits the tested PC.
2. Measured benefits.
3. Measured regressions.
4. Required dependencies.
5. License/distribution implications.
6. Security model.
7. Rollback method.

Do not run multiple production stream engines simultaneously unless a real fallback transition requires it.

Deliverable: `docs/remote-engine-decision.md`.

**Stop. Wait for approval.**

---

## PHASE 11 — Define one remote-engine adapter

**Goal:** Separate stream implementation from the portal UI.

Create a small adapter appropriate to the existing backend language.

The interface should expose only verified operations, such as:
- Start or connect.
- Stop or disconnect.
- Current health/state.
- Current stream mode.
- Current quality/FPS configuration.
- Enable or disable remote input.
- Send input through the selected engine.
- Release held input.
- Read available diagnostics.

Do not implement imagined operations. Adapt the interface to the real engine.

Rules:
- The UI must not need to know Voxl-specific protocol details.
- The existing MJPEG code must remain recoverable while the adapter is tested.
- RDP is a separate session mode, not an alias for the actual desktop stream.
- There must be one authoritative input path at a time.
- Do not allow both the old and new engine to inject the same input event.

Deliverable: Adapter interface and a mapping document.

**Stop. Wait for approval.**

## PHASE 12 — Remote-engine process lifecycle

**Goal:** Make the new engine start and stop predictably.

Tasks:
1. Add only the lifecycle code required by the selected engine.
2. Use a known executable path derived from the actual project configuration.
3. Do not hardcode a guessed install location.
4. Start it in the correct interactive Windows session.
5. Store the actual process identifier.
6. Prevent duplicate instances.
7. Confirm whether it is already running before launching.
8. Capture stdout/stderr or the engine's supported logs.
9. Detect unexpected exit.
10. Stop the exact owned process, not an unrelated process with the same name.
11. Wait for clean shutdown.
12. Provide a safe recovery path if shutdown fails.
13. Do not make the engine a hidden service unless the current product architecture explicitly requires it and the user approves.
14. Never use stealth startup.

Deliverable: Start/stop/status lifecycle with tests.

**Stop. Wait for approval.**

## PHASE 13 — Secure stream integration path

**Goal:** Connect the viewer without exposing another dangerous LAN service.

Tasks:
1. Decide whether the selected engine can run on loopback.
2. Prefer a same-origin backend proxy if it can safely support the engine's streaming protocol.
3. Verify WebSocket upgrade/proxy behavior if using Voxl.
4. Verify origin/host restrictions.
5. Keep engine authentication enabled.
6. Do not place long-lived secrets in HTML source.
7. Do not place secrets in localStorage.
8. Do not log query-string tokens or credentials.
9. Do not use wildcard origins.
10. Do not add an unauthenticated port-forward.
11. If same-origin proxying is not viable, propose the smallest safe architecture and stop for approval.

Do not disable engine authentication simply to make an iframe load.

Deliverable: A verified secure connection diagram and configuration.

**Stop. Wait for approval.**

## PHASE 14 — Viewer integration in read-only mode

**Goal:** Display the selected engine inside the existing persistent viewer before allowing input.

Tasks:
1. Use the existing `viewer-dock`.
2. Keep the RDP mode separate.
3. Load the new stream in a read-only test mode first.
4. Keep the existing MJPEG mode available as rollback.
5. Preserve viewer status indicators.
6. Preserve last-frame/stale state behavior.
7. Preserve retry behavior.
8. Preserve fullscreen.
9. Preserve snapshot if supported by the selected path.
10. Ensure the viewer does not create a duplicate stream after tab changes.
11. Ensure only the selected engine is active.
12. Ensure changing tabs does not destroy the active stream.
13. Test browser refresh and reconnect.
14. Test the second authorized LAN device.

Do not enable remote input in this phase.

Deliverable: Working read-only integrated viewer.

**Stop. Wait for approval.**

## PHASE 15 — Viewer scaling and display geometry

**Goal:** Keep coordinates and image sizing correct at all resolutions.

Tasks:
1. Use the actual stream dimensions.
2. Use the viewer's measured content rectangle.
3. Account for object-fit/letterboxing.
4. Account for browser zoom.
5. Account for Windows display scaling.
6. Account for remote resolution changes.
7. Account for fullscreen.
8. Account for resized browser windows.
9. Account for portrait layouts.
10. Avoid stretching the remote image.
11. Avoid sending mouse coordinates outside the actual image bounds.
12. Keep aspect ratio correct.
13. Test 1920×1080, 1600×900, 1366×768, 1280×720, and a portrait viewport.
14. Do not assume the browser CSS size equals the remote pixel size.

Deliverable: Coordinate/scaling tests and responsive viewer behavior.

**Stop. Wait for approval.**

## PHASE 16 — Remote input event model

**Goal:** Make input control reliable.

Tasks:
1. Define a single input-state model.
2. Track which keys are currently held.
3. Track which mouse buttons are currently held.
4. Map browser keyboard events consistently.
5. Prefer `KeyboardEvent.code` where supported by the chosen engine.
6. Handle key repeat without sending duplicate stuck-down state.
7. Handle modifier combinations in a stable order.
8. Handle mouse buttons.
9. Handle wheel input.
10. Handle touch input only if it is required and correctly mapped.
11. Use Pointer Events where appropriate.
12. Use pointer capture while dragging.
13. Handle pointer cancellation.
14. Handle pointer leaving the viewer.
15. Keep browser context-menu behavior intentional.
16. Do not prevent ordinary keyboard use when the viewer is not interactive.
17. Do not send input while Interactive is OFF.
18. Do not send input while the user is unauthenticated or unauthorized.

Deliverable: A documented input-state model and event tests.

**Stop. Wait for approval.**

## PHASE 17 — Input release and disconnect safeguards

**Goal:** Prevent stuck keys and mouse buttons.

Release all held input when:
1. The user clicks Release Keys.
2. The user clicks Release All.
3. Interactive mode is disabled.
4. The viewer is disconnected.
5. The selected session changes.
6. The browser tab is hidden, if appropriate to the product's behavior.
7. The browser window loses focus.
8. The pointer is cancelled.
9. The stream engine stops.
10. Authentication expires.
11. The portal is about to quit.
12. An input request fails in a way that leaves state uncertain.

Requirements:
- Use the backend's verified release operation.
- Release all inputs on the host, not just the browser's visual state.
- Clear local pressed-state visuals after confirmed release.
- If confirmation fails, show an error and retry through a bounded safe mechanism.
- Never claim release succeeded merely because the HTTP request was sent.
- Do not make repeated uncontrolled retries.

Deliverable: Verified release tests for normal use, blur, disconnect, and shutdown.

**Stop. Wait for approval.**

---

## PHASE 18 — Monitor power state correctness

**Goal:** Keep physical monitor power separate from stream state.

The portal already has `Screen Off`, `Screen On`, and an explanatory note that physical monitor power and screen capture are separate.

Tasks:
1. Verify the backend's exact monitor power implementation.
2. Verify how monitor state is read.
3. Verify whether the state is authoritative or merely the last requested state.
4. Verify whether the stream continues while the physical monitor is off.
5. Verify whether the stream becomes stale.
6. Verify behavior after monitor reconnect.
7. Verify behavior after sleep/resume.
8. Keep Screen On easily reachable as a recovery action.
9. Disable duplicate power requests while one is pending.
10. Never show ON/OFF as confirmed if the backend cannot confirm it.
11. Preserve the original state so that later restoration is possible.
12. Do not confuse physical display off with a privacy screen or stream mute.

Deliverable: Tested monitor-state behavior with accurate labels.

**Stop. Wait for approval.**

## PHASE 19 — Emergency Stop: input and playground actions

**Goal:** Add a reliable, clearly visible STOP ALL control.

Emergency Stop must:
1. Release all remote keyboard input.
2. Release all remote mouse buttons.
3. Disable further remote input until explicitly re-enabled.
4. Cancel active portal-owned playground sequences, if any exist.
5. Stop portal-owned media playback if it is part of the active playground.
6. Stop any active portal timer/automation sequence.
7. Preserve the live viewer in read-only mode if it remains healthy.
8. Provide a clear result showing which actions stopped and which failed.
9. Be available from the persistent header/viewer area.
10. Not require navigating to a different tab.

It must not:
- Shut down Windows.
- Restart Windows.
- Sign out.
- Kill arbitrary processes.
- Terminate unrelated applications.
- Stop the portal server unless the user separately chooses Quit.
- Pretend that irreversible actions can be undone.

Do not assume a playground-sequence scheduler exists. Search first. If none exists, do not invent one as part of this phase.

Deliverable: STOP ALL action with bounded, tested behavior.

**Stop. Wait for approval.**

## PHASE 20 — Emergency Stop: restoration journal

**Goal:** Restore only changes that Playground itself made and can safely identify.

Before the portal changes a reversible setting, record:
- Previous value.
- Requested value.
- Whether the change succeeded.
- Timestamp.
- Whether the portal still owns the change.

Candidate reversible state:
- Physical monitor power, if Playground changed it.
- Volume level, if Playground changed it.
- Mute state, if Playground changed it.
- Temporary key/mouse remaps, if Playground changed them.
- Active held input state.
- Portal-owned media playback.
- Portal-owned visual effects or automation, if implemented.

Rules:
1. Do not overwrite the user's original state with a default.
2. Do not restore a value that was never successfully read.
3. Do not restore settings changed independently by the user after Playground changed them, unless ownership can be proven.
4. Do not attempt to reverse sign-out, sleep, restart, shutdown, or other irreversible actions.
5. If state is unknown, report unknown; do not fabricate a restoration.
6. Persist only the minimum recovery data needed.
7. Clear journal entries after confirmed restoration.
8. Provide an explicit Restore button as a recovery option.

Deliverable: Tested restoration journal and recovery behavior.

**Stop. Wait for approval.**

---

## PHASE 21 — Portal authentication

**Goal:** Require a real authenticated session.

Tasks:
1. Inspect the existing token mechanism.
2. Determine whether it is authentication, a UI display value, or merely a launch token.
3. Do not treat a visible token file as sufficient security.
4. Design a local first-run bootstrap that does not use a hardcoded password.
5. Store password verifiers securely using an appropriate password-hashing method available to the current backend stack.
6. Use secure session cookies where the current server architecture supports them.
7. Set appropriate HttpOnly, SameSite, and Secure attributes when HTTPS is in use.
8. Add explicit logout.
9. Add session expiration.
10. Add session revocation.
11. Prevent unlimited login attempts.
12. Do not put the password in URLs.
13. Do not store long-lived passwords in frontend storage.
14. Do not print secrets in application logs.
15. Do not silently reuse a public/default password.

If the current backend cannot support a secure session model without a major architectural change, explain the limitation and stop for approval.

Deliverable: Authenticated portal access.

**Stop. Wait for approval.**

## PHASE 22 — API authorization

**Goal:** Protect every backend action, not just the home page.

Tasks:
1. Create an endpoint permission matrix.
2. Require authentication for every private endpoint.
3. Require authorization for every state-changing endpoint.
4. Protect process termination.
5. Protect PowerShell execution.
6. Protect program launching.
7. Protect filesystem writes and uploads.
8. Protect filesystem reads/downloads if they expose private files.
9. Protect remote input.
10. Protect monitor power actions.
11. Protect portal maintenance actions.
12. Protect RDP/stream lifecycle.
13. Protect collection controls.
14. Ensure read-only users cannot send remote input.
15. Reject malformed, unexpected, or missing parameters.
16. Validate types and length limits.
17. Use an explicit allowlist for permitted operations where possible.
18. Avoid shell-string concatenation for process execution.
19. Do not rely on frontend button visibility for authorization.

Deliverable: Route permission matrix and tested server-side enforcement.

**Stop. Wait for approval.**

## PHASE 23 — CSRF, origin, and network protection

**Goal:** Prevent untrusted websites and devices from issuing portal actions.

Tasks:
1. Inspect the current bind address.
2. Inspect LAN exposure.
3. Inspect all cross-origin behavior.
4. Add CSRF protection for state-changing requests where applicable.
5. Validate Origin/Host where supported by the server architecture.
6. Use strict CORS rather than wildcard access.
7. Keep the remote engine on loopback where feasible.
8. Use HTTPS for remote LAN access.
9. Do not claim that a self-signed certificate is equivalent to a trusted public certificate.
10. Add bounded request sizes.
11. Add request rate limits for sensitive actions.
12. Avoid detailed error messages that leak secrets or filesystem information.
13. Verify that unauthorized devices cannot control the machine.
14. Verify that session credentials cannot be reused after logout/revocation.

Deliverable: Security tests for LAN and browser-origin behavior.

**Stop. Wait for approval.**

---

## PHASE 24 — Polling inventory

**Goal:** Stop unnecessary background requests.

Tasks:
1. Enumerate every `setInterval`.
2. Enumerate every `setTimeout` used for recurring work.
3. Map each timer to the data it refreshes.
4. Record its current interval.
5. Record whether it runs while its tab is hidden.
6. Record whether it runs while the browser tab is hidden.
7. Record whether it runs while the server is offline.
8. Record whether multiple timers request the same data.
9. Identify requests that can overlap.
10. Identify requests that should be event-driven.
11. Identify timers for sensitive collection status.
12. Do not remove a polling loop until its replacement and tests exist.

Deliverable: `docs/polling-inventory.md`.

Do not optimize yet.

**Stop. Wait for approval.**

## PHASE 25 — Polling scheduler and backoff

**Goal:** Make background updates efficient.

Implement only changes justified by Phase 24.

Requirements:
1. Pause nonessential polling while the browser tab is hidden.
2. Poll process information only when its panel is active and expanded.
3. Poll media only when needed or at a slower verified interval.
4. Avoid duplicate requests.
5. Prevent overlapping calls for the same resource.
6. Use bounded exponential backoff when the server is offline.
7. Resume with a single refresh after reconnect.
8. Keep essential security/session checks active.
9. Keep the live viewer's health mechanism independent from ordinary tab navigation.
10. Preserve manual Refresh buttons.
11. Preserve Freeze/Unfreeze semantics.
12. Display actual last-successful-update time only where useful.
13. Do not show a fake LIVE indicator when data is stale.

Deliverable: Reduced request volume with no loss of necessary updates.

**Stop. Wait for approval.**

## PHASE 26 — Stream performance and recovery

**Goal:** Improve stream responsiveness without adding unnecessary machinery.

Tasks:
1. Confirm that only one primary stream is active.
2. Ensure old streams are aborted when switching engines.
3. Ensure a stale connection does not start unlimited reconnect loops.
4. Bound reconnect attempts.
5. Display actual connection state.
6. Display last successful frame age.
7. Display measured FPS only when it can be measured.
8. Display measured latency only when the measurement method is defined.
9. Adapt quality/FPS only when actual telemetry supports the decision.
10. Preserve manual Readability and Gaming presets.
11. Keep the last frame visible when appropriate, but clearly mark it stale.
12. Do not mistake a successful health endpoint for a successfully rendered stream.
13. Avoid hidden viewers consuming CPU or network in the background.
14. Test network interruption and recovery.

Deliverable: Stable streaming and accurate status.

**Stop. Wait for approval.**

---

## PHASE 27 — Persistent sticky viewer (desktop layout)

**Goal:** Keep the viewer visible while navigating and scrolling.

Tasks:
1. Keep a single `viewer-dock` instance.
2. Make it sticky below the actual header.
3. Measure the real header height instead of hardcoding a fixed number.
4. Ensure the sticky viewer does not cover header buttons.
5. Add compact/expanded viewer states.
6. In compact mode, preserve the actual screen preview.
7. Keep session selector available.
8. Keep connection status available.
9. Keep Interactive ON/OFF available.
10. Keep Screen Off/On reachable.
11. Keep Release All/STOP ALL reachable.
12. Keep Fullscreen reachable.
13. Ensure changing tabs never recreates the viewer DOM.
14. Ensure the stream does not restart on every tab switch.
15. Ensure rails do not overlap the sticky viewer.
16. Ensure sticky behavior works when the header wraps onto multiple lines.
17. Ensure browser zoom does not break the layout.

Do not introduce a floating draggable window until the sticky layout is correct.

Deliverable: Persistent viewer at desktop and laptop resolutions.

**Stop. Wait for approval.**

## PHASE 28 — Responsive viewer and control layout

**Goal:** Keep the interface usable at different resolutions.

Test at minimum:
- 1920×1080
- 1600×900
- 1366×768
- 1280×720
- 1024×768
- 768×1024
- 390×844

Tasks:
1. Keep the viewer central on wide displays.
2. Put controls into compact side rails when space allows.
3. Collapse rails into expandable groups at smaller widths.
4. Avoid horizontal page overflow.
5. Avoid clipping the viewer toolbar.
6. Keep primary controls at usable touch sizes on mobile.
7. Allow keyboard layouts to scroll horizontally inside their own container.
8. Ensure tables scroll within their own wrappers.
9. Keep modals inside the viewport.
10. Keep toasts readable.
11. Ensure the header and navigation remain usable.
12. Preserve all actions even if they are moved into collapsed sections.

Deliverable: Responsive test results.

**Stop. Wait for approval.**

## PHASE 29 — UI decluttering and density pass

**Goal:** Remove AI-generated-looking verbosity and visual clutter without deleting capability.

Design rules:
- No explanatory paragraph below every button.
- Use short labels.
- Use tooltips for details.
- Remove repeated descriptions.
- Remove duplicate controls.
- Remove decorative cards that contain only a sentence.
- Group related controls.
- Collapse advanced options by default.
- Keep destructive actions visually distinct.
- Use status only when it helps the operator make a decision.
- Do not add unnecessary badges, headings, subtitles, or decorative metrics.
- Keep the live desktop as the main focus.

Suggested navigation grouping:
- Dashboard
- Input
- Media
- System
- Files
- Tools

This is only a proposed grouping. Preserve every tab's features. Do not rename or remove tabs until the feature mapping and all handlers are proven.

Keep these visible without searching:
- Connection state.
- Actual/RDP session selector.
- Interactive state.
- Monitor power state.
- Emergency Stop.
- Release All.

Keep advanced controls available but collapsed:
- PowerShell.
- Program Launcher.
- Detailed process table.
- File editing.
- Maintenance settings.
- Other rarely used configuration.

Do not add new features during this phase.

Deliverable: Compact UI with a verified before/after feature map.

**Stop. Wait for approval.**

---

## PHASE 30 — Activity timeline

**Goal:** Show a compact history of operator actions and system results.

Log only metadata such as:
- Timestamp.
- Action category.
- Target category (for example, display, media, process, or remote session).
- Success/failure.
- Short error code or safe summary.
- Session identifier if appropriate.

Do not log:
- Passwords.
- Tokens.
- Keystroke contents.
- Clipboard content.
- Screen content.
- Microphone/audio content.
- File contents.
- Raw PowerShell output unless a separately approved diagnostic log explicitly requires it.

Requirements:
1. Use a bounded history.
2. Allow clearing history.
3. Avoid unbounded log growth.
4. Avoid logging secrets.
5. Do not treat a request being sent as a successful action.
6. Mark uncertain outcomes as uncertain.
7. Keep the timeline compact and optionally collapsed.
8. Do not add a database unless the current storage system cannot meet the requirement.

Deliverable: Useful, privacy-preserving action timeline.

**Stop. Wait for approval.**

## PHASE 31 — Diagnostics panel

**Goal:** Make actual failures easy to diagnose without adding clutter.

Show only useful diagnostics:
- Portal connected/disconnected.
- Selected remote engine.
- Stream connected/stale/offline.
- Last successful frame age.
- Measured FPS, if available.
- Measured latency, if available.
- Active session.
- RDP relay health, when RDP is selected.
- Last error summary.
- Last successful update time for system monitoring.

Advanced diagnostics may include:
- Engine process PID.
- Port and bind address.
- Browser/transport capability.
- Recent safe error messages.
- Log-file location.

Do not expose secrets, access tokens, private paths, or captured content.

Deliverable: Compact diagnostics view with clear states.

**Stop. Wait for approval.**

## PHASE 32 — Full regression pass

**Goal:** Prove that the project still works after the changes.

Run the baseline tests from Phase 03 again.

Minimum checklist:
1. Portal starts normally.
2. Authentication works.
3. Unauthorized access fails.
4. Logout invalidates the session.
5. Dashboard loads.
6. Keyboard controls still work.
7. Mouse controls still work.
8. Input remaps still work.
9. Release All still works.
10. Emergency Stop works.
11. Restoration works only for known portal-owned changes.
12. Screen Off works.
13. Screen On works.
14. Stream remains visible while scrolling.
15. Stream survives tab switches.
16. Stream recovers after interruption.
17. RDP mode still works.
18. RDP resolution controls still work.
19. Snapshot works.
20. Fullscreen works.
21. Interactive OFF blocks input.
22. Input releases on disconnect.
23. Media upload works.
24. Media playback works.
25. Media loop works.
26. Media stop works.
27. Process monitoring works.
28. Freeze/unfreeze works.
29. File navigation works.
30. File upload/download works.
31. Preview/edit/save works for supported files.
32. Copy/cut/paste works.
33. PowerShell and program launcher preserve their intended authorized behavior.
34. Collection features remain visibly opt-in and stoppable.
35. RDP and stream authentication remain enabled.
36. Browser console has no new uncaught errors.
37. Backend log has no new unhandled exceptions.
38. Responsive layouts pass at all target resolutions.

Do not mark a test as passed if it was not actually performed.

Deliverable: A final regression matrix with PASS/FAIL/NOT TESTED.

**Stop. Wait for approval.**

## PHASE 33 — Packaging, startup, and rollback

**Goal:** Ensure changes work in the real launch environment.

Tasks:
1. Inspect how the existing portal is packaged.
2. Inspect whether the UI is served from disk or compiled into an executable fallback.
3. Inspect the actual autostart mechanism.
4. Preserve the current launch method.
5. Add only required runtime dependencies.
6. Record versions and licenses.
7. Ensure the remote engine starts in the intended user session.
8. Ensure it does not start twice.
9. Ensure it stops cleanly when the portal is stopped, if it is portal-owned.
10. Ensure a crash does not leave a stale process or stuck input.
11. Verify the app can roll back to the previous stream engine.
12. Verify the portal starts if the optional engine is missing.
13. Do not silently install or update third-party binaries.
14. Do not package a binary with unresolved license obligations.

Deliverable: Updated packaging/startup instructions and a tested rollback path.

**Stop. Wait for approval.**

## PHASE 34 — Final acceptance and handoff

**Goal:** Deliver a verified result, not a speculative redesign.

Provide:
1. Short summary of completed changes.
2. Files changed.
3. Remote engine selected and why.
4. GitHub source repositories and pinned commits used.
5. License/dependency notices.
6. Features preserved.
7. Tests passed.
8. Tests not run.
9. Known limitations.
10. Rollback instructions.
11. Any remaining security risks.

Do not produce a long marketing-style explanation.

Do not claim that the portal is production-secure solely because authentication was added. List what was actually tested.

**Stop after the report.**

---

# 7. ACCEPTANCE CRITERIA

The project is not complete until all relevant criteria are verified.

## Remote viewing
- One persistent viewer.
- Viewer remains visible while scrolling.
- Switching tabs does not restart the stream.
- Actual Screen and RDP remain distinct modes.
- Accurate stale/offline states.
- Automatic recovery is bounded.
- Resolution and scaling are correct.

## Input
- Interactive OFF blocks remote input.
- Inputs are released on disconnect and focus loss.
- No stuck keys or mouse buttons in tested scenarios.
- Only one engine controls input at a time.
- Unauthorized sessions cannot inject input.

## Safety
- Emergency Stop is always accessible.
- Emergency Stop does not shut down Windows.
- Reversible state restoration uses recorded prior state.
- Unknown state is not guessed.
- Screen On remains reachable.
- Destructive actions still require appropriate confirmation.

## Security
- Authentication is enforced server-side.
- Authorization is enforced per route.
- Sensitive routes are not exposed without authentication.
- No hardcoded default password.
- No wildcard CORS/origin setting.
- Secrets do not appear in client source or logs.
- Remote engine is not exposed unauthenticated.
- Collection remains explicit, visible, and stoppable.

## Performance
- Polling is not duplicated.
- Hidden panels do not perform unnecessary work.
- Hidden browser tabs do not continue unnecessary polling.
- Stream metrics are measured rather than invented.
- The selected engine is supported by actual test results.

## UI
- Compact, minimal, dark control panel.
- Viewer is the visual center.
- No repeated explanatory paragraphs.
- Advanced options are collapsed.
- No functionality is removed during cleanup.
- Layout works at the specified resolutions.

---

# 8. FINAL INSTRUCTION TO THE AGENT

Start with **PHASE 00 only**.

Do not edit files during Phase 00.

Do not start Phase 01 until the user approves the Phase 00 report.

Never skip a phase because you believe it is obvious. Never make up missing code, test results, or capabilities. If something cannot be verified, say exactly what is missing.

The goal is not to write the most code. The goal is to make Playground reliable, secure, fast, minimal, and fully functional without losing what already works.
