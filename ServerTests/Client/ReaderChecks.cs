using DarkRPNext.Client;
using Sandbox.UI;

public sealed partial class GameManager
{
	internal void DeliverVenue() => ReceiveReader( Connection.Local.Id, Guid.NewGuid(), "", "Lieu de rendez-vous", "Quai" );

	internal static void CheckCourierDestination( Action<bool,string> check )
	{
		Game.ActiveScene = new();
		var manager = Current = new();
		var owner = Connection.Local = new( 705 );
		Connection.All = [owner];
		var ticket = Guid.NewGuid();
		var point = new Vector3( 401, 20, 8 );
		bool Hidden() => !DarkRPNext.Api.CourierActions.TryGetDestination( out var value ) && value == default
			&& !DarkRPNext.Api.CourierActions.TryGetDistance( out var absent ) && absent == 0;
		bool Visible() => TryGetCourierDestination( out var value ) && value == point;
		void Reply( Guid token ) => manager.ReceiveRoleplay( owner.Id, token, "Route status" );
		void Guide( Guid token, long revision ) => manager.ReceiveCourierGuide( owner.Id, token, revision, point );

		Guide( ticket, 10 );
		check( Hidden() && manager.localTicket == Guid.Empty, "guide cannot establish its own local ticket" );
		Reply( ticket );
		manager.ReceiveCourierGuide( Guid.NewGuid(), ticket, 11, point );
		manager.ReceiveCourierGuide( owner.Id, ticket, 12, new( float.NaN, 0, 0 ) );
		Guide( Guid.NewGuid(), 13 );
		check( Hidden() && manager.localTicket == ticket, "foreign, invalid and mismatched guide updates ignored" );
		Guide( ticket, 1 );
		check( Visible() && DarkRPNext.Api.CourierActions.TryGetDestination( out var value ) && value == point,
			"current private route is visible to the local SDK" );
		Player.Local = new Player { Owner = owner, GameObject = new( true, "courier" ) };
		var beforeBearing = Requests.Count;
		bool Distance( int expected ) => DarkRPNext.Api.CourierActions.TryGetDistance( out var units ) && units == expected;
		Player.Local.WorldPosition = point;
		check( Distance( 0 ), "coincident active destination is valid zero distance" );
		Player.Local.WorldPosition = new( point.X + 3, point.Y + 4, point.Z );
		check( Distance( 5 ), "integral distance stays exact" );
		Player.Local.WorldPosition = new( point.X + 3, point.Y + 4, point.Z + 1 );
		check( Distance( 6 ), "fractional 3D distance rounds upward" );
		foreach ( var x in new[] { float.NaN, (float)int.MaxValue } )
		{
			Player.Local.WorldPosition = new( x + point.X, point.Y, point.Z );
			check( !DarkRPNext.Api.CourierActions.TryGetDistance( out var units ) && units == 0,
				"invalid or unrepresentable distance clears output" );
		}
		foreach ( var (north, east, expected) in new[] { (8,0,"N"), (8,8,"NE"), (0,8,"E"), (-8,8,"SE"),
			(-8,0,"S"), (-8,-8,"SW"), (0,-8,"W"), (8,-8,"NW") } )
		{
			Player.Local.WorldPosition = new( point.X - north, point.Y + east, point.Z );
			check( DarkRPNext.Api.CourierActions.TryGetBearing( out var actual ) && actual == expected,
				"world-space Courier bearing " + expected );
		}
		foreach ( var offset in new[] { 0f, 1f, float.NaN } )
		{
			Player.Local.WorldPosition = new( point.X + offset, point.Y, point.Z + 100 );
			check( !DarkRPNext.Api.CourierActions.TryGetBearing( out var absent ) && absent == null,
				"vertical separation cannot give a coincident, near or invalid drop a direction" );
		}
		check( Requests.Count == beforeBearing, "bearing reads send no commands" );
		// Retired (D-29, HUD aec6c8c3): the CourierIndicator HUD hint (distance and bearing caption in en and fr, its passive
		// scoped label, displaced and restored canvases, hidden HUD or hints, rejoin and teardown clearing the label). The
		// dispatcher and recipient NPCs replace it (Services fc8693cf). The private route state below stays checked.
		var language = Game.Language;
		try
		{
			Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
			PrivateReplies.CheckLayout3154( check );
			Game.Language = language;
			Player.Local.WorldPosition = default;
			manager.ReceiveCourierGuide( owner.Id, Guid.Empty, 2, default );
			Guide( ticket, 1 );
			check( Hidden(), "cleared guide refuses late active revision" );
			Guide( ticket, 3 );
			check( Visible(), "new revision can display an active route" );
			var fresh = Guid.NewGuid();
			Reply( fresh );
			check( Hidden(), "ticket change hides old destination before the next guide update" );
			Guide( fresh, 4 );
			check( Visible(), "current ticket restores only its own route" );
			Connection.Local = new( 705 ) { Id = owner.Id };
			Connection.All = [Connection.Local];
			Player.Local = new Player { Owner = Connection.Local, GameObject = new( true, "rejoined" ) };
			check( Hidden(), "same-ID rejoin cannot inherit old destination" );
			Guide( fresh, 5 );
			check( Hidden() && manager.localTicket == Guid.Empty, "delayed route cannot rebind a replaced owner" );
			var next = Guid.NewGuid();
			Reply( next );
			Guide( next, 6 );
			check( Visible(), "replacement receives a new private route" );
			Game.ActiveScene.IsDestroyed = true;
			check( Hidden(), "scene teardown exposes no coordinates" );
		}
		finally
		{
			Game.Language = language;
			Player.Local = null;
		}
	}


	// 7971cef deleted CityReader (9dca51c had stopped it opening). Retired: every CityReader overlay check (scroll and
	// position, dismissal, focus, reentry, interrupted audiences, localized reader hints). Reader replies (rp bulletin,
	// event, eventvenue, emotes; the City page's Bulletin and Event cards) land in PrivateReplies instead.
	internal static void CheckReader( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new();
		var manager = Current = new();
		var local = Connection.Local = new( 701 );
		Connection.All = [local];
		var logs = Log.Messages.Count;
		var sends = Requests.Count;
		manager.ReceiveReader( Guid.NewGuid(), Guid.NewGuid(), "", "Board", "not yours" );
		check( manager.privateReplies == null && scene.Replies == null, "a reader reply for another recipient is ignored" );
		manager.ReceiveReader( local.Id, Guid.NewGuid(), "", "City bulletin", "Market open." );
		check( scene.Replies != null && scene.Replies == manager.privateReplies
			&& manager.privateReplies.Entries.Single().Text == "City bulletin\nMarket open."
			&& Log.Messages.Count == logs && Requests.Count == sends,
			"a reader reply lands in private replies as heading and body without a log or command" );
		manager.privateReplies.ForceDestroy();
	}
}
