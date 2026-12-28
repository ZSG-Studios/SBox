using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Hosts <see cref="DrnServiceDeskScreen"/> as a full-screen overlay. Opens only on the host's
/// <c>GameManager.ServiceDeskOpened</c> (see DrnServiceDeskMount); closes on Escape, Close, death, or once the player is
/// clearly away from the NPC. The host checks range again on every request (TooFar).
/// </summary>
public sealed partial class DrnServiceDeskOverlay
{
	private const string SheetPath = "/Roleplay/Modules/Services/Client/DrnServiceDeskOverlay.razor.scss";
	// The host's Use reach (GameManager.ServiceUseReach 200) plus slack, so a small step never closes it.
	private const float UseReach = 200;
	private const float WalkAwaySlack = 64;

	private DrnServiceDesk? desk;
	private float reach = UseReach + WalkAwaySlack;

	/// <summary>Show the screen for this NPC, or refresh it when it is already open.</summary>
	internal static void Open( DrnServiceDesk opened )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || opened.Npc == Guid.Empty ) return;
		var overlay = ActiveOverlay( scene ) as DrnServiceDeskOverlay ?? Switch<DrnServiceDeskOverlay>( opened.Title ?? "Service" );
		overlay?.Show( opened );
	}

	private void Show( DrnServiceDesk opened )
	{
		desk = opened;
		reach = Math.Max( UseReach + WalkAwaySlack, (DistanceTo( opened.Npc ) ?? 0) + WalkAwaySlack );
		StateHasChanged();
	}

	private float? DistanceTo( Guid npc )
	{
		var found = Scene.Directory.FindByGuid( npc );
		var pawn = Player.FindLocalPlayer();
		return found.IsValid() && pawn.IsValid() ? pawn.WorldPosition.Distance( found.WorldPosition ) : null;
	}

	private protected override bool SessionValid()
	{
		if ( desk is not { } open ) return false;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0 && DistanceTo( open.Npc ) is { } distance && distance <= reach;
	}

#if !SERVER
	private Panel sheetRoot;

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		// Overlay roots can be replaced without a new visit; load the sheet once per root.
		if ( Panel.IsValid() && !ReferenceEquals( sheetRoot, Panel ) )
		{
			sheetRoot = Panel;
			Panel.StyleSheet.Load( SheetPath );
		}
	}
#endif

	protected override int BuildHash() => HashCode.Combine( desk );
}
