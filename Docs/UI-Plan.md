# DarkRP Next
## Definitive Unified Interface, Inventory & Gameplay Systems Master Plan

**Version 3 · Complete consolidated specification · December 17, 2026**

One coordinated development plan covering the complete DarkRP Next player experience, from joining the server and creating a character through building, working, managing equipment, interacting with other players and administering the city.

This plan consolidates all previous UI planning, the Sandbox presentation migration, the latest inventory and equipment requirements, three synchronized hotbars, existing staged development and outstanding validation work.

---

# Part I — Project direction

## 1. Final product vision

DarkRP Next should feel like a complete, professionally developed roleplaying game.

Players should immediately understand where to find things, how to interact with the world and how to manage their character. Experienced players should have fast shortcuts and powerful controls without needing to navigate unnecessary menus.

Every interface should feel like it belongs to the same game.

### The ten design principles

 | Principle | Requirement |
 |---|---|
 | **Simplicity** | Players can understand each screen without reading a manual. |
 | **Consistency** | Common controls appear and behave consistently throughout the game. |
 | **Speed** | Frequent actions require minimal navigation. |
 | **Clarity** | Every action has a recognizable purpose and understandable result. |
 | **Beauty** | Professional spacing, typography, iconography and visual hierarchy. |
 | **Customization** | Players can personalize colors, layouts and shortcuts. |
 | **Accessibility** | Support different screen sizes, input methods and visibility needs. |
 | **Authority** | The server validates gameplay actions and ownership. |
 | **Modularity** | Additional features integrate without redesigning the entire interface. |
 | **Maintainability** | Sandbox framework updates remain manageable. |

### Non-negotiable requirements

- Every player-facing Sandbox gamemode interface receives a DarkRP replacement.
- Existing Sandbox gameplay systems remain available through supported integrations.
- No new modifications to inherited Sandbox framework files.
- No duplicate menus, HUD elements or competing input systems.
- No unnecessary console commands in normal player workflows.
- No unapproved loss of existing gameplay functionality.
- No fabricated player information, equipment or permissions.
- No legacy interface retirement before replacement verification.
- No release until the complete migration passes its acceptance requirements.

---

## 2. Final audit findings and corrections

The latest source inspection identified several important implementation details that must be included in the development plan.

 | Finding | Required correction |
 |---|---|
 | 70 inherited Razor files and 18 Roleplay Razor files | Audit every reachable screen, component and dependency. |
 | 12 inherited system HUD children | Replace their presentation individually while preserving required services. |
 | The system scene still mounts the original scoreboard | Introduce the DarkRP-owned system scene and remove the inherited scoreboard mount there. |
 | Q and C share a concrete Sandbox presentation host | Prove selection, dragging, inspection and tool compatibility before replacement. |
 | The current player inventory has six weapon categories | Implement thirty independent shortcut positions through a DarkRP mapping layer. |
 | The game defines `Slot0`, while the inherited selector generates `Slot10` for position ten | Implement explicit slot mapping for all ten positions. |
 | Alt is already used for walking and building snap | Implement context-sensitive hotbar combinations without breaking either action. |
 | F6 conflicts with other functionality on the user's machine | Respect available bindings and provide an alternative private-reply shortcut. |
 | Inventory currently supplies four product records per page | Extend the data interface to support a proper inventory grid. |
 | Existing inventory records contain product IDs and quantities | Introduce authoritative equipment identities and item capabilities. |
 | Current hotbar order is local and tied to inventory size | Introduce saved, server-synchronized layouts. |
 | Existing HUD replacement suppresses only inherited vitals | Complete the remaining HUD and world-interface migration. |
 | Direct tool selection and preset restoration lack confirmed permission vetoes | Keep these as explicit server integration blockers. |
 | Some duplicator prefab aliases cannot be fully inspected before placement | Retain safe rejection until supported inspection is available. |
 | Six Downtown source files changed after the frozen integration snapshot | Rebase against their latest installed versions before verification. |

### Existing validation status

The previous journey tracker contains **33 recorded obligations**.

- 11 have recorded verification.
- 22 remain blocked by additional evidence or an unresolved dependency.
- No existing journey IDs were lost during the latest plan consolidation.

The new inventory, equipment, hotbar and complete framework migration requirements need additional tracked obligations.

Successful compilation, completed assignments and staged code remain separate from actual gameplay acceptance.

---

# Part II — Framework and architecture

## 3. Sandbox framework separation

DarkRP Next will use Sandbox's existing gameplay systems and provide its own presentation and interaction layer.

```text
┌──────────────────────────────────────────────────────────────┐
│                    DARKRP NEXT INTERFACE                    │
│                                                              │
│   Q Menu    F4 Menu    Inventory    Equipment    Scoreboard   │
│   HUD       Hotbars    Inspector    Settings     Staff UI     │
├──────────────────────────────────────────────────────────────┤
│                 DARKRP PRESENTATION SERVICES                │
│                                                              │
│   Navigation   Input   Themes   Components   Notifications   │
├──────────────────────────────────────────────────────────────┤
│                  DARKRP GAMEPLAY SERVICES                   │
│                                                              │
│   Jobs   Economy   Equipment   Inventory   Permissions       │
│   Property   Vehicles   Commerce   Players   Administration   │
├──────────────────────────────────────────────────────────────┤
│                   SANDBOX GAMEPLAY ADAPTERS                 │
│                                                              │
│   Weapons   Tools   Building   Physics   Player   Vehicles    │
├──────────────────────────────────────────────────────────────┤
│                     SANDBOX FRAMEWORK                       │
└──────────────────────────────────────────────────────────────┘
```

### Framework ownership

 | Sandbox functionality | DarkRP implementation |
 |---|---|
 | Player controller | Custom character presentation and input coordination |
 | Weapon inventory | Equipment and shortcut adapters |
 | Toolgun | Custom tool browser and interaction controls |
 | Builder | Custom construction workspace |
 | Prop placement | Approved catalogue and authorization |
 | Physics manipulation | Custom indicators and contextual controls |
 | Duplicator | Remove player access and retain saved creations |
 | Permissions | DarkRP capability and ownership rules |
 | Networking | Validated DarkRP requests and private responses |
 | Health and armor | Custom status display and equipment integration |
 | Vehicles | Custom garage, access and driving presentation |
 | Scene management | DarkRP-owned presentation composition |

### Implementation requirements

- Create a DarkRP-owned system scene.
- Preserve existing cameras, rendering configuration and gameplay services.
- Introduce DarkRP-owned player presentation attachments.
- Remove dependencies on inherited visual components when equivalent supported services are available.
- Move existing DarkRP modifications embedded in inherited UI into maintained adapters.
- Keep platform-owned services such as Steam profiles and the native server browser accessible.
- Maintain an inventory of existing inherited modifications that require compatibility review.
- Verify updates against a clean disposable Sandbox framework baseline.

Do not replace inherited UI by covering it with another interactive interface. The final integration must remove duplicate rendering, event handling and input ownership.

---

## 4. Shared interface services

Establish these responsibilities before scaling the redesign across every module.

 | Service | Responsibility |
 |---|---|
 | UI Manager | Creates, coordinates and retires interface owners |
 | Navigation Manager | Maintains page history, selection and return paths |
 | Input Manager | Resolves shortcuts, focus, controller and cursor ownership |
 | Theme Manager | Provides shared colors, typography and sizing |
 | Component Library | Provides reusable interface controls |
 | Notification Manager | Coordinates alerts, messages and feedback |
 | Inventory Service | Provides authoritative item information |
 | Equipment Service | Manages equipped gear and eligibility |
 | Hotbar Service | Maintains shortcut assignments and synchronization |
 | Item Capability Registry | Defines supported item actions |
 | Equipment Effect Registry | Controls approved gameplay bonuses |
 | Build Access Policy | Enforces permitted construction functionality |
 | Sandbox Adapters | Connect DarkRP interfaces to supported gameplay systems |

These are logical responsibilities. Reuse existing DarkRP services where they already provide the required behavior.

Every screen should consume a shared source of current state. Avoid independent copies of inventory, balance, permissions or equipment data that can drift apart.

---

# Part III — Visual design system

## 5. DarkRP Next design language

### Default appearance

Create a polished, contemporary gaming interface.

- Deep charcoal backgrounds.
- Layered surfaces with subtle separation.
- Warm, readable primary text.
- Muted secondary descriptions.
- Customizable accent colors.
- Distinct positive, warning and destructive states.
- Consistent original branding.
- Clean square and rectangular item tiles.
- Restrained shadows.
- Subtle rounded corners.
- Crisp icons with short labels.
- Minimal decorative clutter.

Avoid excessive gradients, excessive glowing elements, oversized headings and repeated information.

### Shared visual measurements

 | Element | Default target |
 |---|---|
 | Primary button | 45px |
 | Compact button | 36–40px |
 | Standard padding | 10px |
 | Compact spacing | 5px |
 | Section spacing | 10–16px |
 | Inventory tile | 64px |
 | Equipment slot | 64–80px |
 | Hotbar slot | 45–64px |
 | Standard corner radius | 6–8px |
 | Interface transitions | 100–160ms |

These measurements adapt to the usable viewport and interface scale.

### Typography

- One consistent font family.
- Clearly differentiated page titles, headings, labels and descriptions.
- Legible text at small resolutions.
- Predictable wrapping.
- Full identifiers displayed where exact confirmation is necessary.
- No clipped action labels.
- No single-character identifier wrapping when sufficient width exists.

### Shared component library

Build reusable components for:

- Application shells.
- Sidebar navigation.
- Section selectors.
- Search fields.
- Filters.
- Dropdown menus.
- Buttons.
- Toggle switches.
- Item tiles.
- Equipment slots.
- Hotbar slots.
- Player cards.
- List rows.
- Information panels.
- Progress indicators.
- Confirmation dialogs.
- Context menus.
- Tooltips.
- Notifications.
- Status badges.
- Empty and loading states.
- Error messages.
- Pagination.
- Fixed action footers.
- Keybinding indicators.
- Color selectors.

Each component supports the common palette, hover, focus, selection, disabled state and controller navigation.

---

## 6. Player interface customization

All DarkRP interfaces must respond to shared player preferences.

### Appearance settings

- Theme presets.
- Accent color.
- Background color.
- Panel color.
- Primary and secondary text.
- Warning, success and danger colors.
- Interface scale.
- Compact layout.
- Reduced motion.
- High-contrast presentation.

### HUD settings

- HUD scale.
- Player portrait visibility.
- Wallet visibility.
- Salary visibility.
- Compact player status.
- Hotbar size.
- Hotbar visibility.
- Notification preferences.
- Available objective indicators.

### Settings behavior

- Live preview.
- Apply.
- Cancel.
- Reset.
- Undo where applicable.
- Saved and preview values clearly distinguished.
- Protection against unreadable color combinations.
- Safe handling of conflicting external preference changes.
- Restore saved preferences after reconnect.

Do not place fixed text or background colors inside individual modules where a shared theme value exists.

---

# Part IV — Controls and navigation

## 7. Unified control scheme

 | Input | Action |
 |---|---|
 | **Q** | Build & Tools |
 | **F4** | City & Roleplay |
 | **M** | Alternate City shortcut when available |
 | **C** | Object Inspector |
 | **Tab / Score** | Hold scoreboard |
 | **O** | Toggle scoreboard when available |
 | **P / F6** | Private replies through an available binding |
 | **H** | Quick hotbar management |
 | **1–9, 0** | Active hotbar shortcuts |
 | **Alt+1** | Select hotbar 1 |
 | **Alt+2** | Select hotbar 2 |
 | **Alt+3** | Select hotbar 3 |
 | **Mouse wheel** | Cycle applicable active shortcuts |
 | **Previous weapon** | Return to previous eligible weapon |
 | **Middle mouse** | Quick tool selection |
 | **E / Use** | Applicable world interaction |
 | **Escape** | Close the current layer or return |

Provide a visible route to Inventory through F4 and allow a dedicated inventory shortcut to be configured. Do not silently override existing player bindings.

### Input priority

Process input in this order:

1. Platform and system overlays.
2. Active chat and text composition.
3. Confirmation dialogs and modal controls.
4. Current menu or inspector.
5. Active construction, dragging or weapon-specific input.
6. Hotbar management and selection.
7. Normal gameplay controls.

### Alt combination handling

Alt already participates in walking and construction snapping.

The new input resolver must:

- Recognize the Alt combination before processing an ordinary number-key activation.
- Preserve walking and snapping when Alt is pressed alone.
- Preserve construction-owned shortcuts while an active tool consumes input.
- Prevent Alt+1 from activating slot 1.
- Respect rebound keys.
- Ignore text-entry and chat input.
- Support controller alternatives.
- Expose clickable bar selectors whenever keyboard shortcuts are unavailable.

### Navigation rules

- One primary interactive interface at a time.
- One cursor owner.
- Predictable Back and Close controls.
- Escape closes the topmost layer first.
- Opening a submenu preserves its previous screen.
- Returning restores search, selection, page and scroll.
- An expired selection returns safely to the appropriate list.
- No action submits automatically during resizing or navigation.
- Closing restores mouse look and gameplay control.
- Delayed actions cannot operate on replaced screens.

---

# Part V — Complete F4 roleplay experience

## 8. Main menu structure

The F4 menu becomes the central character and roleplay dashboard.

```text
┌────────────────────────────────────────────────────────────────────┐
│ DARKRP NEXT       CITY & ROLEPLAY        BUILD & TOOLS          ×  │
├──────────────────┬─────────────────────────────────────────────────┤
│                  │                                                 │
│  Player profile  │  HOME                                           │
│  Current job     │                                                 │
│                  │  ┌────────────┐ ┌────────────┐ ┌────────────┐   │
│  Home            │  │ Inventory  │ │ Equipment  │ │    Jobs    │   │
│  Inventory       │  └────────────┘ └────────────┘ └────────────┘   │
│  Equipment       │                                                 │
│  Jobs            │  ┌────────────┐ ┌────────────┐ ┌────────────┐   │
│  Shop            │  │    Shop    │ │  Property  │ │   Garage   │   │
│  Property        │  └────────────┘ └────────────┘ └────────────┘   │
│  Garage          │                                                 │
│  City            │  CURRENT OBJECTIVE                              │
│  Payments        │  Relevant task and progress                     │
│                  │                                                 │
│  Help            │  CITY UPDATES                                   │
│  Settings        │  Latest relevant announcement                   │
└──────────────────┴─────────────────────────────────────────────────┘
```

### Primary destinations

 | Destination | Function |
 |---|---|
 | Home | Character overview and frequent actions |
 | Inventory | Owned items and all three hotbars |
 | Equipment | Weapons, armor and special equipment |
 | Jobs | Employment and job progression |
 | Shop | Approved products and services |
 | Property | Doors, ownership and access |
 | Garage | Vehicle management |
 | City | Laws, elections, notices and events |
 | Payments | Money transfers and receipts |
 | Character | Identity and permitted appearance |
 | Help | Guides, reports and controls |
 | Settings | Interface and player preferences |

Administration appears only when the player has appropriate permissions.

### Home design

Display:

- Player portrait.
- Character name.
- Current employment.
- Available balance.
- Salary.
- Current objective.
- Frequently used actions.
- Relevant city announcements.
- Important notification counts.

Keep inactive systems and unavailable actions out of the primary navigation unless a disabled explanation is useful.

Home shortcuts and sidebar entries lead to the same destination and state owner.

---

# Part VI — Complete inventory system

## 9. Inventory architecture

The game will maintain three distinct systems.

 | System | Purpose |
 |---|---|
 | **Inventory** | Items the player owns |
 | **Equipment** | Functional gear currently equipped |
 | **Hotbars** | Shortcuts to available weapons, tools and usable items |

A hotbar shortcut does not create an item, grant equipment, change ownership or increase carrying capacity.

### Item capabilities

Introduce DarkRP-owned item definitions that can describe:

- Stable product identifier.
- Display name.
- Description.
- Icon.
- Category.
- Stackability.
- Maximum stack where applicable.
- Usable actions.
- Equipment compatibility.
- Job restrictions.
- Permission requirements.
- Protection eligibility.
- Hotbar eligibility.
- Relevant equipment effects.
- Approved model or visual representation.

Preserve existing product registrations through compatible optional capability definitions.

Do not require every existing product or addon to be rewritten.

### Inventory records

Support both:

- **Stacked items** such as food and materials.
- **Individually tracked items** such as functional equipment requiring separate condition or identity.

Retain original ownership and quantities when migrating existing records.

Only introduce unique instances where gameplay requires them.

---

## 10. Inventory interface

```text
┌─────────────────────────────────────────────────────────────────────┐
│ INVENTORY             EQUIPMENT                   Search…       ×  │
├──────────────────────────────────────────┬──────────────────────────┤
│ All   Weapons   Food   Gear   Materials  │ ITEM DETAILS             │
│                                          │                          │
│ [     ] [     ] [     ] [     ] [     ]  │        Item icon         │
│ [     ] [     ] [     ] [     ] [     ]  │                          │
│ [     ] [     ] [     ] [     ] [     ]  │        Item name         │
│ [     ] [     ] [     ] [     ] [     ]  │        Quantity          │
│                                          │        Description       │
│                                          │                          │
│ Available capacity                       │  [Use] [Assign] [More]   │
├──────────────────────────────────────────┴──────────────────────────┤
│ HOTBARS                                               Edit   Reset │
│                                                                     │
│  ● 1   [1] [2] [3] [4] [5] [6] [7] [8] [9] [0]          Alt + 1   │
│  ○ 2   [1] [2] [3] [4] [5] [6] [7] [8] [9] [0]          Alt + 2   │
│  ○ 3   [1] [2] [3] [4] [5] [6] [7] [8] [9] [0]          Alt + 3   │
└─────────────────────────────────────────────────────────────────────┘
```

### Inventory tiles

Each occupied slot displays:

- Item icon.
- Short readable name.
- Stack quantity.
- Equipped indicator.
- Protected or locked status.
- Relevant availability state.
- Clear selection and keyboard focus.

Empty slots use a restrained visual treatment.

Do not invent storage capacity. Represent actual server-supported limits.

### Inventory categories

- All items.
- Weapons.
- Tools.
- Consumables.
- Armor.
- Special gear.
- Materials.
- Miscellaneous.
- Favorites.

Hide unsupported categories.

### Inventory actions

Depending on the current item and permissions:

- Inspect.
- Use.
- Equip.
- Unequip.
- Assign to hotbar.
- Favorite.
- Protect.
- Unprotect.
- Give preview.
- Discard with confirmation.

Preserve the existing disabled-sales and preview-only transfer restrictions.

### Inventory data improvements

The current four-item page format is insufficient for the proposed full inventory experience.

Provide an authoritative inventory browsing interface supporting:

- Stable item identities.
- Efficient page or range loading.
- Search.
- Filtering.
- Sorting.
- Relevant metadata.
- Current quantities.
- Inventory revisions.
- Current equipment associations.
- Availability information.

Distinguish items outside the loaded page from items no longer owned.

A filtered list, delayed response or incomplete page must never remove a valid hotbar assignment.

---

# Part VII — Equipment and character gear

## 11. Equipment interface

Keep the initial equipment system practical and focused.

Character outfits remain associated with the player and approved job appearance systems.

Do not introduce unnecessary individual shirt, trousers, boots and separate armor-piece management in the first release.

```text
┌───────────────────────────────────────────────────────────────┐
│ INVENTORY             EQUIPMENT                            ×  │
├──────────────────┬────────────────────────┬───────────────────┤
│                  │                        │                   │
│ PRIMARY          │                        │ ARMOR             │
│   [        ]     │                        │   [        ]      │
│                  │                        │                   │
│ SECONDARY        │       CHARACTER        │ SPECIAL GEAR      │
│   [        ]     │        PREVIEW         │   [        ]      │
│                  │                        │                   │
│ MELEE            │                        │ JOB EQUIPMENT     │
│   [        ]     │                        │   [        ]      │
│                  │                        │                   │
├──────────────────┴────────────────────────┴───────────────────┤
│ Selected equipment                                             │
│ Description   Requirements   Effects       [Equip] [Remove]   │
└───────────────────────────────────────────────────────────────┘
```

### Initial equipment slots

 | Slot | Purpose |
 |---|---|
 | Primary | Main approved weapon |
 | Secondary | Sidearm or secondary weapon |
 | Melee | Approved melee weapon |
 | Armor | One complete armor item |
 | Special gear | Optional registered functional gear |
 | Job equipment | Job-specific equipment |

Special gear and job equipment slots become visible when the server provides eligible equipment.

Tools remain available through the tool system and hotbar.

### Expandable foundation

Support future registered equipment such as:

- Gloves.
- Protective masks.
- Gas masks.
- Medical equipment.
- Police equipment.
- Specialized work gear.
- Protective accessories.
- Additional job-specific equipment.

Additional slots can be registered without rewriting the base inventory.

### Character appearance

- Preserve player-associated outfits.
- Preserve existing job uniforms.
- Preserve authorized clothing tints.
- Preserve existing preview, recall, reset and cancellation behavior.
- Clearly distinguish cosmetic appearance from functional equipment.
- Support server-approved outfit and accessory effects where configured.

### Server-authoritative equipment

Every equip or unequip request validates:

- Account and active session.
- Current ownership.
- Item identity.
- Equipment slot.
- Current inventory revision.
- Job eligibility.
- Permission requirements.
- Existing equipment.
- Current player condition.
- Applicable restrictions.

Equipment remains associated with the same owned item. Equipping cannot create a second copy.

Prevent discarding, transferring or otherwise consuming equipped items without first passing the appropriate equipment and ownership checks.

---

## 12. Equipment bonuses and effects

Provide an expandable, server-configured equipment effect system.

### Supported effect categories

- Armor protection.
- Approved environmental protection.
- Job-specific capabilities.
- Authorized movement modifiers.
- Approved utility bonuses.
- Future registered equipment effects.

Only effects with working, verified server integrations can be enabled.

### Effect rules

- Server-controlled values.
- Explicit minimum and maximum values.
- Explicit stacking policy.
- No client-defined bonuses.
- No unintended duplicate effects.
- Remove effects when eligibility ends.
- Recalculate after respawn and job changes.
- Preserve remaining armor and applicable item condition.
- Display exact relevant effects before equipping.

Ordinary cosmetic clothing and accessories provide no bonus unless the server has explicitly registered one.

### Armor depletion

Integrate with the existing server-controlled armor mechanics.

- Damage reduces armor normally.
- Unequipping preserves remaining eligible armor.
- Re-equipping cannot restore depleted armor.
- Reconnecting cannot restore depleted armor.
- Changing jobs cannot duplicate armor.
- Equipment replacement must preserve or remove the previous effect correctly.

New armor behavior must be tested against damage, death and interrupted equipment changes.

---

# Part VIII — Three fully customizable hotbars

## 13. Hotbar design

**Three independent hotbars. Ten slots per hotbar. Thirty total shortcut positions.**

### Active gameplay hotbar

```text
                     HOTBAR 1

      ┌─────┬─────┬─────┬─────┬─────┬─────┬─────┬─────┬─────┬─────┐
      │  1  │  2  │  3  │  4  │  5  │  6  │  7  │  8  │  9  │  0  │
      │     │     │     │     │     │     │     │     │     │     │
      └─────┴─────┴─────┴─────┴─────┴─────┴─────┴─────┴─────┴─────┘

                           ●  ○  ○
```

Only the active hotbar appears during normal gameplay.

All three remain visible and editable on the Inventory page.

### Default controls

 | Control | Behavior |
 |---|---|
 | 1–9 | Select matching shortcut |
 | 0 | Select shortcut ten |
 | Alt+1 | Switch to hotbar one |
 | Alt+2 | Switch to hotbar two |
 | Alt+3 | Switch to hotbar three |
 | Mouse wheel | Cycle eligible active shortcuts |
 | Previous weapon | Return to the previous eligible weapon |
 | H | Quick management mode |
 | Inventory | Complete hotbar customization |

Changing bars must never automatically equip an item, consume food, fire a weapon or activate a tool.

### Example player layouts

 | Slot | Hotbar 1 — Everyday | Hotbar 2 — Building | Hotbar 3 — Roleplay |
 |---|---|---|---|
 | 1 | Primary weapon | Physics gun | Food |
 | 2 | Secondary weapon | Builder | Drink |
 | 3 | Melee | No-collide | Job item |
 | 4 | Toolgun | Available | Medical item |
 | 5 | Camera | Material | Utility |
 | 6 | Food | Color | Available |
 | 7 | Utility | Available | Available |
 | 8 | Available | Available | Available |
 | 9 | Available | Available | Available |
 | 0 | Available | Remover | Available |

This is an example of player customization. Initial layouts must reflect genuinely available player equipment and registered capabilities.

### Supported shortcuts

- Owned weapons.
- Permitted tools.
- Approved food and consumables.
- Functional job items.
- Eligible equipment actions.
- Future registered usable items.

A shortcut preserves all safety requirements associated with the underlying action.

Selecting an item requiring confirmation opens its existing review process.

---

## 14. Hotbar customization

The inventory editor must allow players to:

- Drag items onto shortcut positions.
- Assign items through a context menu.
- Select a source and destination without dragging.
- Rearrange shortcuts.
- Swap two occupied positions.
- Move between hotbars.
- Assign the same eligible item to different hotbars.
- Clear an individual shortcut.
- Select the active hotbar.
- Reset one hotbar.
- Reset all hotbars with confirmation.

Prevent duplicate assignments of the same shortcut within a single bar by moving the existing assignment to its new position.

Clearing or moving a shortcut has no effect on actual item ownership.

### Slot states

- Empty.
- Assigned.
- Selected.
- Equipped.
- Unavailable.
- Restricted.
- Out of stock.
- Editing.
- Pending.
- Valid destination.
- Invalid destination.

Use clear icons, borders, quantity labels and understandable descriptions.

Never identify an empty slot by comparing a weapon's display name with the word “Empty.”

### Additional HUD preferences

- Always visible.
- Visible during selection.
- Fade when inactive.
- Compact display.
- Hotbar scale.
- Shortcut number visibility.
- Active bar indicator.

Preserve necessary combat and interaction feedback when minimizing the HUD.

---

## 15. Hotbar persistence and synchronization

Hotbar layouts are stored on the DarkRP server for each player account.

### Saved configuration

- Three independent shortcut arrays.
- Exactly ten positions per array.
- Active hotbar index.
- Stable shortcut references.
- Layout revision.
- Storage schema version.

Use stable approved weapon, tool, item or equipment identities.

Never save temporary game object references, panel references or transient network object handles.

### Synchronization rules

- Load the player's layout after authenticated profile admission.
- Reconcile it against the current player inventory and permissions.
- Validate every requested layout mutation.
- Save changes through the authoritative persistence system.
- Return the confirmed layout and revision.
- Reject stale saves without overwriting newer changes.
- Restore the latest authoritative layout after reconnect.
- Support cross-device restoration on the same server profile.
- Provide safe recovery when storage is unavailable.

Maintain previous saved data during migration.

### Missing and restricted items

 | Situation | Required behavior |
 |---|---|
 | Item outside the current inventory page | Keep the shortcut pending authoritative resolution |
 | Consumable exhausted | Show unavailable with zero quantity |
 | Job temporarily changed | Disable restricted shortcut |
 | Weapon lost on death | Preserve layout preference without granting the weapon |
 | Tool permission revoked | Prevent activation immediately |
 | Item permanently removed | Retire its invalid assignment after authoritative confirmation |
 | Saved definition unavailable | Preserve recoverable saved identity and show unavailable |
 | Inventory replaced | Rebuild references against the current authoritative inventory |

---

# Part IX — Complete building experience

## 16. Custom Q menu

```text
┌───────────────────────────────────────────────────────────────────┐
│ DARKRP NEXT        BUILD & TOOLS         CITY & ROLEPLAY       ×  │
├───────────────────┬─────────────────────────────┬─────────────────┤
│ Favorites         │ Search construction…        │ ITEM PREVIEW    │
│ Recent            │                             │                 │
│                   │ [     ] [     ] [     ]     │                 │
│ Props             │ [     ] [     ] [     ]     │ Selected item   │
│ Construction      │ [     ] [     ] [     ]     │                 │
│ Materials         │ [     ] [     ] [     ]     │ Description     │
│ Tools             │                             │ Requirements    │
│                   │                             │ Limits          │
│ Utilities         │                             │                 │
│                   │                             │ [Place]         │
│ Settings          │                             │ [Favorite]      │
└───────────────────┴─────────────────────────────┴─────────────────┘
```

### Construction catalogue

- Approved props.
- Building pieces.
- Builder shapes.
- Structural components.
- Walls and floors.
- Materials.
- Furniture.
- Decorations.
- Approved entities.
- Recent selections.
- Favorites.
- Search.
- Categories.
- Previews.
- Applicable costs and limits.

Preserve approved catalogue restrictions and existing content permissions.

Do not reintroduce unrestricted workshop browsing, arbitrary weapons, NPC spawning or unauthorized entities.

### Permitted building tools

 | Category | Included tools |
 |---|---|
 | Selection | Select through C |
 | Construction | Builder |
 | Structural | No-collide |
 | Editing | Remover, color, material |

The original sixteen entries included fifteen toolgun modes and Select through C. Q and the middle-mouse picker must offer only the five toolgun modes above. Select remains available through C.

### Excluded functionality

- Duplicator and player wiring.
- Powered wheels.
- Motors.
- Hydraulics.
- Muscles.
- Winches.
- Hoverballs.
- Thrusters.
- Balloons.
- Emitters.
- Trails.
- Unrestricted spawning tools.

Ordinary approved wheel-shaped props remain available for structural building.

The internal spawning service remains available exclusively through permitted gameplay operations.

---

## 17. Custom building utilities

Provide DarkRP-owned interfaces for:

- Tool settings.
- Preset management.
- Material selection.
- Color selection.
- Construction history.
- Undo.
- Authorized cleanup.
- Ownership.
- Prop protection.
- Trusted builders.
- Sharing and revocation.
- Building limits.
- Physics gun settings.
- Construction help.
- Relevant player preferences.

Keep administrative utilities inside permission-aware staff sections.

### Duplicator retirement

Remove the Dupes tab and Duplicator from Quick Tools, Q and the middle-mouse picker. A saved Dupes tab preference must reopen on Props. Reject direct selection and saved paste requests. Keep saved creations and their metadata intact.

---

## 18. Custom C menu and object interaction

Replace the inherited inspector and contextual tools.

### Object details

- Object name.
- Preview.
- Ownership.
- Available permissions.
- Applicable properties.
- Relevant current state.

### Contextual actions

- Select.
- Multiselect.
- Move.
- Freeze.
- Unfreeze.
- Axis locking.
- Collision settings.
- Color.
- Material.
- Removal.
- Sharing.

Display applicable authorized actions only.

Hide wiring actions and endpoint markers in C and the wiring entry in Q. Reject player requests to create or remove links. Preserve existing map connections and saved settings.

### Additional presentation migration

- Tool radial.
- Builder shape selection.
- Middle-mouse tool picker.
- Selection outlines.
- Drag indicators.
- World-space markers.
- Measurement indicators.
- Placement guidance.
- Material and resource selection dialogs.
- Tool preset editors.
- Context popups.
- Property editors.

Preserve hold, toggle and pin preferences where supported.

The existing inspector depends on concrete Sandbox menu-host components. Prove an independent presentation adapter can preserve the underlying behavior before retiring those components.

---

## 19. Server-authoritative building policy

Maintain one approved capability registry for Q, C, hotbars, presets and server admission.

### Required enforcement

 | Operation | Enforcement |
 |---|---|
 | Tool browsing | Show approved and eligible tools |
 | Selecting a tool | Validate the requested tool mode |
 | Restoring a preset | Revalidate current eligibility |
 | Activating a tool | Reject prohibited actions before mutation |
 | Editing an object | Validate current permissions and ownership |
 | Spawning an entity | Inspect approved placement |
 | Loading a duplication | Validate serialized contents |
 | Player paste requests | Refuse every request before placement, including requests for saved creations |
 | Delayed placement | Recheck actor, session and permissions |

Reject unknown tool modes until explicitly reviewed.

Preserve existing job restrictions, ownership checks, quotas, costs, cleanup rules and authority boundaries.

### Duplication restrictions

Keep serialized data and full object graph validation as defensive checks. Passing these checks never authorizes a player paste. Preserve existing saved creations.

Inspect:

- Nested objects.
- Disabled components.
- Old saved creations.
- Registered entity components.
- Prefab references.
- Component aliases.
- Mixed permitted and prohibited constructions.

Reject prohibited constructions atomically.

Keep ordinary structural models, legitimate map objects, existing vehicles and unrelated gameplay entities unaffected.

### Current implementation gates

CORE-3147 and PROP-3092 have staged initial server-side filtering and duplication admission work.

Additional verification remains necessary for:

- Direct tool selection.
- Preset restoration.
- Identical internal and direct spawn payloads.
- Unresolved prefab aliases and patches.
- Delayed authorization changes.
- Legitimate vehicle and map behavior.

These remain release blockers until supported enforcement is demonstrated.

---

# Part X — Scoreboard and HUD

## 20. Complete scoreboard replacement

The actual Score input must open the DarkRP scoreboard.

The previous problem was caused by the inherited scoreboard remaining mounted while the custom roster separately rejected held Score input.

### New scoreboard

```text
┌──────────────────────────────────────────────────────────────┐
│ PLAYERS       32 Online                   Search players…    │
├──────────────────────────────────────────────────────────────┤
│      Player                      Job             Ping     ♫  │
│ [●]  Alex Morgan                 Police Officer   24      ◉  │
│ [●]  Jamie Carter                Citizen          36      ◉  │
│ [●]  Taylor Reed                 Courier          42      ◉  │
├──────────────────────────────────────────────────────────────┤
│ Filters                 Sort                   Esc · Close   │
└──────────────────────────────────────────────────────────────┘
```

### Features

- Player portraits.
- Names.
- Public job information.
- Ping.
- Speaking indicators.
- Individual mute controls.
- Search.
- Sorting.
- Filters.
- Player details.
- Authorized social actions.
- Relevant public staff identification.

### Required behavior

- Hold Tab to display.
- Release Tab to close.
- Use the alternate toggle for extended interaction.
- Transition between held and toggle modes without duplicate mounts.
- Preserve selected identity through sorting and filtering.
- Handle duplicate names safely.
- Retire disconnected and replaced player controls.
- Never capture chat input unintentionally.
- Immediately restore mouse look when closing.

Integrate the staged SCORE-3073 presentation and SCORE-3074 ownership changes after verifying their compatibility with the new system scene.

---

## 21. Complete gameplay HUD

```text
┌───────────────────────────────────────────────────────────────┐
│ Interaction prompt                         Notifications      │
│                                                               │
│                                                               │
│                          Crosshair                            │
│                                                               │
│                                                               │
│ Current objective                             Weapon / Ammo   │
│                                                               │
│ Player status         [1][2][3][4][5][6][7][8][9][0]         │
│ Health · Armor                     ● ○ ○                      │
│ Job · Wallet · Salary                                         │
└───────────────────────────────────────────────────────────────┘
```

### Character information

- Portrait.
- Name.
- Current job.
- Health.
- Armor.
- Wallet.
- Salary.
- Relevant needs.
- Downed and incapacitated state.

### Gameplay indicators

- Active hotbar.
- Weapon and ammunition.
- Crosshair.
- Pickup feedback.
- Damage direction.
- Death and kill feed.
- Voice indicators.
- Interaction prompts.
- Ownership information.
- Door information.
- Job objectives.
- Courier directions.
- Tool instructions.
- Placement feedback.
- Temporary warnings.
- Loading and connection status.

### Additional overlays

- Player nameplates.
- Speaking state.
- Vehicle information.
- Camera interfaces.
- Scoped weapon displays.
- Spectator information.
- Free camera presentation.
- World-space interaction labels.
- Relevant diagnostics for authorized users.

### Layout requirements

- Prevent overlapping HUD elements.
- Allocate shared screen regions for simultaneous indicators.
- Measure real viewport and transformed positions.
- Preserve HUD visibility preferences.
- Keep passive elements from taking input.
- Handle screen resizing, respawn and scene turnover.
- Avoid relying on another inherited panel's height or existence after migration.

---

# Part XI — Complete gameplay module migration

## 22. Jobs and employment

- Searchable job cards.
- Job categories.
- Current job indicator.
- Salary.
- Available positions.
- Requirements.
- Description.
- Eligibility.
- Application review.
- Job-specific equipment.
- Uniform.
- Cooldown.
- Opening alerts.
- Agenda.
- Demotion and departure feedback.

The first screen should present searchable jobs immediately when data is available.

Provide one clear loading action when the server requires an explicit request.

Keep advanced timing and application settings inside job details.

---

## 23. Economy, shopping and commerce

### Shopping

- Searchable product grid.
- Item icons.
- Prices.
- Quantities.
- Purchase limits.
- Available capacity.
- Product descriptions.
- Purchase review.
- Receipt.
- Rejection and recovery.

### Payments

- Recipient search.
- Exact identity confirmation.
- Amount entry.
- Applicable fees.
- Review.
- Confirm.
- Cancel.
- Successful or declined result.
- Private receipt access.

Display the verified amount and recipient once in the primary confirmation summary.

### Additional supported economy interfaces

- Salaries.
- Taxes.
- Collectible currency.
- Vendors.
- Shipments.
- Production.
- Rewards.
- Tips and donations.

Keep unavailable economic systems disabled until their own gameplay requirements are satisfied.

---

## 24. Property and doors

Preserve the latest Downtown implementation and all independently integrated door changes.

### Property workspace

- Property search.
- Owned properties.
- Current ownership.
- Door groups.
- Property titles.
- Lock and unlock.
- Access management.
- Shared access.
- Revoke access.
- Ownership requirements.
- Existing purchase workflows.
- Property feedback.

### World interaction

Use compact contextual prompts for:

- Door identity.
- Ownership.
- Available actions.
- Lock state.
- Permission denial.
- Interaction guidance.

Keep inspection details and advanced sharing controls behind appropriate navigation.

Do not introduce timed property access until the backing server contract supports it.

---

## 25. Garage and vehicles

- Vehicle cards.
- Vehicle preview.
- Owned vehicles.
- Parked vehicles.
- Issued passes.
- Borrowed passes.
- Pinned vehicles.
- Search and filtering.
- Model comparison.
- Vehicle location.
- Passenger access.
- Return and recovery.
- Expiry information.
- Bulk return review.
- Missing and stale selection recovery.

Keep technical reference searches and detailed diagnostics under More.

Respect authoritative vehicle state when a vehicle changes location, parking state or ownership.

Provide separate driving, passenger and interaction HUD components where supported.

---

## 26. City, government and law

- City announcements.
- Laws.
- Government information.
- Elections.
- Voting.
- Polls.
- Proposals.
- Event registration.
- Attendance.
- Contracts.
- Permits.
- Emergency states.
- Custody and detention information.
- Release information.
- Applicable legal interactions.

Only display supported capabilities and authorized information.

Maintain exact ballot identity, eligibility, expiry and confirmation.

Keep requests awaiting server acknowledgement clearly distinguishable from successful registration or voting.

---

## 27. Communication and community

- Private messages.
- Private server replies.
- Team communication.
- Proximity communication indicators.
- Announcements.
- Letters.
- City notices.
- Bulletin boards.
- Noticeboard previews.
- Event messages.
- Organization or job communication where supported.

### Private reply reader

- One understandable unread summary.
- Clear filters.
- One active message detail.
- Previous and next navigation.
- Copy where supported.
- Dismiss.
- Clear.
- Expired-message handling.
- New-message arrival handling.
- Privacy protection.

Correct all hardcoded shortcut instructions that do not reflect the player's available bindings.

---

## 28. Needs, medical, social and activities

- Hunger.
- Consumables.
- Food and drink.
- Medical treatment.
- Relevant status effects.
- Rest where supported.
- Emotes.
- Social activities.
- Timed events.
- Prize draws.
- Job-related challenges.
- AFK and inactivity warnings.

Provide concise HUD indicators and contextual details.

Do not expose inactive gameplay features as usable actions.

---

## 29. Character and appearance

- Player identity.
- Character name.
- Current job.
- Character preview.
- Approved outfit appearance.
- Permitted color choices.
- Tint strength.
- Saved favorites.
- Recall.
- Reset.
- Undo.
- Cancel.
- Job uniform restrictions.

Keep outfit ownership associated with the player.

Functional gear remains inside Equipment.

---

# Part XII — Reporting and administration

## 30. Player reporting

Create a straightforward reporting workflow.

1. Select the player.
2. Enter the reason.
3. Review necessary information.
4. Submit.
5. Receive private confirmation.
6. Track progress.
7. Supply clarification when permitted.

Support:

- Duplicate player names.
- Exact recipient identification.
- Draft preservation.
- Invalid input correction.
- Pending submission.
- Delayed acknowledgements.
- Separate receipts.
- Return to the previous screen.

Closing an already submitted request must never imply that the report was withdrawn.

---

## 31. Staff administration

Provide a permission-aware staff application using the same design system.

### Administrative sections

- Overview.
- Incoming reports.
- Assigned cases.
- Case details.
- Claims.
- Player lookup.
- Staff messaging.
- History.
- Audit records.
- Permissions.
- Groups.
- Authorized sanctions.
- Spectating.
- Server settings.
- Map management.
- Authorized cleanup and assistance.

### Required protections

- Recheck permissions at execution.
- Validate role hierarchy.
- Retire private controls when access changes.
- Prevent disclosure of restricted report contents.
- Preserve drafts only while appropriate authorization remains.
- Keep acknowledgements correlated with the correct case.
- Reject stale callbacks.
- Restore the correct filtered page when returning.

Preserve the staged reporting improvements from PROP-3091 and earlier verified moderation work.

---

# Part XIII — Startup, loading and onboarding

## 32. Custom startup interface

- DarkRP Next branding.
- Original background artwork.
- Server browsing.
- Join controls.
- Player settings.
- Help.
- Controls.
- Connection status.
- Failure recovery.

### Loading screen

- Current loading stage.
- Server information.
- Map information.
- Genuine progress where available.
- Helpful gameplay tips.
- Cancellation.
- Recoverable connection errors.

Validate the actual compiled menu scene and its inclusion in the final client package.

A successful direct connection does not establish that the normal startup interface works.

---

## 33. First-time player experience

Provide short, dismissible onboarding.

### Initial introduction

- Movement and interaction.
- F4 city navigation.
- Q building.
- Inventory.
- Equipment.
- Three hotbars.
- Alt switching.
- Jobs.
- Property.
- Server rules.
- Help and reporting.

### Returning players

- Restore preferences.
- Restore eligible equipment.
- Restore hotbar layouts.
- Show important changes when applicable.
- Avoid repeating completed onboarding unnecessarily.

Keep onboarding accessible through Help.

---

# Part XIV — Persistence and technical contracts

## 34. Required data models

Introduce versioned DarkRP-owned records for the following responsibilities.

 | Record | Purpose |
 |---|---|
 | Item definition | Approved metadata and capabilities |
 | Inventory item | Existing stack or tracked individual instance |
 | Equipment definition | Compatible slots, effects and restrictions |
 | Equipment state | Current equipped identities and remaining condition |
 | Hotbar shortcut | Typed reference to a permitted action or item |
 | Hotbar layout | Three groups of ten shortcuts |
 | Player loadout | Equipment and hotbar configuration |
 | UI preferences | Existing appearance, accessibility and display choices |
 | Build capability | Registered construction functionality and eligibility |

### Persistence rules

- Keep account ownership server-authoritative.
- Preserve existing profile and purchase history.
- Maintain backward-compatible reading.
- Version new saved records.
- Validate saved records before use.
- Migrate existing owned items without granting duplicates.
- Preserve existing balances and receipts.
- Ensure equipment and inventory mutations commit consistently.
- Detect stale revisions and repeated requests.
- Recover safely from interrupted saves.

Use the existing authenticated account profile as the ownership anchor for synchronized layouts.

### Supported requests

Provide validated operations for:

- Reading inventory.
- Reading equipment.
- Equipping and unequipping.
- Assigning shortcuts.
- Moving and swapping shortcuts.
- Clearing shortcuts.
- Selecting the active bar.
- Saving and restoring layouts.
- Resolving usable-item actions.
- Checking tool eligibility.

Extend the existing supported request infrastructure where possible.

Document new public interfaces, ownership, execution side and return behavior in the architecture index.

---

# Part XV — Performance and quality

## 35. Performance requirements

- Avoid full-menu rebuilds every frame.
- Update changed content selectively.
- Preserve functional control identity during harmless redraws.
- Invalidate old actions safely during real replacement.
- Cache reusable icons and presentation information.
- Load previews on demand.
- Avoid unnecessary network requests.
- Use efficient scrolling for large inventories.
- Avoid repeated expensive scene searches.
- Defer unnecessary work while interfaces are hidden.
- Prevent retained panels from accumulating after closure.

Measure menu opening time, frame cost, memory allocations, network requests and average and high-percentile response times on representative workloads.

Do not claim performance improvements without comparative evidence.

---

## 36. Accessibility and responsive layout

Every applicable interface supports:

- 720×540.
- 1280×720.
- 1920×1080.
- 2560×1440.
- Ultrawide layouts where supported.
- Increased and reduced interface scale.
- Long names.
- Long descriptions.
- Large numbers.
- Multiple languages.
- High-contrast colors.
- Keyboard.
- Mouse.
- Controller.

### Small-screen behavior

When space is limited:

- Collapse the sidebar into a drawer.
- Move detail panels into a dedicated detail view.
- Keep critical actions reachable.
- Preserve the active selection.
- Allow the inventory content and hotbar editor to scroll independently where necessary.
- Keep all ten shortcut positions identifiable.
- Keep all three hotbars present and accessible on the Inventory page.
- Never shrink important controls to unusable sizes.

---

# Part XVI — Development group and execution

## 37. Unified ownership

Continue using the existing development group.

 | Owner | Primary responsibilities |
 |---|---|
 | **Coordinator** | Architecture, system composition, shared integration, input coordination, migration inventory and guarded checks |
 | **Client UI** | F4 shell, inventory grid, equipment screen, inventory hotbar editor, commerce and property |
 | **Theme** | Shared components, typography, responsive layouts, colors, accessibility and appearance |
 | **HUD** | HUD presentation, active hotbar, weapon selection, overlays and notifications |
 | **Scoreboard** | Held and toggle roster, player details and staff desk presentation |
 | **Server** | Equipment authority, layout synchronization, item actions, jobs, payments and building policy |
 | **Settings** | Garage, vehicles, player preferences and control customization |
 | **Addons** | Q catalogue, C inspector, tool presentation, startup, loading and civic interfaces |
 | **Protection** | Ownership, equipment permission integration, duplication restrictions and reporting |
 | **QA** | Independent regressions, persistence, permissions, interface validation and acceptance evidence |
 | **MAIN** | Native compilation, rendered verification, private gameplay acceptance, installation and rollback |

### Work coordination

Keep one authoritative development plan and one pending-work index.

Use the existing earlier DarkRP UI master plan (not in this repository) as the canonical destination for this complete replacement specification.

- Preserve the original 33 journey identifiers.
- Extend the journey registry for every new feature.
- Preserve completed handoffs and source hashes.
- Preserve the six existing reservation holds.
- Never resend uncertain assignments.
- Maintain one writer per file.
- Keep builds serialized.
- Allow independent implementation across eligible owners.
- Keep a current outcome, next independent outcome and fallback available for each eligible specialist.
- Reuse evidence when the relevant source and dependencies match.
- Record real blockers without creating duplicate work.

### Task completion states

 | State | Meaning |
 |---|---|
 | Pending | Approved work awaiting assignment |
 | In progress | Verified specialist pickup |
 | Staged | Source or supporting evidence delivered |
 | Integrated | Merged into a compatible candidate |
 | Offline verified | Appropriate guarded checks passed |
 | Native verified | Engine compilation and stylesheet checks passed |
 | Visually verified | Rendered presentation and layout confirmed |
 | Gameplay verified | Actual player interaction confirmed |
 | Blocked | Specific unresolved dependency recorded |
 | Complete | All applicable acceptance requirements satisfied |

A specialist handoff does not automatically mark a feature complete.

---

# Part XVII — Master execution roadmap

## Phase 0 — Establish the correct baseline

- Reconcile the installed project against Integration 198.
- Preserve all newer Downtown files.
- Preserve valid existing UI changes.
- Confirm current scene and prefab composition.
- Record exact source hashes.
- Reconcile completed specialist handoffs.
- Preserve outstanding holds.
- Establish an isolated integration candidate.

**Exit requirement:** A known, reproducible baseline with no unrelated changes overwritten.

## Phase 1 — Complete presentation inventory

- Catalogue inherited Razor components.
- Catalogue DarkRP components.
- Catalogue programmatic panels.
- Catalogue HUD and world-space controls.
- Record every shortcut and menu entry.
- Record presentation dependencies.
- Identify duplicate rendering and input.
- Record unsupported integration points.

**Exit requirement:** Every discovered surface has a replacement owner and acceptance requirement.

## Phase 2 — Shared foundation

- Theme library.
- Component library.
- Main application shell.
- Navigation manager.
- Input ownership.
- Shared error and feedback behavior.
- DarkRP system scene.
- Framework adapters.

**Exit requirement:** Representative Home, roster, detail and inventory components demonstrate consistent behavior.

## Phase 3 — Primary menu replacement

- Integrate the actual Score route.
- Correct F4 and alternate entry.
- Establish Q and F4 navigation.
- Establish C inspection ownership.
- Retire duplicate input processing.
- Verify immediate exit and mouse-look restoration.

**Exit requirement:** Each primary shortcut opens one intended interface.

## Phase 4 — Inventory and equipment backend

- Item capability definitions.
- Backward-compatible inventory browsing.
- Individual equipment identities.
- Equipment slot definitions.
- Server-authoritative equipment changes.
- Armor integration.
- Approved effects.
- Persistent player loadout records.

**Exit requirement:** Existing ownership is preserved and valid equipment operations survive reconnect.

## Phase 5 — Inventory and equipment presentation

- Inventory grid.
- Search and filters.
- Item details.
- Equipment screen.
- Character preview.
- Item actions.
- Confirmation and cancellation.
- Empty and unavailable states.
- Responsive layout.

**Exit requirement:** Players can manage their owned items and equipment without losing selection or unintended transactions.

## Phase 6 — Three-hotbar implementation

- Three-by-ten layout model.
- Synchronized persistence.
- Active HUD hotbar.
- Inventory editor displaying all three bars.
- Drag, move, swap and clear.
- Number-key input.
- Alt combination handling.
- Wheel and previous weapon.
- Controller support.
- Death and reconnect reconciliation.

**Exit requirement:** All thirty shortcut positions work and saved layouts restore correctly.

## Phase 7 — Building and inspector replacement

- Custom Q catalogue.
- Tool availability.
- Tool settings.
- Presets.
- Contextual C inspector.
- Builder radial.
- Duplicator and Wiring removal with existing map links and saved data preserved.
- Ownership controls.
- Server-side restrictions.

**Exit requirement:** Every permitted construction journey remains accessible and excluded capabilities are authoritatively denied.

## Phase 8 — Complete HUD migration

- Character status.
- Money and salary.
- Health and armor.
- Ammo.
- Notifications.
- Interaction prompts.
- World-space interfaces.
- Damage and weapon displays.
- Vehicle and spectator interfaces.
- Tool feedback.

**Exit requirement:** Every gameplay overlay has a verified DarkRP presentation.

## Phase 9 — Roleplay module migration

- Jobs.
- Commerce.
- Inventory-related purchasing.
- Property.
- Garage.
- Government.
- Laws.
- Custody.
- Elections.
- Events.
- Communication.
- Needs.
- Activities.
- Appearance.

**Exit requirement:** Retained roleplay actions follow the shared navigation system.

## Phase 10 — Administration and onboarding

- Player reports.
- Staff desk.
- Staff communications.
- Authorized administrative tools.
- Settings.
- Startup.
- Loading.
- Onboarding.
- Help and recovery.

**Exit requirement:** Secondary and administrative interfaces meet the same standards as primary gameplay interfaces.

## Phase 11 — Legacy retirement

- Remove superseded DarkRP presentation paths.
- Remove inherited presentation attachments from DarkRP composition.
- Retire unused shortcuts and duplicate handlers.
- Verify remaining service dependencies.
- Perform a clean framework update rehearsal.
- Review any new or previously unidentified inherited interfaces.

**Exit requirement:** No reachable inherited gamemode interface remains.

## Phase 12 — Integrated verification and deployment

- Run focused regression checks.
- Run guarded Full against the final stable candidate.
- Verify native client and server compilation.
- Verify stylesheet parsing.
- Verify localization.
- Capture rendered evidence.
- Complete private gameplay verification.
- Verify player-data migration.
- Prepare backup and rollback.
- Perform controlled installation.
- Verify installed file hashes.
- Repeat critical acceptance journeys.

**Exit requirement:** The installed candidate matches the verified candidate and passes final acceptance.

Independent phases may progress concurrently where their dependencies permit.

---

# Part XVIII — Comprehensive validation

## 38. Mandatory test matrix

 | Test area | Required scenarios |
 |---|---|
 | Navigation | Open, switch, Back, Escape, close, reopen |
 | Input | Chat, typing, queued focus, conflicting shortcuts, controller |
 | Scoreboard | Hold, release, toggle, sorting, duplicate names, reconnect |
 | Inventory | Empty, full, filtered, stale, partial loading, protected items |
 | Equipment | Eligibility, incompatible slots, swap, removal, appearance and effects |
 | Armor | Damage, depletion, unequip, death, reconnect |
 | Hotbars | All thirty positions, Alt switching, zero, wheel, previous weapon |
 | Persistence | Save, reconnect, restart, different devices, stale writes |
 | Building | Allowed tools, prohibited tools, direct selection and presets |
 | Duplication | Mixed graphs, nested components, aliases, ownership, rollback |
 | Jobs | Applications, eligibility, final available position, demotion |
 | Economy | Purchase, retry, balance, receipts, invalid and expired quote |
 | Property | Locks, inspection, access, sharing and revocation |
 | Vehicles | Storage, parking, guest access, expiry, return |
 | Community | Voting, notices, registration, cancellation and private delivery |
 | Moderation | Submission, replacement, staff scope, late response and resolution |
 | Appearance | Preview, save, cancellation, refusal, restoration |
 | HUD | Visibility, simultaneous prompts, resizing and replacement |
 | Startup | Compiled menu, package inclusion, connection, cancellation and recovery |
 | Framework | Unmodified upstream compatibility and presentation replacement |

## 39. Required player journeys

### New player

Join the server, understand the interface, open F4, choose a job, inspect Inventory, obtain an approved item, assign it to a hotbar and use it correctly.

### Returning player

Reconnect, restore character information, restore saved hotbar layouts, validate eligible equipment and resume normal gameplay.

### Builder

Open Q, search for an approved prop, place it, select No Collide, inspect the prop through C, verify that Dupes and Wiring are absent and clean up authorized objects.

### Inventory manager

Open Inventory, filter items, select a stack, inspect its details, assign a shortcut, move it to another hotbar, clear the previous position and confirm the owned quantity is unchanged.

### Equipment user

Equip a weapon and armor, receive damage, change equipment, reconnect and verify that no weapon was duplicated and no armor was restored incorrectly.

### Multi-hotbar user

Configure three distinct layouts, switch between all three using Alt combinations, use slot zero, cycle through available shortcuts, open chat and verify that typing does not activate equipment.

### Property owner

Inspect a property, manage authorized access, lock and unlock a door, revoke another player's access and confirm the current permissions take effect.

### Staff member

Receive a report, open the correct case, respond, navigate history, return to the selected case and verify that revoked permissions remove access.

### Framework update

Apply a compatible clean Sandbox framework update to an isolated candidate and verify that DarkRP's interface, gameplay adapters, input ownership and server protection still function.

---

## 40. Evidence standards

Keep the following evidence distinct.

1. Source inspection.
2. Implementation review.
3. Automated offline testing.
4. Native compilation.
5. Rendered screenshots and panel measurements.
6. Physical player inputs.
7. Dedicated-server behavior.
8. Multiplayer behavior.
9. Reconnect and restart behavior.
10. Installed-candidate verification.

Every failed check should identify the affected version, exact behavior, reproduction steps, evidence path, responsible owner and required correction.

Never mark an interface complete from a successfully compiled preview alone.

---

# Part XIX — Final release checklist

## Framework independence

- [ ] All inherited gamemode visual interfaces identified.
- [ ] All reachable inherited interfaces replaced.
- [ ] DarkRP-owned system scene active.
- [ ] No duplicate presentation components.
- [ ] No new Sandbox framework modifications.
- [ ] Existing inherited DarkRP dependencies reviewed and separated.
- [ ] Clean framework update rehearsal passed.

## Interface quality

- [ ] Unified visual design across all menus.
- [ ] Shared components and navigation.
- [ ] Consistent Back, Close and Escape behavior.
- [ ] All nested screens and dialogs covered.
- [ ] Readable default and custom palettes.
- [ ] Responsive layouts verified.
- [ ] Keyboard, mouse and controller support verified.
- [ ] No clipped controls or inaccessible actions.
- [ ] No unnecessary player-facing technical instructions.

## Inventory and equipment

- [ ] Clean slotted inventory.
- [ ] Authoritative inventory browsing.
- [ ] Separate equipment screen.
- [ ] Primary, secondary, melee and armor equipment.
- [ ] Optional job and special gear foundation.
- [ ] Server-controlled equipment effects.
- [ ] Existing character outfits preserved.
- [ ] No duplicate item or equipment creation.
- [ ] Armor depletion preserved.
- [ ] Existing player-data migration verified.

## Hotbars

- [ ] Three independent hotbars.
- [ ] Ten positions per hotbar.
- [ ] All thirty positions editable through Inventory.
- [ ] Active hotbar displayed during gameplay.
- [ ] Slot zero works.
- [ ] Alt+1, Alt+2 and Alt+3 work.
- [ ] Walking and construction snapping remain functional.
- [ ] Drag-and-drop works.
- [ ] Keyboard and controller rearrangement works.
- [ ] Cross-bar swapping works.
- [ ] Weapon, tool and usable-item support works.
- [ ] Clearing a shortcut preserves the item.
- [ ] Saved layouts survive reconnect and restart.
- [ ] Cross-device synchronization works.

## Building and gameplay

- [ ] Custom Q workspace complete.
- [ ] Custom C inspector complete.
- [ ] Custom tool selection and configuration complete.
- [ ] All permitted tools verified.
- [ ] Prohibited tools blocked by the server.
- [ ] Direct selection and preset restoration verified.
- [ ] Duplicator restrictions verified.
- [ ] Prop protection and ownership preserved.
- [ ] Current Downtown changes preserved.

## Remaining interface coverage

- [ ] Actual Tab scoreboard replaced.
- [ ] F4 dashboard complete.
- [ ] HUD fully migrated.
- [ ] Jobs and employment complete.
- [ ] Shop and payments complete.
- [ ] Property and vehicles complete.
- [ ] City and voting complete.
- [ ] Communication and notifications complete.
- [ ] Appearance complete.
- [ ] Reporting and moderation complete.
- [ ] Administration complete.
- [ ] Startup and loading complete.
- [ ] Help and onboarding complete.
- [ ] World-space and gameplay overlays complete.

## Final acceptance

- [ ] Original 33 journey records reconciled.
- [ ] All additional migration journeys tracked.
- [ ] All blocking dependencies resolved.
- [ ] Guarded Full passed on the current release candidate.
- [ ] Native client and server compilation passed with zero errors and warnings.
- [ ] Stylesheets validated.
- [ ] Existing language support preserved.
- [ ] Private gameplay tests passed.
- [ ] Multiplayer and persistence tests passed.
- [ ] Performance measurements reviewed.
- [ ] Backup and rollback verified.
- [ ] Installation verified against the approved candidate.

---

# Final development directive

**DarkRP Next will have one complete custom interface ecosystem.**

The player experience will include a unified Q and F4 foundation, a genuine replacement scoreboard, a clean slotted inventory, expandable server-authoritative equipment, three customizable synchronized hotbars, an original HUD, consistent gameplay menus and protected building functionality.

The design must remain simple enough for a first-time player and powerful enough for experienced roleplayers, builders, administrators and future addon developers.

The migration is complete only when the entire player experience works through verified DarkRP interfaces, retained gameplay remains functional, server authority is preserved and Sandbox framework updates can be accommodated without rebuilding the interface from scratch.

## Implementation and acceptance register

The [pending work index](../work/DrnIndependent.json) coordinates delivery. The [integration manifest](../../sh/work/DRN-Integration-199/baseline.json) records the six newer Downtown inputs and the staged overlays. The [presentation inventory](../../sh/work/DRN-Integration-199/surfaces.json) tracks candidate surfaces independently of acceptance. Original journey evidence stays scoped to its recorded version. All new acceptance checks remain open until matched evidence exists.

### December 17 integration checkpoint

| Coverage | Verified results | Still required |
| --- | --- | --- |
| [212 source hashes](../../sh/work/DRN-Integration-212/candidate.sha256.json) and [presentation inventory](../../sh/work/DRN-Integration-212/surfaces.json) | The staged scene preserves the inspected services and removes the stock Score mount. The Downtown comparison matched. The inventory identified 70 inherited Razor files, 59 Roleplay Razor files, 133 code candidates and 204 asset candidates. | Verify reachability and exclusivity in each state before retiring any remaining stock presenter. |
| [Guarded Full](../../sh/work/DRN-Integration-212/full212A/check.log) and [external checks](../../sh/work/DRN-Integration-212/full212A/results/acceptance-gaps.json) | 212 passed offline. Client passed 12,082 checks. Both offline builds retained nine inherited warnings. | 31 live checks and one artifact check remain on the guarded run's external list. Journey and design acceptance are tracked separately. |
| [Native client](../work/drn-212-native/StagedClient-c.json), [native server](../work/drn-212-native/StagedCompile-c.json) and [stylesheet results](../work/drn-212-native/StyleProbe-c.json) | MAIN reported the exact 212 input. Both whitelisted targets returned zero errors and warnings. The style probe recorded 150 results. | Repeat against any changed release input. |
| [644 × 462](drn-ev42-212-drawer-embedded-water-after.png), [720 × 540](drn-ev42-212-drawer-short-other-after.png) and [1280 × 720](drn-ev42-212-drawer-wide-long-label.png) | The 212 label correction shows Sidearm, Weld and Material. All three screenshots and their panel dumps match the [recorded hashes](../work/drn-212-native/accepted-layout-samples.json). | UI-3089 covers two equally named water stacks that remain indistinguishable until opened. Confirm real F4 interaction, gamepad, drag, stale selection, cancellation and persistence. |
| [213 merged sources](../../sh/work/DRN-Integration-213/merge.json) and [focused Client](../../sh/work/DRN-Integration-213/client213B/check.log) | The staged revision includes the corrected hotbar captions, shortcut guide, expanded Undo title and workspace components. All 12,082 focused checks passed. The independent [item action fixture](../../sh/work/DRN-Integration-213/qa-QA-3169/qa3169A/check.log) covers the earlier drawer handlers. | Repeat Full and native checks on the final revision. Prove Q and C ownership, safe server admission, real equipment and armor, and all remaining routes before deployment. |
| [214 source review](../../sh/work/DRN-Integration-214/verified-merge.json) and [215 inventory](../../sh/work/DRN-Integration-215/surfaces.json) | F4 now hosts City shortcuts and the Building guide. Staff Access includes a read-only directory. Driver status requires a confirmed driver seat. All 33 original journey records and the Downtown comparison matched. | Confirm actual access, focus and permission turnover. The Q and C presentation hosts remain unresolved. |
| [Reproducer](../../sh/work/DRN-Integration-214/qa-QA-3170/qa3170B/check.log), [corrected return](../../sh/work/DRN-Integration-214/qa-QA-3170/qa3170C/check.log) and [driver tests](../../sh/work/DRN-Integration-214/qa-QA-3171/qa3171A/check.log) | Two interrupted returns failed before the fix. All 24 direct guide checks passed after the guard. All 45 driver tests passed with supplied geometry. | Exercise the new workspace separately. A same-chair change between samples needs a trustworthy seat generation. |
| [214 equal titles](drn-ev42-214-items-keep-pair.png), [selected detail](drn-ev42-214-items-embedded-pair-detail.png) and [wide inventory](drn-ev42-214-items-wide-long.png) | MAIN reported nine inert layout checks with distinct City and Other captions and all 33 bar controls retained. | UI-3091 addresses the low-contrast search hint and digit spacing. Recheck actual selection, drag, controller and approval. |
| [214 failure](../../sh/work/DRN-Integration-214/full214A/check.log), [215 changes](../../sh/work/DRN-Integration-215/merge.json), [source pins](../../sh/work/DRN-Integration-215/candidate.sha256.json) and [Full result](../../sh/work/DRN-Integration-215/full215A/check.log) | The client Undo type conflicted with the reserved server Delivery name. Revision 215 uses HistoryReply. Guarded Full passed with unchanged source contracts and 12,082 client checks. Both offline builds retained nine inherited warnings. | [31 live checks and one artifact check](../../sh/work/DRN-Integration-215/full215A/results/acceptance-gaps.json) remain. Verify native compilation, rendering, physical input, server authority, persistence and deployment separately. |
| [Native client 215](../work/drn-215-native/StagedClient-c.json), [server](../work/drn-215-native/StagedCompile-c.json) and [styles](../work/drn-215-native/StyleProbe-c.json) | All 1,180 Code input hashes matched the staged candidate. Both targets passed with API checks enabled, zero errors and zero warnings. The stylesheet probe recorded 151 results. | Check actual rendering, control behavior and layout across all target sizes. Repeat on changed sources. |
| [Workspace](../../sh/work/DRN-Integration-215/qa-QA-3172/qa3172A/check.log) and [bar display](../../sh/work/DRN-Integration-216/qa-QA-3173/qa3173A/check.log) | 34 retained navigation checks passed against frozen 215. All 32 display checks passed on the pinned in-memory reader and settings overlays. | Verify hardware input, newer drawer Escape ordering, legend visibility and cross-device saved layouts independently. |
| [216 merge](../../sh/work/DRN-Integration-216/verified-merge.json), [217 Razor correction](../../sh/work/DRN-Integration-217/merge.json), [exact inputs](../../sh/work/DRN-Integration-217/candidate.sha256.json) and [guarded Full](../../sh/work/DRN-Integration-217/full217B/check.log) | 217B passed offline with 12,082 Client checks, 2,712 English and French phrase checks and nine inherited warnings on each target. The corrected navigation uses single expressions for component colors. | [31 live and one artifact check](../../sh/work/DRN-Integration-217/full217B/results/acceptance-gaps.json) remain. MAIN owns native and rendered checks. Preserve stock owners until exclusive delivery is proven. The 217 specialist folders are separate from this candidate. |
| [217B client](../work/drn-217b-native/StagedClient-c.json), [server](../work/drn-217b-native/StagedCompile-c.json) and [styles](../work/drn-217b-native/StyleProbe-c.json) | Both API-checked native targets passed with zero warnings and errors. MAIN observed drawer movement in the inert preview. | Confirm physical Escape ordering and focus. These results apply to 217B only. |
| [Drawer regression](../../sh/work/DRN-Integration-217/qa-QA-3174B/qa3174A/check.log), [setup trace](../../sh/work/DRN-Integration-217/qa-QA-3174B/qa3174TraceB/check.log) and [corrected run](../../sh/work/DRN-Integration-217/qa-QA-3174B/qa3174C/check.log) | CORE-3167 fixed eight failed Back checks. The isolated fixture now checks for extra launches between each deliberate Home setup, which itself calls Toggle. The original check treated expected setup toggles as extra launches. All 42 drawer and 34 workspace checks passed. | Validate the exact player route including uninterrupted keyboard return and controller focus with an expanded drawer. |
| [218 changes](../../sh/work/DRN-Integration-218/verified-merge.json), [legend checks](../../sh/work/DRN-Integration-218/qa-QA-3175/qa3175A/check.log) and [pickup spacing](../../sh/work/DRN-Integration-218/lanes/check.log) | Equipment opens the shared kit through Personal or the controller cycle. Locally stored display settings are separate from account-synced slot assignments. All 40 simulated legend checks and 1,920 interval comparisons passed. | Confirm storage readback and cross-device layout restoration separately. Damage, camera, alerts and eliminations have no approved exclusive delivery in the current scene. |
| [218 Full](../../sh/work/DRN-Integration-218/full218A/check.log) and [219 Full](../../sh/work/DRN-Integration-219/full219A/check.log) | The 218 client checks expected the old Home markup. The [219 correction](../../sh/work/DRN-Integration-219/merge.json) checks the actual hotbar binding, bounded profile text and nested focus style. All 12,082 client checks passed in 219. | Review actual Home focus and nested scrolling in the game. |
| [218 native client](../work/drn-218-native/StagedClient-c.json), [server](../work/drn-218-native/StagedCompile-c.json) and [styles](../work/drn-218-native/StyleProbe-c.json) | All 1,200 Code hashes match 219. Both API-checked targets passed with zero errors and warnings. The parser returned 151 results. | Repeat for the changed 220 code. |
| [220 inputs](../../sh/work/DRN-Integration-220/candidate.sha256.json), [handoffs](../../sh/work/DRN-Integration-220/verified-merge.json) and [presentation inventory](../../sh/work/DRN-Integration-220/surfaces.json) | Home and the Build workspace share shortcut guidance. The guide keeps the menu path while checking the current device, slot zero and individual bar combinations. The private reader respects reserved P and F6 independently. The guide remains available without a construction catalogue. | The server has no approved catalogue provider connected. Tool and material review also require exclusive input ownership. Review actual keyboard and controller focus, and test transitions during an active estimate. |
| [220 Full](../../sh/work/DRN-Integration-220/full220A/check.log) and [remaining acceptance](../../sh/work/DRN-Integration-220/full220A/results/acceptance-gaps.json) | Both offline targets built with nine inherited warnings each. 12,101 client checks and 2,712 English and French phrases passed. The tests include the keyless Read replies and Back controls and remapping while messages are present. | The external list still requires 31 live checks and one packaged artifact. The original 33 journeys remain at 11 verified and 22 blocked. No release or installation. |
| [220 native client](../work/drn-220b-native/StagedClient-c.json), [server](../work/drn-220b-native/StagedCompile-c.json) and [style probe](../work/drn-220b-native/StyleProbe-c.json) | MAIN verified both API-checked targets with zero errors and warnings. The style probe returned 151 results. | Repeat on changed layouts. This does not verify input or server behavior. |
| [221 inputs](../../sh/work/DRN-Integration-221/candidate.sha256.json), [merged files](../../sh/work/DRN-Integration-221/verified-merge.json) and [focused client](../../sh/work/DRN-Integration-221/client221B/check.log) | Added the reset review, HUD shortcut labels, roster search label, contextual ballot guidance, revised ballot layout and keyless English inventory and garage guidance. The first [focused run](../../sh/work/DRN-Integration-221/client221A/check.log) expected an obsolete count label. The updated checks verify the displayed action and preserve the alternate-language fallback. 12,106 checks passed. | Recheck the selected last ballot answer, reset confirmation, controller focus and remapping on the combined revision. |
| [Reset tests](../../sh/work/DRN-Integration-221/qa-QA-3178/qa3178A/check.log) | All 60 isolated reset checks passed. The test uses the actual layout and review logic with simulated dispatch and focus. | Check physical Cancel, one-shot confirmation, stock preservation and reconnection with a server. |
| [Build approval baseline](../../sh/work/DRN-Integration-220/qa-QA-3177/qa3177A/check.log), [draft loss](../../sh/work/DRN-Integration-220/qa-QA-3177/estimate221A/check.log), [turnover trace](../../sh/work/DRN-Integration-220/qa-QA-3177/estimate221Trace/check.log) and [corrected result](../../sh/work/DRN-Integration-220/qa-QA-3177/estimate221C/check.log) | Coordinator reproduced draft loss by setting the first count to three and publishing a first approved catalogue. The workspace now waits for the estimate to return before adding the catalogue. A retired guide cannot close the replacement page. The linked fixture passed 31 construction, 34 workspace and 42 drawer checks with the two changed 221 handlers. | Confirm withdrawal and higher-version replacement during a later edit. The test uses a simulated approval source. Production catalogue admission remains open. |
| [221 Full](../../sh/work/DRN-Integration-221/full221A/check.log) and [open external checks](../../sh/work/DRN-Integration-221/full221A/results/acceptance-gaps.json) | The guarded process exited successfully. 12,106 client checks and 2,712 English and French phrase checks passed. Each offline target built with zero errors and nine inherited warnings. | MAIN owns native and rendered verification of 221. The 31 live checks and one packaged artifact remain open. |
| [221 native client](../work/drn-221-native/StagedClient-c.json), [server](../work/drn-221-native/StagedCompile-c.json) and [styles](../work/drn-221-native/StyleProbe-c.json) | Both API checks passed with zero errors and warnings. The style probe returned 151 results. | MAIN found missing combat values under two roster headers in the [wide preview](drn-ev42-221-search-long-cold.png). Check the new rows on 223. |
| [222 inputs](../../sh/work/DRN-Integration-222/candidate.sha256.json), [Full](../../sh/work/DRN-Integration-222/full222A/check.log) and [open cases](../../sh/work/DRN-Integration-222/full222A/results/acceptance-gaps.json) | Guarded Full exited successfully. Both builds reported nine inherited warnings and zero errors. The run passed 12,107 client checks and 2,712 English and French phrases. The Jobs checks now verify the new application labels and 96 pixel scroll area. | QA still needs actual keyboard and controller focus, permission turnover, 31 live checks and one package check. |
| [222 native client](../work/drn-222-native/StagedClient-c.json), [server](../work/drn-222-native/StagedCompile-c.json) and [styles](../work/drn-222-native/StyleProbe-c.json) | MAIN built both API-checked targets with zero errors and warnings and recorded 151 style results. At 429 × 308 the reply caption exceeded its button. [Before](drn-ev42-222-replies-a-dense.png) and [after](drn-ev42-222-replies-b-dense.png) show the padding correction. | MAIN passed [14 isolated layout checks](../work/drn-222-replies/verification.md). The 223 stylesheet includes that change. Real reply delivery and input remain open. |
| [Estimate failure](../../sh/work/DRN-Integration-222/qa-QA-3179/qa3179A/check.log) and [recheck](../../sh/work/DRN-Integration-222/qa-QA-3179/qa3179B/check.log) | Set count three and withdraw or replace an approved catalogue before returning to Costs. Both update orders lost the editor and 16 assertions failed. The coordinator kept revocation immediate and deferred rebuilding navigation until topic restoration. All 72 draft checks passed. | QA used linked handlers and simulated approvals. MAIN needs actual focus, catalogue admission and authority evidence. |
| [Startup recovery](../../sh/work/DRN-Integration-222/qa-Startup222/startup222A/check.log) and [damage display](../../sh/work/DRN-Integration-222/qa-HUD-3088-01/check.log) | The startup menu previously retired when Browse lost its game identifier. All 18 simulated host and view cases now pass. The damage mount passed 21 ownership checks. | MAIN needs packaged startup and platform return evidence. Keep damage delivery inactive until there is one presenter and a trusted way to identify the life affected by each hit. |
| [223 joining failure](../../sh/work/DRN-Integration-223/qa-current/joining223A/check.log), [unchanged checks](../../sh/work/DRN-Integration-223/qa-current/joining223B/result.txt) and [loader handoff](../../sh/work/DRN-Integration-223/qa-current/joining223C/check.log) | During an uninterrupted simulated connection, replacing the root or briefly clearing it left the pre-loader panel missing. Both recover under the same active attempt. Two additional root-loss cases preserve engine media and prevent a second panel after the loader appears. | Coordinator used isolated panel and connection doubles. MAIN needs real cancellation, loading and packaged scene evidence. |
| [Garage](../../sh/work/DRN-Integration-223/qa-current/qa3180A/check.log) and [Payments](../../sh/work/DRN-Integration-223/qa-current/payment223-first/check.log) | Each suite passed 28 additional checks against the frozen 222 client. A matched unavailable pass retires its confirmation. Both reply keys may be reserved while an edited payment draft retains its own identity. | Verify actual response ordering, server outcomes, scroll and return focus separately. |
| [223 inputs](../../sh/work/DRN-Integration-223/candidate.sha256.json), [guarded Full](../../sh/work/DRN-Integration-223/full223A/check.log) and [remaining acceptance](../../sh/work/DRN-Integration-223/full223A/results/acceptance-gaps.json) | The guarded process exited successfully with 12,107 client checks and 2,712 English and French phrases. Both offline targets reported zero errors and nine inherited warnings. This candidate includes the corrected replies padding, roster combat columns, joining recovery and payment layout. | MAIN owns native verification and roster measurements for these inputs. The original journeys remain at 11 verified and 22 blocked. The external checklist separately lists 31 live cases and one artifact. |
| [223 native client](../work/drn-223-native/StagedClient-c.json), [server](../work/drn-223-native/StagedCompile-c.json) and [style probe](../work/drn-223-native/StyleProbe-c.json) | All 1,202 mirrored Code files matched the 223 candidate by SHA-256. Both native builds passed with the API whitelist enabled and zero errors or warnings. The style probe returned 151 results. | The roster still requires retained rendering, physical focus, sorting and multiplayer voice verification. Equipment and narrow layout work in 224 has separate inputs. |
| [Roster alignment checks](../work/drn-223-score/alignment.mjs), [compact roster](drn-ev42-223-score-cold644.png) and [wide roster](drn-ev42-223-score-cold1280.png) | MAIN measured 195 kills, deaths and ping cells in 18 isolated captures. Five missing values and eleven zero values were distinguished. The measured cell centers were within one pixel of their headings. | Three diagnostics taken after teardown were excluded. A retained synthetic dataset replacement showed an offset of 787 pixels. Filtering and clearing the same roster returned to the top. Reproduce with physical input before changing scroll behavior. |
| [224 Equipment baseline](../../sh/work/DRN-Integration-224/qa-3181-Frozen/qa3181Frozen/check.log), [updated Kit](../../sh/work/DRN-Integration-224/qa-3181-UI3099/qa3181UI3099/check.log) and [cases](../../sh/work/QA-3181/ui/ServerTests/Equipment224/Cases224.cs) | Hold the layout revision fixed, change armor from 50 to 1 to 0, then replace a weapon with another using the same shortcut key. Eleven checks failed on the previous Kit. UI-3099 now tracks equipment changes separately and checks the original weapon when assigning. All 32 new and 30 previous Equipment checks passed with simulated inventory and input. | MAIN must verify actual redraw, focus and drop ordering on the retained panel. The fixture does not test damage, server effects or cross-device persistence. |
| [Narrow bar fixture](../../sh/work/HUD-3090/ui/ServerTests/DrnHUD3090/Program.cs), [result](../../sh/work/DRN-Integration-224/qa-current/qa-HUD-3090-01/result.txt) and [builder review model](../../sh/work/DRN-Integration-224/qa-current/builder224A/check.log) | The layout calculation and retained style checks passed at supported sizes including 429 × 308 and 520 × 420. The separate builder access replay passed its source and model checks using a disposable .NET 11 project because the local SDK lacks the .NET 8 reference pack. | Management below 565 logical pixels remains disabled pending hit testing. Builder review still needs the actual panel callbacks, permission denial, scene turnover and native focus checks. |
| [224 inputs](../../sh/work/DRN-Integration-224/candidate.sha256.json), [guarded Full](../../sh/work/DRN-Integration-224/full224A/check.log) and [open cases](../../sh/work/DRN-Integration-224/full224A/results/acceptance-gaps.json) | Guarded Full exited successfully with 12,107 client checks and 2,712 English and French phrases. Each offline target reported zero errors and nine inherited warnings. | MAIN owns native and rendered verification of changed equipment, narrow rail and compact startup. The external checklist has 31 live cases and one artifact. |
| [224 native server](../work/drn-224-native/StagedCompile-c.json), [native client](../work/drn-224-native/StagedClient-c.json) and [styles](../work/drn-224-native/StyleProbe-c.json) | All 1,202 files under Code matched the 224 manifest. Both targets passed with API checks enabled, zero errors and zero warnings. There were 151 style results. | At 429×308 MAIN observed Getting started opening with a scroll offset of 72 out of 91, clipping the first and last lines. Check the corrected entry and scrolling under the same conditions. |
| [Startup guide correction](drn-ev42-224-start-b-guide.png) and [saved panel checks](../work/drn-224-start/check.mjs) | All 12 corrected cases passed the saved geometry checks. Every guide state showed all three lines at zero scroll, including the 429×308 parent. Integration 226 includes the corrected component and sheet. | The preview used a synthetic parent. Keyboard return, real entry and packaging remain open. |
| [225 inputs](../../sh/work/DRN-Integration-225/candidate.sha256.json), [guarded Full](../../sh/work/DRN-Integration-225/full225A/check.log) and [open cases](../../sh/work/DRN-Integration-225/full225A/results/acceptance-gaps.json) | 12,107 client checks and 2,712 English and French phrases passed. Offline server and client reported zero errors and nine inherited warnings each. | Native tests are separate. There are 31 live checks and one client artifact still outstanding. |
| [225 registered hotbar actions](../../sh/work/DRN-Integration-225/qa-current/qa-HUD-3091-01/check.log), [roster](../../sh/work/DRN-Integration-225/qa-current/qa-SCORE-3101-01/check.log) and [builder handlers](../../sh/work/DRN-Integration-225/qa-current/qa-PROP-3120-01/check.log) | All three isolated runs exited successfully. The roster delivered no stale actions after reorder, with one delivery per current control. The builder fixture used a disposable .NET 11 target because the local kit lacks .NET 8. | Native scheduling, real focus and permission changes require separate checks. |
| [Stock225](../../sh/work/DRN-Integration-225/qa-current/qa3182A/check.log) | Three of 22 cases failed. An incomplete row with a reported total of one produced empty or no-match text, and an unavailable read appeared empty beside a reload warning. | Replay the same cases and recovery controls against the 226 reader and Items panel. |
| [225 native client](../work/drn-225-native/StagedClient-c.json), [native server](../work/drn-225-native/StagedCompile-c.json) and [styles](../work/drn-225-native/StyleProbe-c.json) | All 1,202 native mirror Code files matched the 225 manifest. Both API-checked builds completed with zero errors and warnings, with 151 style results. | Real player actions and retained focus remain unverified. |
| [Stock226 frozen](../../sh/work/DRN-Integration-226/qa-Frozen/qa3183FrozenB/check.log) and [candidate](../../sh/work/DRN-Integration-226/qa-Candidate/qa3183CandidateB/check.log) | The prior Kit failed 3 of 22 existing cases and 12 of 20 additional cases. All 42 passed with the new private reader and Items component. Both generated fixtures needed the same duplicate loop brace removed. The control expectations distinguish confirmed empty from unavailable in the new wording. | An empty read without item shortcuts still needs an explicit signal from the private UI response. A separate 227 test covers this case. |
| [Shortcut hints](../../sh/work/DRN-Integration-226/qa-Frozen/qa-CFG-3148-01/check.log) and [cleanup review](../../sh/work/DRN-Integration-226/qa-Frozen/qa-PROP-3121-01/check.log) | The compact slot, H and device scenarios passed, as did the shared footer and cleanup cancellation checks. The latter ran against the real handlers in a disposable .NET 11 fixture. | Keyboard, controller and display checks remain separate. A target change with the same count requires a new revision from the parent. |
| [Jobs at 429](../work/drn-225-jobs/d-Pending-429x462-a.json), [644](../work/drn-225-jobs/d-Pending-644x462-a.json) and [back at 429](../work/drn-225-jobs/d-Pending-429x462back-a.json) | The retained preview moved from the top to 1,720 pixels and then to 2,213 pixels after the width sequence without a scroll request. | CORE-3177 compares the current picker and preview. Preserve intentional scrolling and field focus. |
| [Roster filter recovery](../../sh/work/DRN-Integration-226/qa-Frozen/qa-SCORE-3102-01/check.log) | The simulated return to a selected row after manual scrolling and a subsequent resize failed the explicit reveal check. | SCORE-3104 owns comparison of the row reference, scroll counters and focus. A product defect has yet to be established. |
| [226 inputs](../../sh/work/DRN-Integration-226/candidate.sha256.json), [guarded Full](../../sh/work/DRN-Integration-226/full226A/check.log) and [pending acceptance](../../sh/work/DRN-Integration-226/full226A/results/acceptance-gaps.json) | The candidate containing the compact startup correction and guarded Items page passed the offline run. All 12,107 Client checks and 2,712 English and French phrases passed. Both offline builds reported zero errors and nine inherited warnings. | The 226 native slot is with MAIN. The narrow rail and Equipment samples reuse matching product markup. Gameplay, physical input and packaging remain open. |
| [226 client](../work/drn-226-native/StagedClient-c.json), [server](../work/drn-226-native/StagedCompile-c.json) and [style probe](../work/drn-226-native/StyleProbe-c.json) | All 1,202 Code paths matched the candidate. Both native targets passed with API checks enabled, zero errors and warnings, and 151 style results. MAIN reported 23 stable rail states and eight pixel checks. | The [compact Equipment preview](drn-ev42-226-a-gear-conflict.png) showed repeating icons and controls outside the initial viewport. MAIN removed repeat in the [revised sample](drn-ev42-226-b-gear-conflict.png). Verify real focus and scroll separately. |
| [InventoryRead227 previous](../../sh/work/DRN-Integration-227/qa-Frozen/qa3184FrozenB/check.log) and [candidate](../../sh/work/DRN-Integration-227/qa-Candidate/qa3184CandidateB/check.log) | Four failures became zero in 26 checks. The private response distinguishes a valid zero without shortcuts from disabled and missing inventory. Both disposable tests checked actual count seven and the unavailable badge for a non-usable stack, and removed a duplicate loop brace. | Check client and host version compatibility. A legacy client may request a reload when it sees the new empty signal. |
| [227 tool hints](../../sh/work/DRN-Integration-227/qa-Candidate/qa-HUD-3093-01/check.log), [settings reads](../../sh/work/DRN-Integration-227/qa-Frozen/qa-CFG-3149-01/check.log) and [startup](../../sh/work/DRN-Integration-227/qa-Frozen/qa-SDK-3148-01/check.log) | Each managed run passed, including toolgun withdrawal, reconnect and short guide class changes. | No device writes. A real failed cookie read returning a fallback may be indistinguishable from a missing key. |
| [Roster recovery rerun](../../sh/work/DRN-Integration-228/qa-Frozen/qa-SCORE-3104-01/check.log) | The prior test counted activation as part of Back. Separate counters verified activation, resize, Back, manual browsing, departure and queued chat. No product correction was needed. | The simulated test cannot establish native keyboard behavior. |
| [227 inputs](../../sh/work/DRN-Integration-227/candidate.sha256.json), [guarded Full](../../sh/work/DRN-Integration-227/full227A/check.log) and [remaining acceptance](../../sh/work/DRN-Integration-227/full227A/results/acceptance-gaps.json) | All 12,107 Client checks passed and 2,712 English and French phrases were verified. The offline client and server each built with zero errors and nine inherited warnings. | Native, gameplay and packaging checks remain separate. |
| [227 native client](../work/drn-227-native/StagedClient-c.json), [server](../work/drn-227-native/StagedCompile-c.json) and [styles](../work/drn-227-native/StyleProbe-c.json) | All 1,202 code files matched the candidate. Both native builds passed with API checks enabled, zero errors and zero warnings. The style probe returned 151 entries. | Verify the actual HUD hints, First steps and Jobs resize with player input. |
| [227 compact guide](drn-ev42-227-c-429x308.png) and [style probe](../work/drn-227-native/StyleProbe-c.json) | The guide shows the last page with a visible Finish button. The compact marker dots sit left of center. SpawnMenuHost imports Theme before PipOverlay, supplying the icon font. The host produced 40 results. | THEME-3092 owns the marker adjustment. PipOverlay, Apply and Dark are included sheets with no standalone result claimed. |
| [Move preview](../../sh/work/DRN-Integration-228/qa-Frozen/qa3185A/check.log), [settings retry](../../sh/work/DRN-Integration-228/qa-Frozen/qa-CFG-3150-01/check.log) and [sharing](../../sh/work/DRN-Integration-228/qa-Frozen/qa-PROP-3123-01/check.log) | All three isolated suites passed. The 27 move cases made 28 setup reads and zero preview sends. Settings covered four legend pairs and rejection recovery. Sharing passed eight checks with its disposable host variable renamed and target set to the installed .NET 11. | Verify physical input, recipient scope and focus separately. |
| [Jobs resize before](../work/drn-225-jobs/d-Pending-429x462back-a.json), [after](../work/drn-225-jobs/k-Pending-429x462back-a.json) and [231 product change](../../sh/work/DRN-Integration-231/darkrp_next/Code/Roleplay/Modules/Jobs/Client/JobPicker.razor.cs) | In the passive preview, the five paired vertical offsets for the same dispatch query changed from 0, 1720, 1478, 1028 and 2213 to zero at every size. The staged fix waits two more frames after a resize and abandons correction if the player scrolls without a change in content height. | CORE-3180 covers delayed settling. Native interaction and focused product behavior remain open. |
| [228 manifest](../../sh/work/DRN-Integration-228/candidate.sha256.json), [Full result](../../sh/work/DRN-Integration-228/full228A/check.log) and [acceptance gaps](../../sh/work/DRN-Integration-228/full228A/results/acceptance-gaps.json) | Guarded Full exited successfully. The client passed 12,107 checks and the locale check verified 2,712 phrases. Each offline build had nine inherited warnings and zero errors. All 24 dispatch checks passed. | The acceptance file keeps 31 live checks and one artifact check pending. Jobs changes from 231 are outside this run. |
| [228 native client](../work/drn-228-native/StagedClient-c.json), [server](../work/drn-228-native/StagedCompile-c.json) and [style probe](../work/drn-228-native/StyleProbe-c.json) | Both native targets passed with API checks, zero errors and zero warnings. All 1,202 code paths matched the candidate. The style probe listed 151 inputs including partials. | No physical controller, gameplay or standalone partial acceptance is implied. |
| [229 reload](../../sh/work/DRN-Integration-229/qa-Frozen/qa3186A/check.log), [Jobs](../../sh/work/DRN-Integration-229/qa-Frozen/qa-CORE-3178-01/check.log), [sharing](../../sh/work/DRN-Integration-229/qa-Frozen/qa-PROP-3124-01/check.log) and [HUD](../../sh/work/DRN-Integration-229/qa-Candidate/qa-HUD-3095-01/check.log) | All passed. Reload verified 22 cases with 68 simulated reads and two explicit recovery attempts. Jobs passed 63 checks on the earlier resize code. The sharing host passed eight cases on a disposable .NET 11 target. | Test the later Jobs timing separately. The HUD producer used a recording stand-in for the panel. |
| [229 onboarding failure](../../sh/work/DRN-Integration-229/qa-Frozen/qa-SDK-3150-01/check.log), [isolated replay](../../sh/work/DRN-Integration-230/qa-Home/qa-SDK-3150-after/check.log) and [Home before](../../sh/work/DRN-Integration-230/qa-Frozen/qa-CORE-3179-before/check.log) and [after](../../sh/work/DRN-Integration-230/qa-Home/qa-CORE-3179-after/check.log) | The HUD advertised F4 on controller and the Spawn Menu when no origin existed. Both suites passed on the isolated HUD-3096 and CORE-3179 overlay over frozen 230. | Verify positive glyph availability, physical device transitions and pointer release separately. The 229 baseline retains the defect. |
| [Compact inventory](drn-ev42-228-a-items-Full.png) and [positions](../work/drn-228-review/a-items-Full-a.json) | In the 429 × 308 full inventory preview, Reset all and Search each wrapped onto another row. The first of 30 slots started at y 319. No slot was initially visible. | Preserve hit areas while exposing the first bar. Check keyboard and controller access to the third bar at key 0. |
| [229 manifest](../../sh/work/DRN-Integration-229/candidate.sha256.json), [guarded Full log](../../sh/work/DRN-Integration-229/full229A/check.log) and [pending cases](../../sh/work/DRN-Integration-229/full229A/results/acceptance-gaps.json) | Exit 0. Both offline builds had nine warnings and zero errors. The client passed 12,107 checks, 2,712 locale phrases were verified and all 24 dispatch checks passed. | FirstVisit229 separately exposed the two Home caption errors documented above. Use 230 for the correction. The 31 live checks and one artifact check remain pending. |
| [229 client](../work/drn-229-native/StagedClient-c.json), [server](../work/drn-229-native/StagedCompile-c.json) and [style inputs](../work/drn-229-native/StyleProbe-c.json) | Both native builds passed the API checks with zero errors and warnings. All 1,202 code files matched the candidate. MAIN measured all 12 revised markers within one pixel of center in the separate [Steps preview](../work/drn-229-steps/b-429x308-a.json). | The marker fix belongs to the 231 overlay. Verify real focus and input separately. |
| [230 manifest](../../sh/work/DRN-Integration-230/candidate.sha256.json), [Full](../../sh/work/DRN-Integration-230/full230A/check.log), [First steps](../../sh/work/DRN-Integration-230/qa-Candidate/qa-CFG-3152-01/check.log) and [remaining acceptance](../../sh/work/DRN-Integration-230/full230A/results/acceptance-gaps.json) | Both offline targets built with nine warnings and zero errors. The client passed 12,107 checks, the locale check verified 2,712 phrases and 24 dispatch checks passed. The separate First steps replay passed remapping, conditional bar labels, dismissals, replay and owner changes. | Preserve the 31 live and one artifact checks pending until individually verified. |
| [Slot baseline](../../sh/work/DRN-Integration-230/qa-Frozen/qa3187A/check.log), [231 paired baseline](../../sh/work/DRN-Integration-231/qa-Frozen/qa3188Frozen/check.log) and [recovery](../../sh/work/DRN-Integration-231/qa-Candidate/qa3188Candidate/check.log) | Nonfinite dimensions failed 12 of 50 original cases. Another 28 of 31 recovery cases failed on the previous Kit. The candidate passed all 81 cases with zero recovery requests. | Confirm actual clipping, keyboard focus and panning on a retained compact inventory. |
| [Jobs previous](../../sh/work/DRN-Integration-231/qa-Frozen/settle231/check.log) and [settling correction](../../sh/work/DRN-Integration-231/qa-Candidate/settle231/check.log) | The previous owner failed the first delay check. The revised owner passed 96 checks, including manual browsing during layout changes and a later independent resize. | Native keyboard, wheel and pointer delivery still need verification. |
| [230 native client](../work/drn-230-native/StagedClient-c.json), [server](../work/drn-230-native/StagedCompile-c.json) and [style inputs](../work/drn-230-native/StyleProbe-c.json) | MAIN verified both native targets with zero errors and warnings. All 1,202 code files matched the 230 candidate. | The style probe covered 151 inputs including partials. Native compilation leaves keyboard, controller and live checks open. |
| [Previous compact Items](../work/drn-228-review/a-items-Full-a.json), [revised Full](../work/drn-230-items/e-items-Full-a.json) and [selected drawer](../work/drn-230-items/e-items-PairSelected-a.json) | In the separate Items preview, the revised toolbar moved the first slot from y 319 to y 233 at 429 × 308. Seven slots were visible on opening and all 30 were visible at 644 × 462. The revised 92 px count label displayed 2147483647. | Sheet 1B04FF1F enters integration 235. Verify reaching bar 3 key 0 with the drawer open and after Back. |
| [231 Full](../../sh/work/DRN-Integration-231/full231A/check.log), [manifest](../../sh/work/DRN-Integration-231/candidate.sha256.json) and [outstanding evidence](../../sh/work/DRN-Integration-231/full231A/results/acceptance-gaps.json) | Both offline targets built with nine warnings and zero errors. The client passed 12,107 checks, 666 gameplay checks passed, 2,712 locale phrases were verified and 24 dispatch tests passed. | Keep 31 live cases and one artifact case open. |
| [Launcher](../../sh/work/DRN-Integration-231/qa-Frozen/qa-HUD-3097-01/check.log), [Home hints](../../sh/work/DRN-Integration-231/qa-Frozen/qa-CFG-3153-01/check.log) and [cleanup footer](../../sh/work/DRN-Integration-231/qa-Frozen/qa-PROP-3126-01/check.log) | The isolated 231 baseline checks passed, including controller captions, stale callback rejection and 11 cleanup footer checks. | Confirm controller delivery and pointer release in the native interface. |
| [Toolbar baseline](../../sh/work/DRN-Integration-233/qa-Frozen/qa3190Frozen/check.log) and [233 candidate](../../sh/work/DRN-Integration-233/qa-Candidate/qa3190Candidate/check.log) | The previous Kit had 26 scroll mismatches. The candidate had zero. Both runs exited with an error. The fixture expected 54 frames but executes 19 individual frames, 30 interference checks and six geometry checks. | Retain all 55 frames in the successor. Verify the selected drawer separately before accepting keyboard reach. |
| [231 client](../work/drn-231-native/StagedClient-c.json), [server](../work/drn-231-native/StagedCompile-c.json) and [styles](../work/drn-231-native/StyleProbe-c.json) | Native API checks passed with zero errors and warnings on both targets. All 1,202 code paths matched the 231 candidate. | The style probe covered 151 inputs. Gameplay and input verification remain separate. |
| [Selected item](../work/drn-231-reach/a-items-PairSelected-a.json), [after Back](../work/drn-231-reach/a-items-PairSelected-back-a.json) and [rightmost slot](../work/drn-231-reach/a-items-PairSelected-last-a.json) | In the 429 × 308 editor sample, two programmatic scroll calls exposed bar 3 key 0 at x 374, y 247 with a 45 × 51 button. All three row selectors moved to x −126 and were completely hidden. | UI-3111 and THEME-3097 put the selectors in a fixed column for revision 236. Verify row labels, selected-item return, keyboard and controller access in the same frame as the last slot. |
| [232 item labels before](../../sh/work/DRN-Integration-232/qa-Frozen/qa3189Frozen/check.log) and [after](../../sh/work/DRN-Integration-232/qa-Candidate/qa3189Candidate/check.log) | The matched item checks went from 11 missing labels to zero discrepancies. Both runs used eight controlled reads and two mock previews. | Check each item’s name and source on a completely visible card at 429 × 308, including restricted and stale states. |
| [232 Full](../../sh/work/DRN-Integration-232/full232A/check.log), [manifest](../../sh/work/DRN-Integration-232/candidate.sha256.json) and [remaining acceptance](../../sh/work/DRN-Integration-232/full232A/results/acceptance-gaps.json) | Both offline builds finished with nine warnings and zero errors. The client passed 12,107 checks. All 666 gameplay checks and 24 dispatch tests passed, and 2,712 locale phrases were verified. | 31 live checks and one artifact check remain open. |
| [233 guide](../../sh/work/DRN-Integration-233/qa-Frozen/qa-CFG-3155-01/check.log) and [drawer](../../sh/work/DRN-Integration-233/qa-Frozen/qa-CORE-3182-01/check.log) | The isolated guide passed retained search, resize, device, drag and Back checks. The drawer tests exercised clipping within the drawer. | Verify the outer Kit separately after moving back from key 0 to a drawer control. |
| [232 client](../work/drn-232-native/StagedClient-c.json), [server](../work/drn-232-native/StagedCompile-c.json) and [styles](../work/drn-232-native/StyleProbe-c.json) | Both native targets passed API validation with zero errors and warnings. The 1,202 code files matched the candidate. | The style probe covered 151 inputs. |
| [236 selector preview](drn-ev42-232-a-items-PairSelected-picked.png) and [measured positions](../work/drn-232-bars/a-items-PairSelected-picked-a.json) | With the item selected in the isolated 429 × 308 sample, bar 3 and key 0 were fully visible at y 247, x 10 and x 374. Each measured 45 × 51. The other two rows also aligned. | Programmatic positioning only. Confirm reverse keyboard and controller navigation brings the partly hidden drawer back into view. |
| [233 Full](../../sh/work/DRN-Integration-233/full233A/check.log), [manifest](../../sh/work/DRN-Integration-233/candidate.sha256.json) and [open cases](../../sh/work/DRN-Integration-233/full233A/results/acceptance-gaps.json) | Exit 0 with nine warnings and no errors per target. All 12,107 client checks, 666 gameplay checks, 2,712 locale phrases and 24 dispatch checks passed. | 31 live cases and one artifact case remain open. |
| [Toolbar and drawer baseline](../../sh/work/DRN-Integration-235/qa-Frozen/qa3192Frozen/check.log), [extraction error](../../sh/work/DRN-Integration-235/qa-Focus/qa3192Candidate/check.log) and [corrected replay](../../sh/work/DRN-Integration-235/qa-Focus/qa3192CandidateB/check.log) | Restored the closing brace of NamespaceTag and the candidate hadDrawer declaration from the matching source in disposable extractions. Both ran all 55 toolbar frames without mismatches. The 44 drawer checks went from ten discrepancies to zero. | Two simulated setup reads. The focused replay used the 233 styles. Verify actual user input and the 236 fixed selectors separately. |
| [Shortcut receiver](../../sh/work/DRN-Integration-234/qa-Frozen/qa-HUD-3100-01/check.log), [protection sample](../../sh/work/DRN-Integration-234/qa-Frozen/qa-PROP-3129-net11/check.log), [meal count discrepancy](../../sh/work/DRN-Integration-234/qa-Candidate/qa3191/check.log) and [235 retest](../../sh/work/DRN-Integration-235/qa-Candidate/meal235A/check.log) | An ID-only choice carries a default zero and has no reported quantity. The parent converts it to unknown. The child separately handles an explicitly supplied zero. All 62 revised checks passed, with eight mock previews and one recorded child signal. | The shortcut check passed. The disposable protection test used installed .NET 11 after its .NET 8 dependency was unavailable. No item was consumed. |
| [237 physics gun route](../../sh/work/DRN-Integration-237/verified-merge.json) | The candidate connects the English Build workspace to a single Physics gun page, the existing settings form and a typed, guarded Apply callback. | Staged only. Verify authorization, stale callbacks, readback and focus using inert settings. Saved fields are applied individually. A rejected later field may leave earlier ones applied. |
| [233 native client](../work/drn-233-native/StagedClient-c.json) and [server](../work/drn-233-native/StagedCompile-c.json) | Both whitelist compilations passed with zero errors and warnings. All 1,202 Code files matched the candidate and 151 stylesheet inputs were recorded. | Covers revision 233 only. |
| [Building controls](../../sh/work/DRN-Integration-237/qa-Frozen/qa3194Frozen/check.log) and [Physics route](../../sh/work/DRN-Integration-237/qa-Route/qa3194Candidate/check.log) | Both passed 12,107 client checks. The previous 179 workspace checks and the new 22 navigation checks passed in separate copies. | The destination recorded visits. The actual settings writer and native focus were outside this test. |
| [Short physics form](drn-ev42-233-a-short.png) and [layout](../work/drn-233-physics/a-short-a.json) | MAIN reported a 115px header leaving 178px of form at 429×308. The second row clips on initial open. Ten paired isolated states covered validation and replacement. | The editor lacked focus. MAIN seeded the expanded form in a preview only. Apply, Cancel and saved settings remain unverified. |
| [Physics writer](../../sh/work/DRN-Integration-238/qa-Frozen/qa-CFG-3160-01/check.log) and [page](../../sh/work/DRN-Integration-238/qa-Frozen/qa-PROP-3133-01/check.log) | The typed in-memory writer passed validation, readback and replay checks. The real page and visit with a simulated writer passed replacement, Cancel and read-only recovery. The disposable page project targeted installed .NET 11. | Partial writes can leave an earlier field applied. No device or account settings were changed. |
| [Tool baseline](../../sh/work/DRN-Integration-238/qa-Frozen/qa3195Frozen/check.log), [candidate](../../sh/work/DRN-Integration-238/qa-Candidate/qa3195Candidate/check.log) and [input guard](../../sh/work/DRN-Integration-238/qa-Frozen/qa-HUD-3104-01/check.log) | Five baseline checks with zero edits. Candidate passed 24 checks with one pending simulated assignment. Q and C input replay passed. | The test alone used the unregistered SDK-3159 adapter. Stock discovery has no language gate or continuous selection check. The English Building guide is the proposed alternate owner. No live approval, saved shortcut or Q replacement. |
| [234 Full](../../sh/work/DRN-Integration-234/full234A/check.log), [manifest](../../sh/work/DRN-Integration-234/candidate.sha256.json) and [pending cases](../../sh/work/DRN-Integration-234/full234A/results/acceptance-gaps.json) | Exit 0. Each target had nine warnings and zero errors. The run passed 12,107 client checks, 666 gameplay checks, 2,712 language phrases and 24 dispatch checks. | This revision predates the ID-only meal count correction. The 31 live checks and one package inspection remain open. |
| [234 native client](../work/drn-234-native/StagedClient-c.json) and [server](../work/drn-234-native/StagedCompile-c.json) | Both whitelist checks passed with no errors or warnings, 1,203 matching Code inputs and 151 stylesheets. | This checks the 234 inputs, before the final meal quantity and hotbar fixes. |
| [Anchored baseline](../../sh/work/DRN-Integration-236/qa-Frozen/qa3193Frozen/check.log), [candidate](../../sh/work/DRN-Integration-236/qa-Candidate/qa3193Candidate/check.log), [drawer baseline](../../sh/work/DRN-Integration-236/qa-Frozen/drawer236Frozen/check.log) and [candidate](../../sh/work/DRN-Integration-236/qa-Drawer/drawer236Candidate/check.log) | Nine selector discrepancies dropped to zero across 16 focus frames and 30 occupied positions. Four drawer command discrepancies dropped to zero across 106 frames. The drawer test required the earlier stylesheet and ran in a separate copy after its pin rejected the new sheet. | The memory tests recorded five reads and three explicit selectors. Physical reverse navigation and focus after an actual scroll remain open. |
| [Compact physics header](drn-ev42-233-d-bottom.png) | MAIN observed the header height fall from 115 to 55 pixels with THEME-3100 in the synthetic preview. All toggles were visible at 429×308 and both color fields were reachable by programmatic scroll. | THEME-3101 owns the low contrast examples. Text entry, caret and real control focus need separate verification. |
| [235 Full](../../sh/work/DRN-Integration-235/full235A/check.log), [manifest](../../sh/work/DRN-Integration-235/candidate.sha256.json), [open cases](../../sh/work/DRN-Integration-235/full235A/results/acceptance-gaps.json) | Both builds passed with nine warnings and zero errors each, 12,107 client checks, 666 gameplay checks, 2,712 language phrases and 24 dispatch tests. | Offline acceptance only. The 31 live checks and one package inspection remain open. |
| [Swap labels](../../sh/work/DRN-Integration-235/qa-Candidate/qa-HUD-3101-01/check.log), [equipment entry](../../sh/work/DRN-Integration-235/qa-Frozen/qa-CFG-3157-01/check.log), [return](../../sh/work/DRN-Integration-235/qa-Frozen/qa-PROP-3130-01/check.log), [acknowledgement](../../sh/work/DRN-Integration-236/qa-Frozen/qa-HUD-3102-01/check.log) and [drawer policy](../../sh/work/DRN-Integration-236/qa-Frozen/qa-PROP-3131-01/check.log) | All five isolated checks passed with in-memory actions. The two protection fixtures used disposable .NET 11 projects. | No live swap, property action or permission change. |
| [235 native client](../work/drn-235-native/StagedClient-c.json) and [server](../work/drn-235-native/StagedCompile-c.json), [saved fields](drn-ev42-233-e-bottom.png), [Gray draft](drn-ev42-233-e-enteredGray.png) | Both native compilations passed with no errors or warnings. All 1,203 Code inputs matched and 151 stylesheet inputs were recorded. Separately MAIN reported 17 stable captures for THEME-3100 and THEME-3101. The simulated header changed from 55 to 151 pixels and back to 55. | The pictures show saved fields and drafts. Actual caret, selection, keyboard use and settings writes remain open. |
| [Workspace baseline](../../sh/work/DRN-Integration-239/qa-Frozen/qa3196Frozen/check.log), [tool route](../../sh/work/DRN-Integration-239/qa-Route/qa3196Candidate/check.log), [review](../../sh/work/DRN-Integration-239/qa-Frozen/core3188/check.log) and [Back](../../sh/work/DRN-Integration-239/qa-Candidate/sdk3160/check.log) | Both route builds passed 12,107 client checks and 22 physics checks. The new route passed 39 checks across 11 counting mounts. The separate view tests passed 24 review checks and 27 Back checks. | English Building guide only. Four recorded assignments in review and none on Back. No live placement or Q takeover. |
| [Tool rail failure](../../sh/work/DRN-Integration-239/qa-Frozen/qa-HUD-3105-01/check.log), [replay](../../sh/work/DRN-Integration-239/qa-Frozen/qa-HUD-3105-02/check.log), [authority error](../../sh/work/DRN-Integration-239/qa-Frozen/qa-PROP-3134-01/check.log), [replay](../../sh/work/DRN-Integration-239/qa-Frozen/qa-PROP-3134-02/check.log) | The rail test toggled its simulated Numbers setting without applying the new legend. Applying it before frame expiry passed all 12 cases. The authority fixture copied text into a subfolder and looked in its parent. The failed private process was stopped. The corrected output paths and guarded entry point passed. | Disposable harness corrections only. The server still decides actual tool access. |
| [Prior](../../sh/work/DRN-Integration-240/qa-RacePrior/qa3197Prior/check.log), [frozen](../../sh/work/DRN-Integration-240/qa-RaceFrozen/qa3197Frozen/check.log) and [candidate drawer](../../sh/work/DRN-Integration-240/qa-RaceCandidate/qa3197Candidate/check.log) | Opening Sections before layout reproduced one incorrect assignment in the frozen simulation. The 65 candidate checks passed with one fresh explicit assignment. | Opening and closing between child observations needs the distinct 241 checks. |
| [Physics lifetime](../../sh/work/DRN-Integration-239/qa-Candidate/qa-CFG-3161-01/check.log), [page and writer](../../sh/work/DRN-Integration-240/qa-Frozen/qa-CFG-3162-01/check.log), [tool instructions](../../sh/work/DRN-Integration-240/qa-Frozen/qa-HUD-3106-01/check.log), [drawer](../../sh/work/DRN-Integration-240/qa-Drawer/core3189/check.log) and [sharing](../../sh/work/DRN-Integration-240/qa-Frozen/qa-PROP-3135-01/check.log) | The checks passed with per-visit writers, simulated settings and input, and pinned authority sources. The protected sharing test used the corrected disposable resource layout and guarded runner. | No real accounts, preference writes, grants or tool changes. |
| [236 Full](../../sh/work/DRN-Integration-236/full236A/check.log), [inputs](../../sh/work/DRN-Integration-236/candidate.sha256.json) and [remaining checks](../../sh/work/DRN-Integration-236/full236A/results/acceptance-gaps.json) | The build containing fixed hotbar selectors passed both targets with nine warnings and no errors each. The 12,107 client checks, 666 gameplay checks, 2,712 locale phrases and 24 dispatch checks passed. | Physical controller and keyboard behavior remain unverified. 31 live cases and one client package inspection are still open. |
| [241 scene comparison](../work/drn-239-score/scene241.txt) and [comparison script](../work/drn-239-score/scene.mjs) | All 540 non-Roleplay C#, Razor and SCSS files matched the installed sources byte for byte. The staged scene has its own GUID, substitutes DrnCloudActivity for CloudLoadRing and excludes the stock Inventory, Scoreboard, Vitals, OwnerLabel, ToolInfoPanel and PressableHud children. Camera, Notices, Feed and the other retained scene data match. | MAIN verified source parity. Each replacement still needs rendered and input evidence before the inherited HUD can be retired. |
| [Kill feed](../../sh/work/DRN-Integration-241/frozen/Code/Roleplay/Client/Interface/HUD/DrnHudMount.Eliminations.cs) and [GameManager](../../sh/work/DRN-Integration-241/frozen/Code/GameLoop/GameManager.cs) | Lines 420 and 460 send player and NPC kills to Sandbox.Feed. No caller opens OpenEliminations. ExclusiveFeed requires both streams and absence of the stock receiver. | Keep the receiver and both deliveries. The event owner must provide one exclusive route covering both streams. MAIN must verify one entry per event, withdrawal, reconnect and no duplicates before switching. |
| [Damage](../../sh/work/DRN-Integration-241/frozen/Code/Roleplay/Client/Interface/HUD/DrnHudMount.Damage.cs) and [player prefab](../../sh/work/DRN-Integration-241/frozen/Assets/prefabs/engine/player.prefab) | The prefab still owns PlayerDamageIndicators. AttachDamage has no caller or trusted victim-specific IDamageSource. | Keep stock indicators. The pawn owner must bind the exact local victim and life, revoke before respawn or stock return, and demonstrate stale hits are ignored and current hits draw once. |
| [Camera status](../../sh/work/DRN-Integration-241/frozen/Code/Roleplay/Client/Interface/HUD/DrnHudMount.Camera.cs) and [public alerts](../../sh/work/DRN-Integration-241/frozen/Code/Roleplay/Client/Interface/HUD/DrnHudMount.Alerts.cs) | ReadCameraReservation and ReadExclusivePublicAlerts have no implementations. The scene retains its camera and stock Notices. | The HUD layout owner must supply a measured camera region that survives root changes or revokes promptly. The notice owner must supply exclusively public rows for the current viewer and reserve space before first paint. Verify withdrawal, resize, viewer replacement and no duplicate or private alerts. |
| [236 native client](../work/drn-236-native/StagedClient-c.json), [server](../work/drn-236-native/StagedCompile-c.json) and [styles](../work/drn-236-native/StyleProbe-c.json) | Both whitelist builds passed with zero errors and warnings. All 1,203 files under Code matched the candidate and 151 style inputs were recorded. | Compilation only. The separate [429×308 roster observation](../work/drn-239-score/b-cold-a.txt) and [capture](drn-ev42-239-b-cold.png) show truncated branding and a partially visible preselected row. Use the relative host series b. Activation, scrolling and input still need proof. |
| [241 prior](../../sh/work/DRN-Integration-241/qa-RaceFrozen/qa3198Frozen/check.log), [candidate](../../sh/work/DRN-Integration-241/qa-RaceCandidate/qa3198Candidate/check.log) and [navigation](../../sh/work/DRN-Integration-241/qa-RaceCandidate/core3190/check.log) | Opening and closing Sections between tool view updates previously allowed both stale clicks. The candidate blocked each, retained one uninterrupted action and one fresh action, and passed 65 checks. The navigation test passed 32 checks. | In-memory assignments only. MAIN still needs compact and wide Escape, focus, resize, interrupted review and fresh input checks. |
| [241 physics fields](../../sh/work/DRN-Integration-241/qa-RaceFrozen/qa-CFG-3163-01/check.log) and [Use hints](../../sh/work/DRN-Integration-241/qa-RaceFrozen/qa-HUD-3107-01/check.log) | The in-memory field edit, Reload, Cancel, origin, glyph, withdrawal and recovery checks passed. | Editable caret and selection, remapped device glyphs and actual player input remain open. |
| [237 offline build](../../sh/work/DRN-Integration-237/full237A/check.log), [native client](../work/drn-237-native/StagedClient-c.json), [server](../work/drn-237-native/StagedCompile-c.json) and [Physics entry](../../sh/work/DRN-Integration-237/qa-Route/qa3194Candidate/check.log) | Offline builds passed with nine warnings each and no errors. Client passed 12,107 checks, gameplay passed 666, locale validation covered 2,712 phrases and dispatch passed 24. Both native whitelist builds had zero errors and warnings, all 1,206 Code files matched, and 151 styles were recorded. The simulated workspace passed 22 route checks. | The Physics page uses the English Building guide. No real settings were written. Changes to multiple settings can partially succeed. Native field focus and readback on interruption still need evidence. |
| [241 Tools preview measurements](../work/drn-241-tools/check.mjs) | MAIN recorded 60 stable pairs on the synthetic ToolBody241 at 429 and 644 in both palettes. All ten targets and Cancel were reachable by programmatic scroll with at least 45×45 controls. Covered controls cleared and review showed the incumbent and displacement. | Check real actions, focus and manual scroll independently. No automatic Q tab is registered. Stock tab discovery cannot conditionally admit the English view or guarantee continuous selection. |
| [242 Courier prior](../../sh/work/DRN-Integration-242/qa-AccessFrozen/qa3199Frozen/check.log), [English revision](../../sh/work/DRN-Integration-242/qa-AccessCandidate/qa3199Candidate/check.log) and [route marker](../../sh/work/DRN-Integration-242/qa-AccessFrozen/qa-HUD-3108-01/check.log) | Both guide variants passed 174 checks across 24 profiles with no passive requests and one inert status action each. Four English labels now direct players to Read replies. The marker wrote six captions and retired five times, leaving no label. | MAIN still needs real device changes, prior draft retention and arrival versus paid feedback. No rewards were issued. |
| [242 grant Cancel baseline](../../sh/work/DRN-Integration-242/qa-AccessFrozen/core3191FrozenB/check.log) and [candidate](../../sh/work/DRN-Integration-242/qa-AccessCandidate/core3191CandidateB/check.log) | The initial extractor dropped the Razor Panel base. A [test-only partial](../../sh/work/DRN-Integration-242/qa-AccessCandidate/darkrp_next/ServerTests/BuilderCancel242/PanelBase.cs) restored the declared inheritance in both variants for 242 and 243. The 242 baseline passed six checks and the candidate passed 21. | Fresh grant Cancel clears the local review. No real permission changes. Verify focus and retained input in the native form. |
| [243 prior callbacks](../../sh/work/DRN-Integration-243/qa-AccessFrozen/core3192Frozen/check.log) and [corrected callbacks](../../sh/work/DRN-Integration-243/qa-AccessCandidate/core3192Candidate/check.log) | Before the change, stale clicks disturbed 14 of 18 replacements and triggered one obsolete simulated confirmation. After the change all 18 replacements stayed intact with zero obsolete confirmations. Fresh confirmation and revocation each reached the test recorder once. | Supersedes the intermediate 242 review behavior. Actual service outcomes and keyboard focus remain unverified. |
| [243 prior device changes](../../sh/work/DRN-Integration-243/qa-AccessFrozen/qa3200Frozen/check.log) and [updated reader](../../sh/work/DRN-Integration-243/qa-AccessCandidate/qa3200Candidate/check.log) | Both variants passed their 131 expected checks. All seven device-only transitions now invalidate the view, compared with none before. The English controller path omits keyboard-only badges and Back hints. | MAIN needs physical keyboard and controller turnover with text entry, unread state, property return and the same draft visible. |
| [238 Full](../../sh/work/DRN-Integration-238/full238A/check.log), [offline server](../../sh/work/DRN-Integration-238/full238A/results/server/build.log), [native server](../work/drn-238-native/StagedCompile-c.json) and [native client](../work/drn-238-native/StagedClient-c.json) | **Native server failed.** Offline builds succeeded with nine client and 20 server warnings, including 11 CS0649 warnings in DrnToolShortcutView. Native compilation of all 1,209 matching Code files passed on the client but the server reported CS0246 and CS0103 at generated lines 163 and 209 for DrnToolAssignment. 152 style inputs were recorded. | Hold 238 and descendants containing the affected view. SDK-3166 owns server separation. Require matching offline and native builds of the corrected source before accepting it. |
| [Inventory binding boundary](../../sh/work/CFG-3166/ui/preview/InventoryBinding244/Owner.md) and [isolated action comparison](../../sh/work/SDK-3165/ui/ServerTests/InventoryAction244/README.md) | The frozen action list has 40 actions and 13 Inventory entries, none for opening My inventory. The existing invprev action selects a previous weapon. The rp_inventory command requests a private page. | Home → My inventory remains the supported route. The optional local key proposal is off by default and pending current ownership, conflict and native checks. No stock actions or player preferences were modified. |
| [243 compact roster opening](../work/drn-239-score/d-second-open-a.txt), [explicit reveal](../work/drn-239-score/d-firstEdge-a.txt) and [return](../work/drn-239-score/d-returned-a.txt) | The revised title is readable. In two stationary openings the 429×308 viewport showed none of the action strip at offset 12. A programmatic reveal moved to 138 and exposed the controls. Returning to 429 lost the action strip again, and the mute instruction clipped. | Scoreboard owner to reveal attached actions on fresh activation and preserve intentional scrolling. MAIN needs a matched relative host, full mute wording, manual pan, Back and retained resize. |
| [244 Home](../../sh/work/DRN-Integration-244/qa-InventoryHome/qa3201Home/check.log), [direct entry failure](../../sh/work/DRN-Integration-244/qa-InventoryPair/qa3201Pair/check.log), [entry correction](../../sh/work/DRN-Integration-245/entry-review/CityHelp.InventoryShortcut.cs) and [replay](../../sh/work/DRN-Integration-244/qa-InventoryPair/qa3201Retry/check.log) | The initial shortcut rejected a role change during the idle check but left Inventory mounted. The revised callback checks the original owner immediately before Restore. All 62 paired checks passed. The interrupted attempt left no overlay. Ordinary Home and admitted direct entry each requested one items page. | Isolated injected shortcut only. Do not expose a key until the player opts in, ownership and input priority pass, and real binding conflicts have been checked. |
| [245 shortcut view isolation](../../sh/work/SDK-3166/ui/preview/ShortcutBoundary245/README.md) and [245B test input](../../sh/work/DRN-Integration-245B/candidate.sha256.json) | The disposable comparison uses the 245 baseline and only the two SDK-3166 files. Client behavior stays in the C# partial. The server has an inert view and no assignment type dependency. Both offline builds returned to nine warnings and zero errors. | This separate build does not change 238. Require native whitelisted compilation and follow-up tests against the split files before clearing the hold. |
| [245B Full](../../sh/work/DRN-Integration-245B/full245BA/check.log), [native client](../work/drn-245B-native/StagedClient-c.json) and [native server](../work/drn-245B-native/StagedCompile-c.json) | Both whitelisted builds passed with zero errors and zero warnings. All 1,211 mirrored Code files matched the isolated input, with 152 style inputs processed. This resolves the two native type errors for the SDK-3166 split. | Keep 238 and the intermediate versions on hold. Verify the combined Inventory and Sharing changes independently and retain the five earlier shortcuts test boundaries on the split source. |
| [Sharing return preview](../work/drn-245B-native/check-reach.mjs) and [paired compact measurements](../work/drn-245B-native/c-false-Entered-draft-a.txt) | The inert Sharing preview retained the form in all 33 paired measurements. The six groups reached the first action, applicable draft field and last action by programmatic scrolling. | MAIN corrected the two preview-only AcceptsFocus arguments. Confirm physical keyboard and controller focus after Back, including a replaced review that reuses the same panel. |
| [Combined 245 Full](../../sh/work/DRN-Integration-245/full245A/check.log), [key conflicts](../../sh/work/DRN-Integration-245/qa-Keys/qa-HUD-3111-01/check.log) and [memory saves](../../sh/work/DRN-Integration-245/qa-Keys/qa-CFG-3167-01/check.log) | Full passed with 12,107 client checks and 666 gameplay checks. Both isolated key suites passed. The Inventory shortcut defaults to Off and accepts an explicit local I or K choice subject to project binding checks. No player changes were made. | 9 client and 22 server warnings. Investigate the 13 server-only InventoryEditor fields and stale Save when the viewport has no area. Verify native behavior, global bind conflicts and owner turnover. |
| [245 native client](../work/drn-245-native/StagedClient-c.json) and [server](../work/drn-245-native/StagedCompile-c.json) | All 1,216 Code files matched. Both whitelisted builds compiled, with zero client warnings and 13 CS0649 server warnings, all in DrnShortcutGuide.InventoryEditor. 152 styles processed. | UI-3122 owns the server warning correction. Require paired clean native results and verified editor visibility before acceptance. |
| [Selected roster at 429×308](drn-ev42-246-b-muted-open.png), [unassisted geometry](../work/drn-246-score/b-muted-open-a.txt), [control](../work/drn-246-score/a-control-open-a.txt) and [Reveal246](../../sh/work/DRN-Integration-246/qa-Reveal246/check.log) | With the reveal disabled the action strip showed 0 of 34 pixels. The enabled synthetic visit showed 34 of 34 pixels at y235, full mute guidance, Back, Profile and Copy Steam ID. The inert replay passed. | Verify physical activation, text focus and subsequent manual movement in the real roster. |
| [Split server](../../sh/work/DRN-Integration-246/qa-SplitServer/split246-Server/check.log) and [split client](../../sh/work/DRN-Integration-246/qa-SplitClient/split246-Client/check.log) | The corrected Tool shortcut partial passed both linked suites, including 12 inert server clicks with no owner reads and 65 client drawer cycle assertions. | Keep Q registration held. Verify native workspace focus and actual held input independently. |
| [Earlier Inventory opening](../../sh/work/DRN-Integration-246/qa-RaceOlder/qa3203Older/check.log) and [revised opening](../../sh/work/DRN-Integration-246/qa-RaceFrozen/qa3203Frozen/check.log) | Synthetic interruptions fell from 25 to 14 failed assertions. The revised code protects the pre-mount callback. Owner turnover during attachment may still leave the page open. A role or pawn change at the final availability check allowed a stale simulated read and suppression. | Hold direct entry for CORE-3196 and QA-3204. Require preserved replacement visits and a successful fresh retry. |
| [Inventory Save before](../../sh/work/DRN-Integration-247/qa-ClipFrozen/frozenClip247/check.log) and [after](../../sh/work/DRN-Integration-247/qa-ClipCandidate/fixedClip247/check.log) | UI-3122 rejected synthetic Save with zero width or height, a disjoint ancestor or clipping during reauthorization. Each previously wrote once. One common pixel remained eligible. | Physical input, actual ancestor bounds and native warning clearance remain open. No player preferences were written. |
| [Interrupted entry before](../../sh/work/DRN-Integration-247/qa-EntryFrozen/qa3204Frozen/check.log) and [after CORE-3196](../../sh/work/DRN-Integration-247/qa-EntryCandidate/qa3204Candidate/check.log) | The two replay groups fell from 22 and 14 failed assertions to zero each. The recovery group recorded 14 recoveries and 18 unique page nonces. A replacement on the same or another panel survived with zero stale reads or suppression. | Inert inputs and request recorders only. Require native delivery, hold and focus, and independent session evidence. |
| [Earlier preview comparison](../work/drn-247-keys/preview-review.json) | Each of 13 earlier preview entries differs from the combined 247 source. Original screenshots remain historical. | Renew proof for Garage, ReportDesk and history, Appearance, Notices and CityReader with matched inputs. No acceptance from those mismatched entries. |
| [247 page result failure](../../sh/work/DRN-Integration-247/full247A/check.log) and [247B locale failure](../../sh/work/DRN-Integration-247B/full247BA/check.log) | The conditional English callback changed the Jobs page text expected by GuideChecks. Updating the English catalogue then violated the command token comparison with French. Both appeared after the 13 InventoryEditor warnings were removed. | Quarantine both inputs and the six SDK-3168 callback changes. CORE-3198 must separate typed feedback from the visible prompt while preserving language and no-resend tests. 248 carries the earlier callback and catalogue. |
| [248 payment check](../../sh/work/DRN-Integration-248/full248A/check.log), [248B two-file correction](../../sh/work/DRN-Integration-248B/paired.json) and [248B Full](../../sh/work/DRN-Integration-248B/full248BA/check.log) | The button flow now points to a new Paid receipt with matching SteamID64 and amount. Its test checks the exact caption and excludes both console commands. Full passed 12,107 Client checks and verified 2,712 English/French phrases. Client and server builds each reported nine warnings and zero errors. | Digest C7785D24D60E903BE10F699835E56353EB1DCCB5293FBD93C21845D909FC2A41. MAIN owns the isolated editor check of 1,217 Code files. The [remaining gates](../../sh/work/DRN-Integration-248B/full248BA/results/acceptance-gaps.json) include 31 live cases and a client artifact. |
| [249 source review](../../sh/work/DRN-Integration-249/verified-merge.json) and [feedback labels](../../sh/work/CORE-3198/ui/preview/Feedback249/README.md) | Four Character directions and first-frame use prompt eligibility have staged changes. The original feedback model and catalogues stay in place. UI-3125 and QA-3207 own the separate display correction and comparison for the six held results. | The refreshed Reader249, Desk249, Garage249, Notices249 and Appearance249 samples await current editor observations. Retained focus and physical input are open. |
| [248B native server](../../f/work/drn-248B-native/StagedCompile-c.json), [client](../../f/work/drn-248B-native/StagedClient-c.json) and [250B offline](../../sh/work/DRN-Integration-250B/full250BA/check.log) | The editor rejected the client-only PropertyActions dependency inside the HUD Razor block on SERVER with CS0234. The client compiled cleanly. HUD-3117 moved the same portrait selector to the C# partial, preserving the keyed image and individual-account check. The isolated two-file change passed 12,107 Client checks, both offline builds and 2,712 phrase pairs. | 248B held. Digest B8F2B792AEE77E51791ECEA18DC863CA66CE5FD3A284352BA4194F2F2F880C1B covers only 248B with the HUD pair. Native compile and actual portrait withdrawal are separate checks. |
| [Card baseline](../../sh/work/DRN-Integration-248/cardFrozen/check.log), [candidate](../../sh/work/DRN-Integration-248/cardCandidate/check.log), [stationary](../../f/work/drn-248-score/a-control-open-a.txt) and [revealed](../../f/work/drn-248-score/a-current-a.txt) | Both inert fixtures passed with seven visits each and three versus five balanced card transitions. The 429×308 preview exposed 0 of 70 action pixels without reveal and 70 of 70 after it. The guidance and actions fit in the same frame. | This measures the 248B preview. Later callback and keyboard changes require separate verification. No physical or social action credit. |
| [Search logic](../../sh/work/DRN-Integration-248/qa-Keys/search248/check.log), [filtered view](drn-ev42-247-diag.png) and [draft controls](../../f/work/drn-247-keys/plain-short-SelectedI-b.txt) | The in-memory search passed for saved K, saved I and Off. The compact preview showed the Inventory title without the editor after filtering. In a separate unfiltered preview the new draft text appeared while the observer found zero of three option references. | CFG-3174, THEME-3113 and CORE-3201 must distinguish list replacement from preview-only editor replacement, then repeat Clear, reselection and stale controls. No user preferences changed. |
| [250B native server](../../f/work/drn-250B-native/StagedCompile-c.json), [client](../../f/work/drn-250B-native/StagedClient-c.json) and [stylesheet probe](../../f/work/drn-250B-native/StyleProbe-c.json) | Both whitelisted builds succeeded with zero errors and zero warnings. The probe covered 152 style inputs. The isolated C# move resolved CS0234. | No physical input, real portrait loading or release credit. The later portrait visibility option and combined changes require independent checks. |
| [Reader opening](../work/drn-249-reader/a-mount-a.txt), [page down](../work/drn-249-reader/a-down-a.txt), [retained resize](../work/drn-249-reader/a-Gray644x462-resize-a.txt) and [reader changes](../../sh/work/DRN-Integration-253B/verified-merge.json) | The 429×308 preview moved 320 units across a 94-unit sheet and skipped 226. The corrected reader limits that step to 62 and preserves 72-unit keyboard scrolling where it fits. The [client tests](../../sh/work/DRN-Integration-253B/clientReader/check.log) passed. | MAIN to verify a shared visible line in both directions, first heading, retained resize and genuine key input. |
| [SDK references](../../sh/work/DRN-Integration-253C/toolchain.sha256), [paint API](../../sh/work/DRN-Integration-253C/paint.cjs), [receiver positions](../../sh/work/DRN-Integration-253C/scene-positions.json) and [253C Full](../../sh/work/DRN-Integration-253C/full253CB/check.log) | The new SDK split UI and Graphics. The isolated DRN copy retains the courier, shader and screen regions. Two drawing API substitutions and 29 explicit panel scene receivers restored the build. Both targets passed with nine warnings each. 12,115 client checks passed. | Verify the current native compiler and material rendering. [31 live checks and one artifact](../../sh/work/DRN-Integration-253C/full253CB/results/acceptance-gaps.json) remain open. |
| [Key filter](../../sh/work/THEME-3113/ui/preview/Keys252/README.md), [HUD scale path](../../sh/work/CFG-3176/ui/preview/Scale254/README.md) and [face width](../../sh/work/HUD-3120/ui/preview/FaceWidth254/README.md) | Filtered Inventory lost the editor in the old preview. The new preview separates replacement of a draft from replacement of the result list. The normal HUD face starts at scale 1. Saved rail scaling changes the rail only. | Confirm that the live list and editor references agree through reselect, Clear and late teardown. The 1.5 face scale is an external stress case. |
| [Jobs guidance](../../sh/work/DRN-Integration-254/verified-merge.json), [Jobs preview](../../sh/work/THEME-3115/ui/preview/Jobs254/README.md) and [report intake](../../sh/work/SCORE-3130/ui/preview/ReportIntake254/README.md) | The staged Jobs labels distinguish sending a request from receiving a private result. The report preview presents inline review with synthetic players. | Pending paired replay, draft retention and visible target identity through replacement. No role change or report was sent. |
| [253C native server](../work/drn-253CB-native/StagedCompile-c.json), [client](../work/drn-253CB-native/StagedClient-c.json) and [styles](../work/drn-253CB-native/StyleProbe-c.json) | Both whitelisted targets passed with zero errors and warnings. The editor processed 152 style inputs. The disposable preview host also needed the 11 reviewed source corrections. | Actual packaging, physical input and material rendering remain open. |
| [Paging simulation](../../sh/work/DRN-Integration-253C/readerMotion/check.log), [compact opening](../work/drn-249-reader/b-mount-a.txt), [forward](../work/drn-249-reader/b-down-a.txt), [reverse](../work/drn-249-reader/b-up-a.txt) and [resize](../work/drn-249-reader/b-Default644x462-resize-a.txt) | The 16-pixel inset preview showed a 110-unit window. Each step moved 78, preserving 32 units. The retained reader reached 612×430 at 644×462. | The initial offset is five. Verify cold opening, adjacent full lines, real focus and return. The preview inset is a separate change. |
| [Previous lifecycle](../../sh/work/DRN-Integration-252/qa-RefsFrozen/refs252Frozen/check.log), [new lifecycle](../../sh/work/DRN-Integration-252/qa-RefsCandidate/refs252Candidate/check.log) and [native rebind](../work/drn-252-keys/a-rebound-stale-b.txt) | Late list cleanup no longer prevented a fresh K Save in the memory replay. The preview still lost K’s reference after I was withdrawn. One of two option references remained. | Compare stable keys with the actual rendered button identities, stale I rejection and fresh K after manual scroll. Physical focus unverified. |
| [Original detail actions](../../sh/work/DRN-Integration-250/cardFrozen/check.log) and [guarded detail actions](../../sh/work/DRN-Integration-250/cardCandidate/check.log) | Inert replay reduced stale Back effects from three to zero and stale self-card effects from two to zero. All five fresh returns still worked. Old Profile and Copy actions were rejected on reopening. | Verify physical pad and keyboard routes separately with platform actions disconnected. |
| [Previous feedback](../../sh/work/DRN-Integration-250/qa-InitialFeedback/qa3207Frozen/check.log), [rendered expressions](../../sh/work/DRN-Integration-250/qa-CandidateFeedback/qa3207Candidate/check.log), [255B differences](../../sh/work/DRN-Integration-255B/delta-from-253C.json) and [combined Client](../../sh/work/DRN-Integration-255B/clientCombo/check.log) | Both feedback variants passed 171 checks. The 255B combined client passed 12,115 checks. | Full compilation and native acceptance of the combined changes remain open. No payment, votes or real profile writes. |
| [Shortcut binding](../../sh/work/DRN-Integration-257B/verified-merge.json), [twelve memory trials](../../sh/work/DRN-Integration-257/qa-Pick/picks257/check.log) and [native control](../work/drn-252-keys/a-rebound-stale-b.txt) | The surviving K button used to lose its reference when I became unavailable. Giving each option a stable key restored the explicit K save in the positional reuse simulation. Stale clicks caused no writes. | The separate case where a previous control clears a newer reference to the same option still refused the save. Verify this timing independently under native rebind. |
| [Initial architecture failure](../../sh/work/DRN-Integration-257B/full257BA/check.log), [unchanged display helpers](../../sh/work/DRN-Integration-257B/display.cjs), [focused architecture](../../sh/work/DRN-Integration-257B/architectureB/check.log) and [257BB Full](../../sh/work/DRN-Integration-257B/full257BB/check.log) | Six display helpers now live in the preprocessed C# partial. The original architecture check and the complete offline suite passed. Both builds reported nine warnings each. | Native compilation blocked 257B on both sides. The visual comparison is independent. |
| [Native server failure](../work/drn-257B-native/StagedCompile-c.json), [client failure](../work/drn-257B-native/StagedClient-c.json), [257C changes](../../sh/work/DRN-Integration-257C/verified-merge.json) and [exact comparison](../../sh/work/DRN-Integration-257C/pair.cjs) | Both native targets reported CS0182 at DrnPlayerHud.razor.cs line 14. The isolated correction captures portrait visibility when the living and downed records are constructed and keeps the retained update. Both Finder checks require the explicit assignments. | The change has static proof only. Recheck both build paths and the retained portrait with a synthetic viewer. |
| [258 integration](../../sh/work/DRN-Integration-258/verified-merge.json), [partial move](../../sh/work/DRN-Integration-258/display-merge.json) and [personal lock scope](../../sh/work/PROP-3153/ui/preview/LockEligibility258/README.md) | English guidance distinguishes eligible held IDs from existing depleted personal locks. The seat callback now gives a conditional route to private replies. | Clarify that emptying a stack can free inventory capacity while the personal protection slot stays occupied. Staff exit test at line 1101 needs the exact new declaration. |
| [Reader opening](../work/drn-249-reader/e-mount-b.txt), [next page](../work/drn-249-reader/e-down-b.txt) and [matched sheet](../work/drn-249-reader/consistent/CityReader.razor.scss) | MAIN reported 44 paired states. The compact reader starts at 0 and moves 78 inside a 110-pixel sheet. The earlier layout opened 5 pixels down. Retained resizes reset to the top in both palettes. | Include 4B76E845 with the approved paging code in the next combined copy. Physical keyboard and controller paths remain open. |
| [Keys before](../work/drn-256-keys/before-rebound-stale-b.txt), [after](../work/drn-256-keys/after-rebound-stale-b.txt) and [K draft](../work/drn-256-keys/after-fresh-b.txt) | MAIN compared 25 paired states. Removing I leaves button 9 attached to K and clears the I reference. The visible K button measured 45 by 45 and the K draft reveals Save. | Synthetic preview only. Clear focus, actual input and persistence remain open. Audit actionable controls separately from empty layout descendants. |
| [259 staged changes](../../sh/work/DRN-Integration-259/verified-merge.json) and [range read review](../../sh/work/PROP-3154/ui/preview/RangeRead259/README.md) | Inventory guide paging now distinguishes controller actions from keyboard shortcuts. Dispatch of a private range read leaves the result unconfirmed. The updated staff exit assertion covers both English device paths. | Guarded combined build and native retained device changes remain open. |

| Obligation | Owner | Required evidence | Acceptance |
| --- | --- | --- | --- |
| v3-section-1 | Coordinator | Final product vision · verify each requirement in §1 | Pending |
| v3-section-2 | Coordinator | Final audit findings and corrections · verify each requirement in §2 | Pending |
| v3-section-3 | Coordinator | Sandbox framework separation · verify each requirement in §3 | Pending |
| v3-section-4 | Coordinator | Shared interface services · verify each requirement in §4 | Pending |
| v3-section-5 | Theme | DarkRP Next design language · verify each requirement in §5 | Pending |
| v3-section-6 | Settings | Player interface customization · verify each requirement in §6 | Pending |
| v3-section-7 | Coordinator | Unified control scheme · verify each requirement in §7 | Pending |
| v3-section-8 | Client | Main menu structure · verify each requirement in §8 | Pending |
| v3-section-9 | Server | Inventory architecture · verify each requirement in §9 | Pending |
| v3-section-10 | Client | Inventory interface · verify each requirement in §10 | Pending |
| v3-section-11 | Server | Equipment interface · verify each requirement in §11 | Pending |
| v3-section-12 | Protection | Equipment bonuses and effects · verify each requirement in §12 | Pending |
| v3-section-13 | HUD | Hotbar design · verify each requirement in §13 | Pending |
| v3-section-14 | Client | Hotbar customization · verify each requirement in §14 | Pending |
| v3-section-15 | Server | Hotbar persistence and synchronization · verify each requirement in §15 | Pending |
| v3-section-16 | Addons | Custom Q menu · verify each requirement in §16 | Pending |
| v3-section-17 | Addons | Custom building utilities · verify each requirement in §17 | Pending |
| v3-section-18 | Addons | Custom C menu and object interaction · verify each requirement in §18 | Pending |
| v3-section-19 | Server | Server-authoritative building policy · verify each requirement in §19 | Pending |
| v3-section-20 | Scoreboard | Complete scoreboard replacement · verify each requirement in §20 | Pending |
| v3-section-21 | HUD | Complete gameplay HUD · verify each requirement in §21 | Pending |
| v3-section-22 | Server | Jobs and employment · verify each requirement in §22 | Pending |
| v3-section-23 | Server | Economy, shopping and commerce · verify each requirement in §23 | Pending |
| v3-section-24 | Protection | Property and doors · verify each requirement in §24 | Pending |
| v3-section-25 | Settings | Garage and vehicles · verify each requirement in §25 | Pending |
| v3-section-26 | Addons | City, government and law · verify each requirement in §26 | Pending |
| v3-section-27 | HUD | Communication and community · verify each requirement in §27 | Pending |
| v3-section-28 | Server | Needs, medical, social and activities · verify each requirement in §28 | Pending |
| v3-section-29 | Theme | Character and appearance · verify each requirement in §29 | Pending |
| v3-section-30 | Protection | Player reporting · verify each requirement in §30 | Pending |
| v3-section-31 | Scoreboard | Staff administration · verify each requirement in §31 | Pending |
| v3-section-32 | Addons | Custom startup interface · verify each requirement in §32 | Pending |
| v3-section-33 | Client | First-time player experience · verify each requirement in §33 | Pending |
| v3-section-34 | Server | Required data models · verify each requirement in §34 | Pending |
| v3-section-35 | Coordinator | Performance requirements · verify each requirement in §35 | Pending |
| v3-section-36 | Theme | Accessibility and responsive layout · verify each requirement in §36 | Pending |
| v3-section-37 | Coordinator | Unified ownership · verify each requirement in §37 | Pending |
| v3-section-38 | QA | Mandatory test matrix · verify each requirement in §38 | Pending |
| v3-section-39 | MAIN | Required player journeys · verify each requirement in §39 | Pending |
| v3-section-40 | MAIN | Evidence standards · verify each requirement in §40 | Pending |
| v3-new-player | MAIN | Join the server, understand the interface, open F4, choose a job, inspect Inventory, obtain an approved item, assign it to a hotbar and use it correctly. | Pending |
| v3-returning-player | MAIN | Reconnect, restore character information, restore saved hotbar layouts, validate eligible equipment and resume normal gameplay. | Pending |
| v3-builder | MAIN | Open Q, search for an approved prop, place it, select No Collide, inspect the prop through C, verify that Dupes and Wiring are absent and clean up authorized objects. | Pending |
| v3-inventory-manager | MAIN | Open Inventory, filter items, select a stack, inspect its details, assign a shortcut, move it to another hotbar, clear the previous position and confirm the owned quantity is unchanged. | Pending |
| v3-equipment-user | MAIN | Equip a weapon and armor, receive damage, change equipment, reconnect and verify that no weapon was duplicated and no armor was restored incorrectly. | Pending |
| v3-multi-hotbar-user | MAIN | Configure three distinct layouts, switch between all three using Alt combinations, use slot zero, cycle through available shortcuts, open chat and verify that typing does not activate equipment. | Pending |
| v3-property-owner | MAIN | Inspect a property, manage authorized access, lock and unlock a door, revoke another player's access and confirm the current permissions take effect. | Pending |
| v3-staff-member | MAIN | Receive a report, open the correct case, respond, navigate history, return to the selected case and verify that revoked permissions remove access. | Pending |
| v3-framework-update | MAIN | Apply a compatible clean Sandbox framework update to an isolated candidate and verify that DarkRP's interface, gameplay adapters, input ownership and server protection still function. | Pending |
| v3-exit-1 | QA / MAIN | All inherited gamemode visual interfaces identified. | Pending |
| v3-exit-2 | QA / MAIN | All reachable inherited interfaces replaced. | Pending |
| v3-exit-3 | QA / MAIN | DarkRP-owned system scene active. | Pending |
| v3-exit-4 | QA / MAIN | No duplicate presentation components. | Pending |
| v3-exit-5 | QA / MAIN | No new Sandbox framework modifications. | Pending |
| v3-exit-6 | QA / MAIN | Existing inherited DarkRP dependencies reviewed and separated. | Pending |
| v3-exit-7 | QA / MAIN | Clean framework update rehearsal passed. | Pending |
| v3-exit-8 | QA / MAIN | Unified visual design across all menus. | Pending |
| v3-exit-9 | QA / MAIN | Shared components and navigation. | Pending |
| v3-exit-10 | QA / MAIN | Consistent Back, Close and Escape behavior. | Pending |
| v3-exit-11 | QA / MAIN | All nested screens and dialogs covered. | Pending |
| v3-exit-12 | QA / MAIN | Readable default and custom palettes. | Pending |
| v3-exit-13 | QA / MAIN | Responsive layouts verified. | Pending |
| v3-exit-14 | QA / MAIN | Keyboard, mouse and controller support verified. | Pending |
| v3-exit-15 | QA / MAIN | No clipped controls or inaccessible actions. | Pending |
| v3-exit-16 | QA / MAIN | No unnecessary player-facing technical instructions. | Pending |
| v3-exit-17 | QA / MAIN | Clean slotted inventory. | Pending |
| v3-exit-18 | QA / MAIN | Authoritative inventory browsing. | Pending |
| v3-exit-19 | QA / MAIN | Separate equipment screen. | Pending |
| v3-exit-20 | QA / MAIN | Primary, secondary, melee and armor equipment. | Pending |
| v3-exit-21 | QA / MAIN | Optional job and special gear foundation. | Pending |
| v3-exit-22 | QA / MAIN | Server-controlled equipment effects. | Pending |
| v3-exit-23 | QA / MAIN | Existing character outfits preserved. | Pending |
| v3-exit-24 | QA / MAIN | No duplicate item or equipment creation. | Pending |
| v3-exit-25 | QA / MAIN | Armor depletion preserved. | Pending |
| v3-exit-26 | QA / MAIN | Existing player-data migration verified. | Pending |
| v3-exit-27 | QA / MAIN | Three independent hotbars. | Pending |
| v3-exit-28 | QA / MAIN | Ten positions per hotbar. | Pending |
| v3-exit-29 | QA / MAIN | All thirty positions editable through Inventory. | Pending |
| v3-exit-30 | QA / MAIN | Active hotbar displayed during gameplay. | Pending |
| v3-exit-31 | QA / MAIN | Slot zero works. | Pending |
| v3-exit-32 | QA / MAIN | Alt+1, Alt+2 and Alt+3 work. | Pending |
| v3-exit-33 | QA / MAIN | Walking and construction snapping remain functional. | Pending |
| v3-exit-34 | QA / MAIN | Drag-and-drop works. | Pending |
| v3-exit-35 | QA / MAIN | Keyboard and controller rearrangement works. | Pending |
| v3-exit-36 | QA / MAIN | Cross-bar swapping works. | Pending |
| v3-exit-37 | QA / MAIN | Weapon, tool and usable-item support works. | Pending |
| v3-exit-38 | QA / MAIN | Clearing a shortcut preserves the item. | Pending |
| v3-exit-39 | QA / MAIN | Saved layouts survive reconnect and restart. | Pending |
| v3-exit-40 | QA / MAIN | Cross-device synchronization works. | Pending |
| v3-exit-41 | QA / MAIN | Custom Q workspace complete. | Pending |
| v3-exit-42 | QA / MAIN | Custom C inspector complete. | Pending |
| v3-exit-43 | QA / MAIN | Custom tool selection and configuration complete. | Pending |
| v3-exit-44 | QA / MAIN | All permitted tools verified. | Pending |
| v3-exit-45 | QA / MAIN | Prohibited tools blocked by the server. | Pending |
| v3-exit-46 | QA / MAIN | Direct selection and preset restoration verified. | Pending |
| v3-exit-47 | QA / MAIN | Duplicator restrictions verified. | Pending |
| v3-exit-48 | QA / MAIN | Prop protection and ownership preserved. | Pending |
| v3-exit-49 | QA / MAIN | Current Downtown changes preserved. | Pending |
| v3-exit-50 | QA / MAIN | Actual Tab scoreboard replaced. | Pending |
| v3-exit-51 | QA / MAIN | F4 dashboard complete. | Pending |
| v3-exit-52 | QA / MAIN | HUD fully migrated. | Pending |
| v3-exit-53 | QA / MAIN | Jobs and employment complete. | Pending |
| v3-exit-54 | QA / MAIN | Shop and payments complete. | Pending |
| v3-exit-55 | QA / MAIN | Property and vehicles complete. | Pending |
| v3-exit-56 | QA / MAIN | City and voting complete. | Pending |
| v3-exit-57 | QA / MAIN | Communication and notifications complete. | Pending |
| v3-exit-58 | QA / MAIN | Appearance complete. | Pending |
| v3-exit-59 | QA / MAIN | Reporting and moderation complete. | Pending |
| v3-exit-60 | QA / MAIN | Administration complete. | Pending |
| v3-exit-61 | QA / MAIN | Startup and loading complete. | Pending |
| v3-exit-62 | QA / MAIN | Help and onboarding complete. | Pending |
| v3-exit-63 | QA / MAIN | World-space and gameplay overlays complete. | Pending |
| v3-exit-64 | QA / MAIN | Original 33 journey records reconciled. | Pending |
| v3-exit-65 | QA / MAIN | All additional migration journeys tracked. | Pending |
| v3-exit-66 | QA / MAIN | All blocking dependencies resolved. | Pending |
| v3-exit-67 | QA / MAIN | Guarded Full passed on the current release candidate. | Pending |
| v3-exit-68 | QA / MAIN | Native client and server compilation passed with zero errors and warnings. | Pending |
| v3-exit-69 | QA / MAIN | Stylesheets validated. | Pending |
| v3-exit-70 | QA / MAIN | Existing language support preserved. | Pending |
| v3-exit-71 | QA / MAIN | Private gameplay tests passed. | Pending |
| v3-exit-72 | QA / MAIN | Multiplayer and persistence tests passed. | Pending |
| v3-exit-73 | QA / MAIN | Performance measurements reviewed. | Pending |
| v3-exit-74 | QA / MAIN | Backup and rollback verified. | Pending |
| v3-exit-75 | QA / MAIN | Installation verified against the approved candidate. | Pending |
| v3-tool-select | Server / QA | Select · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-builder | Server / QA | Builder · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-weld | Server / QA | Weld · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-rope | Server / QA | Rope · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-ball-socket | Server / QA | Ball socket · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-slider | Server / QA | Slider · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-elastic | Server / QA | Elastic · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-no-collide | Server / QA | No collide · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-remover | Server / QA | Remover · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-color | Server / QA | Color · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-material | Server / QA | Material · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-resize | Server / QA | Resize · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-light | Server / QA | Light · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-button | Server / QA | Button · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-camera | Server / QA | Camera · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-duplicator | Server / QA | Duplicator · Verify removal from Q and the wheel, rejection of direct selection and paste, and preservation of saved creations | Pending |
| v3-tool-powered-wheel | Server / QA | Powered wheel · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-motor | Server / QA | Motor · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-hydraulic | Server / QA | Hydraulic · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-muscle | Server / QA | Muscle · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-winch | Server / QA | Winch · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-hoverball | Server / QA | Hoverball · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-thruster | Server / QA | Thruster · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-balloon | Server / QA | Balloon · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-emitter | Server / QA | Emitter · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-trail | Server / QA | Trail · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-direct-spawner | Server / QA | Direct spawner · §19 selection, preset, action, placement, late permission change and duplication | Pending |
| v3-tool-unknown-mode | Server / QA | Unknown mode · §19 selection, preset, action, placement, late permission change and duplication | Pending |

## Coverage and evidence index

These tables keep the existing journey IDs linked to the planner. The steps above govern current ownership and scope.


| Surface | Player task and required states |
| --- | --- |
| Home, guide, reader, shortcuts, Downtown prompts | Reach every topic from navigation, return to origin and restore focus |
| Jobs, courier, salary, needs | Review access, select a job, see an objective, delivery outcome and reward |
| Shop, inventory, food, payments | Browse and filter, inspect capacity and quantities, review price and recipient, cancel, show receipt or refusal. Transfers remain preview only |
| Property and garage | Inspect ownership, locks, parking, passenger seats, timed access and revocation |
| Appearance | Preview clothing and tints, favorites, cancel, restore and handle refusal |
| Notices, laws, ballots, events | Read updates, register, see eligibility and submission feedback. Leave held logic untouched |
| Reports, private replies, moderation | Submit, track, claim, respond and return to the filtered case. Preserve role separation |
| HUD, scoreboard and settings | Notifications, pickups, prompts, personal status, public roster, readable colors and per-player controls |

| Coverage | Existing addon entry points | Proof required |
| --- | --- | --- |
| F4 and focus | CityHelp, CityOverlay, GuideShortcut | Open, switch destinations, back, escape, look around |
| Reading and alerts | CityReader, CityNotices, PrivateReplies | Long text, unread, expiry, recipient privacy |
| Jobs and tasks | JobPicker, CourierIndicator, DowntownServices | Select, navigate, complete, show result |
| Commerce and property | CityHelp topic panels, GameManager.Food.Client, PaymentForm | Search, select, confirm or cancel, reject stale quote |
| Garage | DrnGaragePage | Own, guest, empty, expired invite, return |
| Wardrobe | AppearanceEditor, AppearanceRecall | Change, preview, cancel, restore, refusal |
| Civic | CivicBallotPanel, CivicBallotView | Eligible, unavailable, already submitted |
| Moderation | ReportPanel, ReportDesk, StaffComposer, StaffInbox, StaffText, GameManager.StaffMessages.Client | Incoming alert, compose, cancel, claim, resolve and return |
| New addon surfaces | Theme, HUD, Scoreboard | Persistent colors across all surfaces, live roster and stable HUD |
