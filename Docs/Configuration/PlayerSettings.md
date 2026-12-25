# Player settings and controls

Player settings are client-side preferences for one Steam account. The server never reads or trusts them; every gameplay action is still checked on the server. Operators have nothing to configure here.

The settings screen (city menu → Settings) edits them. Code reads them through [`DrnPlayerSettings`](../../Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.cs) and [`DrnControls`](../../Code/Roleplay/Configuration/Preferences/DrnControls.cs). The full list lives in one place: [`DrnSettingsCatalog`](../../Code/Roleplay/Configuration/Preferences/DrnPlayerSettings.Model.cs). Keep this page in step with it.

## Where values are stored

| Store | Cookie | Edited through |
| --- | --- | --- |
| Settings record | `drn.ui.settings.v1.<account>` | `DrnPlayerSettings.Begin` / `Apply` |
| Color palette | `drn.ui.v1` | `DrnTheme.TryApply` |
| HUD choices | `drn.ui.hud.v1.<account>` | `DrnHudChoices.Begin` (draft) |
| Hotbar display | `drn.ui.hotbar.v1.<account>` | `DrnPreferences.HotbarBinding` |
| Inventory key (legacy) | `drn.ui.inventory-key.v1.<account>` | Mirrored from the settings record on Apply |

The settings record format is `1|<revision>|id=value;id=value`. Only values that differ from the default are written. Entries this build does not know are kept on save, so an older build never erases a newer build's settings.

## How saving works

- **Preview.** While the settings screen holds a draft, `DrnPlayerSettings.Effective` returns the draft value, so the HUD and menus show the change live. The saved value is unchanged until Apply. `draft.Changed(id)` tells the screen which values are unsaved.
- **Apply.** Refused if two DarkRP Next shortcuts share a key. Otherwise the record is written with the next revision and read back; if the readback differs, nothing changes and the previous values stay in use.
- **Outside changes.** If the record changed since the draft began (another game window, a manual edit), Apply saves nothing. The draft moves onto the new values, keeping only the edits that still differ, and the screen asks the player to review and apply again.
- **Cancel.** Drops the draft. Saved values were never touched.
- **Reset.** Per setting, per group or everything, back to defaults. Reset is a draft edit: it can be undone and needs Apply.
- **Undo.** Reverts the last draft edit, including a reset.
- **Reconnect.** Values are read again for the account on join. A missing record means all defaults.
- **Unreadable record.** Defaults are used and `NeedsRepair` is true. The damaged record is not overwritten until the player applies.

## Appearance

| Setting | Default | Choices | Takes effect | When off, missing or unreadable |
| --- | --- | --- | --- | --- |
| `appearance.palette` · Color preset | Default | Default, Gray, Dawn, custom | Live | A damaged palette, or one with unreadable contrast, falls back to the default colors without overwriting the saved one. |
| `appearance.scale` · Interface size | 100 | 80 to 130 in steps of 5 | Live | Sizes every menu and the HUD. |
| `appearance.reducedMotion` · Reduce motion | off | off, on | Live | Menus and the HUD keep their normal transitions. |
| `appearance.highContrast` · High contrast | off | off, on | Live | The selected color preset is used as is. |

## HUD

| Setting | Default | Choices | Takes effect | When off, missing or unreadable |
| --- | --- | --- | --- | --- |
| `hud.portrait` · Show portrait | on | on, off | Live | Name, job and health stay visible without the portrait. |
| `hud.wallet` · Show wallet | on | on, off | Live | If the saved choice cannot be read, wallet and salary stay hidden rather than revealed. |
| `hud.salary` · Show salary | on | on, off | Live | As wallet. |
| `hud.objectives` · Objective indicators | on | on, off | Live | Off hides optional objective markers only. Job-critical and combat feedback stay visible. |
| `crosshair.style` · Crosshair | dot | dot, weapon, none | Live | The DarkRP Next dot is drawn. "weapon" is the weapon's own reticle, which keeps spread, lock-on and throw cues. |
| `crosshair.color` · Crosshair color | white | white, accent, green, yellow, red, cyan, magenta | Live | White. "accent" follows the color preset. |
| `crosshair.size` · Crosshair size | 100 | 50, 75, 100, 150, 200 | Live | Drawn at 100%. |
| `crosshair.opacity` · Crosshair opacity | 100 | 25, 50, 75, 100 | Live | Fully opaque. |

HUD reads the crosshair through `DrnCrosshairPreference` (`Style`, `Tint` (null means accent), `Size`, `Opacity`, `Revision`).

## Hotbar

| Setting | Default | Choices | Takes effect | When off, missing or unreadable |
| --- | --- | --- | --- | --- |
| `hotbar.display` · Hotbar visibility | Always | Always, On selection | Live | Choices the current HUD cannot show are not offered. |
| `hotbar.numbers` · Shortcut numbers | on | on, off | Live | Shown when the HUD cannot hide them. |
| `hotbar.indicator` · Active bar indicator | on | on, off | Live | Shown when the HUD cannot hide it. |

## Notifications

| Setting | Default | Choices | Takes effect | When off, missing or unreadable |
| --- | --- | --- | --- | --- |
| `notify.level` · Notifications | all | all, important | Live | Important keeps payments, arrests, warnings, staff messages and replies to your own requests. There is no "none": necessary feedback always shows. |
| `notify.replyToast` · Private reply alert | on | on, off | Live | No pop-up when a reply arrives. The reply is still kept and the replies key still opens it. |

## Controls

| Setting | Default | Allowed keys | Console command | Purpose |
| --- | --- | --- | --- | --- |
| `controls.city` · City & Roleplay menu | M | Any offered key | `rp_help` | Opens the city menu. |
| `controls.cityAlternate` · City menu (second key) | off | Any offered key | `rp_help` | Optional second key for the city menu. |
| `controls.inventory` · Inventory | off | off, I, K | none | Opens Inventory directly. Off by default so it never takes a key silently. |
| `controls.replies` · Private replies | P | Any offered key | none | Opens private replies when one arrives. |
| `controls.repliesAlternate` · Private replies (second key) | off | Any offered key | none | Optional second key for private replies. |
| `controls.scoreboardToggle` · Toggle scoreboard | O | Any offered key | `rp_roster` | Opens or closes the scoreboard. Holding Score (Tab) still works. |
| `controls.hotbarManage` · Manage hotbars | H | Any offered key | none | Opens quick hotbar management. |
| `controls.hotbar1` – `controls.hotbar3` · Select hotbar 1–3 | Alt+1, Alt+2, Alt+3 | off or Alt + a digit | none | Makes that hotbar active. |

The key picker offers A–Z and 0–9 as normal choices (`DrnControlCatalog.Keys`). F2–F9 are accepted but kept in a separate list (`DrnControlCatalog.ConsoleBindKeys`); a picker that shows them must label each one "F4 (needs console bind)" using `DrnControlCatalog.ChoiceLabel`. Escape, Enter, Tab, the console key, F1 and F10–F12 belong to the platform, chat or common overlays and are never offered. Alt can only be combined with a digit, because Alt alone is Walk and construction Snap.

Every control takes effect on the next frame after Apply. **When a control is off, console-only or in conflict, it does nothing** and its menu route still works (Inventory and private replies from the city menu, the scoreboard Score key, hotbar selectors on the HUD).

### F-keys are console binds only

On the target engine (sbox-public), F1–F12 never reach game input. So:

- **No default uses an F-key.** The city menu is M; private replies are P.
- **A player may still pick F2–F9**, but the settings screen warns that the key will do nothing from this setting. The value is saved (it is a warning, not a conflict) and `DrnControls.State` reports `ConsoleOnly`.
- **To use an F-key, bind it in the console.** The warning gives the exact command where one exists, for example `bind f4 rp_help` for the city menu or `bind f5 rp_roster` for the scoreboard. Inventory, private replies and hotbar controls have no console command yet, so the warning asks for a letter or number key instead.
- Prompts should never show an F-key as a working shortcut. `DrnControls.Label` returns an empty string for a console-only control; show the bind hint from `DrnControls.Explain(control).Conflict.Message` instead.

### Conflicts

- **Duplicate:** two DarkRP Next controls use the same key. Apply is refused until one changes. This applies to F-keys too.
- **Game action:** the player's own s&box bindings (Options → Controls) already use that exact chord, for example Q for the spawn menu. The DarkRP Next control stays inactive and the settings screen says which action owns the key. DarkRP Next never rebinds or overrides a game binding. Game bindings are rechecked every second, so freeing the key in Options brings the control back without reapplying.
- **Console only:** an F-key, as above. A warning; Apply still saves.
- Alt+digit is an exact chord. It does not conflict with Slot1–Slot0 or Walk; the hotbar resolver checks `DrnControls.AltHeld` and skips ordinary slot activation while Alt is held.

Shortcuts never fire while a text field has focus, with Ctrl or Shift held, or while a controller is in use. Controller players use the menu routes.

The project's own input file binds T to both Symmetry and Spray. That pre-dates this model and is outside DarkRP Next controls. Nothing reads Spray yet, so Settings and Help do not list it and it raises no conflict; its action and a saved key stay.

"Interface size" is the only size option. A saved HUD size becomes the Interface size once, if that is still 100%; the old `hud.scale`, `appearance.qWidth` and `appearance.qSidebar` keys are dropped at the next save.
