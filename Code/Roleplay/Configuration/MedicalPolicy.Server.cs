using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Where the NPC doctor of a business stands on one map.</summary>
internal sealed record MedicalDoctorSite( string MapId, string Business, Vector3 Position, float Yaw );

/// <summary>Where EMS staff go on duty and the City directory shows EMS, on one map.</summary>
/// <remarks>Bay: where the parked ambulance stands, optional (none: no ambulance at this station).</remarks>
internal sealed record MedicalStationSite( string MapId, Vector3 Position, int Radius, Vector3? Bay = null, float BayYaw = 0 );

/// <summary>
/// Medical settings (<c>darkrp/medical.json</c>, Docs/Configuration/Medical.md): the hospital and EMS businesses,
/// what heal and revive restore, the death-screen hold, the EMS timings, the NPC doctor and ambulance crew, ranges and
/// sites. Every field is optional. Fees and their bounds are business services in <c>darkrp/business.json</c>
/// (heal, treat and revive for <c>medical.hospital</c>; callout and revive for <c>medical.ems</c>); the CEO or Chief
/// sets them within those bounds.
/// </summary>
internal sealed class MedicalPolicy
{
	internal static MedicalPolicy Defaults { get; } = new();

	internal bool Enabled { get; private set; } = true;
	/// <summary>The hospital business (BusinessPolicy seed) whose NPC doctor and staff heal, treat and revive.</summary>
	internal string HospitalBusiness { get; private set; } = "drn.hospital";
	/// <summary>The EMS business whose paramedics answer calls.</summary>
	internal string EmsBusiness { get; private set; } = "drn.ems";
	/// <summary>Health Heal restores (Treat restores to full).</summary>
	internal int HealPoints { get; private set; } = 50;
	/// <summary>Health a revived player comes back with.</summary>
	internal int ReviveHealth { get; private set; } = 50;
	/// <summary>Seconds a downed player's respawn waits so they can call EMS. 0 = respawn as usual (EMS can still be called quickly).</summary>
	internal int HoldSeconds { get; private set; } = 20;
	/// <summary>Longest a downed player can wait for a revive after death; their call ends then.</summary>
	internal int ReviveWindowSeconds { get; private set; } = 300;
	/// <summary>Seconds on-duty paramedics have to accept a call before the NPC crew takes it.</summary>
	internal int AcceptSeconds { get; private set; } = 45;
	/// <summary>Seconds the NPC ambulance crew takes to arrive (slower than a player).</summary>
	internal int NpcResponseSeconds { get; private set; } = 90;
	/// <summary>Seconds a patient has to accept care offered by staff.</summary>
	internal int OfferSeconds { get; private set; } = 30;
	/// <summary>An NPC doctor treats patients when no hospital staff are on duty.</summary>
	internal bool NpcDoctor { get; private set; } = true;
	/// <summary>An NPC ambulance crew answers calls no paramedic takes.</summary>
	internal bool NpcCrew { get; private set; } = true;
	/// <summary>EMS staff may go on duty anywhere. False (default): at an EMS station, or with a service vehicle (EmsVehicleRange).</summary>
	internal bool EmsDutyAnywhere { get; private set; }
	/// <summary>World units from a vehicle the EMS member drives or owns within which they may go on duty. 0: stations only.</summary>
	internal int EmsVehicleRange { get; private set; } = 400;
	/// <summary>World units within which a living player can call EMS for a downed player (the menu's Call EMS). 0: off.</summary>
	internal int WitnessCallRange { get; private set; } = 1000;
	internal int TreatRange { get; private set; } = 150;
	internal int ReviveRange { get; private set; } = 150;
	/// <summary>How close a player must be to the NPC doctor to use it.</summary>
	internal int UseRange { get; private set; } = 140;
	internal int RequestIntervalMs { get; private set; } = 250;
	/// <summary>Seconds the NPC crew stays at the body after a revive.</summary>
	internal int CrewLingerSeconds { get; private set; } = 8;
	internal string DoctorPrefab { get; private set; } = "prefabs/drn/npc/outfit_doctor.prefab";
	/// <summary>The drivable ambulance parked at each station's Bay (Settings' drn.ambulance, 005d61f).</summary>
	internal string AmbulancePrefab { get; private set; } = "prefabs/drn/vehicles/ambulance.prefab";
	/// <summary>Fallback when AmbulancePrefab can't load: the static parked model (Assets c8826f0).</summary>
	internal string AmbulanceModel { get; private set; } = "models/drn/vehicles/ambulance.vmdl";
	/// <summary>Seconds a bay's ambulance may stand away from its bay with nobody in it before it goes back.</summary>
	internal int AmbulanceReturnSeconds { get; private set; } = 180;
	internal string ParamedicPrefab { get; private set; } = "prefabs/drn/npc/outfit_paramedic.prefab";
	/// <summary>NPC doctor posts per map. A map with none uses the clinic site from darkrp/clinic.json, if any.
	/// Without a Doctors list in the file, the built-in downtown post is used.</summary>
	internal IReadOnlyList<MedicalDoctorSite> Doctors { get; private set; } = DowntownDoctors( "drn.hospital" );
	/// <summary>EMS stations per map (duty and the City directory). Without a Stations list, the built-in downtown station.</summary>
	internal IReadOnlyList<MedicalStationSite> Stations { get; private set; } = DowntownStations();

	internal const string DowntownMap = "thieves.rpdowntown3t";

	/// <summary>Downtown's R1 survey (ad3b2a95; rp_dev_medical clinic uses the same numbers): the clinic behind door pair001, the doctor in the tiled corridor facing
	/// the entrance. The bay is not surveyed yet, so downtown has no parked ambulance by default.</summary>
	private static MedicalDoctorSite[] DowntownDoctors( string business ) =>
		new[] { new MedicalDoctorSite( DowntownMap, business, new Vector3( -5968, 1100, 8 ), 90 ) };

	// A method, not a static field: the static Defaults above is built before any later static field is set (a null Stations broke the tick).
	/// <summary>The pavement outside the clinic entrance (Downtown R1, ad3b2a95).</summary>
	private static MedicalStationSite[] DowntownStations() => new[] { new MedicalStationSite( DowntownMap, new Vector3( -5944, 1560, 0 ), 300 ) };

	internal const int MaxSites = 32;

	private static IEnumerable<JsonProperty> Fields( JsonElement value, string what )
	{
		if ( value.ValueKind != JsonValueKind.Object ) throw new JsonException( $"Expected a {what} object." );
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in value.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Duplicate {what} field {field.Name}." );
			yield return field;
		}
	}

	private static bool Bool( JsonElement value, string name ) =>
		value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new JsonException( $"{name} must be a boolean." );

	private static int Int( JsonElement value, string name, int min, int max ) =>
		value.ValueKind == JsonValueKind.Number && value.TryGetInt32( out var v ) && v >= min && v <= max ? v
		: throw new JsonException( $"{name} must be an integer from {min} to {max}." );

	private static string Business( JsonElement value, string name ) =>
		value.ValueKind == JsonValueKind.String && BusinessPolicy.ValidId( value.GetString() ) ? value.GetString()
		: throw new JsonException( $"{name} must be a business id such as drn.hospital." );

	private static string Prefab( JsonElement value, string name )
	{
		var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
		return text is { Length: >= 8 and <= 160 } && text.EndsWith( ".prefab", StringComparison.Ordinal ) && !text.Contains( ".." )
			&& text.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '/' or '.' or '-' ) ? text
			: throw new JsonException( $"{name} must be a lowercase prefab path such as prefabs/drn/npc/outfit_doctor.prefab." );
	}

	private static string Model( JsonElement value, string name )
	{
		var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
		return text is { Length: >= 6 and <= 160 } && text.EndsWith( ".vmdl", StringComparison.Ordinal ) && !text.Contains( ".." )
			&& text.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '/' or '.' or '-' ) ? text
			: throw new JsonException( $"{name} must be a lowercase model path such as models/drn/vehicles/ambulance.vmdl." );
	}

	private static string Map( JsonElement value )
	{
		var map = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
		return !string.IsNullOrEmpty( map ) && RpConfig.NormalizeMapId( map ) == map ? map
			: throw new JsonException( "MapId must be a lowercase package id or a decimal Workshop id." );
	}

	private static Vector3 Position( JsonElement value )
	{
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 3 )
			throw new JsonException( "Position must be [x, y, z]." );
		var xyz = value.EnumerateArray().Select( v => v.ValueKind == JsonValueKind.Number && v.TryGetDouble( out var d )
			&& double.IsFinite( d ) && Math.Abs( d ) <= 1_000_000 ? (float)d : throw new JsonException( "Position needs finite coordinates from -1000000 to 1000000." ) ).ToArray();
		return new Vector3( xyz[0], xyz[1], xyz[2] );
	}

	private static float Yaw( JsonElement value ) =>
		value.ValueKind == JsonValueKind.Number && value.TryGetDouble( out var d ) && double.IsFinite( d ) && d >= -360 && d <= 360 ? (float)d
		: throw new JsonException( "Yaw must be a number from -360 to 360." );

	private MedicalDoctorSite ParseDoctor( JsonElement value )
	{
		string map = null, business = null;
		Vector3? position = null;
		float yaw = 0;
		foreach ( var f in Fields( value, "doctor site" ) )
			switch ( f.Name )
			{
				case "MapId": map = Map( f.Value ); break;
				case "Business": business = Business( f.Value, "Doctor Business" ); break;
				case "Position": position = Position( f.Value ); break;
				case "Yaw": yaw = Yaw( f.Value ); break;
				default: throw new JsonException( $"Unknown doctor site field {f.Name}." );
			}
		if ( map is null || position is null ) throw new JsonException( "A doctor site needs MapId and Position." );
		return new( map, business ?? HospitalBusiness, position.Value, yaw );
	}

	private static MedicalStationSite ParseStation( JsonElement value )
	{
		string map = null;
		Vector3? position = null;
		var radius = 0;
		Vector3? bay = null;
		var bayYaw = 0f;
		foreach ( var f in Fields( value, "EMS station" ) )
			switch ( f.Name )
			{
				case "MapId": map = Map( f.Value ); break;
				case "Position": position = Position( f.Value ); break;
				case "Radius": radius = Int( f.Value, "Station Radius", 0, 20000 ); break;
				case "Bay": bay = Position( f.Value ); break;
				case "BayYaw": bayYaw = Yaw( f.Value ); break;
				default: throw new JsonException( $"Unknown EMS station field {f.Name}." );
			}
		if ( map is null || position is null ) throw new JsonException( "An EMS station needs MapId and Position." );
		return new( map, position.Value, radius, bay, bayYaw );
	}

	internal static MedicalPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		var p = new MedicalPolicy();
		JsonElement? doctors = null;
		foreach ( var f in Fields( document.RootElement, "medical policy" ) )
			switch ( f.Name )
			{
				case nameof( Enabled ): p.Enabled = Bool( f.Value, f.Name ); break;
				case nameof( HospitalBusiness ): p.HospitalBusiness = Business( f.Value, f.Name ); break;
				case nameof( EmsBusiness ): p.EmsBusiness = Business( f.Value, f.Name ); break;
				case nameof( HealPoints ): p.HealPoints = Int( f.Value, f.Name, 1, 100 ); break;
				case nameof( ReviveHealth ): p.ReviveHealth = Int( f.Value, f.Name, 1, 100 ); break;
				case nameof( HoldSeconds ): p.HoldSeconds = Int( f.Value, f.Name, 0, 120 ); break;
				case nameof( ReviveWindowSeconds ): p.ReviveWindowSeconds = Int( f.Value, f.Name, 10, 1800 ); break;
				case nameof( AcceptSeconds ): p.AcceptSeconds = Int( f.Value, f.Name, 5, 600 ); break;
				case nameof( NpcResponseSeconds ): p.NpcResponseSeconds = Int( f.Value, f.Name, 0, 1800 ); break;
				case nameof( OfferSeconds ): p.OfferSeconds = Int( f.Value, f.Name, 5, 300 ); break;
				case nameof( NpcDoctor ): p.NpcDoctor = Bool( f.Value, f.Name ); break;
				case nameof( NpcCrew ): p.NpcCrew = Bool( f.Value, f.Name ); break;
				case nameof( EmsDutyAnywhere ): p.EmsDutyAnywhere = Bool( f.Value, f.Name ); break;
				case nameof( EmsVehicleRange ): p.EmsVehicleRange = Int( f.Value, f.Name, 0, 2048 ); break;
				case nameof( WitnessCallRange ): p.WitnessCallRange = Int( f.Value, f.Name, 0, 4096 ); break;
				case nameof( TreatRange ): p.TreatRange = Int( f.Value, f.Name, 32, 1024 ); break;
				case nameof( ReviveRange ): p.ReviveRange = Int( f.Value, f.Name, 32, 1024 ); break;
				case nameof( UseRange ): p.UseRange = Int( f.Value, f.Name, 32, 512 ); break;
				case nameof( RequestIntervalMs ): p.RequestIntervalMs = Int( f.Value, f.Name, 0, 5000 ); break;
				case nameof( CrewLingerSeconds ): p.CrewLingerSeconds = Int( f.Value, f.Name, 1, 120 ); break;
				case nameof( DoctorPrefab ): p.DoctorPrefab = Prefab( f.Value, f.Name ); break;
				case nameof( AmbulancePrefab ): p.AmbulancePrefab = Prefab( f.Value, f.Name ); break;
				case nameof( AmbulanceModel ): p.AmbulanceModel = Model( f.Value, f.Name ); break;
				case nameof( AmbulanceReturnSeconds ): p.AmbulanceReturnSeconds = Int( f.Value, f.Name, 10, 3600 ); break;
				case nameof( ParamedicPrefab ): p.ParamedicPrefab = Prefab( f.Value, f.Name ); break;
				case nameof( Doctors ):
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Doctors must be a list." );
					doctors = f.Value.Clone();
					break;
				case nameof( Stations ):
					if ( f.Value.ValueKind != JsonValueKind.Array ) throw new JsonException( "Stations must be a list." );
					p.Stations = f.Value.EnumerateArray().Select( ParseStation ).ToArray();
					if ( p.Stations.Count > MaxSites ) throw new JsonException( $"At most {MaxSites} EMS stations." );
					break;
				default: throw new JsonException( $"Unknown medical policy field {f.Name}." );
			}
		// Parsed last, so a site without Business follows HospitalBusiness wherever it is written in the file.
		if ( doctors is { } list )
		{
			p.Doctors = list.EnumerateArray().Select( p.ParseDoctor ).ToArray();
			if ( p.Doctors.Count > MaxSites ) throw new JsonException( $"At most {MaxSites} doctor sites." );
		}
		else p.Doctors = DowntownDoctors( p.HospitalBusiness );
		if ( p.HospitalBusiness == p.EmsBusiness ) throw new JsonException( "HospitalBusiness and EmsBusiness must differ." );
		if ( p.ReviveWindowSeconds < p.HoldSeconds ) throw new JsonException( "ReviveWindowSeconds must be at least HoldSeconds." );
		return p;
	}

	internal IEnumerable<MedicalDoctorSite> DoctorsOn( string map ) => Doctors.Where( d => d.MapId == map );

	internal IEnumerable<MedicalStationSite> StationsOn( string map ) => Stations.Where( s => s.MapId == map );
}

/// <summary>Scene-local reader for <c>darkrp/medical.json</c>. Publishes only complete, valid replacements.</summary>
internal sealed class MedicalConfig
{
	internal const string Path = "darkrp/medical.json";
	internal MedicalPolicy Current { get; private set; } = MedicalPolicy.Defaults;

	/// <summary>Bumped each time <see cref="Current"/> is replaced.</summary>
	internal int Version { get; private set; }

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != MedicalPolicy.Defaults )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}
			Current = MedicalPolicy.Parse( data.ReadAllText( Path ) );
			Version++;
			error = null;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} Medical settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. Medical settings unchanged."; }
		return false;
	}
}
