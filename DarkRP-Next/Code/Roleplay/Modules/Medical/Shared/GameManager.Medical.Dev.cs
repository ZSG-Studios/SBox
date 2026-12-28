using DarkRPNext;

// Editor dev session for medical (see DrnDevSession): the real flow (GameManager.Medical.Flow.cs) on an in-memory
// backend. Fees come from the dev Hospital's services (GameManager.Business.Dev.cs) plus dev EMS fees; money moves
// between the dev profile's wallet (bank), the dev Hospital's balance and nothing else. Stand-ins play the other side:
// a downed Test Patient, a Test Paramedic and a Test Doctor. Never compiled with SERVER; inert unless DrnDevSession.Active.
//   rp_dev_medical role none|doctor|nurse|paramedic   the local player's medical role
//   rp_dev_medical duty 0|1      the local player is on duty in that role
//   rp_dev_medical staffed 0|1   other hospital staff are on duty: the NPC doctor leaves
//   rp_dev_medical ems 0|1       a stand-in paramedic is on duty: calls wait for a paramedic
//   rp_dev_medical broke 0|1     every patient fails to pay (NotEnoughMoney)
//   rp_dev_medical doctor        place an NPC doctor post in front of you
//   rp_dev_medical use           press Use on the nearest NPC doctor (opens the treatment screen)
//   rp_dev_medical ambulance     an ambulance bay 300 units in front of you, with the drivable ambulance in it (an EMS station's Bay)
//   rp_dev_medical clinic        the built-in downtown NPC doctor post (MedicalPolicy), and you 150 units in front of it, facing it
//   rp_dev_medical patient [0]   a downed Test Patient with an EMS call, in front of you (0: not called yet; then rp_ems_call)
//   rp_dev_medical hurt [n]      take n damage (default 60), to test Heal and Treat
//   rp_dev_medical die           die, to test the death screen, the hold and EMS calls
//   rp_dev_medical answer        the Test Paramedic accepts your EMS call
//   rp_dev_medical arrive        the Test Paramedic revives you (charges the call-out fee)
//   rp_dev_medical offer heal|treat|revive   the Test Doctor offers you care (accept or decline it)
public sealed partial class GameManager
{
#if !SERVER
	private void DevMedicalRequest( byte action, Guid subject, Guid request, long target, byte service )
	{
		if ( !DrnDevSession.Active ) return;
		if ( !Enum.IsDefined( typeof( DrnMedicalAction ), action ) ) return;
		MedicalHandle( Rpc.Caller, (DrnMedicalAction)action, subject, request, target, service );
	}

	private const long DevMedPatient = 1000000000000101, DevMedParamedic = 1000000000000102, DevMedDoctor = 1000000000000103;
	private static string devMedRole = "none";
	private static bool devMedDuty, devMedStaffed, devMedEms, devMedBroke;
	private DevMedicalBackend devMedicalBackend;
	private readonly Dictionary<long, GameObject> devMedBodies = new();

	partial void MedicalBackendFor( ref IMedicalBackend backend )
	{
		if ( !DrnDevSession.Active ) return;
		backend = devMedicalBackend ??= new DevMedicalBackend( this );
	}

	partial void MedicalIsStandIn( long account, ref bool standIn ) =>
		standIn = DrnDevSession.Active && account is DevMedPatient or DevMedParamedic or DevMedDoctor;

	partial void MedicalStandInResponders( HashSet<long> accounts )
	{
		if ( DrnDevSession.Active && devMedEms ) accounts.Add( DevMedParamedic );
	}

	partial void MedicalStandInRevived( long account )
	{
		if ( devMedBodies.Remove( account, out var body ) && body.IsValid() ) body.Destroy();
		Log.Info( "[drn.medical] dev: the Test Patient was revived." );
	}

	[ConCmd( "rp_dev_medical", Help = "Editor dev session: rp_dev_medical <role|duty|staffed|ems|broke|doctor|clinic|use|ambulance|patient|hurt|die|answer|arrive|offer> [value]." )]
	public static void DevMedical( string name = "", string value = "" )
	{
		if ( !DrnDevSession.Active || Current is not { } m ) { Log.Info( "rp_dev_medical needs the editor dev session (rp_dev_session 1)." ); return; }
		var on = value is "1" or "on" or "true";
		var backend = m.MedicalHost;
		var local = Connection.Local;
		var pawn = Player.FindLocalPlayer();
		switch ( name )
		{
			case "role":
				if ( value is not ("none" or "doctor" or "nurse" or "paramedic") ) { Log.Info( "Roles: none, doctor, nurse, paramedic." ); return; }
				devMedRole = value;
				break;
			case "duty": devMedDuty = on; break;
			case "staffed": devMedStaffed = on; break;
			case "ems": devMedEms = on; break;
			case "broke": devMedBroke = on; break;
			case "doctor":
				if ( !pawn.IsValid() || backend is null ) return;
				var forward = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
				var at = pawn.WorldPosition + forward * 96f;
				m.devMedicalBackend.AddPost( new MedicalPost( m.devMedicalBackend.Tuning.HospitalBusiness, at, Rotation.LookAt( -forward ).Yaw() ) );
				break;
			case "clinic":
				// The built-in downtown doctor post (MedicalPolicy.Server.cs DowntownDoctors, Downtown R1 ad3b2a95); keep in step.
				if ( !pawn.IsValid() || backend is null ) return;
				var post = new Vector3( -5968, 1100, 8 );
				var map = m.Scene.GetAllComponents<MapInstance>().FirstOrDefault( i => i.IsValid() )?.MapName ?? "";
				if ( !map.Equals( "thieves.rpdowntown3t", StringComparison.OrdinalIgnoreCase ) )
					Log.Warning( $"[drn.medical] dev clinic: these are thieves.rpdowntown3t positions; this map is '{map}'." );
				m.devMedicalBackend.AddPost( new MedicalPost( m.devMedicalBackend.Tuning.HospitalBusiness, post, 90 ) );
				// 150 units in front of the doctor (it faces +y), turned to look at it.
				pawn.WorldPosition = post + new Vector3( 0, 150, 0 );
				if ( pawn.Controller.IsValid() ) pawn.Controller.EyeAngles = new Angles( 0, -90, 0 );
				break;
			case "ambulance":
				// A parked ambulance bay 300 units ahead, side-on to the player (what an EMS station's Bay places).
				if ( !pawn.IsValid() || backend is null ) return;
				var ahead = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
				m.devMedicalBackend.AddBay( new MedicalBay( pawn.WorldPosition + ahead * 300f, Rotation.LookAt( ahead ).Yaw() + 90f ) );
				break;
			case "use":
				// Stands in for the Use key on the nearest NPC doctor (the same request Use sends).
				if ( !pawn.IsValid() ) return;
				var nearest = m.Scene.GetAllComponents<DrnMedicalNpcUse>().Where( u => u.IsValid() )
					.OrderBy( u => u.WorldPosition.Distance( pawn.WorldPosition ) ).FirstOrDefault();
				if ( nearest is null ) { Log.Info( "No NPC doctor here. Use rp_dev_medical doctor first (with staffed 0)." ); return; }
				RequestTreatmentOpen( nearest.GameObject.Id );
				break;
			case "patient":
				if ( !pawn.IsValid() || backend is null ) return;
				m.DevPlaceStandInPatient( backend, pawn, value != "0" );
				break;
			case "hurt":
				if ( !pawn.IsValid() ) return;
				var damage = int.TryParse( value, out var n ) && n > 0 ? n : 60;
				pawn.Health = Math.Max( 1, pawn.Health - damage );
				break;
			case "die":
				if ( pawn.IsValid() ) pawn.OnDamage( new DamageInfo( 10000, null, null ) );
				break;
			case "answer":
				if ( backend is null || m.medicalBook.Get( DevLocalAccount ) is not { Call: { } call } ) { Log.Info( "Die and call EMS first." ); return; }
				Log.Info( $"[drn.medical] dev answer: {m.medicalBook.Accept( call.Id, DevMedParamedic, "Test Paramedic" )}" );
				MedicalNotify( local, "emergency", "Paramedic Test Paramedic is on the way." );
				break;
			case "arrive":
				if ( backend is null || m.medicalBook.Get( DevLocalAccount ) is not { Call: { } arriving } body ) { Log.Info( "Die and call EMS first." ); return; }
				m.DevStandInRevive( backend, body, arriving );
				break;
			case "offer":
				if ( backend is null || DrnMedicalRules.ParseService( value ) is not { } care || care == DrnMedicalService.Callout )
				{ Log.Info( "rp_dev_medical offer heal|treat|revive" ); return; }
				var business = DrnMedicalRules.ForLiving( care ) ? backend.Tuning.HospitalBusiness : backend.Tuning.EmsBusiness;
				var fee = backend.Fee( business, care ) ?? 0;
				var now = MedicalNow;
				m.medicalBook.Offer( DevMedDoctor, "Test Doctor", DevLocalAccount, business, backend.BusinessName( business ), care, fee,
					now, (long)now, backend.Tuning.OfferSeconds );
				break;
			case "": break;
			default: Log.Info( "Toggles: role, duty, staffed, ems, broke. Actions: doctor, clinic, use, ambulance, patient, hurt, die, answer, arrive, offer." ); return;
		}
		Log.Info( $"Dev medical: role {devMedRole}, duty {devMedDuty}, staffed {devMedStaffed}, ems {devMedEms}, broke {devMedBroke}" );
		if ( backend is not null ) m.MedicalPushAll( backend, force: true );
	}

	private void DevPlaceStandInPatient( IMedicalBackend backend, Player pawn, bool call )
	{
		var forward = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
		var at = pawn.WorldPosition + forward * 200f;
		if ( devMedBodies.Remove( DevMedPatient, out var old ) && old.IsValid() ) old.Destroy();
		var go = Scene.CreateObject( false );
		go.Name = "drn_dev_patient";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldPosition = at + Vector3.Up * 6f;
		go.WorldRotation = Rotation.From( -90, Rotation.LookAt( forward ).Yaw(), 0 );
		go.Components.Create<ModelRenderer>().Model = Model.Load( "models/citizen/citizen.vmdl" );
		go.Enabled = true;
		go.NetworkSpawn();
		devMedBodies[DevMedPatient] = go;
		var now = MedicalNow;
		var tuning = backend.Tuning;
		medicalBook.Died( DevMedPatient, "Test Patient", at.x, at.y, at.z, 0, now, tuning.HoldSeconds, tuning.ReviveWindowSeconds );
		// rp_dev_medical patient 0: down but not called, so a living player can call EMS for it (the menu's Call EMS).
		if ( !call ) return;
		var staffOn = MedicalResponders( backend ).Any() || devMedEms;
		Log.Info( $"[drn.medical] dev patient call: {medicalBook.Call( DevMedPatient, now, (long)now, staffOn, tuning.NpcCrew, tuning.AcceptSeconds, tuning.NpcResponseSeconds, out _ )}" );
	}

	private void DevStandInRevive( IMedicalBackend backend, MedicalPatient body, MedicalCall call )
	{
		var local = Connection.Local;
		var ems = backend.Tuning.EmsBusiness;
		if ( !medicalApplied.Contains( call.Receipt ) )
		{
			var paid = backend.Pay( ems, null, local, backend.Fee( ems, DrnMedicalService.Callout ) ?? 0, call.Receipt );
			if ( paid != DrnMedicalRefusal.None ) { MedicalNotify( local, "emergency", DrnMedicalText.Reason( paid ) ); return; }
			MedicalMarkApplied( call.Receipt );
		}
		MedicalRevive( backend, local, body );
	}

	private sealed class DevMedicalBackend : IMedicalBackend
	{
		private readonly GameManager manager;
		private readonly HashSet<Guid> paid = new();
		private readonly List<DrnBusinessServiceRow> ems = new() { new( "callout", "Call-out", 150, 25, 750 ), new( "revive", "Revive", 250, 50, 1000 ) };
		private readonly MedicalTuning tuning = new()
		{
			// Short timings so every state can be seen within a minute.
			HoldSeconds = 20, ReviveWindowSeconds = 240, AcceptSeconds = 20, NpcResponseSeconds = 15, OfferSeconds = 30
		};

		internal DevMedicalBackend( GameManager manager ) => this.manager = manager;

		internal void AddPost( MedicalPost post ) => tuning.Posts = tuning.Posts.Append( post ).ToArray();

		internal void AddBay( MedicalBay bay ) => tuning.Bays = tuning.Bays.Append( bay ).ToArray();

		public bool Active => DrnDevSession.Active;
		public bool MoneyReady => true;
		public MedicalTuning Tuning => tuning;

		public bool PlayerReady( Connection player ) => player is not null && manager.DevSessionFor( player ) is not null;

		public int? Fee( string business, DrnMedicalService service )
		{
			var id = DrnMedicalRules.ServiceId( service );
			if ( business == tuning.EmsBusiness ) return ems.FirstOrDefault( s => s.Id == id ) is { Id: not null } e ? e.Fee : null;
			if ( business != tuning.HospitalBusiness || service == DrnMedicalService.Callout ) return null;
			// Treat and Revive follow the dev Hospital's Services tab; Heal has a dev default until Business adds it there.
			return manager.devHospitalServices.FirstOrDefault( s => s.Id == id ) is { Id: not null } h ? h.Fee
				: service == DrnMedicalService.Heal ? 50 : null;
		}

		public string BusinessName( string business ) =>
			business == tuning.EmsBusiness ? "City EMS" : business == tuning.HospitalBusiness ? "City Hospital" : business ?? "";

		private static bool Hospital => devMedRole is "doctor" or "nurse";

		public DrnBusinessStaffing Staffing( string business ) =>
			business == tuning.HospitalBusiness ? (devMedStaffed || (devMedDuty && Hospital) ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc)
			: business == tuning.EmsBusiness ? (devMedEms || (devMedDuty && devMedRole == "paramedic") ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc)
			: DrnBusinessStaffing.Closed;

		private bool Holds( string business ) =>
			business == tuning.HospitalBusiness ? Hospital : business == tuning.EmsBusiness && devMedRole == "paramedic";

		public bool Serving( Connection actor, string business ) =>
			actor is not null && ReferenceEquals( actor, Connection.Local ) && devMedDuty && Holds( business );

		public DrnMedicalRefusal WhyNotServing( Connection actor, string business ) =>
			!Holds( business ) ? DrnMedicalRefusal.NotStaff : !devMedDuty ? DrnMedicalRefusal.NotOnDuty : DrnMedicalRefusal.None;

		private static int CutPercent => devMedRole switch { "doctor" => 40, "nurse" => 30, "paramedic" => 40, _ => 0 };

		public DrnMedicalRefusal Pay( string business, Connection performer, Connection patient, int fee, Guid receipt )
		{
			if ( paid.Contains( receipt ) ) return DrnMedicalRefusal.None;
			if ( devMedBroke || fee <= 0 ) return DrnMedicalRefusal.NotEnoughMoney;
			var dev = manager.DevSessionFor( Connection.Local );
			if ( dev is null ) return DrnMedicalRefusal.Unavailable;
			if ( patient is not null )
			{
				// Cash first, then bank, as on a server.
				if ( fee > manager.devCash + dev.Wallet ) return DrnMedicalRefusal.NotEnoughMoney;
				var fromCash = Math.Min( manager.devCash, fee );
				manager.devCash -= fromCash;
				dev.Wallet -= fee - fromCash;
			}
			var cut = performer is not null && ReferenceEquals( performer, Connection.Local ) ? fee * CutPercent / 100 : 0;
			dev.Wallet += cut;
			if ( business == tuning.HospitalBusiness && manager.DevFind( DevBizHospital ) is { } hospital )
			{
				hospital.Balance += fee - cut;
				hospital.Log.Insert( 0, new DrnBusinessLogRow( DrnBusinessLogKind.Service, fee - cut, performer is null ? 0 : DevLocalAccount,
					performer is null ? "Doctor" : performer.DisplayName, patient?.DisplayName ?? "Test Patient", DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) );
			}
			paid.Add( receipt );
			manager.DevBankPush( dev );
			Log.Info( $"[drn.medical] dev pay {business}: fee {fee}, cut {cut}, from {(patient is null ? "Test Patient" : "you")}" );
			return DrnMedicalRefusal.None;
		}
	}
#endif
}
