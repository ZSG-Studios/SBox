// Engine stand-ins for the compiled log files: the data folder and Log.
namespace Sandbox
{
	internal static class Marker { }
}

namespace DarkRPNext
{
	public static class FileSystem
	{
		public static MemoryData Data { get; } = new();
	}

	public sealed class MemoryData : DrnStandins.TextFiles
	{
		public override string ReadAllText( string path ) => Files[path];
	}

	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Warning( string text ) => Lines.Add( text );
	}

	/// <summary>The log folder in memory.</summary>
	internal sealed class MemoryLogFiles : IDrnLogFiles
	{
		public readonly Dictionary<string, string> Files = new();
		public int FailAppends;
		public IEnumerable<string> List() => Files.Keys.ToArray();
		public long Size( string name ) => System.Text.Encoding.UTF8.GetByteCount( Files[name] );
		public string Read( string name ) => Files[name];
		public void Append( string name, string text )
		{
			if ( FailAppends > 0 ) { FailAppends--; throw new IOException( "disk full" ); }
			Files[name] = Files.GetValueOrDefault( name, "" ) + text;
		}
		public void Delete( string name ) => Files.Remove( name );
	}
}
