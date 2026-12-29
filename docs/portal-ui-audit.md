# Playground Portal UI/UX Audit (Phase 0)

**Workspace:** `C:\ADMIN\_dev\prankshow`  
**Production untouched:** `C:\ADMIN` (verified read-only)  
**Authoritative file:** `C:\ADMIN\_dev\prankshow\portal.html` (2,211 lines, 146,310 chars)

## 1. Key Finding vs Uploaded Reference
The development repo's `portal.html` **differs** from the uploaded `portal(2).html`:
- `novnc-frame`: **NOT present** in dev `portal.html`
- `rc-actual-img` / `rc-frame`: **Present** in dev `portal.html`
- Total literal `$id()` / `getElementById()` references: **172**
- Missing DOM references: **0** (all 172 resolve cleanly in the dev repo)
- Duplicate IDs: **`modaltext` (2)** — dynamically created in `fsEdit()` and `pm-token` handler; both reuse the same modal body sequentially.
- Total `/api/*` endpoints referenced: **42** (all preserved)

## 2. Remote-Desktop Architecture Decision
**Decision: Option B — Preserve the dev repo's Actual Screen (Session 1) + Virtual Desktop (RDP) viewer.**
- `Portal.cs`, `rc/server.py`, and `docs/api-contracts.md` actively implement `/api/screen/stream`, `/api/rc/key`, `/api/rc/mouse`, and RDP relay.
- Replacing it with `novnc-frame` inside `_dev\prankshow` would break existing dev backend contracts and create the exact dead-JS problem described in the prompt.
- Added a non-destructive **Compact / Expand** toggle for the persistent viewer dock so the session is preserved across navigation and resizing.

## 3. Feature Inventory
| Feature | Panel ID | Key API Dependencies | Condition |
|---|---|---|---|
| Dashboard | `tab-dash` | `/api/state`, `/api/releaseall`, `/api/perf`, `/api/media` | Functional; enhanced with 4-card operational overview |
| Remote Desktop | `viewer-dock` | `/api/screen/stream`, `/api/rc/key`, `/api/rc/mouse` | Functional; kept persistent across tabs |
| Keyboard & Mouse | `tab-kb` | `/api/input`, `/api/mouse`, `/api/remap`, `/api/remaps`, `/api/remapclear`, `/api/releaseall` | Functional; grouped under Control |
| Remote Control | `tab-remote` | `/api/action`, `/api/rc/key`, `/api/rc/mouse` | Functional; grouped under Control |
| Performance & Processes | `tab-proc` | `/api/perf`, `/api/procs`, `/api/kill`, `/api/monlaunch` | Functional; mapped to Monitor |
| Media & Commands | `tab-media` | `/api/media`, `/api/upload`, `/api/play`, `/api/stopmedia`, `/api/delete`, `/api/osd`, `/api/volume` | Functional; grouped under Media & Files |
| Files | `tab-files` | `/api/fs/roots`, `/api/fs/list`, `/api/fs/search`, `/api/fs/mkdir`, `/api/fs/write`, `/api/fs/upload`, `/api/fs/download`, `/api/fs/copy`, `/api/fs/move`, `/api/fs/open`, `/api/fs/preview` | Functional; grouped under Media & Files |
| Tools / Admin | `tab-tools` | `/api/run`, `/api/toggle`, `/api/sys`, `/api/quit`, `/api/keylog/*` | Functional; mapped to Admin |

## 4. API Inventory (42 endpoints preserved)
`/api/action`, `/api/delete`, `/api/fs/copy`, `/api/fs/download`, `/api/fs/list`, `/api/fs/mkdir`, `/api/fs/move`, `/api/fs/open`, `/api/fs/preview`, `/api/fs/roots`, `/api/fs/search`, `/api/fs/upload`, `/api/fs/write`, `/api/input`, `/api/keylog/clear`, `/api/keylog/live`, `/api/keylog/start`, `/api/keylog/stop`, `/api/kill`, `/api/media`, `/api/monlaunch`, `/api/mouse`, `/api/osd`, `/api/perf`, `/api/play`, `/api/procs`, `/api/quit`, `/api/rc/key`, `/api/rc/mouse`, `/api/releaseall`, `/api/remap`, `/api/remapclear`, `/api/remaps`, `/api/run`, `/api/screen`, `/api/screen/stream`, `/api/state`, `/api/stopmedia`, `/api/sys`, `/api/toggle`, `/api/upload`, `/api/volume`.

## 5. Planned Refinements (Dev Only)
1. Upgrade `:root` design tokens, contrast, focus indicators, and `prefers-reduced-motion`.
2. Clean two-layer header + **5 primary navigation destinations** (`Dashboard`, `Control`, `Monitor`, `Media & Files`, `Admin`) with sub-tab switching and backward-compatible `localStorage` (`ps-tab`).
3. Add **Compact / Expand** viewer toggle (`#vd-size-toggle`) keeping viewer sizing in CSS variables.
4. Remove strikethrough/dim inline styling on `#lan-ip`.
5. Keep all 42 API endpoints and all existing features untouched.
