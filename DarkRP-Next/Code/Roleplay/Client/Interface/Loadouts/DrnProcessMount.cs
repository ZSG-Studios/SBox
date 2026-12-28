#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Opens the processing screen when the host accepts Use on a station (<c>GameManager.ProcessStationOpened</c>, sent after
/// <see cref="DrnProcessingStation"/>'s Press). One per client scene.
/// </summary>
internal sealed class DrnProcessMount : GameObjectSystem
{
	private readonly Action<Guid, Guid, DrnProcessRefusal, string, IReadOnlyList<DrnRecipe>, string, float> opened;

	public DrnProcessMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		opened = Opened;
		GameManager.ProcessStationOpened += opened;
		// Listen from the start, so a refund after a restart (Recovered) is heard before any screen opens.
		DrnProcessing.Subscribe();
	}

	private void Opened( Guid request, Guid station, DrnProcessRefusal code, string kind, IReadOnlyList<DrnRecipe> recipes,
		string running, float secondsLeft )
	{
		// Only the live scene's system answers; others may linger while a scene retires.
		if ( !Scene.IsValid() || Scene.IsDestroyed || !ReferenceEquals( Scene, Game.ActiveScene ) ) return;
		if ( code != DrnProcessRefusal.None )
		{
			// Refused: an open screen shows why; otherwise nothing opens (the host repeats the reason on Start).
			if ( DrnProcessOverlay.Current( Scene ) is not null ) DrnProcessing.Refuse( code );
			else Log.Info( $"[drn.process] {DrnProcessing.Reason( code )}" );
			return;
		}
		var recipe = recipes?.FirstOrDefault( x => x?.Id == running );
		DrnProcessOverlay.Open( station, kind, recipes, null, running, recipe?.Output ?? "", recipe?.OutputQuantity ?? 0, secondsLeft );
	}

	public override void Dispose()
	{
		if ( opened != null ) GameManager.ProcessStationOpened -= opened;
		base.Dispose();
	}
}
#endif
