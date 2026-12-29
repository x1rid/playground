# Playground — Phase 16.1.8 CSRF & Filesystem Containment Report

### Overall Status
**PARTIAL (complete source audit & compatibility matrix verified; session-bound CSRF token binding and handle-based Windows reparse-point containment documented for isolated VM implementation)**

### 1. Five-Route Frontend / Backend Compatibility Matrix
| Route | Backend Accepted Method | Frontend Caller (`portal.html`) | Frontend Method | Notes |
|---|---|---|---|---|
| `/api/fs/mkdir` | `POST` only (`405` otherwise) | `$id('fsmkdir').onclick` (`L1646`) | `POST` | Compatible (migrated in Phase 16.1.7) |
| `/api/fs/copy` | `POST` only (`405` otherwise) | `setClip` paste handler (`L1644`) | `POST` | Compatible (migrated in Phase 16.1.7) |
| `/api/fs/move` | `POST` only (`405` otherwise) | `setClip` paste handler (`L1644`) | `POST` | Compatible (migrated in Phase 16.1.7) |
| `/api/fs/rename` | `POST` only (`405` otherwise) | *No caller in `portal.html`* | N/A | Ready for `POST` callers |
| `/api/fs/delete` | `POST` only (`405` otherwise) | *No caller in `portal.html`* | N/A | Ready for `POST` callers |

### 2. Authentication & Real Loopback Bypass Found
- **Actual bypass location:** `Portal.cs:L463`:
  ```csharp
  bool authed = localPeer || (authToken.Length > 0 &&
      (TokenEquals(tokParam, authToken) ||
       TokenEquals(tokHeader, authToken) ||
       TokenEquals(tokCookie, authToken)));
  ```
- **Current token delivery:** `?t=<authToken>`, `X-Portal-Token` header, or `portal_t` cookie (`HttpOnly; SameSite=Lax`, set at `L469`).
- **Required hardening before real backend execution:**
  1. Remove `localPeer ||` so loopback requests must authenticate like non-loopback requests.
  2. Issue a cryptographically random per-session CSRF token (bound to `portal_t`, never placed in URLs or logs).
  3. Require `X-CSRF-Token` + matching `Origin` on all state-changing `POST`/`PUT`/`DELETE` routes.

### 3. Windows Filesystem Containment Design (Track B)
- **Current protection:** `IsPathAllowed()` uses `Path.GetFullPath()`, trailing separator boundary checking, and UNC rejection (`\\`). Wired into all 13 path-taking `/api/fs/*` routes, plus filename validation (`:`, `\`, `/`, `..`) inside `FsUpload()` and `FsRename()`.
- **Remaining gap (`BLOCKED — VM`):** `Path.GetFullPath()` does not resolve NTFS junctions, symlinks, or reparse points and leaves a TOCTOU window.
- **Required Windows APIs for full containment:**
  - `CreateFileW` with `FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT`
  - `GetFinalPathNameByHandleW` to verify the resolved handle target stays inside `SafeDataRoot`
  - Handle-relative file operations to eliminate check-then-open races

### 4. Production Safety
- Confirmed: **production `C:\ADMIN` was not modified, inspected, compiled against, or executed.**
- `Portal.exe` was **not** compiled or launched.
- Sibling project directories were not touched.
