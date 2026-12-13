# Configuration

[Back to the README](../README.md)

Open the pause menu and select **Waila settings**. Use the arrow buttons to change an option; the preview updates immediately. **Done** saves and returns to the pause menu. Escape also saves when closing the pause menu. **Reset Page** restores only the current page's defaults. No restart or additional settings mod is required.

## Menu appearance

Settings follow each game's menu style. Vanilla 1.4 and 2.6 use the native Video-options tab template with black dividers and a grey active tab. Undead Legacy retains its own tab sprites. The 3.5 panel uses a shorter dark dialog, a red header, smaller underlined tabs, left-aligned option rows with subtle dividers, underlined value fields, and black footer buttons with white outlines. Its tabs, option arrows and position cells explicitly disable the native button style's 125% hover enlargement, keeping visuals and input inside their bounds. The visible tab underline also receives input, avoiding NGUI's rejection of fully transparent buttons. The native legacy template supplies the font colours required to keep captions visible in 1.4. Switching pages refreshes both affected tab states without per-frame polling; selecting the active tab does no additional work. The 3.5 panel's appearance and input still need in-game verification.

## Settings pages

The **General** page controls HUD visibility, the target name, health numbers, the health bar, element order, global target distance and refresh interval. The **Targets** page provides separate switches for blocks, terrain, all entities, creatures/NPCs, players, vehicles, drones, and robotic turrets. Entity categories are indented beneath **All entities**. Their switches and ranges are disabled and dimmed when that master is off, while retaining their choices. Effect and colour controls follow the same rule when their respective master switch is off. The preview uses sample health rather than reading a paused world, and follows the display settings.

The **Controls** page provides one binding and a **Toggle**, **Hold to hide** or **Hold to show** mode. Choose **Bind**, press and release a keyboard key, mouse button or mapped controller button/trigger; keyboard Ctrl, Shift, Alt and Cmd modifiers are supported with either side. Modifier combinations must match exactly, so Ctrl+H does not also activate an H binding. Controller sticks and mouse-wheel movement are excluded. The opening click/button is ignored, and capture suspends native menu actions until the new input is released. **Bind** again or Escape cancels capture; **Clear** removes the binding. Changing page, leaving settings, losing focus, replacing its UI/settings context or disconnecting its controller also cancels capture and restores previous input states. Escape during capture cancels without closing settings; a subsequent Escape closes and saves normally.

Bindings start unbound and save with the chosen mode. An unbound binding leaves the HUD visible even in Hold to show mode. Toggled visibility is session-only, persists through menu openings and is never written to preferences. Changing the binding/mode or replacing the player/world/UI resets it, including while the HUD is closed. Toggle mode changes once per trigger press; changing modifiers while holding the trigger cannot repeat it. The main **Enabled** setting and global HUD switch take precedence. Hotkeys are ignored during death, modal/cursor menus, text input (including chat and console), input locking and loss of application focus. A held input must be released after such a context before it can act again, including an input arriving on the frame a menu closes. Switching or reconnecting active controllers also requires release before their held buttons can act. Disconnected controllers release hold modes and preserve toggle state. Waila reads bindings without consuming their normal gameplay actions.

**Hidden: native target bar** independently selects **Keep suppressed** (default) or **Restore** for the native bar Waila normally replaces. **Hidden: target effects** selects **Hide** (default) or **Keep native**, which restores effects to their original position while Waila is hidden. All four combinations work with docked or Native effect placement. The Effects visibility switch and native visibility rules remain in force. These settings apply only to keybind hiding and currently affect UL. Disabling Waila or an entire target category keeps restoring native UI as before. Vanilla's other native target/boss displays are preserved.

The **Layout** page groups position presets, horizontal/vertical offsets and HUD size (50–200%). Click anywhere in a cell of its 5×5 screen diagram to place the HUD. Hovering or focusing a cell shows its name and offset-reset hint in a fixed line above the grid. A gold marker highlights the selected preset and its directional name appears underneath. The arrows still cycle through all 25 presets and native keyboard/controller navigation remains available. The top row is `Top Left`, `Top Left ¼`, `Top Centre`, `Top Right ¾`, `Top Right`. Intermediate vertical rows use `Upper ¼` and `Lower ¾`, giving names such as `Upper ¼ Centre` and `Lower ¾ Right ¾`. Fractions are measured from the left and top. The middle point is `Centre`. Existing saved anchor names and coordinates remain compatible.

Interior positions centre the HUD on that viewport fraction and follow viewport resizing and game UI scaling. Clicking a cell, including the selected cell, resets its fine offsets using the existing preset placement. Changing offsets retains the selected preset and changing HUD size preserves its alignment. Negative horizontal offsets move left, and negative vertical offsets move down. **Reset Page** on Layout also resets the grid highlight. Position edits use the same local preferences and Done/Escape save behavior as other settings.

The **Targets** page has Category, Show and Range columns. Creatures/NPCs, Players, Vehicles, Drones and Robotic turrets each offer `Global` or an independent range from 0.5 to 30 metres. All five start on `Global`, which follows **Global distance** on the General page. Inherited ranges show their effective value, such as `Global (6 m)`, including blocks and terrain. Explicit ranges can be shorter or longer than the global value and stay fixed when it changes. Global and category distance arrows change by 1 metre per click, 0.5 metres with Ctrl, or 3 metres with Shift; either left or right modifier works, and Ctrl takes priority when both are held. Category arrows leave Global at 0.5 m going right or 30 m going left. Larger adjustments stop at these endpoints; another outward click returns to Global. Disabling a category or the entity master switch preserves its range. **Reset Page** on Targets returns all five ranges to Global without changing the global distance. Existing saved preferences retain their global distance without a reset. Ranges are measured to the hit collider. A separate body check recovers players and creatures omitted from the game's interaction hit; closer blocks and entities still occlude them, including disabled target categories.

**Element order** cycles through all six top-to-bottom arrangements of Name, HP and Bar. Each element has its own visibility switch. Hidden elements, blank names and unavailable target information leave no blank rows: a bar-only HUD has a thin backing, name-only targets use a smaller panel, and an empty HUD has no background. The panel keeps its width and selected top/center/bottom alignment while its height changes. Effect docking and the settings preview use the same compact height; UL effects can remain visible with all three HUD elements disabled.

The **Effects** page controls UL's target effect group: visibility; Automatic, Above, Below, Left, Right or Native placement; alignment; icon direction; icons per line; gap from the HUD; and spacing between icons. Icons, values and timers move together. Automatic aligns with the selected preset, grows inward from corners, and places effects below top/middle presets or above presets in the lower half of the screen. It switches sides when manual offsets leave more room on the opposite side. Rows wrap to a compact shape; `0` icons per line means Automatic. The group follows HUD scale, stays inside the local player's viewport, and shrinks if it cannot otherwise fit. Explicit direction and placement choices remain configurable. **Native** restores UL's original effect layout. In UL, three sample tiles with sample values/timers preview these settings without reading an entity.

The **Colours** page controls health colouring for blocks and entities. HP numbers and bar fill are coloured by default; the target name has its own toggle and starts unchanged. **Damage colour bands** selects 2–16 equal damaged-health bands, defaulting to four, plus a separate full-health colour. A subtle segmented strip shows the damaged bands from low to high, followed by a separate full-health swatch. With the default palette, 75% to below 100% is yellow-green, 50% to below 75% is yellow, 25% to below 50% is orange, and below 25% is red. Full or above-maximum HP is white. Change the full, high, middle and low colours using twelve presets; damaged bands interpolate from low through middle to high. With two bands, only low and high are used. The palette preview cycles through full health and every damaged band, including while single-player is paused. Colour selectors also display their chosen tint.

Each colour can also be specified as `#RRGGBB` in the saved preferences for an exact custom palette. Uppercase and lowercase hex are accepted. HUD element opacity is preserved. Turning off health colours, or an individual element's colour toggle, restores that element's original colour. Targets without available HP keep their original name colour. Old preferences inherit the new defaults without a reset; saved explicit colour choices take precedence as usual.

The block HUD uses a compact translucent dark backing, outlined text, smaller HP numbers, and a thin durability bar. It has no menu header or border. The pause button inherits the native Options button. Settings follow the active UI automatically, using the game's fonts, arrow sprites, and buttons with UL's textured frames, vanilla 1.4/2.6's grey panels, or vanilla 3.5's native box backgrounds. The active tab is highlighted; UL uses its own normal, hover and selected tab sprites, while vanilla uses grey tab backgrounds. UL assets are referenced from the installed overhaul and are not bundled with Waila.

## Saved preferences

Preferences are saved to `Waila/Settings.xml` under the game's user-data directory, outside the mod folder. Updates to the mod preserve them. Installations sharing that user-data directory share Waila preferences. Settings belong to the client, not the world or server. Files are written only when leaving settings after an edit, using a unique temporary file and atomic replacement. Failed saves clean up their own temporary files and can be retried.

Invalid saved preferences produce a visible settings message and a `[Waila]` log entry. Waila uses built-in defaults for that session and preserves the invalid file; saving changed preferences keeps a `.invalid` recovery copy. If saving fails, the panel reports it, retains the active session settings, and lets you retry with Done.

## Settings.xml reference

For an exact custom palette, edit the saved `Settings.xml` while the game is closed. It uses a single `<wailaSettings version="1" ... />` root with the attributes below. The in-game controls cover every option.

| Saved attribute | Meaning |
| --- | --- |
| `enabled` | Enable the HUD. |
| `hotkey_key` | Unity keyboard/mouse key name, such as `H` or `Mouse3`; `None` by default. Escape, standalone modifiers and joystick key codes are excluded. |
| `hotkey_controller` | Mapped controller control, such as `Action1`, `RightBumper` or `LeftTrigger`; `None` by default. Set either this or `hotkey_key`, never both. |
| `hotkey_ctrl`, `hotkey_shift`, `hotkey_alt`, `hotkey_command` | Required keyboard modifiers, each `false` by default. Either side works; an unbound trigger cannot have modifiers. |
| `hotkey_mode` | `Toggle` (default), `HoldToHide` or `HoldToShow`. |
| `hidden_native_bar` | `false` keeps Waila's replaced native bar suppressed during keybind hiding; `true` restores it. |
| `hidden_effects` | `false` hides target effects during keybind hiding; `true` keeps them in their native position, provided effects are enabled. |
| `show_target_name` | Show the target name; default `true`. |
| `element_order` | `NameHealthBar` (default), `NameBarHealth`, `HealthNameBar`, `HealthBarName`, `BarNameHealth`, or `BarHealthName`. |
| `anchor` | Position preset, such as `Top`, `BottomRight`, `QuarterTopQuarterLeft` or `QuarterBottomQuarterRight`. |
| `x`, `y` | Fine offsets in UI units, from -4000 to 4000; default -180, -140 at `Top`. |
| `max_distance` | Global target distance in metres, from 0.5 to 30. Used by blocks, terrain and entity categories set to Global. |
| `creatures_distance` | Creatures/NPCs range: `Global` (default) or a distance from 0.5 to 30 metres. |
| `players_distance` | Player range: `Global` (default) or 0.5 to 30 metres. |
| `vehicles_distance` | Vehicle range: `Global` (default) or 0.5 to 30 metres. |
| `drones_distance` | Drone range: `Global` (default) or 0.5 to 30 metres. |
| `turrets_distance` | Robotic turret/sledge range: `Global` (default) or 0.5 to 30 metres. |
| `update_interval` | Seconds between target checks, from 0.05 to 1. Default configuration checks ten times per second. |
| `show_health_numbers` | Show remaining / maximum durability. |
| `show_health_bar` | Show the durability bar. |
| `health_colours` | Enable stepped HP colours. Off restores the original colours. |
| `colour_health_numbers` | Colour the HP numbers; default `true`. |
| `colour_health_bar` | Colour the bar fill; default `true`. |
| `colour_target_name` | Colour the target name; default `false`. |
| `health_colour_steps` | Number of damaged-health bands, from 2 to 16; default `4`. Full health is additional. |
| `health_colour_full` | Full-health RGB colour; default `#FFFFFF`. |
| `health_colour_high` | Highest damaged-health band; default yellow-green `#C6E666`. |
| `health_colour_middle` | Damaged-palette midpoint; default amber `#FFBE40`. |
| `health_colour_low` | Lowest damaged-health band; default red `#F04D40`. |
| `include_terrain` | Include terrain such as stone and dirt. |
| `show_blocks` | Show blocks, including terrain when `include_terrain` is enabled. |
| `show_entities` | Master switch for the entity groups below. |
| `show_creatures` | Show living zombies, animals and NPCs; traders show their name only. |
| `show_players` | Show other players using their player display names. |
| `show_vehicles` | Show vehicles and their condition. |
| `show_drones` | Show drones and their health. |
| `show_turrets` | Show deployed robotic turrets and sledges using their item durability. |
| `scale` | Additional Waila HUD scale, from 0.5 to 2. Default `1`. |
| `show_effects` | Show UL's entity effect group while Waila replaces the entity bar. |
| `effects_placement` | `Automatic`, `Above`, `Below`, `Left`, `Right`, or `Native`. |
| `effects_alignment` | `Automatic`, `Start` (left/top), `Center`, or `End` (right/bottom). |
| `effects_flow` | `Automatic`, `Right`, `Left`, `Down`, or `Up`; icons remain upright. |
| `effects_per_line` | Maximum icons before wrapping, from 1 to 16; `0` selects Automatic. |
| `effects_gap` | Gap between the HUD and effect group, from 0 to 64 UI units. |
| `effects_spacing` | Gap between effect tiles, from 0 to 24 UI units. |

Booleans accept `true` or `false`; decimals use a dot. Missing newer options inherit built-in defaults; explicit saved choices take precedence. Invalid values produce a settings error and preserve the original file. UI coordinates follow the game's HUD scale rather than physical pixels. Use the in-game position selector to reset offsets for a different preset.
