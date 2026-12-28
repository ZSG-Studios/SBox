# The Rp API: groups, conventions and compatibility

Addons talk to DarkRP Next through `DarkRPNext.Api.Rp`. This page covers its shape, its naming rules and how it changes over time. The full list of entry points is the "Rp entry points" table in [Architecture.md](../Architecture.md#rp-entry-points).

## Groups

| Group | Side | What |
|---|---|---|
| `Rp.Jobs` | Server | Job occupancy, the current job |
| `Rp.Property` | Server | Property reads |
| `Rp.Economy` | Server | Balances, approved products, product registration, purchase rules |
| `Rp.Banking` | Server | Player cash and bank (read-only) |
| `Rp.Stores` | Server | Store sites added at runtime |
| `Rp.Government`, `Rp.Laws`, `Rp.CityOffice` | Server | Permits, emergencies, custody, laws, the Mayor and departments |
| `Rp.Events` | Server | Past-tense observers: job changed, salary paid, product purchased, custody changed, delivery completed, Mayor changed |
| `Rp.Settings` | Server | Server owner settings, and an addon's own settings from its `.drnsettings` ([how](../Configuration/SettingsApi.md#addon-settings)) |
| `Rp.Addons` | Server | The addon content list for staff tools |
| `Rp.CityEvents`, `Rp.Emotes`, `Rp.Clinics`, `Rp.CourierChallenges` | Server | City events, player emotes, extra clinics, courier delivery goals |
| `Rp.Ui` | Client | Open the city menu on a page; add a rail tab or a HUD element ([below](#addon-tabs-and-hud-elements)) |
| `Rp.Commands` | Both | Addon console commands: `TryRegister` on the host, `Send` from the addon's own `[ConCmd]` on the client |
| `Rp.Server` | Server | Trusted compiled modules only: registrations and rules (jobs, products, notices, custody, purchases), staff capabilities, pack order |

Notes:

- **Commands:** s&box can't add console commands at runtime. An addon keeps its own `[ConCmd("rp_pack_name")]` that calls `Rp.Commands.Send("rp_pack_name", args)`, and registers the handler on the host with `Rp.Commands.TryRegister(name, staffCapability, (caller, args) => reply, out registration, out error)`. The host checks the name, at most 8 arguments (128 characters each, 512 in total), the caller's pace and the staff capability (null: anyone) on every call, then replies privately. Dispose the registration on unload.
- **Client helpers:** the `*Actions` classes (JobActions, ShopActions and the others) and `CityGuide` are client helpers that send a request or open a page. The host checks every request.

Server groups answer only on the dedicated host, on the game thread. Elsewhere, reads answer "no" (false, empty, null, 0) and registrations fail.

## Addon tabs and HUD elements

On the client, an addon can add up to 8 pages to the city menu's rail and up to 8 small elements to the HUD:

- `Rp.Ui.TryRegisterTab(pack, id, title, icon, () => panel, out registration, out error)`: a rail entry with that title and Material icon. The shell puts your panel inside its standard page frame. Its rail id is `pack.id`, so `Rp.Ui.TryOpenPage("pack.id")` opens it.
- `Rp.Ui.TryRegisterHudElement(pack, id, HudAnchor.Top or HudAnchor.Left, () => panel, out registration, out error)`: an element after the game's own cards in the HUD's top or left stack, never over vitals, the hotbar or the crosshair. It hides with the HUD. Keep it to one card: the HUD clips it to 420 wide in the top stack and 340 in the left, 160 tall in both, and it takes no mouse input (pointer-events none).

Pack and id are lowercase letters, digits and `_`, up to 32 characters; the drn, darkrp and sandbox packs are refused. Your factory runs each time the page opens or the HUD mounts the element; if it throws, the page shows its error state and the element is skipped. Dispose the registration to remove it. A tab or element only shows things and opens pages: every action is still a request the host checks. Example: [ValetUi.cs](../../Examples/Addons/Compiled/ValetUi.cs).

## Naming

- **Verbs:**
  - `Get`, `TryGet` or `GetAll` for reads.
  - `Can`, `Is` or `Has` for yes/no checks.
  - A plain verb for a host action: `Send`, `Appoint`, `Dismiss`.
  - A few older reads are named for the value they return (`MayorAccount`, `Emergency`, `CustodySecondsLeft`, `LockdownBlocksSpawning`, `LockdownLocksCityDoors`). They keep their names; new reads use `Get` or `TryGet`.
  - `Request` for a client request the host decides on.
  - `Register` or `TryRegister` for contributions. They return an `IDisposable` handle; dispose it to withdraw.
  - `TryObserve` or `Observe` for events. These also return an `IDisposable`.
- **Typed results:**
  - Reads return records, such as `LawInfo`, `CityMayorInfo` or `AddonContentRow`.
  - Refusals are enums with English text: `DrnBusinessRefusal` with `DrnBusinessText.Reason`, and `DrnStoreRules.Reason`.
  - A free-text `error` is used only where a validator explains what is wrong with your input.
- **Events** are named in the past tense for something that has already committed: `JobChanged`, `SalaryPaid`, `ProductPurchased`, `CustodyChanged`, `DeliveryCompleted`. Observers run after the commit, in `order`, then by `listenerId`. One that throws is logged and skipped, and can't undo the change.
- **IDs** are lowercase and namespaced as `pack.name`: lowercase letters, digits and `_`, at most 32 characters per part. Use your pack's own prefix; `drn.*` belongs to the game. Claims and localization keys are `drn.*`.

## Compatibility

- **Within a major version:** public `Rp` members keep their names, parameters and meaning. Additions are new members or new optional parameters at the end. Record types may gain members, and enums may gain values, so handle unknown values.
- **Removing or changing a member:** it is marked `[Obsolete]` with the replacement named, kept for the rest of that major version, and removed only in the next. The change is listed in the release notes.
- **Groups and old names:** a member moved into a group keeps its old name too. For example, `Rp.Events.TryObserveJobChanged` and `Rp.Server.TryObserveJobChanges` both stay.
- **Saved data and IDs:** never change meaning within a major version. Retired IDs are never reused ([Versioning.md](Versioning.md)). Orphaned saved definitions are kept, not deleted.
- **Not covered:** anything `internal`, such as `DarkRPNext.Businesses`, which compiled addons reach because they build into the server. It may change with its owner; the examples are kept in step.
