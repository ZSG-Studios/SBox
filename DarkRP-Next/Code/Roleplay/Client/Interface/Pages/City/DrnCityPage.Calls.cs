using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Places' emergency calls for on-duty paramedics (Medical's LocalEmsCalls, pushed by the host; empty for
/// everyone else). Each call is a row with the patient, its state and how far and which way it is: directions on the
/// menu, never a world marker. Accept and Revive stay in UI Commerce's Care tab.</summary>
public partial class DrnCityPage
{
	private readonly record struct CallView( DrnEmsCall Call, PlaceView Where, bool Mine );

	private List<CallView> EmsCalls()
	{
#if SERVER
		return new List<CallView>();
#else
		var calls = GameManager.LocalEmsCalls;
		if ( calls is null || calls.Count == 0 ) return new List<CallView>();
		var player = Player.FindLocalPlayer();
		var have = player.IsValid();
		var at = have ? player.WorldPosition : Vector3.Zero;
		var yaw = have ? player.EyeTransform.Rotation.Yaw() : 0f;
		var me = Connection.Local is { } local ? (long)local.SteamId.Value : 0;
		return calls.Select( c => new CallView( c,
				View( new DrnBusinessDirectoryRow( c.Id.ToString(), c.PatientName, "", DrnBusinessGroup.Medical, 0, "", true,
					DrnBusinessStaffing.Npc, 0, true, 0, true, c.X, c.Y, c.Z ), have, at, yaw ),
				me != 0 && c.Responder == me ) )
			.OrderByDescending( v => v.Mine ).ThenBy( v => v.Where.Metres < 0 ? int.MaxValue : v.Where.Metres )
			.ToList();
#endif
	}

	private static string CallTitle( DrnEmsCall call ) => string.IsNullOrWhiteSpace( call.PatientName ) ? "Patient" : call.PatientName;

	private static string CallDetail( CallView view )
	{
		var call = view.Call;
		var state = view.Mine ? "You're responding" :
			call.State == DrnEmsCallState.Accepted && !string.IsNullOrWhiteSpace( call.ResponderName ) ? $"{call.ResponderName} is responding" :
			DrnMedicalText.CallState( call.State );
		return call.Fee > 0 ? $"{state} · {DrnFormat.Money( call.Fee )}" : state;
	}

	private static (string Text, DrnBadge.Tone Tone) CallBadge( CallView view ) =>
		view.Mine ? ("Yours", DrnBadge.Tone.Accent)
		: view.Call.State == DrnEmsCallState.Waiting ? ("Waiting", DrnBadge.Tone.Warning)
		: view.Call.State == DrnEmsCallState.NpcDispatched ? ("NPC crew", DrnBadge.Tone.Neutral)
		: ("Taken", DrnBadge.Tone.Neutral);

	/// <summary>Redraw Places when the host pushes new calls.</summary>
	private void CallsChanged() => Changed();

	/// <summary>Opens the M menu on City's Permits tab (permit desk NPCs). Same pattern as <see cref="OpenNotices"/>.</summary>
	internal static bool OpenPermits()
	{
		pendingTab = PermitsTab;
		if ( livePage.IsValid() && !livePage.IsDeleting ) return true;
		if ( DrnMenu.ShowPage( "city" ) ) return true;
		pendingTab = null;
		return false;
	}
}
