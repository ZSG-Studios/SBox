namespace DarkRPNext;

/// <summary>
/// Host: Sandbox's prop driving asks no ownership question, so this lets go at once of anything the driver could
/// not pick up with the physgun: another player's prop, city property, or an object nobody is recorded for.
/// </summary>
internal sealed class DrnDriveGuard : GameObjectSystem<DrnDriveGuard>, Global.IControlEvents
{
	public DrnDriveGuard( Scene scene ) : base( scene ) { }

	void Global.IControlEvents.OnControlStarted( ControlEvent e )
	{
		// Sitting in a seat arrives here too; only driving a prop sets Driving.
		if ( !Networking.IsHost || e.Player is not { } pawn || !e.Target.IsValid() || pawn.Driving != e.Target
			|| pawn.Network.Owner is not { IsHost: false } caller ) return;
		if ( Refusal( e.Target, caller ) is not { } reason ) return;
		pawn.ReleaseDriven();
		DrnBuildRefusals.Send( caller, reason );
	}

	private static DrnBuildRefusal? Refusal( GameObject target, Connection caller )
	{
		if ( !DrnBuildAccess.BuildingEnabled() ) return DrnBuildRefusal.BuildingOff;
		if ( Permissions.Has( caller, Permissions.Admin ) ) return null;
		// Welded and roped parts are dragged along, so each of them has to be the driver's to move.
		var bodies = new HashSet<Rigidbody>();
		PhysicsHold.GetConnectedBodies( target, bodies );
		var ledger = BuildLedger.Get( target.Scene );
		foreach ( var root in bodies.Select( x => x.GameObject.Root ).Prepend( target.Root ).Distinct() )
		{
			if ( DrnCityLock.IsCity( root ) ) return DrnBuildRefusal.CityProperty;
			if ( DrnPropGrants.Unrecorded( root, caller ) || !(ledger?.MayHandle( root, caller ) ?? root.HasAccess( caller )) )
				return DrnBuildRefusal.NotYours;
		}
		return null;
	}
}
