/// <summary>Reject cross-root delegation even for incoming links and disabled components.</summary>
public static class SafeguardLinks
{
	static bool Crosses( GameObject root, GameObject from, GameObject to ) =>
		(from.IsValid() && from.Root == root) != (to.IsValid() && to.Root == root);

	/// <summary>Every joint, rope and manual link between two roots, as matching lists. Walks the whole scene.</summary>
	public static void Collect( Scene scene, List<GameObject> from, List<GameObject> to )
	{
		foreach ( var go in scene.GetAllObjects( false ) )
		{
			foreach ( var part in go.Components.GetAll( FindMode.EverythingInSelf ) )
			{
				if ( part is ManualLink link ) Add( from, to, go, link.Body );
				if ( part is VerletRope rope ) Add( from, to, go, rope.Attachment );
				if ( part is Joint joint )
				{
					Add( from, to, go, joint.Body );
					Add( from, to, go, joint.AnchorBody );
				}
			}
		}
	}

	/// <summary>A root and every loose object joined to it, directly or through others. The map is not followed.</summary>
	public static List<GameObject> Assembly( List<GameObject> from, List<GameObject> to, GameObject root )
	{
		var found = new List<GameObject> { root };
		for ( var i = 0; i < found.Count; i++ )
		{
			for ( var k = 0; k < from.Count; k++ )
			{
				var next = from[k] == found[i] ? to[k] : to[k] == found[i] ? from[k] : null;
				if ( next.IsValid() && !found.Contains( next ) && !SafeguardBodies.IsCityRoot( next ) &&
					!SafeguardPhysicsTags.IsPlayer( next ) &&
					next.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is not null ) found.Add( next );
			}
		}
		return found;
	}

	static void Add( List<GameObject> from, List<GameObject> to, GameObject a, GameObject b )
	{
		if ( !a.IsValid() || !b.IsValid() || a.Root == b.Root ) return;
		from.Add( a.Root );
		to.Add( b.Root );
	}

	public static bool Isolated( Scene scene, GameObject root )
	{
		foreach ( var go in scene.GetAllObjects( false ) )
		{
			foreach ( var part in go.Components.GetAll( FindMode.EverythingInSelf ) )
			{
				if ( part is ManualLink link && Crosses( root, go, link.Body ) ) return false;
				if ( part is VerletRope rope && Crosses( root, go, rope.Attachment ) ) return false;
				if ( part is Joint joint && (Crosses( root, go, joint.Body ) ||
					(joint.AnchorBody.IsValid() && Crosses( root, go, joint.AnchorBody )) ) ) return false;
			}
		}
		return true;
	}
}

/// <summary>
/// What physically moves together, for the motion guards: welds, wheels, hinges, sliders and ball joints.
/// Ropes, elastics, wires and links merge nothing here; permission keeps every link (SafeguardGroups).
/// Read at most twice a second while something asks, and anew before anything is frozen.
/// </summary>
public sealed class SafeguardBodyGroups
{
	readonly Dictionary<GameObject, List<GameObject>> joined = new();
	readonly Dictionary<GameObject, List<GameObject>> welded = new();
	readonly HashSet<GameObject> anchored = new();
	readonly Dictionary<GameObject, List<GameObject>> groups = new();
	readonly Dictionary<GameObject, bool> held = new();
	double until;

	/// <summary>How often the joints have been read.</summary>
	public int Reads { get; private set; }

	public void Read( Scene scene )
	{
		until = 0;
		Refresh( scene );
	}

	public void Refresh( Scene scene )
	{
		if ( RealTime.Now < until ) return;
		until = RealTime.Now + 0.5;
		Reads++;
		joined.Clear();
		welded.Clear();
		anchored.Clear();
		groups.Clear();
		held.Clear();
		foreach ( var go in scene.GetAllObjects( false ) )
			foreach ( var joint in go.Components.GetAll<Joint>( FindMode.EnabledInSelf ) )
			{
				if ( joint is SpringJoint || !joint.Body.IsValid() ) continue;
				var a = go.Root;
				var b = joint.Body.Root;
				if ( a == b ) continue;
				var rigid = joint is FixedJoint weld && weld.LinearFrequency == 0 && weld.AngularFrequency == 0;
				// A weld to the map holds what it is on for good.
				if ( !Moves( a ) || !Moves( b ) )
				{
					if ( rigid ) anchored.Add( Moves( a ) ? a : b );
					continue;
				}
				Add( joined, a, b );
				if ( rigid ) Add( welded, a, b );
			}
	}

	static bool Moves( GameObject root ) => !SafeguardBodies.IsCityRoot( root ) && !SafeguardPhysicsTags.IsPlayer( root ) &&
		root.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is not null;

	static void Add( Dictionary<GameObject, List<GameObject>> into, GameObject a, GameObject b )
	{
		if ( !into.TryGetValue( a, out var list ) ) into[a] = list = new();
		list.Add( b );
		if ( !into.TryGetValue( b, out var other ) ) into[b] = other = new();
		other.Add( a );
	}

	static List<GameObject> Walk( Dictionary<GameObject, List<GameObject>> links, GameObject root )
	{
		var found = new List<GameObject> { root };
		var seen = new HashSet<GameObject> { root };
		for ( var i = 0; i < found.Count; i++ )
			if ( links.TryGetValue( found[i], out var next ) )
				foreach ( var other in next )
					if ( other.IsValid() && seen.Add( other ) ) found.Add( other );
		return found;
	}

	/// <summary>A root and what moves with it. Do not change the list.</summary>
	public List<GameObject> Of( GameObject root )
	{
		if ( groups.TryGetValue( root, out var found ) && found.All( x => x.IsValid() ) ) return found;
		found = Walk( joined, root );
		foreach ( var part in found ) groups[part] = found;
		return found;
	}

	/// <summary>Held still by rigid welds to something frozen or to the map, so it can't move.</summary>
	public bool Pinned( GameObject root )
	{
		if ( held.TryGetValue( root, out var known ) ) return known;
		var parts = Walk( welded, root );
		var pinned = parts.Any( anchored.Contains ) || parts.Count > 1 && parts.Any( x =>
			x.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ).Any( b => !b.MotionEnabled ) );
		foreach ( var part in parts ) held[part] = pinned;
		return pinned;
	}
}
