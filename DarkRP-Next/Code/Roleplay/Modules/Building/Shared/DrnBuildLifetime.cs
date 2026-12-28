namespace DarkRPNext;

/// <summary>
/// Host-only, on one player-made root: keeps the build count current when it disappears, and refuses a physgun grab or
/// hand carry by someone who may not touch it (BuildLedger.MayHandle).
/// </summary>
[Hide]
public sealed partial class DrnBuildLifetime : Component, Component.ICollisionListener, IPhysgunEvent, ICarryEvent
{
#if SERVER
	internal static Action<GameObject> CollisionStarted { get; set; }
#endif

	protected override void OnAwake()
	{
		Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned | ComponentFlags.Hidden;
	}

	void Component.ICollisionListener.OnCollisionStart( Collision collision )
	{
#if SERVER
		if ( Networking.IsHost && !GameObject.IsDestroyed ) CollisionStarted?.Invoke( GameObject );
#endif
	}

	// Activity log (Docs/Logging.md): grabbing something that is someone else's.
	partial void LogGrab( IPhysgunEvent.GrabEvent e );
	void IPhysgunEvent.OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
#if SERVER
		if ( !e.Cancelled && Refused( e.Grabber ) ) e.Cancelled = true;
		LogGrab( e );
#endif
	}

	void ICarryEvent.OnCarryGrab( PlayerCarryEvent e )
	{
#if SERVER
		if ( e is { Cancelled: false } && Refused( e.Player?.Network.Owner ) ) e.Cancelled = true;
#endif
	}

#if SERVER
	private bool Refused( Connection actor )
	{
		if ( !Networking.IsHost || actor is null || BuildLedger.Get( Scene ) is not { } protection
			|| protection.MayHandle( GameObject, actor ) ) return false;
		BuildLedger.HandlingRefused?.Invoke( actor );
		return true;
	}
#endif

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
