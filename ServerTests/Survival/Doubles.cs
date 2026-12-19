global using Sandbox;

// Sandbox stand-ins for the Survival suite: only what the compiled Needs files touch.
namespace Sandbox
{
	public static class Log
	{
		public static readonly List<string> Messages = new();
		public static void Warning( string text ) => Messages.Add( "Warning " + text );
		public static void Info( string text ) => Messages.Add( text );
	}

	public static class FileSystem
	{
		public static MemoryData Data { get; } = new();
	}

	public sealed class MemoryData
	{
		public readonly Dictionary<string, string> Files = new();
		public bool FileExists( string path ) => Files.ContainsKey( path );
		public string ReadAllText( string path ) => Files.TryGetValue( path, out var text ) ? text : null;
	}

	public abstract class GameResource { }
	public enum AssetTypeFlags { NoEmbedding }
	public sealed class AssetTypeAttribute : Attribute
	{
		public string Name { get; set; }
		public string Extension { get; set; }
		public AssetTypeFlags Flags { get; set; }
	}

	public static class ResourceLibrary
	{
		public static IEnumerable<T> GetAll<T>() => Array.Empty<T>();
	}

	/// <summary>A clock the checks move by hand.</summary>
	public static class RealTime
	{
		public static double NowDouble { get; set; } = 1000;
		public static double Now => NowDouble;
	}
}
