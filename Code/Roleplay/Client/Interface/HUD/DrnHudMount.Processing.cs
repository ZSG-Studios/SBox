#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Processing news while the processing screen is closed (UI Inventory d4c80045): the host refusing to open a station
// (ProcessStationOpened with a reason), a refused start or cancel, a stop with items given back (ProcessUpdate Refused,
// Refunded), and a finished batch. Each is a short notice in UI Inventory's own wording (DrnProcessing.Reason); while
// the screen is open it says these itself, so nothing shows twice.
internal sealed partial class DrnHudMount
{
	private static bool processHeard;
	internal const float ProcessNoticeSeconds = 3;

	private static bool ProcessScreenOpen() => Game.ActiveScene is { } scene && DrnProcessOverlay.Current( scene ) is not null;

	private static void ProcessOpened( Guid request, Guid station, DrnProcessRefusal code, string kind,
		IReadOnlyList<DrnRecipe> recipes, string running, float secondsLeft )
	{
		if ( code == DrnProcessRefusal.None || ProcessScreenOpen() ) return;
		Notices.AddNotice( "block", new Color( 1f, 0.85f, 0.2f ), DrnProcessing.Reason( code ), ProcessNoticeSeconds );
	}

	private static void ProcessChanged( Guid request, DrnProcessStage stage, DrnProcessRefusal code, string recipeId,
		string output, int units, float secondsLeft )
	{
		if ( ProcessScreenOpen() ) return;
		switch ( stage )
		{
			case DrnProcessStage.Refused:
			case DrnProcessStage.Refunded when code != DrnProcessRefusal.Cancelled:
				Notices.AddNotice( "block", new Color( 1f, 0.85f, 0.2f ), DrnProcessing.Reason( code ), ProcessNoticeSeconds );
				break;
			case DrnProcessStage.Finished:
				var accent = Color.TryParse( DrnTheme.Current?.Accent, out var c ) ? c : Color.White;
				Notices.AddNotice( "check_circle", accent,
					$"Made {(units > 1 ? $"{units} × " : "")}{DrnItemPresentation.Name( output )}.", ProcessNoticeSeconds );
				break;
		}
	}

	// Editor dev session only: rp_dev_hud_process open <reason> | refused <reason> | refunded <reason> | finished runs the same
	// handlers as the host's replies (reason = a DrnProcessRefusal name). DrnDevSession.Active is false outside the editor.
	[ConCmd( "rp_dev_hud_process", Help = "Editor dev session: HUD processing notice: open|refused|refunded <DrnProcessRefusal name>, or finished." )]
	public static void DevProcess( string stage, string reason = "" )
	{
		if ( !DrnDevSession.Active ) return;
		var code = Enum.TryParse<DrnProcessRefusal>( reason, true, out var parsed ) ? parsed : DrnProcessRefusal.WrongStation;
		switch ( stage )
		{
			case "open": ProcessOpened( Guid.Empty, Guid.Empty, code == DrnProcessRefusal.None ? DrnProcessRefusal.Busy : code, "", null, "", 0 ); break;
			case "refused": ProcessChanged( Guid.Empty, DrnProcessStage.Refused, code, "", "", 0, 0 ); break;
			case "refunded": ProcessChanged( Guid.Empty, DrnProcessStage.Refunded, code == DrnProcessRefusal.WrongStation ? DrnProcessRefusal.Interrupted : code, "", "", 0, 0 ); break;
			case "finished": ProcessChanged( Guid.Empty, DrnProcessStage.Finished, DrnProcessRefusal.None, "", "drn.bread", 2, 0 ); break;
			default: Log.Info( "Use open, refused, refunded or finished." ); break;
		}
	}

	// Once per load; removing first keeps a hotload from adding the handler twice.
	private static void HearProcessing()
	{
		if ( processHeard ) return;
		processHeard = true;
		GameManager.ProcessStationOpened -= ProcessOpened;
		GameManager.ProcessStationOpened += ProcessOpened;
		GameManager.ProcessUpdate -= ProcessChanged;
		GameManager.ProcessUpdate += ProcessChanged;
	}
}
#endif
