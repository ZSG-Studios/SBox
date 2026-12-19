using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>
/// Dedicated-host building policy for everything Sandbox's spawners create (props, mounted models, entity prefabs,
/// builder pieces and duplicator pastes), through the upstream spawn events instead of placement code inside the
/// spawners.
/// <list type="bullet">
/// <item>Before a spawn (<see cref="Global.ISpawnEvents.OnSpawn"/>, after any load): a paste's serialized
/// objects must pass the building policy, and one root must still fit the burst limit.</item>
/// <item>After it: the created roots must pass model policy, finite placement and the capability registry; they
/// are then attributed to the actor (ownership ledger) and the burst is charged for every root. Anything that
/// fails is destroyed and the player gets the reason.</item>
/// </list>
/// Session, Building on/off, prop model and entity prefab checks run earlier in <see cref="DrnBuildAccess"/>.
/// Roots the inherited spawn path already attributed are skipped, so this can run alongside it.
/// </summary>
internal sealed class DrnSpawnAudit : GameObjectSystem<DrnSpawnAudit>, Global.ISpawnEvents
{
	public DrnSpawnAudit( Scene scene ) : base( scene ) { }

	private static bool Applies( Connection actor ) => Networking.IsHost && Application.IsDedicatedServer && actor is not null;

	void Global.ISpawnEvents.OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Cancelled || !Applies( e.Player ) ) return;
		if ( Player.FindForConnection( e.Player ) is not { } pawn || !pawn.IsValid() ) { e.Cancelled = true; return; }

		if ( e.Spawner is DuplicatorSpawner paste && !PasteAllowed( pawn, paste ) ) { e.Cancelled = true; return; }

		// Early refusal with the reason; the real charge happens after the spawn, for every root it made.
		using var probe = BuildingModels.Reserve( pawn, 1 );
		if ( probe is null ) e.Cancelled = true;
	}

	// The serialized graph: prohibited components, prefab links and models, whatever the saved owner fields say.
	// TryPreparePaste reports the reason itself.
	private static bool PasteAllowed( Player pawn, DuplicatorSpawner paste )
	{
		try
		{
			if ( paste.Dupe?.Objects is not JsonArray source || source.Count == 0 ) return false;
			return BuildingModels.TryPreparePaste( pawn, source.DeepClone().AsArray(), out _ );
		}
		catch ( Exception )
		{
			// Malformed saved data establishes nothing.
			return false;
		}
	}

	void Global.ISpawnEvents.OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		if ( !Applies( e.Player ) ) return;
		var protection = PropProtection.Get( Scene );
		var account = (long)e.Player.SteamId;
		var roots = (e.Objects ?? new())
			.Where( go => go.IsValid() && !go.IsDestroyed && go.Root == go ).Distinct()
			.Where( root => protection is null || !protection.AttributedTo( root, account ) )
			.ToList();
		if ( roots.Count == 0 ) return;

		// Operator size budget (MaxPropSize) before the burst is charged.
		if ( BuildingTools.TooLarge is { } large && roots.Any( large ) )
		{
			foreach ( var root in roots ) root.Destroy();
			BuildingTools.SizeRefused?.Invoke( e.Player );
			return;
		}

		var reason = Admit( Scene, e.Player, roots, protection );
		if ( reason == BuildingModels.Refusal.None )
		{
			// Operator spawn cost (PropSpawnCost) once everything else admitted it; the charge tells the player when it refuses.
			if ( BuildingTools.Charge is not { } charge || charge( e.Player, roots.Count ) ) return;
			foreach ( var root in roots ) root.Destroy();
			return;
		}
		foreach ( var root in roots ) root.Destroy();
		// Null: BuildingModels.Reserve refused and already told the player.
		if ( reason is { } told ) BuildingModels.Report( e.Player, told );
	}

	private static BuildingModels.Refusal? Admit( Scene scene, Connection actor, List<GameObject> roots, PropProtection protection )
	{
		if ( protection is null || Player.FindForConnection( actor ) is not { } pawn || !pawn.IsValid() || pawn.Scene != scene )
			return BuildingModels.Refusal.BurstLimit;
		using var burst = BuildingModels.Reserve( pawn, roots.Count );
		if ( burst is null ) return null;
		if ( !burst.Current ) return BuildingModels.Refusal.BurstLimit;
		if ( !burst.ModelsAllowed( roots ) ) return BuildingModels.Refusal.ModelPolicy;
		if ( !roots.All( r => BuildingModels.ValidPlacement( r.WorldTransform ) ) || !BuildingTools.LiveAllowed( roots ) )
			return BuildingModels.Refusal.ProhibitedPart;
		foreach ( var root in roots ) protection.TrackSpawn( root, actor );
		return burst.Settle( actor, roots.Count ) ? BuildingModels.Refusal.None : BuildingModels.Refusal.BurstLimit;
	}
}
