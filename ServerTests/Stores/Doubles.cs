// Stand-ins for the engine calls StoreStock makes: FileSystem.Data (a folder tree in memory, with a switch that makes
// the next write throw) and Log.
public static class FileSystem { public static readonly MemoryData Data = new(); }

public sealed class MemoryData : DrnStandins.TextFiles
{
	public bool FailNextWrite, WriteThenFail;
	// Only folders that were made: a file put straight into Files does not make one.
	public override bool DirectoryExists( string path ) => Folders.Contains( path );
	public override void WriteAllText( string path, string text )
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
