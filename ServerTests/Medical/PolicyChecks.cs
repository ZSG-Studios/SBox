using System.Text.Json;
using DarkRPNext;

// MedicalPolicy.Parse and MedicalConfig (darkrp/medical.json), compiled as they are. Every number field at both ends of
// its range and one past each end, every boolean, ids, prefab and model paths, sites, the cross-field rules, the
// example file, and a reload that keeps the last good settings. Includes a0d174a: EmsVehicleRange 0-2048 (400),
// WitnessCallRange 0-4096 (1000), EmsDutyAnywhere false.
static class PolicyChecks
{
	static bool Refused( string json )
	{
		try { MedicalPolicy.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	internal static void Run( Action<bool, string> check )
	{
		var d = MedicalPolicy.Parse( "{}" );
		check( d.Enabled && d.HospitalBusiness == "drn.hospital" && d.EmsBusiness == "drn.ems" && d.NpcDoctor && d.NpcCrew && !d.EmsDutyAnywhere
			&& d.Doctors is [{ MapId: "thieves.rpdowntown3t", Business: "drn.hospital", Yaw: 90 }] && d.Doctors[0].Position == new Sandbox.Vector3( -5968, 1100, 8 )
			&& d.Stations is [{ MapId: "thieves.rpdowntown3t", Radius: 300, BayYaw: 90 }] && d.Stations[0].Position == new Sandbox.Vector3( -5944, 1560, 0 ) && d.Stations[0].Bay == new Sandbox.Vector3( -6250, 1500, 0 ) && d.DoctorPrefab == "prefabs/drn/npc/outfit_doctor.prefab"
			&& d.ParamedicPrefab == "prefabs/drn/npc/outfit_paramedic.prefab" && d.AmbulancePrefab == "prefabs/drn/vehicles/ambulance.prefab", "{} gives the defaults (EMS duty only at a station or a vehicle; downtown's built-in clinic doctor and station, d3b34e53)" );
		check( MedicalPolicy.Parse( """{"HospitalBusiness":"x.h"}""" ).Doctors is [{ Business: "x.h", MapId: "thieves.rpdowntown3t" }]
			&& MedicalPolicy.Parse( """{"Doctors":[]}""" ).Doctors.Count == 0 && MedicalPolicy.Parse( """{"Stations":[]}""" ).Stations.Count == 0
			&& MedicalPolicy.Parse( """{"Doctors":[]}""" ).Stations.Count == 1,
			"the built-in doctor works for the configured hospital; an explicit empty list clears only that list" );
		// The static Defaults (used by the medical tick) must carry the same built-in sites: a static field declared later was
		// still null when Defaults was built, and the tick failed every tick on a dedicated server (Medical, Platform's run).
		check( MedicalPolicy.Defaults.Doctors is { Count: 1 } && MedicalPolicy.Defaults.Stations is { Count: 1 }
			&& MedicalPolicy.Defaults.Doctors.SequenceEqual( d.Doctors ) && MedicalPolicy.Defaults.Stations.SequenceEqual( d.Stations ),
			"MedicalPolicy.Defaults has the same built-in doctor and station as {} (never null from static init order)" );

		var numbers = new (string Name, int Min, int Max, int Default, Func<MedicalPolicy, int> Get)[]
		{
			("HealPoints", 1, 100, 50, p => p.HealPoints),
			("ReviveHealth", 1, 100, 50, p => p.ReviveHealth),
			("HoldSeconds", 0, 120, 20, p => p.HoldSeconds),
			("ReviveWindowSeconds", 10, 1800, 300, p => p.ReviveWindowSeconds),
			("AcceptSeconds", 5, 600, 45, p => p.AcceptSeconds),
			("NpcResponseSeconds", 0, 1800, 90, p => p.NpcResponseSeconds),
			("OfferSeconds", 5, 300, 30, p => p.OfferSeconds),
			("EmsVehicleRange", 0, 2048, 400, p => p.EmsVehicleRange),
			("WitnessCallRange", 0, 4096, 1000, p => p.WitnessCallRange),
			("TreatRange", 32, 1024, 150, p => p.TreatRange),
			("ReviveRange", 32, 1024, 150, p => p.ReviveRange),
			("UseRange", 32, 512, 140, p => p.UseRange),
			("RequestIntervalMs", 0, 5000, 250, p => p.RequestIntervalMs),
			("CrewLingerSeconds", 1, 120, 8, p => p.CrewLingerSeconds),
			("AmbulanceReturnSeconds", 10, 3600, 180, p => p.AmbulanceReturnSeconds),
		};
		foreach ( var (name, min, max, def, get) in numbers )
		{
			// The revive window must be at least the hold, so its low end is tried with no hold.
			var extra = name == "ReviveWindowSeconds" ? ",\"HoldSeconds\":0" : "";
			check( get( d ) == def, $"{name} defaults to {def}" );
			check( get( MedicalPolicy.Parse( $"{{\"{name}\":{min}{extra}}}" ) ) == min && get( MedicalPolicy.Parse( $"{{\"{name}\":{max}{extra}}}" ) ) == max,
				$"{name} accepts {min} and {max}" );
			check( Refused( $"{{\"{name}\":{min - 1}{extra}}}" ) && Refused( $"{{\"{name}\":{max + 1}{extra}}}" ), $"{name} refuses {min - 1} and {max + 1}" );
			check( Refused( $"{{\"{name}\":{min}.5}}" ) && Refused( $"{{\"{name}\":\"{def}\"}}" ) && Refused( $"{{\"{name}\":null}}" ),
				$"{name} must be a whole number, not a fraction, text or null" );
		}

		foreach ( var (name, get) in new (string, Func<MedicalPolicy, bool>)[] {
			("Enabled", p => p.Enabled), ("NpcDoctor", p => p.NpcDoctor), ("NpcCrew", p => p.NpcCrew), ("EmsDutyAnywhere", p => p.EmsDutyAnywhere) } )
			check( get( MedicalPolicy.Parse( $"{{\"{name}\":true}}" ) ) && !get( MedicalPolicy.Parse( $"{{\"{name}\":false}}" ) )
				&& Refused( $"{{\"{name}\":1}}" ) && Refused( $"{{\"{name}\":\"true\"}}" ), $"{name} is a JSON boolean" );

		check( MedicalPolicy.Parse( "{\"HospitalBusiness\":\"my.clinic\",\"EmsBusiness\":\"my.ems_2\"}" ) is { HospitalBusiness: "my.clinic", EmsBusiness: "my.ems_2" },
			"business ids can be changed" );
		check( Refused( "{\"HospitalBusiness\":\"Drn.hospital\"}" ) && Refused( "{\"HospitalBusiness\":\"hospital\"}" ) && Refused( "{\"EmsBusiness\":\"a.b.c\"}" )
			&& Refused( "{\"EmsBusiness\":5}" ) && Refused( "{\"EmsBusiness\":\"drn.hospital\"}" ) && Refused( "{\"HospitalBusiness\":\"drn.ems\"}" ),
			"business ids must be valid (pack.name, lowercase) and the hospital and EMS must differ" );
		check( Refused( "{\"HoldSeconds\":60,\"ReviveWindowSeconds\":59}" ) && MedicalPolicy.Parse( "{\"HoldSeconds\":60,\"ReviveWindowSeconds\":60}" ).ReviveWindowSeconds == 60,
			"the revive window must be at least the hold" );

		foreach ( var name in new[] { "DoctorPrefab", "ParamedicPrefab", "AmbulancePrefab" } )
			check( Refused( $"{{\"{name}\":\"prefabs/Drn/x.prefab\"}}" ) && Refused( $"{{\"{name}\":\"prefabs/../x.prefab\"}}" )
				&& Refused( $"{{\"{name}\":\"prefabs/drn/x.vmdl\"}}" ) && Refused( $"{{\"{name}\":\".prefab\"}}" ) && MedicalPolicy.Parse( $"{{\"{name}\":\"a.prefab\"}}" ) is not null && Refused( $"{{\"{name}\":\"prefabs/drn x.prefab\"}}" )
				&& Refused( $"{{\"{name}\":\"{new string( 'a', 154 )}.prefab\"}}" ) && MedicalPolicy.Parse( $"{{\"{name}\":\"prefabs/my-npc/a_1.prefab\"}}" ) is not null,
				$"{name}: a lowercase .prefab path of 8 to 160 characters, no '..' or spaces" );
		check( Refused( "{\"AmbulanceModel\":\"models/Car.vmdl\"}" ) && Refused( "{\"AmbulanceModel\":\"models/x.prefab\"}" ) && Refused( "{\"AmbulanceModel\":\"../a.vmdl\"}" )
			&& MedicalPolicy.Parse( "{\"AmbulanceModel\":\"models/my/van.vmdl\"}" ) is not null, "AmbulanceModel: no longer used, but an older file that names one still loads" );
		check( MedicalPolicy.Parse( "{\"AmbulancePrefab\":\"\"}" ).AmbulancePrefab == "" && Refused( "{\"DoctorPrefab\":\"\"}" ), "an empty AmbulancePrefab means no ambulances; other prefabs can't be empty" );

		var sites = MedicalPolicy.Parse( "{\"Doctors\":[{\"MapId\":\"facepunch.flatgrass\",\"Position\":[1,2,3]},{\"MapId\":\"12345\",\"Business\":\"my.clinic\",\"Position\":[0,0,0],\"Yaw\":-90}],"
			+ "\"HospitalBusiness\":\"my.hospital\",\"Stations\":[{\"MapId\":\"facepunch.flatgrass\",\"Position\":[5,5,5],\"Radius\":300,\"Bay\":[6,6,6],\"BayYaw\":180},{\"MapId\":\"facepunch.flatgrass\",\"Position\":[9,9,9]}]}" );
		check( sites.Doctors is [{ MapId: "facepunch.flatgrass", Business: "my.hospital", Yaw: 0 }, { MapId: "12345", Business: "my.clinic", Yaw: -90 }],
			"a doctor site without Business follows HospitalBusiness even when that is written after it" );
		check( sites.Stations is [{ Radius: 300, Bay: { } bay, BayYaw: 180 }, { Radius: 0, Bay: null }] && bay.z == 6
			&& sites.StationsOn( "facepunch.flatgrass" ).Count() == 2 && !sites.StationsOn( "other.map" ).Any() && sites.DoctorsOn( "12345" ).Count() == 1,
			"stations: radius and bay optional; sites are listed per map" );
		foreach ( var (bad, why) in new[] {
			("{\"Doctors\":{}}", "Doctors not a list"),
			("{\"Stations\":5}", "Stations not a list"),
			("{\"Doctors\":[{\"Position\":[1,2,3]}]}", "doctor without MapId"),
			("{\"Stations\":[{\"MapId\":\"my.map\"}]}", "station without Position"),
			("{\"Doctors\":[{\"MapId\":\"Facepunch.Flatgrass\",\"Position\":[1,2,3]}]}", "uppercase map id"),
			("{\"Doctors\":[{\"MapId\":\"0123\",\"Position\":[1,2,3]}]}", "Workshop id with a leading zero"),
			("{\"Doctors\":[{\"MapId\":\"my.map\",\"Position\":[1,2]}]}", "two coordinates"),
			("{\"Doctors\":[{\"MapId\":\"my.map\",\"Position\":[1,2,1000001]}]}", "coordinate past 1000000"),
			("{\"Doctors\":[{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"Yaw\":361}]}", "yaw past 360"),
			("{\"Doctors\":[{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"Business\":\"Bad\"}]}", "bad doctor business"),
			("{\"Doctors\":[{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"Nope\":1}]}", "unknown doctor field"),
			("{\"Stations\":[{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"Radius\":20001}]}", "radius past 20000"),
			("{\"Stations\":[{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"Bay\":[1,2]}]}", "bay with two coordinates"),
			("{\"Stations\":[{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"MapId\":\"my.map2\"}]}", "repeated station field") } )
			check( Refused( bad ), $"site refused: {why}" );
		string Many( string kind, int n ) => $"{{\"{kind}\":[" + string.Join( ',', Enumerable.Repeat( "{\"MapId\":\"my.map\",\"Position\":[1,2,3]}", n ) ) + "]}";
		check( MedicalPolicy.Parse( Many( "Doctors", 32 ) ).Doctors.Count == 32 && Refused( Many( "Doctors", 33 ) )
			&& MedicalPolicy.Parse( Many( "Stations", 32 ) ).Stations.Count == 32 && Refused( Many( "Stations", 33 ) ), "at most 32 doctor sites and 32 stations" );
		check( Refused( "{\"Nope\":1}" ) && Refused( "{\"HealPoints\":10,\"HealPoints\":20}" ) && Refused( "[]" ) && Refused( "5" ) && Refused( "{\"enabled\":true}" ),
			"unknown, repeated or wrongly cased fields and a non-object file are refused" );

		var example = MedicalPolicy.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "docs", "medical.example.json" ) ) );
		check( numbers.All( n => n.Get( example ) == n.Get( d ) ) && example.EmsDutyAnywhere == d.EmsDutyAnywhere && example.EmsBusiness == d.EmsBusiness
			&& example.AmbulancePrefab == d.AmbulancePrefab, "medical.example.json parses and matches the defaults" );

		// MedicalConfig: only complete, valid replacements are published.
		var files = Sandbox.FileSystem.Data.Files;
		var config = new MedicalConfig();
		check( config.TryReload( out var error ) && error is null && config.Current == MedicalPolicy.Defaults && config.Version == 0,
			"no darkrp/medical.json: the defaults, nothing to report" );
		files[MedicalConfig.Path] = "{\"HealPoints\":30}";
		check( config.TryReload( out error ) && config.Current.HealPoints == 30 && config.Version == 1, "a valid file applies and bumps Version" );
		files[MedicalConfig.Path] = "{\"HealPoints\":300}";
		check( !config.TryReload( out error ) && error.Contains( "HealPoints" ) && error.Contains( "unchanged" ) && config.Current.HealPoints == 30 && config.Version == 1,
			"an invalid file is refused with the field named; the last good settings stay" );
		files[MedicalConfig.Path] = "{\"HealPoints\":";
		check( !config.TryReload( out _ ) && config.Current.HealPoints == 30, "a broken file keeps the last good settings" );
		Sandbox.FileSystem.Data.FailRead = true;
		check( !config.TryReload( out error ) && error.StartsWith( "Cannot read" ) && config.Current.HealPoints == 30, "a read failure keeps the last good settings" );
		Sandbox.FileSystem.Data.FailRead = false;
		files.Remove( MedicalConfig.Path );
		check( !config.TryReload( out error ) && error.Contains( "{}" ) && config.Current.HealPoints == 30,
			"deleting the file after custom settings is refused (write {} to restore defaults)" );
	}
}
