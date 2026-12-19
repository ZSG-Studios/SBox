# UI Tools shot list
Commit the code is at: HEAD (UI Tools work up to the commit that adds this list)
UI-Matrix rows: Q menu · Tools tab (list, tool sheet, presets) · Tool helper card · C card · Builder wheel (not seen here) · Middle-mouse tool picker

## Setup (once)
- console: `rp_dev_session 1`
- Open Q on the Tools tab (no key): run_csharp `side-session-notes/local_21d23f76-0d0c-464f-aafe-db2e2359d613/uitools-open-q.cs` (sets the `drn.ui.spawn.tab` cookie to `tools` and pins SpawnMenuHost open).
- Pick a tool (replace the class name): run_csharp
  `var inv = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); inv.SetToolMode( "ropetool" ); await Task.Delay( 800 ); return inv.GetWeapon<Toolgun>()?.GetCurrentMode()?.GetType().Name;`
  Class names: `buildertool`, `ropetool`, `slidertool`, `elastictool`, `weldtool`, `ballsockettool`, `nocollidetool`, `removertool`, `colourtool`, `materialtool`, `inflatortool`, `lighttool`, `buttontool`, `cameratool`, `duplicatortool` (check `[ClassName]` in `Code/Weapons/ToolGun/Modes` if one returns the old mode).
- Scroll the sheet or grid from script by setting the DrnScrollArea's ScrollOffset, then shoot after a frame. (Editor shots of a script scroll may not redraw; see Theme's note in Docs/Client.md.)

## Shots
| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Tools · Builder sheet | `buildertool` | Shape is one drop-down (not 19 wrapping chips); Wall Thickness and Grid sliders; Snap and Symmetrical are switches; Material shows the grid full width (5 columns at 1920×1080); Surface is chips or a drop-down; Tint swatch and field; Physics switches |
| 02 | Tools · material grid · top | Builder or Rope, sheet scrolled to the Material row | search, category chips with counts, tiles in a square grid with a name under each; the current material has the accent border and a check and is the same size as the others; **swatches with no colour texture show the texture glyph, not orange stripes** (glass, water) |
| 03 | Tools · material grid · bottom | scroll the grid to its end | last row fully drawn, "Show 60 more" centred under it, end padding below |
| 04 | Tools · material grid · search | type "metal" through the DrnSearch's Value from script | only metal entries; the All chip count matches |
| 05 | Tools · Rope sheet | `ropetool` | Slack, Radius sliders; Rigid switch; Tint; material grid with "Rope looks" first |
| 06 | Tools · Slider sheet | `slidertool` | Friction, Radius; Collision switch; the "Limited" group header with its switch first, Min and Max length shown only when it is on |
| 07 | Tools · Elastic sheet | `elastictool` | Frequency, Damping, Radius; Stretch only switch; Tint (orange); material grid |
| 08 | Tools · Weld, Ball Socket | `weldtool`, `ballsockettool` | one switch each (Rigid, Enable Collision) |
| 09 | Tools · Colour | `colourtool` | Colour swatch plus hex field |
| 10 | Tools · Material tool | `materialtool` | material grid (no rope looks) |
| 11 | Tools · Light | `lighttool` | Type chips (Point, Spotlight); Rope Length only for Point, Angle only for Spotlight; Input key capture; Toggle switch; Light group; Animation group header with its switch, Pattern drop-down (4+ patterns) shown only when on; Cast Shadows chips or drop-down |
| 12 | Tools · Button | `buttontool` | Button kind chips or drop-down from the local `.btndef` files; Mode (Hold, Toggle) chips |
| 13 | Tools · Camera | `cameratool` | View key capture; FOV slider; Static and Toggle switches; Tracking group header switch; Target, Speed, Range, Return shown only when on |
| 14 | Tools · no settings | `removertool`, `nocollidetool`, `inflatortool` | the sheet says the tool has no settings; presets row still shows |
| 15 | Tools · presets · saved | `buildertool`, Q on Tools, then `rp_dev_tool_preset save Test` (and `rp_dev_tool_preset apply Test`) | a "Choose a preset" drop-down appears above the name line with "Test" checked when opened |
| 16 | Tools · presets · delete confirm | `rp_dev_tool_preset delete` (shoot the dialog), then press Cancel; `rp_dev_tool_preset defaults` resets the sheet | Theme's DrnConfirm dialog "Delete this preset?" over a scrim with Cancel and a red Delete; Cancel leaves the preset |
| 17 | Tool helper card | close Q with the toolgun out | card shows the tool's name and actions; no F6 text |
| 18 | C card · city object | aim at a map prop or ATM, open C through ContextMenuHost from script (as ui-spawn/63) | Owner reads "City", Access "City object"; a non-admin sees no actions; uses Theme spacing (69a81f4) |
| 19 | Middle-mouse tool picker · open | toolgun out with a tool that has no wheel (e.g. `ropetool`), then `rp_dev_tool_wheel 1` | wheel centred on screen, one slot per approved tool with its icon, the current tool named in the middle with "Point at a tool"; refused tools dim; the cursor shows; slots keep one size |
| 20 | Middle-mouse tool picker · pointing | with it open, run_csharp: find the `DrnBuilderWheelTools` under the HUD canvas and call its private `Choose( 2 )` by reflection (or click a slot with the cursor if Screen Check can); then open it again and run `rp_dev_tool_wheel 0` | clicking a slot picks that tool (the sheet and helper card follow) and closes the wheel; `rp_dev_tool_wheel 0` closes it with no change |
| 21 | Tools · Wiring entry | Q Tools tab, press the "Wiring" row (last group) | a Wiring group with one row; the right pane shows "Wiring", one caption line and four numbered steps; no other tool row looks selected |
| 22 | C card · Wiring section | tool gun out (any tool), `rp_dev_wiring_setup` (box with a Button and a Light ahead), open C, select the Button (click it, or run_csharp `Game.ActiveScene.Get<SpawnMenuHost>().SelectObject( <button root> )`) | under Wiring: the Button's output (Pressed) as a row with a radio mark, the Light's inputs not here; a cable marker chip over the Button naming "Out: Pressed" |
| 23 | C card · link pending | press the Pressed row, then select the Light | the Button marker icon turns accent; dotted preview from it toward the cursor; on the Light's card "Link to" lists its inputs (e.g. On, Toggle) and "Cancel link" |
| 24 | C card · linked | press an input | a "Link sent" line; after the host answers, the wire row "Pressed · Button → On · Light" with an unlink icon on both cards; markers over both ends |
| 25 | C card · refused | try to link to a city object or the same object | one muted line with the reason ("City objects can't be wired." / "Link two different objects."); nothing linked |

Every shot at `rp_dev_viewport 1920 1080`, `1024 768` and `2560 1080`, 130% scale, Gray or Golden Dawn, and high contrast. Shots 07–14 need 1920×1080 default only, unless something looks wrong.

## Buttons to click (through their handlers)
- A material tile (sets the tool's material; the check moves, nothing resizes); a category chip; "Show 60 more".
- A setting switch (value flips); a drop-down (opens Theme's popup, the chosen row checked).
- Preset Save, Defaults (the reset arrow), Delete → Cancel, Delete → Delete.

## Not seen here (needs real keys, focus or a second player)
- The real mouse click with the tool gun (LocalRun 63c for rope).
- The real middle-mouse press and release that opens and picks in the tool picker, and the builder wheel (held key), key capture, slider drag, mouse-wheel scrolling of the sheet and grid.
- C card "View only" for another player's prop (second player).
- Wiring to another player's prop (host refusal and its reason; needs a second player and Protection's reason code).

## U3-28: can the inherited C inspector retire? (code review, 2026-12-19)
The C card (DrnObjectCard) and pick layer (DrnPickLayer) are mounted inside Sandbox's `ContextMenuHost` by UI Spawn's DrnSpawnRouter (`Attach`). Every part of that host a player could see or use, and what covers it:

| Inherited path (Sandbox, `Code/UI`) | How a player reaches it | Covered by | State |
|---|---|---|---|
| Pips and pip overlay (`Pips/ui`), mid-pip pickers, float scrubbers, wire markers | hover objects in C | hidden by DrnSpawnHide.scss (`.pip-overlay`) and inline in `Attach`; hover and click selection by DrnPickLayer | covered |
| Tools panel (`.tools-menu-slot`, ToolsMenu moved in by `MoveToolsMenu`) | C with the tool gun | hidden (sheet and `Hide( ToolsParent )`); tools live in the Q Tools tab | covered |
| Settings menu bar (`.settings-bar`, IMenuBarEvent menus: Client, NPCs, Server, addons) | top of C | hidden (sheet and inline); Settings and staff pages replace them | covered |
| Right-click popup (`Inspector.OpenContextMenu` → `ContextMenuProviders.Build`) | right-click a pip | pips are hidden, so it can't open; `CloseSandboxPopups` deletes one if it does; the card lists the same ContextMenuAttribute providers as buttons | covered |
| GameObjectInspector (property editor) | only from stock SpawnMenu's ToolsTab | stock SpawnMenu hidden; the Q Tools tab's DrnToolSheet replaces it | covered |
| "Owned by X" label (`UI/OwnerLabel`, a PanelComponent in `Assets/scenes/system.scene`) | hover an owned object in C | **gap**: it still draws. HUD's DrnHudMount mounts DrnOwnerLabel only when Sandbox's OwnerLabel is absent, and it is present, so the inherited label shows beside the card's Owner row. Fix belongs to HUD (hide `HudElement.OwnerLabel` in DrnHudVeto and always mount DrnOwnerLabel, or drop it in C since the card says the owner) | **open: HUD** |
| Hover and selection outlines (`SpawnMenuHost` HighlightOutline), InspectCursor (mouse ray, drag, world tool input) | C | world rendering and input, not UI panels; kept from Sandbox under the SpawnMenuHost ruling (2026-12-18) | kept |

**Is retiring still wanted?** No, as long as the owner-label gap is closed. Under "only DarkRP Next UI" what players see in C is then only ours; `ContextMenuHost` remains an invisible container that supplies the cursor ray, selection state, outlines and Sandbox's world tool input. Retiring it outright would need a Sandbox extension point (SpawnMenuHost hard-codes `SwitchMode( "ContextMenuHost" )` for the C key, and InspectCursor, OwnerLabel and Vitals test `GetActiveMode() is ContextMenuHost`), so it would be a Sandbox Core change with no visible gain. Recommendation: record U3-28 as "kept as an invisible host", with the owner label routed to HUD.

## Rows and how each is seen (2026-12-19)
| Status row | Shots here | Needs the user / LocalRun |
|---|---|---|
| R-09 material placeholders, per-tool settings | 01–14 | — |
| U3-06 materials selection | 02–04, 10 | — |
| U3-11 tool list, sheet, helper card | 01–14, 17 | key capture, slider drag (needs the user) |
| U3-12 presets | 15–16 (`rp_dev_tool_preset`) | — |
| U3-13 colour selection | 09 | — |
| U3-23 wiring | 21–25 (`rp_dev_wiring_setup`) | LocalRun 92 (another player's prop) |
| U3-24 builder shape wheel | none: Sandbox's BuilderTool closes the wheel unless the tool menu key is held | needs the user (hold middle mouse with Builder) |
| U3-25 / U1-35 middle-mouse tool picker | 19–20 (`rp_dev_tool_wheel`) | real middle-mouse press (needs the user) |
| U3-26 material/resource dialogs, presets, popups | 02–04, 12, 15–16 | — |
| U3-28 inherited inspector | 18 and the write-up above | — |
| U6-27 per-tool run | 01–14 select each tool | LocalRun: each tool's action with the real mouse, and a late permission change (needs the user) |
| U3-21 / U3-22 C card details and actions | 18 | LocalRun 63a and the "View only" row (second player) |
