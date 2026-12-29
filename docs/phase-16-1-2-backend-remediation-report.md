# Playground — Phase 16.1.2 Backend Security Remediation Report

### Overall Status
**PARTIAL (Source-code safe-mode remediations implemented in `Portal.cs`; runtime verification deferred to an isolated Windows VM)**

### Modified Files
- [Portal.cs](file:///C:/ADMIN/_dev/prankshow/Portal.cs) — added `PLAYGROUND_SAFE_MODE=1` and `PLAYGROUND_DATA_ROOT` safe-mode guards (`+47 / -8` lines).

### Remediations Implemented in `Portal.cs`
1. **Safe development mode configuration:**
   - Added `static readonly bool SafeMode = Environment.GetEnvironmentVariable("PLAYGROUND_SAFE_MODE") == "1";`
   - Added `static readonly string SafeDataRoot = Environment.GetEnvironmentVariable("PLAYGROUND_DATA_ROOT") ?? "";`
2. **Global input hooks disabled in safe mode:**
   - `SetWindowsHookEx` calls for `kbHook` and `msHook` are now skipped when `SafeMode` is `true`.
3. **Port `5001` C2 bridge disabled in safe mode:**
   - `DspBridge.Run` thread startup is now skipped when `SafeMode` is `true`.
4. **Firewall side effects disabled in safe mode:**
   - `EnsureFirewallRule(int port)` returns immediately without invoking `netsh` when `SafeMode` is `true`.
5. **Command execution disabled in safe mode:**
   - `POST /api/run` returns HTTP **`403`** `{"ok":false,"error":"disabled_in_safe_mode"}` when `SafeMode` is `true`.
6. **Filesystem allowlist helper added:**
   - Added `IsPathAllowed(string candidate)` using `Path.GetFullPath()` canonicalization, trailing separator boundary checking, and UNC path rejection (`\\`).
   - *Follow-up note:* wiring `IsPathAllowed()` into every individual `Fs*` handler (`FsListJson`, `FsServeFile`, `FsUpload`, `FsMkdir`, etc.) and adding symlink/reparse-point resolution remains to be completed before enabling real backend execution.

### Audit Correction (Honest Inspection)
- The `IPAddress.IsLoopback(ip)` call at `Portal.cs:365` is inside `BuildLanList()` to **exclude** loopback addresses when building the LAN URL list — it is **not** an authentication bypass.

### Verification Status
| Area | Classification | Notes |
|---|---|---|
| Safe-mode env guards (`SetWindowsHookEx`, `DspBridge`, `netsh`, `/api/run`) | **STATIC ONLY** | Source patched; `Portal.exe` intentionally not compiled/launched |
| `IsPathAllowed()` helper | **STATIC ONLY** | Added; not yet wired into all individual `Fs*` methods |
| `mock_server.py` isolation & 10 negative tests | **PASS** | Verified in Phase 14 hardening |
| Frontend static baseline & CDP 10-viewport responsive suite | **PASS** | Verified in Phase 15.3 |
| Real backend runtime & VM negative tests | **BLOCKED** | Requires isolated Windows VM |

### Production Safety
- Confirmed: **production `C:\ADMIN` was not modified or executed.**
- `Portal.exe` was **not** launched during this phase.
