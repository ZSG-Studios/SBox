using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Hosts <see cref="DrnProcessScreen"/> as a full-screen overlay for one processing station. Opens when the host accepts
/// Use on a station (<see cref="Open"/>); closes on Escape, the Close button, death, or once the player is clearly away
/// from the station. A recipe left running keeps running on the host, which refunds it if the player wanders off.
/// </summary>
public sealed partial class DrnProcessOverlay
{
	private const string SheetPath = "/Roleplay/Client/Interface/Loadouts/DrnProcessOverlay.razor.scss";
	// The host's leash while a recipe runs is 250; a little slack so a small step never closes the screen first.
	private const float Reach = 280;

	/// <summary>
	/// Show the screen for a station, or refresh it when it is already open. <paramref name="runningRecipe"/> and
	/// <paramref name="secondsLeft"/> name a recipe already running for this player.
	/// </summary>
	internal static void Open( Guid station, string kind, System.Collections.Generic.IReadOnlyList<DrnRecipe> recipes,
		System.Collections.Generic.IEnumerable<string> locked, string runningRecipe = "", string output = "", int units = 0,
		float secondsLeft = 0 )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || station == Guid.Empty ) return;
		var overlay = ActiveOverlay( scene ) as DrnProcessOverlay ?? Switch<DrnProcessOverlay>( "Processing" );
		if ( overlay is null ) return;
		DrnProcessing.Show( station, kind, recipes, locked, runningRecipe, output, units, secondsLeft );
		overlay.StateHasChanged();
	}

	/// <summary>The open processing overlay in this scene, if any.</summary>
	internal static DrnProcessOverlay Current( Scene scene ) => scene.IsValid() ? ActiveOverlay( scene ) as DrnProcessOverlay : null;

	private float? Distance()
	{
		var station = Scene.Directory.FindByGuid( DrnProcessing.Station );
		var pawn = Player.FindLocalPlayer();
		return station.IsValid() && pawn.IsValid() ? pawn.WorldPosition.Distance( station.WorldPosition ) : null;
	}

	private protected override bool SessionValid()
	{
		if ( DrnProcessing.Station == Guid.Empty ) return false;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0 && Distance() is { } distance && distance <= Reach;
	}

	protected override void OnDestroy()
	{
		DrnProcessing.Hide();
		base.OnDestroy();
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

	protected override int BuildHash() => HashCode.Combine( DrnProcessing.Station );
}
