// Stand-ins for the engine types MedicalPolicy.Server.cs touches: Vector3 (sites) and FileSystem.Data (MedicalConfig).
namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z );

	public static class FileSystem
	{
		public static MemoryData Data { get; } = new();
	}

	public sealed class MemoryData
	{
		public readonly Dictionary<string, string> Files = new();
		public bool FailRead;
		public bool FileExists( string path ) => Files.ContainsKey( path );
		public string ReadAllText( string path ) => FailRead ? throw new IOException( "read failed" ) : Files[path];
	}
}
