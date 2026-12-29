# Playground — Phase 16.1.4 Independent Security Review

**Workspace:** `C:\ADMIN\_dev\prankshow`  
**Production untouched:** `C:\ADMIN` (not modified, compiled against, or executed)  
**Sibling dirs untouched:** yes

## 1. Confirmed Findings & Status

| # | Area | Finding | Source Lines (`Portal.cs`) | Classification |
|---|---|---|---|---|
| 1 | Filesystem route guards | All 13 path-taking `/api/fs/*` routes call `IsPathAllowed()` and return `403 path_outside_allowed_root` before invoking `Fs*` methods (`copy`/`move` check both `from` and `to`). | `L782–L875` | **STATIC ONLY** |
| 2 | Reparse points / TOCTOU | `IsPathAllowed()` relies on `Path.GetFullPath()` only; it does **not** resolve symlinks, junctions, or Windows reparse points, and is not handle-based (TOCTOU window remains). | `L365–L380` | **PARTIAL / BLOCKED (VM)** |
| 3 | `FsUpload` / `FsRename` filename checks | Router validates `dir`/`path` before calling `FsUpload(L2990)` / `FsRename(L3041)`. Filename-only validation (rooted names, ADS `:`, separators) should be hardened inside those methods before real-backend execution. | `L807, L821, L2990, L3041` | **PARTIAL** |
| 4 | State-mutating GET routes | `/api/fs/mkdir`, `/api/fs/rename`, `/api/fs/delete`, `/api/fs/copy`, `/api/fs/move` currently accept `GET` requests (no method restriction or CSRF token check). | `L809–L841` | **PARTIAL** |
| 5 | Power / `shutdown.exe` execution | `Process.Start(new ProcessStartInfo("shutdown.exe", ...))` exists at `L1192, L1196, L1200` (logoff, reboot, shutdown) — **not** currently gated by `SafeMode`. | `L1192, L1196, L1200` | **PARTIAL (needs SafeMode guard)** |
| 6 | Safe-mode guards verified | `SetWindowsHookEx`, `DspBridge.Run` (port `5001`), `EnsureFirewallRule()` (`netsh` at `L384–385`), and `POST /api/run` are gated by `PLAYGROUND_SAFE_MODE=1`. | `L304–327, L382, L530` | **STATIC ONLY** |
| 7 | `Process.Start` inventory | 15 total references in `Portal.cs` (`L300` browser open, `L1192/1196/1200` `shutdown.exe`, `L1224` `RunHidden`, `L1485` `powershell.exe`, `L1520` `prog` launcher, `L1720/1731/1741` media/browser, `L2362`, `L2581` `nvidia-smi`, `L3127`, `L3308`). | various | **STATIC ONLY** |
| 8 | Runtime negative & VM testing | `Portal.exe` was intentionally **not** compiled or executed on the host. | — | **BLOCKED (VM required)** |

## 2. Recommended Next Steps (Before Real Backend Execution)
1. Gate `shutdown.exe` (`L1192, L1196, L1200`) and `RunHidden("taskkill", ...)` (`L1437, L1821`) behind `if (SafeMode)`.
2. Reject rooted/separator/ADS filenames inside `FsUpload()` and `FsRename()`.
3. Migrate mutating `/api/fs/*` routes (`mkdir`, `rename`, `delete`, `copy`, `move`) from `GET` to `POST` with CSRF/Origin checks, updating frontend callers in `portal.html`.
4. Add reparse-point / symlink resolution (or handle-based validation) inside `IsPathAllowed()`.
5. Compile and run negative security tests inside an isolated Windows VM.

## 3. Production Safety Confirmation
- `C:\ADMIN` was **not** modified, inspected, compiled against, or executed.
- `Portal.exe` was **not** launched during this review.
