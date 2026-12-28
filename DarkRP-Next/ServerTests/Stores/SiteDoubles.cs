// Engine stand-ins for StoreSites.Server.cs (compiled as it is): a position with distance, and the counter model the
// store site component names (checked against DrnStoreSite.cs in Program.cs).
public readonly record struct Vector3( float x, float y, float z )
{
	public float Distance( Vector3 other ) => MathF.Sqrt( (x - other.x) * (x - other.x) + (y - other.y) * (y - other.y) + (z - other.z) * (z - other.z) );
}

public static class Networking
{
	public static bool IsHost { get; set; } = true;
}

namespace DarkRPNext
{
	public sealed class DrnStoreSite
	{
		public const string DefaultCounterModel = "models/drn/store/counter.vmdl";
	}
}
