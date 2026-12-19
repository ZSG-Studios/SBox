using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Hosts <see cref="DrnStoreScreen"/> as a full-screen overlay. Opens only on the host's <c>GameManager.StoreOpened</c>
/// (see DrnStoreMount); closes on Escape, the Close button, death, or once the player is clearly away from the counter.
/// The host checks range again on every request (TooFar).
/// </summary>
public sealed partial class DrnStoreOverlay
{
	private const string SheetPath = "/Roleplay/Client/Interface/Pages/Shop/DrnStoreOverlay.razor.scss";
	// Slack over the host's use distance, so a small step never closes it; the host's TooFar is the real rule.
	private const float WalkAwaySlack = 64;

	private DrnStoreSnapshot snapshot;
	private float reach = DrnStoreRules.UseDistance + WalkAwaySlack;

	/// <summary>Show the screen for this store, or refresh it when it is already open.</summary>
	internal static void Open( DrnStoreSnapshot store )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || store is null || store.Site == Guid.Empty ) return;
		var overlay = ActiveOverlay( scene ) as DrnStoreOverlay ?? Switch<DrnStoreOverlay>( store.Title ?? "Store" );
		overlay?.Show( store );
	}

	/// <summary>The open store overlay in this scene, if any.</summary>
	internal static DrnStoreOverlay Current( Scene scene ) => scene.IsValid() ? ActiveOverlay( scene ) as DrnStoreOverlay : null;

	private void Show( DrnStoreSnapshot store )
	{
		snapshot = store;
		// The host's use distance plus slack, or where the player stood if that was further (a lagging position).
		reach = Math.Max( DrnStoreRules.UseDistance + WalkAwaySlack, (DistanceTo( store.Site ) ?? 0) + WalkAwaySlack );
		StateHasChanged();
	}

	private float? DistanceTo( Guid site )
	{
		var found = DrnStoreSite.Find( Scene, site );
		var pawn = Player.FindLocalPlayer();
		return found.IsValid() && pawn.IsValid() ? pawn.WorldPosition.Distance( found.WorldPosition ) : null;
	}

	private protected override bool SessionValid()
	{
		if ( snapshot is not { } store ) return false;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0 && DistanceTo( store.Site ) is { } distance && distance <= reach;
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
