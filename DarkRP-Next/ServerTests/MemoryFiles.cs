// An in-memory FileSystem.Data and a writer lock that never caches, so the real DrnRevisionStore reads "disk" every
// time: what one GameManager saved is exactly what a restarted one finds.
static class Log { public static void Warning( string message ) { } }

namespace DarkRPNext
{
	static class DrnWriterLock
	{
		public static int Tenure => 0;
		public static bool TryHold( out string error ) { error = ""; return true; }
	}
}

static class FileSystem { public static readonly MemoryFiles Data = new(); }

sealed class MemoryFiles
{
	private readonly Dictionary<string, byte[]> files = new();
	public bool FailWrites;
	public bool FileExists( string path ) => files.ContainsKey( path );
	public void CreateDirectory( string path ) { }
	public Stream OpenRead( string path ) => new MemoryStream( files[path], false );
	public Stream OpenWrite( string path, FileMode mode ) => FailWrites ? throw new IOException( "disk" ) : new Saved( files, path );
	private sealed class Saved( Dictionary<string, byte[]> files, string path ) : MemoryStream
	{
		protected override void Dispose( bool disposing )
		{
			if ( disposing ) files[path] = ToArray();
			base.Dispose( disposing );
		}
	}
}
