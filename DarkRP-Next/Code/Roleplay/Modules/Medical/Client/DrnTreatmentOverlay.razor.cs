using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Hosts <see cref="DrnTreatmentScreen"/> as a full-screen overlay. Opens only on the host's
/// <c>GameManager.MedicalTreatmentOpened</c> (see DrnMedicalMount); closes on Escape, the Close button, death, or once
/// the player is clearly away from the doctor. The host checks range again on every request (TooFar).
/// </summary>
public sealed partial class DrnTreatmentOverlay
{
	private const string SheetPath = "/Roleplay/Modules/Medical/Client/DrnTreatmentOverlay.razor.scss";
	// The host's default use range (MedicalPolicy UseRange 140) plus slack, so a small step never closes it.
	private const float UseReach = 140;
	private const float WalkAwaySlack = 64;

	private DrnTreatmentSnapshot? snapshot;
	private float reach = UseReach + WalkAwaySlack;

	/// <summary>Show the screen for this doctor, or refresh it when it is already open.</summary>
	internal static void Open( DrnTreatmentSnapshot treatment )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || treatment.Npc == Guid.Empty ) return;
		var overlay = ActiveOverlay( scene ) as DrnTreatmentOverlay ?? Switch<DrnTreatmentOverlay>( treatment.Title ?? "Doctor" );
		overlay?.Show( treatment );
	}

	private void Show( DrnTreatmentSnapshot treatment )
	{
		snapshot = treatment;
		reach = Math.Max( UseReach + WalkAwaySlack, (DistanceTo( treatment.Npc ) ?? 0) + WalkAwaySlack );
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
		if ( snapshot is not { } treatment ) return false;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0 && DistanceTo( treatment.Npc ) is { } distance && distance <= reach;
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
