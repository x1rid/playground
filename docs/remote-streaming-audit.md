# Remote-Streaming Repository & License Audit (Phase 05)

**Audit date:** 2026-12-21  
**Workspace:** `C:\ADMIN\_dev\prankshow` (production `C:\ADMIN` kept read-only)

## 1. Comparison Table

| Candidate | Source URL | Pinned Commit SHA | Capture / Transport | Encoding | License | Local Build Status | Verdict |
|---|---|---|---|---|---|---|---|
| **Current Playground MJPEG** | `C:\ADMIN\Portal.cs` (`/api/screen/stream.jpg`) | Local baseline (`phase04-20261221-0300`) | GDI `CopyFromScreen(VirtualScreen)` / HTTP MJPEG | JPEG (CPU) | Project-owned | Built & running (`SetProcessDPIAware()`) | **Retain as primary for now** |
| **tembo/voxl** | https://github.com/tembo/voxl | `02d6bbc0aa933c8578194f30af9d97e98cc1f378` (verified local clone) | DXGI Desktop Duplication / WebSocket + WebCodecs | H.264 (`x264` via `vcpkg`) | **MIT** (source); `x264` is **GPL-2.0+** if linked/bundled | Blocked: missing `vcpkg` / `x264` (`VCPKG_ROOT` unset) | Best primary *future* candidate if `vcpkg`/`x264` + TLS are approved |
| **Fabi-SPL/remote-desktop** | https://github.com/Fabi-SPL/remote-desktop | `4f58a685e0dc0772ac0462a721e581ff4eb8e928` (verified via `git ls-remote`) | DXGI / WebRTC (`aiortc` / GStreamer) | H.264 / NVENC | Apache-2.0 (unverified locally; repo not cloned) | Not built (heavy native media stack) | Best WebRTC *alternative* if low-latency WAN is ever required |
| **PabloDeGroot/ModernInteractiveTransmission** | https://github.com/PabloDeGroot/ModernInteractiveTransmission | `0430480b9f280f47f2971a99b4cb760299868292` (verified via `git ls-remote`) | WebRTC + Firebase signaling | Browser/native | Unverified locally (repo not cloned) | Not built | **Reject**: Firebase dependency & hardcoded room architecture |
| **apache/guacamole-client** | https://github.com/apache/guacamole-client | Deployed via `C:\ADMIN\rc\server.py` (aiohttp + `guacd`) | RDP (`127.0.0.1:3389` via RDPWrap) / Guacamole WS | Guacamole protocol | Apache-2.0 | Existing secondary path | **Retain as RDP fallback** |

## 2. License & Dependency Compatibility Assessment
- **tembo/voxl (`02d6bbc0aa933c8578194f30af9d97e98cc1f378`):** Root `LICENSE` verified as **MIT License (Copyright (c) 2026 Tembo)**. However, `build.rs` links **`x264` from `vcpkg`**, which carries **GPL-2.0+ / commercial** licensing implications if redistributed. Keeping it out of production avoids GPL coupling.
- **Current MJPEG (`Portal.cs`):** Zero third-party streaming dependencies; runs purely on .NET Framework + Win32 GDI.
- **Guacamole RDP (`rc/server.py`):** Already isolated in `C:\ADMIN\rc\` as a separate process bridged over WebSocket.

## 3. Current Playground MJPEG — Strengths & Gaps
- **Strengths:** Zero external native dependencies, built and running inside `Portal.exe`, DPI-aware full-screen/taskbar capture (`SetProcessDPIAware()`), same-origin HTTP behind the portal token gate, clean loop exit on disconnect, proportional scaling in `portal.html`.
- **Gaps:** Higher bandwidth/CPU than hardware-encoded H.264, no audio/clipboard sync over the MJPEG stream, and browser LAN HTTP cannot use WebCodecs without TLS/HTTPS anyway.

## 4. Recommended Architecture
- **Primary (now):** Retain current **Playground MJPEG** (`/api/screen/stream.jpg`).
- **Best future upgrade candidate:** `tembo/voxl` (only if `vcpkg`/`x264` licensing and TLS/HTTPS for WebCodecs on LAN are explicitly approved).
- **Best alternative:** `Fabi-SPL/remote-desktop` (only if WebRTC is specifically required later).
- **Best RDP fallback:** Existing **Guacamole RDP relay** (`C:\ADMIN\rc\server.py`).
- **Rejected:** `PabloDeGroot/ModernInteractiveTransmission` (Firebase + hardcoded room model).
