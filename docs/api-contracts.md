# Playground Portal — API Contracts & Backend Inventory (Phase 02)

**Source of truth:** `C:\ADMIN\Portal.cs` (compiled to `C:\ADMIN\Portal.exe`) and `C:\ADMIN\rc\server.py`.  
**Frontend reference:** `C:\ADMIN\portal.html`.

## 1. Phase 01 Reconciliation (Automated Inspection)
- **DOM IDs in `portal.html`:** `233` total, `233` unique (`0` duplicates). Earlier category header sum of `195` was a prose-labeling mistake; the flat list contains all `233`.
- **`setInterval(` calls in `portal.html`:** `11` total across 8 lines (lines 1286, 1288, 2074, 2175, 2183, 2206, 2207 [3 calls], 2208 [2 calls]).
- **API routes:** `42` unique in `portal.html`, `47` unique in `Portal.cs`. `0` frontend routes are missing from the backend.
  - **5 backend-only routes:** `/api/dsp/victims`, `/api/fs/delete`, `/api/fs/rename`, `/api/fs/zip`, `/api/keylog/state`.

## 2. Backend Architecture Summary
- **Runtime:** C# / .NET Framework (`Portal.exe`), bound to `0.0.0.0:5225` by default (`Main(string[] args)`).
- **DPI awareness:** Calls `SetProcessDPIAware()` at startup (system-DPI-aware; not Per-Monitor-V2).
- **Process model:** Runs as a single server process serving `portal.html` and handling 47 `/api/*` routes. Spawns external helpers (`InputLock.exe`, `KeyBlock.exe`, `KeyRemap.exe`, `Overlay.exe`, `Player.exe`, `Restore.exe`, PowerShell, or user-launched programs) for host effects.
- **Screen capture:** `/api/screen/stream.jpg` streams `multipart/x-mixed-replace` MJPEG frames via `Graphics.CopyFromScreen(SystemInformation.VirtualScreen)` scaled to `maxW=1280, maxH=720`. Exits loop on client socket disconnect.

## 3. Authentication, Authorization & Network Boundaries
- **Token gate:** Non-loopback clients must supply the portal token (`C:\ADMIN\logs\portal-token.txt`). Loopback (`127.0.0.1` / `::1`) bypasses the token gate (`Portal.cs` lines ~411–436).
- **CORS:** No wildcard `Access-Control-Allow-Origin: *` emitted.
- **LAN binding:** Default bind is `0.0.0.0:5225`.

## 4. Verified Risks & Gaps (No Fixes Applied in Phase 02)
1. **Unrestricted filesystem paths (Verified):** `/api/fs/*` handlers accept caller-supplied paths directly without allowed-root allowlisting or `..` traversal rejection (previously probed: `C:\ADMIN\..\Windows` and `C:\Windows\win.ini` succeed on loopback).
2. **Loopback auth bypass (Verified):** Any local process on loopback can invoke all 47 `/api/*` routes without a token, including `/api/run`, `/api/kill`, and `/api/fs/*`.
3. **Arbitrary command/process execution (Verified):** `/api/run` executes PowerShell scripts and arbitrary executables by design for the operator portal.
4. **System-DPI-only capture (Verified):** `SetProcessDPIAware()` does not dynamically update for Per-Monitor-V2 DPI changes mid-session.
5. **RDP custom resolution (Verified):** `#rc-res` in `portal.html` resizes only `#rc-frame` CSS dimensions; it does not renegotiate the underlying RDP session resolution via `rc/server.py`.

## 5. RDP Relay (`C:\ADMIN\rc\server.py`)
- **Framework:** Python `aiohttp` + Guacamole WebSocket bridge (`/guacamole` -> `guacd` -> `127.0.0.1:3389` via RDPWrap).
- **Status endpoint:** `GET /health` returns JSON relay/guacd/rdpwrap/operator status.
- **Limits:** Enforces a 2-operator cap and view-only role.

## 6. Complete Backend Route List (47)
- **State / Sys / Perf / Procs:** `/api/state`, `/api/sys`, `/api/perf`, `/api/procs`, `/api/osd`, `/api/monlaunch`, `/api/kill`, `/api/quit`
- **Input / Power / Volume / Screen:** `/api/action`, `/api/toggle`, `/api/input`, `/api/mouse`, `/api/volume`, `/api/screen`, `/api/screen/stream.jpg`, `/api/releaseall`, `/api/remap`, `/api/remaps`, `/api/remapclear`
- **Remote Input (Session 1):** `/api/rc/key`, `/api/rc/mouse`
- **Media & Execution:** `/api/media`, `/api/play`, `/api/stopmedia`, `/api/upload`, `/api/delete`, `/api/run`
- **Filesystem (12):** `/api/fs/roots`, `/api/fs/list`, `/api/fs/search`, `/api/fs/preview`, `/api/fs/download`, `/api/fs/upload`, `/api/fs/mkdir`, `/api/fs/write`, `/api/fs/copy`, `/api/fs/move`, `/api/fs/open`, `/api/fs/delete` *(BE-only)*, `/api/fs/rename` *(BE-only)*, `/api/fs/zip` *(BE-only)*
- **Collection / C2 (5):** `/api/keylog/start`, `/api/keylog/stop`, `/api/keylog/live`, `/api/keylog/clear`, `/api/keylog/state` *(BE-only)*, `/api/dsp/victims` *(BE-only)*
