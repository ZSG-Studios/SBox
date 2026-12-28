using DarkRPNext;
using System.Text.Json;

namespace DarkRPNext
{
	/// <summary>
	/// Job loadouts from <c>darkrp/job-loadouts.json</c>: job id → up to 8 weapon prefab paths the job gives while held
	/// (PauseReports ruling "Job loadouts"; Server applies them). Any job id, built-in or addon. Loaded on first use and
	/// with <c>rp_job_loadouts_reload</c>; an invalid file keeps the last good list (empty at first). Host only.
	/// </summary>
	internal static class JobLoadoutConfig
	{
		internal const string Path = "darkrp/job-loadouts.json";
		internal const int MaxJobs = 256;

		private static IReadOnlyDictionary<string, IReadOnlyList<string>> active = new Dictionary<string, IReadOnlyList<string>>();
		private static bool loaded;

		/// <summary>
		/// The weapon prefab paths <paramref name="jobId"/> gives: null when the file doesn't list the job (so a built-in default may
		/// apply), an empty list when the owner listed it as [] (no weapons). Cheap after the first call.
		/// </summary>
		internal static IReadOnlyList<string> For( string jobId )
		{
			if ( !loaded ) TryReload( out _ );
			return jobId is not null && active.TryGetValue( jobId, out var weapons ) ? weapons : null;
		}

		/// <summary>Read and validate the whole file, then swap. A missing file means no job loadouts.</summary>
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
				error = $"Invalid {Path}. Use an object of job IDs (pack.name), each with an array of up to {GameManager.JobLoadoutMax} unique weapon prefab paths such as \"weapons/colt1911/colt1911.prefab\". The last good loadouts stay.";
			}
			catch ( Exception )
			{
				error = $"{Path} can't be read. The last good loadouts stay.";
			}
			Log.Warning( error );
			return false;
		}

		internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse( string json )
		{
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException();
			var result = new Dictionary<string, IReadOnlyList<string>>( StringComparer.Ordinal );
			foreach ( var job in document.RootElement.EnumerateObject() )
			{
				if ( result.Count >= MaxJobs || !ValidJobId( job.Name ) || result.ContainsKey( job.Name ) ) throw new JsonException();
				if ( job.Value.ValueKind != JsonValueKind.Array || job.Value.GetArrayLength() > GameManager.JobLoadoutMax ) throw new JsonException();
				var weapons = new List<string>();
				foreach ( var entry in job.Value.EnumerateArray() )
				{
					var path = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
					if ( !RpSettings.ValidPrefabPath( path ) || weapons.Contains( path, StringComparer.OrdinalIgnoreCase ) ) throw new JsonException();
					weapons.Add( path );
				}
				result.Add( job.Name, weapons.AsReadOnly() );
			}
			return result;
		}

		// pack.name: each part a lowercase letter, then up to 31 lowercase letters, digits or underscores.
		internal static bool ValidJobId( string id )
		{
			var dot = id.IndexOf( '.' );
			return dot > 0 && Part( id.AsSpan( 0, dot ) ) && Part( id.AsSpan( dot + 1 ) );

			static bool Part( ReadOnlySpan<char> part )
			{
				if ( part.Length is < 1 or > 32 || part[0] is < 'a' or > 'z' ) return false;
				foreach ( var c in part )
					if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') ) return false;
				return true;
			}
		}
	}
}

public sealed partial class GameManager
{
	static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons ) => weapons = JobLoadoutConfig.For( jobId );

	[ConCmd( "rp_job_loadouts_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/job-loadouts.json (weapons each job gives)." )]
	public static void ReloadJobLoadoutsCommand( Connection caller )
	{
		if ( caller?.IsHost != true ) return;
		if ( JobLoadoutConfig.TryReload( out _ ) ) Log.Info( "Job loadouts reloaded. They apply at each player's next spawn or job change." );
	}
}
