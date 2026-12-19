using DarkRPNext;
using DarkRPNext.Api;

static class DisconnectChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var system = new PropProtection( scene );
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
		check( Rp.Props.MarkPaid( paid.GameObject ), "paid conversion while away" );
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
