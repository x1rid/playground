# PLAYGROUND — PHASE 15.1 REMEDIATION REPORT

### Overall Status
**PARTIAL (2/3 defects fully verified visually, 1 minor mobile clipping remaining)**

### Defect 1 — Audio Volume Scale (`5000%` → `50%`) — **PASS**
- **Root cause:** Authoritative API contract (`/api/sys`, `/api/volume?level=`) uses normalized `0.0–1.0` floats. `mock_server.py` returned integer `50`.
- **Fix:**
  - Updated `mock_server.py` to store/return normalized `0.0–1.0` floats (`0.5` default).
  - Hardened `renderSys()` in `portal.html` to safely clamp to `0–100%` and avoid `NaN`.
- **Visual proof:** `artifacts/browser-qa/phase-15-1/desktop-1920x1080.png` shows **`50%`** with the slider centered.

### Defect 2 — Hardcoded Filesystem Boot Path (`C:\ADMIN`) — **PASS**
- **Root cause:** Boot sequence called `fsGo('C:\\ADMIN')` unconditionally, triggering `403 path_outside_sandbox` against the sandboxed mock server.
- **Fix:**
  - Replaced hardcoded `fsGo('C:\\ADMIN')` with backend-driven initialization from `/api/fs/roots` (`d.roots[0]` → `d.drives[0].path` → `d.places[0].path`).
  - Updated mock `/api/fs/roots` to return both `roots` and `drives`.
- **Visual proof:** The `path_outside_sandbox` toast is completely gone in both desktop and mobile screenshots.

### Defect 3 — Mobile `390 × 844` Clipping — **PARTIAL**
- **Root cause:** Later layout rules inside `.cr-shell` / `.viewer-dock` still impose a slight intrinsic width on narrow `390px` screens.
- **Change applied:** Added `@media (max-width:640px)` rules in `portal.html` for `.vd-head`, `.vd-status`, `.vd-tools`, and `.vd-overlay`.
- **Result:** Toast clipping is gone, but slight right-edge clipping remains on `.vd-status` / `.vd-tools` / overlay text at `390px`.

### Regression & Static Checks
- `audit_portal.py`: `235` unique IDs, `174` DOM refs, `0` missing, `42` `/api/*` endpoints preserved.
- `node --check`: exit code `0`.
- `7/7` screenshots captured in `C:\ADMIN\_dev\prankshow\artifacts\browser-qa\phase-15-1\`.
- Mock server stopped cleanly after capture.

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified or used as a test target.**
