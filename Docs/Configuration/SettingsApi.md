# Read active settings from server source

Use `DarkRPNext.Api.Rp.Settings` in trusted compiled `*.Server.cs` code on the game thread. These calls never load, create, reread or change a file. They expose the effective [operator and map settings](README.md#map-selection-and-overrides). Separate policies, role assignments and approvals stay outside this API.

| Member | When a map has validated settings | When unavailable |
| --- | --- | --- |
| `Rp.Settings.Current` | Immutable `DarkRPNext.RpSettings` | `null` |
| `Rp.Settings.TryGetModule(name, out enabled)` | Returns true for a known switch, including one set to false | Returns false and sets enabled to false |
| `Rp.Settings.GetModules()` | Detached read-only list of name and Boolean pairs in ordinal name order | Empty list |

Before a map is selected, even a successful operator-only load leaves this API unavailable. An invalid map ID or failed change to a new map also leaves it unavailable. A failed same-map reload keeps the last good snapshot. A successful reload replaces it. Previously captured settings and lists keep their original values. Reacquire them after a delay, map change or reload.

## Inspect one snapshot

Capture once for related decisions. With a snapshot present, a false lookup result means the name is unknown. Names are case-insensitive. The older `Enabled(name)` method returns false for both unknown and disabled names.

```csharp
using DarkRPNext.Api;

internal static class BuildingSummary
{
    internal static string Describe( string module )
    {
        var settings = Rp.Settings.Current;
        if ( settings is null ) return "Settings unavailable";
        if ( !settings.TryGetModule( module, out var enabled ) ) return "Unknown module";
        if ( !enabled ) return "Disabled";
        return $"Enabled. Map prop cap {settings.MaxProps}";
    }
}
```

## Read individual switches or list them

```csharp
using DarkRPNext.Api;
using System.Collections.Generic;

internal static class ModuleDirectory
{
    internal static bool VotingEnabled() =>
        Rp.Settings.TryGetModule( "Voting", out var enabled ) && enabled;

    internal static IReadOnlyList<KeyValuePair<string, bool>> Capture() =>
        Rp.Settings.GetModules();
}
```

Each static call observes the settings current at that call. Use `settings.GetModules()` on a captured snapshot when the list must match other values. A switch describes configuration only. Check current permissions, feature dependencies and service availability separately. Keep operator data on the server.

## Verification

Select a map with `{"Modules":{"Building":false}}`. Expect `building` to resolve to a known disabled switch and `Missing` to be unknown. Retain the list, enable Building and reload. The new list must show the change while the retained one stays disabled. Reject an invalid map selection and expect the unavailable results above.

## Addon settings

An addon declares its own settings in one `.drnsettings` resource (`AddonSettingsResource`) and reads their effective values through `Rp.Settings`. Server owners override them under `Addons.<pack>.<key>` in `darkrp/settings.json` or a map file ([operator docs](README.md#addon-settings)). The order is: the addon's default, then the operator file, then the map file.

| Resource field | Meaning |
| --- | --- |
| `SchemaVersion` | `1` |
| `Pack` | The addon's lowercase id, for example `harbor`. Not `drn`, `darkrp` or `sandbox`. One resource per pack: if two mounted addons declare the same pack, neither is used. |
| `Settings` | Up to 64 entries: `Key` (lowercase id), `Kind` (`Bool`, `Int` or `Text`), and `DefaultBool`, `DefaultInt` with `Min`..`Max`, or `DefaultText` (one line, up to 256 characters). |

An invalid resource is ignored whole and the host log says why.

| Member | Returns |
| --- | --- |
| `Rp.Settings.TryGetAddonBool(pack, key, out value)` | `false` when settings are unavailable or the pack doesn't declare a `Bool` named `key` |
| `Rp.Settings.TryGetAddonInt(pack, key, out value)` | The same for `Int`; the value is always within the declared `Min`..`Max` |
| `Rp.Settings.TryGetAddonText(pack, key, out value)` | The same for `Text` |
| `Rp.Settings.GetAddonSettings()` | Every declared setting with its effective `Value` and `Source` (`Addon`, `Operator` or `Map`) |

```csharp
using DarkRPNext.Api;

internal static class HarborFees
{
    internal static int DockFee() => Rp.Settings.TryGetAddonInt( "harbor", "dock_fee", out var fee ) ? fee : 10;
}
```

Addon settings are read-only to addons and never change a core setting. Reacquire values after a reload or map change, as for other settings.
