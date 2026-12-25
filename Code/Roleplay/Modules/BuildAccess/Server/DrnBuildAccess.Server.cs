namespace DarkRPNext;

/// <summary>Additional host veto only. Existing ownership, job and quota checks still decide admission.</summary>
internal sealed partial class DrnBuildAccess : GameObjectSystem<DrnBuildAccess>, IToolActionEvents, Global.ISpawnEvents
{
	// Protection's building registry and refusal notices get BuildAccess's rules before any spawn or tool action in this scene.
	public DrnBuildAccess( Scene scene ) : base( scene )
	{
		DrnBuildRules.Install();
		DrnBuildHooks.Install();
	}

	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( e.Cancelled || !Networking.IsHost ) return;

		// UpdatingExisting and reload are actions too, even when limits skip them.
		// Materials: the chosen path travels inside the tool's own RPC, out of this event's reach, so DrnMaterialGuard checks
		// the result right after the action instead (DrnMaterialPolicy).
		if ( Admits( e.Tool, e.Player, out var reason ) ) return;
		e.Cancelled = true;
		DrnBuildRefusals.Send( e.Player, reason );
	}

	// A stale or foreign actor is refused with no reason: there is no current player to tell.
	private bool Admits( ToolMode mode, Connection owner, out DrnBuildRefusal reason )
	{
		reason = DrnBuildRefusal.None;
		if ( !mode.IsValid() || mode.GameObject.IsDestroyed || mode.Scene != Scene || owner is null ||
			!CurrentActor( owner, mode.Player ) ) return false;
		// Selection required the Building module. Turning it off must also stop a tool that is already selected.
		if ( !BuildingEnabled() ) reason = DrnBuildRefusal.BuildingOff;
		else if ( !DrnToolPolicy.Allows( mode.GetType().Name ) ) reason = DrnBuildRefusal.ToolNotApproved;
		else if ( DrnToolAccess.Check( mode.GetType().Name, owner ) is var barred and not DrnBuildRefusal.None ) reason = barred;
		// Restored presets and synced settings are revalidated at use, not when the client applied them.
		else if ( !DrnToolSettings.Valid( mode ) ) reason = DrnBuildRefusal.SettingInvalid;
		return reason == DrnBuildRefusal.None;
	}

	internal static bool BuildingEnabled() => !DrnBuildingSwitch.ForcedOff && RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Building" );

	private bool CurrentActor( Connection owner, Player pawn ) =>
		BuildLedger.Active( owner ) && ReferenceEquals( Connection.Find( owner.Id ), owner ) &&
		SpawnContext( owner ) && pawn.Scene == Scene && pawn.Active && pawn.Health > 0 &&
		ReferenceEquals( pawn.Network.Owner, owner ) && ReferenceEquals( Player.FindForConnection( owner ), pawn );

	void Global.ISpawnEvents.OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Cancelled || !Networking.IsHost || e.Player is null ) return;

		// Every spawn path (Q catalogue RPC, SpawnerTool, duplicator, entity spawner) is a building action.
		// The direct catalogue RPC has a weapon branch that hands over the prefab without BuildingModels,
		// so the session and module checks belong here, where all paths meet, not only at creation.
		// OnSpawn fires after any async load. The requester must still be connected, with a live pawn in the scene the
		// request came from, or a spawn could finish for a player who left or into a changed scene.
		if ( !BuildLedger.Active( e.Player ) || !SpawnContext( e.Player ) )
		{
			e.Cancelled = true;
			return;
		}
		if ( !BuildingEnabled() )
		{
			Refuse( e, DrnBuildRefusal.BuildingOff );
			return;
		}
		// Government R-48: a lockdown can suspend spawning for everyone but on-duty police and the Mayor.
		if ( Api.Rp.Government.LockdownBlocksSpawning( Scene ) && !Api.Rp.Government.IsPoliceOnDuty( e.Player )
			&& !Api.Rp.CityOffice.IsMayor( e.Player ) )
		{
			Refuse( e, DrnBuildRefusal.Lockdown );
			return;
		}

		var source = e.Spawner;
		// A saved paste can be requested without selecting a toolgun mode.
		// Blueprint pastes as one too: whoever has it out and may use it for their job.
		if ( source is DuplicatorSpawner && !DrnToolPolicy.Allows( "DuplicatorTool" ) )
		{
			var barred = DrnSpawnRules.HoldsBlueprint( e.Player )
				? DrnToolAccess.Check( "BlueprintTool", e.Player ) : DrnBuildRefusal.ToolNotApproved;
			if ( barred != DrnBuildRefusal.None )
			{
				Refuse( e, barred );
				return;
			}
		}

		// Model policy is enforced again at creation. Checking a loaded model here gives the player the reason;
		// PropSpawner and MountSpawner otherwise return an empty result with no message.
		var model = source switch
		{
			PropSpawner prop => prop.Model,
			MountSpawner mount => mount.Model,
			_ => null
		};
		// A builder block names its material in the spawn data; refuse one outside DrnMaterialPolicy before it exists.
		if ( Application.IsDedicatedServer && source is BuilderSpawner block && !BlockMaterialAllowed( block.Data ) )
		{
			Refuse( e, DrnBuildRefusal.MaterialNotAllowed );
			return;
		}

		// Dedicated only, like the spawners: the model policy exists only on a dedicated host.
		if ( Application.IsDedicatedServer && model is not null && source.Loading is { IsCompletedSuccessfully: true } && model.IsValid() &&
			Player.FindForConnection( e.Player ) is { } pawn && !BuildingModels.Allows( pawn, model ) )
		{
			Refuse( e, DrnBuildRefusal.ModelPolicy );
			return;
		}

		// SpawnerTool places payloads without firing a tool action. Inspect the
		// resolved prefab here, never a client-facing title or the selected mode.
		// Ordinary models and builder shapes have no entity prefab. Protection
		// handles the serialized graph of a DuplicatorSpawner separately.
		if ( source is not (EntitySpawner or MountPrefabSpawner) ) return;

		// This event is synchronous. Do not let an unresolved placement proceed
		// or queue work that could outlive the current permission checks.
		if ( source.Loading is not { IsCompletedSuccessfully: true } || !source.IsReady ||
			!source.Prefab.IsValid() )
			e.Cancelled = true;
		else if ( !Inspectable( source.Prefab ) )
			Refuse( e, DrnBuildRefusal.ProhibitedPart );
	}

	private bool SpawnContext( Connection owner ) =>
		Scene.IsValid() && !Scene.IsDestroyed && Game.ActiveScene == Scene && Connection.All.Contains( owner )
		&& Player.FindForConnection( owner ) is { } pawn && pawn.IsValid() && !pawn.GameObject.IsDestroyed
		&& pawn.Scene == Scene && ReferenceEquals( pawn.Network.Owner, owner );

	// Same split as BuilderSpawner: "piece|material", no material meaning the builder default.
	private static bool BlockMaterialAllowed( string data )
	{
		var parts = (data ?? "").Split( '|', 2 );
		return parts.Length < 2 || DrnMaterialPolicy.Allows( parts[1] );
	}

	private static void Refuse( Global.ISpawnEvents.SpawnData e, DrnBuildRefusal reason )
	{
		e.Cancelled = true;
		DrnBuildRefusals.Send( e.Player, reason );
	}

	private static bool Inspectable( GameObject root )
	{
		if ( !root.IsValid() || root.IsDestroyed ) return false;
		foreach ( var part in root.GetComponentsInChildren<Component>( true ) )
		{
			// Same registry as duplicator admission (BuildingTools), except trails: match only the
			// removable child signature used by TrailTool.RemoveTrails, leaving decorative vehicle
			// renderers and ordinary wheel models alone.
			if ( part is TrailRenderer trail )
			{
				if ( trail.GameObject.Name == "trail" && trail.GameObject.Parent == root ) return false;
				continue;
			}
			if ( part is null || !BuildingTools.Allows( part.GetType() ) ) return false;
		}
		return true;
	}
}
