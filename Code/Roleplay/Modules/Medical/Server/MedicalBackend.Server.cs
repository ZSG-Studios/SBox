using DarkRPNext;

// The dedicated host's medical backend: fees, duty and staffing from Businesses, money through Businesses.PayService
// (the performer's role cut to their bank, the rest to the business; the NPC fallback pays all to the business),
// settings from darkrp/medical.json (MedicalPolicy), NPC doctor posts from that file or the clinic site.
public sealed partial class GameManager
{
	private readonly MedicalConfig medicalConfig = new();
	private ServerMedicalBackend medicalServerBackend;
	private bool medicalConfigTried;

	/// <summary>
	/// EMS duty's service-vehicle rule: is the actor alive and driving a vehicle, within <paramref name="range"/> of a vehicle
	/// they own, or within range of a station ambulance? On a map with ambulance bays only ambulances count (a station's,
	/// or an owned drn.ambulance); on a map without bays any vehicle does.
	/// </summary>
	private bool MedicalNearServiceVehicle( Connection actor, int range, MedicalTuning tuning )
	{
		if ( range <= 0 || MedicalPawn( actor ) is not { } pawn ) return false;
		var ambulanceOnly = tuning is { Bays.Count: > 0 };
		foreach ( var vehicle in Scene.GetAllComponents<FourWheelVehicle>() )
		{
			if ( !vehicle.IsValid() ) continue;
			var ambulance = IsAmbulance( vehicle, tuning?.AmbulancePrefab );
			if ( ambulanceOnly && !ambulance ) continue;
			if ( vehicle.Seat.IsValid() && ReferenceEquals( vehicle.Seat.GetOccupant()?.GetComponent<Player>(), pawn ) ) return true;
			if ( !MedicalInRange( pawn.WorldPosition, vehicle.WorldPosition, range ) ) continue;
			if ( ambulance && vehicle.GameObject.Root.Tags.Has( EmsVehicleTag ) ) return true;
			if ( vehicle.GameObject.Root.GetComponent<Ownable>() is { } owned && owned.Owner is { } owner && owner.Id == actor.Id ) return true;
		}
		return false;
	}

	partial void MedicalBackendFor( ref IMedicalBackend backend )
	{
		if ( !Application.IsDedicatedServer || !OwnsActiveScene() ) return;
		if ( !medicalConfigTried )
		{
			medicalConfigTried = true;
			if ( !medicalConfig.TryReload( out var error ) ) Log.Warning( error );
		}
		backend = medicalServerBackend ??= new ServerMedicalBackend( this );
	}

	[ConCmd( "rp_medical_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/medical.json." )]
	public static void ReloadMedicalPolicy( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager ) return;
		manager.medicalConfigTried = true;
		if ( !manager.medicalConfig.TryReload( out var error ) ) { Log.Warning( error ); return; }
		Log.Info( "[drn.medical] Medical settings loaded." );
	}

	private string MedicalMapId()
	{
		MapInstance launch = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || !map.Active || !map.UseMapFromLaunch ) continue;
			if ( launch is not null || !map.IsLoaded ) return null;
			launch = map;
		}
		var id = launch is null ? "" : RpConfig.NormalizeMapId( launch.MapName );
		return string.IsNullOrEmpty( id ) ? null : id;
	}

	private sealed class ServerMedicalBackend : IMedicalBackend
	{
		private readonly GameManager manager;
		private MedicalTuning tuning;
		private (int Version, string Map, bool Clinic) built = (-1, null, false);
		private IDisposable dutyCheck;
		private string dutyType;
		private bool driverCheckSet;
		private double nextCheck;

		internal ServerMedicalBackend( GameManager manager ) => this.manager = manager;

		public bool Active => Application.IsDedicatedServer && manager.OwnsActiveScene() && Businesses.Available;

		public bool MoneyReady => Businesses.LedgerReady;

		public MedicalTuning Tuning
		{
			get
			{
				// The map, the clinic and the config are looked at again every two seconds, not on every read.
				if ( tuning is not null && RealTime.NowDouble < nextCheck ) return tuning;
				nextCheck = RealTime.NowDouble + 2;
				var policy = manager.medicalConfig.Current;
				var map = manager.MedicalMapId();
				var clinic = !policy.DoctorsOn( map ?? "" ).Any() && manager.TryReadClinic( false, out _, out _, out _ );
				if ( tuning is null || built != (manager.medicalConfig.Version, map, clinic) )
				{
					built = (manager.medicalConfig.Version, map, clinic);
					tuning = Build( policy, map, clinic );
				}
				KeepDutyCheck( policy );
				return tuning;
			}
		}

		private MedicalTuning Build( MedicalPolicy policy, string map, bool clinic )
		{
			var posts = new List<MedicalPost>();
			if ( map is not null )
				posts.AddRange( policy.DoctorsOn( map ).Select( d => new MedicalPost( d.Business, d.Position, d.Yaw ) ) );
			// No doctor configured for this map: the NPC doctor stands at the clinic from darkrp/clinic.json (Api/Clinics).
			if ( posts.Count == 0 && clinic && manager.TryReadClinic( false, out _, out var position, out _ ) )
				posts.Add( new MedicalPost( policy.HospitalBusiness, position, 0 ) );
			// Staff go on duty where the NPC doctor stands, and the City directory lists it there, unless a site is set already.
			if ( manager.LoadedBusinessBook is { } book )
			{
				if ( posts.FirstOrDefault( p => p.Business == policy.HospitalBusiness ) is { Business: not null } first
					&& !book.TryGetSite( policy.HospitalBusiness, out _ ) )
					Businesses.SetSite( policy.HospitalBusiness, first.Position );
				if ( map is not null && policy.StationsOn( map ).FirstOrDefault() is { } station && !book.TryGetSite( policy.EmsBusiness, out _ ) )
					Businesses.SetSite( policy.EmsBusiness, station.Position, station.Radius );
			}
			return new MedicalTuning
			{
				Enabled = policy.Enabled,
				HospitalBusiness = policy.HospitalBusiness,
				EmsBusiness = policy.EmsBusiness,
				HealPoints = policy.HealPoints,
				ReviveHealth = policy.ReviveHealth,
				HoldSeconds = policy.HoldSeconds,
				ReviveWindowSeconds = policy.ReviveWindowSeconds,
				AcceptSeconds = policy.AcceptSeconds,
				NpcResponseSeconds = policy.NpcResponseSeconds,
				OfferSeconds = policy.OfferSeconds,
				NpcDoctor = policy.NpcDoctor,
				NpcCrew = policy.NpcCrew,
				TreatRange = policy.TreatRange,
				ReviveRange = policy.ReviveRange,
				UseRange = policy.UseRange,
				WitnessCallRange = policy.WitnessCallRange,
				RequestIntervalMs = policy.RequestIntervalMs,
				CrewLingerSeconds = policy.CrewLingerSeconds,
				DoctorPrefab = policy.DoctorPrefab,
				ParamedicPrefab = policy.ParamedicPrefab,
				Posts = posts,
				AmbulancePrefab = policy.AmbulancePrefab,
				AmbulanceModel = policy.AmbulanceModel,
				AmbulanceReturnSeconds = policy.AmbulanceReturnSeconds,
				Bays = map is null ? Array.Empty<MedicalBay>()
					: policy.StationsOn( map ).Where( s => s.Bay is not null ).Select( s => new MedicalBay( s.Bay.Value, s.BayYaw ) ).ToArray()
			};
		}

		// EMS works from a service vehicle (Business-Plan section 1): its staff go on duty at the EMS station (Business's site
		// range) or within EmsVehicleRange of a vehicle they drive or own; EmsDutyAnywhere lifts the rule (duty-check seam).
		private void KeepDutyCheck( MedicalPolicy policy )
		{
			// Station ambulances (tagged drn_ems_vehicle) are driven by EMS staff on duty only (Vehicles' driver check, 88c0c60).
			if ( !driverCheckSet )
			{
				driverCheckSet = true;
				SetDriverCheck( EmsVehicleTag, caller => Serving( caller, manager.medicalConfig.Current.EmsBusiness ) );
			}
			var type = Businesses.Get( policy.EmsBusiness )?.Type;
			if ( type == dutyType && dutyCheck is not null ) return;
			dutyCheck?.Dispose();
			dutyType = type;
			dutyCheck = type is null ? null
				: Businesses.SetDutyCheck( type, ( actor, id ) => id == manager.medicalConfig.Current.EmsBusiness
					&& (manager.medicalConfig.Current.EmsDutyAnywhere || manager.MedicalNearServiceVehicle( actor, manager.medicalConfig.Current.EmsVehicleRange, tuning )) );
		}

		public bool PlayerReady( Connection player ) => player is not null && manager.ProfileReady( player );

		public int? Fee( string business, DrnMedicalService service ) =>
			DrnMedicalRules.ServiceId( service ) is { } id ? Businesses.Fee( business, id ) : null;

		public string BusinessName( string business ) => Businesses.Get( business )?.Name ?? business ?? "";

		public DrnBusinessStaffing Staffing( string business ) => Businesses.Staffing( business );

		public bool Serving( Connection actor, string business ) =>
			actor is not null && Businesses.IsOnDuty( actor, business ) && Businesses.Can( actor, business, DrnBusinessPermission.Serve );

		public DrnMedicalRefusal WhyNotServing( Connection actor, string business ) =>
			!Businesses.Can( actor, business, DrnBusinessPermission.Serve ) ? DrnMedicalRefusal.NotStaff
			: !Businesses.IsOnDuty( actor, business ) ? DrnMedicalRefusal.NotOnDuty
			: DrnMedicalRefusal.None;

		public DrnMedicalRefusal Pay( string business, Connection performer, Connection patient, int fee, Guid receipt )
		{
			if ( patient is null ) return DrnMedicalRefusal.NoPatient;
			return Businesses.PayService( business, performer, patient, fee, receipt ) switch
			{
				DrnBusinessRefusal.None => DrnMedicalRefusal.None,
				DrnBusinessRefusal.NotEnoughMoney => DrnMedicalRefusal.NotEnoughMoney,
				DrnBusinessRefusal.Closed => DrnMedicalRefusal.Closed,
				DrnBusinessRefusal.NotOnDuty => DrnMedicalRefusal.NotOnDuty,
				DrnBusinessRefusal.NotMember or DrnBusinessRefusal.NoPermission => DrnMedicalRefusal.NotStaff,
				DrnBusinessRefusal.Busy => DrnMedicalRefusal.Busy,
				DrnBusinessRefusal.Disabled => DrnMedicalRefusal.Disabled,
				DrnBusinessRefusal.NotOnline => DrnMedicalRefusal.NoPatient,
				DrnBusinessRefusal.NoBusiness or DrnBusinessRefusal.InvalidAmount or DrnBusinessRefusal.OutOfBounds => DrnMedicalRefusal.NoService,
				_ => DrnMedicalRefusal.Unavailable
			};
		}
	}
}
