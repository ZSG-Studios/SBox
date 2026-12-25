// H1-09 pre-upgrade backup, written by Ops & Performance (88fda353, adde39dc), placed by Server. Called once per server process from
// DataFormatStartup (ISceneStartup.OnHostPreInitialize) on a dedicated host, before anything reads or writes data.
// Uses only FileSystem.Data (FindFile, FindDirectory, OpenRead, OpenWrite, CreateDirectory, FileExists), SHA256.HashData
// and System.Text.Json, which production code already uses.
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// The save-format stamp (<c>drn_format.json</c>) and the one backup taken before a server migrates older data.
/// The backup is a folder <c>drn_backups/pre-upgrade-f&lt;from&gt;-f&lt;to&gt;-&lt;utc&gt;/</c> holding <c>files/</c> (every file
/// of the data folder except <c>drn_backups/</c> and <c>drn_logs/</c>) and <c>manifest.json</c> in the Ops manifest format
/// (<c>drn-ops-manifest/1</c>), so <c>Tools/Ops/Restore-DrnData.ps1</c> verifies and restores it unchanged.
/// </summary>
internal static class DataFormatGuard
{
	/// <summary>Bump when new code writes data the previous release cannot read, or migrates a file on load.</summary>
	// 1: first stamp (H1-09). 2: profile journal version 9 rows (processing, P-11).
	// 3: room rentals (drn_tenancy) and Rent business entries.
	// Keep this a plain integer literal on one line: Tools/Ops rollback and rehearsal scripts read it with a regex.
	internal const int CurrentFormat = 3;
	internal const string StampPath = "drn_format.json";
	internal const string BackupRoot = "drn_backups";
	/// <summary>The activity log (DrnAdminLog). It holds private messages and ages out on its own, so no backup keeps it.</summary>
	internal const string LogRoot = "drn_logs";
	internal const string WriterClaimPath = DrnWriterLock.Path;

	internal enum Decision { Fresh, Current, Upgrade, Newer }

	internal sealed record Stamp( int Format, string WrittenUtc );

	internal sealed record ManifestRow( string Path, long Size, string Sha256 );

	internal sealed record Manifest( string Format, string Kind, string Label, string CreatedUtc, string Machine, string Source,
		int FileCount, long Bytes, List<ManifestRow> Files );

	internal sealed record Result( bool Ok, string Folder, int Files, long Bytes, double Milliseconds, string Error );

	private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

	/// <summary>The stamped format, 0 for data written before stamps, or -1 for a folder with no DarkRP Next data.</summary>
	internal static int ReadFormat()
	{
		var data = FileSystem.Data;
		if ( data.FileExists( StampPath ) )
		{
			var stamp = JsonSerializer.Deserialize<Stamp>( data.ReadAllText( StampPath ) );
			if ( stamp is null || stamp.Format < 1 ) throw new InvalidOperationException( $"{StampPath} is not a valid format stamp" );
			return stamp.Format;
		}
		return Collect( "" ).Count == 0 ? -1 : 0;
	}

	internal static Decision Decide( int format ) => format switch
	{
		-1 => Decision.Fresh,
		_ when format == CurrentFormat => Decision.Current,
		_ when format < CurrentFormat => Decision.Upgrade,
		_ => Decision.Newer,
	};

	internal static void WriteStamp()
	{
		var json = JsonSerializer.SerializeToUtf8Bytes( new Stamp( CurrentFormat, DateTime.UtcNow.ToString( "yyyy-MM-ddTHH:mm:ssZ" ) ), Indented );
		using var stream = FileSystem.Data.OpenWrite( StampPath, FileMode.Create );
		stream.Write( json, 0, json.Length );
	}

	/// <summary>
	/// Copies the data folder into a new backup folder and checks it. Call before anything else reads or writes data, so
	/// the copy is one instant (the journal also recovers from any instant: Docs/Team/evidence/ops/crash-cuts-*.md).
	/// Never deletes; on failure the partial folder is left and named in the error.
	/// </summary>
	internal static Result BackupBeforeUpgrade( int from, int to )
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var data = FileSystem.Data;
		var stampUtc = DateTime.UtcNow;
		var folder = $"{BackupRoot}/pre-upgrade-f{from}-f{to}-{stampUtc:yyyyMMdd-HHmmss}";
		try
		{
			if ( data.DirectoryExists( folder ) ) return new( false, folder, 0, 0, 0, "backup folder already exists" );
			var paths = Collect( "" );
			paths.Sort( StringComparer.Ordinal );
			var rows = new List<ManifestRow>( paths.Count );
			long bytes = 0;
			foreach ( var path in paths )
			{
				var contents = ReadBytes( path );
				var target = $"{folder}/files/{path}";
				var slash = target.LastIndexOf( '/' );
				data.CreateDirectory( target[..slash] );
				using ( var stream = data.OpenWrite( target, FileMode.CreateNew ) ) stream.Write( contents, 0, contents.Length );
				rows.Add( new( path, contents.LongLength, Hex( SHA256.HashData( contents ) ) ) );
				bytes += contents.LongLength;
			}

			// Check: every copy matches, and the source did not change while it was copied (nothing should be writing yet).
			var after = Collect( "" );
			if ( after.Count != paths.Count ) return new( false, folder, rows.Count, bytes, clock.Elapsed.TotalMilliseconds, "files appeared or vanished during the backup" );
			foreach ( var row in rows )
			{
				if ( Hex( SHA256.HashData( ReadBytes( $"{folder}/files/{row.Path}" ) ) ) != row.Sha256 )
					return new( false, folder, rows.Count, bytes, clock.Elapsed.TotalMilliseconds, $"copy differs: {row.Path}" );
				if ( Hex( SHA256.HashData( ReadBytes( row.Path ) ) ) != row.Sha256 )
					return new( false, folder, rows.Count, bytes, clock.Elapsed.TotalMilliseconds, $"changed during the backup: {row.Path}" );
			}

			var manifest = new Manifest( "drn-ops-manifest/1", "Data", $"pre-upgrade-f{from}-f{to}", stampUtc.ToString( "yyyy-MM-ddTHH:mm:ssZ" ),
				"redacted", "FileSystem.Data", rows.Count, bytes, rows );
			var json = JsonSerializer.SerializeToUtf8Bytes( manifest, Indented );
			using ( var stream = data.OpenWrite( $"{folder}/manifest.json", FileMode.CreateNew ) ) stream.Write( json, 0, json.Length );
			return new( true, folder, rows.Count, bytes, clock.Elapsed.TotalMilliseconds, null );
		}
		catch ( Exception e )
		{
			return new( false, folder, 0, 0, clock.Elapsed.TotalMilliseconds, $"{e.GetType().Name}: {e.Message}" );
		}
	}

	/// <summary>
	/// The whole startup step: decide, back up if needed, stamp. False means the host must not start the economy (the log
	/// line says why). Server owns where this is called from.
	/// </summary>
	internal static bool EnsureCurrent( Action<string> info, Action<string> error )
	{
		int format;
		try { format = ReadFormat(); }
		catch ( Exception e ) { error( $"Save format check failed: {e.Message}. Not starting; fix or restore {StampPath}." ); return false; }
		switch ( Decide( format ) )
		{
			case Decision.Current:
				return true;
			case Decision.Fresh:
				WriteStamp();
				info( $"New data folder: save format {CurrentFormat}." );
				return true;
			case Decision.Newer:
				error( $"Saved data is format {format}, newer than this build (format {CurrentFormat}). Not starting: run the matching build, or roll the data back with the code (Tools/Ops/Invoke-DrnRollback.ps1)." );
				return false;
		}
		var result = BackupBeforeUpgrade( format, CurrentFormat );
		if ( !result.Ok )
		{
			error( $"Backup before upgrading saved data from format {format} to {CurrentFormat} failed ({result.Error}; partial copy at {result.Folder}). Not starting, so nothing is migrated without a way back." );
			return false;
		}
		WriteStamp();
		info( $"Saved data upgraded from format {format} to {CurrentFormat}. Backup of the previous data: {result.Folder} ({result.Files} files, {result.Bytes} bytes, {result.Milliseconds:F0} ms). Restore with Tools/Ops/Restore-DrnData.ps1; it is never deleted automatically." );
		return true;
	}

	// Every file under the data folder except drn_backups/ and drn_logs/, as forward-slash paths relative to the data root.
	private static List<string> Collect( string directory )
	{
		var data = FileSystem.Data;
		var found = new List<string>();
		var prefix = directory.Length == 0 ? "" : directory + "/";
		// The stamp is included: restoring a backup must bring back the format it was taken at.
		// Root listing: "" here; check the engine's convention for the data root when moving this into Core.
		// The writer claim (H1-08, DrnWriterLock.Path) is rewritten every 5 s and is not data: skipped, like Ops backups do.
		foreach ( var name in data.FindFile( directory, "*", false ) )
		{
			var path = prefix + name.TrimStart( '/' );
			if ( directory.Length == 0 && path == WriterClaimPath ) continue;
			found.Add( path );
		}
		foreach ( var name in data.FindDirectory( directory, "*", false ) )
		{
			var path = prefix + name.TrimStart( '/' );
			if ( directory.Length == 0 && path is BackupRoot or LogRoot ) continue;
			found.AddRange( Collect( path ) );
		}
		return found;
	}

	private static byte[] ReadBytes( string path )
	{
		using var stream = FileSystem.Data.OpenRead( path );
		using var buffer = new MemoryStream();
		stream.CopyTo( buffer );
		return buffer.ToArray();
	}

	private static string Hex( byte[] hash )
	{
		var text = new StringBuilder( hash.Length * 2 );
		foreach ( var b in hash ) text.Append( b.ToString( "X2" ) );
		return text.ToString();
	}
}
