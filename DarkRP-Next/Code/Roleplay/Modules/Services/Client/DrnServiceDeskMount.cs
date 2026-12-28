#if !SERVER
using System;

namespace DarkRPNext.Client;

/// <summary>Opens the service NPC screen when the host answers Use on a mechanic or dispatcher (<c>GameManager.ServiceDeskOpened</c>). One per client scene.</summary>
internal sealed class DrnServiceDeskMount : GameObjectSystem
{
	private readonly Action<DrnServiceDesk> opened;

	public DrnServiceDeskMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		opened = Opened;
		GameManager.ServiceDeskOpened += opened;
	}

	private void Opened( DrnServiceDesk desk )
	{
		// Only the live scene's system answers; others may linger while a scene retires.
		if ( Scene.IsValid() && !Scene.IsDestroyed && ReferenceEquals( Scene, Game.ActiveScene ) ) DrnServiceDeskOverlay.Open( desk );
	}

	public override void Dispose()
	{
		if ( opened != null ) GameManager.ServiceDeskOpened -= opened;
		base.Dispose();
	}
}
#endif
