using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Hosts <see cref="DrnAtmScreen"/> as a full-screen overlay. Opens only on the host's <c>GameManager.AtmOpened</c>
/// (see DrnAtmMount); closes on Escape, the Close button, death, or once the player is clearly out of
/// the ATM's reach. The host checks range again on every request (TooFar).
/// </summary>
public sealed partial class DrnAtmOverlay
{
	private const string SheetPath = "/Roleplay/Client/Interface/Pages/Payments/DrnAtmOverlay.razor.scss";
	// Slack over the host's use distance, so a small step never closes it; the host's TooFar is the real rule.
	private const float WalkAwaySlack = 48;
	private const float MinimumReach = 128;

	private DrnAtmSnapshot? snapshot;
	private float reach = MinimumReach;

	/// <summary>Show the screen for this ATM, or refresh it when it is already open.</summary>
	internal static void Open( DrnAtmSnapshot atm )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || atm.Atm == Guid.Empty ) return;
		var overlay = ActiveOverlay( scene ) as DrnAtmOverlay ?? Switch<DrnAtmOverlay>( "ATM" );
		overlay?.Show( atm );
	}

	/// <summary>The open ATM overlay in this scene, if any.</summary>
	internal static DrnAtmOverlay Current( Scene scene ) => scene.IsValid() ? ActiveOverlay( scene ) as DrnAtmOverlay : null;

	private void Show( DrnAtmSnapshot atm )
	{
		snapshot = atm;
		// The host's use distance plus slack, or where the player stood if that was further (a lagging position).
		reach = Math.Max( atm.UseDistance > 0 ? atm.UseDistance + WalkAwaySlack : MinimumReach,
			(DistanceTo( atm.Atm ) ?? 0) + WalkAwaySlack );
		StateHasChanged();
	}

	private float? DistanceTo( Guid atm )
	{
		var found = DrnAtm.Find( Scene, atm );
		var pawn = Player.FindLocalPlayer();
		return found.IsValid() && pawn.IsValid() ? pawn.WorldPosition.Distance( found.WorldPosition ) : null;
	}

	private protected override bool SessionValid()
	{
		if ( snapshot is not { } atm ) return false;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0 && DistanceTo( atm.Atm ) is { } distance && distance <= reach;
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

	protected override int BuildHash() => HashCode.Combine( snapshot );
}
