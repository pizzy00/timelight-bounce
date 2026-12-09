# Changelog

## 1.0.2

- Removed hair physics and desert wind settings/rigging so TimeLight Bounce stays focused purely on soft-body breast, glute, and subtle male chest pec physics (all hair and beard meshes are explicitly excluded).
- Updated unit tests, Settings UI, DevConsole `bounce` command, and docs accordingly.

## 1.0.1

- Added verified **MeitouClient 0.27.0** support (`gameVersion: ">=0.24.0 <0.28.0"`, `refcheck` 74/74 across 0.24.5, 0.25.0, 0.26.2, and 0.27.0).
- Prevented `BakeMalePecWeights` from touching female body meshes arriving under generic or numeric cache filenames by checking chest-region bone 28/29 weights and female bust protrusion depth.
- Restricted long-hair Bank 1 mapping strictly to `Head` and `Neck` (removing `Spine2`) so long hair never collides with male chest pecs or `GearSway` backpacks.
- Fixed slight asymmetric roll drift during vertical bounce on centered hair meshes.
- Aligned `BounceModSettings` default `Stiffness`/`Damping` (`19.0 / 0.29`) with the `lively` preset and avoided writing `stiffness`/`damping` overrides into `bounce_config.json` unless `custom` preset is active.
- Expanded offline unit & real-mesh test suite to 76 passing checks.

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
