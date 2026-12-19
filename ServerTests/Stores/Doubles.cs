// Stand-ins for the engine calls StoreStock makes: FileSystem.Data (a folder tree in memory, with a switch that makes
// the next write throw) and Log.
public static class FileSystem { public static readonly MemoryData Data = new(); }

public sealed class MemoryData
{
	public readonly Dictionary<string, string> Files = new( StringComparer.Ordinal );
	public readonly HashSet<string> Folders = new( StringComparer.Ordinal );
	public bool FailNextWrite, WriteThenFail;
	public bool DirectoryExists( string path ) => Folders.Contains( path );
	public void CreateDirectory( string path ) => Folders.Add( path );
	public bool FileExists( string path ) => Files.ContainsKey( path );
	public string ReadAllText( string path ) => Files.TryGetValue( path, out var text ) ? text : null;
	public IEnumerable<string> FindFile( string folder, string pattern ) =>
		Files.Keys.Where( k => k.StartsWith( folder + "/", StringComparison.Ordinal ) && !k[(folder.Length + 1)..].Contains( '/' )
			&& k.EndsWith( ".json", StringComparison.Ordinal ) ).Select( k => k[(folder.Length + 1)..] ).ToArray();
	public void WriteAllText( string path, string text )
	{
		if ( FailNextWrite ) { FailNextWrite = false; throw new IOException( "disk full" ); }
		Files[path] = text;
		if ( WriteThenFail ) { WriteThenFail = false; throw new IOException( "lost acknowledgement" ); }
	}
	public void Clear() { Files.Clear(); Folders.Clear(); FailNextWrite = WriteThenFail = false; }
}

public static class Log
{
	public static readonly List<string> Lines = new();
	public static void Warning( string text ) => Lines.Add( text );
	public static void Info( string text ) => Lines.Add( text );
	public static void Error( object error ) => Lines.Add( error?.ToString() );
}
