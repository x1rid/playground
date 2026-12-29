# Playground — Phase 16.1 Backend Security Audit

**Workspace:** `C:\ADMIN\_dev\prankshow`  
**Production untouched:** `C:\ADMIN` (not modified or executed)  
**Scope note:** Sibling folder `C:\ADMIN\_dev\deepseek-jailbreak-proxy` exists outside the Playground workspace and was **not** modified, read, moved, or deleted.

## 1. Security Baseline Findings

| # | Finding | Source | Lines | Root Cause | Impact | Proposed Remediation | Verification |
|---|---|---|---|---|---|---|---|
| 1 | Unrestricted `/api/fs/*` path handling | `Portal.cs` | `738, 743, 748, 753, 758` (15 hits) | Caller-supplied filesystem paths without strict allowed-root canonicalization | Arbitrary file read/write/delete outside intended workspace | Canonicalize with `Path.GetFullPath()`, enforce explicit `PLAYGROUND_DATA_ROOT` allowlist, check symlinks/reparse points, validate both src & dst | Negative traversal, UNC, absolute-path, and symlink escape tests |
| 2 | Loopback authentication bypass | `Portal.cs` | `365` (`IsLoopback`) | Requests from `127.0.0.1` bypass token checks | Local SSRF / cross-origin / unauthenticated local process access to privileged endpoints | Require session token + Origin/CSRF check on both loopback and non-loopback requests | Unauthenticated loopback request must return `401` |
| 3 | Arbitrary command execution | `Portal.cs` | `530, 3985, 3994` (`/api/run`) | Direct command runner route enabled by default | Remote/local command execution if exposed or bypassed | Disable `/api/run` and executable launching in `PLAYGROUND_SAFE_MODE=1` (return `403`) | Safe-mode request must return `403` without spawning a process |
| 4 | Automatic global input hooks | `Portal.cs` | `40, 305, 306` (`SetWindowsHookEx`) | Keyboard/mouse hooks installed unconditionally on startup | Interferes with desktop input even during dev/QA | Guard hook installation behind `PLAYGROUND_SAFE_MODE != 1` | Confirm safe mode never installs hooks |
| 5 | Automatic listener on port `5001` | `Portal.cs`, `Portal.Crypto.cs` | `Portal.cs:317`, `Portal.Crypto.cs:181,186` | Secondary C2 listener initialized automatically | Unintended open port and background service startup | Disable listener initialization in `PLAYGROUND_SAFE_MODE=1` | Confirm port `5001` is not bound in safe mode |
| 6 | Firewall side effects (`netsh`) | `Portal.cs` | `350, 351` (`netsh`) | Attempts to modify Windows Firewall rules at startup | Host-level network configuration change during dev | Skip all `netsh` calls in `PLAYGROUND_SAFE_MODE=1` | Confirm no firewall changes occur |
| 7 | `guacd` dependency & hardcoded assumptions | `rc/server.py` | 68 hits (`guacd`) | Discovers/manages external `guacd` process | Environment coupling and potential unintended process cleanup | Require explicit config path; fail gracefully as unavailable in dev | Confirm missing `guacd` returns clean unavailable error |

## 2. Safe Development Mode Contract (Target)
```env
PLAYGROUND_ENV=development
PLAYGROUND_SAFE_MODE=1
PLAYGROUND_BIND_HOST=127.0.0.1
PLAYGROUND_DATA_ROOT=C:\ADMIN\_dev\prankshow\data
```
When `PLAYGROUND_SAFE_MODE=1`:
- Bind exclusively to `127.0.0.1`.
- Do not call `netsh`, `SetWindowsHookEx`, or start port `5001`.
- Reject `/api/run`, keylogger, capture, and power actions with `403`.
- Restrict all `/api/fs/*` operations to `PLAYGROUND_DATA_ROOT`.

*No backend binaries were executed during this audit.*
