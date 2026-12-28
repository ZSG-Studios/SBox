using DarkRPNext;

// Medical client API and wire (Docs/Business-Plan.md section 3; Code/Roleplay/Modules/Medical/README.md).
// Requests carry only ids and a service: the host resolves the actor from Rpc.Caller and checks life, range, role,
// duty and money itself (GameManager.Medical.Flow.cs). The dedicated host and the editor dev session run the same
// flow; only the business and money backend differs.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>The local player's downed state (death screen: Call EMS, Respawn, ETA), or null while alive.</summary>
	internal static DrnDownedState? LocalDowned { get; private set; }

	/// <summary>Raised after <see cref="LocalDowned"/> changes.</summary>
	internal static event Action MedicalDownedChanged;

	/// <summary>Open EMS calls, pushed to on-duty paramedics whenever they change; empty for everyone else.</summary>
	internal static IReadOnlyList<DrnEmsCall> LocalEmsCalls { get; private set; } = Array.Empty<DrnEmsCall>();

	/// <summary>Raised after <see cref="LocalEmsCalls"/> changes.</summary>
	internal static event Action EmsCallsChanged;

	/// <summary>The care offered to the local player by medical staff, waiting for Accept or Decline; null when none.</summary>
	internal static DrnMedicalOffer? LocalMedicalOffer { get; private set; }

	/// <summary>Raised after <see cref="LocalMedicalOffer"/> changes.</summary>
	internal static event Action MedicalOfferChanged;

	/// <summary>The host accepted Use on an NPC doctor: open the treatment screen.</summary>
	internal static event Action<DrnTreatmentSnapshot> MedicalTreatmentOpened;

	/// <summary>The outcome of one medical request: request id, action, refusal (None = done) and an optional English detail.</summary>
	internal static event Action<Guid, DrnMedicalAction, DrnMedicalRefusal, string> MedicalResultReply;

	private long lastMedicalNotice;
#endif

	// ------------------------------------------------------------------ requests

	/// <summary>Use on an NPC doctor. Answered by <c>MedicalTreatmentOpened</c> or a refusal (Open).</summary>
	internal static void RequestTreatmentOpen( Guid npc )
	{
		if ( npc != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.Open, npc, Guid.NewGuid(), 0, 0 );
	}

	/// <summary>Buy Heal or Treat from the NPC doctor you opened. Answered by <c>MedicalResultReply</c> (Treat).</summary>
	internal static void RequestNpcTreatment( Guid npc, DrnMedicalService service, Guid request )
	{
		if ( npc != Guid.Empty && request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.Treat, npc, request, 0, (byte)service );
	}

	/// <summary>
	/// Staff: offer Heal or Treat to a living patient, or Revive to a downed one. <paramref name="patient"/> is a SteamID64,
	/// or 0 for the one you face (living) or the nearest body (revive). The patient accepts or declines. Answered by
	/// <c>MedicalResultReply</c> (Offer), then again (Accept or Decline) when the patient answers.
	/// </summary>
	internal static void RequestMedicalOffer( DrnMedicalService service, long patient, Guid request )
	{
		if ( request != Guid.Empty && patient >= 0 ) Current?.MedicalRequest( (byte)DrnMedicalAction.Offer, Guid.Empty, request, patient, (byte)service );
	}

	/// <summary>Patient: accept or decline <c>LocalMedicalOffer</c>. Answered by <c>MedicalResultReply</c>.</summary>
	internal static void RequestMedicalOfferAnswer( Guid offer, bool accept, Guid request )
	{
		if ( offer != Guid.Empty && request != Guid.Empty )
			Current?.MedicalRequest( (byte)(accept ? DrnMedicalAction.Accept : DrnMedicalAction.Decline), offer, request, 0, 0 );
	}

	/// <summary>
	/// Call EMS. Downed: for yourself. Alive (the menu): for the nearest downed player within the witness range, or for
	/// <paramref name="patient"/> (SteamID64) when given. The patient pays the call-out fee on revive. Answered by
	/// <c>MedicalResultReply</c> (Call).
	/// </summary>
	internal static void RequestEmsCall( Guid request, long patient = 0 )
	{
		if ( request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.Call, Guid.Empty, request, Math.Max( 0, patient ), 0 );
	}

	/// <summary>Downed player: withdraw the EMS call.</summary>
	internal static void RequestEmsCancel( Guid request )
	{
		if ( request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.CancelCall, Guid.Empty, request, 0, 0 );
	}

	/// <summary>Downed player: stop waiting and respawn now (cancels any call).</summary>
	internal static void RequestMedicalGiveUp( Guid request )
	{
		if ( request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.GiveUp, Guid.Empty, request, 0, 0 );
	}

	/// <summary>On-duty paramedic: refresh <c>LocalEmsCalls</c> now (it is also pushed on every change).</summary>
	internal static void RequestEmsCalls( Guid request )
	{
		if ( request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.Calls, Guid.Empty, request, 0, 0 );
	}

	/// <summary>On-duty paramedic: take a call. Answered by <c>MedicalResultReply</c> (AcceptCall).</summary>
	internal static void RequestEmsAccept( Guid call, Guid request )
	{
		if ( call != Guid.Empty && request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.AcceptCall, call, request, 0, 0 );
	}

	/// <summary>On-duty paramedic at the body: revive the caller and charge the call-out fee. Answered by <c>MedicalResultReply</c> (Revive).</summary>
	internal static void RequestEmsRevive( Guid call, Guid request )
	{
		if ( call != Guid.Empty && request != Guid.Empty ) Current?.MedicalRequest( (byte)DrnMedicalAction.Revive, call, request, 0, 0 );
	}

	// ------------------------------------------------------------------ console

	[ConCmd( "rp_ems_call", Help = "While down: call EMS for yourself. Alive: call EMS for the nearest downed player. A paramedic (or the ambulance crew) revives them for the call-out fee." )]
	public static void EmsCallCommand() => RequestEmsCall( Guid.NewGuid() );

	[ConCmd( "rp_ems_cancel", Help = "While down: withdraw your EMS call." )]
	public static void EmsCancelCommand() => RequestEmsCancel( Guid.NewGuid() );

	[ConCmd( "rp_medical_respawn", Help = "While down: stop waiting for a revive and respawn now." )]
	public static void MedicalRespawnCommand() => RequestMedicalGiveUp( Guid.NewGuid() );

	[ConCmd( "rp_ems_calls", Help = "On duty as a paramedic: list open EMS calls with directions." )]
	public static void EmsCallsCommand()
	{
#if !SERVER
		RequestEmsCalls( Guid.NewGuid() );
		LogLocalCalls();
#endif
	}

	[ConCmd( "rp_ems_accept", Help = "On duty as a paramedic: take an EMS call, by its number in rp_ems_calls (default: the oldest waiting)." )]
	public static void EmsAcceptCommand( int number = 0 )
	{
#if !SERVER
		if ( LocalCall( number, false ) is { } call ) RequestEmsAccept( call.Id, Guid.NewGuid() );
		else Log.Info( "No open EMS call. Use rp_ems_calls." );
#endif
	}

	[ConCmd( "rp_ems_revive", Help = "On duty as a paramedic at the body: revive the caller, by number in rp_ems_calls (default: your call)." )]
	public static void EmsReviveCommand( int number = 0 )
	{
#if !SERVER
		if ( LocalCall( number, true ) is { } call ) RequestEmsRevive( call.Id, Guid.NewGuid() );
		else Log.Info( "No EMS call to revive. Accept one with rp_ems_accept." );
#endif
	}

	[ConCmd( "rp_medical_offer", Help = "Medical staff on duty: rp_medical_offer <heal|treat|revive> [SteamID64]. Offers care to the player you face (or the nearest body for revive)." )]
	public static void MedicalOfferCommand( string service = "", string patient = "" )
	{
		var parsed = DrnMedicalRules.ParseService( service );
		long target = 0;
		if ( parsed is null or DrnMedicalService.Callout || (patient.Length > 0 && !long.TryParse( patient, out target )) )
		{
			Log.Info( "Usage: rp_medical_offer <heal|treat|revive> [SteamID64]" );
			return;
		}
		RequestMedicalOffer( parsed.Value, target, Guid.NewGuid() );
	}

	[ConCmd( "rp_medical_accept", Help = "Accept the care a doctor, nurse or paramedic offered you." )]
	public static void MedicalAcceptCommand()
	{
#if !SERVER
		if ( LocalMedicalOffer is { } offer ) RequestMedicalOfferAnswer( offer.Id, true, Guid.NewGuid() );
		else Log.Info( "No care is on offer." );
#endif
	}

	[ConCmd( "rp_medical_decline", Help = "Decline the care offered to you." )]
	public static void MedicalDeclineCommand()
	{
#if !SERVER
		if ( LocalMedicalOffer is { } offer ) RequestMedicalOfferAnswer( offer.Id, false, Guid.NewGuid() );
#endif
	}

#if !SERVER
	private static DrnEmsCall? LocalCall( int number, bool mine )
	{
		var calls = LocalEmsCalls;
		if ( number > 0 ) return number <= calls.Count ? calls[number - 1] : null;
		var account = Connection.Local?.SteamId.Value ?? 0;
		var own = calls.FirstOrDefault( c => c.State == DrnEmsCallState.Accepted && c.Responder == account );
		if ( mine && own.Id != Guid.Empty ) return own;
		var open = calls.Where( c => c.State != DrnEmsCallState.Accepted ).ToArray();
		return open.Length > 0 ? open[0] : null;
	}

	private static void LogLocalCalls()
	{
		var calls = LocalEmsCalls;
		var me = Player.FindLocalPlayer();
		if ( calls.Count == 0 ) { Log.Info( "No open EMS calls." ); return; }
		for ( var i = 0; i < calls.Count; i++ )
		{
			var c = calls[i];
			var where = me.IsValid() ? DrnMedicalRules.Directions( me.WorldPosition.x, me.WorldPosition.y, me.WorldPosition.z, c.X, c.Y, c.Z ) : "";
			Log.Info( $"{i + 1}. {c.PatientName}: {where}, {DrnMedicalText.CallState( c.State )}"
				+ (c.State == DrnEmsCallState.Accepted ? $" ({c.ResponderName})" : "") + $", {DrnMoney.Text( c.Fee )}" );
		}
	}
#endif

	// ------------------------------------------------------------------ wire

	[Rpc.Host]
	private void MedicalRequest( byte action, Guid subject, Guid request, long target, byte service )
	{
#if SERVER
		if ( !Enum.IsDefined( typeof( DrnMedicalAction ), action ) ) return;
		MedicalHandle( Rpc.Caller, (DrnMedicalAction)action, subject, request, target, service );
#else
		DevMedicalRequest( action, subject, request, target, service );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMedicalResult( Guid recipient, Guid request, byte action, byte refusal, string detail )
	{
#if !SERVER
		if ( !MedicalReplyFor( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnMedicalAction ), action ) || !Enum.IsDefined( typeof( DrnMedicalRefusal ), refusal ) ) return;
		var text = string.IsNullOrEmpty( detail ) ? DrnMedicalText.Reason( (DrnMedicalRefusal)refusal ) : DrnMedicalWire.Text( detail );
		Log.Info( $"[medical] {(DrnMedicalAction)action}: {text}" );
		MedicalResultReply?.Invoke( request, (DrnMedicalAction)action, (DrnMedicalRefusal)refusal, text );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTreatmentOpened( Guid recipient, Guid npc, string business, string title, int health, int maxHealth, int healPoints, string options )
	{
#if !SERVER
		if ( !MedicalReplyFor( recipient ) || npc == Guid.Empty ) return;
		MedicalTreatmentOpened?.Invoke( new DrnTreatmentSnapshot( npc, DrnMedicalWire.Text( business ), DrnMedicalWire.Text( title ),
			Math.Max( 0, health ), Math.Max( 1, maxHealth ), Math.Max( 0, healPoints ), DrnMedicalWire.UnpackOptions( options ) ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMedicalState( Guid recipient, long notice, string downed, string calls, string offer )
	{
#if !SERVER
		if ( !MedicalReplyFor( recipient ) || notice <= lastMedicalNotice ) return;
		lastMedicalNotice = notice;
		var nextDowned = DrnMedicalWire.UnpackDowned( downed ) is { Downed: true } d ? d : (DrnDownedState?)null;
		if ( !Equals( nextDowned, LocalDowned ) ) { LocalDowned = nextDowned; MedicalDownedChanged?.Invoke(); }
		var nextCalls = DrnMedicalWire.UnpackCalls( calls );
		if ( !nextCalls.SequenceEqual( LocalEmsCalls ) ) { LocalEmsCalls = nextCalls; EmsCallsChanged?.Invoke(); }
		var nextOffer = DrnMedicalWire.UnpackOffer( offer );
		if ( !Equals( nextOffer, LocalMedicalOffer ) ) { LocalMedicalOffer = nextOffer; MedicalOfferChanged?.Invoke(); }
#endif
	}

#if !SERVER
	// Joined clients only, plus the editor host in a dev session (see HostIgnoresOwnReplies).
	private bool MedicalReplyFor( Guid recipient ) =>
		recipient != Guid.Empty && !HostIgnoresOwnReplies && HasLocalRecipient( recipient );
#endif
}
