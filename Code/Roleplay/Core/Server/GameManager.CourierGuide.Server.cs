using DarkRPNext;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal Guid ShownRoute;
	}

	private readonly CourierGuideConfig courierGuide = new();
	private bool courierGuideLoaded;
	private bool showCourierGuide;
	private long courierRevision;
	private double nextGuideCheck;

	partial void PublishCourierGuide( Connection owner )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		var route = session.Route;
		if ( !route.Active && session.ShownRoute == Guid.Empty ) return;
		if ( !courierGuideLoaded )
		{
			courierGuideLoaded = true;
			showCourierGuide = courierGuide.TryReload( out _ ) && courierGuide.ShowDestination;
		}
		if ( !showCourierGuide || !sessions.TryGetValue( owner.Id, out var current ) || current != session ) return;

		var ticket = route.Active ? route.Ticket : Guid.Empty;
		if ( ticket == session.ShownRoute ) return;
		session.ShownRoute = ticket;
		using ( Rpc.FilterInclude( owner ) )
			ReceiveCourierGuide( owner.Id, ticket, ++courierRevision, route.Active ? route.Destination : default );
	}

	// A policy change can cancel a route without a command reply.
	private void ClearRetiredCourierGuides()
	{
		if ( !showCourierGuide || !Networking.IsHost || !OwnsActiveScene() || Time.NowDouble < nextGuideCheck ) return;
		nextGuideCheck = Time.NowDouble + 1;
		foreach ( var session in sessions.Values )
			if ( session.ShownRoute != Guid.Empty && !session.Route.Active )
				PublishCourierGuide( session.Owner );
	}
}
