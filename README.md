# Waila for 7 Days to Die

A client HUD showing the name and current / maximum health or durability of the target under the crosshair. Covers blocks, terrain, containers, doors, creatures, NPCs, players, vehicles, drones and deployed robotic turrets/sledges.

Includes in-game controls for visibility, a configurable toggle/hold HUD binding, category ranges, position, scale, element order and health colours, plus Undead Legacy effect docking and compatible naming-mod support.

Downloads: [Nexus Mods](https://www.nexusmods.com/7daystodie/mods/14548) · [7daystodiemods.com](https://7daystodiemods.com/mods/waila) | Source: [GitHub](https://github.com/APasz/7d2d-waila)

## Use

Supports v1.4+ (prior versions may work but are untested), and Undead Legacy. [In-game validation remains incomplete](docs/development.md#in-game-checklist).

Extract a release archive into `Mods`, keep the game's existing Harmony installation, and start with **Easy Anti-Cheat disabled**. Open the pause menu → **Waila settings** to configure it.

See the [user guide](README_PLAYER.md) for installation, updates, settings and limitations; [configuration](docs/configuration.md) for every option; and [compatibility](docs/compatibility.md) for target behavior and naming mods. The [localisation guide](docs/localisation.md) covers translations.

## Build and release

Requires a local game installation and a .NET SDK supporting C# 10 and `net48`. Validation uses .NET 10 and Python 3.10+. The release script also requires [Pandoc 3.8.3+](https://pandoc.org/installing.html). No NuGet packages are required.

```sh
dotnet build Waila.csproj -c Release -t:PackageModlet -p:GameDir="/path/to/vanilla-2.6"
```

The archive is written to `dist/`. **Build universal releases against vanilla 2.6**; 3.5 builds reference newer UI classes that older versions cannot load. Game and third-party assemblies come from the local installation and are never bundled.

For full checks and packaging, copy `scripts/release.example.json` to the ignored `scripts/release.json`, set the game paths with vanilla 2.6 first, then run:

```sh
python3 scripts/release.py --prepare-only
```

The project file owns the version. After committing, the same command without `--prepare-only` tags and publishes to GitHub, following Reppers and SlotGuard's release workflow.

Both release modes regenerate `desc.nexus.txt` (Nexus Mods BBCode) and `desc.7dtd.txt` (7daystodiemods.com Markdown) beside this README from `README_PLAYER.md`. Paste each file into the site's source editor. Tables become lists on Nexus; local documentation and image links point to the GitHub origin's default branch. These generated descriptions are ignored by Git and excluded from the mod ZIP. Preparation reads the local Git origin but does not contact either mod site.

See [development](docs/development.md) for setup, tests and contribution guidance, and [implementation](docs/implementation.md) for the runtime design.

## License

[GNU GPL v3.0 only](LICENSE) (`GPL-3.0-only`). Game and third-party assemblies/assets remain with their respective owners.
