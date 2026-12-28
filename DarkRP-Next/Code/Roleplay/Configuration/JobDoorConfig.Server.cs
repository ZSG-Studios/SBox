using DarkRPNext;
using System.Text.Json;

namespace DarkRPNext
{
	/// <summary>
	/// Job-gated doors (P-07) from <c>darkrp/job-doors.json</c>: door key or property group id → up to 16 job ids whose members may
	/// use those doors (Server's <c>DrnJobDoors</c> applies them; a door key's list wins over its group's). Loaded on first use and
	/// with <c>rp_job_doors_reload</c>. An invalid file keeps the last good list (empty at first), so a broken file never locks
	/// anyone out. Host only.
	/// </summary>
	internal static class JobDoorConfig
	{
		internal const string Path = "darkrp/job-doors.json";
		internal const int MaxKeys = 512;
		internal const int MaxJobsPerKey = 16;

		private static IReadOnlyDictionary<string, IReadOnlyList<string>> active = new Dictionary<string, IReadOnlyList<string>>();
		private static bool loaded;

		/// <summary>The jobs listed for <paramref name="key"/>, or null when the file doesn't list it.</summary>
		internal static IReadOnlyList<string> For( string key )
		{
			if ( !loaded ) TryReload( out _ );
			return key is not null && active.TryGetValue( key, out var jobs ) ? jobs : null;
		}

		internal static int Count => active.Count;

		/// <summary>Read and validate the whole file, then swap. A missing file means no restricted doors.</summary>
		internal static bool TryReload( out string error )
		{
			error = null;
			loaded = true;
			try
			{
				if ( !FileSystem.Data.FileExists( Path ) )
				{
					active = new Dictionary<string, IReadOnlyList<string>>();
					return true;
				}
				active = Parse( FileSystem.Data.ReadAllText( Path ) );
				return true;
			}
			catch ( JsonException )
			{
				error = $"Invalid {Path}. Use an object of up to {MaxKeys} door keys or property group ids, each with an array of up to {MaxJobsPerKey} unique job IDs (pack.name) such as \"drn.police\". The last good list stays.";
			}
			catch ( Exception )
			{
				error = $"{Path} can't be read. The last good list stays.";
			}
			Log.Warning( error );
			return false;
		}

		internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse( string json )
		{
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException();
			var result = new Dictionary<string, IReadOnlyList<string>>( StringComparer.Ordinal );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				if ( result.Count >= MaxKeys || !ValidKey( entry.Name ) || result.ContainsKey( entry.Name ) ) throw new JsonException();
				if ( entry.Value.ValueKind != JsonValueKind.Array || entry.Value.GetArrayLength() > MaxJobsPerKey ) throw new JsonException();
				var jobs = new List<string>();
				foreach ( var job in entry.Value.EnumerateArray() )
				{
					var id = job.ValueKind == JsonValueKind.String ? job.GetString() : null;
					if ( id is null || !JobLoadoutConfig.ValidJobId( id ) || jobs.Contains( id ) ) throw new JsonException();
					jobs.Add( id );
				}
				result.Add( entry.Name, jobs.AsReadOnly() );
			}
			return result;
		}

		/// <summary>A door key or group id: 1–64 characters, starting with a lowercase letter, then lowercase letters, digits, '.', '-' or '_'.</summary>
		internal static bool ValidKey( string key )
		{
			if ( string.IsNullOrEmpty( key ) || key.Length > 64 || key[0] is < 'a' or > 'z' ) return false;
			foreach ( var c in key )
				if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-' or '_') ) return false;
			return true;
		}
	}
}

public sealed partial class GameManager
{
	static partial void ReadJobDoorAccess( string key, ref IReadOnlyList<string> jobs ) => jobs = JobDoorConfig.For( key );

	[ConCmd( "rp_job_doors_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/job-doors.json (doors only listed jobs may use)." )]
	public static void ReloadJobDoorsCommand( Connection caller )
	{
		if ( caller?.IsHost != true ) return;
		if ( JobDoorConfig.TryReload( out _ ) ) Log.Info( $"Job doors reloaded: {JobDoorConfig.Count} restricted door keys or groups. They apply on the next use." );
	}
}
