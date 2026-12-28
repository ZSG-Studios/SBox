using DarkRPNext;

static class StaffChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var system = new BuildLedger( scene );
		var staff = new DrnPropStaff( scene );
		Global.IConnectionEvents events = system;
		Connection Join( long account )
		{
			var actor = new Connection( account );
			Connection.All.Add( actor );
			events.OnPlayerJoined( new PlayerData { Owner = actor } );
			return actor;
		}
		void Leave( Connection actor )
		{
			events.OnPlayerLeft( new PlayerData { Owner = actor } );
			Connection.All.Remove( actor );
		}
		GameObject Object() { var go = new GameObject { Scene = scene }; go.SetParent( scene ); return go; }
		GameObject Spawn( Connection actor ) { var go = Object(); system.TrackSpawn( go, actor ); return go; }
		T Attach<T>( GameObject go, T component ) where T : Component
		{
			component.GameObject = go;
			go.Components.Add( component );
			return component;
		}

		var owner = Join( 801 );
		var admin = Join( 802 );
		var next = Join( 803 );
		var plain = Join( 804 );
		Permissions.Admins.Add( 802 );
		StaffAudit.Rows.Clear();
		DrnParties.Grants.Clear();

		// Object classes, decided by the root.
		var world = Object(); world.Tags.Add( "world" );
		var pawn = Object(); pawn.Tags.Add( "player" );
		var door = Object(); Attach( door, new PropertyDoorMarker() );
		var fixture = Object(); fixture.Tags.Add( "drn_city" );
		var host = Object(); host.Item = new Ownable { GameObject = host };
		var loose = Object();
		var build = Spawn( owner );
		var part = Object(); part.SetParent( build );
		check( system.Classify( null ) == DrnPropClass.Unowned && system.Classify( loose ) == DrnPropClass.Unowned, "class: nothing owns it" );
		check( system.Classify( world ) == DrnPropClass.World && system.Classify( pawn ) == DrnPropClass.Player
			&& system.Classify( door ) == DrnPropClass.Property, "class: world, player and property" );
		check( system.Classify( fixture ) == DrnPropClass.Server, "class: city fixture" );
		check( system.Classify( host ) == DrnPropClass.Untracked, "class: owned outside the ledger" );
		check( system.Classify( build ) == DrnPropClass.Individual && system.Classify( part ) == DrnPropClass.Individual, "class: a player's build and its parts" );
		DrnParties.Grants.Add( (801, 804) );
		check( system.Classify( build ) == DrnPropClass.Shared, "class: shared once the owner grants someone here" );
		DrnParties.Grants.Clear();

		// Admin reach into someone else's build is logged; everyone else's is not.
		DrnPropGrants.Used( plain, build, "Delete" );
		DrnPropGrants.Used( owner, build, "Delete" );
		DrnPropGrants.Used( admin, loose, "Delete" );
		check( StaffAudit.Rows.Count == 0, "override: no row for players, owners or unowned objects" );
		DrnPropGrants.Used( admin, part, "Delete" );
		DrnPropGrants.Used( admin, build, "Delete" );
		check( StaffAudit.Rows.Count == 1 && StaffAudit.Rows[0] is { Action: "prop.override", Detail: "Delete", Ok: true } row && row.Actor == admin
			&& row.Target.Contains( "801" ), "override: one row per admin, build and action" );
		DrnPropGrants.Used( admin, build, "Physgun" );
		RealTime.NowDouble += 61;
		DrnPropGrants.Used( admin, build, "Delete" );
		check( StaffAudit.Rows.Count == 3, "override: another action, or a minute later, logs again" );

		// The staff command: who may run it, and what it moves.
		StaffAudit.Rows.Clear();
		DrnPropStaff.Look = build;
		DrnPropStaff.ReassignCommand( plain, "803" );
		check( system.OwnerAccount( build ) == 801 && StaffAudit.Rows is [{ Ok: false, Detail: "not staff" }], "reassign: players are refused and logged" );
		DrnPropStaff.ReassignCommand( admin, "999" );
		check( system.OwnerAccount( build ) == 801 && StaffAudit.Rows[^1].Ok == false, "reassign: unknown recipient changes nothing" );
		foreach ( var go in new[] { world, pawn, door, fixture, host, loose } )
			check( system.Reassign( go, next, out _ ) == 0, "reassign: only a player's build moves" );
		check( system.LiveRoots( 801 ) == 1, "reassign: counted under the builder first" );
		DrnPropStaff.ReassignCommand( admin, "803" );
		check( system.OwnerAccount( build ) == 803 && build.Item.Owner == next && StaffAudit.Rows[^1].Ok, "reassign: the build moves and is logged" );
		check( system.MayHandle( build, next ) && !system.MayHandle( build, owner ), "reassign: the old owner loses it" );
		check( system.AttributedTo( build, 803 ) && !system.AttributedTo( build, 801 ), "reassign: undo and cleanup follow the new owner" );
		check( system.LiveRoots( 801 ) == 0 && system.LiveRoots( 803 ) == 1, "reassign: the prop count moves with it" );
		check( system.Reassign( build, next, out _ ) == 0, "reassign: already theirs" );

		// Paid builds stay paid.
		var paid = Spawn( owner );
		system.MarkPaid( paid );
		check( system.Reassign( paid, next, out var before ) == 1 && before == 801 && system.IsPaid( paid ), "reassign: a bought build stays bought" );

		// A departed owner's build is classed as such, and staff can hand it on, unfrozen.
		var parked = Spawn( owner );
		var body = Attach( parked, new Rigidbody() );
		Leave( owner );
		check( system.Classify( parked ) == DrnPropClass.Disconnected && !body.MotionEnabled, "class: owner away, build frozen" );
		check( system.Reassign( parked, next, out _ ) == 1 && body.MotionEnabled && system.Classify( parked ) == DrnPropClass.Individual,
			"reassign: a departed owner's build comes back to life under the new one" );
		RealTime.NowDouble += 1000;
		system.Tick();
		check( !parked.Destroyed, "reassign: the old owner's grace time no longer removes it" );

		Permissions.Admins.Clear();
		DrnPropStaff.Look = null;
		BuildLedger.IsCity = null;
		BuildLedger.SharesWithSomeone = null;
		DrnPropGrants.Used = null;
	}
}

// Doubles for what DrnPropStaff reaches outside the ledger. Its aim trace (DrnPropStaff.Aim.Server.cs) needs the engine.
namespace DarkRPNext
{
	internal sealed partial class DrnPropStaff
	{
		internal static GameObject Look;
		private static GameObject Aimed( Connection caller, Scene scene ) => Look;
	}
	internal static class DrnCityLock { internal static bool IsCity( GameObject go ) => go.Tags.Has( "drn_city" ); }
	internal static class DrnPropGrants { internal static Action<Connection, GameObject, string> Used { get; set; } }
	internal static class StaffAudit
	{
		internal readonly record struct Row( Connection Actor, string Action, string Target, string Detail, bool Ok );
		internal static readonly List<Row> Rows = new();
		internal static void Write( Connection actor, string action, string target, string detail, bool ok ) => Rows.Add( new( actor, action, target, detail, ok ) );
	}
	[Flags] internal enum DrnPartyPermission { None = 0, Physgun = 1 }
	internal static class DrnParties
	{
		internal static readonly HashSet<(long, long)> Grants = new();
		internal static DrnPartyPermission Given( long owner, long actor ) => Grants.Contains( (owner, actor) ) ? DrnPartyPermission.Physgun : DrnPartyPermission.None;
	}
}
