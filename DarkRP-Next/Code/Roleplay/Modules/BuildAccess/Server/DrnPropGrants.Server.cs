using DarkRPNext;

/// <summary>
/// Host: the grants players save through Parties (a player, their friends list or their party), applied on top of
/// Sandbox's ownership rule through DrnSandboxHooks. It can only grant, never for city or paid objects. Grants are saved per
/// account by Parties and hold while the owner is away. Business staff who may build also
/// hold Physgun and Tool on a member's prop inside the business site.
/// </summary>
internal sealed class DrnPropGrants : GameObjectSystem<DrnPropGrants>, IToolActionEvents
{
	/// <summary>
	/// Stock asks "may this player touch it?" without saying what for: that is a tool. Removal (remover, inspector
	/// delete, break, ignite) is asked as the Delete right.
	/// </summary>
	internal const DrnPartyPermission Unnamed = DrnPartyPermission.Tool;

	private static DrnPartyPermission? asking;

	/// <summary>Set by DrnPropStaff: told each time a named right was allowed, so admin overrides can be logged.</summary>
	internal static Action<Connection, GameObject, string> Used { get; set; }

	// What each player's tool asked to change this tick, until its action event arrives in the same call.
	private readonly Dictionary<Guid, (GameObject Target, float At)> aimed = new();

	public DrnPropGrants( Scene scene ) : base( scene ) { }

	/// <summary>Sandbox's access check, asked on behalf of one named right (physgun, duplicate).</summary>
	internal static bool HasAccess( GameObject target, Connection actor, DrnPartyPermission permission )
	{
		var previous = asking;
		asking = permission;
		try
		{
			if ( !target.HasAccess( actor ) ) return false;
			Used?.Invoke( actor, target, permission.ToString() );
			return true;
		}
		finally { asking = previous; }
	}

	/// <summary>An ordinary edit: a saved share says yes, everything else is Sandbox's own ownership rule.</summary>
	internal bool? Edit( GameObject target, Connection caller ) => Shared( caller, target, asking ?? Unnamed ) ? true : null;

	/// <summary>Delete, break and ignite: the Delete right on all that goes, never a Tool share.</summary>
	internal bool Removes( GameObject target, Connection caller ) => Removal( target, caller );

	internal void Aimed( Connection caller, GameObject target ) => aimed[caller.Id] = (target, Time.Now);

	// Every tool asks the same question before it acts, so the remover is told apart here: its action event follows at once.
	// A door's fitting comes off through DrnDoorHardware, which names no target here and checks the title itself.
	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( !Networking.IsHost || e.Player is null ) return;
		if ( !aimed.Remove( e.Player.Id, out var last ) || last.At != Time.Now ) return;
		if ( e.Cancelled || e.Tool is not RemoverTool || e.Player.IsHost ) return;
		// No until the check has said yes: a failure in it must not let the removal through.
		e.Cancelled = true;
		if ( last.Target.IsValid() && Removal( last.Target, e.Player ) ) e.Cancelled = false;
	}

	// The remover destroys the whole object and anything a rope or spring cleanup takes with it, so all of it must allow it.
	private static bool Removal( GameObject target, Connection caller )
	{
		if ( Unrecorded( target, caller ) )
		{
			DrnBuildRefusals.Send( caller, DrnBuildRefusal.CityProperty );
			return false;
		}
		if ( BuildLedger.RemovalTargets( [target.Root] ).Prepend( target ).All( go => !go.IsValid() || HasAccess( go, caller, DrnPartyPermission.Delete ) ) ) return true;
		// The remover and inspector would otherwise do nothing without a word. Repeats within the window are dropped.
		DrnBuildRefusals.Send( caller, DrnCityLock.IsCity( target ) ? DrnBuildRefusal.CityProperty : DrnBuildRefusal.NotYours );
		return false;
	}

	/// <summary>
	/// An object with no owner record: a map object no city lock reached, or a new root not swept
	/// yet. With prop protection on, only the host and admins may.
	/// </summary>
	internal static bool Unrecorded( GameObject target, Connection actor ) =>
		BuildLedger.Enabled && Ownable.OwnershipChecks && actor is { IsHost: false } && !Permissions.Has( actor, Permissions.Admin )
		&& !target.FindPlayer().IsValid()
		&& !target.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors ).IsValid();

	// What a business's Build permission gives on a member's prop inside the site. Never removing or copying.
	private const DrnPartyPermission Staff = DrnPartyPermission.Physgun | DrnPartyPermission.Tool;

	/// <summary>
	/// True when this player holds every right in <paramref name="permission"/>: saved by the build's owner, or Physgun and
	/// Tool through a business both belong to, inside its site.
	/// </summary>
	internal static bool Shared( Connection actor, GameObject target, DrnPartyPermission permission )
	{
		if ( !Networking.IsHost || !BuildLedger.Enabled || !DrnBuildAccess.BuildingEnabled() || !BuildLedger.Active( actor )
			|| !target.IsValid() || target.IsDestroyed || target.Scene != Game.ActiveScene
			|| target.FindPlayer().IsValid() || DrnCityLock.IsCity( target ) ) return false;
		if ( BuildLedger.Get( target.Scene ) is not { } ledger || ledger.IsPaid( target.Root )
			|| ledger.OwnerAccount( target ) is not { } owner || owner == actor.SteamId.Value ) return false;
		if ( permission != DrnPartyPermission.None && (permission & ~Staff) == 0 && GameManager.Current is { } game
			&& game.Scene == target.Scene && game.BusinessInteriorAllows( owner, actor, target.WorldPosition ) ) return true;
		return DrnParties.Allows( owner, actor.SteamId.Value, permission );
	}
}
