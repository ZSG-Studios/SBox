#if !ENGINE
using System.Text.Json.Nodes;
using DarkRPNext;
using Sandbox;

internal static class BuildingChecks
{
	internal static void Run( Connection owner, Action<bool,string> check )
	{
		const string rules = """{"Allowed":["models/chair.vmdl","models/table.vmdl"],"Blocked":["models/table.vmdl"]}""";
		const string chair = """{"Components":[{"__type":"Prop","Model":"models/chair.vmdl"}]}""";
		var table = chair.Replace( "chair", "table" );
		var scene = Game.ActiveScene = new Scene();
		_ = new BuildLedger( scene );
		var player = new Player { GameObject = new() { Scene = scene }, Owner = owner };
		var host = new Connection( 100 ) { IsHost = true };
		Application.IsDedicatedServer = true;
		var policy = new BuildingModels( scene );
		const string path = BuildingModelConfig.Path;
		var data = FileSystem.Data;
		var good = Model.Load( "models/chair.vmdl" );
		var bad = Model.Load( "models/table.vmdl" );
		bool Direct( Model model ) => BuildingModels.Allows( player, model );
		// The paste's serialized graph, as DrnSpawnAudit inspects it before a duplicator spawn (the staged paste path is retired).
		bool Accepted( string json ) => BuildingModels.TryPreparePaste( player, JsonNode.Parse( json ).AsArray(), out _ );
		bool Refused( string second ) => !Accepted( $"[{chair},{second}]" ) && scene.Created.Count == 0;
		check( !Direct( good ) && Refused( chair ), "uninitialized policy pauses direct and paste" );
		data[path] = "{";
		((ISceneStartup)policy).OnHostInitialize();
		check( !Direct( good ) && Refused( chair ), "invalid cold policy pauses both paths" );
		data[path] = rules;
		BuildingModels.ReloadCommand( owner );
		check( !Direct( good ), "nonhost cannot repair policy" );
		BuildingModels.ReloadCommand( host );
		check( Direct( good ) && !Direct( bad ) && !Direct( null )
			&& !Direct( new Model { ResourcePath = good.ResourcePath, IsError = true } ), "resolved direct model veto" );
		data[path] = "{";
		BuildingModels.ReloadCommand( host );
		check( Direct( good ) && !Direct( bad ) && Refused( table ), "malformed reload preserves prior restrictions" );
		data.Remove( path );
		BuildingModels.ReloadCommand( host );
		check( Direct( good ) && !Direct( bad ) && Refused( table ), "missing reload retains last good" );
		data[path] = rules;
		data.FailedRead = path;
		BuildingModels.ReloadCommand( host );
		data.FailedRead = null;
		HierarchyChecks.Run( player, host, good, bad, check );
		check( Direct( good ) && !Direct( bad ) && Refused( table ), "unreadable policy retains prior snapshot" );
		RefusalChecks.Paste( player, check );
		RefusalChecks.Live( player, scene, check );
		CheckThrusterAlias( player, scene, chair, check );
		foreach ( var entry in new[] { table, "{\"Children\":[" + table + "]}",
			chair.Replace( "chair", "unknown" ), chair.Replace( "Model", "model" ),
			chair.Replace( "Prop", "Unknown" ), """{"Prefab":"fixture"}""", """{"Children":{}}""",
			"""{"Components":[{"__type":"Prop","Model":{"Path":"models/chair.vmdl","Path":"models/table.vmdl"}}]}""" } )
			check( Refused( entry ), "mixed paste denied before allocation " + entry );
		// Engine "__" keys: only __guid and __version, exactly spelled, may appear on an object.
		string Keyed( string keys ) => "{" + keys + "," + chair[1..];
		foreach ( var keys in new[] { "\"__NetworkedPrefaInstance\":true", "\"__source\":\"prefabs/car.prefab\"", "\"__patch\":{}",
			"\"__editor\":1", "\"__Guid\":\"" + Guid.NewGuid() + "\"", "\"__VERSION\":1", "\"__\":0" } )
		{
			check( Refused( Keyed( keys ) ), "engine key outside the allowlist refuses the paste " + keys );
			check( Refused( "{\"Children\":[" + Keyed( keys ) + "]}" ), "engine key on a nested child refuses the paste " + keys );
		}
		var identified = Keyed( "\"__guid\":\"" + Guid.NewGuid() + "\",\"__version\":2" );
		check( Accepted( $"[{identified},{chair}]" ), "__guid and __version alone do not refuse an ordinary copy" );
		string WithId( Guid id ) => chair.Replace( "\"models/chair.vmdl\"",
			"{\"Path\":\"models/chair.vmdl\",\"Id\":\"" + id + "\"}" );
		Json.Resolved = good;
		check( Refused( WithId( Guid.NewGuid() ) ), "resolved model identity mismatch" );
		Json.Resolved = bad;
		check( Refused( WithId( ResourceId.Chair ) ), "resolved model path mismatch" );

		data[path] = "{}";
		BuildingModels.ReloadCommand( host );
		check( Direct( bad ), "explicit reset clears veto" );
		policy.Dispose();
		check( !Direct( good ), "disposed policy cannot approve" );
		Application.IsDedicatedServer = false;
	}

	private static void CheckThrusterAlias( Player player, Scene scene, string chair, Action<bool,string> check )
	{
		const string aliasedThruster = """{"Components":[{"__type":"thruster"}]}""";
		var actor = player.Network.Owner;
		var from = BuildingModels.Refusals.Count;
		check( !BuildingModels.TryPreparePaste( player, JsonNode.Parse( $"[{aliasedThruster}]" ).AsArray(), out var validate )
			&& validate == null && BuildingModels.Refusals.Skip( from ).SequenceEqual( [(actor, BuildingModels.Refusal.ProhibitedPart)] ),
			"the resolved thruster alias is refused as a prohibited part rather than an unknown type" );

		Global.ISpawnEvents audit = new DrnSpawnAudit( scene );
		var originalPawn = Player.Current;
		try
		{
			Player.Current = player;
			Global.ISpawnEvents.SpawnData PreSpawn( string graph )
			{
				var request = new Global.ISpawnEvents.SpawnData { Player = actor, Spawner = new DuplicatorSpawner( graph ) };
				audit.OnSpawn( request );
				return request;
			}

			var createdBefore = scene.Created.Count;
			from = BuildingModels.Refusals.Count;
			check( !PreSpawn( $"[{chair},{{\"Children\":[{chair}]}}]" ).Cancelled && BuildingModels.Refusals.Count == from,
				"spawn audit admits the otherwise valid multi-root graph with a nested chair" );
			var mixed = PreSpawn( $"[{chair},{{\"Children\":[{chair},{aliasedThruster}]}}]" );
			check( mixed.Cancelled && scene.Created.Count == createdBefore
				&& BuildingModels.Refusals.Skip( from ).SequenceEqual( [(actor, BuildingModels.Refusal.ProhibitedPart)] ),
				"one nested thruster alias cancels the entire mixed paste before any root is allocated" );
		}
		finally { Player.Current = originalPawn; }
	}
}
#endif
