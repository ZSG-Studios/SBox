#if !ENGINE
using System.Text.Json.Nodes;
using DarkRPNext;

namespace DarkRPNext
{
	// In production DrnBuildRules maps the reason to a DrnBuildRefusal and sends it to the actor.
	// This suite records the reason instead.
	internal sealed partial class BuildingModels
	{
		internal static readonly List<(Connection Actor, Refusal Reason)> Refusals = [];
		// d38aa77: refusals leave through the RefusalSink hook that DrnBuildRules installs.
		internal static void RecordRefusals() => RefusalSink = ( actor, reason ) => Refusals.Add( (actor, reason) );
	}
}

// Building refusal reasons (Protection 60dcc67): the reason the host picks for each refused paste, burst and setting.
internal static class RefusalChecks
{
	private static BuildingModels.Refusal? Last( int from ) =>
		BuildingModels.Refusals.Skip( from ).Where( r => r.Reason != BuildingModels.Refusal.None )
			.Select( r => (BuildingModels.Refusal?)r.Reason ).LastOrDefault();

	/// <summary>Paste inspection reasons under a ready, restricted model policy (chair allowed, table blocked).</summary>
	internal static void Paste( Player player, Action<bool, string> check )
	{
		const string chair = """{"Components":[{"__type":"Prop","Model":"models/chair.vmdl"}]}""";
		var actor = player.Network.Owner;
		(bool Prepared, BuildingModels.Refusal? Reason, bool Actor) Inspect( string json )
		{
			var from = BuildingModels.Refusals.Count;
			var prepared = BuildingModels.TryPreparePaste( player, JsonNode.Parse( "[" + json + "]" ) as JsonArray, out _ );
			var recorded = BuildingModels.Refusals.Skip( from ).ToList();
			return (prepared, Last( from ), recorded.All( r => r.Actor == actor ));
		}
		void Expect( string json, BuildingModels.Refusal? reason, string label )
		{
			var (prepared, got, sameActor) = Inspect( json );
			check( !prepared && got == reason && sameActor, label + (reason is null ? " gives no reason" : " → " + reason) + $" (got {got?.ToString() ?? "none"})" );
			var (nestedPrepared, nested, nestedActor) = Inspect( "{\"Children\":[" + json + "]}" );
			check( !nestedPrepared && nested == reason && nestedActor, label + " on a nested child gives the same reason" );
		}
		var (accepted, none, _) = Inspect( chair );
		check( accepted && none is null, "an approved paste records no refusal" );

		string Keyed( string key ) => "{\"" + key + "\":true," + chair[1..];
		foreach ( var key in new[] { "__Prefab", "PrefabSource", "__NetworkedPrefaInstance", "__source" } )
			Expect( Keyed( key ), BuildingModels.Refusal.PrefabLink, "prefab key " + key );
		Expect( """{"components":[{"__type":"Prop","Model":"models/chair.vmdl"}]}""", null, "ambiguous key spelling alone (malformed)" );
		Expect( """{"Components":[{"__type":"MotorEntity"}]}""", BuildingModels.Refusal.ProhibitedPart, "prohibited component" );
		Expect( """{"Components":[{"__type":"Unknown"}]}""", null, "unresolvable component type" );
		Expect( chair.Replace( "chair", "table" ), BuildingModels.Refusal.ModelPolicy, "blocked model" );
		Expect( chair.Replace( "chair", "unknown" ), BuildingModels.Refusal.ModelPolicy, "unlisted model" );
		var (malformed, malformedReason, _) = Inspect( "{\"Children\":{}}" );
		check( !malformed && malformedReason is null, "a malformed children list gives no reason" );
	}

	/// <summary>validate(roots): the live graph after deserialization.</summary>
	internal static void Live( Player player, Scene scene, Action<bool, string> check )
	{
		const string chair = """{"Components":[{"__type":"Prop","Model":"models/chair.vmdl"}]}""";
		var actor = player.Network.Owner;
		check( BuildingModels.TryPreparePaste( player, JsonNode.Parse( "[" + chair + "]" ) as JsonArray, out var validate )
			&& validate != null, "approved paste returns a live validation" );
		GameObject Root( Model model )
		{
			var go = new GameObject { Scene = scene };
			go.Components.Add( new Prop { GameObject = go, Model = model } );
			return go;
		}
		BuildingModels.Refusal? Validate( GameObject root )
		{
			var from = BuildingModels.Refusals.Count;
			var ok = validate( [root] );
			var sameActor = BuildingModels.Refusals.Skip( from ).All( r => r.Actor == actor );
			root.Destroy();
			return ok || !sameActor ? null : Last( from );
		}
		var good = Root( Model.Load( "models/chair.vmdl" ) );
		var from = BuildingModels.Refusals.Count;
		check( validate( [good] ) && Last( from ) is null, "an approved live graph records no refusal" );
		good.Destroy();
		var armed = Root( Model.Load( "models/chair.vmdl" ) );
		armed.Components.Add( new MotorEntity { GameObject = armed } );
		check( Validate( armed ) == BuildingModels.Refusal.ProhibitedPart, "a prohibited live component → ProhibitedPart" );
		check( Validate( Root( Model.Load( "models/table.vmdl" ) ) ) == BuildingModels.Refusal.ModelPolicy,
			"an unapproved live model → ModelPolicy" );
	}

	/// <summary>Reserve over the rolling burst budget reports BurstLimit to the reserving player only.</summary>
	internal static List<GameObject> Burst( Player player, Func<List<GameObject>> one, bool overBudget, Action<bool, string> check )
	{
		var from = BuildingModels.Refusals.Count;
		var placed = one();
		var recorded = BuildingModels.Refusals.Skip( from ).ToList();
		if ( overBudget )
			check( placed.Count == 0 && recorded.Count == 1 && recorded[0].Reason == BuildingModels.Refusal.BurstLimit
				&& recorded[0].Actor == player.Network.Owner, "the placement past the burst budget → BurstLimit for that player" );
		else
			check( placed.Count == 1 && recorded.Count == 0, "a placement within the burst budget records no refusal" );
		return placed;
	}
}
#endif
