/// <summary>Reject cross-root delegation even for incoming links and disabled components.</summary>
public static class SafeguardLinks
{
	static bool Crosses( GameObject root, GameObject from, GameObject to ) =>
		(from.IsValid() && from.Root == root) != (to.IsValid() && to.Root == root);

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
	// Rigid welds only.
	readonly Dictionary<GameObject, List<GameObject>> fixedTo = new();
	readonly HashSet<GameObject> fixedAnchored = new();
	readonly Dictionary<GameObject, List<GameObject>> groups = new();
	readonly Dictionary<GameObject, bool> held = new();
	readonly Dictionary<GameObject, bool> pinned = new();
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
		fixedTo.Clear();
		fixedAnchored.Clear();
		groups.Clear();
		held.Clear();
		pinned.Clear();
		moving.Clear();
		// The joints there are, not every object of the scene asked for one.
		foreach ( var joint in scene.GetAllComponents<Joint>() )
			{
				if ( !joint.IsValid() || joint is SpringJoint || !joint.Body.IsValid() ) continue;
				var a = joint.GameObject.Root;
				var b = joint.Body.Root;
				if ( a == b ) continue;
				// Rigid or springy: the Weld tool makes a springy one unless told otherwise.
				var weld = joint is FixedJoint;
				var rigid = joint is FixedJoint stiff && stiff.LinearFrequency == 0 && stiff.AngularFrequency == 0;
				// A weld to the map holds what it is on for good.
				if ( !Moves( a ) || !Moves( b ) )
				{
					if ( weld ) anchored.Add( Moves( a ) ? a : b );
					if ( rigid ) fixedAnchored.Add( Moves( a ) ? a : b );
					continue;
				}
				Add( joined, a, b );
				if ( weld ) Add( welded, a, b );
				if ( rigid ) Add( fixedTo, a, b );
			}
	}

	// Asked once a reading for each root.
	readonly Dictionary<GameObject, bool> moving = new();

	bool Moves( GameObject root ) => moving.TryGetValue( root, out var known ) ? known : moving[root] =
		!SafeguardBodies.IsCityRoot( root ) && !SafeguardPhysicsTags.IsPlayer( root ) &&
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

	/// <summary>Held still by rigid welds, direct or through others, to something frozen or to the map.</summary>
	public bool Pinned( GameObject root ) => Fast( pinned, fixedTo, fixedAnchored, root );

	/// <summary>The same through welds of any kind. Springy ones let it move all the same.</summary>
	public bool Welded( GameObject root ) => Fast( held, welded, anchored, root );

	static bool Fast( Dictionary<GameObject, bool> known, Dictionary<GameObject, List<GameObject>> links,
		HashSet<GameObject> onMap, GameObject root )
	{
		if ( known.TryGetValue( root, out var was ) ) return was;
		var parts = Walk( links, root );
		var fast = parts.Any( x => onMap.Contains( x ) ) || parts.Count > 1 && parts.Any( x =>
			x.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ).Any( b => !b.MotionEnabled ) );
		foreach ( var part in parts ) known[part] = fast;
		return fast;
	}
}
