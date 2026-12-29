# PLAYGROUND — BROWSER INTEGRATION & VISUAL REGRESSION QA REPORT (Phase 15)

### Environment
- **Workspace:** `C:\ADMIN\_dev\prankshow` (production `C:\ADMIN` untouched)
- **Browser:** Google Chrome headless (`--headless=new --disable-gpu --no-sandbox`)
- **Mock Server:** `C:\ADMIN\_dev\prankshow\tools\mock_server.py` bound to `127.0.0.1:15225` (stopped cleanly after capture)
- **Screenshots:** `C:\ADMIN\_dev\prankshow\artifacts\browser-qa\`

### Screenshots Captured (7/7)
| Viewport | File | Size | Result |
|---|---|---|---|
| Desktop `1920 × 1080` | `desktop-1920x1080.png` | `184,656` bytes | **PASS** |
| Laptop `1440 × 900` | `laptop-1440x900.png` | `168,119` bytes | **PASS** |
| Laptop `1366 × 768` | `laptop-1366x768.png` | `153,993` bytes | **PASS** |
| Small laptop `1280 × 720` | `small-laptop-1280x720.png` | `146,973` bytes | **PASS** |
| Tablet landscape `1024 × 768` | `tablet-landscape-1024x768.png` | `86,803` bytes | **PASS** |
| Tablet portrait `768 × 1024` | `tablet-portrait-768x1024.png` | `93,569` bytes | **PASS** |
| Mobile `390 × 844` | `mobile-390x844.png` | `75,355` bytes | **PASS (with minor overflow defect noted)** |

### Visual & Runtime Findings (from inspecting actual screenshots)
1. **Branding & Theme — PASS:** Pure black `#000000` background, neutral dark cards, crisp **PLAYGROUND PORTAL** header, and all 5 primary navigation tabs (`Dashboard`, `Control`, `Monitor`, `Media & Files`, `Admin`) render cleanly on desktop.
2. **Defect #1 (Mock vs Frontend Contract — `volume` scale):** Audio card displayed `5000%` because `portal.html` expects `volume` in `0.0–1.0` while `mock_server.py` returned integer `50`.
3. **Defect #2 (Hardcoded boot path):** Boot sequence calls `fsGo('C:\\ADMIN')`, which the sandboxed mock server correctly blocked with `403 path_outside_sandbox` (visible as a toast notification in both desktop and mobile screenshots).
4. **Defect #3 (Mobile `390 × 844` clipping):** `.vd-status`, `.vd-tools`, and the overlay message slightly clip on the right edge at `390px` width.
5. **Viewer error state — PASS:** When `/api/screen/stream` is unavailable (`503`), the viewer honestly displays `Actual Screen · disconnected`, `Screen stream disconnected`, and a `Retry stream` button.

### Test Classification Summary
| Area | Classification | Notes |
|---|---|---|
| Initial page load & black theme | **PASS** | Verified in real Chrome screenshots |
| Playground branding & 5 nav tabs | **PASS** | Verified in real Chrome screenshots |
| Viewer disconnected state | **MOCK VERIFIED** | Shows honest disconnected state + Retry button |
| Audio card rendering | **MOCK VERIFIED** | Found `5000%` scale mismatch between mock and UI |
| Filesystem boot sandbox | **MOCK VERIFIED** | Mock correctly blocked `C:\ADMIN` with `403` toast |
| Responsive layout (`1920–768`) | **PASS** | Screenshots captured and verified |
| Responsive layout (`390 × 844`) | **FAIL (minor)** | Horizontal clipping inside `.vd-status`/`.vd-tools` |
| Actual Screen / RDP live streaming | **UNVERIFIED** | Requires disposable remote desktop target |
| Physical keyboard/mouse injection | **UNVERIFIED** | Requires disposable test desktop |
| Admin destructive ops | **BLOCKED** | Intentionally return `403 blocked_in_qa` |

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified or used as a test target.**
