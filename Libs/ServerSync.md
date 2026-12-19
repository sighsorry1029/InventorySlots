# ServerSync input

Pinned shared baseline: **valheim-1.0.32-r2**, prepared 2026-12-17.

- Upstream: https://github.com/blaxxun-boop/ServerSync
- Upstream commit: `c57c2aa54e07cdcc7630d6068699ea781622323e`
- Local baseline: `C:\Users\blizz\.codex\references\valheim\integrations\serversync\versions\valheim-1.0.32-r2`
- Vendored DLL SHA-256: `b4228ff5275b02fb5ef3e939fb798b10e4178f84c565cee6dc0373731a653f72`
- Assembly identity remains `ServerSync, Version=1.0.0.0`; MIT-0 license.

This baseline targets original Valheim 1.0.32, uses the public IsAdmin API, preserves login message ordering during config synchronization and releases temporary PlayFab socket registrations. It is merged and internalized by `build/ILRepack.targets`; it is not installed as a separate plugin. Normal builds use this checked-in DLL and never fetch or modify a global latest copy.

Source, provenance, reproducible build scripts and original-client/server verification reports are retained at the baseline path. This does not establish actual multiplayer/PlayFab compatibility of the consuming mod.
