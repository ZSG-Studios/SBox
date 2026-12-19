using System.Text.Json;

// Engine stand-ins for the compiled staff files: the data folder, Log, Connection and RealTimeSince.
namespace DarkRPNext
{
	public static class FileSystem
	{
		public static MemoryData Data { get; } = new();
	}

	public sealed class MemoryData
	{
		public readonly Dictionary<string, string> Files = new();
		public bool FailWrite;
		public int Writes;
		public bool FileExists( string path ) => Files.ContainsKey( path );
		public string ReadAllText( string path ) => Files[path];
		public void CreateDirectory( string path ) { }
		public void WriteAllText( string path, string text )
		{
			if ( FailWrite ) throw new IOException( "write failed" );
			Writes++;
			Files[path] = text;
		}
	}

	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Info( string text ) => Lines.Add( text );
		public static void Warning( string text ) => Lines.Add( "Warning " + text );
	}

	public readonly record struct SteamId( long Value );

	public sealed class Connection( long account, string name )
	{
		public SteamId SteamId { get; } = new( account );
		public string DisplayName { get; } = name;
	}

	/// <summary>Seconds since it was set, on a clock the checks move.</summary>
	public struct RealTimeSince
	{
		public static double Clock;
		private double start;
		public static implicit operator RealTimeSince( float seconds ) => new() { start = Clock - seconds };
		public static implicit operator float( RealTimeSince since ) => (float)(Clock - since.start);
	}
}
