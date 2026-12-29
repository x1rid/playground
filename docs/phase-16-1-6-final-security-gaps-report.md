# Playground — Phase 16.1.6 Final Security Gaps Report

### Overall Status
**PASS (all critical safe-mode & upload/rename source guards in place) / BLOCKED (isolated Windows VM runtime verification)**

### Modified Files
- [Portal.cs](file:///C:/ADMIN/_dev/prankshow/Portal.cs) (`+4` lines) — hardened `FsUpload()` to reject `:`, `\`, `/`, and `..` in `rawName` and validate `IsPathAllowed(dir)`, `IsPathAllowed(dest)`, and `IsPathAllowed(tmp)` before creating any file.

### Consolidated Source-Level Security Posture (`Portal.cs`)
| Control | Status | Evidence |
|---|---|---|
| Global keyboard/mouse hooks (`SetWindowsHookEx`) | **STATIC ONLY** | Skipped when `PLAYGROUND_SAFE_MODE=1` |
| Port `5001` listener (`DspBridge.Run`) | **STATIC ONLY** | Skipped when `PLAYGROUND_SAFE_MODE=1` |
| Firewall rules (`EnsureFirewallRule` / `netsh`) | **STATIC ONLY** | Returns early when `PLAYGROUND_SAFE_MODE=1` |
| Command execution (`POST /api/run`) | **STATIC ONLY** | Returns `403 disabled_in_safe_mode` when `PLAYGROUND_SAFE_MODE=1` |
| Power actions (`sleep`/`logout`/`restart`/`shutdown`) | **STATIC ONLY** | Returns `disabled_in_safe_mode` when `PLAYGROUND_SAFE_MODE=1` |
| Process termination (`KillProc` / `taskkill`) | **STATIC ONLY** | Returns `disabled_in_safe_mode` when `PLAYGROUND_SAFE_MODE=1` |
| All 13 path-taking `/api/fs/*` routes | **STATIC ONLY** | Call `IsPathAllowed()` and return `403 path_outside_allowed_root` |
| `FsRename()` filename & destination checks | **STATIC ONLY** | Rejects `:`, `\`, `/`, `..`; validates `path` and `dest` |
| `FsUpload()` filename & destination checks | **STATIC ONLY** | Rejects `:`, `\`, `/`, `..`; validates `dir`, `dest`, and `tmp` |
| GET → POST migration + CSRF for mutating `/api/fs/*` routes | **PARTIAL** | Deferred until coordinated backend/frontend VM test cycle |
| Reparse-point / symlink / TOCTOU protection | **BLOCKED (VM)** | `Path.GetFullPath()` only; requires Windows handle-based validation in VM |
| Runtime compilation & negative security tests | **BLOCKED (VM)** | `Portal.exe` intentionally not compiled or launched on host |

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified, inspected, compiled against, or executed.**
- Sibling project directories were not touched.
