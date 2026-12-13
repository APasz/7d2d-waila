# Development

[Back to the README](../README.md) · [Implementation](implementation.md)

## Requirements

- A .NET SDK supporting C# 10 and `net48`; the test runner targets .NET 10.
- Python 3.10 or newer for the release command.
- A local game installation with its Harmony assemblies. No NuGet packages are required.

`GameDir` points to the installation root containing `7DaysToDie_Data/Managed`. Set it on the command line or through `SEVEN_DAYS_TO_DIE_DIR`. Harmony is resolved from `BepInEx/core` when present, otherwise `Mods/0_TFP_Harmony`; `HarmonyDir` can override that location. Tests resolve Mono.Cecil beside Harmony, then under `Mods/0_TFP_Harmony`; `CecilPath` can override it.

Game, Unity, NGUI, Harmony and overhaul assemblies stay in the game installation. Do not commit or distribute them.

## Build and package

```sh
dotnet build Waila.csproj -c Release -p:GameDir="/path/to/vanilla-2.6"
dotnet build Waila.csproj -c Release -t:PackageModlet -p:GameDir="/path/to/vanilla-2.6"
```

Build universal releases against **vanilla 2.6**. Compiling against 3.5 introduces newer UI base-class references that older games cannot load.

`PackageModlet` writes `dist/Waila-<version>.zip`. It includes the DLL, mod metadata, license, [user guide](../README_PLAYER.md) as `README.md`, user documentation and both localization filenames. Build and test outputs remain under ignored `bin/`, `obj/`, `artifacts/` and `dist/` directories.

`Waila.csproj` is the only version source. Its `PackageContent` items define the release files and their archive paths for both packaging and verification. Packaging replaces the `@VERSION@` placeholder in its private copy of `mod/ModInfo.xml`. The assembly, packaged metadata, archive name and `v<version>` Git tag all use that version.

## Validation

Run the existing behavior suite against one installation:

```sh
dotnet run --project tests/Waila.Tests.csproj -c Release -p:GameDir="/path/to/vanilla-2.6"
```

For full validation and packaging, use the same local release workflow as Reppers and SlotGuard. Copy `scripts/release.example.json` to `scripts/release.json` and set every supported installation, with **vanilla 2.6 first**:

```json
{
    "games": [
        "/path/to/vanilla-2.6",
        "/path/to/undead-legacy-2.7.40",
        "/path/to/vanilla-3.5",
        "/path/to/vanilla-1.4"
    ]
}
```

The config is ignored by Git. Paths may be absolute, start with `~`, or be relative to the config file. Use `--config /path/to/release.json` for another config, or repeat `--game DIRECTORY` to replace its game list for one run. These options are mutually exclusive. No API labels are needed.

```sh
python3 scripts/release.py --prepare-only
python3 -m unittest discover -s tests -p 'test_*.py'
```

`--prepare-only` permits uncommitted work and makes no Git or GitHub calls. It builds against every installation, checks the first production DLL against them all, runs behavior checks with both legacy and modern UI-attribute representations, then packages and verifies that same DLL. Verification requires the exact manifest, checks all content and stamped metadata against their sources, and validates documentation links. Missing, extra, duplicate or stale files and bundled third-party DLLs are rejected. The runner is an executable, so use `dotnet run` or this script rather than `dotnet test`. It disables tiered compilation to keep exact allocation checks repeatable.

Automated coverage includes:

- Game, Unity, NGUI and Harmony member references, assembly identities, class/struct representations and reflected compatibility contracts.
- UI injection into installed layouts, native templates/styles, anchors, input geometry and preservation of existing target/effect windows.
- Block/entity reading, health and durability, names and optional providers, range filtering, occlusion, polling, caching and allocation checks.
- Target lingering and invalidation across death, hiding, world/player/UI replacement and teardown.
- Settings, page ownership, stale-input rejection, persistence, migration, recovery and failed saves.
- Keyboard/mouse/controller binding capture, modifiers, toggle/hold modes, blocked-input release, session visibility and independent hidden native-bar/effect behavior.
- HUD ordering/visibility/scale, all position presets, effect docking/restoration and health-colour boundaries.
- Translation completeness, formatting placeholders, live language changes, embedded fallback and each installation's native CSV reader.

When Eko Familiar Foes is installed with UL, validation also exercises its actual name postfix/cache. Tests run Waila logic against game fakes and inspect installed assemblies/XML; they do not run Unity or prove multiplayer behavior.

## GitHub releases

Publishing additionally requires Git, an `origin` remote, the GitHub CLI and authentication through `gh auth login`. Commit the release changes, then run:

```sh
python3 scripts/release.py
```

This performs the same validation and packaging, creates an annotated `v<version>` tag on the current commit, pushes that tag to `origin`, and publishes the ZIP with generated release notes. Builds and tests never install the mod. A clean working tree, including untracked files, is required before and after preparation. Existing tags must point to the current commit; existing releases are not overwritten. A tag left by a failed upload can be reused on the same commit.

## In-game checklist

Before declaring a release fully tested, check each supported game/UI combination:

- **Blocks:** intact/damaged targets, repairs, destruction, multiblock children, door downgrade stages and terrain filtering.
- **Entities:** every category, body-part colliders, sleepers, traders, player/drone names, identical creatures, healing, repairs, destruction and unloading/reacquisition.
- **Naming mods:** compare with the native name display; test same-class targets, renames while focused, provider enable/filter options and multiplayer reconnects.
- **Lifecycle:** held-item changes, death/respawn, modal windows, hidden HUDs and reconnects to a server without Waila.
- **Multiplayer:** health changes made by another player and remote turret/vehicle repairs.
- **UL:** toggle Waila, Blocks and Entities independently; check replacement/restoration of top block-health and entity visuals, preservation of crosshair health, joining players and the Target HP option.
- **Effects:** another player's icons, values/timers, expiry and target changes; all positions/scales, directions, placement, Native mode, hiding, viewport resizing and previews.
- **Colours:** full health and each band, damage/healing/repairs, element toggles, custom colours/opacity, step counts and paused preview cycling.
- **Ranges:** category boundaries, overrides above/below Global, global changes, disabled groups, Ctrl/Shift increments and restart persistence.
- **Settings:** all pages and themes, active/hover tabs, disabled controls, effective Global labels, page resets, colour strip, all grid cells/names, hover hints, arrows, scaling, Done/Escape, reopening and keyboard/controller input.
- **HUD keybind:** keyboard and mouse chords, controller buttons/triggers (including confirm), held opening inputs, Escape/cancel/clear/reset, focus loss without background updates, controller switching/disconnection and capture teardown, all three modes, blocked input in menus/chat/console, session reset, and all four hidden native-bar/effect combinations in UL with docked and Native effects.
- **HUD context:** captured toolbelt, compass, player stats, buffs and active-item display in every version/theme; exact native shapes, positions, scale and HUD preferences, no duplicate live compass or inventory interaction, native area/weather-message bounds, vanilla/UL notification samples with and without a captured real notice, toolbelt-row offsets and notification fading, and removal on Done/Escape or UI replacement.
- **Translations:** font coverage and long labels in every shipped language and theme.
- **Vanilla notices:** readability where Waila's default top position overlaps area-message bounds.

Previous user testing exercised the HUD, settings and entity display in UL and confirmed the 3.5 anchor fix. Category ranges, quarter-screen/grid positioning, compact layout/ordering, recent effects and naming-provider changes, translations and recent fixes still need in-game verification.

## Contributing

Keep changes focused and use explicit types, shared validation and the existing architecture. Update the relevant behavior checks when changing runtime behavior, and report which game versions you validated. Translation contributions should follow the [localisation guide](localisation.md).
