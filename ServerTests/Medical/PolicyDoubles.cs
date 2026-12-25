// Stand-ins for the engine types MedicalPolicy.Server.cs touches: Vector3 (sites) and FileSystem.Data (MedicalConfig).
namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z );

	public static class FileSystem
	{
		public static MemoryData Data { get; } = new();
	}

	public sealed class MemoryData : DrnStandins.TextFiles
	{
		public bool FailRead;
		public override string ReadAllText( string path ) => FailRead ? throw new IOException( "read failed" ) : Files[path];
	}
}
