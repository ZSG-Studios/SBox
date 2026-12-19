#if !ENGINE
using DarkRPNext;
using Sandbox;

// Upstream LimitsSystem is engine-bound (network and save events). Only BuildingModels.TryPrepareProcedural's scene
// lookup is left on the Roleplay side, so a bare system stands in.
public sealed class LimitsSystem( Scene scene ) : GameObjectSystem<LimitsSystem>( scene ) { }

// The rolling burst budget (BuildingModels.Reserve / Burst.Settle) and the suites that run on it. Since the Sandbox
// restore the staged spawn paths (SpawnOne, SpawnPrefab, pastes, construction) are gone; their burst, quota and
// rollback checks are retired (Docs/QA/CityHelpRetirement.md). A direct spawn's burst charge is a settled one-root claim.
internal static class BurstChecks
{
	internal static void Run( Action<bool,string> check )
	{
		const string path = BuildingBurstConfig.Path;
		const string rules = """{"MaxRoots":2,"WindowSeconds":10}""";
		var scene = Game.ActiveScene = new Scene();
		var system = new PropProtection( scene );
		Global.IConnectionEvents events = system;
		RealTime.NowDouble = 3000;
		Application.IsDedicatedServer = true;
		var host = new Connection( 1200 ) { IsHost = true };
		Player Join( long account )
		{
			var actor = new Connection( account );
			Connection.All.Add( actor );
			events.OnPlayerJoined( new PlayerData { Owner = actor } );
			return new Player { Owner = actor, GameObject = new GameObject { Scene = scene } };
		}
		void Leave( Player player )
		{
			events.OnPlayerLeft( new PlayerData { Owner = player.Owner } );
			Connection.All.Remove( player.Owner );
		}
		var player = Join( 1201 );
		var peer = Join( 1202 );
		var chair = Model.Load( "models/chair.vmdl" );
		// One root charged and settled, as the spawn audit does for a direct spawn; the object stands for the spawn.
		List<GameObject> One( Player who )
		{
			using var burst = BuildingModels.Reserve( who, 1 );
			return burst is not null && burst.Current && burst.Settle( who.Owner, 1 ) ? [new GameObject { Scene = scene }] : [];
		}
		void Reload( string text )
		{
			FileSystem.Data[path] = text;
			BuildingModels.ReloadBurstCommand( host );
		}
		var policy = new BuildingModels( scene );
		FileSystem.Data[path] = "{";
		((ISceneStartup)policy).OnHostInitialize();
		check( One( player ).Count == 0, "invalid cold burst pauses placement" );
		FileSystem.Data[path] = rules;
		BuildingModels.ReloadBurstCommand( player.Owner );
		check( One( player ).Count == 0, "player cannot repair cold burst" );
		Reload( rules );
		Reload( "{" );
		var first = One( player );
		var second = One( player );
		check( first.Count == 1 && second.Count == 1 && One( player ).Count == 0, "failed reload keeps the two-root budget" );
		first.Single().Destroy();
		second.Single().Destroy();
		check( One( player ).Count == 0, "deleting settled objects cannot refund burst" );
		Leave( player );
		player = Join( 1201 );
		Reload( """{"MaxRoots":2,"WindowSeconds":1}""" );
		RealTime.NowDouble = 3009.99;
		check( One( player ).Count == 0 && One( peer ).Count == 1, "rejoin and shorter policy retain account deadline independently" );
		RealTime.NowDouble = 3010;
		Reload( rules );
		using ( var pending = BuildingModels.Reserve( player, 2 ) )
		{
			check( pending is not null && One( player ).Count == 0, "a pending claim blocks a competing placement" );
			RealTime.NowDouble--;
			check( !pending.Settle( player.Owner, 2 ), "clock regression rejects settlement" );
			RealTime.NowDouble = 3010;
			Reload( rules );
			check( !pending.Current, "replacement burst policy invalidates a pending claim" );
		}
		using ( var partial = BuildingModels.Reserve( player, 2 ) )
			check( partial is not null && !partial.Settle( player.Owner, 1 ) && !partial.Settle( peer.Owner, 2 ),
				"a claim settles only its exact count for its own actor" );
		var committed = One( player ).Concat( One( player ) ).ToList();
		check( committed.Count == 2 && One( player ).Count == 0, "released claims permit the full retry" );
		RefusalChecks.Burst( player, () => One( player ), true, check );
		RealTime.NowDouble += 10;
		RefusalChecks.Burst( player, () => One( player ), false, check ); // next exact window opens
		RealTime.NowDouble += 10;
		var timer = new GameObject { Scene = scene };
		check( system.AutomationOwner( timer ) == null, "untracked timer has no owner" );
		system.TrackSpawn( timer, player.Owner );
		bool Current() => system.AutomationOwner( timer ) == player.Owner;
		check( Current(), "tracked timer resolves original live player" );
		timer.Item.Owner = peer.Owner;
		check( !Current(), "timer cannot transfer its budget by switching owner" );
		timer.Item.Owner = player.Owner;
		Connection.All.Remove( player.Owner );
		check( system.AutomationOwner( timer ) == null, "offline timer has no owner" );
		Connection.All.Add( player.Owner );
		var builder = Player.Current = Join( 1203 );
		AuditChecks.Run( builder, chair, () => One( builder ), check );
		GuardChecks.Run( builder, check );
		SpawnChecks.Run( builder, () => One( builder ), check );
		RopeToolChecks.Run( builder, peer, chair, check );
		Player.Current = null;
		Leave( builder );
		policy.Dispose();
		Leave( player );
		Leave( peer );
		FileSystem.Data.Remove( path );
		Application.IsDedicatedServer = false;
	}
}
#endif
