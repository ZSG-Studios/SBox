namespace DarkRPNext;

/// <summary>
/// Keeps dropped cash and items through a whole-map cleanup (user, 2026-12-22): they are players' money and goods, not
/// loose props. They stay where they lie, so pickup, merging and the despawn timer go on as before.
/// </summary>
internal sealed class DrnPickupKeep( Scene scene ) : GameObjectSystem<DrnPickupKeep>( scene ), ICleanupEvents
{
	void ICleanupEvents.OnCleaningUp( CleanupEvent e )
	{
		if ( e.Client is not null || e.Objects is null || !Networking.IsHost ) return;
		// Every pickup carries its component on its root object (IDrnSafePickup).
		e.Objects.RemoveAll( go => go.IsValid() && go.Components.Get<IDrnSafePickup>( true ) is not null );
	}
}
