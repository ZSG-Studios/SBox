using DarkRPNext;
using Sandbox;
using System.Text.Json;

/// <summary>
/// Job loadouts (Settings 3daba9d, ruling "Job loadouts"): darkrp/job-loadouts.json through JobLoadoutConfig.Parse,
/// For and TryReload, and the source of Server's GameManager.JobLoadout pass-through (the half this suite does not
/// compile: it needs CityJobs, DrnLoadoutGuard and the session).
/// </summary>
internal static class JobLoadoutChecks
{
	static bool Rejects( string json )
	{
		try { JobLoadoutConfig.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	internal static void Run( Action<bool, string> check )
	{
		const string pistol = "weapons/colt1911/colt1911.prefab";
		var one = JobLoadoutConfig.Parse( $$"""{"drn.police":["{{pistol}}"],"pack.medic":[]}""" );
		check( one.Count == 2 && one["drn.police"].SequenceEqual( new[] { pistol } ) && one["pack.medic"].Count == 0,
			"job loadouts: an object of pack.name job ids, each an array of prefab paths; [] is allowed" );
		var eight = string.Join( ",", Enumerable.Range( 1, 8 ).Select( i => $"\"weapons/w{i}/w{i}.prefab\"" ) );
		var nine = string.Join( ",", Enumerable.Range( 1, 9 ).Select( i => $"\"weapons/w{i}/w{i}.prefab\"" ) );
		check( JobLoadoutConfig.Parse( $$"""{"drn.guard":[{{eight}}]}""" )["drn.guard"].Count == 8 && Rejects( $$"""{"drn.guard":[{{nine}}]}""" ),
			"job loadouts: 8 weapons per job, a 9th refuses the file" );
		check( Rejects( $$"""{"drn.guard":["{{pistol}}","{{pistol.ToUpperInvariant().Replace( ".PREFAB", ".prefab" )}}"]}""" ),
			"job loadouts: a duplicate path (case ignored) refuses the file" );
		foreach ( var bad in new[] { "\"weapons/a.vmdl\"", "\"/weapons/a.prefab\"", "\"weapons/../a.prefab\"", "\"C:/a.prefab\"", "\"weapons\\\\a.prefab\"", "\"a b.prefab\"", "\".prefab\"", "null", "3" } )
			check( Rejects( $$"""{"drn.guard":["{{pistol}}",{{bad}}]}""" ), $"job loadouts: one bad path ({bad}) refuses the whole file" );
		foreach ( var id in new[] { "police", "Drn.police", "drn.", ".police", "drn.po-lice", "1drn.police", "drn.police.extra", "drn." + new string( 'a', 33 ) } )
			check( Rejects( $$"""{"{{id}}":[]}""" ), $"job loadouts: job id {id} is refused (pack.name only)" );
		check( !Rejects( $$"""{"{{new string( 'a', 32 )}}.{{new string( 'b', 32 )}}":[]}""" ), "job loadouts: 32-character id parts are allowed" );
		check( Rejects( """[]""" ) && Rejects( """{"drn.guard":"weapons/a.prefab"}""" ) && Rejects( """{"drn.guard":[],"drn.guard":[]}""" ),
			"job loadouts: a non-object file, a non-array job and a repeated job id are refused" );
		var jobs256 = "{" + string.Join( ",", Enumerable.Range( 0, 256 ).Select( i => $"\"drn.j{i}\":[]" ) ) + "}";
		var jobs257 = "{" + string.Join( ",", Enumerable.Range( 0, 257 ).Select( i => $"\"drn.j{i}\":[]" ) ) + "}";
		check( JobLoadoutConfig.Parse( jobs256 ).Count == 256 && Rejects( jobs257 ), "job loadouts: at most 256 jobs" );

		// TryReload and For against the data folder: missing means empty, a bad file keeps the last good list.
		var data = FileSystem.Data;
		data.Files.Remove( JobLoadoutConfig.Path );
		check( JobLoadoutConfig.TryReload( out var missing ) && missing == null && JobLoadoutConfig.For( "drn.police" ) == null,
			"job loadouts: a missing file means no job loadouts" );
		data.Files[JobLoadoutConfig.Path] = $$"""{"drn.police":["{{pistol}}"]}""";
		check( JobLoadoutConfig.TryReload( out _ ) && JobLoadoutConfig.For( "drn.police" ).SequenceEqual( new[] { pistol } )
			&& JobLoadoutConfig.For( "drn.citizen" ) == null && JobLoadoutConfig.For( null ) == null,
			"job loadouts: For returns the listed weapons, null for an unlisted job or null (0f9fc6d: a built-in default may apply)" );
		data.Files[JobLoadoutConfig.Path] = """{"drn.police":[]}""";
		check( JobLoadoutConfig.TryReload( out _ ) && JobLoadoutConfig.For( "drn.police" ) is { Count: 0 } && JobLoadoutConfig.For( "drn.guard" ) == null,
			"job loadouts: an explicit [] is an empty list (no weapons), unlike an unlisted job (null)" );
		data.Files[JobLoadoutConfig.Path] = $$"""{"drn.police":["{{pistol}}"]}""";
		JobLoadoutConfig.TryReload( out _ );
		data.Files[JobLoadoutConfig.Path] = """{"drn.police":["weapons/a.vmdl"]}""";
		check( !JobLoadoutConfig.TryReload( out var invalid ) && invalid.Contains( JobLoadoutConfig.Path, StringComparison.Ordinal )
			&& JobLoadoutConfig.For( "drn.police" ).SequenceEqual( new[] { pistol } ),
			"job loadouts: an invalid file is reported and the last good loadouts stay" );
		data.Files.Remove( JobLoadoutConfig.Path );
		JobLoadoutConfig.TryReload( out _ );

		// Server's pass-through: the config hook is the only source, citizens get nothing, the list is re-validated and capped.
		var root = Directory.GetCurrentDirectory();
		for ( var dir = new DirectoryInfo( root ); dir != null; dir = dir.Parent )
			if ( Directory.Exists( Path.Combine( dir.FullName, "Code", "Roleplay" ) ) ) { root = dir.FullName; break; }
		var host = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Core/Server/GameManager.JobLoadout.Server.cs" ) );
		var config = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Configuration/JobLoadoutConfig.Server.cs" ) );
		check( host.Contains( "static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons );", StringComparison.Ordinal )
			&& config.Contains( "static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons ) => weapons = JobLoadoutConfig.For( jobId );", StringComparison.Ordinal )
			&& host.Contains( "internal const int JobLoadoutMax = 8;", StringComparison.Ordinal )
			&& host.Contains( "jobId == \"drn.citizen\" ) return Array.Empty<string>();", StringComparison.Ordinal )
			&& host.Contains( "catch ( Exception ) { weapons = null; }", StringComparison.Ordinal )
			&& host.Contains( "if ( weapons is null ) weapons = CityJobs.Find( jobId )?.DefaultLoadout;", StringComparison.Ordinal ) // bc414fad: an explicit [] keeps no weapons
			&& host.Contains( ".Take( JobLoadoutMax )", StringComparison.Ordinal ),
			"job loadouts: GameManager.JobLoadout reads the config hook, gives citizens nothing, falls back to the city job default when unlisted or the hook throws, and caps at JobLoadoutMax" );
		check( config.Contains( "if ( caller?.IsHost != true ) return;", StringComparison.Ordinal )
			&& config.Contains( "ConVarFlags.Server | ConVarFlags.Admin", StringComparison.Ordinal ),
			"job loadouts: rp_job_loadouts_reload is a host-only admin command" );
	}
}

/// <summary>Stand-in for Server's half of the hook (Core/Server/GameManager.JobLoadout.Server.cs), checked by source above.</summary>
public sealed partial class GameManager
{
	static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons );
	internal const int JobLoadoutMax = 8;
}
