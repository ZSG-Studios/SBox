#if SERVER
using DarkRPNext;

// B-36 (Business-Plan §5): parcels go between NPCs. The old route to any aimed ground is closed to players; courier
// work is taken from a dispatcher and handed to its recipient (Modules/Services).
public sealed partial class GameManager
{
	internal const string CourierRouteClosedReply =
		"Courier parcels come from a dispatcher and go to a named recipient. Find a dispatcher on the city map.";

	// True when the action was the old route, which is answered here and goes no further.
	private bool RefuseOldCourierRoute( Connection caller, string action )
	{
		if ( action is not ("start" or "deliver") ) return false;
		if ( !Networking.IsHost || !ProfileReady( caller ) || !sessions.TryGetValue( caller.Id, out var session ) ) return true;
		// The same request budget as every other roleplay command.
		var now = Time.NowDouble;
		if ( now < session.NextRequest ) return true;
		session.NextRequest = now + 0.25;
		Reply( caller, CourierRouteClosedReply );
		return true;
	}
}
#endif
