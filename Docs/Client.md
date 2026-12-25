# Client UI

[CityOverlay](../Code/Roleplay/Client/CityOverlay.cs) and the [city guide](../Code/Roleplay/Client/CityHelp.razor) provide common presentation. Each feature keeps its panels, code-behind and styles together in its module.

| Feature | Client files |
| --- | --- |
| [Communication](../Code/Roleplay/Modules/Communication/Client/) | CityNotices |
| [Economy](../Code/Roleplay/Modules/Economy/Client/) | PaymentForm |
| [Jobs](../Code/Roleplay/Modules/Jobs/Client/) | JobPicker |
| [Moderation](../Code/Roleplay/Modules/Moderation/Client/) | StaffComposer, StaffInbox, StaffText and the staff message receiver alongside ReportPanel |
| [Voting](../Code/Roleplay/Modules/Voting/Client/) | CivicBallotPanel and CivicBallotView |

Keep the Razor namespace `DarkRPNext.Client` aligned with the C# partial class. Keep each `.razor.scss` companion beside its `.razor` file and match the root selector to the component name. The [English](../Localization/en/) and [French](../Localization/fr/) guide and job picker catalogs retain their existing keys.

## Shared client services

Use these instead of building your own. Ask the owning role for a change; don't edit their files.

| Service | Owner | Entry | Purpose |
| --- | --- | --- | --- |
| M-menu shell and page routing | Client UI | `CityHelp` (`CityHelp.Shell.cs`), `CityHelpPageHost` | Mounts `Drn<Id>Page` by rail id beside the rail. A page may declare `[Parameter] Action<string> Navigate`. Others switch the shell with `CityHelp.ShowPage( id )` or `CityHelp.TryOpenPage( id )`. Business and Services entries appear once their page compiles in. |
| Overlay ownership | Client UI | `CityOverlay` (`ActiveOverlay`, `ReportOpen`, focus helpers) | Which full-screen DarkRP Next overlay owns input and focus right now. |
| Private replies | Client UI | `PrivateReplies.Deliver`, `UnreadCount( scene )`, `OpenFromMenu( scene )` | The private reply reader and its unread chip; Home's unread count and Open button. |
| Key capture | Client UI | `DrnKeyCapture` (`Capturing`, `HoldsKeys`, `Cancel()`) | While Settings · Controls captures a key, no shortcut fires; check `HoldsKeys` before acting on a key. |
| Controls (every rebindable key) | Settings | `DrnControls.Pressed/Held/State/Binding( DrnControl )`, `DrnControlCatalog.Every`, `DrnGameControls` | Every DarkRP Next and engine key, rebindable in Settings · Controls. Never read a hard-coded key. |
| Player preferences | Settings | `DrnPlayerSettings` (`Begin/Apply/Cancel`, `Compact`, `Revision`), `DrnSettingsDraft` | Saved per-player settings with draft, Apply, Discard and Undo. Crosshair values are under `drn.ui.crosshair.*`. |
| Theme, palette, high contrast, compact | Theme | `DrnThemedPanel`, or `DrnThemeSheet.Bind( panel, ref sheet )` plus `DrnThemedPanel.ComponentSheet` | Live palette for the `drn-*` classes. No inline colours. |
| Theme components | Theme | `DrnPage`, `DrnCard`, `DrnButton`, `DrnTabs`, `DrnToggle`, `DrnSelect`, `DrnPager`, `DrnSettingRow`, `DrnSettingNote`, `DrnListRow`, `DrnBadge`, `DrnEmptyState`, `DrnConfirm`, `DrnMenuPopup` and the rest of `Client/Interface/Theme` | Shared building blocks; see [Theme components](#theme-components). |
| Item tiles | Theme | `DrnItemTile`, `DrnItemTints` | One square tile for inventory, equipment, shop and hotbar items: icon, name, amount. |
| Item → icon and category mapping | UI Inventory | `DrnItemLook.Product( id, ... )` → `DrnItemVisual` | The one mapping from an item ID to its tile art, glyph and tint. Display only. |
| Notices | HUD | `DrnNotify.Show` on the client, `DrnNotify.Send` / `SendAll` from the host (`HUD/DrnNotify.cs`), drawn by `DrnNotices`; Sandbox messages are taken over too | Short HUD notices, including building refusals. Sandbox's own panel never shows (`DrnHudVeto`). Over an open menu the newest two show at the free spot nearest the bottom right corner (`DrnNotifySpot`). |
| View size | Theme | `view W H` in `Tools/Checks/lib.sh` (`Editor.SceneViewWidget.Current.SetForceResolution`) | Editor only: gives the game view a real size for UI-Matrix shots; `view 0` restores the user's choice. It is not a console command in the game. |
| Look preview | Theme | `rp_dev_look <default\|gray\|dawn> [scale] [contrast 0\|1] [compact 0\|1]`, `rp_dev_look reset` (`DrnDevLook`) | Editor only: preview colour preset, interface scale, high contrast and compact layout for UI-Matrix shots without saving anything. Scale applies when a menu next opens; opening Settings ends the preview. |
| Dev session focus | Server (Core) | `DrnFocus.Has`, `rp_dev_session 1` | Treats the unfocused editor as focused during dev-session checks; equals `Application.IsFocused` elsewhere. |
| Dev Building off | Protection | `rp_dev_building 0` or `1` (`DrnBuildingSwitch`) | Editor dev session only: 0 makes BuildAccess treat Building as off (tool use and spawns refused with the BuildingOff notice); 1 restores the setting. |

## M-menu keys

Open the menu with its Settings · Controls key (M by default; `rp_help` also works, and `bind f4 rp_help` adds F4). Outside a text field, Left and Right step through the rail in its order (Home first, addon pages before Help and Settings, wrapping round), Up and Down scroll, and Escape closes the open popup first, then the menu. Pages own their own keys.

## M-menu shell: retiring CityHelp's live core (R-11)

`CityHelp` still hosts the shell, but most of its code served the old topic views, which no longer render: only the Home frame (rail and pages), Settings, the build workspace and the build guide do. Each remaining piece moves to the owner below, or goes. Each step lands with PreReport `-Paths -Tests` green; a step that changes what a QA check expects goes to QA v2 first. Line counts are `CityHelp*.cs`.

| Piece | Today | Owner after | Step |
| --- | --- | --- | --- |
| Opening and routes (`Toggle`, `TryOpenPage`, `ShowPage`, `TryOpenShop`, `TryOpenGarage`, `TryOpenBuild`, `TryOpenInventoryShortcut`, `OpenMealShortcut`) | Mostly shell; `TryOpenShop` rebuilt the Shop topic through `Restore` | Shell (`CityHelp.Shell.cs`): every route opens Home with a rail page | 3: `TryOpenShop` → `TryOpenPage( "shop" )`; `Restore`, `Bookmark` return trips and `CityOverlay.OpenBookmarked` deleted (no screen set a bookmark any more) |
| `SessionValid` (every frame) | About 320 lines checking old topic state | Shell: account change, build workspace, build-guide return, fresh-Home focus | 3 |
| Visit lifecycle (`BeginVisit`, `TopicVisit`, `OnDestroy`, `Close`) | `BeginVisit` resets about 230 lines of topic state, which keeps that state alive | Shell: one menu visit, reset of shell state only | 4 |
| Cover hooks (`ResumeAfterCover`, `RememberPageFocus`, `RememberReceiptFocus`, `PropertyAccessReturnHint`, `InventoryReturnPage`, `ReplyTaskKey`) | Restore old topic focus after private replies or a report cover the menu | Shell: focus goes back to the open rail page; receipt, property and inventory return hints go (pages own their focus). Callers: `PrivateReplies` (Client UI), `ReportPanel` (Scoreboard) | 5 |
| Reply hooks from `GameManager` (`SetHeldItems`, `SetFoodOffer`, `HideNearbyRolls`, `IsCurrentReviewedDiscard`, `ShowCourierDistance`) | Feed old Inventory, food and courier topic views | The pages (UI Inventory, Survival, UI Commerce Jobs) or HUD; CityHelp's copies become no-ops once each owner confirms its own handler, then the caller's owner removes the call | 6 |
| Keys (`HandleShortcut`, `HandleHomePad`, `OnUpdate`/`SharingReturn`, Home focus returns `restoreLink`/`padReturn`) | Rail and pad keys plus old focus-return paths | Shell: rail keys, Escape, controller rail focus | 7 |
| Home frame (`HomeStats`, profile card, rail, `BindTheme`, `BarPreferencesFor`) | Shell | Shell (stays) | — |
| Settings (`ColorSession`, `DrnSettings`/`DrnPreferences` embedding) | Shell | Shell (stays) | — |
| Build workspace and build guide (`CityHelp.Workspace.cs`, `BuildGuide.cs`, `ToolShortcuts.cs`, `Physics.cs`) | Hosted in the shell frame | Shell for now; a split is for UI Tools and Protection to ask for | — |

When only the "stays" rows are left, `CityHelp` is renamed to the shell's own name and the old `drn.cityguide.*` keys it no longer uses are removed.

## Theme components

Shared design system in [Client/Interface/Theme](../Code/Roleplay/Client/Interface/Theme/). Use it for every new DarkRP Next screen instead of fixed colors or one-off controls. [DrnThemeGallery](../Code/Roleplay/Client/Interface/Theme/DrnThemeGallery.razor) shows all of them together; add it to a GameObject with a ScreenPanel to look (set `PreviewWidth` to check a narrow layout).

### How colors work

The player's palette is `DrnTheme.Current` (eight saved colors; saved `drn.ui.v1` palettes load unchanged). Derived tokens are computed, never saved: `Muted` (secondary text, kept at 4.5:1 on Panel and Raised), `Line`, `Hover`, `Selected`, `Scrim`, and an ink for each fill (`AccentInk`, `SuccessInk`, `WarningInk`, `DangerInk`).

[DrnThemeSheet](../Code/Roleplay/Client/Interface/Theme/DrnThemeSheet.cs) turns the palette into a runtime stylesheet of `drn-*` color rules, including hover, focus, selected and disabled. [DrnComponents.scss](../Code/Roleplay/Client/Interface/Theme/DrnComponents.scss) holds the layout for the same classes. A palette change swaps the sheet; panels need no rebuild and no inline `style` colors.

To use the classes on your own elements, either inherit `DrnThemedPanel` (`@inherits DrnThemedPanel`, call `base.Tick()` if you override Tick) or, in a PanelComponent, load `DrnThemedPanel.ComponentSheet` and call `DrnThemeSheet.Bind( Panel, ref sheet )` each update. Every `Drn*` component below already does this for itself.

### Appearance settings

`DrnThemeSheet.Bind` (so every `DrnThemedPanel`) follows the player's Appearance settings from `DrnPlayerSettings`, sampled a few times a second:
- `appearance.compact` ("Compact layout") adds `drn-compact` to bound roots: tighter card padding, compact buttons and rows. Follows the Settings draft live.

- `appearance.reducedMotion` adds `drn-reduced-motion` to each bound root, which turns off `drn-*` transitions. Check `DrnThemeSheet.ReducedMotion` before starting your own animations.
- `appearance.highContrast` swaps in a high-contrast sheet: secondary text becomes full text, and buttons, tabs and rows get visible borders. Bound roots also get `drn-high-contrast` for your own rules.
- `appearance.scale` ("Interface size", the only size option) is exposed as `DrnThemeSheet.MenuScale` (0.8–1.3). Every screen and HUD piece reads that one factor, live; `DrnInterfaceScale` applies it to the M menu, scoreboard, staff screens and private replies; the HUD, Q and C menus and pre-join screens read `MenuScale` themselves. The setting applies live.

### Tokens

[DrnTokens.scss](../Code/Roleplay/Client/Interface/Theme/DrnTokens.scss) is the single source for sizes. Import it in your `.razor.scss` for layout values; don't take colors from it.

| Token | Value | Use |
|---|---|---|
| `$drn-type-title` / `heading` / `body` / `label` / `caption` | 22 / 18 / 16 / 14 / 13px | Page title, section heading, body and buttons, rows and tabs, descriptions |
| `$drn-space-xs` / `sm` / `md` / `lg` / `xl` | 5 / 10 / 16 / 24 / 32px | The spacing scale. In page code use the role names below instead. |
| `$drn-page-pad` | 24px | Page left and right padding (top is 16px) |
| `$drn-section-gap` | 16px | Header ↔ toolbar ↔ body, and between cards, sections, grid cells and stats |
| `$drn-card-pad` | 16px | Padding inside a card |
| `$drn-inline-gap` | 10px | Controls side by side; blocks inside one card |
| `$drn-list-gap` | 5px | Rows in a list, tiles in a tile grid |
| `$drn-page-max` | 100% | Every page fills the menu at every aspect ratio; wide menus get more or wider columns |
| `$drn-button` / `$drn-button-compact` | 45 / 36px | Button heights |
| `$drn-tile-size` / `$drn-slot-size` | 64 / 72px | Sizing units for widths (columns, search boxes, HUD slots). Not a tile size: the 64px item tile is superseded by the 92px `$drn-item-box` (user, 2026-12-18); item tiles use the `$drn-item-*` tokens |
| `$drn-tile-large` | 96px | A sizing unit only (picture boxes, wide columns); the old large tile is retired |
| `$drn-item-box` / `$drn-item-plate` / `$drn-item-glyph` | 92 / 88 / 58px | `DrnItemTile` box, its tinted plate (fills the inside, no ring), the icon; art `$drn-item-image` 74px (~84% of the inside, aspect kept) |
| `$drn-item-box-compact` / `-plate-compact` / `-glyph-compact` | 54 / 50 / 34px (art 42) | `DrnItemTile Compact` (hotbar editor cells) |
| `$drn-item-box-mini` / `-plate-mini` / `-glyph-mini` / `-image-mini` | 40 / 36 / 24 / 30px | `DrnItemTile Mini` (all three hotbars on one screen). The plate fills the inside; corner text is 10px in 13px boxes, and the key number gets the amount's dark backdrop |
| `$drn-item-corner` | 11px | Amount, hotbar marker and equipped badge text |
| `$drn-radius-sm` / `md` | 6 / 8px | Corners |
| `$drn-transition` | 0.12s | Hover and state changes |
| `$drn-hud-radius` / `$drn-hud-pad` / `$drn-hud-gap` / `$drn-hud-edge` | 8 / 10 / 5 / 24px | Every HUD card: corners, inner padding, gap between its lines, distance from the screen edge and between cards |
| `$drn-hud-hero` / `$drn-hud-value` / `$drn-hud-text` / `$drn-hud-caption` / `$drn-hud-small` | 28 / 20 / 14 / 13 / 11px | HUD type scale: the one headline figure per card (ammo in the clip), other figures (wallet, reserve ammo), main lines, secondary lines and key hints, slot numbers on hotbar tiles |
| `$drn-hud-icon` | 16px | Icon glyphs in HUD cards |
| `$drn-side-width` / `$drn-key-width` / `$drn-dot` / `$drn-swatch` | 320 / 128 / 10 / 24px | `drn-split` side column, `drn-key` button width, `drn-dot` status dot, `drn-swatch` colour sample |
| `$drn-row-border` / `$drn-stripe` / `$drn-hud-meter` | 2 / 3 / 4px | Row, button and tab border width (`drn-row-inset` lines a heading row up with rows); a coloured accent edge or stripe; thin HUD meter bars |
| `$drn-ui-scrim`, `$drn-ui-shade-strong` / `-shade` / `-shade-soft` / `-shade-clear` | rgba 0.55 (dark) and background at 0.96 / 0.8 / 0.52 / 0.04 | Only for screens drawn before the palette sheet binds (startup, intro, joining): scrims and fades over art. Everywhere else use `drn-scrim` and the drn-* classes. |
| `$drn-shadow-dialog` | 0 8px 32px, black 0.45 | Lifted cards over art or the world on screens drawn before the palette binds (intro). |
| `$drn-wordmark-width` / `$drn-wordmark-height` | 290 / 58px | The "DarkRP Next" wordmark box on startup and joining. |
| `$drn-round-up` | 0.25px | One screen pixel at any scale: top margin on icons and text in buttons and tabs, so centring rounds instead of flooring |
| `$drn-hairline` / `$drn-nudge` / `$drn-inset-tight` / `$drn-focus-ring` | 1 / 2 / 3 / 3px | Fine measurements: dividers and inner insets, gaps between stacked text lines, corner marks on Mini tiles, focus outline width |
| `$drn-radius-hair` / `$drn-radius-xs` | 2 / 4px | Thin marks and stripes; badges and small chips |
| `$drn-icon` / `$drn-icon-large` / `$drn-mark` | 20 / 28 / 16px | Icon glyphs in rows, menus and buttons; stat and empty-state glyphs; round state marks and amount pills |
| `$drn-caption-line`, `$drn-header-mark`, `$drn-header-min`, `$drn-empty-icon`, `$drn-caption-max`, `$drn-progress` | 18, 4, 200, 56, 420, 6px | Item caption line, header accent bar, header text column, empty-state plate, centred caption width, progress bar |
| `DrnTheme.TypeCaption` / `TypeLabel` / `TypeBody` | 13 / 14 / 16 | Type sizes for inline styles built in C# (mirror `$drn-type-*`) |

Older names (`$drn-ui-*`, `$drn-inset`, `$drn-layout-gap`, `DrnSurface.scss` mixins) still compile and map to these values.

### Components

| Component | Key parameters | Notes |
|---|---|---|
| `DrnPage` | `Title`, `Subtitle`, `Actions`, `Toolbar`, child content (body), `State` (`Ready`, `Loading`, `Empty`, `Error`), `StateTitle`, `StateDetail`, `StateIcon`, `Retry`, `RetryText`; `Body`, `ScrollToTop()` | One rail destination. See "Pages" below. |
| `DrnStat` | `Value`, `Label`, `Icon`, `Tone` | One figure in a `drn-stat-row`. |
| `DrnDetailSlot` | `Chosen`, `Placeholder`, `Icon`, `Tall` (picture details: `$drn-detail-tall` high, picture `$drn-detail-media` wide), child content | The card for the chosen row or tile. Always present; shows a muted placeholder until `Chosen`, so selecting never moves the page. |
| `DrnFormat` (static) | `Money`, `MoneyChange`, `Duration`, `Count`, `Number` | The only way to write money, times and counts: `$2,500`, `5 min`, `1 h 20 min`, `3 players`. |
| `DrnCard` | `Title`, `Subtitle`, `Actions`, `Raised`, child content | Information panel. Without `Title` it is a plain surface. `Raised` for a card inside a card. A card title has no accent mark or underline; only the page header carries the accent. |
| `DrnHeader` | `Title`, `Subtitle`, `Large`, child content (actions) | Accent mark + title block + trailing buttons. `Large` for page titles. |
| `DrnTabs` | `Items` (`DrnTabs.Tab(Id, Label, Icon, Badge, Disabled, Count)`), `Selected`, `Changed`, `Vertical`, `Chips`, `TabMounted`; `TabElement(id)`, `TabId(element)` | The shared sub-menu. A strip that wraps; `Vertical` for a category list (counts right-aligned, muted); `Chips` for filter pills above a list or grid (selected = accent border). `Count` is a plain number (items in a category); `Badge` is for alerts. The owner keeps `Selected`. |
| `DrnScrollArea` | `Header` fragment, child content, `Flush`; `Body` | A fixed header (search, chips) over a body that scrolls with even padding, an end spacer so the last row is never flush, and a thin themed scrollbar (`$drn-scrollbar`). Give it a height: `flex-grow` in a column, or a fixed height. Use it for every scrolling region that isn't a whole page (DrnPage already scrolls its body). |
| `DrnSettingRow` | `Label`, `Hint`, `Disabled`, child content | One setting: label column (`$drn-setting-label`, 240px) and control column (at most `$drn-setting-control`, 420px). Stack rows in `<div class="drn-settings">`, one DrnCard per group, so labels and controls line up. |
| `DrnButton` | `Text`, `Icon`, `Variant` (`Primary`, `Secondary`, `Danger`, `Ghost`), `Compact`, `Wide`, `Disabled`, `Pressed`, `PressedFrom` | One primary per area. Labels wrap, never clip. Icon-only when `Text` is empty: set `Tooltip`. |
| `DrnListRow` | `Icon`, `Title`, `Detail`, `Selected`, `Selectable`, `Pressed`, `Dense` (compact height for long lists), child content (trailing) | Jobs, players, listings. Clickable and focusable only with `Pressed`. `Title` is the name, `Detail` the state; trailing buttons are compact secondary. |
| `DrnItemTile` | `Name`, `Texture`, `Image` or `Icon`, `Tint` (`DrnItemTile.Category`: `Food`, `Drink`, `Medical`, `Armor`, `Weapon`, `Tool`, `Gear`, `Other`), `TrueColour` (picture keeps its own colours: materials, paint, colour renders), `Amount`, `Marker`, `Caption`, `CaptionTone`, `Compact`, `Selected`, `Status` (`DrnItemTile.State`: `Equipped`, `Warning`, `Locked`, `Blocked`), `Equipped`, `Empty`, `EmptyIcon`, `EmptyText`, `Mini`, `Disabled`, `Pressed`, `Dragging`, `Ghost`, `DropState` | **The item tile for Inventory, Equipment, Shop and the hotbar editor.** See "Item tiles" below. |
| `DrnField` | `Label`, `Placeholder`, `Value`, `Changed`, `Numeric`, `Prefix`, `Hint`, `Error`, `Disabled`, `MaxLength`; `Entry` | Single-line text field: label above, 45px box (optional muted `Prefix` such as `$`), one note line below. `Error` replaces `Hint` and turns the border red. `Numeric` allows digits only; parse and range-check in the owner, and the server checks again. Stack fields in a `drn-stack`, or put two side by side in `drn-grid cols-2`. |
| `DrnSearch` | `Placeholder`, `Value`, `Changed`, `MaxLength` | Search field with clear button; `Entry` exposes the TextEntry for focus. |
| `DrnEmptyState` | `Icon`, `Title`, `Detail`, `Loading`, child content (action) | Empty lists and loading. Say what is missing and what to do. |
| `DrnBadge` | `Text`, `Kind` (`Neutral`, `Accent`, `Success`, `Warning`, `Danger`) | Status chips and counts. |
| `DrnProgress` | `Value` (0–1), `Kind` | Thin progress bar. |
| `DrnActionFooter` | `Model` (`DrnActionFooter.View`) | Fixed footer for confirm/back flows with pending, failed and irreversible states. For a simple footer use `<div class="drn-footer">` with `DrnButton`s. |
| `DrnWorkspace` / `DrnWorkspaceNav` | `DrnWorkspace.Mount(...)` | Application shell with history and City/Build navigation. |
| `DrnBinding` | `Binding` | Keybinding glyph or key name. |
| `DrnSettingNote` | `Tag`, `Text`, `Kind` (`DrnBadge.Tone`, default Warning) | A line right after a `DrnSettingRow` (key conflict, refused value): badge + caption, starting at the control column. |
| `DrnToggle` | `Value`, `Changed` (Action<bool>), `Disabled`, `Text` | On/off switch (fixed track, sliding knob, accent when on). One boolean setting in a `DrnSettingRow`; replaces two-option On/Off `DrnTabs`. |
| `DrnSelect` | `Options` (`DrnSelect.Option(Id, Label, Icon, Disabled)`), `Selected`, `Changed` (Action<string>), `Placeholder`, `Disabled`, `Compact` | Drop-down for four or more choices: a field-height box with the chosen option and a chevron; opens a `DrnMenuPopup` below it, the chosen row checked. Fewer choices: `DrnToggle` or `DrnTabs`. |
| `DrnMenuPopup` (code) | `Open(source)`, `OpenAtMouse(source)`, `OnRightClick(target, build)`; `AddItem(text, icon, action, selected, disabled, danger)`, `AddDivider()`, `AddHeading(text)`; `Closed` | Floating menu in the UI root (never clipped by a scroll area), themed. Context menus: `DrnMenuPopup.OnRightClick( row, m => { m.AddItem( … ); } )` once. Closes on pick, outside click, Escape, or when the source goes away. Keyboard and pad: Up/Down or SlotPrev/SlotNext move, Enter or Use picks, pad Back closes; those inputs are cleared so the menu behind doesn't move. |
| `DrnPager` | `Offset` (0-based first row), `PageSize`, `Total` (-1 = unknown), `HasMore`, `Changed` (Action<int> new offset), `Busy` | Previous / "25–48 of 130" / next under a long list; hidden when one page fits. When the server sends pages without a count, leave `Total` at -1 and set `HasMore`: it shows "Page N". |
| `DrnConfirmRow` | `Question`, `ConfirmText`, `ConfirmIcon`, `CancelText`, `Danger` (default true), `Busy`, `Confirmed`, `Cancelled` | Inline confirmation shown in place of the action row that asked (discard, fire, leave): question, Cancel, red confirm. |
| `DrnConfirm` (code) | `DrnConfirm.Open(source, title, detail, confirmText, confirmed, danger = true, cancelText, cancelled)` | Dialog over a scrim for decisions that need full attention (sell a house, ban). Cancel, outside click, Escape or pad Back cancels; a destructive dialog starts on Cancel. The server still checks the action. |
| `DrnTextArea` | `Label`, `Placeholder`, `Value`, `Changed`, `Hint`, `Error`, `Disabled`, `MaxLength` (default 500), `Rows` (`Short`, `Standard`, `Tall`); `Entry` | Multiline field for letters, notices and announcements: fixed box height (text scrolls inside, the page never jumps), hint and an "n / max" count under it. |
| `DrnColorPicker` | `Value` ("#RRGGBB"), `Changed`, `Swatches` (permitted colours; default 12), `Names` (player-facing names by index, shown as swatch tooltips; hex if missing), `AllowCustom` (hex field), `Disabled` | Colour selector: swatches (chosen = accent border + check, no resize), optional hex field with preview. The server checks colours that matter. |
| `DrnTooltip` (code) | `Set(panel, title, detail)`, `Adopt(panel)`, `Style(tip)` | Every Drn component's `Tooltip="…"` already shows a DarkRP Next tooltip (palette, type, wraps at `$drn-tooltip-max`). `Set` adds a muted second line; `Adopt` styles a non-Drn panel's tooltip. A few words only. |

Slots refresh: content written between a component's tags (child content) is built by your page and always follows its state. Named slots (`Actions`, `Toolbar` on DrnPage, `Header` on DrnScrollArea) are built by the component, and the engine never re-sets an unchanged fragment, so before 2026-12-18 late buttons and counts there never drew. Since 0a389ca, components showing a named slot (base `DrnSlotPanel`) rebuild it ten times a second, keeping the same panels (focus and hover survive), so a late Apply or count shows within 0.1 s with no workaround. Pass a changing number as `Revision` to redraw at once. For a 1px outline in the palette's line colour on any content (tint swatches, previews), use the class `drn-line-border`.

### Page building blocks (classes)

Use these instead of page-local layout so every page lines up the same way. Colours come from the theme sheet.

| Class | Use |
|---|---|
| `drn-split` > `drn-split-main` + `drn-split-side` | A list beside a fixed `$drn-side-width` column (roster + player card, notices + chosen notice). Add `fill` (with a height) to make both columns full height and scroll each; `even` for two equal columns. |
| `drn-actions` | Form buttons under a card's content: an optional `Label` note that grows, then the buttons right-aligned (Cancel, Save). |
| `drn-key` (on a `DrnButton`) | Key button in Settings · Controls: one width for `M`, `Alt+1` or `Press a key`, so capturing never resizes the row. |
| `drn-row-inset` | A column-heading row that lines up with `drn-row` rows under it (same side padding and border width, no colour). |
| `drn-list short` | A `drn-list` that shows a few rows (`$drn-list-short`, 192px) then scrolls, so what follows stays in view (player pickers). |
| `drn-sheet-host` > `drn-sheet` (+ `wide`) | A world-use screen (ATM, store, NPC) centred over the world: `<div class="drn-sheet-host drn-scrim"><div class="drn-sheet drn-surface">`. 94% wide up to `$drn-sheet-width` (704) or `$drn-sheet-wide` (896), 90% high up to `$drn-sheet-height` (768). Put a `DrnPage` inside. |
| `drn-meta` | Small trailing facts that stay together in a row's trailing slot: distance + direction, ping + icon. |
| `drn-dot` (+ `success`, `warning`, `danger`, `accent`) | Status dot (online, staffed, open). No modifier = muted. |
| `drn-swatch` (+ `large`, `selected`) | A colour sample: set only its `background-color` from data; Theme draws the frame and the accent border when selected. |
| `drn-identity` > `drn-avatar` + `drn-identity-text` | Avatar (picture via `background-image`, or a `drn-icon`) then name lines that ellipsize. `large` uses `$drn-slot-size`. Player card, Character page, business owner. |

### Pages

Every M-menu rail destination (and every Build page) is one `DrnPage` placed in the shell's content area. It fills that area and has exactly four parts, top to bottom:

1. **Header**: `Title` (the rail name) and an optional one-line `Subtitle`, cut with an ellipsis. Optional `Actions` go on the right; use compact or ghost `DrnButton`s for page-wide actions such as Reload or New listing.
2. **Toolbar** (optional): stays put while the body scrolls. Put `DrnTabs`, `DrnSearch` or filter chips here, and nothing else.
3. **Body**: the only scrolling part. It holds cards, rows and tile grids, and nothing below the page's own content: no legacy sections, help text dumps or "more" pages.
4. **State**: set `State` to `Loading`, `Empty` or `Error` and the body is replaced by one centered message. `StateTitle` and `StateDetail` say what is missing and what to do. Set `Retry` to show a button on `Empty` and `Error`. The header and toolbar stay, so the player can still change tab or search.

`DrnPage` centres the header, toolbar and body content in one 1040px column, **the same width and left edge on every page**. `Width` (`Narrow`, `Full`) is kept so old pages compile but is ignored. Pages never set their own `max-width`, `width` or side padding on the page or its content; a short form simply leaves space on the right. The body's scrollbar sits at the page edge.

#### Spacing rules (every page, no exceptions)

| Where | Gap or padding | How you get it |
|---|---|---|
| Page edge → content | 16px top, 24px sides | `DrnPage` (don't add your own padding) |
| Header ↔ toolbar ↔ body, and between toolbar rows | 16px / 10px | `DrnPage` |
| Between cards, sections, grid cells, stats | 16px | Put them directly in the body, or use `drn-grid` / `drn-stat-row` |
| Inside a card | 16px padding, 10px between blocks | `DrnCard` or `drn-card` (don't override `padding`) |
| Buttons or chips in a row | 10px | `drn-row-layout` |
| Rows in a list | 5px | `<div class="drn-list">` around the `DrnListRow`s |
| Item tiles | 8px | `drn-item-grid` |

Never write a pixel margin, padding or gap in a page's `.scss`; if a layout needs one the table doesn't cover, ask Theme for a token. No `margin` to nudge things into line: alignment comes from the grid. All text left-aligns inside its card except `DrnEmptyState` and `DrnStat` values. A page with a single card or list still uses the column; don't centre text across the full width.

#### Aligning cards

- **`<div class="drn-grid cols-2">`** (or `cols-1`, `cols-3`, `cols-4`): equal columns with 16px gaps. Cards on the last row keep the column width, so edges line up down the page. Inside a `DrnPage` the cell widths are measured and set in pixels (s&box resolves `calc(% - px)` wrongly in wrapping rows); outside a page the grid only guarantees no overflow. Put cells directly in the grid, with no wrapper divs and no `width` of your own. Use `cols-3` at most. Cards in one row stretch to the tallest. A grid inside a card measures the card's content box; if a cell would be under 120px the grid falls back to CSS widths, so use fewer columns there (`cols-2` at most inside a card).
- **`<div class="drn-stat-row">`** with 2–4 `<DrnStat Icon Value Label Tone>`: equal-width figures on one line (wallet, salary, doors owned). `Value` is pre-formatted text and `Tone` colours the icon (Accent by default, Neutral is muted). Put a stat row at the top of the body, never inside a card.
- **`<div class="drn-section">`**: a heading (`<Label class="drn-heading">`) followed by its content, 10px apart. Sections sit 16px apart.

There is no footer. A confirm or apply action goes next to the thing it changes, or in the header when it covers the whole page. `DrnActionFooter` is only for multi-step confirm flows that open over a page. Explanations belong in `Subtitle`, `StateDetail` or a `Tooltip`, not in paragraphs under the content. Call `ScrollToTop()` when the body's content changes identity (new tab or filter), and use `Body` for focus or scroll restore.

```razor
@inherits DrnThemedPanel

<root>
	<DrnPage @ref="page" Title="Shop" Subtitle="Prices include city tax." State=@state StateDetail=@stateDetail
		Retry=@(() => { Reload(); })>
		<Actions>
			<DrnButton Text="Reload" Icon="refresh" Compact=@true Variant=@DrnButton.Kind.Ghost Pressed=@(() => { Reload(); }) />
		</Actions>
		<Toolbar>
			<DrnTabs Items=@Categories Selected=@category Changed=@((string id) => { category = id; page.ScrollToTop(); }) />
			<DrnSearch Placeholder="Search products" Value=@query Changed=@((string q) => { query = q; }) />
		</Toolbar>
		<ChildContent>
			@foreach ( var row in rows )
			{
				<DrnListRow @key=@row.Id Icon=@row.Icon Title=@row.Name Detail=@row.Price Pressed=@(() => { Select( row ); })>
					<ChildContent>
						<DrnButton Text="Buy" Compact=@true Pressed=@(() => { Buy( row ); }) />
					</ChildContent>
				</DrnListRow>
			}
		</ChildContent>
	</DrnPage>
</root>
```

Here `state` is `DrnPage.Status.Loading` while waiting for the server, `Error` (with a detail) when the request failed, `Empty` with "Nothing matches" when the filter leaves no rows, and `Ready` otherwise. Keep `@ref="page"` on the `DrnPage` to call `ScrollToTop()`.

#### Every page alike

- **Edges.** Every card, grid, stat row and list in a page body starts on the page column's left edge and ends on its right edge. A row of cards is a `drn-grid` or a `drn-stat-row`, never a hand-made flex row, so a short row still ends on the right edge.
- **List rows.** `Title` is the thing's name ("Primary", "City sedan", "Mayor"); `Detail` is its state or a short fact in muted text ("Empty", "Parked · 2 doors", "$2,500"). Never put the state in `Title` and the name in `Detail`. Badges go in the trailing slot for state that needs colour.
- **Row actions.** Buttons in a `DrnListRow` are `Compact=@true` with the default (secondary) variant, the same on every row; an icon-only action uses `Variant=@DrnButton.Kind.Ghost` with an `Icon`. Bare-text links are not used. `Primary` (accent) is for at most one action on the whole page, the one the page exists for (Apply, Pay, Buy), and it lives in the header `Actions` or the selected item's card, not repeated on every row.
- **Numbers and times.** Format with `DrnFormat`, never by hand: `DrnFormat.Money(2500)` → `$2,500`, `MoneyChange(150)` → `+$150`, `Duration(300)` → `5 min`, `Duration(4800)` → `1 h 20 min`, `Duration(45)` → `45 s`, `Count(3, "player")` → `3 players`, `Number(2500)` → `2,500`. Write intervals as `$"every {DrnFormat.Duration( seconds )}"`. The HUD, the menu and world labels all use it, so the same value reads the same everywhere.
- **HUD cards** use the `$drn-hud-*` tokens for radius, padding, gaps, screen-edge distance and type; no raw pixel values.

#### Don't

[Team/evidence/settings/02-garage-vehicle-preview.png](Team/evidence/settings/02-garage-vehicle-preview.png) (the old garage) shows every one of these. It is what the user means by cluttered.

- **Don't repeat IDs.** `#64726e00` appears 9 times on that screen. Show a name ("City sedan"). If two items share a name, add one short distinguishing detail once, in the row's `Detail`. Raw IDs, model IDs and full GUIDs go in a `Tooltip` or not at all.
- **Don't put IDs or context in button labels.** Write "Park" and "Locate", not "Park · #64726e00". The selected row already says what the button acts on.
- **Don't narrate state.** Lines like "Fleet page 1 · Active + parked · Selected #…", "Page filter · All states · 6/6" and "Selected action · Park" restate what the tabs, selection and badges already show. Show state once, as a `DrnBadge` ("Active") or the selected tab or row.
- **Don't explain the UI in sentences.** Text such as "'Cancel selection' lets you change pages without…" or "Park saves this spot for retrieval. Stop the vehicle…" doesn't belong on the page. If the player needs it, it is one `Subtitle`, one `StateDetail` or a `Tooltip`. Server refusals are one short line next to the control.
- **Don't add navigation buttons for things the page already does.** "My fleet list", "Go to selection", "Back to my fleet list" and "Back to refresh" duplicate the tabs and Reload. Use one Reload in `Actions`; the tabs are the navigation.
- **Don't stack banners and accent bars.** Use one accent mark per page (the header). No orange left bars on inner cards, and no coloured sentence banners.
- **Don't show placeholders as content.** "No preview" or "Unknown model" in a big box means the data is missing. Use `State=Empty` or hide that part.
- **Don't leave text below the last card.** The page ends where its content ends.
- **Don't do arithmetic on tokens outside `calc()`.** s&box's stylesheet parser doesn't evaluate SCSS maths: `width: $drn-tile-size * 5` arrives as "64px * 5" and is silently dropped (measured by Scoreboard, 2026-12-18). Write `width: calc( $drn-tile-size * 5 )`. The same goes for `+`, `-` and `/` between values, a negated token (`-$drn-space-sm`; use `calc( -1 * $drn-space-sm )`), and maths inside mixins. Theme's own stylesheets and mixins have none.
- **Don't grow or move what is selected.** Choosing a row, tile or tab never changes its size, padding or layout, and never opens extra content inside it. Selection shows as the accent border plus a mark at the right: give choice lists `Selectable=@true` on each `DrnListRow` (a radio mark is reserved on every row, and it turns into an accent check on the `Selected` one, so nothing shifts). `DrnItemTile` shows selection as the accent border plus a small accent check top-right inside the box; `DrnTabs` by colour and border only. Details of the chosen thing go in a separate card next to or below the list, not inside the row. That card is always there: wrap it in `<DrnDetailSlot Chosen=@(selected != null) Placeholder="Pick an item">` so a muted placeholder holds its place (at least `$drn-detail-min`, 88px) until something is picked, and the first pick pushes nothing. Keep the chosen content no taller than the slot where you can, or give the slot the chosen state's height.

A clean version of that screen: the header "Garage" with Reload, then tabs (My fleet, Find, Guest drivers, Borrowed passes), a `drn-list` of vehicles (name, `Active`/`Parked` badge), and one detail card for the selected vehicle with preview, name, badge, and Park and Locate buttons.

Nested content: the editor's Razor generator turns every element written directly inside a component tag into a property named after that tag. Put content for `DrnPage`, `DrnCard`, `DrnHeader`, `DrnListRow` and `DrnEmptyState` inside `<ChildContent>…</ChildContent>` (or `<Actions>` / `<Toolbar>` for the page and card header), as above. These components use `Panel.ChildContent`; don't declare your own `ChildContent` property, which hides it (CS0108). The generator assigns attribute values through `var`, so a lambda needs typed parameters and a statement body to get a delegate type: `Changed=@((string id) => { tab = id; })`, not `Changed=@(id => tab = id)` (CS8917). The offline `dotnet build` uses the Microsoft Razor compiler and catches neither mistake.

#### Item tiles

`DrnItemTile` is the one way to show an item. Wrap tiles in `<div class="drn-item-grid">` (rows wrap, 10px gaps).

- **Box:** a 92px square (54px with `Compact`, 40px with `Mini`). Art fills about 84% of the inside and nothing outlines it: no shadow, stroke or glow, only the plate and the selection border. A tinted plate sits in the middle, with the icon centred on it at about 57% of the box. The name goes under the box on one centred line with an ellipsis; put the full name in `Tooltip`. `Caption` is a second line, for the Shop price only. Use `CaptionTone=@DrnBadge.Tone.Danger` when the player can't afford it.
- **Icon:** `Texture` (for example a weapon's DisplayIcon), else `Image` (a texture path such as `Assets/UI/weapons/*_icon.png`), else the `Icon` glyph. The glyph is drawn in the category `Tint` on a plate of the same hue at 14% opacity. The tints are fixed hues: Food green, Drink cyan, Medical red, Armor blue, Weapon neutral (the text colour), Tool amber, Gear violet, Other grey. On each palette they are darkened or lightened until they read (3:1 against the tile, or 4.5:1 in high contrast), so light themes such as Gray and Golden Dawn work too. Pictures: white line art (an `Image` under `ui/weapons/`, or a `Texture`) is tinted the same way; colour renders such as `Assets/UI/drn/weapons` keep their own colours.
- **Corners:** each corner item sits one token (5px) in from both edges.
  - `Amount` is a small bold number on a dark pill, bottom-right, hidden at 1. Large amounts are grouped (`1,250`).
  - `Marker` is one character top-left, muted: the hotbar slot number or a glyph such as "★". Longer text is cut to one character.
  - `Status` is one small mark top-right: `Equipped` a check (success), `Warning` "!" (low charge, nearly broken), `Locked` a lock (bound, can't move or drop), `Blocked` a no-entry sign (illegal here, job can't use it). `Equipped=@true` is shorthand for the first.
  - `Selected=@true` adds the accent border and a small accent check circle top-right, right of any `Status` mark. The tile never changes size.
  - Under the box there is only the name, plus the price in Shop (`Caption`). States never go there as words; they go in `Status`, and the full explanation goes in the details card.
  - Nothing else goes in the corners.
- **Empty cells:** `Empty=@true` shows a dashed box with `EmptyIcon` (default "add"). For a quiet empty cell, such as an unused hotbar key, also pass `EmptyText="6"`: a plain box with a solid soft border, the text centred and muted (15px, 13px on `Mini`), with no icon, no dashes and no corner `Marker`. Drop states still apply (accent outline and glow when valid, dimmed when invalid).
- **States:** hover brightens the border (with `Pressed`); `Selected` gives an accent border; `Empty` is a dashed outline with a muted `EmptyIcon` (for example `shield` for an armor slot). `Disabled` dims the tile.

```razor
<div class="drn-item-grid">
	@foreach ( var item in items )
	{
		<DrnItemTile @key=@item.Id Name=@item.Name Icon=@item.Icon Tint=@item.Category Amount=@item.Amount
			Selected=@(item.Id == selected) Tooltip=@item.Name Pressed=@(() => { Select( item ); }) />
	}
</div>
```

**Drag and drop** (Inventory and Equipment):
- **Source:** while dragging, set `Dragging=@true` on the tile being dragged. It stays in place at 35% opacity.
- **Ghost:** render one more `DrnItemTile` with `Ghost=@true` and the same icon, tint and amount, in an overlay panel that covers the page (`position: absolute` at the root). Set its `Style.Left` and `Style.Top` to the cursor, minus half a box, every frame. It draws at 75% opacity with an accent border and no name, and it ignores the mouse so the targets under it still get hover.
- **Targets:** while the ghost is over a tile, set `DropState=@DrnItemTile.Drop.Valid` (accent outline with a soft glow) or `Drop.Invalid` (dimmed to 40%). Reset it to `None` when the drag leaves or ends. Only the tile under the cursor shows `Valid`. Don't highlight every possible slot at once, so the screen stays calm.
- **Unchanged:** sizes and layout stay the same throughout. Nothing grows, as with selection.
- **Tokens:** `$drn-drag-ghost-opacity`, `$drn-drag-source-opacity`, `$drn-drop-invalid-opacity`, `$drn-drop-glow`.

One item tile only: `DrnItemTile`. (The old `DrnTile` was removed on 2026-12-18.)

### Menus with a rail, a sub-menu and a scrolling list (Q menu, tool settings)

Build them from three pieces so every menu feels the same:
- **Sub-menu:** `DrnTabs Vertical` with `Count` for categories (Props: Furniture 40, Walls 22), or `DrnTabs Chips` with `Count` for quick filters above the content. Use one of the two per screen, not both.
- **Scrolling content:** `DrnScrollArea`, with the search and chips in its `Header` so they stay put. Its body is the only thing that scrolls, it ends with a spacer, and it has the thin themed scrollbar. Never nest one scroll area inside another.
- **Settings:** a `DrnCard` per group, `<div class="drn-settings">` inside, one `DrnSettingRow` per setting. Toggles are a two-option `DrnTabs`, numbers a `DrnField Numeric`, presets a `DrnTabs Chips`.

**Calm surfaces:** at most two surface levels on screen. Use the panel colour (the menu or card) and raised for one thing inside it (tiles, rows, fields). Don't put a card inside a card inside a panel. For a sub-section inside a card, use a `drn-section` heading, not another card.

### Element references

For focus restore and rejecting stale clicks:

- **Components:** `@ref` on any component gives you the component itself, which is the rendered element. `DrnButton`'s root is the button, so `<DrnButton @ref="confirm" … />` is the element to focus. `PressedFrom=@((Panel sender) => { … })` runs alongside `Pressed` with the clicked button, so a handler can check `ReferenceEquals( sender, confirm )` before acting.
- **Tabs:** `DrnTabs.TabElement( id )` returns the live element for a tab, or null. `DrnTabs.TabId( element )` maps an element back to its tab id, or null when it's stale. `TabMounted=@((string id, Panel element) => { … })` runs after render whenever a tab's element is created or replaced, and with `null` when the tab goes away.

```razor
<DrnTabs @ref="nav" Items=@sections Selected=@section Changed=@((string id) => { section = id; })
	TabMounted=@((string id, Panel element) => { if ( element == null ) navTabs.Remove( id ); else navTabs[id] = element; }) />
```

Indexed `@ref` (`@ref="tiles[i]"`) reads the current value before assigning it. Use an array, or a map whose indexer returns null for a missing key; a plain `Dictionary` throws on first render.

### Plain classes

For layouts the components don't cover, use the classes directly under a themed panel: surfaces `drn-surface`, `drn-card`, `drn-raised`, `drn-scrim`, `drn-divider`; text `drn-title`, `drn-heading`, `drn-label`, `drn-text`, `drn-caption`, `drn-muted`, `drn-accent-text`, `drn-success-text`, `drn-warning-text`, `drn-danger-text`; layout `drn-stack`, `drn-row-layout`, `drn-grow`, `drn-item-grid`, `drn-footer`; icons `drn-icon` (Material Symbols). Add `drn-compact` to a root for the compact layout below it.

### Rules

- No fixed text or background colors in module stylesheets where a theme class exists. Text on an Accent, Success, Warning or Danger fill uses the matching ink, which the classes already do.
- Keep each screen to one primary button per area and one family (Inter).
- Status is never color alone: pair it with a label or badge text.
- Give every clickable element `Pressed` (or `@onclick`) and let the component handle focus; don't remove focus borders.

## Checking a screen at a set window size (editor)

The editor's play viewport is whatever size its dock happens to be (for example 1537×829). `camera_screenshot` only resizes the picture, not the layout, so its default 1280×720 PNG is **not** a 1280×720 check.

**How the engine scales (measured in the Steam editor, 2026-12-18):** a `ScreenPanel` with `AutoScreenScale` draws at *window height ÷ 1080* screen pixels per unit, under both `ScaleStrategy` values (the 1537×829 viewport gave 0.7676 = 829/1080). So every window is a layout **1080 units high**, and its width is `W × 1080 / H`. Only the aspect ratio changes the layout: 1280×720 and 1920×1080 are the same 1920×1080 layout, 1024×768 is 1440×1080, and 2560×1080 stays 2560×1080. Interface scale (Settings · Appearance) multiplies on top, for the M menu and roster.

`view W H` (in `Tools/Checks/lib.sh`; inside a script `con "rp_dev_viewport W H"` is rerouted to it) sets the editor's own game view to that real resolution, the same control as the size menu above the view (`Editor.SceneViewWidget.Current.SetForceResolution( new Vector2( w, h ) )`, `SetForceAspect( ratio )`, `SetFreeSize()`). `Screen.Width/Height`, the layout and the `ui_screenshot` picture all have that size. `view 0` puts back the size the user chose; every size test ends with it. `lib.sh` restores it when its shell ends, so set the size and shoot in the same shell. `rp_dev_viewport` is not a console command in the game.

Sizes to check: 1280×720, 1920×1080, 2560×1440, 3840×2160, 1024×768, 1920×1200, 2560×1080, 3440×1440, 3840×1080 and 5120×1440.

Looks to check: `rp_dev_look gray 130 0` (or `dawn`) and `rp_dev_look default 100 1` (high contrast); `rp_dev_look reset` after. Nothing is saved: the palette changes in memory and the rest rides an unsaved settings draft.

**Seen once, not reproduced (UI City, e500519):** at `1024 768` wrapped text drew narrower than its laid-out box. At 1cf6f94 Theme measured the same Notices text at 4:3 and it wrapped exactly as laid out (theme/73). If a 4:3 preview shot shows wrapped text cut off, confirm it at 16:9 before filing it and tell Theme. It may only happen when the preview is switched while a page is already open, so reopen the menu after changing size. Setting `ScrollOffset` from `run_csharp` doesn't redraw a scroll box; to scroll, call the panel's `OnMouseWheel( new Vector2( 0, 1 ) )` (by reflection, a few times) and wait about 8 s before the shot (UI City's `msgwheel.cs`).

**Editor shooting tips:**
- `ui_screenshot` lags about 2 s behind a scroll or layout change, so wait before shooting.
- A hotload stops play mode; call `play_start` again.
- The first launch takes about 4 minutes of shader compiles before sbox-cli connects.
- Take shots with one camera you move, or destroy any camera you add; never leave extra cameras in the scene. Every camera renders every frame: extra ones ran the editor out of GPU and system memory on 2026-12-18. `Tools/EditorSnapshot.ps1 -Launch` logs the editor's memory once a minute to `%TEMP%/drn-editor-snapshot/memory.log`.

A change is checked with one 1920x1080 picture, plus one other size only if it is about size or layout. The release run is in the drn-ui skill (`references/verify.md`).
