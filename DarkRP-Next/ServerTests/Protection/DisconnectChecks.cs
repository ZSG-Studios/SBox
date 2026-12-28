using DarkRPNext;

static class DisconnectChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var system = new BuildLedger( scene );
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
		T Attach<T>( GameObject go, T component ) where T : Component
		{
			component.GameObject = go;
			go.Components.Add( component );
			return component;
		}
		var owner = Join( 701 );
		var thief = Join( 700 );
		var lent = new GameObject { Scene = scene };
		lent.SetParent( scene );
		system.TrackSpawn( lent, owner );
		check( system.MayHandle( lent, owner ) && !system.MayHandle( lent, thief ), $"only the builder may pick up a build (enabled {BuildLedger.Enabled}, account {system.OwnerAccount( lent )}, open {lent.HasAccess( thief )})" );
		Helpers.Grants.Add( (thief.Id, lent) );
		check( system.MayHandle( lent, thief ), "a grant the tools honour also covers picking up" );
		Helpers.Grants.Clear();
		check( system.MayHandle( new GameObject { Scene = scene }, thief ) && system.MayHandle( lent, Connection.Host ),
			"untracked objects and the host keep Sandbox's behaviour" );
		Leave( owner );
		check( lent.Item.Owner == Connection.Host && !lent.HasAccess( thief ) && !system.MayHandle( lent, thief ),
			"a departed builder's objects are not up for grabs" );
		owner = Join( 701 );
		check( lent.Item.Owner == owner && system.MayHandle( lent, owner ) && !system.MayHandle( lent, thief ),
			"the builder gets them back on return" );
		var car = new GameObject { Scene = scene };
		car.SetParent( scene );
		car.Item = new Ownable { GameObject = car, Owner = owner };
		check( system.MayHandle( car, owner ) && !system.MayHandle( car, thief ), "an owned object the ledger never saw is still its owner\x27s" );
		BuildLedger.OwnedUnrecorded = actor => actor == car.Item.Owner ? [car.Item] : [];
		Leave( owner );
		check( car.Item.Owner == Connection.Host && !car.HasAccess( thief ) && !system.MayHandle( car, thief ), "it is held by the city while its owner is away" );
		owner = Join( 701 );
		check( car.Item.Owner == owner && system.MayHandle( car, owner ) && !system.MayHandle( car, thief ), "and handed back on return under a new connection" );
		check( system.HeldForAnother( lent, 1 ) && !system.HeldForAnother( lent, 701 ) && !system.HeldForAnother( new GameObject { Scene = scene }, 1 ),
			"a clean-up leaves what is held for another account" );
		BuildLedger.OwnedUnrecorded = null;
		car.Destroy();
		Leave( thief );
		lent.Destroy();
		Rigidbody Build()
		{
			var go = new GameObject { Scene = scene };
			go.SetParent( scene );
			system.TrackSpawn( go, owner );
			return Attach( go, new Rigidbody() );
		}

		var moving = Build();
		var parked = Attach( moving.GameObject, new Rigidbody { MotionEnabled = false } );
		var disabled = Attach( moving.GameObject, new Rigidbody { Active = false } );
		var changed = Build();
		var paid = Build();
		var replaced = Build();
		var moved = Build();
		var door = Build();
		Attach( door.GameObject, new PropertyDoorMarker() );
		var anchored = Build();
		Attach( anchored.GameObject, new Joint { AnchorBody = anchored.GameObject, Body = null } );
		Leave( owner );
		check( !moving.MotionEnabled && !parked.MotionEnabled && disabled.MotionEnabled, "freeze only active moving bodies" );
		check( door.MotionEnabled && anchored.MotionEnabled, "door and world joint veto freeze" );
		Leave( owner );
		var other = Join( 702 );
		check( !moving.MotionEnabled, "repeat leave and unrelated join" );
		changed.MotionEnabled = true;
		system.Tick();
		changed.MotionEnabled = false;
		check( system.MarkPaid( paid.GameObject ), "paid conversion while away" );
		replaced.Active = false;
		replaced.GameObject.Components.Remove( replaced );
		var replacement = Attach( replaced.GameObject, new Rigidbody { MotionEnabled = false } );
		moved.GameObject.SetParent( moving.GameObject );
		owner = Join( 701 );
		check( moving.MotionEnabled && !parked.MotionEnabled, "restore original motion only" );
		check( !changed.MotionEnabled && !paid.MotionEnabled, "observed refreeze and paid conversion retained" );
		check( !replacement.MotionEnabled && !replaced.MotionEnabled && !moved.MotionEnabled, "no restore after replacement or reparent" );

		var ordinary = Build();
		var marked = Build();
		var a = Build();
		var b = Build();
		Attach( a.GameObject, new ManualLink { Body = b.GameObject } );
		Leave( owner );
		check( !ordinary.MotionEnabled && !marked.MotionEnabled && !a.MotionEnabled && !b.MotionEnabled, "safe builds freeze" );
		Attach( marked.GameObject, new PropertyDoorMarker() );
		var foreign = new GameObject { Scene = scene };
		foreign.SetParent( scene );
		system.TrackSpawn( foreign, other );
		Attach( foreign, new Joint { AnchorBody = foreign, Body = b.GameObject } );
		RealTime.NowDouble += 11;
		system.Tick();
		check( ordinary.GameObject.Destroyed, "ordinary build expires" );
		check( !marked.GameObject.Destroyed && !anchored.GameObject.Destroyed, "new marker and world anchor veto expiry" );
		check( !a.GameObject.Destroyed && !b.GameObject.Destroyed && !foreign.Destroyed, "incoming foreign joint protects full chain" );
	}
}
