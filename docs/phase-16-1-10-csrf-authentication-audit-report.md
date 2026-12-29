# Playground — Phase 16.1.10 CSRF Protection & Authentication Audit Report

### Overall Status
**PARTIAL** — Loopback bypass & query-token auth removed, strict `Origin` + `X-CSRF-Token` check added for cookie-authenticated mutating requests in `Portal.cs`. However, `authToken` is still a **single global shared secret** (not a per-session table), and runtime VM verification has not been executed.

### Files Inspected & Modified
- **Modified:** [Portal.cs](file:///C:/ADMIN/_dev/prankshow/Portal.cs) — added `Origin` + `X-CSRF-Token` enforcement on cookie-authenticated `POST`/`PUT`/`PATCH`/`DELETE` requests immediately after the auth gate (`L465–L485`).
- **Created:** `docs/phase-16-1-10-csrf-authentication-audit-report.md`

### Existing Authentication Architecture
- **Token model:** Single global shared secret `authToken` loaded/created by `LoadOrCreateToken()` (`Portal.cs:L3520`).
- **Comparison:** Constant-time `TokenEquals()` (`Portal.cs:L3539`).
- **WebSocket:** No `Sec-WebSocket` / WebSocket upgrade handler found in `Portal.cs`.
- **Accepted credentials:** `X-Portal-Token` header or `portal_t` cookie (`HttpOnly; SameSite=Lax`). Loopback exemption (`localPeer`) and query-string (`?t=`) acceptance were removed in Phase 16.1.9.

### Remaining Architectural Limitations
1. **Per-session CSRF binding (`PARTIAL`):** Currently checks `X-CSRF-Token` with constant-time `TokenEquals` + exact `Origin == http(s)://Host`. True independent per-session CSRF tokens, expiration, rotation, and revocation require replacing the global `authToken` with a server-side session dictionary.
2. **Filesystem reparse-point / TOCTOU containment:** Remains **BLOCKED (VM)** (`Path.GetFullPath()` only).
3. **Runtime negative tests:** **BLOCKED (VM)** (`Portal.exe` intentionally not compiled or launched).

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified, inspected, compiled against, or executed.**
- Sibling project directories were not touched.
