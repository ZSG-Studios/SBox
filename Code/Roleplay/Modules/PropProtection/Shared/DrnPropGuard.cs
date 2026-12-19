namespace DarkRPNext;

/// <summary>
/// Host-only ownership guard on one player-made root (never saved, cloned or networked). Sandbox's physgun asks the
/// held root through <see cref="IPhysgunEvent.OnPhysgunGrab"/> and the host's answer decides the grab (its synced
/// GripCheck), but it never checks ownership itself. This refuses a grab, freeze or unfreeze by anyone the ledger does
/// not allow to edit the root: owner, admins, players the owner shared Edit with, and Business's interior rule.
/// Added by PropProtection when it attributes a build (see PropProtection.Tracked, installed by BuildAccess).
/// </summary>
[Hide]
public sealed class DrnPropGuard : Component, IPhysgunEvent, ICarryEvent
{
	protected override void OnAwake()
	{
		Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned | ComponentFlags.Hidden;
	}

	// Every removal path (delete, undo, cleanup, disconnect grace, breaking when PropsTakeDamage is on) destroys the root;
	// the ledger's prop count drops here, and its periodic recount catches anything that skipped this.
	protected override void OnDestroy()
	{
#if SERVER
		if ( Networking.IsHost && Scene is { IsDestroyed: false } && PropProtection.Get( Scene ) is { } protection )
			protection.RootGone( GameObject );
#endif
	}

	void IPhysgunEvent.OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
#if SERVER
		if ( e.Cancelled || !Networking.IsHost || e.Grabber is null || e.Grabber.IsHost ) return;
		if ( !PropProtection.Enabled || PropProtection.Get( Scene ) is not { } protection ) return;
		// Only roots the ledger tracks are guarded; an untracked object keeps Sandbox's behaviour.
		if ( protection.OwnerAccount( GameObject ) is null ) return;
		if ( !protection.Can( e.Grabber, GameObject, PropAction.Edit ) ) e.Cancelled = true;
#endif
	}

	// Hand carry (Use on a light loose prop) has no ownership check upstream either; the host is the simulating instance for
	// networked props, so refusing here stops the pickup. Same rule as the physgun.
	void ICarryEvent.OnCarryGrab( PlayerCarryEvent e )
	{
#if SERVER
		if ( e is null || e.Cancelled || !Networking.IsHost || e.Player?.Network.Owner is not { } carrier || carrier.IsHost ) return;
		if ( !PropProtection.Enabled || PropProtection.Get( Scene ) is not { } protection ) return;
		if ( protection.OwnerAccount( GameObject ) is null ) return;
		if ( !protection.Can( carrier, GameObject, PropAction.Edit ) ) e.Cancelled = true;
#endif
	}
}
