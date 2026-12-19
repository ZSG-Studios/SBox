# Read door action availability

Compile [DoorActions.Server.cs](DoorActions.Server.cs) alongside a trusted server caller with the [property API](../../../Code/Roleplay/Api/Property.Server.cs). Keep the server suffix. The example has no startup hook or commands.

On the dedicated game thread, obtain the current connection from the host and the exact marked door object from the current interaction. Read both hints for this request.

```csharp
var hints = CityExamples.DoorActions.Read( actor, door );
bool showUse = hints.Use;
bool showLock = hints.Lock;
```

| Current access on a resolved door | Use | Lock |
| --- | --- | --- |
| Use only | true | false |
| Lock only | false | true |
| Owner or both rights | true | true |
| Neither right | false | false |
| Disconnected actor, missing marker or door from another scene | false | false |

For an offline [Clock Lane](../PropertyGroups.md#two-buyers-and-revocation) rehearsal, observe the peer at the loft stair with use only. Expect the same pair when reading the balcony separately. After disconnect, the old connection should return two false values. If only lock remains on reconnect, read again with the new connection and expect only Lock. After revocation, expect neither.

Treat false as unavailable. The two booleans cannot distinguish denied access from an unresolved title or unavailable host. They describe permissions, not physical door state. The calls are separate reads. Discard the results after presenting the hints, reacquire both inputs on each request and let the host validate any action independently.

## Ask about your own rights from a client menu

Compile this snippet separately in the client. Call `AddMyRightsButton` once per fresh menu and bind the supplied action to the button click. Opening or redrawing the menu sends no query.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class DoorMenu
{
	public static void AddMyRightsButton( Action<string, Action> addButton ) =>
		addButton( "My rights", () => PropertyActions.TryRequestMyRights() );
}
#endif
```

Aim at a marked door and click **My rights** once. The host checks the current target and policy before replying privately about your own Use and Lock rights. The owner’s full access list is a separate request. A false return means the local session was unavailable. A true return means the client attempted the request. Never infer permission from the return value.
