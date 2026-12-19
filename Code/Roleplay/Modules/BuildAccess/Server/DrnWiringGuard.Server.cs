namespace DarkRPNext;

/// <summary>
/// Host: the wiring rule (U3-23) on Sandbox's patch 0004 event (<see cref="ISignalWiringEvents.OnWiring"/>), raised before
/// Sandbox's own HasAccess checks on every link, connect and unlink. Wiring needs Building on and MaxWireLinks above zero;
/// both ends must be props the caller may edit (owner, shares, grants, Business rule; PropAction.Edit) and city fixtures
/// are admin-only, for links and unlinks alike. A new link is refused once the caller's live links reach MaxWireLinks.
/// The player gets the reason through the building refusal notice. Links are counted from ManualLink pairs, so a link
/// Sandbox refuses after this listener never counts.
/// </summary>
internal sealed class DrnWiringGuard : GameObjectSystem<DrnWiringGuard>, ISignalWiringEvents
{
	public DrnWiringGuard( Scene scene ) : base( scene ) { }

	void ISignalWiringEvents.OnWiring( SignalWiringEvent e )
	{
		if ( e is null || e.Cancelled || !Networking.IsHost || e.Caller is null || e.Caller.IsHost ) return;
		try
		{
			if ( Decide( Scene, e.Caller, e.Source, e.Target, e.Connecting ) is { } reason )
			{
				e.Cancel();
				DrnBuildRefusals.Send( e.Caller, reason );
			}
		}
		catch ( Exception ex )
		{
			Log.Warning( $"Protection: wiring check failed, refusing: {ex.Message}" );
			e.Cancel();
		}
	}

	/// <summary>Null when allowed; otherwise the reason the caller is refused.</summary>
	internal static DrnBuildRefusal? Decide( Scene scene, Connection caller, Component source, Component target, bool connecting )
	{
		if ( !DrnBuildAccess.BuildingEnabled() ) return DrnBuildRefusal.BuildingOff;
		if ( DrnWiring.MaxLinks <= 0 ) return DrnBuildRefusal.WireLimit;

		var admin = Permissions.Has( caller, Permissions.Admin );
		var protection = PropProtection.Enabled ? PropProtection.Get( scene ) : null;
		foreach ( var end in new[] { source, target } )
		{
			if ( !end.IsValid() ) continue;
			var root = end.GameObject.Root;
			if ( !admin && DrnCityLock.IsCity( root ) ) return DrnBuildRefusal.CityProperty;
			// Untracked ends keep Sandbox's own HasAccess rule (and patch 0001's grants), which runs right after this.
			if ( protection is null || protection.OwnerAccount( root ) is null ) continue;
			if ( !protection.Can( caller, root, PropAction.Edit ) ) return DrnBuildRefusal.NotYours;
		}

		if ( connecting && DrnWiring.LinksOf( scene, (long)caller.SteamId ) >= DrnWiring.MaxLinks ) return DrnBuildRefusal.WireLimit;
		return null;
	}
}
