global using Sandbox;
public readonly struct Vector3
{
	public readonly float x, y, z;
	public Vector3( float x, float y, float z ) { this.x = x; this.y = y; this.z = z; }
	public bool IsFinite => float.IsFinite( x ) && float.IsFinite( y ) && float.IsFinite( z );
	public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
}
namespace Sandbox
{
	public static class FileSystem { public static Mem Data { get; } = new(); }
	public static class Log
	{
		public static readonly List<string> Lines = new();
		public static void Info( string m ) => Lines.Add( "info " + m );
		public static void Warning( string m ) => Lines.Add( "warn " + m );
	}
	public class Mem
	{
		public Dictionary<string, string> Files = new();
		public bool FileExists( string p ) => Files.ContainsKey( p );
		public string ReadAllText( string p ) => Files[p];
		public void WriteAllText( string p, string t ) { if ( FailWrites ) throw new IOException( "disk full" ); Files[p] = t; }
		public bool FailWrites;
		public void CreateDirectory( string p ) { }
	}
}
namespace DarkRPNext
{
	internal enum BankPostResult { Unavailable, Refused, Applied, Repeated }
	public sealed class DrnVehicleCondition
	{
		public sealed record Settings( bool Enabled, float SafeImpactSpeed, float FatalImpactSpeed, float DamageScale, float BrokenAt,
			bool FuelEnabled, float UnitsPerTank, float LimpSpeed );
	}
}
