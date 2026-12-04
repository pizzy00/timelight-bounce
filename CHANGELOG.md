# Changelog

## 1.0.0

- Initial public release of **TimeLight Bounce** for MeitouClient 0.24.x, 0.25.x, and 0.26.x.
- Real-time 120 Hz sub-stepped spring-mass soft-body solver for:
  - All organic female models and synced tops via native `L Boob` (28) and `R Boob` (29) bones plus automatic fallback rigging for custom female meshes.
  - All organic female and male glutes plus synced soft pants, shorts, skirts, and coats using exact-modulo Bank 1 (`bc + parentBone`) slots on MeitouClient's native `SwayPalette`.
  - Subtle muscular male chest pec recoil (automatically skipped when wearing a skinned backpack).
  - Flowing long hair meshes with ambient desert wind sway and pinned crowns.
- Native **Settings > Mods > TimeLight Bounce** UI with automatic persistence to `bounce_config.json`.
- DevConsole `bounce` command (with `bodyphys` compatibility alias) and live JSON telemetry (`bounce status`, `bounce inspect`).
- Four curated presets (`subtle`, `realistic`, `lively`, `anime`), body-slider mass scaling, independent `BoobSize` / `AssSize` volume scaling, armor stiffness damping, ragdoll physics toggle, optional Hiver toggle, and portrait Bank 1 sync.
- Verified zero-warning Release build, deterministic unit test suite (including real Kenshi `.mesh` rest-pose and stability checks), and official Meitou `refcheck` verification across MeitouClient 0.24.5, 0.25.0, and 0.26.2.
