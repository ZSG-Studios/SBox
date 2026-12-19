namespace DarkRPNext;

internal sealed partial class PropProtection
{
	private readonly record struct FrozenBody( long Owner, GameObject Root, GameObject Object, GameObject Parent );
	private readonly Dictionary<Rigidbody, FrozenBody> frozen = new();

	private bool EligibleRoot( GameObject root, long owner )
	{
		if ( !root.IsValid() || root.IsDestroyed || root.Scene != Scene || root.Root != root
			|| root.FindPlayer().IsValid() ) return false;
		if ( root.Children.Count == 0 ) return EligibleMember( root, owner );
		foreach ( var go in root.GetAllObjects( false ) )
			if ( !EligibleMember( go, owner ) ) return false;
		return true;
	}

	private bool EligibleMember( GameObject go, long owner ) =>
		go.IsValid() && !go.IsDestroyed && go.Scene == Scene && !Protected( go )
		&& !go.GetComponent<MapInstance>( true ).IsValid() && !go.GetComponent<PropertyDoorMarker>( true ).IsValid()
		&& AttributedTo( go, owner );

	// Store all adjacency lists in one buffer. Repeated links are harmless because
	// a vetoed root is removed before its neighbors are visited.
	private sealed class BuildScan
	{
		internal readonly Dictionary<GameObject, long> Roots = new();
		internal readonly HashSet<GameObject> Seen = new();
		internal readonly Queue<GameObject> Denied = new();
		private readonly Dictionary<GameObject, int> heads = new();
		private readonly List<(GameObject Target, int Next)> edges = new();

		internal void AddEdge( GameObject from, GameObject to )
		{
			var next = heads.TryGetValue( from, out var index ) ? index : -1;
			heads[from] = edges.Count;
			edges.Add( (to, next) );
		}

		internal void Propagate()
		{
			while ( Denied.TryDequeue( out var root ) )
				if ( Roots.Remove( root ) && heads.TryGetValue( root, out var i ) )
					for ( ; i >= 0; i = edges[i].Next ) Denied.Enqueue( edges[i].Target );
		}

		internal void Clear()
		{
			Roots.Clear();
			Seen.Clear();
			Denied.Clear();
			heads.Clear();
			edges.Clear();
		}
	}

	// Build undirected edges, including incoming references from outside the ledger.
	// A veto at either end propagates through the entire connected build.
	private Dictionary<GameObject, long> EligibleBuilds( Func<long, bool> include, BuildScan scan = null )
	{
		scan ??= new();
		var roots = scan.Roots;
		foreach ( var (go, owner) in spawned )
			if ( include( owner ) && EligibleRoot( go, owner ) ) roots.Add( go, owner );
		if ( roots.Count == 0 ) return roots;

		void Link( GameObject source, GameObject target )
		{
			var first = source.Root;
			var second = target.IsValid() ? target.Root : null;
			if ( first == second ) return;
			bool a = first.IsValid() && roots.ContainsKey( first );
			bool b = second.IsValid() && roots.ContainsKey( second );
			if ( a && b && roots[first] == roots[second] )
			{
				scan.AddEdge( first, second );
				scan.AddEdge( second, first );
			}
			else
			{
				if ( a ) scan.Denied.Enqueue( first );
				if ( b ) scan.Denied.Enqueue( second );
			}
		}

		void Inspect( GameObject go )
		{
			if ( !go.IsValid() || go == Scene || !scan.Seen.Add( go ) ) return;
			var candidate = go.Root is { } rootObject && roots.ContainsKey( rootObject );
			foreach ( var component in go.Components.GetAll() )
			{
				if ( component is ManualLink link ) Link( go, link.Body );
				// The spring can disappear before native teardown. Cleanup still
				// destroys its attachment and the simulated rope still links both ends.
				if ( component is ConstraintCleanup cleanup && cleanup.Attachment.IsValid() )
				{
					if ( candidate && ropeAnchors.TryGetValue( go, out var expected )
						&& (go == expected || cleanup.Attachment != expected) ) scan.Denied.Enqueue( go.Root );
					Link( go, cleanup.Attachment );
				}
				if ( component is VerletRope rope && rope.Attachment.IsValid() )
					Link( go, rope.Attachment );
				if ( component is Joint joint )
				{
					Link( go, joint.AnchorBody ?? go );
					Link( go, joint.Body );
				}
				if ( !candidate ) continue;
				var joints = component switch
				{
					Rigidbody rb => rb.Joints,
					Collider collider => collider.Joints,
					_ => null
				};
				if ( joints is null ) continue;
				foreach ( var attached in joints )
				{
					Link( go, attached.Object1 );
					Link( go, attached.Object2 );
				}
			}
		}

		foreach ( var go in Scene.GetAllObjects( false ) ) Inspect( go );
		foreach ( var go in spawned.Keys ) Inspect( go );
		scan.Propagate();
		return roots;
	}

	private void FreezeBuilds( long owner )
	{
		foreach ( var root in EligibleBuilds( id => id == owner ).Keys )
			foreach ( var go in root.GetAllObjects( false ) )
				foreach ( var component in go.Components.GetAll() )
					if ( component is Rigidbody body && body.Active && body.MotionEnabled )
					{
						body.MotionEnabled = false;
						frozen[body] = new( owner, root, go, go.Parent );
					}
	}

	private static bool StillFrozen( Rigidbody body, FrozenBody saved ) =>
		body.IsValid() && body.Active && !body.MotionEnabled && body.GameObject == saved.Object
		&& saved.Object.IsValid() && !saved.Object.IsDestroyed && saved.Object.Parent == saved.Parent && saved.Object.Root == saved.Root
		&& saved.Root.IsValid() && !saved.Root.IsDestroyed;

	// Relinquish our claim as soon as a later change is observable, even if
	// the player freezes the same body again before its owner returns.
	private void ObserveFrozen()
	{
		foreach ( var (body, saved) in frozen )
			if ( !departed.Offline( saved.Owner ) || !StillFrozen( body, saved ) ) frozen.Remove( body );
	}

	private void RestoreBuilds( long owner )
	{
		if ( !frozen.Values.Any( saved => saved.Owner == owner ) ) return;
		var eligible = EligibleBuilds( id => id == owner );
		foreach ( var (body, saved) in frozen.ToArray() )
		{
			if ( saved.Owner != owner ) continue;
			frozen.Remove( body );
			if ( eligible.ContainsKey( saved.Root ) && StillFrozen( body, saved ) )
				body.MotionEnabled = true;
		}
	}
}
