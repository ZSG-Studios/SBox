#if !ENGINE
using DarkRPNext;
using Sandbox;

// DrnSpawnAudit (4056132): Sandbox's spawn events on a dedicated host. OnSpawn refuses a paste whose serialized graph
// fails the building policy, or any spawn when one more root no longer fits the burst. OnPostSpawn charges the burst
// for every created root it has not seen attributed, checks model policy, placement and the capability registry,
// attributes them, or destroys them and reports the reason.
internal static class SpawnChecks
{
	internal static void Run( Player builder, Func<List<GameObject>> one, Action<bool, string> check )
	{
		var scene = builder.Scene;
		var actor = builder.Owner;
		var good = Model.Load( "models/chair.vmdl" );
		var bad = Model.Load( "models/table.vmdl" );
		const string path = BuildingModelConfig.Path;
		const string chair = """{"Components":[{"__type":"Prop","Model":"models/chair.vmdl"}]}""";
		var host = new Connection( 1291 ) { IsHost = true };
		var hadRules = FileSystem.Data.TryGetValue( path, out var priorRules );
		FileSystem.Data[path] = """{"Allowed":["models/chair.vmdl","models/table.vmdl"],"Blocked":["models/table.vmdl"]}""";
		BuildingModels.ReloadCommand( host );
		var priorPawn = Player.Current;
		Player.Current = builder;
		var priorDedicated = Application.IsDedicatedServer;
		Global.ISpawnEvents audit = new DrnSpawnAudit( scene );
		RealTime.NowDouble += 10;

		GameObject Root( Model model )
		{
			var go = new GameObject { Scene = scene, WorldTransform = Transform.Zero };
			go.Components.Add( new Prop { GameObject = go, Model = model } );
			return go;
		}
		// Spends one burst root and frees the object, so the remaining room can be read.
		bool Fits()
		{
			var spawned = one();
			foreach ( var go in spawned ) go.Destroy();
			return spawned.Count == 1;
		}
		List<BuildingModels.Refusal> Since( int from ) =>
			BuildingModels.Refusals.Skip( from ).Where( r => r.Actor == actor ).Select( r => r.Reason ).ToList();
		(bool Cancelled, List<BuildingModels.Refusal> Reasons) Pre( ISpawner spawner, Connection who = null )
		{
			var from = BuildingModels.Refusals.Count;
			var e = new Global.ISpawnEvents.SpawnData { Spawner = spawner, Player = who ?? actor };
			audit.OnSpawn( e );
			return (e.Cancelled, Since( from ));
		}
		List<BuildingModels.Refusal> Post( params GameObject[] created )
		{
			var from = BuildingModels.Refusals.Count;
			audit.OnPostSpawn( new Global.ISpawnEvents.PostSpawnData { Player = actor, Objects = [.. created] } );
			return Since( from );
		}
		DuplicatorSpawner Paste( string json ) => new( json );

		Application.IsDedicatedServer = false;
		var listen = Root( bad );
		check( !Pre( Paste( "[" + chair.Replace( "chair", "table" ) + "]" ) ).Cancelled && Post( listen ).Count == 0
			&& !listen.IsDestroyed && listen.Item == null, "spawn audit: a listen host leaves Sandbox spawning alone" );
		listen.Destroy();
		Application.IsDedicatedServer = true;

		check( Pre( new PropSpawner(), new Connection( (long)actor.SteamId + 7000 ) ).Cancelled,
			"spawn audit: a requester without a pawn is cancelled" );
		var clean = Pre( Paste( "[" + chair + "]" ) );
		check( !clean.Cancelled && clean.Reasons.Count == 0 && !Pre( new PropSpawner() ).Cancelled,
			"spawn audit: an approved paste or prop with burst room goes ahead" );
		check( Fits() && Fits(), "spawn audit: the pre-spawn burst probe holds nothing" );
		RealTime.NowDouble += 10;
		var blocked = Pre( Paste( "[" + chair.Replace( "chair", "table" ) + "]" ) );
		check( blocked.Cancelled && blocked.Reasons.SequenceEqual( [BuildingModels.Refusal.ModelPolicy] ),
			"spawn audit: a paste whose saved graph fails the policy is cancelled → ModelPolicy" );
		var prohibited = Pre( Paste( """[{"Components":[{"__type":"MotorEntity"}]}]""" ) );
		check( prohibited.Cancelled && prohibited.Reasons.SequenceEqual( [BuildingModels.Refusal.ProhibitedPart] ),
			"spawn audit: a paste with a prohibited part is cancelled → ProhibitedPart" );
		check( Pre( Paste( "[]" ) ).Cancelled && Pre( Paste( """[{"Children":{}}]""" ) ).Cancelled,
			"spawn audit: an empty or malformed paste is cancelled" );

		var pair = (Root( good ), Root( good ));
		var reasons = Post( pair.Item1, pair.Item2 );
		check( reasons.Count == 0 && !pair.Item1.IsDestroyed && pair.Item1.Item?.Owner == actor && pair.Item2.Item?.Owner == actor,
			"spawn audit: created roots are attributed to the actor" );
		check( !Fits(), "spawn audit: the burst is charged once per created root" );
		var full = Pre( new PropSpawner() );
		check( full.Cancelled && full.Reasons.SequenceEqual( [BuildingModels.Refusal.BurstLimit] ),
			"spawn audit: a spawn when no root fits is cancelled → BurstLimit" );
		var late = Root( good );
		var lateReasons = Post( late );
		check( late.IsDestroyed && lateReasons.SequenceEqual( [BuildingModels.Refusal.BurstLimit] ),
			$"spawn audit: created roots past the burst are destroyed with exactly one BurstLimit (got {string.Join( ",", lateReasons )})" );
		check( Post( pair.Item1 ).Count == 0 && !pair.Item1.IsDestroyed,
			"spawn audit: a root already attributed to the actor (inherited spawn path) is skipped" );

		RealTime.NowDouble += 10;
		void Refused( string label, GameObject root, BuildingModels.Refusal reason )
		{
			var got = Post( root );
			check( root.IsDestroyed && root.Item == null && got.SequenceEqual( [reason] ),
				$"spawn audit: {label} → destroyed, {reason} (got {string.Join( ",", got )})" );
		}
		Refused( "a blocked model", Root( bad ), BuildingModels.Refusal.ModelPolicy );
		var armed = Root( good );
		armed.Components.Add( new MotorEntity { GameObject = armed } );
		Refused( "a prohibited live component", armed, BuildingModels.Refusal.ProhibitedPart );
		var lost = Root( good );
		lost.WorldTransform = default;
		Refused( "a non-finite placement", lost, BuildingModels.Refusal.ProhibitedPart );
		var mixed = (Root( good ), Root( bad ));
		Post( mixed.Item1, mixed.Item2 );
		check( mixed.Item1.IsDestroyed && mixed.Item2.IsDestroyed, "spawn audit: one refused root destroys the whole spawn" );
		check( Fits() && Fits(), "spawn audit: refused spawns are not charged" );

		RealTime.NowDouble += 10;
		var parent = Root( good );
		var child = Root( good );
		child.SetParent( parent );
		check( Post( child ).Count == 0 && !child.IsDestroyed && child.Item == null && parent.Item == null && Fits() && Fits(),
			"spawn audit: a created object under another root is not audited or charged" );

		foreach ( var go in new[] { pair.Item1, pair.Item2, parent } ) go.Destroy();
		Player.Current = priorPawn;
		Application.IsDedicatedServer = priorDedicated;
		if ( hadRules ) FileSystem.Data[path] = priorRules;
		else FileSystem.Data.Remove( path );
		BuildingModels.ReloadCommand( host );
		RealTime.NowDouble += 10;
	}
}
#endif
