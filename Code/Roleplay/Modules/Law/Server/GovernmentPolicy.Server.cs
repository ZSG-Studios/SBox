using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>One permit type. Issuer is "cityhall" (Mayor or City Hall staff on duty) or "police" (police on duty, and the Mayor).</summary>
internal sealed record PermitTemplate( string Id, string Name, string Issuer, int Fee, int Minutes, bool SelfService );

/// <summary>Where one police car is parked on a map.</summary>
internal sealed record PoliceCarBay( string MapId, float X, float Y, float Z, float Yaw );

/// <summary>
/// City government settings (<c>darkrp/government.json</c>): permits, emergency limits, police fines and arrests,
/// announcements and automatic Mayor elections. Every key is optional; unknown keys are refused.
/// </summary>
internal sealed class GovernmentPolicy
{
	internal static GovernmentPolicy Defaults { get; } = new();

	/// <summary>Master switch for the Mayor's powers, permits, emergencies, fines and arrests.</summary>
	internal bool Enabled { get; private set; } = true;
	/// <summary>Business type ids whose on-duty members count as police and City Hall staff.</summary>
	internal string PoliceType { get; private set; } = "gov.police";
	internal string CityHallType { get; private set; } = "gov.cityhall";

	internal int FineMin { get; private set; } = 10;
	internal int FineMax { get; private set; } = 2000;
	/// <summary>When true a fine's reason must be the exact id of an active law.</summary>
	internal bool FineNeedsLaw { get; private set; } = false;
	/// <summary>Seconds one officer waits between fines.</summary>
	internal int FineCooldownSeconds { get; private set; } = 10;
	/// <summary>Seconds one officer waits between arrests.</summary>
	internal int ArrestCooldownSeconds { get; private set; } = 10;
	/// <summary>Largest distance (world units) between the officer and the player they fine or arrest.</summary>
	internal int ActionRange { get; private set; } = 200;

	internal int EmergencyMaxMinutes { get; private set; } = 30;
	internal int EmergencyCooldownSeconds { get; private set; } = 300;
	/// <summary>An emergency ends when the Mayor who declared it leaves office.</summary>
	internal bool EmergencyEndsWithMayor { get; private set; } = true;

	internal int AnnounceCooldownSeconds { get; private set; } = 30;
	internal int AnnounceMaxLength { get; private set; } = 200;
	/// <summary>Seconds between law changes made by the Mayor (enact or repeal).</summary>
	internal int MayorLawCooldownSeconds { get; private set; } = 60;

	/// <summary>Curfew: a fine for each player found outdoors, every CurfewIntervalSeconds after a warning. 0 = no curfew fines (default).</summary>
	internal int CurfewFine { get; private set; } = 0;
	internal int CurfewIntervalSeconds { get; private set; } = 120;
	/// <summary>Lockdown: city-owned building doors stay locked (Downtown and Property read this through Rp.Government).</summary>
	internal bool LockdownLocksCityDoors { get; private set; } = false;
	/// <summary>Lockdown: players may not spawn props or entities (Protection reads this through Rp.Government).</summary>
	internal bool LockdownBlocksSpawning { get; private set; } = false;

	/// <summary>Warrants: police on duty or the Mayor; longest validity in minutes.</summary>
	internal int WarrantMaxMinutes { get; private set; } = 60;
	internal int WarrantDefaultMinutes { get; private set; } = 30;
	/// <summary>Players held in one jail cell at once.</summary>
	internal int CellCapacity { get; private set; } = 2;

	/// <summary>Seconds a police baton strike stuns a player (no damage). 0 turns the stun off.</summary>
	internal int BatonStunSeconds { get; private set; } = 3;

	/// <summary>The car parked at each police bay (the drn.police car), for police on duty. "" = no police cars.</summary>
	internal string PoliceCarPrefab { get; private set; } = "prefabs/drn/vehicles/police.prefab";
	/// <summary>Seconds a police car may stand away from its bay with nobody driving before it is parked back there.</summary>
	internal int PoliceCarReturnSeconds { get; private set; } = 180;
	/// <summary>Police parking bays per map. Without the list in the file, the built-in downtown bays.</summary>
	internal IReadOnlyList<PoliceCarBay> PoliceCarBays { get; private set; } = DowntownPoliceBays();

	// A method, not a static field: Defaults above is built before any later static field is set.
	// North of the courthouse, nose to the road. Measured by Downtown offline, not yet seen in game.
	private static PoliceCarBay[] DowntownPoliceBays() => new PoliceCarBay[]
	{
		new( "thieves.rpdowntown3t", -580, -1040, 0, 90 ),
		new( "thieves.rpdowntown3t", -420, -1040, 0, 90 )
	};

	internal const int MaxPoliceCarBays = 16;

	/// <summary>Players can vote a job holder back to Citizen (P-19).</summary>
	internal bool DemoteEnabled { get; private set; } = true;
	/// <summary>Players online (ready profiles) needed before a demotion vote can start.</summary>
	internal int DemoteMinPlayers { get; private set; } = 4;
	/// <summary>How long a demotion vote stays open.</summary>
	internal int DemoteSeconds { get; private set; } = 60;
	/// <summary>Share of eligible voters (everyone online but the target) who must vote for the result to count.</summary>
	internal int DemoteQuorumPercent { get; private set; } = 40;
	/// <summary>Wait before the same player can start another demotion vote.</summary>
	internal int DemoteCooldownSeconds { get; private set; } = 300;
	/// <summary>Wait before the same player can face another demotion vote.</summary>
	internal int DemoteTargetCooldownSeconds { get; private set; } = 600;

	/// <summary>Open Mayor nominations by itself when no Mayor is in office and enough players are online.</summary>
	internal bool AutoElection { get; private set; } = true;
	/// <summary>Seconds without a Mayor (and between failed attempts) before nominations open by themselves.</summary>
	internal int AutoElectionDelaySeconds { get; private set; } = 180;

	internal IReadOnlyList<PermitTemplate> Permits { get; private set; } = new[]
	{
		new PermitTemplate( "gun", "Gun licence", "police", 500, 0, true ),
		new PermitTemplate( "business", "Business licence", "cityhall", 250, 0, true ),
		new PermitTemplate( "event", "Event permit", "cityhall", 100, 60, true ),
		new PermitTemplate( "construction", "Construction permit", "cityhall", 150, 120, true ),
	};

	internal PermitTemplate Permit( string id ) => Permits.FirstOrDefault( p => p.Id == id );

	private static bool ValidId( string id ) => !string.IsNullOrEmpty( id ) && id.Length <= 32
		&& id.All( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-' or '.' );

	private static int Int( JsonElement v, string name, int min, int max ) =>
		v.ValueKind == JsonValueKind.Number && v.TryGetInt32( out var n ) && n >= min && n <= max ? n
		: throw new JsonException( $"{name} must be an integer from {min} to {max}." );

	private static bool Bool( JsonElement v, string name ) =>
		v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : throw new JsonException( $"{name} must be true or false." );

	private static string Text( JsonElement v, string name, int max ) =>
		v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s && s.Length <= max && s.Trim() == s ? s
		: throw new JsonException( $"{name} must be text of 1 to {max} characters." );

	internal static GovernmentPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException( "Expected a government settings object." );
		var p = new GovernmentPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var f in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( f.Name ) ) throw new JsonException( $"Duplicate field {f.Name}." );
			var v = f.Value;
			switch ( f.Name )
			{
				case nameof( Enabled ): p.Enabled = Bool( v, f.Name ); break;
				case nameof( PoliceType ): p.PoliceType = ValidId( Text( v, f.Name, 32 ) ) ? v.GetString() : throw new JsonException( "PoliceType must be a business type id." ); break;
				case nameof( CityHallType ): p.CityHallType = ValidId( Text( v, f.Name, 32 ) ) ? v.GetString() : throw new JsonException( "CityHallType must be a business type id." ); break;
				case nameof( FineMin ): p.FineMin = Int( v, f.Name, 1, 1_000_000 ); break;
				case nameof( FineMax ): p.FineMax = Int( v, f.Name, 1, 1_000_000 ); break;
				case nameof( FineNeedsLaw ): p.FineNeedsLaw = Bool( v, f.Name ); break;
				case nameof( FineCooldownSeconds ): p.FineCooldownSeconds = Int( v, f.Name, 0, 3600 ); break;
				case nameof( ArrestCooldownSeconds ): p.ArrestCooldownSeconds = Int( v, f.Name, 0, 3600 ); break;
				case nameof( ActionRange ): p.ActionRange = Int( v, f.Name, 32, 2000 ); break;
				case nameof( EmergencyMaxMinutes ): p.EmergencyMaxMinutes = Int( v, f.Name, 1, 240 ); break;
				case nameof( EmergencyCooldownSeconds ): p.EmergencyCooldownSeconds = Int( v, f.Name, 0, 86400 ); break;
				case nameof( EmergencyEndsWithMayor ): p.EmergencyEndsWithMayor = Bool( v, f.Name ); break;
				case nameof( AnnounceCooldownSeconds ): p.AnnounceCooldownSeconds = Int( v, f.Name, 0, 3600 ); break;
				case nameof( AnnounceMaxLength ): p.AnnounceMaxLength = Int( v, f.Name, 16, 240 ); break;
				case nameof( MayorLawCooldownSeconds ): p.MayorLawCooldownSeconds = Int( v, f.Name, 0, 3600 ); break;
				case nameof( CurfewFine ): p.CurfewFine = Int( v, f.Name, 0, 1_000_000 ); break;
				case nameof( CurfewIntervalSeconds ): p.CurfewIntervalSeconds = Int( v, f.Name, 30, 3600 ); break;
				case nameof( LockdownLocksCityDoors ): p.LockdownLocksCityDoors = Bool( v, f.Name ); break;
				case nameof( LockdownBlocksSpawning ): p.LockdownBlocksSpawning = Bool( v, f.Name ); break;
				case nameof( WarrantMaxMinutes ): p.WarrantMaxMinutes = Int( v, f.Name, 1, 1440 ); break;
				case nameof( WarrantDefaultMinutes ): p.WarrantDefaultMinutes = Int( v, f.Name, 1, 1440 ); break;
				case nameof( CellCapacity ): p.CellCapacity = Int( v, f.Name, 1, 4 ); break;
				case nameof( BatonStunSeconds ): p.BatonStunSeconds = Int( v, f.Name, 0, 10 ); break;
				case nameof( PoliceCarPrefab ): p.PoliceCarPrefab = CarPrefab( v, f.Name ); break;
				case nameof( PoliceCarReturnSeconds ): p.PoliceCarReturnSeconds = Int( v, f.Name, 10, 3600 ); break;
				case nameof( PoliceCarBays ):
					if ( v.ValueKind != JsonValueKind.Array || v.GetArrayLength() > MaxPoliceCarBays )
						throw new JsonException( $"PoliceCarBays must be a list of at most {MaxPoliceCarBays} bays." );
					p.PoliceCarBays = v.EnumerateArray().Select( ParseBay ).ToArray();
					break;
				case nameof( DemoteEnabled ): p.DemoteEnabled = Bool( v, f.Name ); break;
				case nameof( DemoteMinPlayers ): p.DemoteMinPlayers = Int( v, f.Name, 2, 256 ); break;
				case nameof( DemoteSeconds ): p.DemoteSeconds = Int( v, f.Name, 20, 600 ); break;
				case nameof( DemoteQuorumPercent ): p.DemoteQuorumPercent = Int( v, f.Name, 1, 100 ); break;
				case nameof( DemoteCooldownSeconds ): p.DemoteCooldownSeconds = Int( v, f.Name, 0, 86400 ); break;
				case nameof( DemoteTargetCooldownSeconds ): p.DemoteTargetCooldownSeconds = Int( v, f.Name, 0, 86400 ); break;
				case nameof( AutoElection ): p.AutoElection = Bool( v, f.Name ); break;
				case nameof( AutoElectionDelaySeconds ): p.AutoElectionDelaySeconds = Int( v, f.Name, 30, 86400 ); break;
				case nameof( Permits ):
					if ( v.ValueKind != JsonValueKind.Array ) throw new JsonException( "Permits must be a list." );
					var list = new List<PermitTemplate>();
					foreach ( var item in v.EnumerateArray() ) list.Add( ParsePermit( item ) );
					if ( list.Count > 16 || list.Select( x => x.Id ).Distinct().Count() != list.Count )
						throw new JsonException( "Permits: at most 16, each id once." );
					p.Permits = list;
					break;
				default: throw new JsonException( $"Unknown government field {f.Name}." );
			}
		}
		if ( p.FineMin > p.FineMax ) throw new JsonException( "Need FineMin <= FineMax." );
		if ( p.WarrantDefaultMinutes > p.WarrantMaxMinutes ) throw new JsonException( "Need WarrantDefaultMinutes <= WarrantMaxMinutes." );
		if ( p.PoliceType == p.CityHallType ) throw new JsonException( "PoliceType and CityHallType must differ." );
		return p;
	}

	private static string CarPrefab( JsonElement v, string name )
	{
		var text = v.ValueKind == JsonValueKind.String ? v.GetString() : null;
		return text == "" || text is { Length: >= 8 and <= 160 } && text.EndsWith( ".prefab", StringComparison.Ordinal ) && !text.Contains( ".." )
			&& text.All( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '/' or '.' or '-' ) ? text
			: throw new JsonException( $"{name} must be a lowercase prefab path such as prefabs/drn/vehicles/police.prefab, or empty for none." );
	}

	private static float Number( JsonElement v, string name, double limit ) =>
		v.ValueKind == JsonValueKind.Number && v.TryGetDouble( out var d ) && double.IsFinite( d ) && Math.Abs( d ) <= limit ? (float)d
		: throw new JsonException( $"{name} must be a number from -{limit:0} to {limit:0}." );

	private static PoliceCarBay ParseBay( JsonElement item )
	{
		if ( item.ValueKind != JsonValueKind.Object ) throw new JsonException( "Each police car bay is an object." );
		string map = null;
		float[] at = null;
		var yaw = 0f;
		foreach ( var f in item.EnumerateObject() )
		{
			switch ( f.Name )
			{
				case "MapId":
					map = Text( f.Value, "MapId", 128 );
					if ( map != map.ToLowerInvariant() ) throw new JsonException( "MapId must be a lowercase package id or a decimal Workshop id." );
					break;
				case "Position":
					if ( f.Value.ValueKind != JsonValueKind.Array || f.Value.GetArrayLength() != 3 ) throw new JsonException( "Position must be [x, y, z]." );
					at = f.Value.EnumerateArray().Select( n => Number( n, "Position", 1_000_000 ) ).ToArray();
					break;
				case "Yaw": yaw = Number( f.Value, "Yaw", 360 ); break;
				default: throw new JsonException( $"Unknown police car bay field {f.Name}." );
			}
		}
		if ( map is null || at is null ) throw new JsonException( "A police car bay needs MapId and Position." );
		return new PoliceCarBay( map, at[0], at[1], at[2], yaw );
	}

	private static PermitTemplate ParsePermit( JsonElement item )
	{
		if ( item.ValueKind != JsonValueKind.Object ) throw new JsonException( "Each permit is an object." );
		string id = null, name = null, issuer = "cityhall";
		int fee = 0, minutes = 0;
		var self = true;
		foreach ( var f in item.EnumerateObject() )
		{
			switch ( f.Name )
			{
				case "Id": id = Text( f.Value, "Id", 32 ); break;
				case "Name": name = Text( f.Value, "Name", 48 ); break;
				case "Issuer": issuer = Text( f.Value, "Issuer", 16 ); break;
				case "Fee": fee = Int( f.Value, "Fee", 0, 1_000_000 ); break;
				case "Minutes": minutes = Int( f.Value, "Minutes", 0, 525_600 ); break;
				case "SelfService": self = Bool( f.Value, "SelfService" ); break;
				default: throw new JsonException( $"Unknown permit field {f.Name}." );
			}
		}
		if ( !ValidId( id ) || name is null ) throw new JsonException( "Each permit needs Id (a-z, 0-9, _ - .) and Name." );
		if ( issuer is not ("cityhall" or "police") ) throw new JsonException( "Permit Issuer must be cityhall or police." );
		return new PermitTemplate( id, name, issuer, fee, minutes, self );
	}
}

/// <summary>Scene-local reader for <c>darkrp/government.json</c>. A missing file means the defaults.</summary>
internal sealed class GovernmentConfig
{
	internal const string Path = "darkrp/government.json";
	internal GovernmentPolicy Current { get; private set; } = GovernmentPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = null;
		try
		{
			var data = FileSystem.Data;
			Current = data.FileExists( Path ) ? GovernmentPolicy.Parse( data.ReadAllText( Path ) ) : GovernmentPolicy.Defaults;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} Government settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. Government settings unchanged."; }
		return false;
	}
}
