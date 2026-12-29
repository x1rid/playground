# Playground — Phase 16.1.9 Authentication Remediation Report

### Overall Status
**PASS (loopback bypass & query-token auth removed in `Portal.cs`) / PARTIAL (session-bound CSRF token binding) / BLOCKED (VM runtime & handle-based fs containment)**

### Modified Files
- [Portal.cs](file:///C:/ADMIN/_dev/prankshow/Portal.cs) — removed `localPeer ||` loopback authentication bypass and retired `?t=...` query-string token authentication (`L449–L473`).

### Exact Changes
1. **Removed loopback bypass:** `authed` no longer grants automatic access when `peer == "::1"` or `peer.StartsWith("127.")`.
2. **Retired query-string credentials:** removed `tokParam = Query(path, "t")` and query-triggered `Set-Cookie`; only `X-Portal-Token` header or `HttpOnly; SameSite=Lax` `portal_t` cookie are accepted using constant-time `TokenEquals()`.
3. **Unauthenticated rejection:** all unauthenticated `/api/*` requests return HTTP `401` `{"ok":false,"error":"unauthorized"}`.

### Remaining Items (Documented Honestly)
| Item | Classification | Notes |
|---|---|---|
| Loopback auth bypass removal | **PASS (STATIC ONLY)** | Removed at `Portal.cs:L449–L473` |
| Query-token retirement | **PASS (STATIC ONLY)** | Removed at `Portal.cs:L449–L473` |
| Session-bound `X-CSRF-Token` + `Origin` validation | **PARTIAL** | Deferred to isolated VM auth cycle |
| Reparse-point / symlink / TOCTOU fs containment | **BLOCKED (VM)** | Requires `CreateFileW` + `GetFinalPathNameByHandleW` |
| Runtime negative tests | **BLOCKED (VM)** | `Portal.exe` intentionally not compiled or launched |

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified, inspected, compiled against, or executed.**
- Sibling project directories were not touched.
