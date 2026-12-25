using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// No photo mode or stock Sandbox hints in DarkRP Next (project rule 2026-12-18): players reach only
/// DarkRP Next UI. (Upstream Sandbox dropped its free camera in 54b4c49, so there is nothing left to block there.)
/// Everything here goes by input action and hint names only, so it compiles before and after the Sandbox update and never edits Sandbox.
/// <list type="bullet">
/// <item>Upstream PhotoModeSystem toggles on Input.Pressed( "PhotoMode" ) at the end of the update: the press is cleared first.</item>
/// <item>Stock hints (spawn, inspect and pause menus, photo mode, edit selection) are withdrawn and the hint popups
/// switched off; players learn keys from the DarkRP Next intro and roster hint.</item>
/// </list>
/// </summary>
public sealed class DrnPhotoModeBlock : GameObjectSystem<DrnPhotoModeBlock>
{
	internal const string Action = "PhotoMode";
	internal const string Hint = "togglephotomode";
	internal static readonly string[] StockHints =
		{ "openspawnmenu", "openinspectmenu", "openpausemenu", Hint, "editselection" };

	public DrnPhotoModeBlock( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, int.MinValue, Block, "DarkRP Next blocks photo mode" );
	}

	private void Block()
	{
		if ( Application.IsDedicatedServer || Scene.IsEditor ) return;
		KeepVeto();
		// Only when the project defines the action: an unknown one logs "Couldn't find Input Action" every frame,
		// and then upstream's Pressed( Action ) can never be true anyway.
		photoModeAction ??= Input.ActionNames?.Contains( Action ) == true;
		if ( photoModeAction == true ) Input.Clear( Action );
		// The stock vehicle tuning readout stays off (console: sandbox.vehicle.debug).
		if ( FourWheelVehicle.DebugOverlayEnabled ) FourWheelVehicle.DebugOverlayEnabled = false;
		if ( Hints.ShowHints ) Hints.ShowHints = false;
		var hints = Hints.Current;
		if ( hints != null )
			foreach ( var name in StockHints ) hints.Cancel( name );
	}

	// One local, unsaved DrnHudVeto per client scene (stock notices and reticles while our HUD is down).
	private bool? photoModeAction;
	private DrnHudVeto veto;
	private void KeepVeto()
	{
		if ( veto.IsValid() && veto.Active ) return;
		veto = Scene.Get<DrnHudVeto>();
		if ( veto.IsValid() ) return;
		var holder = new GameObject( true, "DarkRP Next HUD veto" );
		holder.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		veto = holder.AddComponent<DrnHudVeto>();
	}

}
