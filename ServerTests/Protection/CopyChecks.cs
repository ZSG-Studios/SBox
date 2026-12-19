using DarkRPNext;
using DarkRPNext.Api;

internal static class CopyChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var host = new PropProtection( scene );
		var actor = new Connection( 80 );
		var other = new Connection( 81 );
		Connection.All.AddRange( [actor, other] );
		GameObject Spawn( Connection owner )
		{
			var go = new GameObject { Scene = scene };
			go.SetParent( scene );
			host.TrackSpawn( go, owner );
			return go;
		}

		var a = Spawn( actor );
		var b = Spawn( actor );
		var c = Spawn( actor );
		var foreign = Spawn( other );
		var link = new ManualLink { Body = b, GameObject = a };
		a.Components.Add( link );
		b.Components.Add( new ManualLink { Body = a, GameObject = b } );
		var first = PropCopy.Select( scene, actor, a, null );
		check( first != null && first.Objects.SequenceEqual( new[] { a, b } ), "cycle copied once" );
		check( PropCopy.Select( scene, other, a, null ) == null, "foreign source" );

		var joint = new Joint { Object1 = b, Object2 = foreign };
		var body = new Rigidbody { GameObject = b };
		b.Components.Add( body );
		body.Joints.Add( joint );
		check( PropCopy.Select( scene, actor, a, null ) == null, "foreign joint behind manual link" );
		check( PropCopy.Select( scene, actor, c, first ) == null, "recheck old links on additive selection" );
		check( first.Objects.SequenceEqual( new[] { a, b } ), "rejection preserves prior selection" );
		body.Joints.Clear();

		link.Body = foreign;
		check( Rp.Props.SetGrant( other, foreign, actor, PropAction.AxisLocks, true )
			&& Rp.Props.Can( actor, foreign, PropAction.AxisLocks ), "inspector grant active" );
		check( !Rp.Props.SetGrant( other, foreign, actor, PropAction.Duplicate, true )
			&& PropCopy.Select( scene, actor, a, null ) == null, "inspector grant cannot authorize copying" );
		check( Rp.Props.SetGrant( other, foreign, actor, PropAction.AxisLocks, false )
			&& !Rp.Props.Can( actor, foreign, PropAction.AxisLocks )
			&& PropCopy.Select( scene, actor, a, null ) == null, "revoked grant remains denied" );

		actor.IsHost = true;
		var elevated = PropCopy.Select( scene, actor, a, null );
		actor.IsHost = false;
		check( elevated != null && !PropCopy.Allowed( scene, actor, elevated ), "override lost before publication" );
		link.Body = b;
		foreign.SetParent( b );
		check( PropCopy.Select( scene, actor, a, null ) == null, "mixed descendant" );
		foreign.SetParent( scene );
		var additive = PropCopy.Select( scene, actor, c, first );
		check( additive?.Objects.Count == 3, "clean additive retry" );
		check( Rp.Props.MarkPaid( b ) && !PropCopy.Allowed( scene, actor, additive )
			&& PropCopy.Select( scene, actor, a, null ) == null, "payment protects linked object between steps" );

		// The paste's spawn-context recheck (DuplicatorSpawner.IsSpawnContextValid) is upstream Sandbox's own since the
		// restore; only PropCopy's side is checked here.
		var selected = PropCopy.Select( scene, actor, c, null );
		check( selected != null, "initial actor" );
		Game.ActiveScene = new Scene();
		check( !PropCopy.Allowed( scene, actor, selected ), "scene changed before publication" );
		Game.ActiveScene = scene;
		Connection.All.Remove( actor );
		check( !PropCopy.Allowed( scene, actor, selected ), "disconnect before undo or publication" );
		var next = new Connection( actor.SteamId );
		Connection.All.Add( next );
		check( PropCopy.Select( scene, actor, c, null ) == null, "reconnect cannot resume stale request" );
		check( PropCopy.Select( scene, next, c, null ) != null, "fresh request after reconnect" );
	}
}
