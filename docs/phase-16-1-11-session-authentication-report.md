# Playground — Phase 16.1.11 Per-Session Authentication Architecture Report

### Overall Status
**PARTIAL** — Full listener & WebSocket inventory completed across `C:\ADMIN\_dev\prankshow`, and target per-session architecture documented. Existing `Portal.cs` retains a single global `authToken` (`LoadOrCreateToken` at `L3520`) with `Origin` + `X-CSRF-Token` validation and no loopback bypass / no query-string auth. Runtime compilation and session-registry VM tests remain **BLOCKED (VM)**.

### 1. Listener & WebSocket Inventory (Full Dev Workspace Scan)
| File | Primitive | Lines | Notes |
|---|---|---|---|
| `Portal.cs` | `TcpListener` | `L286, L289, L411` | Primary HTTP API listener; loopback bypass & `?t=` auth removed in Phase 16.1.9; `Origin` + `X-CSRF-Token` added in Phase 16.1.10 |
| `Portal.cs` / `Portal.Crypto.cs` | `TcpListener` (port `5001`) | `Portal.cs:L325,335`, `Portal.Crypto.cs:L9,181,186,215` | `DspBridge` secondary listener; disabled when `PLAYGROUND_SAFE_MODE=1` |
| `rc/server.py` | WebSocket | `L12, L21, L727, L728, L812` | Guacamole relay WebSocket server |

### 2. Target Session Data Model (Design for VM Cycle)
- **Recommended global-token strategy:** Option A — retain `authToken` strictly as a bootstrap credential for session establishment, never as a direct browser cookie credential.
- **Session registry entry:**
  - `SessionId` (32 random bytes, base64url, via `RNGCryptoServiceProvider` / `RandomNumberGenerator`)
  - `CsrfToken` (32 independent random bytes, bound to `SessionId`)
  - `CreatedUtc`, `ExpiresUtc`, `Revoked`
- **Lifecycle:** constant-time `TokenEquals()` check; expired/revoked sessions fail closed with `401`; rotation invalidates previous `SessionId` and `CsrfToken`; `portal_t` cookie uses `HttpOnly; SameSite=Lax` (`Secure` over HTTPS).

### 3. Remaining Limitations & Blockers
- Per-session registry implementation & unit tests: **PARTIAL / BLOCKED (VM)** (`Portal.exe` intentionally not compiled or launched on host).
- `rc/server.py` WebSocket auth parity review: **STATIC ONLY**.
- Filesystem reparse-point / symlink / TOCTOU containment: **BLOCKED (VM)**.

### 4. Production Safety
- Confirmed: **production `C:\ADMIN` was not modified, inspected, compiled against, or executed.**
- Sibling project directories were not touched.
