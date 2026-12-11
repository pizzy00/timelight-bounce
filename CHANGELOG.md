# Changelog

## 1.1.0

- **Opt-In Male Anatomy Physics + Wet Noodle Mode (OFF by default):**
  - Added optional 2-link pendulum physics (`MalePartPhysics` and `WetNoodleMode`, both `false` / OFF by default) for protruding front-pelvis geometry on third-party anatomical male body mods.
  - Zero nude assets or explicit meshes are shipped with TimeLight Bounce, and vanilla underwear-clad male bodies (`human_male.mesh` / `bone_male.mesh`) are untouched (`BakeMalePartWeights` returns `0`).
  - Uses dedicated, non-colliding Bank-1 virtual slots (`bc + 23` `Bip01 Jaw` base and `bc + 24` `Bip01 JawNub` tip), completely disjoint from glutes, male pecs, `KlsLivingEyes`, `GearSway` backpacks, and LEAF extended rigs.
  - Includes independent `MalePartGain` (`0.0..3.0`) and `MalePartSize` (`0.60..2.20`) sliders in **Settings > Mods > TimeLight Bounce** plus DevConsole verbs (`bounce malepart`, `bounce wetnoodle`, `bounce malepartgain`, `bounce malepartsize`), with automatic pants/armor damping so motion settles cleanly under trousers or legplates.
  - Expanded offline test suite with vanilla exclusion, synthetic anatomical rigging, bit-exact Pelvis rest pose, 5,000-frame Wet Noodle stability, and roll-symmetry tests.

## 1.0.3

- **Full LEAF (`pza.leaf`) compatibility:**
  - Tracks extended `SkeletonRig.BoneCount` across `CharacterContent.Build` / `BodyRig` and isolates `CharacterContent.Mesh` cache keys for Bounce-eligible non-LEAF body and clothing meshes so LEAF extended rigs (`31..255` bones) never reuse the 30-bone cache entry whose Bank 1 indices (`31..44`) would otherwise collide with LEAF's cloth, hair, cape, or tassel bones (`30..BoneCount-1`).
  - Keeps `SwayPalette` untouched on LEAF extended rigs (`bc > 30`) so LEAF's `ClothChar` (which requires `bones.Length == ext.Rig.BoneCount`) runs with zero refused frames while female breast physics (native Bank 0 `L Boob` / `R Boob` + fallback) stays active on all female rigs and full boobs + glutes + male pecs run on all 30-bone rigs.
  - Explicitly excludes all LEAF-generated rig meshes (`/cache/meitou/`, `.leafbody.`, `.leafglute.`, `.leafhair.`, `.hand.mesh`, `.sash.mesh`, `leaf_beads_`, `.at<N>.mesh`).
  - Automatically yields the female breast spring when LEAF's own Chest controller is enabled (avoiding double-bounce resonance; takes over immediately if LEAF Chest is turned off) and yields glutes whenever `LEAF_glute_L` is present on a rig.
  - Added `leaf_detected`, `leaf_chest_active`, `leaf_glutes_active`, `leaf_ext_rigs_seen`, and `leaf_mesh_splits` telemetry fields to `bounce status`.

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
