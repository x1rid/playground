# Playground — Phase 16.1.5 Security Remediation Report

### Overall Status
**PASS (source-level remediations applied) / BLOCKED (Windows VM runtime verification)**

### Modified Files
- [Portal.cs](file:///C:/ADMIN/_dev/prankshow/Portal.cs) (`+10` lines) — added safe-mode guards on `sleep`/`logout`/`restart`/`shutdown`, `KillProc`/`taskkill`, and destination/filename hardening in `FsRename()`.

### Remediations Applied
1. **Power actions gated by `SafeMode` (`Portal.cs:L1186–1205`):** `sleep`, `logout`, `restart`, and `shutdown` return `{"ok":false,"error":"disabled_in_safe_mode"}` when `PLAYGROUND_SAFE_MODE=1`.
2. **Process termination gated by `SafeMode` (`Portal.cs:L1436`):** `KillProc` returns `{"ok":false,"error":"disabled_in_safe_mode"}` before calling `RunHidden("taskkill", ...)` or `p.Kill()`.
3. **`FsRename()` hardened (`Portal.cs:L3041–3052`):** rejects any `newName` containing `:`, `\`, `/`, or `..` before calling `SafeName()`, and validates both `IsPathAllowed(path)` **and** `IsPathAllowed(dest)` before moving.

### Previously Verified Safe-Mode Guards (Unchanged)
- `SetWindowsHookEx` (`kbHook`/`msHook`) skipped in safe mode.
- `DspBridge.Run` (port `5001`) skipped in safe mode.
- `EnsureFirewallRule()` (`netsh`) returns early in safe mode.
- `POST /api/run` returns `403 {"ok":false,"error":"disabled_in_safe_mode"}` in safe mode.
- All 13 path-taking `/api/fs/*` routes call `IsPathAllowed()` and return `403 path_outside_allowed_root`.

### Remaining Items (Documented Honestly)
- Mutating `/api/fs/*` routes (`mkdir`, `rename`, `delete`, `copy`, `move`) still accept `GET` — migrating them to `POST` with CSRF/Origin checks requires coordinated frontend/backend VM testing (**PARTIAL**).
- `IsPathAllowed()` uses `Path.GetFullPath()` only; symlink/junction/reparse-point target resolution and handle-based TOCTOU protection remain **BLOCKED** pending an isolated Windows VM.
- `Portal.exe` was **not** compiled or launched during this phase (**STATIC ONLY**).

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified or executed.**
- Sibling directories were not touched.
