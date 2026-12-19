using DarkRPNext;
using DarkRPNext.Api;
using Sandbox.UI;

internal static class FeedbackChecks
{
	internal static void Run( Action<bool, string> check )
	{
		const PropAction locks = PropAction.AxisLocks;
		const PropAction collisions = PropAction.Collisions;
		var scene = Game.ActiveScene = new Scene();
		var host = new PropProtection( scene );
		var owner = new Connection( 90001 );
		var guest = new Connection( 90002 );
		var other = new Connection( 90003 );
		var admin = new Connection( 90004 ) { IsHost = true };
		Connection.All.AddRange( [owner, guest, other, admin] );
		var target = new GameObject { Scene = scene };
		host.TrackSpawn( target, owner );
		var settings = RpConfig.Current;
		settings.PropShareSeconds = 5;
		settings.MaxPropRecipients = 1;
		RealTime.NowDouble = 500;
		Notices.Sent.Clear();

		void Expect( string text )
		{
			check( Notices.Sent.Count == 1 && Notices.Sent[0].Target == owner && Notices.Sent[0].Text == text,
				$"one private owner reply for {text}" );
			Notices.Sent.Clear();
		}
		void Change( Connection recipient, bool allow = true, PropAction action = locks ) =>
			host.InspectShare( owner, target, recipient.Id, action, allow );

		Change( guest );
		Expect( "Axis lock access granted for 5 seconds." );
		RealTime.NowDouble += 3;
		Change( guest );
		Expect( "Axis lock access renewed for 5 seconds." );
		Change( guest, true, collisions );
		Expect( "Collision access granted for 5 seconds." );
		Change( other );
		Expect( "Recipient limit reached (1). Revoke access or wait for a share to expire." );
		check( !Rp.Props.Can( other, target, locks ), "full quota did not grant" );

		foreach ( var stranger in new[] { guest, other, admin } )
		{
			host.InspectShare( stranger, target, guest.Id, locks, false );
			host.InspectRevokeAll( stranger, target );
			check( Notices.Sent.Count == 0 && Rp.Props.Can( guest, target, locks ), "non-owner receives nothing and cannot revoke" );
		}

		Change( guest, false, collisions );
		Expect( "Collision access revoked." );
		check( !Rp.Props.Can( guest, target, collisions ) && Rp.Props.Can( guest, target, locks ), "independent revocation" );
		RealTime.NowDouble = 508;
		Change( guest, false );
		Expect( "Axis lock access was already inactive." );
		Change( guest );
		Expect( "Axis lock access granted for 5 seconds." );
		host.InspectRevokeAll( owner, target );
		Expect( "All shared access to this prop revoked." );
		check( !Rp.Props.Can( guest, target, locks ), "bulk revoke applied" );

		settings.MaxPropRecipients = 0;
		Change( guest );
		Expect( "Prop sharing is disabled on this server." );
		settings.MaxPropRecipients = 1;
		Change( guest, true, PropAction.Delete );
		Expect( "Sharing could not be changed for this prop." );
		host.InspectShare( owner, target, Guid.NewGuid(), locks, true );
		Expect( "That player is offline. Reopen the prop menu to refresh the list." );
		check( !Rp.Props.Can( guest, target, locks ), "failed changes have no effect" );

		target.PendingDestruction = true;
		Change( guest );
		host.InspectRevokeAll( owner, target );
		target.PendingDestruction = false;
		Game.ActiveScene = new Scene();
		Change( guest );
		Game.ActiveScene = scene;
		RpConfig.Loaded = false;
		Change( guest );
		RpConfig.Loaded = true;
		check( Notices.Sent.Count == 0 && !Rp.Props.Can( guest, target, locks ), "queued destruction, stale scene and missing config stay silent" );

		// Replace the inspected component with a fresh policy for the same owner during lookup.
		Connection.OnLookup = id =>
		{
			if ( id != guest.Id ) return;
			Connection.OnLookup = null;
			target.Item = null;
			host.TrackSpawn( target, owner );
		};
		Change( guest );
		check( Notices.Sent.Count == 0 && !Rp.Props.Can( guest, target, locks ), "replacement policy receives neither grant nor stale reply" );

		Connection.OnLookup = id =>
		{
			if ( id != guest.Id ) return;
			Connection.OnLookup = null;
			Connection.All.Remove( owner );
		};
		Change( guest );
		check( Notices.Sent.Count == 0 && !Rp.Props.Can( guest, target, locks ), "disconnect during lookup suppresses failure reply" );
		Connection.All.Add( owner );
		settings.PropShareSeconds = 1;
		Change( guest );
		Expect( "Axis lock access granted for 1 second." );
		check( Rp.Props.SetGrant( owner, target, guest, locks, false ) && Notices.Sent.Count == 0, "public API remains silent" );
		Rp.Props.MarkPaid( target );
		Change( guest );
		Expect( "Sharing could not be changed for this prop." );
		settings.PropShareSeconds = 600;
		settings.MaxPropRecipients = 8;
	}
}
