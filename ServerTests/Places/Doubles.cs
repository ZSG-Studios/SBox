// Engine stand-in for DrnNpcPosts.cs (compiled as it is): a world position.
public readonly record struct Vector3( float x, float y, float z )
{
	public static Vector3 Up => new( 0, 0, 1 );
	public float Length => MathF.Sqrt( x * x + y * y + z * z );
	public float DistanceSquared( Vector3 o ) => (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z);
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
}
