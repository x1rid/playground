# PLAYGROUND — RUNTIME QA REPORT

### Overall status
**PARTIAL** — Hardened isolated mock QA server (`127.0.0.1:15225`) passed all 10 hardening tests. Actual browser automation (Playwright) and disposable remote desktop streaming remain `UNVERIFIED`.

### Environment isolation
- **Development port:** `127.0.0.1:15225` (production `5225`/`5001` untouched)
- **Backend:** `C:\ADMIN\_dev\prankshow\tools\mock_server.py` (stopped cleanly after tests)
- **Temporary sandbox:** `C:\Users\RID\AppData\Local\Temp\pg_qa_mw_dy5qi` (isolated via `_safe_path()` canonical resolution)
- **Test mode indicator:** Every response includes HTTP header `X-Playground-Test-Mode: true` and JSON field `"mock": true`
- **Thread safety:** All `STATE` reads/writes protected by `STATE_LOCK = threading.Lock()`
- **Production isolation verification:** Confirmed `C:\ADMIN` was not modified, restarted, or targeted.

### Mock endpoints supported
- **GET:** `/`, `/index.html`, `/portal.html`, `/api/state`, `/api/sys`, `/api/perf`, `/api/procs`, `/api/media`, `/api/remaps`, `/api/fs/roots`, `/api/fs/list`, `/api/fs/preview`, `/api/keylog/live`, `/api/screen/stream` (`503`)
- **POST:** `/api/releaseall`, `/api/remap`, `/api/remapclear`, `/api/volume`, `/api/screen`, `/api/stopmedia`
- **Blocked (`403`):** `/api/keylog/start`, `/api/keylog/stop`, `/api/keylog/clear`, `/api/run`, `/api/quit`, `/api/action`, `/api/kill`, `/api/monlaunch`
- **Unknown `/api/*`:** Explicit `404` `{ "ok": false, "error": "endpoint_not_implemented", "mock": true }`

### Hardening test results (10/10 PASS)
1. Known GET `/api/state` → `200`, `mock: true`, `X-Playground-Test-Mode: true`
2. Unknown GET `/api/does-not-exist` → `404`, `ok: false`, `mock: true`
3. Known POST `/api/volume` → `200`, updated `volume=72`, `muted=true`
4. Unknown POST `/api/does-not-exist` → `404`, `ok: false`, `mock: true`
5. State persistence (volume/mute, screen power, release all, remap add/clear, stop media) → **PASS**
6. Concurrent state modifications (`20` parallel `POST /api/remap` across 10 workers) → **PASS** (`count=20`)
7. Filesystem path traversal (`C:\ADMIN`, `../../Windows/win.ini`) → **`403 path_outside_sandbox`**
8. Blocked sensitive operations (`/api/keylog/start`, `/api/run`, `/api/quit`, `/api/action`) → **`403 blocked_in_qa`**
9. Explicit `"mock": true` on all GET JSON endpoints → **PASS**
10. `/api/screen/stream` → **`503`**, `ok: false`, `mock: true`

### Feature classifications
| Feature | Classification | Evidence |
|---|---|---|
| Dashboard | MOCK VERIFIED | Stateful `/api/state`, `/api/perf`, `/api/media` tested |
| Navigation | STATIC ONLY | 5 primary groups + sub-tabs + `ps-tab` compat inspected statically |
| Actual Screen | UNVERIFIED | Mock returns `503`; requires disposable test desktop |
| Virtual Desktop | UNVERIFIED | Requires disposable RDP target |
| Release All | MOCK VERIFIED | Clears `keys` & `mouse` in `STATE` under `STATE_LOCK` |
| Remapping | MOCK VERIFIED | Stateful add/list/clear + 20x concurrency verified |
| Audio | MOCK VERIFIED | Stateful volume/mute verified |
| Monitor power | MOCK VERIFIED | Stateful screen on/off verified |
| CPU/GPU/RAM & FPS | MOCK VERIFIED | Returns `source: "simulated"`, `mock: true` |
| Processes | MOCK VERIFIED | Returns simulated process list with `mock: true` |
| Media | MOCK VERIFIED | Stateful stop media verified |
| Filesystem | MOCK VERIFIED | Sandboxed temp dir + traversal blocked (`403`) |
| Sensitive ops (keylog/run/quit/action/kill/monlaunch) | BLOCKED | Intentionally return `403 blocked_in_qa` |
| Responsive viewports | UNVERIFIED | Playwright/headless browser not installed |

### Modified / created files
- Updated: `C:\ADMIN\_dev\prankshow\tools\mock_server.py`
- Updated: `C:\ADMIN\_dev\prankshow\docs\runtime-qa-report.md`

### Production safety
- Confirmed: **production `C:\ADMIN` was not modified or used as a test target.**
