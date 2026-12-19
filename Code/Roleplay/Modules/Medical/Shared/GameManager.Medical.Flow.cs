using DarkRPNext;

// Medical host flow, run by the dedicated host (backend: MedicalBackend.Server.cs, through Businesses) and by the
// editor dev session (backend: GameManager.Medical.Dev.cs). Host and game thread only; inert on clients and on any
// host whose backend is not Active.
//
// Death: a downed player's normal respawn waits HoldSeconds so they can call EMS from the death screen, and for as long
// as an EMS call is open (up to ReviveWindowSeconds). A revive spawns them through Sandbox's own SpawnPlayer, at their
// body, with ReviveHealth: the location comes from OnPlayerRespawning, never from a teleport.
// Money: every fee goes through the backend's Pay, exactly once per receipt; the care is applied only after Pay
// answers None, and only once per receipt.
public sealed partial class GameManager
{
	private readonly MedicalBook medicalBook = new();
	private readonly Dictionary<long, MedicalReviveSpot> medicalRevives = new();
	private readonly Dictionary<Guid, double> medicalRequestAt = new();
	private readonly HashSet<Guid> medicalApplied = new();
	private readonly Queue<Guid> medicalAppliedOrder = new();
	private readonly List<MedicalDoctor> medicalDoctors = new();
	private readonly List<(GameObject Crew, double Until)> medicalCrews = new();
	private readonly Dictionary<long, string> medicalPushed = new();
	private IReadOnlyList<MedicalPost> medicalPostsSpawned;
	private IReadOnlyList<MedicalBay> medicalBaysSpawned;
	private readonly List<AmbulanceSlot> medicalAmbulances = new();
	private double medicalNextTick, medicalNextHandover, medicalNextPush;
	private long medicalNotice, medicalPushedRevision = -1;

	private sealed class MedicalReviveSpot
	{
		internal Vector3 Position;
		internal float Yaw;
		internal double Until;
		internal int Health;
	}

	private sealed class MedicalDoctor
	{
		internal MedicalPost Post;
		internal GameObject Npc;
	}

	/// <summary>Supplies the backend: MedicalBackend.Server.cs on the dedicated host, GameManager.Medical.Dev.cs in the editor.</summary>
	partial void MedicalBackendFor( ref IMedicalBackend backend );

	/// <summary>Dev session: true for a stand-in patient that has no connection (GameManager.Medical.Dev.cs).</summary>
	partial void MedicalIsStandIn( long account, ref bool standIn );

	/// <summary>Dev session: a stand-in patient was revived.</summary>
	partial void MedicalStandInRevived( long account );

	/// <summary>Dev session: stand-in paramedics on duty (accounts with no connection).</summary>
	partial void MedicalStandInResponders( HashSet<long> accounts );

	private HashSet<long> MedicalStandInResponderSet()
	{
		var accounts = new HashSet<long>();
		MedicalStandInResponders( accounts );
		return accounts;
	}

	private IMedicalBackend MedicalHost
	{
		get
		{
			if ( !Networking.IsHost || !Scene.IsValid() || Scene != Game.ActiveScene ) return null;
			IMedicalBackend backend = null;
			MedicalBackendFor( ref backend );
			return backend is { Active: true } ? backend : null;
		}
	}

	/// <summary>Unix seconds with milliseconds: the book's clock, so pushed times stay stable.</summary>
	private static double MedicalNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

	private static long MedicalAccount( Connection c ) => c?.SteamId.Value ?? 0;

	private static Connection MedicalConnection( long account ) =>
		account <= 0 ? null : Connection.All.FirstOrDefault( c => c.SteamId.Value == account && c.IsActive );

	private bool IsMedicalStandIn( long account )
	{
		var standIn = false;
		MedicalIsStandIn( account, ref standIn );
		return standIn;
	}

	// The caller's own live pawn in this scene, or null.
	private Player MedicalPawn( Connection owner )
	{
		if ( owner is null ) return null;
		var pawn = FindLivePlayer( owner );
		return pawn.IsValid() && pawn.Active && pawn.Scene == Scene && pawn.Health >= 1 && ReferenceEquals( pawn.Network.Owner, owner ) ? pawn : null;
	}

	private static bool MedicalInRange( Vector3 a, Vector3 b, int range ) =>
		DrnMedicalRules.InRange( a.x, a.y, a.z, b.x, b.y, b.z, range );

	private static Vector3 BodyOf( MedicalPatient p ) => new( p.X, p.Y, p.Z );

	// A receipt only this account can reach from its own request id, stable across retries of that request.
	private static Guid MedicalReceipt( long account, Guid request )
	{
		var bytes = request.ToByteArray();
		var salt = BitConverter.GetBytes( 0x6D65645F64726E31L ); // "med_drn1"
		var who = BitConverter.GetBytes( account );
		for ( var i = 0; i < 8; i++ ) { bytes[i] ^= who[i]; bytes[i + 8] ^= salt[i]; }
		return new Guid( bytes );
	}

	private void MedicalMarkApplied( Guid receipt )
	{
		if ( !medicalApplied.Add( receipt ) ) return;
		medicalAppliedOrder.Enqueue( receipt );
		while ( medicalAppliedOrder.Count > 4096 ) medicalApplied.Remove( medicalAppliedOrder.Dequeue() );
	}

	private void MedicalReply( Connection to, Guid request, DrnMedicalAction action, DrnMedicalRefusal refusal, string detail = "" )
	{
		if ( to is null || request == Guid.Empty ) return;
		using ( Rpc.FilterInclude( to ) )
			ReceiveMedicalResult( to.Id, request, (byte)action, (byte)refusal, detail ?? "" );
	}

	private static void MedicalNotify( Connection to, string icon, string text )
	{
		if ( to is null || string.IsNullOrEmpty( text ) ) return;
		try { Sandbox.UI.Notices.SendNotice( to, icon, Color.White, text, 7 ); }
		catch ( Exception e ) { Log.Warning( $"[drn.medical] notice skipped: {e.Message}" ); }
	}

	private static string Money( int amount ) => "$" + amount.ToString( "N0", System.Globalization.CultureInfo.InvariantCulture );

	private IEnumerable<Connection> MedicalResponders( IMedicalBackend backend ) =>
		Connection.All.Where( c => c.IsActive && backend.Serving( c, backend.Tuning.EmsBusiness ) );

	private bool MedicalCanCall( IMedicalBackend backend, bool responders, out int fee )
	{
		var ems = backend.Tuning.EmsBusiness;
		fee = backend.Fee( ems, DrnMedicalService.Callout ) ?? 0;
		return backend.MoneyReady && fee > 0 && backend.Staffing( ems ) != DrnBusinessStaffing.Closed && (responders || backend.Tuning.NpcCrew);
	}

	// ------------------------------------------------------------------ requests

	private void MedicalHandle( Connection caller, DrnMedicalAction action, Guid subject, Guid request, long target, byte service )
	{
		if ( caller is null || request == Guid.Empty ) return;
		var backend = MedicalHost;
		if ( backend is null )
		{
			// Only a host that runs medical answers; anywhere else the request is not ours to refuse.
			if ( Networking.IsHost && (Application.IsDedicatedServer || DrnDevSession.Active) ) MedicalReply( caller, request, action, DrnMedicalRefusal.Unavailable );
			return;
		}
		var tuning = backend.Tuning;
		if ( !tuning.Enabled ) { MedicalReply( caller, request, action, DrnMedicalRefusal.Disabled ); return; }
		var now = MedicalNow;
		if ( action != DrnMedicalAction.Calls )
		{
			if ( medicalRequestAt.TryGetValue( caller.Id, out var at ) && now - at < tuning.RequestIntervalMs / 1000.0 && now >= at )
			{
				MedicalReply( caller, request, action, DrnMedicalRefusal.Busy );
				return;
			}
			medicalRequestAt[caller.Id] = now;
		}
		if ( !backend.PlayerReady( caller ) ) { MedicalReply( caller, request, action, DrnMedicalRefusal.Unavailable ); return; }
		var medicalService = Enum.IsDefined( typeof( DrnMedicalService ), service ) ? (DrnMedicalService)service : (DrnMedicalService?)null;
		(DrnMedicalRefusal Refusal, string Detail) result;
		try
		{
			result = action switch
			{
				DrnMedicalAction.Open => MedicalOpen( backend, caller, subject ),
				DrnMedicalAction.Treat => MedicalNpcTreat( backend, caller, subject, medicalService, request ),
				DrnMedicalAction.Offer => MedicalOfferCare( backend, caller, target, medicalService, request ),
				DrnMedicalAction.Accept => MedicalAnswer( backend, caller, subject, true ),
				DrnMedicalAction.Decline => MedicalAnswer( backend, caller, subject, false ),
				DrnMedicalAction.Call => MedicalCallEms( backend, caller, target ),
				DrnMedicalAction.CancelCall => MedicalCancelCall( caller ),
				DrnMedicalAction.GiveUp => MedicalGiveUp( caller ),
				DrnMedicalAction.Calls => MedicalCallList( backend, caller ),
				DrnMedicalAction.AcceptCall => MedicalAcceptCall( backend, caller, subject ),
				DrnMedicalAction.Revive => MedicalReviveCall( backend, caller, subject ),
				_ => (DrnMedicalRefusal.NoService, "")
			};
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.medical] {action} failed: {e.Message}" );
			result = (DrnMedicalRefusal.Unavailable, "");
		}
		MedicalReply( caller, request, action, result.Refusal, result.Detail );
		MedicalPushAll( backend, force: false );
	}

	private MedicalDoctor MedicalDoctorFor( Guid npc ) =>
		npc == Guid.Empty ? null : medicalDoctors.FirstOrDefault( d => d.Npc.IsValid() && d.Npc.Id == npc );

	private (DrnMedicalRefusal, string) MedicalDoctorCheck( IMedicalBackend backend, Connection caller, Guid npc, out Player pawn, out MedicalDoctor doctor )
	{
		pawn = MedicalPawn( caller );
		doctor = MedicalDoctorFor( npc );
		if ( pawn is null ) return (DrnMedicalRefusal.NotAlive, "");
		if ( doctor is null ) return (DrnMedicalRefusal.NoService, "The doctor has stepped away.");
		if ( !MedicalInRange( pawn.WorldPosition, doctor.Npc.WorldPosition, backend.Tuning.UseRange ) ) return (DrnMedicalRefusal.TooFar, "");
		return backend.Staffing( doctor.Post.Business ) switch
		{
			DrnBusinessStaffing.Npc => (DrnMedicalRefusal.None, ""),
			DrnBusinessStaffing.Closed => (DrnMedicalRefusal.Closed, ""),
			_ => (DrnMedicalRefusal.StaffOnDuty, "")
		};
	}

	private (DrnMedicalRefusal, string) MedicalOpen( IMedicalBackend backend, Connection caller, Guid npc )
	{
		var check = MedicalDoctorCheck( backend, caller, npc, out var pawn, out var doctor );
		if ( check.Item1 != DrnMedicalRefusal.None ) return check;
		var business = doctor.Post.Business;
		var options = new[] { DrnMedicalService.Heal, DrnMedicalService.Treat }
			.Select( s => backend.Fee( business, s ) is int fee ? new DrnTreatmentOption( s, DrnMedicalText.Service( s ), fee ) : (DrnTreatmentOption?)null )
			.Where( o => o is not null ).Select( o => o.Value ).ToArray();
		if ( options.Length == 0 ) return (DrnMedicalRefusal.NoService, "");
		using ( Rpc.FilterInclude( caller ) )
			ReceiveTreatmentOpened( caller.Id, npc, business, backend.BusinessName( business ), (int)MathF.Ceiling( pawn.Health ),
				(int)MathF.Ceiling( pawn.MaxHealth ), backend.Tuning.HealPoints, DrnMedicalWire.Pack( options ) );
		return (DrnMedicalRefusal.None, "");
	}

	private (DrnMedicalRefusal, string) MedicalNpcTreat( IMedicalBackend backend, Connection caller, Guid npc, DrnMedicalService? service, Guid request )
	{
		if ( service is not (DrnMedicalService.Heal or DrnMedicalService.Treat) ) return (DrnMedicalRefusal.NoService, "");
		var check = MedicalDoctorCheck( backend, caller, npc, out var pawn, out var doctor );
		if ( check.Item1 != DrnMedicalRefusal.None ) return check;
		var business = doctor.Post.Business;
		if ( backend.Fee( business, service.Value ) is not int fee ) return (DrnMedicalRefusal.NoService, "");
		if ( DrnMedicalRules.HealthAfter( service.Value, pawn.Health, pawn.MaxHealth, backend.Tuning.HealPoints ) is not float after )
			return (DrnMedicalRefusal.FullHealth, "");
		if ( !backend.MoneyReady ) return (DrnMedicalRefusal.Unavailable, "");
		var receipt = MedicalReceipt( MedicalAccount( caller ), request );
		if ( medicalApplied.Contains( receipt ) ) return (DrnMedicalRefusal.Busy, "");
		var paid = backend.Pay( business, null, caller, fee, receipt );
		if ( paid == DrnMedicalRefusal.NotEnoughMoney ) return (paid, $"You need {Money( fee )} in cash or in the bank.");
		if ( paid != DrnMedicalRefusal.None ) return (paid, "");
		MedicalMarkApplied( receipt );
		pawn.Health = after;
		Log.Info( $"[drn.medical] NPC {DrnMedicalRules.ServiceId( service.Value )} for {caller.DisplayName} at {business}: {fee}" );
		return (DrnMedicalRefusal.None, $"{DrnMedicalText.Service( service.Value )} done for {Money( fee )}.");
	}

	private (DrnMedicalRefusal, string) MedicalOfferCare( IMedicalBackend backend, Connection caller, long target, DrnMedicalService? service, Guid request )
	{
		var tuning = backend.Tuning;
		var pawn = MedicalPawn( caller );
		if ( pawn is null ) return (DrnMedicalRefusal.NotAlive, "");
		if ( service is not { } care || care == DrnMedicalService.Callout ) return (DrnMedicalRefusal.NoService, "");
		string business;
		if ( DrnMedicalRules.ForLiving( care ) )
		{
			business = tuning.HospitalBusiness;
			if ( !backend.Serving( caller, business ) ) return (backend.WhyNotServing( caller, business ), "");
		}
		else
		{
			business = backend.Serving( caller, tuning.EmsBusiness ) ? tuning.EmsBusiness
				: backend.Serving( caller, tuning.HospitalBusiness ) ? tuning.HospitalBusiness : null;
			if ( business is null ) return (backend.WhyNotServing( caller, tuning.EmsBusiness ), "");
		}
		if ( backend.Fee( business, care ) is not int fee ) return (DrnMedicalRefusal.NoService, "");
		var me = MedicalAccount( caller );
		Connection patient;
		string patientName;
		if ( DrnMedicalRules.ForLiving( care ) )
		{
			var other = target != 0 ? MedicalPawn( MedicalConnection( target ) ) : FindGiveTarget( pawn, tuning.TreatRange, 0 );
			if ( other is null ) return (DrnMedicalRefusal.NoPatient, "Face the patient, close enough to touch.");
			patient = other.Network.Owner;
			if ( MedicalAccount( patient ) == me ) return (DrnMedicalRefusal.Self, "");
			if ( !MedicalInRange( pawn.WorldPosition, other.WorldPosition, tuning.TreatRange ) ) return (DrnMedicalRefusal.TooFar, "");
			if ( DrnMedicalRules.HealthAfter( care, other.Health, other.MaxHealth, tuning.HealPoints ) is null ) return (DrnMedicalRefusal.FullHealth, "");
			patientName = patient.DisplayName;
		}
		else
		{
			var body = target != 0 ? medicalBook.Get( target )
				: medicalBook.Patients.Where( p => p.Account != me && MedicalInRange( pawn.WorldPosition, BodyOf( p ), tuning.ReviveRange ) )
					.OrderBy( p => pawn.WorldPosition.Distance( BodyOf( p ) ) ).FirstOrDefault();
			if ( body is null ) return (DrnMedicalRefusal.NoPatient, "Stand at the body of a downed player.");
			if ( body.Account == me ) return (DrnMedicalRefusal.Self, "");
			if ( !MedicalInRange( pawn.WorldPosition, BodyOf( body ), tuning.ReviveRange ) ) return (DrnMedicalRefusal.TooFar, "");
			patient = MedicalConnection( body.Account );
			if ( patient is null ) return (DrnMedicalRefusal.NoPatient, "");
			if ( MedicalPawn( patient ) is not null ) return (DrnMedicalRefusal.NotDown, "");
			patientName = body.Name;
		}
		if ( !backend.PlayerReady( patient ) ) return (DrnMedicalRefusal.Unavailable, "");
		var now = MedicalNow;
		var offer = medicalBook.Offer( me, caller.DisplayName, MedicalAccount( patient ), business, backend.BusinessName( business ), care, fee,
			now, (long)now, tuning.OfferSeconds );
		if ( offer is null ) return (DrnMedicalRefusal.NoPatient, "");
		offer.Request = request;
		MedicalNotify( patient, "medical_services",
			$"{caller.DisplayName} offers {DrnMedicalText.Service( care ).ToLowerInvariant()} for {Money( fee )}." );
		return (DrnMedicalRefusal.None, $"Offered {DrnMedicalText.Service( care ).ToLowerInvariant()} to {patientName} for {Money( fee )}.");
	}

	private (DrnMedicalRefusal, string) MedicalAnswer( IMedicalBackend backend, Connection caller, Guid id, bool accept )
	{
		var tuning = backend.Tuning;
		var me = MedicalAccount( caller );
		var offer = medicalBook.TakeOffer( id, me, MedicalNow );
		if ( offer is null ) return (DrnMedicalRefusal.NoOffer, "");
		var staff = MedicalConnection( offer.From );
		var careName = DrnMedicalText.Service( offer.Service ).ToLowerInvariant();
		if ( !accept )
		{
			MedicalReply( staff, offer.Request, DrnMedicalAction.Decline, DrnMedicalRefusal.Declined, $"{caller.DisplayName} declined {careName}." );
			return (DrnMedicalRefusal.None, "Declined.");
		}
		var (refusal, detail) = MedicalGiveCare( backend, offer, staff, caller );
		MedicalReply( staff, offer.Request, DrnMedicalAction.Accept, refusal,
			refusal == DrnMedicalRefusal.None ? $"{caller.DisplayName} accepted {careName} for {Money( offer.Fee )}." : detail );
		return (refusal, refusal == DrnMedicalRefusal.None ? $"{DrnMedicalText.Service( offer.Service )} for {Money( offer.Fee )}." : detail);
	}

	// Every check again at the moment of payment: the staff member, their duty, range, the patient's state and money.
	private (DrnMedicalRefusal, string) MedicalGiveCare( IMedicalBackend backend, MedicalOffer offer, Connection staff, Connection patient )
	{
		var tuning = backend.Tuning;
		// A dev-session stand-in staff member has no pawn or duty to check; the patient's side is checked as usual.
		var standInStaff = staff is null && IsMedicalStandIn( offer.From );
		var staffPawn = MedicalPawn( staff );
		if ( !standInStaff )
		{
			if ( staffPawn is null ) return (DrnMedicalRefusal.NoOffer, "The staff member is no longer here.");
			if ( !backend.Serving( staff, offer.Business ) ) return (backend.WhyNotServing( staff, offer.Business ), "");
		}
		bool Near( Vector3 at, int range ) => standInStaff || MedicalInRange( staffPawn.WorldPosition, at, range );
		Player patientPawn = null;
		MedicalPatient body = null;
		float after = 0;
		if ( DrnMedicalRules.ForLiving( offer.Service ) )
		{
			patientPawn = MedicalPawn( patient );
			if ( patientPawn is null ) return (DrnMedicalRefusal.NotAlive, "");
			if ( !Near( patientPawn.WorldPosition, tuning.TreatRange ) ) return (DrnMedicalRefusal.TooFar, "");
			if ( DrnMedicalRules.HealthAfter( offer.Service, patientPawn.Health, patientPawn.MaxHealth, tuning.HealPoints ) is not float a )
				return (DrnMedicalRefusal.FullHealth, "");
			after = a;
		}
		else
		{
			body = medicalBook.Get( MedicalAccount( patient ) );
			if ( body is null ) return (DrnMedicalRefusal.NoPatient, "");
			if ( MedicalPawn( patient ) is not null ) return (DrnMedicalRefusal.NotDown, "");
			if ( !Near( BodyOf( body ), tuning.ReviveRange ) ) return (DrnMedicalRefusal.TooFar, "");
		}
		if ( !backend.MoneyReady ) return (DrnMedicalRefusal.Unavailable, "");
		if ( medicalApplied.Contains( offer.Receipt ) ) return (DrnMedicalRefusal.Busy, "");
		var paid = backend.Pay( offer.Business, standInStaff ? null : staff, patient, offer.Fee, offer.Receipt );
		if ( paid != DrnMedicalRefusal.None ) return (paid, "");
		MedicalMarkApplied( offer.Receipt );
		if ( patientPawn is not null ) patientPawn.Health = after;
		else MedicalRevive( backend, patient, body );
		// Activities challenges ("Treat 5 patients"): once per paid care, for a real staff member.
		if ( !standInStaff ) DrnActivitiesHost.Record( staff, offer.Service == DrnMedicalService.Revive ? DrnActivityMetrics.Revive : DrnActivityMetrics.Treatment );
		Log.Info( $"[drn.medical] {offer.FromName} gave {DrnMedicalRules.ServiceId( offer.Service )} to {patient.DisplayName} at {offer.Business}: {offer.Fee}" );
		return (DrnMedicalRefusal.None, "");
	}

	private (DrnMedicalRefusal, string) MedicalCallEms( IMedicalBackend backend, Connection caller, long target )
	{
		var tuning = backend.Tuning;
		var me = MedicalAccount( caller );
		MedicalPatient patient;
		var witness = MedicalPawn( caller );
		if ( witness is null )
		{
			// Downed: call for yourself.
			if ( medicalBook.Get( me ) is not { } own ) return (DrnMedicalRefusal.NoPatient, "");
			patient = own;
		}
		else
		{
			// Alive: call for a downed player near you (the menu's Call EMS). The patient pays the call-out on revive.
			if ( tuning.WitnessCallRange <= 0 ) return (DrnMedicalRefusal.NotDown, "");
			var near = target != 0 ? medicalBook.Get( target )
				: medicalBook.Patients.Where( p => p.Account != me && p.Call is null
						&& MedicalInRange( witness.WorldPosition, BodyOf( p ), tuning.WitnessCallRange ) )
					.OrderBy( p => witness.WorldPosition.Distance( BodyOf( p ) ) ).FirstOrDefault();
			if ( near is null || near.Account == me ) return (DrnMedicalRefusal.NoPatient, "There's no downed player near you.");
			if ( !MedicalInRange( witness.WorldPosition, BodyOf( near ), tuning.WitnessCallRange ) ) return (DrnMedicalRefusal.TooFar, "");
			if ( near.Call is not null ) return (DrnMedicalRefusal.None, $"EMS is already on the way for {near.Name}.");
			patient = near;
		}
		var ems = tuning.EmsBusiness;
		if ( backend.Staffing( ems ) == DrnBusinessStaffing.Closed ) return (DrnMedicalRefusal.Closed, "");
		if ( backend.Fee( ems, DrnMedicalService.Callout ) is not int fee ) return (DrnMedicalRefusal.NoService, "");
		if ( !backend.MoneyReady ) return (DrnMedicalRefusal.Unavailable, "");
		var responders = MedicalResponders( backend ).Where( c => MedicalAccount( c ) != patient.Account ).ToArray();
		var now = MedicalNow;
		var staffOn = responders.Length > 0 || MedicalStandInResponderSet().Count > 0;
		var refusal = medicalBook.Call( patient.Account, now, (long)now, staffOn, tuning.NpcCrew, tuning.AcceptSeconds, tuning.NpcResponseSeconds, out var call );
		if ( refusal != DrnMedicalRefusal.None ) return (refusal, "");
		foreach ( var responder in responders )
		{
			var where = MedicalPawn( responder ) is { } rp
				? DrnMedicalRules.Directions( rp.WorldPosition.x, rp.WorldPosition.y, rp.WorldPosition.z, patient.X, patient.Y, patient.Z ) : "";
			MedicalNotify( responder, "emergency", $"EMS call: {patient.Name}{(where.Length > 0 ? $", {where}" : "")}. Open the Business page to accept." );
		}
		if ( witness is not null )
			MedicalNotify( MedicalConnection( patient.Account ), "emergency", $"{caller.DisplayName} called EMS for you. Call-out fee {Money( fee )} on revive." );
		Log.Info( $"[drn.medical] EMS call for {patient.Name} by {caller.DisplayName}: {(staffOn ? $"{responders.Length} paramedics" : "NPC crew")}" );
		var who = witness is null ? "" : $" for {patient.Name}";
		return (DrnMedicalRefusal.None, staffOn
			? $"EMS called{who}. A paramedic will answer. Call-out fee {Money( fee )}."
			: $"EMS called{who}. An ambulance crew arrives in about {tuning.NpcResponseSeconds} s. Call-out fee {Money( fee )}.");
	}

	private (DrnMedicalRefusal, string) MedicalCancelCall( Connection caller )
	{
		var call = medicalBook.CancelCall( MedicalAccount( caller ) );
		if ( call is null ) return (DrnMedicalRefusal.NoCall, "");
		if ( call.State == DrnEmsCallState.Accepted ) MedicalNotify( MedicalConnection( call.Responder ), "emergency", "The EMS caller cancelled the call." );
		return (DrnMedicalRefusal.None, "EMS call cancelled.");
	}

	private (DrnMedicalRefusal, string) MedicalGiveUp( Connection caller )
	{
		var call = medicalBook.GiveUp( MedicalAccount( caller ) );
		if ( call is { State: DrnEmsCallState.Accepted } ) MedicalNotify( MedicalConnection( call.Responder ), "emergency", "The EMS caller respawned." );
		medicalRevives.Remove( MedicalAccount( caller ) );
		if ( MedicalPawn( caller ) is not null ) return (DrnMedicalRefusal.NotDown, "");
		// Spawn now through Sandbox's normal (cancellable) path; the observer would otherwise retry within a few seconds.
		if ( PlayerData.For( caller ) is { } data && data.IsValid() && SpawnPlayer( data ).IsValid() ) DestroyObservers( caller );
		return (DrnMedicalRefusal.None, "");
	}

	private (DrnMedicalRefusal, string) MedicalCallList( IMedicalBackend backend, Connection caller )
	{
		if ( !backend.Serving( caller, backend.Tuning.EmsBusiness ) ) return (backend.WhyNotServing( caller, backend.Tuning.EmsBusiness ), "");
		medicalPushed.Remove( MedicalAccount( caller ) );
		return (DrnMedicalRefusal.None, "");
	}

	private (DrnMedicalRefusal, string) MedicalAcceptCall( IMedicalBackend backend, Connection caller, Guid id )
	{
		var pawn = MedicalPawn( caller );
		if ( pawn is null ) return (DrnMedicalRefusal.NotAlive, "");
		var ems = backend.Tuning.EmsBusiness;
		if ( !backend.Serving( caller, ems ) ) return (backend.WhyNotServing( caller, ems ), "");
		var refusal = medicalBook.Accept( id, MedicalAccount( caller ), caller.DisplayName );
		if ( refusal != DrnMedicalRefusal.None ) return (refusal, "");
		var call = medicalBook.FindCall( id );
		var patient = medicalBook.Get( call.Patient );
		MedicalNotify( MedicalConnection( call.Patient ), "emergency", $"Paramedic {caller.DisplayName} is on the way." );
		var where = patient is null ? "" : DrnMedicalRules.Directions( pawn.WorldPosition.x, pawn.WorldPosition.y, pawn.WorldPosition.z, patient.X, patient.Y, patient.Z );
		return (DrnMedicalRefusal.None, $"Call accepted: {patient?.Name}, {where}.");
	}

	private (DrnMedicalRefusal, string) MedicalReviveCall( IMedicalBackend backend, Connection caller, Guid id )
	{
		var tuning = backend.Tuning;
		var pawn = MedicalPawn( caller );
		if ( pawn is null ) return (DrnMedicalRefusal.NotAlive, "");
		var ems = tuning.EmsBusiness;
		if ( !backend.Serving( caller, ems ) ) return (backend.WhyNotServing( caller, ems ), "");
		var me = MedicalAccount( caller );
		var call = medicalBook.FindCall( id );
		if ( call is null ) return (DrnMedicalRefusal.NoCall, "");
		if ( call.Patient == me ) return (DrnMedicalRefusal.Self, "");
		if ( call.State == DrnEmsCallState.Accepted && call.Responder != me ) return (DrnMedicalRefusal.CallTaken, "");
		var body = medicalBook.Get( call.Patient );
		if ( body is null ) return (DrnMedicalRefusal.NoPatient, "");
		if ( !MedicalInRange( pawn.WorldPosition, BodyOf( body ), tuning.ReviveRange ) ) return (DrnMedicalRefusal.TooFar, "Stand at the body.");
		var patient = MedicalConnection( body.Account );
		var standIn = patient is null && IsMedicalStandIn( body.Account );
		if ( patient is null && !standIn ) return (DrnMedicalRefusal.NoPatient, "");
		if ( patient is not null && MedicalPawn( patient ) is not null ) return (DrnMedicalRefusal.NotDown, "");
		if ( backend.Fee( ems, DrnMedicalService.Callout ) is not int fee ) return (DrnMedicalRefusal.NoService, "");
		if ( !backend.MoneyReady ) return (DrnMedicalRefusal.Unavailable, "");
		if ( !medicalApplied.Contains( call.Receipt ) )
		{
			var paid = backend.Pay( ems, caller, patient, fee, call.Receipt );
			if ( paid != DrnMedicalRefusal.None ) return (paid, "");
			MedicalMarkApplied( call.Receipt );
			DrnActivitiesHost.Record( caller, DrnActivityMetrics.Revive );
		}
		medicalBook.Accept( id, me, caller.DisplayName );
		if ( standIn ) { medicalBook.Respawned( body.Account ); MedicalStandInRevived( body.Account ); }
		else MedicalRevive( backend, patient, body );
		Log.Info( $"[drn.medical] {caller.DisplayName} revived {body.Name} (EMS call): {fee}" );
		return (DrnMedicalRefusal.None, $"Revived {body.Name}. Call-out fee {Money( fee )}.");
	}

	// ------------------------------------------------------------------ revive and spawn

	// Paid: bring the patient back at their body. The spawn goes through SpawnPlayer, so OnPlayerRespawning puts them
	// at the body (MedicalRespawning) and OnPlayerSpawned sets their health (MedicalSpawned).
	private void MedicalRevive( IMedicalBackend backend, Connection patient, MedicalPatient body )
	{
		var account = MedicalAccount( patient );
		medicalRevives[account] = new MedicalReviveSpot
		{
			Position = BodyOf( body ), Yaw = body.Yaw, Until = MedicalNow + 30, Health = backend.Tuning.ReviveHealth
		};
		medicalBook.Respawned( account );
		MedicalTrySpawn( patient );
	}

	private void MedicalTrySpawn( Connection patient )
	{
		if ( patient is null || MedicalPawn( patient ) is not null ) return;
		var data = PlayerData.For( patient );
		if ( !data.IsValid() ) return;
		SpawnPlayer( data );
	}

	/// <summary>Host: OnPlayerRespawning. A paid revive spawns at the body; a downed player's normal respawn waits.</summary>
	internal void MedicalRespawning( PlayerRespawnEvent e )
	{
		if ( e is null || e.Cancelled || MedicalHost is null ) return;
		var owner = e.PlayerData.IsValid() ? e.PlayerData.Network.Owner : null;
		var account = MedicalAccount( owner );
		if ( account <= 0 ) return;
		var now = MedicalNow;
		if ( medicalRevives.TryGetValue( account, out var revive ) && now < revive.Until )
		{
			e.SpawnLocation = new Transform( revive.Position, Rotation.FromYaw( revive.Yaw ) );
			return;
		}
		if ( medicalBook.Holds( account, now ) ) e.Cancelled = true;
	}

	/// <summary>Did the medical flow place this spawn at a body? Server's job spawn location must not override it. Called by Core's ReviveAtBody (GameManager.ReviveSpawn.Server.cs): keep this signature.</summary>
	internal bool MedicalRevivePending( Connection owner ) =>
		MedicalAccount( owner ) > 0 && medicalRevives.TryGetValue( MedicalAccount( owner ), out var r ) && MedicalNow < r.Until;

	/// <summary>Host: OnPlayerSpawned. Finishes a revive (health, observer gone) or clears the patient after a normal respawn.</summary>
	internal void MedicalSpawned( Player player )
	{
		if ( !player.IsValid() || player.Network.Owner is not { } owner || MedicalHost is not { } backend ) return;
		var account = MedicalAccount( owner );
		if ( medicalRevives.Remove( account, out var revive ) )
		{
			player.Health = DrnMedicalRules.ReviveHealth( revive.Health, player.MaxHealth );
			DestroyObservers( owner );
			MedicalNotify( owner, "favorite", "You were revived." );
		}
		medicalBook.Respawned( account );
		MedicalPushAll( backend, force: false );
	}

	/// <summary>Host: a player died. They become a patient: the respawn waits HoldSeconds when EMS can be called.</summary>
	internal void MedicalDied( Component.IDamageable.DeathEvent e )
	{
		if ( MedicalHost is not { } backend || !backend.Tuning.Enabled ) return;
		var player = e.Victim.IsValid() ? e.Victim.Components.Get<Player>() : null;
		if ( !player.IsValid() || player.Network.Owner is not { } owner ) return;
		var account = MedicalAccount( owner );
		medicalRevives.Remove( account );
		var tuning = backend.Tuning;
		var canCall = MedicalCanCall( backend,
			MedicalResponders( backend ).Any( c => MedicalAccount( c ) != account ) || MedicalStandInResponderSet().Count > 0, out _ );
		var at = player.WorldPosition;
		medicalBook.Died( account, owner.DisplayName, at.x, at.y, at.z, player.WorldRotation.Yaw(), MedicalNow,
			canCall ? tuning.HoldSeconds : 0, tuning.ReviveWindowSeconds );
		MedicalPushAll( backend, force: false );
	}

	// ------------------------------------------------------------------ tick

	/// <summary>Host: every frame from DrnMedicalSystem. Throttled to four times a second.</summary>
	internal void AdvanceMedical()
	{
		var backend = MedicalHost;
		if ( backend is null || !backend.Tuning.Enabled )
		{
			if ( medicalDoctors.Count > 0 || medicalCrews.Count > 0 || medicalAmbulances.Count > 0 ) ClearMedicalNpcs();
			return;
		}
		var real = RealTime.NowDouble;
		if ( real < medicalNextTick ) return;
		medicalNextTick = real + 0.25;
		try { MedicalTick( backend ); }
		catch ( Exception e ) { Log.Warning( $"[drn.medical] tick skipped: {e.Message}" ); }
	}

	private void MedicalTick( IMedicalBackend backend )
	{
		var tuning = backend.Tuning;
		var now = MedicalNow;
		var ems = tuning.EmsBusiness;

		// Patients who left the city stop waiting.
		foreach ( var p in medicalBook.Patients.ToArray() )
			if ( MedicalConnection( p.Account ) is null && !IsMedicalStandIn( p.Account ) ) medicalBook.GiveUp( p.Account );

		// Accepted calls whose paramedic left duty or the city wait for someone else again.
		var responders = MedicalResponders( backend ).Select( MedicalAccount ).ToHashSet();
		responders.UnionWith( MedicalStandInResponderSet() );
		foreach ( var gone in medicalBook.Calls.Where( c => c.State == DrnEmsCallState.Accepted && !responders.Contains( c.Responder ) )
			.Select( c => c.Responder ).Distinct().ToArray() )
			foreach ( var call in medicalBook.ResponderGone( gone, now, tuning.AcceptSeconds ) )
				MedicalNotify( MedicalConnection( call.Patient ), "emergency", "Your paramedic went off duty. EMS is finding someone else." );

		var npcCrew = tuning.NpcCrew && backend.Staffing( ems ) != DrnBusinessStaffing.Closed;
		var result = medicalBook.Tick( now, responders.Count > 0, npcCrew, tuning.NpcResponseSeconds );
		foreach ( var call in result.Escalated )
			MedicalNotify( MedicalConnection( call.Patient ), "emergency",
				$"No paramedic answered. An ambulance crew is on the way (about {tuning.NpcResponseSeconds} s)." );
		foreach ( var call in result.NpcDue ) MedicalNpcRevive( backend, call, now );
		foreach ( var p in result.Expired )
			MedicalNotify( MedicalConnection( p.Account ), "emergency", "No one reached you in time." );

		// Paid revives whose spawn hasn't gone through yet: retry until it does or the revive lapses.
		foreach ( var (account, revive) in medicalRevives.ToArray() )
		{
			if ( now >= revive.Until )
			{
				medicalRevives.Remove( account );
				Log.Warning( $"[drn.medical] paid revive for {account} lapsed before the spawn went through" );
				continue;
			}
			if ( MedicalConnection( account ) is { } patient ) MedicalTrySpawn( patient );
		}

		foreach ( var stale in medicalRequestAt.Where( r => now - r.Value > 60 || r.Value > now + 60 ).Select( r => r.Key ).ToArray() )
			medicalRequestAt.Remove( stale );

		var real = RealTime.NowDouble;
		for ( var i = medicalCrews.Count - 1; i >= 0; i-- )
		{
			if ( real < medicalCrews[i].Until && medicalCrews[i].Crew.IsValid() ) continue;
			if ( medicalCrews[i].Crew.IsValid() ) medicalCrews[i].Crew.Destroy();
			medicalCrews.RemoveAt( i );
		}

		if ( real >= medicalNextHandover )
		{
			medicalNextHandover = real + 1;
			MedicalHandover( backend );
		}
		MedicalPushAll( backend, force: real >= medicalNextPush );
	}

	// The NPC crew arrived: charge the call-out fee to EMS (no cut) and revive. Uncertain money answers retry shortly.
	private void MedicalNpcRevive( IMedicalBackend backend, MedicalCall call, double now )
	{
		var body = medicalBook.Get( call.Patient );
		if ( body is null ) return;
		var ems = backend.Tuning.EmsBusiness;
		var patient = MedicalConnection( body.Account );
		var standIn = patient is null && IsMedicalStandIn( body.Account );
		if ( patient is null && !standIn ) { medicalBook.GiveUp( body.Account ); return; }
		if ( patient is not null && MedicalPawn( patient ) is not null ) { medicalBook.Respawned( body.Account ); return; }
		if ( !medicalApplied.Contains( call.Receipt ) )
		{
			var fee = backend.Fee( ems, DrnMedicalService.Callout );
			var paid = fee is null || !backend.MoneyReady ? DrnMedicalRefusal.Unavailable : backend.Pay( ems, null, patient, fee.Value, call.Receipt );
			if ( (paid is DrnMedicalRefusal.Unavailable or DrnMedicalRefusal.Busy) && now + 5 < body.WindowEnds )
			{
				call.NpcAt = now + 5;
				return;
			}
			if ( paid != DrnMedicalRefusal.None )
			{
				medicalBook.GiveUp( body.Account );
				MedicalNotify( patient, "emergency", $"The ambulance crew couldn't revive you: {DrnMedicalText.Reason( paid ).ToLowerInvariant()}" );
				return;
			}
			MedicalMarkApplied( call.Receipt );
			Log.Info( $"[drn.medical] NPC crew revived {body.Name}: {fee}" );
		}
		MedicalSpawnCrew( backend, body );
		if ( standIn ) { medicalBook.Respawned( body.Account ); MedicalStandInRevived( body.Account ); }
		else MedicalRevive( backend, patient, body );
	}

	private GameObject MedicalSpawnNpc( string prefab, Vector3 position, float yaw, string name )
	{
		if ( string.IsNullOrEmpty( prefab ) ) return null;
		try
		{
			var go = GameObject.Clone( prefab, new CloneConfig { Transform = new Transform( position, Rotation.FromYaw( yaw ) ), StartEnabled = false } );
			if ( !go.IsValid() ) return null;
			go.Name = name;
			go.Tags.Add( DrnBusinessNpc.FixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } npc ) npc.Yaw = yaw;
			return go;
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.medical] {name} not spawned: {e.Message}" );
			return null;
		}
	}

	private void MedicalSpawnCrew( IMedicalBackend backend, MedicalPatient body )
	{
		var at = BodyOf( body );
		var offset = Rotation.FromYaw( body.Yaw ).Forward * 48f;
		var yaw = Rotation.LookAt( -offset.WithZ( 0 ) ).Yaw();
		var go = MedicalSpawnNpc( backend.Tuning.ParamedicPrefab, at + offset, yaw, $"drn_ems_crew {body.Account}" );
		if ( go is null ) return;
		// The crew works at the body: it neither turns to passers-by nor greets them (DrnBusinessNpc).
		if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } crew ) { crew.GreetDistance = 0; crew.Greeting = ""; }
		go.Enabled = true;
		go.NetworkSpawn();
		medicalCrews.Add( (go, RealTime.NowDouble + Math.Max( 1, backend.Tuning.CrewLingerSeconds )) );
	}

	// The NPC doctor stands at each post while the business is served by its NPC, and leaves when staff are on duty.
	private void MedicalHandover( IMedicalBackend backend )
	{
		var tuning = backend.Tuning;
		if ( !ReferenceEquals( medicalPostsSpawned, tuning.Posts ) )
		{
			ClearMedicalNpcs();
			medicalPostsSpawned = tuning.Posts;
			foreach ( var post in tuning.Posts ) medicalDoctors.Add( new MedicalDoctor { Post = post } );
		}
		foreach ( var doctor in medicalDoctors )
		{
			var want = tuning.NpcDoctor && backend.Staffing( doctor.Post.Business ) == DrnBusinessStaffing.Npc;
			if ( !want && doctor.Npc.IsValid() ) { doctor.Npc.Destroy(); doctor.Npc = null; }
			if ( !want || doctor.Npc.IsValid() ) continue;
			var go = MedicalSpawnNpc( tuning.DoctorPrefab, doctor.Post.Position, doctor.Post.Yaw, $"drn_doctor {doctor.Post.Business}" );
			if ( go is null ) continue;
			go.Components.Create<DrnMedicalNpcUse>().Title = backend.BusinessName( doctor.Post.Business );
			go.Enabled = true;
			go.NetworkSpawn();
			doctor.Npc = go;
		}
		MedicalAmbulances( tuning );
	}

	/// <summary>Tag on the ambulances Medical parks at EMS station bays (their service vehicle; Business-Plan section 3).</summary>
	internal const string EmsVehicleTag = "drn_ems_vehicle";

	private sealed class AmbulanceSlot
	{
		internal MedicalBay Bay;
		internal GameObject Car;
		internal double AwaySince = double.NaN;
		internal double RetryAt;
	}

	// An ambulance at each EMS station bay: the drivable prefab (Settings' drn.ambulance), or the static model when the
	// prefab can't load. One left away from its bay with nobody in it for AmbulanceReturnSeconds goes back to the bay;
	// a destroyed one comes back too.
	private void MedicalAmbulances( MedicalTuning tuning )
	{
		if ( !ReferenceEquals( medicalBaysSpawned, tuning.Bays ) )
		{
			ClearMedicalAmbulances();
			medicalBaysSpawned = tuning.Bays;
			foreach ( var bay in tuning.Bays ) medicalAmbulances.Add( new AmbulanceSlot { Bay = bay } );
		}
		var now = RealTime.NowDouble;
		foreach ( var slot in medicalAmbulances )
		{
			if ( slot.Car.IsValid() && !slot.Car.IsDestroyed )
			{
				var vehicle = slot.Car.Components.Get<FourWheelVehicle>( FindMode.EverythingInSelfAndDescendants );
				var occupied = vehicle.IsValid() && vehicle.Seat.IsValid() && vehicle.Seat.GetOccupant().IsValid();
				var away = slot.Car.WorldPosition.Distance( slot.Bay.Position ) > 200f;
				if ( !away || occupied ) { slot.AwaySince = double.NaN; continue; }
				if ( double.IsNaN( slot.AwaySince ) ) { slot.AwaySince = now; continue; }
				if ( now - slot.AwaySince < Math.Max( 10, tuning.AmbulanceReturnSeconds ) ) continue;
				slot.Car.Destroy();
			}
			if ( now < slot.RetryAt ) continue;
			slot.Car = MedicalSpawnAmbulance( tuning, slot.Bay );
			slot.AwaySince = double.NaN;
			if ( slot.Car is null ) slot.RetryAt = now + 30;
		}
	}

	private GameObject MedicalSpawnAmbulance( MedicalTuning tuning, MedicalBay bay )
	{
		var transform = new Transform( bay.Position, Rotation.FromYaw( bay.Yaw ) );
		GameObject go = null;
		try
		{
			if ( !string.IsNullOrEmpty( tuning.AmbulancePrefab ) && ResourceLibrary.Get<PrefabFile>( tuning.AmbulancePrefab ) is { } prefab )
				go = GameObject.Clone( prefab, new CloneConfig { Transform = transform, StartEnabled = false } );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.medical] ambulance prefab {tuning.AmbulancePrefab} not spawned: {e.Message}" ); }
		if ( !go.IsValid() )
		{
			// Fallback: the parked model, static, with box collision.
			var model = string.IsNullOrEmpty( tuning.AmbulanceModel ) ? null : Model.Load( tuning.AmbulanceModel );
			if ( model is null || model.IsError ) { Log.Warning( $"[drn.medical] no ambulance prefab or model to park" ); return null; }
			go = Scene.CreateObject( false );
			go.WorldTransform = transform;
			go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			// Scenery: a city fixture (Physics Safety: no damage, no physgun, props that push it are ghosted).
			go.Tags.Add( DrnPhysicsSafety.FixtureTag );
		}
		go.Name = "drn_ambulance";
		go.Flags |= GameObjectFlags.NotSaved;
		go.Tags.Add( EmsVehicleTag );
		// Nobody carries an ambulance off with the physgun (Sandbox's own tag, on the root and each collider). The drivable one
		// is not a fixture: moving cars pass through fixtures.
		go.Tags.Add( "physgun_disabled" );
		foreach ( var c in go.Components.GetAll<Collider>( FindMode.EverythingInSelfAndDescendants ) ) c.GameObject.Tags.Add( "physgun_disabled" );
		go.Enabled = true;
		go.NetworkSpawn();
		return go;
	}

	/// <summary>Is this vehicle an ambulance: one parked at a station bay, or a clone of the ambulance prefab (an owned drn.ambulance)?</summary>
	private static bool IsAmbulance( FourWheelVehicle vehicle, string prefab )
	{
		var root = vehicle.GameObject.Root;
		if ( root.Tags.Has( EmsVehicleTag ) ) return true;
		var source = root.PrefabInstanceSource;
		return !string.IsNullOrEmpty( prefab ) && !string.IsNullOrEmpty( source ) && source.Equals( prefab, StringComparison.OrdinalIgnoreCase );
	}

	private void ClearMedicalAmbulances()
	{
		foreach ( var slot in medicalAmbulances ) if ( slot.Car.IsValid() ) slot.Car.Destroy();
		medicalAmbulances.Clear();
		medicalBaysSpawned = null;
	}

	private void ClearMedicalNpcs()
	{
		ClearMedicalAmbulances();
		foreach ( var doctor in medicalDoctors ) if ( doctor.Npc.IsValid() ) doctor.Npc.Destroy();
		medicalDoctors.Clear();
		medicalPostsSpawned = null;
		foreach ( var (crew, _) in medicalCrews ) if ( crew.IsValid() ) crew.Destroy();
		medicalCrews.Clear();
	}

	// ------------------------------------------------------------------ pushes

	// Each player gets their own downed state, the call list (on-duty paramedics only) and their open offer,
	// whenever any of it changes, and at least every two seconds while it holds anything.
	private void MedicalPushAll( IMedicalBackend backend, bool force )
	{
		if ( !force && medicalBook.Revision == medicalPushedRevision ) return;
		medicalPushedRevision = medicalBook.Revision;
		medicalNextPush = RealTime.NowDouble + 2;
		var now = MedicalNow;
		var ems = backend.Tuning.EmsBusiness;
		var responders = Connection.All.Where( c => c.IsActive && backend.Serving( c, ems ) ).ToArray();
		var canCall = MedicalCanCall( backend, responders.Length > 0, out var fee );
		string calls = null;
		foreach ( var c in Connection.All.ToArray() )
		{
			if ( !c.IsActive ) continue;
			var account = MedicalAccount( c );
			if ( account <= 0 ) continue;
			var downed = medicalBook.Get( account ) is null ? ""
				: DrnMedicalWire.Pack( medicalBook.StateFor( account, now, fee, canCall ) );
			var list = "";
			if ( responders.Contains( c ) )
				list = calls ??= DrnMedicalWire.Pack( medicalBook.Calls.Select( call => MedicalRow( backend, call, fee ) ).Where( r => r.Id != Guid.Empty ) );
			var offer = medicalBook.OfferFor( account, now ) is { } o
				? DrnMedicalWire.Pack( new DrnMedicalOffer( o.Id, o.From, o.FromName, o.BusinessName, o.Service, DrnMedicalText.Service( o.Service ), o.Fee, o.ExpiresUnix ) )
				: "";
			var key = downed + "\u001e" + list + "\u001e" + offer;
			if ( medicalPushed.TryGetValue( account, out var last ) && last == key ) continue;
			medicalPushed[account] = key;
			using ( Rpc.FilterInclude( c ) )
				ReceiveMedicalState( c.Id, ++medicalNotice, downed, list, offer );
		}
	}

	private DrnEmsCall MedicalRow( IMedicalBackend backend, MedicalCall call, int fee )
	{
		var p = medicalBook.Get( call.Patient );
		if ( p is null ) return default;
		return new DrnEmsCall( call.Id, call.Patient, p.Name, p.X, p.Y, p.Z, call.PlacedUnix, call.State, call.Responder, call.ResponderName, fee,
			call.State == DrnEmsCallState.NpcDispatched ? (long)Math.Ceiling( call.NpcAt ) : 0 );
	}
}
