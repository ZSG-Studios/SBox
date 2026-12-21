namespace DarkRPNext;

/// <summary>Keep the host build count current when a spawned root disappears.</summary>
[Hide]
public sealed class DrnBuildLifetime : Component, Component.ICollisionListener
{
	protected override void OnAwake()
	{
		Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned | ComponentFlags.Hidden;
	}

	void Component.ICollisionListener.OnCollisionStart( Collision collision )
	{
#if SERVER
		if ( Networking.IsHost && !GameObject.IsDestroyed ) DrnSafeguardBridge.CollisionStarted( GameObject );
#endif
	}

	// Every removal path (delete, undo, cleanup, disconnect grace, breaking when PropsTakeDamage is on) destroys the root;
	// the ledger's prop count drops here, and its periodic recount catches anything that skipped this.
	protected override void OnDestroy()
	{
#if SERVER
		if ( Networking.IsHost && Scene is { IsDestroyed: false } && BuildLedger.Get( Scene ) is { } protection )
			protection.RootGone( GameObject );
#endif
	}
}
