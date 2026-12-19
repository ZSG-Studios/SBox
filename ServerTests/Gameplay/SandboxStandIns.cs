// Engine types that compiled server code names, for this engine-free suite.
// RpSettings.Bank.Server.cs keeps ATM positions as Sandbox.Vector3; BankRules.InRange measures with it.
global using Vector3 = Sandbox.Vector3;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public float LengthSquared => x * x + y * y + z * z;
	}
}

// Settings 85d4dfd4 (H2-12): RpSettings.Addons reads AddonSettingsCatalog, which the suite compiles as it is.
namespace Sandbox
{
	public abstract class GameResource { }
	public enum AssetTypeFlags { NoEmbedding }
	public sealed class AssetTypeAttribute : System.Attribute
	{
		public string Name { get; set; }
		public string Extension { get; set; }
		public AssetTypeFlags Flags { get; set; }
	}
	public static class ResourceLibrary
	{
		public static System.Collections.Generic.IEnumerable<GameResource> Mounted { get; set; } = System.Array.Empty<GameResource>();
		public static System.Collections.Generic.IEnumerable<T> GetAll<T>() where T : GameResource => System.Linq.Enumerable.OfType<T>( Mounted );
	}
	public struct RealTimeUntil
	{
		private double end;
		public static implicit operator RealTimeUntil( float seconds ) => new() { end = Now + seconds };
		public static implicit operator bool( RealTimeUntil until ) => Now >= until.end;
		private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
	}
}
