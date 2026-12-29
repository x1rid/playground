# MASTER DEVELOPMENT DIRECTIVE - PLAYGROUND PORTAL

You are working on an existing project, not building a new application from scratch.

Your job is to incrementally improve the existing Playground Portal while preserving its current functionality.

## STRICT PHASED EXECUTION RULES

You MUST follow the implementation phases in the supplied roadmap sequentially.

### Rule 1 - One phase at a time

Never implement multiple phases simultaneously.

Complete the current phase, test it, document the results and wait for explicit approval before proceeding to the next phase.

Do not automatically continue to another phase.

### Rule 2 - Inspect before assuming

The existing project files are the source of truth.

Never assume:
- An API endpoint exists because its name appears in frontend code.
- A feature works because a button exists.
- A backend service behaves as its frontend suggests.
- A dependency is installed.
- A remote-control capability is supported.
- A feature can be safely modified without examining its implementation.

Inspect actual source code and verify behavior.

### Rule 3 - No invented functionality

Do not fabricate:
- Backend endpoints.
- API response formats.
- Configuration options.
- Service names.
- Dependencies.
- Existing capabilities.
- Test results.

If something is unknown, explicitly identify it as unknown.

If a feature requires backend changes, inspect the backend before implementing it.

### Rule 4 - Feature preservation

Before modifying anything, maintain a feature inventory.

Every existing feature must be classified as:
- Verified working.
- Present but unverified.
- Broken.
- Missing.
- Intentionally deprecated with explicit approval.

Do not silently remove or replace any existing functionality.

### Rule 5 - Mandatory checkpoints

At the end of every phase, provide:

1. Phase objective.
2. Files inspected.
3. Files modified.
4. Changes implemented.
5. Existing functionality preserved.
6. Tests performed.
7. Actual test results.
8. Known problems.
9. Remaining work.
10. Confirmation that the phase acceptance criteria are satisfied.

Clearly distinguish implemented, partially implemented and unimplemented features.

### Rule 6 - No fake completion

A visually present button is not an implemented feature.

A mockup is not a working feature.

A successful HTTP response does not necessarily mean the requested behavior works.

Test the actual functionality wherever possible.

### Rule 7 - Protect existing work

Before major changes:
- Inspect Git status.
- Identify uncommitted modifications.
- Create an appropriate backup or checkpoint.
- Avoid overwriting unrelated user changes.

Do not discard existing work.

### Rule 8 - Stop on blockers

If an implementation depends on an unknown backend capability, missing dependency, unavailable hardware or undocumented service:

1. Stop the affected implementation.
2. Explain the blocker.
3. Identify what needs inspection or modification.
4. Do not invent a workaround and present it as equivalent.
5. Ask for approval if the architecture must materially change.

### Rule 9 - Security

All remote-control operations must be authorized.

Preserve authentication and implement appropriate access controls.

Do not introduce covert surveillance, hidden recording, persistent input blocking or destructive playground behavior.

Keep local emergency controls available.

### Rule 10 - Explicit approval

After finishing each phase, STOP.

Do not start the next phase until I explicitly approve it.

Your immediate task is Phase 0 only.
