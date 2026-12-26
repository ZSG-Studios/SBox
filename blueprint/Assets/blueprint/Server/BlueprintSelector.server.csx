//
// Host only. Chooses the objects a copy takes, using Sandbox's LinkedGameObjectBuilder for everything
// joined, linked (ManualLink, which also carries wires) or no-collided together. Every selection stops
// as soon as it passes a cap (the policy's MaxObjects + 1), so a copy that is too big is refused
// without walking the rest of the contraption. Roots waiting for removal (BlueprintRemoval, or flagged
// NotSaved by any addon's removal queue) and joints that reach one are never selected.
//

/// <summary>
/// Connected and area selection.
/// </summary>
public static class BlueprintSelector
{
	/// <summary>
	/// The root of <paramref name="target"/> and every root joined, linked or wired to it that
	/// <paramref name="canAccess"/> allows. Stops growing once it holds more than <paramref name="cap"/>
	/// objects (0 for no cap), so the caller can refuse it as too many. <paramref name="links"/> is a shared
	/// joint index (<see cref="JointLinks"/>), or null to build one.
	/// </summary>
	public static List<GameObject> Connected( GameObject target, System.Func<GameObject, bool> canAccess, int cap = 0, Dictionary<GameObject, List<GameObject>> links = null, System.Action<GameObject> blocked = null )
	{
		// Players are dropped below: the builder's own rule would drop the whole chair or car someone sits in.
		var builder = new LinkedGameObjectBuilder();
		builder.AddConnected( target );
		if ( !Over( builder, cap ) ) FollowJoints( target.IsValid() ? target.Scene : null, builder, cap, links );
		return Filter( builder.Objects, canAccess, blocked: blocked );
	}

	/// <summary>
	/// Every spawned root object (one with an owner record) that <paramref name="box"/> touches (<see cref="BlueprintArea"/>),
	/// and with <paramref name="connected"/> also everything joined, linked or wired to those. Stops
	/// growing once it holds more than <paramref name="cap"/> objects (0 for no cap). <paramref name="links"/>
	/// is a shared joint index, or null to build one.
	/// </summary>
	public static List<GameObject> Area( Scene scene, BBox box, bool connected, System.Func<GameObject, bool> canAccess, int cap = 0, Dictionary<GameObject, List<GameObject>> links = null, System.Action<GameObject> blocked = null, System.Action<GameObject> unowned = null, System.Func<GameObject, bool> touches = null )
	{
		var builder = new LinkedGameObjectBuilder();
		if ( !scene.IsValid() ) return new List<GameObject>();

		bool Touched( GameObject root ) => touches?.Invoke( root ) ?? BlueprintArea.Touches( box, root );

		// The cheap test first: most of a busy server's roots have no owner record.
		foreach ( var root in scene.Children )
		{
			if ( !root.IsValid() || IsLeaving( root ) ) continue;
			if ( !BlueprintArea.IsSpawned( root ) )
			{
				// A loose prop in the box with no owner isn't taken, and the player should hear about it.
				if ( unowned is not null && !ToolMode.IsWorldObject( root ) && root.GetComponent<Prop>( true ).IsValid() && Touched( root ) )
					unowned( root );
				continue;
			}
			if ( !Touched( root ) || !canAccess( root ) ) continue;

			if ( connected ) builder.AddConnected( root );
			else builder.Add( root );

			if ( Over( builder, cap ) ) break;
		}

		// Add takes only the scene roots checked above. AddConnected can introduce other
		// roots, so a linked selection still needs the full filter. The cap counts builder
		// entries before player and blocklist filtering in both cases.
		if ( connected && !Over( builder, cap ) ) FollowJoints( scene, builder, cap, links );

		return Filter( builder.Objects, canAccess, checkedAreaRoots: !connected, blocked: blocked );
	}

	/// <summary>The longest side a welded object may have to come along with an area copy as part of its prop.</summary>
	public const float AttachedSize = 64f;

	/// <summary>The same for a device (a thruster, wheel, light and the like), which the big stock ones pass too.</summary>
	public const float DeviceSize = 160f;

	/// <summary>
	/// For an area copy that doesn't take what is connected: a device or small object welded or roped to a chosen
	/// one (<paramref name="links"/>) is added to <paramref name="objects"/> when <paramref name="take"/> allows it
	/// and there is room under <paramref name="max"/> (0 for no limit), and so is what is fixed to such a device.
	/// A small plain prop pulls in nothing further, or a chain of them would take the whole build. Every
	/// other partner left out is added to <paramref name="beyond"/>, for the player to be told about.
	/// </summary>
	public static void Attached( List<GameObject> objects, Dictionary<GameObject, List<GameObject>> links, System.Func<GameObject, bool> take, int max, HashSet<GameObject> beyond )
	{
		var chosen = objects.ToHashSet();
		// What the box chose is walked, then what was added: the list grows as it is read.
		var direct = objects.Count;
		for ( var i = 0; i < objects.Count; i++ )
		{
			if ( !links.TryGetValue( objects[i], out var linked ) ) continue;
			var further = i < direct || IsDevice( objects[i] );
			foreach ( var next in linked )
			{
				// The shared index may be up to a second old.
				if ( !next.IsValid() || next.IsDestroyed || chosen.Contains( next ) || IsLeaving( next ) || ToolMode.IsWorldObject( next ) ) continue;
				if ( next.Tags.Has( "player" ) || OwnableExtensions.FindPlayer( next ).IsValid() ) continue;
				if ( further && IsAttachment( next ) && (max <= 0 || objects.Count < max) && take( next ) )
				{
					chosen.Add( next );
					objects.Add( next );
					beyond.Remove( next );
				}
				else beyond.Add( next );
			}
		}
	}

	// What a player sees as part of the prop it is on: a thruster, light, emitter or other device, or anything small.
	static bool IsAttachment( GameObject root )
	{
		if ( BlueprintArea.Bounds( root ) is not { } bounds ) return true;
		return Math.Max( bounds.Size.x, Math.Max( bounds.Size.y, bounds.Size.z ) ) <= (IsDevice( root ) ? DeviceSize : AttachedSize);
	}

	// Stock devices carry their control on the root. A motor or hydraulic hangs under a child of whichever
	// prop was clicked first, which doesn't make that prop a device.
	static bool IsDevice( GameObject root ) => root.GetComponent<IPlayerControllable>( true ) is not null;

	/// <summary>
	/// The roots an area copy can't place by position alone: spawned (or a loose prop, to be named) with their
	/// origin outside <paramref name="box"/>, so only measuring them says whether the box touches them.
	/// </summary>
	public static List<GameObject> Unsure( Scene scene, BBox box ) => scene.Children.Where( x => x.IsValid() && !IsLeaving( x )
		&& !box.Contains( x.WorldPosition ) && (BlueprintArea.IsSpawned( x ) || x.GetComponent<Prop>( true ).IsValid()) ).ToList();

	static bool Over( LinkedGameObjectBuilder builder, int cap ) => cap > 0 && builder.Objects.Count > cap;

	/// <summary>
	/// True when <paramref name="go"/>'s root is on its way out: waiting in Blueprint's removal queue, or
	/// flagged NotSaved (every addon's removal queue flags the roots it holds; Blueprint never flags a
	/// root it lets players select). Selections and copy targets skip it.
	/// </summary>
	public static bool IsLeaving( GameObject go )
	{
		if ( !go.IsValid() ) return false;
		var root = go.Root;
		return (root.Flags & GameObjectFlags.NotSaved) != 0 || BlueprintRemoval.IsPending( root );
	}

	/// <summary>
	/// The selection box for an area copy around <paramref name="center"/>, with its edge clamped to
	/// 1 .. <paramref name="maxSize"/>.
	/// </summary>
	public static BBox AreaBox( Vector3 center, float size, float maxSize )
	{
		var edge = float.IsNaN( size ) ? 1f : Math.Clamp( size, 1f, Math.Max( 1f, maxSize ) );
		return BBox.FromPositionAndSize( center, edge );
	}

	/// <summary>
	/// Every root a joint component ties to another, both ways, from one pass over the scene's joints.
	/// </summary>
	public static Dictionary<GameObject, List<GameObject>> JointLinks( Scene scene )
	{
		return BuildJointLinks( scene, out var count );
	}

	/// <summary>
	/// Count every joint, including skipped ones, to match the driver's live count check.
	/// </summary>
	public static Dictionary<GameObject, List<GameObject>> BuildJointLinks( Scene scene, out int count )
	{
		count = 0;
		var links = new Dictionary<GameObject, List<GameObject>>();
		if ( !scene.IsValid() ) return links;

		foreach ( var joint in scene.GetAllComponents<Joint>() )
		{
			count++;
			if ( !joint.IsValid() || !joint.Body.IsValid() ) continue;
			if ( IsLeaving( joint.GameObject ) || IsLeaving( joint.Body ) ) continue;

			var from = joint.GameObject.Root;
			var to = joint.Body.Root;
			if ( from == to ) continue;

			Link( links, from, to );
			Link( links, to, from );
		}

		return links;
	}

	static void Link( Dictionary<GameObject, List<GameObject>> links, GameObject from, GameObject to )
	{
		if ( !links.TryGetValue( from, out var list ) )
		{
			list = new List<GameObject>();
			links[from] = list;
		}

		list.Add( to );
	}

	// The builder finds joints through the physics bodies, which only list a joint once physics has
	// made it (a frame later, and never for a switched-off one). Joint components name both ends
	// themselves, so follow those too, from either end: one pass over the scene's joints builds the
	// links, then a walk from the selection follows them, handing every newly reached root to the
	// builder (which may add more through physics, links and wires).
	static void FollowJoints( Scene scene, LinkedGameObjectBuilder builder, int cap, Dictionary<GameObject, List<GameObject>> shared )
	{
		if ( !scene.IsValid() || builder.Objects.Count == 0 ) return;

		var links = shared ?? JointLinks( scene );
		if ( links.Count == 0 ) return;

		var seen = new HashSet<GameObject>();
		var frontier = new Queue<GameObject>();
		foreach ( var go in builder.Objects )
		{
			if ( seen.Add( go ) ) frontier.Enqueue( go );
		}

		while ( frontier.Count > 0 )
		{
			var root = frontier.Dequeue();
			if ( !links.TryGetValue( root, out var linked ) ) continue;

			foreach ( var next in linked )
			{
				// A shared index may be up to a second old: an object removed since is passed over.
				if ( seen.Contains( next ) || !next.IsValid() || next.IsDestroyed || IsLeaving( next ) ) continue;

				var before = builder.Objects.Count;
				builder.AddConnected( next );

				// Only what the builder took is walked on (it refuses the world and players), and that
				// includes whatever it added through physics, links and wires.
				for ( var i = before; i < builder.Objects.Count; i++ )
				{
					var added = builder.Objects[i];
					if ( seen.Add( added ) ) frontier.Enqueue( added );
				}

				seen.Add( next );

				if ( Over( builder, cap ) ) return;
			}
		}
	}

	static List<GameObject> Filter( List<GameObject> objects, System.Func<GameObject, bool> canAccess, bool checkedAreaRoots = false, System.Action<GameObject> blocked = null )
	{
		var result = new List<GameObject>( objects.Count );
		foreach ( var go in objects )
		{
			if ( !go.IsValid() || go.IsDestroyed ) continue;
			if ( !checkedAreaRoots && (ToolMode.IsWorldObject( go ) || IsLeaving( go )) ) continue;
			if ( go.Tags.Has( "player" ) || OwnableExtensions.FindPlayer( go ).IsValid() || HasPlayerTag( go ) ) continue;
			if ( !checkedAreaRoots && !canAccess( go ) ) continue;
			if ( BlueprintBlocklist.FindBlocked( go, seated: true ) is not null )
			{
				blocked?.Invoke( go );
				continue;
			}

			result.Add( go );
		}

		return result;
	}

	// Something tagged as a player under a root that is not a real player: the root stays out, as before.
	static bool HasPlayerTag( GameObject root )
	{
		return root.GetAllObjects( false ).Any( x => x != root && x.Tags.Has( "player" ) && !OwnableExtensions.FindPlayer( x ).IsValid() );
	}
}
