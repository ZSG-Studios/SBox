namespace DarkRPNext;

/// <summary>
/// Host admission for choosing a toolgun mode and for granting a missing toolgun.
/// Every client-reachable selection path calls this: Toolgun.SetToolMode, PlayerInventory.HostSetToolMode,
/// Toolgun.SetSpawner and the hotbar "use" operation. A selection grants no build rights; each tool action,
/// spawn and paste is still checked again by <see cref="DrnBuildAccess"/>, ownership, quotas and costs.
/// A refusal for a current player (Building off, tool not approved) is reported to that player.
/// </summary>
internal sealed partial class DrnBuildAccess
{
	/// <summary>
	/// True when the toolgun's owner may switch it to <paramref name="mode"/>. The actor is the gun's
	/// network owner; a remote <paramref name="caller"/> must be that owner. Unknown and unreviewed modes fail.
	/// </summary>
	internal static bool AdmitsSelection( Toolgun gun, Type mode, Connection caller )
	{
		if ( mode is null || !gun.IsValid() || gun.GameObject.IsDestroyed ) return false;
		var owner = gun.Network.Owner;
		if ( !AdmitsActor( gun.Scene, owner, caller, out var bag ) || !ReferenceEquals( bag.GetWeapon<Toolgun>(), gun ) )
			return false;
		var barred = Selectable( gun, mode ) ? DrnToolAccess.Check( mode.Name, owner ) : DrnBuildRefusal.ToolNotApproved;
		if ( barred == DrnBuildRefusal.None ) return true;
		if ( caller is not null ) DrnBuildRefusals.Send( owner, barred );
		return false;
	}

	/// <summary>
	/// True when <paramref name="owner"/> may hold and use a toolgun at all: an active session on this scene,
	/// the Building module enabled, and a current pawn with an inventory. Used before granting a missing toolgun.
	/// </summary>
	internal static bool AdmitsActor( Scene scene, Connection owner, Connection caller, out PlayerInventory bag )
	{
		bag = null;
		// A null caller is a host-internal call outside any RPC.
		if ( !Networking.IsHost || owner is null || (caller is not null && !caller.IsHost && caller != owner) ) return false;
		if ( !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene ) return false;
		if ( !BuildLedger.Active( owner ) ) return false;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Building" ) )
		{
			if ( caller is not null ) DrnBuildRefusals.Send( owner, DrnBuildRefusal.BuildingOff );
			return false;
		}
		var pawn = Player.FindForConnection( owner );
		if ( !pawn.IsValid() || pawn.GameObject.IsDestroyed || pawn.Scene != scene
			|| !ReferenceEquals( pawn.Network.Owner, owner ) ) return false;
		bag = pawn.GetComponent<PlayerInventory>();
		return bag.IsValid();
	}

	// Approved names only, matched to exactly one loaded ToolMode type so an addon type that reuses a
	// reviewed name cannot inherit its approval. SpawnerTool is not a Q tool: it is selectable only to
	// carry a payload that Toolgun.SetSpawner already admitted, and every placement still fires OnSpawn.
	private static bool Selectable( Toolgun gun, Type mode )
	{
		if ( mode.IsAbstract || !typeof( ToolMode ).IsAssignableFrom( mode ) ) return false;
		var name = mode.Name;
		if ( Game.TypeLibrary.GetTypes<ToolMode>().Count( t => t.TargetType.Name == name ) != 1 ) return false;
		if ( DrnToolPolicy.Allows( name ) ) return true;
		return mode == typeof( SpawnerTool ) && gun.GetMode<SpawnerTool>() is { Spawner: not null };
	}
}

internal sealed partial class DrnBuildAccess
{
	/// <summary>
	/// The selection rule applied to a mode that is already enabled (see <see cref="DrnToolSelectionGuard"/>).
	/// Same checks as <see cref="AdmitsSelection"/>; the owner hears the reason through the throttled refusal notice.
	/// </summary>
	internal static bool AdmitsCurrentMode( Toolgun gun, Type mode, Connection owner ) =>
		AdmitsSelection( gun, mode, owner );
}
