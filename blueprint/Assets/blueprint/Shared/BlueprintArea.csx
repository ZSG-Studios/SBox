//
// The area copy's rule, shared so the box the tool draws and the roots it outlines are what the host takes.
// A spawned object is in the box when the box touches what can be seen or walked into of it, not only its
// origin: a wall, a floor or a long beam often has its origin well away from most of itself.
//

/// <summary>
/// Where the area box goes and what it takes.
/// </summary>
public static class BlueprintArea
{
	/// <summary>How far a box standing on a floor (or hanging from a ceiling) reaches past the surface.</summary>
	public const float Sink = 4f;

	/// <summary>
	/// The box's centre for an aim at <paramref name="point"/> on a surface facing <paramref name="normal"/>: on a
	/// floor the box stands on it, under a ceiling it hangs from it, and on a wall it stays centred on the aim.
	/// </summary>
	public static Vector3 Center( Vector3 point, Vector3 normal, float edge )
	{
		var rise = Math.Max( 0f, edge * 0.5f - Sink );
		if ( normal.z > 0.7f ) return point + Vector3.Up * rise;
		if ( normal.z < -0.7f ) return point - Vector3.Up * rise;
		return point;
	}

	/// <summary>A root a player spawned: it has an owner record and is not the map.</summary>
	public static bool IsSpawned( GameObject root ) => root.IsValid() && !root.IsDestroyed
		&& !ToolMode.IsWorldObject( root ) && root.GetComponent<Ownable>( true ).IsValid();

	/// <summary>True when <paramref name="box"/> holds the origin of <paramref name="root"/> or touches any part of it.</summary>
	public static bool Touches( BBox box, GameObject root )
	{
		if ( box.Contains( root.WorldPosition ) ) return true;
		return Bounds( root ) is { } bounds && box.Overlaps( bounds );
	}

	/// <summary>
	/// The world box around the colliders and models of <paramref name="root"/>, without anyone sitting in it.
	/// Null when it has neither.
	/// </summary>
	public static BBox? Bounds( GameObject root )
	{
		var solid = Solid( root );
		var seen = Seen( root );
		if ( solid is not { } a ) return seen;
		return seen is { } b ? a.AddBBox( b ) : a;
	}

	static BBox? Solid( GameObject root )
	{
		BBox? box = null;
		foreach ( var collider in root.GetComponentsInChildren<Collider>( false, true ) )
		{
			if ( OwnableExtensions.FindPlayer( collider.GameObject ).IsValid() ) continue;
			var bounds = collider.GetWorldBounds();
			box = box is { } sum ? sum.AddBBox( bounds ) : bounds;
		}

		return box;
	}

	static BBox? Seen( GameObject root )
	{
		BBox? box = null;
		foreach ( var renderer in root.GetComponentsInChildren<ModelRenderer>( false, true ) )
		{
			if ( OwnableExtensions.FindPlayer( renderer.GameObject ).IsValid() ) continue;
			var bounds = renderer.Bounds;
			box = box is { } sum ? sum.AddBBox( bounds ) : bounds;
		}

		return box;
	}

	/// <summary>
	/// The bounds a copy of <paramref name="roots"/> records, around <paramref name="origin"/>: their colliders, else
	/// their models, else the root's own position. Sandbox's copy counts a root with no collider as sitting at the
	/// world's zero point, which lifts or sinks the whole paste.
	/// </summary>
	public static BBox CopyBounds( List<GameObject> roots, Transform origin )
	{
		var inverse = new Transform( -origin.Position, origin.Rotation.Inverse );
		var boxes = new List<BBox>( roots.Count );
		foreach ( var root in roots )
		{
			var box = Solid( root ) ?? Seen( root ) ?? BBox.FromPositionAndSize( root.WorldPosition, 0.01f );
			boxes.Add( box.Transform( inverse ) );
		}

		return BBox.FromBoxes( boxes );
	}
}

/// <summary>
/// The area box's test for a whole scene, asked again and again: how far each object reaches from its origin is kept,
/// so one that is far from the box is passed over without measuring its colliders and models. An object is measured
/// again when its model, scale, box collider or children change, and in any case every few seconds; one with a
/// hydraulic on it, which grows by itself, after half a second. The host's copy doesn't use this: it measures.
/// </summary>
public sealed class BlueprintReach
{
	/// <summary>About how long a measurement is kept. Spread out, so they don't all run out together.</summary>
	public const float KeptSeconds = 10f;
	// For what moves inside an object between two measurements.
	const float Slack = 32f;

	sealed class Entry
	{
		public float Radius;
		public Vector3 Scale;
		public Model Model;
		public int Children;
		public Vector3 BoxScale;
		public Vector3 BoxCenter;
		public double Until;
	}

	readonly Dictionary<GameObject, Entry> kept = new();
	int spread;

	/// <summary>How many times an object was measured.</summary>
	public int Measured { get; private set; }

	/// <summary>True when <see cref="Touches"/> would have to measure <paramref name="root"/>.</summary>
	public bool Needs( BBox box, GameObject root, double now )
	{
		var at = root.WorldPosition;
		if ( box.Contains( at ) ) return false;
		if ( !kept.TryGetValue( root, out var entry ) || now >= entry.Until ) return true;
		var solid = root.GetComponent<BoxCollider>();
		// The reach is from a box along the world's axes: turned, its corners can lie up to 1.75 times as far.
		return entry.Scale != root.WorldScale || entry.Model != root.GetComponent<ModelRenderer>()?.Model ||
			entry.Children != root.Children.Count || entry.BoxScale != (solid?.Scale ?? default) || entry.BoxCenter != (solid?.Center ?? default) ||
			box.ClosestPoint( at ).Distance( at ) <= entry.Radius * 1.75f + Slack;
	}

	/// <summary><see cref="BlueprintArea.Touches"/> at <paramref name="now"/> seconds.</summary>
	public bool Touches( BBox box, GameObject root, double now )
	{
		var at = root.WorldPosition;
		if ( box.Contains( at ) ) return true;
		if ( !Needs( box, root, now ) ) return false;

		Measured++;
		if ( BlueprintArea.Bounds( root ) is not { } bounds ) return false;
		if ( kept.Count >= 8192 ) kept.Clear();
		var far = new Vector3( Math.Max( Math.Abs( bounds.Mins.x - at.x ), Math.Abs( bounds.Maxs.x - at.x ) ),
			Math.Max( Math.Abs( bounds.Mins.y - at.y ), Math.Abs( bounds.Maxs.y - at.y ) ),
			Math.Max( Math.Abs( bounds.Mins.z - at.z ), Math.Abs( bounds.Maxs.z - at.z ) ) );
		var collider = root.GetComponent<BoxCollider>();
		var grows = root.GetComponentInChildren<LengthConstraintEntity>( true ) is not null;
		kept[root] = new Entry { Radius = far.Length, Scale = root.WorldScale, Model = root.GetComponent<ModelRenderer>()?.Model,
			Children = root.Children.Count, BoxScale = collider?.Scale ?? default, BoxCenter = collider?.Center ?? default,
			Until = now + (grows ? 0.5 : KeptSeconds * (0.5 + spread++ % 16 / 16.0)) };
		return box.Overlaps( bounds );
	}
}
