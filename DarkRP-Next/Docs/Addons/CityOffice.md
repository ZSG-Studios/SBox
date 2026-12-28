# The Mayor's office (`Rp.CityOffice`)

Server code: [CityOffice.Server.cs](../../Code/Roleplay/Api/CityOffice.Server.cs). Owned by Addons. The election lives in Voting (`Modules/Voting`, Server). The budget and department records live in Business (`Modules/Business`). This class only reads who holds office and sends appointments on to Business.

Every call runs on the dedicated host's game thread. Anywhere else it answers "no Mayor" or `DrnBusinessRefusal.Unavailable`. Check `IsMayor` again right before every action: a term can end between two frames.

## Reading the office

| Call | Result |
| --- | --- |
| `Rp.CityOffice.MayorAccount(scene)` | The Mayor's SteamID64, or 0 with no Mayor or after the term ends |
| `Rp.CityOffice.TryGetMayor(scene, out CityMayorInfo mayor)` | `Account`, `Name` (empty when offline) and `TermSecondsLeft`; false with no Mayor |
| `Rp.CityOffice.IsMayor(connection)` | True when that connected player is the Mayor now |
| `Rp.CityOffice.ObserveMayor((previous, current) => ...)` | Called once per change: an election, the end of a term, or the Mayor leaving. Either value may be 0. Dispose the handle on unload |

With no Mayor, the city runs on the server owner's default budget (`CityBudgetPolicy`).

## Department heads

A department is a city-owned business that isn't a store: Hospital, EMS, Police and city services. The Mayor heads each one through its rank 0 role (CEO, Chief, Chief of Police) and can appoint one player to that role as well. City Hall is the exception: its rank 0 role is the Mayor, so it takes no appointed head.

| Call | Result |
| --- | --- |
| `Rp.CityOffice.GetDepartments(scene)` | `CityDepartmentInfo(BusinessId, Name, HeadRoleId, HeadRoleName, Head, HeadName)` for every city-owned business that isn't a store. `Head` is 0 and `HeadName` empty with no appointed head |
| `Rp.CityOffice.Appoint(mayor, businessId, target)` | `DrnBusinessRefusal`: `NotMayor` (not in office now), `NotOnline` (disconnected, or profile not ready), `NotAllowedType` (a store, a player-owned business or City Hall), `AlreadyEmployed` (the target is the Mayor or at the membership cap). A department member is promoted; a sitting head is replaced and taken off duty |
| `Rp.CityOffice.Dismiss(mayor, businessId)` | `DrnBusinessRefusal`: `NotMember` when there is no head. The head goes off duty and the department goes back to the Mayor alone |

Rules (Business, [CityAppointments.Server.cs](../../Code/Roleplay/Modules/Business/Server/CityAppointments.Server.cs)):
- The Mayor keeps the rank 0 role while a head is appointed.
- The head is stored on the business record. They stay through a new Mayor and a server restart until a Mayor dismisses them; a Mayor can't Fire a head, only Dismiss.
- Only the Mayor sets the head role's wage. The Mayor is never paid a department wage, and nobody can withdraw from a city-owned account.
- Every appointment and dismissal is logged in the business log.

Business registers its `ICityAppointments` with `Rp.CityOffice.SetAppointments` when its records load. Before that, `GetDepartments` is empty and both actions answer `Unavailable`. Show refusals to players with `DrnBusinessText.Reason`.

Players use `RequestCityAppoint(id, player, request)` and `RequestCityDismiss(id, request)` from the City budget page (UI City). Both call this class, so the Mayor check lives in one place, and both answer `BusinessResultReply`. Department heads appear on `CityPayReply` rows (`IsHead`, `Head`, `HeadName`).

## Example

```csharp
using DarkRPNext.Api;

IDisposable watch = Rp.CityOffice.ObserveMayor( ( previous, current ) =>
	Log.Info( current == 0 ? "The city has no Mayor." : $"New Mayor: {current}" ) );

// Later, from a host-validated action:
if ( Rp.CityOffice.IsMayor( caller ) )
{
	var refusal = Rp.CityOffice.Appoint( caller, "drn.hospital", target );
	if ( refusal != DrnBusinessRefusal.None ) Log.Info( DrnBusinessText.Reason( refusal ) );
}

watch.Dispose();
```
