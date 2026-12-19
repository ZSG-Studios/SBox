#if !SERVER
using System;

namespace DarkRPNext.Client;

/// <summary>Opens the store screen when the host accepts Use on a store counter or clerk (<c>GameManager.StoreOpened</c>). One per client scene.</summary>
internal sealed class DrnStoreMount : GameObjectSystem
{
	private readonly Action<DrnStoreSnapshot> opened;

	public DrnStoreMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		opened = Opened;
		GameManager.StoreOpened += opened;
	}

	private void Opened( DrnStoreSnapshot store )
	{
		// Only the live scene's system answers; others may linger while a scene retires.
		if ( Scene.IsValid() && !Scene.IsDestroyed && ReferenceEquals( Scene, Game.ActiveScene ) ) DrnStoreOverlay.Open( store );
	}

	public override void Dispose()
	{
		if ( opened != null ) GameManager.StoreOpened -= opened;
		base.Dispose();
	}
}
#endif
