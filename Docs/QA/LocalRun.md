# Local server + client run: player UI and building checks

Run once per release. Use the private one-PC setup in the [runbook](Runbook.md#one-pc-indexed-local-clients-qa-131): one dedicated host on this PC and indexed local clients. Use disposable data for each process. Never use the user's game, saves or `.drn-data`. No publishing.

These checks cover what the editor can't show. The DarkRP HUD, the hotbar layout, inventory replies and every building policy need a dedicated host (`SERVER`) and a joined non-host client. The offline suites already cover the logic; this run checks that it works on screen and over the network.

## Before you start

1. `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/PreReport.ps1 -Role coordinator -Tests` passes on the commit you build. Write that commit down.
2. Fresh dedicated host with default settings, Building enabled, a map with flat open ground.
3. Client **A** and client **B**, both non-admin, joined to that host. A third admin client (**S**) only for the staff rows.
4. For each row, record: commit, time, client, what happened, a screenshot if anything is on screen. Mark a row **not run** rather than guessing. A row that needs a real key press counts as run only if someone pressed the key.

## 1. Startup and loading

| ID | Action | Expected |
| --- | --- | --- |
| start-1 | A joins for the first time. | Loading screen, then the DarkRP Next introduction. Only "DarkRP Next" branding. English text. |
| start-2 | A finishes or skips the introduction, then reconnects. | The introduction does not come back on its own. Help · Replay introduction in the city menu shows it again. |

## 2. Menu and controls

| ID | Action | Expected |
| --- | --- | --- |
| keys-1 | A presses **M**. | The city menu (Home) opens; M again or Escape closes it; aim and cursor return to normal. |
| keys-2 | A presses **F4** with no bind. | Nothing opens. The menu hint reads "M · DarkRP menu". Help shows how to use F4: `bind f4 rp_help`. |
| keys-3 | A runs `bind f4 rp_help` in the console, then presses F4. | F4 opens and closes the menu too. M still works. |
| keys-4 | In Settings · Controls, A sets the city menu to a key already bound to a game action (for example W). | The control shows a conflict message and stays off; the old key does nothing until A picks a free key. Function keys are offered only as console-bind choices. |
| keys-5 | A has a private reply waiting and presses **P**. | The private replies panel opens. P while typing in any text field types a "p" and opens nothing. |
| keys-6 | A opens Payments in the city menu and presses **Y**. | The payment form opens. P on the same page opens private replies, not payments. |
| keys-7 | A resizes the window to a small resolution and reopens the menu. | Rail, Home and topic pages fit; long labels wrap; nothing is cut off or overlaps. |

## 3. HUD and notifications

| ID | Action | Expected |
| --- | --- | --- |
| hud-1 | A spawns. | Vitals card (health, armour), wallet, salary and job title are shown and update when they change (take damage, get paid, change job). |
| hud-2 | A takes a Courier job and starts a route. | The courier indicator shows distance and compass direction; it disappears when the route ends. |
| hud-3 | The host sends A a notice (any job change or refusal below). | One notice, readable, gone after a few seconds. B sees nothing. |
| hud-4 | In Settings · HUD, A changes HUD scale to 80, turns off portrait, wallet and salary, then turns on compact status. | Each change shows at once. The settings survive a reconnect; turning them back restores the default HUD. |

## 4. Hotbars and weapon selection

| ID | Action | Expected |
| --- | --- | --- |
| bar-1 | A looks at the bar after spawning. | 10 slots with keycaps 1–9, 0; key 0 selects slot ten. |
| bar-2 | A presses Alt+1, Alt+2, Alt+3, then Alt+4. | Bars switch for 1–3; Alt+4–0 does nothing; Alt alone still walks. With the toolgun out, Alt+number is ignored. |
| bar-3 | A scrolls the mouse wheel, then presses Mouse4. | Wheel cycles owned weapons on the active bar; Mouse4 returns to the previous weapon. |
| bar-4 | A empties a slot, runs out of a food item, and dies holding a weapon. | Empty slot shows the dashed vacancy; food at 0 shows "0"; the lost weapon shows "!". |
| bar-5 | A presses **H**. | Hotbar management opens; changes are saved by the host and are still there after a reconnect. With the cursor shown, the three bar dots switch bars and never equip. |

## 5. Inventory and equipment

| ID | Action | Expected |
| --- | --- | --- |
| inv-1 | A opens Inventory from the menu. | Item grid with paging; only categories A owns are listed; search, sort, Equipped and Favourites filters work. |
| inv-2 | Arrow and Page keys inside Inventory, Equipment and Settings. | Focus moves between that screen's controls; it never jumps to another menu page. |
| inv-3 | A equips armour on the Inventory page, then unequips it. Before the run, give A a saved profile that holds weapons in the old Primary, Secondary or Melee slots. | Equipment shows Armor only, with no Primary, Secondary or Melee slots (user decision 180aac3). Special or Job appear only once A owns eligible gear. The slot fills and empties, and HUD armour follows. Each weapon from an old slot is in the item grid exactly once; after a reconnect the counts are unchanged. |
| inv-4 | A dies and respawns wearing armour. | Equipment is reapplied as the host decides; no duplicate items. |
| inv-5 | A gives an item to B; A discards one item. | B receives it once; A's count drops once. Private replies tell only the player concerned. |
| inv-6 | A puts a gear item on the hotbar and uses it. | Use toggles it equipped and unequipped. |

## 6. Scoreboard

| ID | Action | Expected |
| --- | --- | --- |
| board-1 | A holds the Score key, then presses **O**. | Hold shows it while held; O toggles it open and closed. |
| board-2 | A is a Courier, B a Citizen. | Players are grouped under their public job (Courier, Citizen) in job order, for both viewers. |
| board-3 | A opens B's player details. | Name, job and only public information. No staff actions for a non-admin. |
| board-4 | S (admin) opens the scoreboard and the staff desk. | Staff badge and staff actions shown to S only; A and B never see them. |

## 7. Q and C building menus

| ID | Action | Expected |
| --- | --- | --- |
| build-1 | A opens Q. | Sandbox's spawn menu opens, filtered (patch 0005): unapproved tools are hidden. Building guide and Physics pages open in the city menu. |
| build-2 | A spawns an ordinary prop, a builder shape and a chair entity. | Each works and A owns it. |
| build-3 | A holds C over an own prop and over B's prop. | The inspector opens. The Access line says yours / shared / city / view only correctly. B's prop shows no editing actions for A. |
| build-4 | A shares one prop with B (axis locks), then revokes. | B can use axis locks on that prop only, then on neither. |
| build-5 | A pastes a dupe of plain props. | The paste works. |

## 8. Building refusals

The host refuses these and A sees one short English reason as a notice. B sees nothing. A held trigger or a second layer refusing the same action shows one notice, not several.

| ID | Action | Expected notice for A |
| --- | --- | --- |
| deny-1 | A selects an unapproved tool through a hotbar slot or stored preset (for example ThrusterTool). | Mode unchanged. "That tool isn't available in this city." WeldTool from Q still works on own props. |
| deny-2 | The operator turns Building off (config reload) while A holds WeldTool; A welds two props, then Q-spawns a prop. | Both refused. "Building is turned off in this city right now." |
| deny-3 | A runs `spawn entity:weapons/M4a1/m4a1.sent`; then the same through Q's SpawnerTool. | Nothing granted or placed. "Refused: it contains a part this city doesn't allow, such as machinery or a weapon." |
| deny-4 | A pastes a dupe containing a thruster. | Nothing placed. Same "part this city doesn't allow" notice. |
| deny-5 | A pastes a prefab-linked dupe. | Nothing placed. "Refused: the saved creation links to a prefab. Save a plain copy and try again." |
| deny-6 | The operator sets a restricted model policy; A Q-spawns a blocked model. | Nothing placed. "That model isn't allowed in this city." |
| deny-7 | A places props rapidly past the burst limit. | Placement stops. "You're placing too fast. Wait a moment and try again." |
| deny-8 | A uses a tool preset with a value out of range. | Nothing placed or changed. "A tool setting is out of range. Reset the tool or pick another preset." |
| deny-9 | MaterialTool with a workshop material not yet on the host: during the download, turn Building off or revoke the share. | Material not applied. |

## After the run

Disconnect the clients, stop the host, check that no session is left, and delete only this run's disposable data. Send the results table to the roles concerned: HUD (sections 3–4), Client UI (2, 5), Scoreboard (6), Addons (1, 7), Protection (7–8), Settings (keys-4, hud-4).
