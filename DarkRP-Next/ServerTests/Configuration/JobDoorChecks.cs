using DarkRPNext;
using Sandbox;
using System.Text.Json;

/// <summary>
/// Job doors (Settings b6da84f6, P-07): darkrp/job-doors.json through JobDoorConfig.Parse, For and TryReload, and the source of
/// Server's GameManager.JobDoors gate (not compiled here: it needs sessions), which fails open only when the hook throws.
/// </summary>
internal static class JobDoorChecks
{
	static bool Rejects( string json )
	{
		try { JobDoorConfig.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	internal static void Run( Action<bool, string> check )
	{
		var map = JobDoorConfig.Parse( """{"pd.front":["drn.police","drn.chief"],"pd.lobby":[],"city-hall_2":["drn.mayor"]}""" );
		check( map.Count == 3 && map["pd.front"].SequenceEqual( new[] { "drn.police", "drn.chief" } ) && map["pd.lobby"].Count == 0,
			"job doors: door keys or group ids each list job ids; [] is allowed" );
		var sixteen = string.Join( ",", Enumerable.Range( 0, 16 ).Select( i => $"\"drn.j{i}\"" ) );
		check( JobDoorConfig.Parse( $$"""{"pd":[{{sixteen}}]}""" )["pd"].Count == 16 && Rejects( $$"""{"pd":[{{sixteen}},"drn.extra"]}""" ),
			"job doors: 16 jobs per key, a 17th refuses the file" );
		foreach ( var key in new[] { "", "PD", "1pd", "pd door", "pd/door", new string( 'a', 65 ) } )
			check( Rejects( $$"""{"{{key}}":[]}""" ), $"job doors: key '{key}' refused" );
		check( !Rejects( $$"""{"{{new string( 'a', 64 )}}":[]}""" ), "job doors: a 64-character key is allowed" );
		foreach ( var bad in new[] { "\"police\"", "\"drn.police\",\"drn.police\"", "null", "3" } )
			check( Rejects( $$"""{"pd":[{{bad}}]}""" ), $"job doors: job list [{bad}] refuses the file" );
		check( Rejects( "[]" ) && Rejects( """{"pd":"drn.police"}""" ) && Rejects( """{"pd":[],"pd":[]}""" ),
			"job doors: a non-object file, a non-array list and a repeated key are refused" );
		var keys512 = "{" + string.Join( ",", Enumerable.Range( 0, 512 ).Select( i => $"\"d{i}\":[]" ) ) + "}";
		var keys513 = "{" + string.Join( ",", Enumerable.Range( 0, 513 ).Select( i => $"\"d{i}\":[]" ) ) + "}";
		check( JobDoorConfig.Parse( keys512 ).Count == 512 && Rejects( keys513 ), "job doors: at most 512 keys" );

		var data = FileSystem.Data;
		data.Files.Remove( JobDoorConfig.Path );
		check( JobDoorConfig.TryReload( out var missing ) && missing == null && JobDoorConfig.Count == 0 && JobDoorConfig.For( "pd.front" ) == null,
			"job doors: a missing file means no restricted doors" );
		data.Files[JobDoorConfig.Path] = """{"pd.front":["drn.police"],"pd.lobby":[]}""";
		check( JobDoorConfig.TryReload( out _ ) && JobDoorConfig.For( "pd.front" ).SequenceEqual( new[] { "drn.police" } )
			&& JobDoorConfig.For( "pd.lobby" ) is { Count: 0 } && JobDoorConfig.For( "pd.back" ) == null && JobDoorConfig.For( null ) == null,
			"job doors: For returns the list, [] for an open door inside a group, null for an unlisted key" );
		data.Files[JobDoorConfig.Path] = """{"PD":["drn.police"]}""";
		check( !JobDoorConfig.TryReload( out var invalid ) && invalid.Contains( JobDoorConfig.Path, StringComparison.Ordinal )
			&& JobDoorConfig.For( "pd.front" ).SequenceEqual( new[] { "drn.police" } ),
			"job doors: an invalid file is reported and the last good list stays" );
		data.Files.Remove( JobDoorConfig.Path );
		JobDoorConfig.TryReload( out _ );

		var root = Directory.GetCurrentDirectory();
		for ( var dir = new DirectoryInfo( root ); dir != null; dir = dir.Parent )
			if ( Directory.Exists( Path.Combine( dir.FullName, "Code", "Roleplay" ) ) ) { root = dir.FullName; break; }
		var host = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Core/Server/GameManager.JobDoors.Server.cs" ) );
		check( host.Contains( "var jobs = JobDoorJobs( doorKey ) ?? JobDoorJobs( groupId );", StringComparison.Ordinal )
			&& host.Contains( "if ( jobs is null || jobs.Count == 0 ) return true;", StringComparison.Ordinal )
			&& host.Contains( "catch ( Exception ) { return null; }", StringComparison.Ordinal )
			&& host.Contains( "if ( caller is null || !TryReadSessionJob( caller, out var job ) || string.IsNullOrEmpty( job ) ) return false;", StringComparison.Ordinal ),
			"job doors: a listed door key decides alone, else its group; unlisted or empty is open; an unreadable job is refused at a restricted door" );
	}
}

/// <summary>Stand-in for Server's half of the job door hook (Core/Server/GameManager.JobDoors.Server.cs), checked by source above.</summary>
public sealed partial class GameManager
{
	static partial void ReadJobDoorAccess( string key, ref IReadOnlyList<string> jobs );
}
