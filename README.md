# TimeLight Bounce [MeitouClient Only]

![TimeLight Bounce](docs/timelight_bounce_hero.jpg)

Real-time 120 Hz soft-body breast, glute, subtle male chest pec, and opt-in male anatomy physics for Kenshi on [MeitouClient](https://github.com/VlcekM/MeitouClient).

**MeitouClient Only (Requires MeitouClient 0.24.x through 0.43.x, tested on official stable 0.43.3, `>=0.24.0 <0.44.0`).** It does not work on stock Kenshi or RE_Kenshi.

> **Beta / Work in Progress & AI Disclosure:** This mod is an active work in progress (beta) and there may be bugs. It was built with AI-assisted coding and tooling with full open-source GPL-3.0 code on GitHub. Report bugs and issues on the official [MeitouClient Modding Discord](https://discord.gg/uz6HxCxSWx).

## New in 1.1.4

Updated compatibility range to official stable MeitouClient 0.43.3 (`>=0.24.0 <0.44.0`).

## New in 1.1.3

The solver now checks which parts of each mesh have physics weights. Vanilla bodies skip the optional solver even when you enable it. LEAF hair-only rigs keep their secondary motion while LEAF cloth retains control of its own bones. The update also fixes portrait and ragdoll transitions and keeps heavy leg armor from damping chest motion.

The existing `min_pixels` setting now takes effect. Its default is 28 pixels. Set it to 0 in `bounce_config.json` to keep physics active on distant characters.

## Features

- **Female breast physics (all organic female models + synced tops):** Drives Kenshi's native `L Boob` (bone 28) and `R Boob` (bone 29) on `female_skeleton.skeleton`, plus automatic fallback radial weighting for any custom or modded female body mesh missing bone 28/29 weights. Female tops and cloth shirts move in sync without clipping.
- **Glute / ass physics (organic females and males + synced clothing):** Automatically rigs smooth glute weights into MeitouClient's native `SwayPalette` Bank 1 using exact-modulo bone slots (`bc + parentBone`), driving independent left/right stride-coupled glute springs on organic female and male bodies plus soft worn pants, shorts, skirts, and coats.
- **Subtle male chest pec physics:** Adds firm, restrained muscular chest recoil on male organic bodies during sprinting, fighting, and landing (automatically skipped when wearing a skinned backpack so GearSway stays clean).
- **Opt-in male anatomy physics + Wet Noodle mode (OFF by default):** Zero explicit assets are shipped in TimeLight Bounce; vanilla underwear-clad male bodies remain completely untouched. If you use a third-party anatomical/nude male body mod, you can opt in to 2-link pendulum physics (`MalePartPhysics` + `WetNoodleMode`, with independent `MalePartGain` and `MalePartSize` sliders and automatic pants/armor damping) via **Settings > Mods > TimeLight Bounce** or DevConsole.
- **Body-slider mass scaling & optional volume scale:** Reads each character's vanilla body-shape sliders so fuller frames naturally carry deeper, slower momentum, plus independent `BoobSize` and `AssSize` volume sliders (`0.55` to `2.40`).
- **Armor stiffness damping:** Rigid heavy plate (Samurai Armour, Unholy Chest Plate, Legplates) naturally damps motion compared to leather, cloth, or bare skin. Metal Skeletons/robots, helmets, weapons, backpacks, and icons are strictly excluded.
- **LEAF compatible:** Automatically detects LEAF extended rigs (`31..255` bones), isolates non-LEAF body/clothing mesh cache keys so Bounce's 30-bone Bank 1 slots never collide with LEAF's cloth, hair, cape, or tassel bones, keeps LEAF's `ClothChar` palette length exact (zero refused frames), skips all LEAF-generated meshes, and cleanly yields female breast or glute springs whenever LEAF's own Chest or Glute controllers are turned on.
- **Zero stretched vertices by design:** Uses MeitouClient's native `SwayPalette` (`2 * BoneCount` matrices) with exact-modulo Bank 1 mapping (`bc + parentBone`), so portraits, KO/ragdoll, frozen frames, and robots wearing shared pants produce the exact vanilla rest pose.
- **Sub-microsecond runtime cost:** Compiled IL field getters with zero per-frame reflection overhead (under 1 microsecond per character on live gameplay).

## Presets

- `subtle`: Light, restrained micro-motion for grounded realism.
- `realistic`: Natural weight and moderate damping.
- `lively` (default): Noticeable, fluid motion on sprints, turns, and combat.
- `anime`: Higher amplitude and lower damping for dramatic bounce.
- `custom`: Automatically selected when you fine-tune stiffness or damping sliders.

## In-Game Settings & Console Commands

- **In-Game Menu:** Open **Settings > Mods > TimeLight Bounce** to toggle the mod, pick a preset, or tune every gain, size, stiffness, damping, armor, ragdoll, and Hiver setting live. Changes save automatically to `bounce_config.json`.
- **DevConsole:** Run `bounce` (or compatibility alias `bodyphys`) in the console:
  - `bounce status` (JSON telemetry: rigged meshes, active characters, average microseconds)
  - `bounce on` / `bounce off`
  - `bounce preset <subtle|realistic|lively|anime>`
  - `bounce boob <0..3>` / `bounce ass <0..3>` / `bounce pec <0..2.5>`
  - `bounce boobsize <0.55..2.4>` / `bounce asssize <0.55..2.4>`
  - `bounce gravity <0..2.5>` / `bounce stiffness <10..40>` / `bounce damping <0.14..0.9>`
  - `bounce armor <on|off>` / `bounce ragdoll <on|off>` / `bounce hivers <on|off>`
  - `bounce malepart <on|off>` / `bounce wetnoodle <on|off>` / `bounce malepartgain <0..3>` / `bounce malepartsize <0.6..2.2>`
  - `bounce save` / `bounce inspect`
- **Emergency Off Switch:** Create an empty file named `off` inside the `TimeLightBounce` mod folder to disable all patches before launch.

## Install

1. Download `TimeLightBounce-1.1.4.zip` from the [Releases](https://github.com/pizzy00/timelight-bounce/releases) page (or subscribe on [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3853244960)).
2. Extract the `TimeLightBounce` folder into your Kenshi `mods` directory so `mods/TimeLightBounce/meitou.json` exists.
3. Enable **TimeLight Bounce** in the MeitouClient launcher.

## Building from Source

See [BUILDING.txt](BUILDING.txt) for exact `dotnet build` and test commands. No Kenshi game assets are shipped in this repository.

## License

Free and open source under the **GNU General Public License v3.0 or later** (`GPL-3.0-or-later`). See [LICENSE](LICENSE). Uses Harmony (MIT), shipped with MeitouClient.

Note: The compiled DLL is named `Meitou.Tests.dll` on purpose so MeitouClient grants internal renderer access (`InternalsVisibleTo`). Every code mod runs in its own isolated `AssemblyLoadContext`, and the complete source code is public here.

## About

Built by the Kenshi Live Show team (@BeepIsTooStrong). Feedback, feature requests, and bug reports are welcome on the official [MeitouClient Modding Discord](https://discord.gg/uz6HxCxSWx) or GitHub Issues.
