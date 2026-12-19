namespace DarkRPNext;

/// <summary>Where an NPC doctor stands for a business: world position and the yaw it faces.</summary>
internal readonly record struct MedicalPost( string Business, Vector3 Position, float Yaw );

/// <summary>Where a parked ambulance stands at an EMS station (a static prop, not a vehicle).</summary>
internal readonly record struct MedicalBay( Vector3 Position, float Yaw );

/// <summary>
/// The settings the medical flow runs on. The dedicated host builds it from <c>darkrp/medical.json</c> (MedicalPolicy);
/// the editor dev session uses its own short timings. Posts are already filtered to the current map.
/// </summary>
internal sealed class MedicalTuning
{
	internal bool Enabled = true;
	internal string HospitalBusiness = "drn.hospital", EmsBusiness = "drn.ems";
	internal int HealPoints = 50, ReviveHealth = 50;
	internal int HoldSeconds = 20, ReviveWindowSeconds = 300, AcceptSeconds = 45, NpcResponseSeconds = 90, OfferSeconds = 30;
	internal bool NpcDoctor = true, NpcCrew = true;
	internal int TreatRange = 150, ReviveRange = 150, UseRange = 140, WitnessCallRange = 1000;
	internal int RequestIntervalMs = 250, CrewLingerSeconds = 8;
	internal string DoctorPrefab = "prefabs/drn/npc/outfit_doctor.prefab", ParamedicPrefab = "prefabs/drn/npc/outfit_paramedic.prefab";
	internal IReadOnlyList<MedicalPost> Posts = Array.Empty<MedicalPost>();
	internal string AmbulancePrefab = "prefabs/drn/vehicles/ambulance.prefab";
	internal string AmbulanceModel = "models/drn/vehicles/ambulance.vmdl";
	internal int AmbulanceReturnSeconds = 180;
	internal IReadOnlyList<MedicalBay> Bays = Array.Empty<MedicalBay>();
}

/// <summary>
/// What the medical flow needs from businesses and money. The dedicated host answers through <c>Businesses</c>
/// (MedicalBackend.Server.cs); the editor dev session answers from in-memory numbers (GameManager.Medical.Dev.cs).
/// Host and game thread only.
/// </summary>
internal interface IMedicalBackend
{
	/// <summary>True when the flow may run at all (the right host, medical on).</summary>
	bool Active { get; }

	/// <summary>True when fees can be charged now (businesses loaded, money journal attached).</summary>
	bool MoneyReady { get; }

	MedicalTuning Tuning { get; }

	/// <summary>True when the player's profile is open, so they can pay and be served.</summary>
	bool PlayerReady( Connection player );

	/// <summary>The current fee of a service at a business, or null when it isn't offered.</summary>
	int? Fee( string business, DrnMedicalService service );

	string BusinessName( string business );

	/// <summary>Who serves the business now (staff, NPC, changing shift or closed).</summary>
	DrnBusinessStaffing Staffing( string business );

	/// <summary>True when <paramref name="actor"/> is on duty at the business with the Serve permission.</summary>
	bool Serving( Connection actor, string business );

	/// <summary>Refusal for an actor who isn't <see cref="Serving"/>: NotStaff or NotOnDuty.</summary>
	DrnMedicalRefusal WhyNotServing( Connection actor, string business );

	/// <summary>
	/// Charge <paramref name="patient"/> the fee: the performer's role cut to their bank, the rest to the business
	/// (performer null = the NPC fallback, all to the business). Exactly once per <paramref name="receipt"/>.
	/// </summary>
	DrnMedicalRefusal Pay( string business, Connection performer, Connection patient, int fee, Guid receipt );
}
