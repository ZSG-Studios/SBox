using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Business page: the Care tab for Medical businesses (Docs/Business-Plan.md section 3, Modules/Medical/README.md).
/// EMS calls come from <c>GameManager.LocalEmsCalls</c> (pushed to on-duty paramedics, <c>EmsCallsChanged</c>) with
/// directions from <c>DrnMedicalRules.Directions</c>; Accept and Revive are <c>RequestEmsAccept</c>/<c>RequestEmsRevive</c>.
/// Offering care is <c>RequestMedicalOffer( service, 0 )</c>: the player you face, or the nearest body for a revive.
/// Every answer comes on <c>MedicalResultReply</c> with ready text; an offer gets a second reply when the patient answers.
/// </summary>
public partial class DrnBusinessPage
{
	private Guid careRequest;
	private string careKey;
	private double careSince;
#if !SERVER
	private bool careSubscribed;
#endif

	private static readonly DrnMedicalService[] OfferServices = { DrnMedicalService.Heal, DrnMedicalService.Treat, DrnMedicalService.Revive };

#if !SERVER
	private static IReadOnlyList<DrnEmsCall> EmsCalls => GameManager.LocalEmsCalls;
#else
	private static IReadOnlyList<DrnEmsCall> EmsCalls => Array.Empty<DrnEmsCall>();
#endif

	private bool ShowsCare => overview is { Group: DrnBusinessGroup.Medical };

	// Care the business offers, from its Business services (heal, treat, revive); callouts come only from calls.
	private IReadOnlyList<DrnMedicalService> Offerable =>
		OfferServices.Where( s => services.Any( row => row.Id == DrnMedicalRules.ServiceId( s ) ) ).ToList();

	private int FeeOf( DrnMedicalService service ) =>
		services.FirstOrDefault( row => row.Id == DrnMedicalRules.ServiceId( service ) ).Fee;

	private static string OfferText( DrnMedicalService service ) => service switch
	{
		DrnMedicalService.Heal => "Offer heal",
		DrnMedicalService.Treat => "Offer treatment",
		_ => "Offer revive",
	};

	private static string OfferIcon( DrnMedicalService service ) => service switch
	{
		DrnMedicalService.Revive => "monitor_heart",
		DrnMedicalService.Treat => "medical_services",
		_ => "healing",
	};

	private static string CallDetail( DrnEmsCall call )
	{
		var parts = new List<string>();
		var pawn = Player.FindLocalPlayer();
		if ( pawn.IsValid() )
		{
			var me = pawn.WorldPosition;
			parts.Add( DrnMedicalRules.Directions( me.x, me.y, me.z, call.X, call.Y, call.Z ) );
		}
		parts.Add( call.State == DrnEmsCallState.Accepted && !string.IsNullOrWhiteSpace( call.ResponderName )
			? $"{DrnMedicalText.CallState( call.State )}: {call.ResponderName}" : DrnMedicalText.CallState( call.State ) );
		if ( call.Fee > 0 ) parts.Add( DrnFormat.Money( call.Fee ) );
		return string.Join( " · ", parts );
	}

	private static bool MineToAnswer( DrnEmsCall call ) =>
		call.State == DrnEmsCallState.Accepted && call.Responder == MyAccount;

	private bool CareBusy => careRequest != Guid.Empty;

	private void BeginCare( string key )
	{
		SubscribeCare();
		careRequest = Guid.NewGuid();
		careKey = key;
		careSince = RealTime.NowDouble;
	}

	private void AcceptCall( DrnEmsCall call )
	{
		if ( CareBusy ) return;
		BeginCare( $"accept:{call.Id}" );
#if !SERVER
		GameManager.RequestEmsAccept( call.Id, careRequest );
#endif
	}

	private void ReviveCall( DrnEmsCall call )
	{
		if ( CareBusy ) return;
		BeginCare( $"revive:{call.Id}" );
#if !SERVER
		GameManager.RequestEmsRevive( call.Id, careRequest );
#endif
	}

	private void RefreshCalls()
	{
		if ( CareBusy ) return;
		BeginCare( "calls" );
#if !SERVER
		GameManager.RequestEmsCalls( careRequest );
#endif
	}

	// An offer gets two replies with one id: the offer sent, then the patient's answer. Keep listening for the second.
	private Guid offerRequest;

	private void Offer( DrnMedicalService service )
	{
		if ( CareBusy ) return;
		BeginCare( $"offer:{service}" );
		offerRequest = careRequest;
#if !SERVER
		GameManager.RequestMedicalOffer( service, 0, careRequest );
#endif
	}

	private void ReceiveCare( Guid request, DrnMedicalAction action, DrnMedicalRefusal refusal, string text )
	{
		if ( request == Guid.Empty || (request != careRequest && request != offerRequest) ) return;
		if ( request == careRequest ) { careRequest = Guid.Empty; careKey = null; }
		var good = refusal == DrnMedicalRefusal.None;
		DrnNotify.Show( good ? DrnNotifyKind.Success : DrnNotifyKind.Warning,
			!string.IsNullOrWhiteSpace( text ) ? text : good ? "Done." : DrnMedicalText.Reason( refusal ), key: "business-care" );
		// The patient answered, or the offer failed: nothing more comes for this id.
		if ( action is DrnMedicalAction.Accept or DrnMedicalAction.Decline || !good ) offerRequest = Guid.Empty;
		if ( good && action is DrnMedicalAction.Accept or DrnMedicalAction.Revive ) LoadOverview();
	}

	private void TickCare()
	{
		if ( CareBusy && RealTime.NowDouble - careSince > ReplySeconds )
		{
			careRequest = Guid.Empty;
			careKey = null;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the server. Try again.", key: "business-care" );
		}
	}

	private void HashCare( ref HashCode hash )
	{
		hash.Add( careKey );
		foreach ( var call in EmsCalls ) hash.Add( call );
		// Directions change as the paramedic moves.
		if ( section == Section.Care && EmsCalls.Count > 0 && Player.FindLocalPlayer() is { } pawn && pawn.IsValid() )
			hash.Add( ((int)(pawn.WorldPosition.x / 200), (int)(pawn.WorldPosition.y / 200)) );
	}

	private void SubscribeCare()
	{
#if !SERVER
		if ( careSubscribed ) return;
		careSubscribed = true;
		GameManager.MedicalResultReply += ReceiveCare;
#endif
	}

	private void UnsubscribeCare()
	{
#if !SERVER
		if ( !careSubscribed ) return;
		careSubscribed = false;
		GameManager.MedicalResultReply -= ReceiveCare;
#endif
	}
}
