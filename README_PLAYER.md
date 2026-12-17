# Waila for 7 Days to Die

Shows the name and current / maximum health or durability of the target under your crosshair, including undamaged targets. Supports blocks, terrain, containers, doors, creatures, NPCs, players, vehicles, drones and deployed robotic turrets/sledges.

## Compatibility

Supports v1.4+ (prior versions may work but are untested), and Undead Legacy.

## Install and update

1. Exit the game.
2. Extract `Waila-<version>.zip` into the game's `Mods` directory. The result must contain `Mods/Waila/ModInfo.xml`, `Waila.dll` and `Config/`.
3. Keep the game's existing Harmony installation (`0_TFP_Harmony`, or UL's bundled Harmony).
4. Start with **Easy Anti-Cheat disabled**.

Install on each client that wants the HUD. A dedicated-server installation has no effect. Waila reads loaded blocks and replicated entity data and sends no network messages.

To update, replace the old `Mods/Waila` folder. Preferences survive outside it. Older builds' `Hud.xml` is no longer used.

To uninstall, exit the game and remove `Mods/Waila/`.

## Settings

Open the pause menu → **Waila settings**. Arrows change options and update the preview. **Done** or Escape saves; **Reset Page** resets only the current page.

The settings screen shows a read-only snapshot of your native HUD, including its toolbelt, stats, buffs and active-item display. It preserves your game version's shapes, placement, scale and HUD options; values stay frozen until you reopen the pause menu. A sample area/weather notice uses the native banner layout. A localized placeholder above the toolbelt uses your version's notification style: outlined text in vanilla, or UL's custom banner. It appears even when no notification was active; a live or captured real notification takes precedence. These previews disappear when settings close.

| Page | Controls |
| --- | --- |
| General | HUD visibility, name/HP/bar, element order, global range and refresh interval. |
| Targets | Category switches and independent entity ranges. `Global` follows General's range. |
| Layout | 5×5 position picker, offsets and 50–200% scale. Picking a position resets its offsets. |
| Effects | UL effect visibility, placement, direction and spacing. Keep UL's **Target HP** option enabled. |
| Colours | Health bands, palette and colouring for individual elements. |
| Controls | One HUD binding, Toggle/Hold to hide/Hold to show mode, and native UI choices while hidden. |

Range arrows adjust by 1 m; Ctrl uses 0.5 m and Shift uses 3 m. Disabled groups retain their choices. Hidden HUD elements leave no empty rows.

The HUD binding starts unbound. On **Controls**, choose **Bind**, then press and release a keyboard key, mouse button or mapped controller button/trigger. Ctrl, Shift, Alt and Cmd modifiers work with either side; extra modifiers must match exactly. **Clear** removes the binding. Press **Bind** again or Escape to cancel capture; Escape then works normally to close settings. Bindings keep their normal game actions during gameplay, so choose an unused input or combination.

The binding and mode are saved; toggled visibility lasts only for the current HUD session and survives opening menus. An unbound key leaves the HUD visible in every mode. The main **Enabled** setting and the game's global HUD switch take precedence. Inputs used while typing, using menus or outside the focused game must be released before they can affect Waila.

While the keybind hides Waila, two independent settings control its replaced native target bar and target effects. The defaults keep the native bar suppressed and hide effects. Choose **Restore** for a native-style target bar, and **Keep native** to retain effects in their original position. These options currently affect UL; its native visibility rules and Waila's category/effect switches still apply. Turning **Enabled** off always restores native UI.

Preferences live in `Waila/Settings.xml` under the game's user-data directory. Installations sharing that directory share preferences. Invalid files are preserved and reported in settings and the `[Waila]` log; failed saves can be retried with **Done**.

## Notes

- Entity readings follow the game's synchronization delay. An entity's panel lingers briefly after losing aim; blocks clear immediately.
- UL's native target name/health visuals are replaced while Waila handles that target mode. UL continues supplying effects. Disabling Waila restores its native display.
- Corpses, dropped items, loot bags and backpacks are deferred.
- Automated checks cover all target installations; in-game testing remains incomplete, including multiplayer and remote turret condition. Translations need native-speaker and visual review.

See [configuration](docs/configuration.md) for every option and XML attribute, [compatibility](docs/compatibility.md) for naming mods and native-display differences, and [localisation](docs/localisation.md) for supported languages and translations.

Licensed under [GNU GPL v3.0 only](LICENSE) (`GPL-3.0-only`). Game and third-party assemblies/assets are not bundled.

## Links

- [GitHub](https://github.com/APasz/7d2d-waila)
- [Nexus Mods](https://www.nexusmods.com/7daystodie/mods/14548)
- [7daystodiemods.com](https://7daystodiemods.com/mods/waila)

## Support

Support development on [Ko-fi](https://ko-fi.com/apasz).
