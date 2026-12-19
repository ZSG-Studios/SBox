#if !SERVER
using System;

namespace DarkRPNext.Client;

/// <summary>Opens the ATM screen when the host accepts Use on an ATM (<c>GameManager.AtmOpened</c>). One per client scene.</summary>
internal sealed class DrnAtmMount : GameObjectSystem
{
	private readonly Action<DrnAtmSnapshot> opened;

	public DrnAtmMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		opened = Opened;
		GameManager.AtmOpened += opened;
	}

	private void Opened( DrnAtmSnapshot atm )
	{
		// Only the live scene's system answers; others may linger while a scene retires.
		if ( Scene.IsValid() && !Scene.IsDestroyed && ReferenceEquals( Scene, Game.ActiveScene ) ) DrnAtmOverlay.Open( atm );
	}

	public override void Dispose()
	{
		if ( opened != null ) GameManager.AtmOpened -= opened;
		base.Dispose();
	}
}
#endif
