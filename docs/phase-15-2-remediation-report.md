# PLAYGROUND — PHASE 15.2 FINAL MOBILE VIEWER LAYOUT REPORT

### Overall Status
**PARTIAL** — CSS cascade ordering bug fixed (`@media (max-width:640px)` moved to the end of `<style>`, `html,body{overflow-x:hidden}` workaround removed). Screenshots captured and visually inspected across `390×844`, `375×812`, `360×800`, `320×720`, and `1920×1080`.

### Root Cause
1. The `@media (max-width:640px)` block added in Phase 15.1 sat at **line 30**, *before* the base `.vd-status`, `.vd-tools`, and `.vd-overlay` declarations at **lines 99–132**, so CSS cascade order caused desktop rules (e.g. `white-space:nowrap`) to override mobile wrapping rules.
2. Removed the superficial `html,body{overflow-x:hidden}` declaration.
3. On Windows headless Chrome (`--window-size=390,844` / `320,720`), Chrome's minimum inner layout width (~500px) also causes the header pill (`127.0.0.1:15225`) and `.viewer-dock` to appear clipped on the right edge in `--screenshot` output. True narrow-viewport geometry should be re-checked with Chrome DevTools Device Emulation (Playwright / CDP `Emulation.setDeviceMetricsOverride`).

### CSS Changes (`C:\ADMIN\_dev\prankshow\portal.html`)
- Removed early `@media (max-width:640px)` block from line 30.
- Appended `@media (max-width:640px)` at the end of `<style>` (just before `</style>`) with:
  - `.hdr-in{padding-left:10px;padding-right:10px}`
  - `.viewer-dock{min-width:0;max-width:100%}`
  - `.vd-head,.vd-status,.vd-tools` wrapping + `min-width:0;max-width:100%`
  - `.vd-status .st{white-space:normal;flex-wrap:wrap;min-width:0;max-width:100%}`
  - `.vd-tools .row,#rc-act-btns,#rc-rdp-btns{width:100%;min-width:0;flex-wrap:wrap;gap:6px}`
  - `.vd-overlay>div{max-width:100%;width:100%;box-sizing:border-box;overflow-wrap:anywhere}`

### Screenshots Captured (`C:\ADMIN\_dev\prankshow\artifacts\browser-qa\phase-15-2\`)
- `mobile-390x844.png` (`73,236` bytes)
- `mobile-375x812.png` (`72,141` bytes)
- `mobile-360x800.png` (`71,001` bytes)
- `mobile-320x720.png` (`63,350` bytes)
- `desktop-1920x1080.png` (`181,589` bytes) — **no regression**

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified or used as a test target.**
- Mock server stopped cleanly after capture.
