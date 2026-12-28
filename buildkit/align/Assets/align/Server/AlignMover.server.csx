/// <summary>
/// Host only. Moves objects for Align actions and records them for undo.
/// </summary>
public static class AlignMover
{
	/// <summary>
	/// The object an action moves when <paramref name="clicked"/> is hit: the networked object it is
	/// part of, or the clicked object itself.
	/// </summary>
	public static GameObject MovableRoot( GameObject clicked )
	{
		if ( !clicked.IsValid() ) return null;

		return clicked.Network.RootGameObject ?? clicked;
	}

	/// <summary>
	/// Sets <paramref name="target"/>'s world position and rotation (its scale is kept) and stops its
	/// physics body, so it stays where it was put. Circuit parts, signs and turret mounts held on it by
	/// their own weld come along and keep their place on it. A part's own weld is made anew, so it holds
	/// the part in the new place instead of pulling it back.
	/// </summary>
	public static void Place( GameObject target, Transform world )
	{
		if ( target.IsValid() ) Place( target, world, new AlignLinks( target.Scene ) );
	}

	/// <summary><see cref="Place(GameObject, Transform)"/> with the joints an action has already read.</summary>
	public static void Place( GameObject target, Transform world, AlignLinks links )
	{
		if ( !target.IsValid() ) return;

		var moves = Moves( target, world, links );

		// Every weld is let go before anything moves, and made again when everything is in place.
		var supports = new Dictionary<GameObject, GameObject>();
		var wheels = new List<Joint>();
		var freed = new List<GameObject>();
		foreach ( var part in moves.Keys )
		{
			var mount = links.Mount( part );

			// A weld whose other end was deleted would hold the object to the map where it is now.
			foreach ( var dead in part.Components.GetAll<FixedJoint>( FindMode.EverythingInSelf ).ToList() )
			{
				if ( !dead.IsValid() || !dead.Active || dead.Body.IsValid() ) continue;
				dead.Destroy();
				if ( mount is null ) freed.Add( part );
			}

			if ( mount is null ) continue;

			// A wheel's joint keeps its own settings: switched off for the move, it is built again in the new place.
			if ( mount is WheelJoint )
			{
				wheels.Add( mount );
				mount.Enabled = false;
				continue;
			}

			supports.Add( part, mount.Body );
			if ( mount.GameObject == part ) mount.Destroy();
			else mount.GameObject.DestroyImmediate();
		}

		foreach ( var move in moves )
		{
			move.Key.WorldTransform = move.Value;
			foreach ( var body in move.Key.Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) )
			{
				body.Velocity = Vector3.Zero;
				body.AngularVelocity = Vector3.Zero;
			}
		}

		// What only a dead weld held stays where it is put, as it did before the weld was removed.
		foreach ( var part in freed )
		{
			foreach ( var body in part.Components.GetAll<Rigidbody>( FindMode.EverythingInSelf ) ) body.MotionEnabled = false;
			if ( part.Network.Active ) part.Network.Refresh();
		}

		foreach ( var weld in supports )
		{
			// As Circuit and Sign weld a placed part.
			var joint = weld.Key.AddComponent<FixedJoint>();
			joint.Attachment = Joint.AttachmentMode.LocalFrames;
			joint.LocalFrame1 = new Transform();
			joint.LocalFrame2 = Joint.GetBodyLocalFrame( weld.Value, weld.Key.WorldTransform );
			joint.AngularFrequency = 0;
			joint.LinearFrequency = 0;
			joint.Body = weld.Value;
			joint.EnableCollision = false;
			if ( weld.Key.Network.Active ) weld.Key.Network.Refresh();
		}

		foreach ( var wheel in wheels )
		{
			wheel.Enabled = true;
			var part = AlignLinks.Root( wheel.GameObject );
			if ( part.Network.Active ) part.Network.Refresh();
		}
	}

	// Where the object and each part on it go when the object goes to world.
	static Dictionary<GameObject, Transform> Moves( GameObject target, Transform world, AlignLinks links )
	{
		var moves = new Dictionary<GameObject, Transform> { { target, world.WithScale( target.WorldScale ) } };
		foreach ( var rider in links.Riders( target ) ) moves.Add( rider, Carried( target.WorldTransform, world, rider.WorldTransform ) );
		return moves;
	}

	/// <summary>
	/// The parts that move with <paramref name="target"/>: those its own weld holds to it, and those held
	/// the same way to them.
	/// </summary>
	public static List<GameObject> Riders( GameObject target ) => new AlignLinks( target.Scene ).Riders( target );

	/// <summary>
	/// Whether a joint that is not a part's own weld ties <paramref name="target"/>, or a part that moves
	/// with it, to something that stays: moving it would leave that joint pulling it back. A joint whose
	/// other end was deleted ties it to nothing.
	/// </summary>
	public static bool Held( GameObject target ) => Held( target, new AlignLinks( target.Scene ) );

	/// <summary><see cref="Held(GameObject)"/> with the joints an action has already read.</summary>
	public static bool Held( GameObject target, AlignLinks links )
	{
		var moving = links.Riders( target ).ToList();
		moving.Add( target );
		// The object's own weld is made anew where it lands.
		var own = links.Mount( target );
		return moving.Any( member => links.Of( member ).Any( joint => joint != own && joint.Body.IsValid() &&
			(!moving.Contains( AlignLinks.Root( AlignLinks.Near( joint ) ) ) || !moving.Contains( AlignLinks.Root( joint.Body ) )) ) );
	}

	/// <summary>
	/// Where what is at <paramref name="at"/> on something goes when that goes from <paramref name="from"/>
	/// to <paramref name="to"/>.
	/// </summary>
	public static Transform Carried( Transform from, Transform to, Transform at )
	{
		var turn = to.Rotation * from.Rotation.Inverse;
		return new Transform( to.Position + turn * (at.Position - from.Position), turn * at.Rotation, at.Scale );
	}

	/// <summary>
	/// Whether <paramref name="target"/>, set down at <paramref name="world"/> with the parts that move
	/// with it, would be inside a player, who it would then push or trap. A seated or noclipping player
	/// can't be.
	/// </summary>
	public static bool BlocksPlayer( GameObject target, Transform world ) =>
		target.IsValid() && BlocksPlayer( target, world, new AlignLinks( target.Scene ) );

	/// <summary><see cref="BlocksPlayer(GameObject, Transform)"/> with the joints an action has already read.</summary>
	public static bool BlocksPlayer( GameObject target, Transform world, AlignLinks links )
	{
		if ( !target.IsValid() ) return false;

		var moves = Moves( target, world, links );

		foreach ( var player in target.Scene.GetAll<Player>() )
		{
			if ( !player.IsValid() || player.Health <= 0 || player.GameObject.Tags.Has( "noclip" ) || moves.ContainsKey( player.GameObject.Root ) ||
				player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;

			var controller = player.Controller;
			var radius = (controller?.BodyRadius ?? 16f) * 0.5f;
			var height = controller?.CurrentHeight ?? 72f;
			if ( moves.Any( x => Overlaps( x.Key, x.Value, player.WorldPosition, radius, height ) ) ) return true;
		}

		return false;
	}
	/// <summary>
	/// Whether <paramref name="target"/>'s solid colliders, at <paramref name="world"/>, would reach into
	/// an upright body of <paramref name="radius"/> and <paramref name="height"/> standing at
	/// <paramref name="feet"/>. What only lies under its feet does not count. Nothing is moved: the body's
	/// points are carried back to where the object is now.
	/// </summary>
	public static bool Overlaps( GameObject target, Transform world, Vector3 feet, float radius, float height )
	{
		var colliders = target.Components.GetAll<Collider>( FindMode.EnabledInSelfAndDescendants ).Where( x => !x.IsTrigger ).ToList();
		if ( colliders.Count == 0 ) return false;

		radius = MathF.Max( radius, 4 );
		var now = target.WorldTransform;
		var then = world.WithScale( target.WorldScale );
		var top = height - radius;
		for ( var z = radius + 2; ; z += radius )
		{
			var at = MathF.Min( z, top );
			var point = now.PointToWorld( then.PointToLocal( feet + Vector3.Up * at ) );
			foreach ( var collider in colliders )
				if ( collider.FindClosestPoint( point ).Distance( point ) < radius - 0.5f ) return true;
			if ( at >= top ) return false;
		}
	}

	/// <summary>
	/// Moves <paramref name="target"/> to <paramref name="world"/> and returns a new undo marker that
	/// puts it back. The player's oldest markers beyond <see cref="AlignPolicy.MaxUndoMarkers"/>, and
	/// the server's oldest beyond <see cref="AlignPolicy.MaxUndoMarkersTotal"/>, are removed first.
	/// </summary>
	public static AlignUndoMarker Move( Connection caller, GameObject target, Transform world )
	{
		return Move( caller is null ? Guid.Empty : caller.Id, target, world );
	}

	/// <summary>
	/// <see cref="Move(Connection, GameObject, Transform)"/> for the player with connection id
	/// <paramref name="ownerId"/> (<see cref="Guid.Empty"/> for no player). Costs the same however many
	/// markers the server holds: trimming pops the oldest from the lists in <see cref="AlignServerHost.Undo"/>.
	/// </summary>
	public static AlignUndoMarker Move( Guid ownerId, GameObject target, Transform world ) =>
		Move( ownerId, target, world, new AlignLinks( target.Scene ) );

	/// <summary><see cref="Move(Guid, GameObject, Transform)"/> with the joints an action has already read.</summary>
	public static AlignUndoMarker Move( Guid ownerId, GameObject target, Transform world, AlignLinks links )
	{
		var scene = target.Scene;
		var policy = AlignServerHost.Policy();
		var index = AlignServerHost.Undo();
		index.Trim( ownerId, Math.Max( policy.MaxUndoMarkers, 1 ) - 1 );
		if ( policy.MaxUndoMarkersTotal > 0 ) index.TrimTotal( policy.MaxUndoMarkersTotal - 1 );

		var go = new GameObject( index.Root( scene ), true, "align undo" );
		go.Flags |= GameObjectFlags.NotNetworked | GameObjectFlags.NotSaved;
		go.NetworkMode = NetworkMode.Never;
		go.Tags.Add( "align_undo" );

		var marker = go.AddComponent<AlignUndoMarker>();
		marker.Age = 0;
		marker.Record( target, target.WorldTransform, links.Mount( target )?.Body );
		index.Add( marker, ownerId );

		Place( target, world, links );
		return marker;
	}

	/// <summary>
	/// Removes the undo markers of players who are no longer connected (their undo history went with
	/// them). Markers with no owner are left alone. A null or empty set is read as "unknown" (a game
	/// may hide <c>Connection.All</c>) and removes nothing. Walks the players with markers, not the
	/// scene. Returns how many were removed.
	/// </summary>
	public static int PruneDeparted( Scene scene, HashSet<Guid> connected )
	{
		return AlignServerHost.Undo().PruneDeparted( scene, connected );
	}

	/// <summary>
	/// Removes the oldest undo markers of one player until at most <paramref name="keep"/> remain.
	/// Returns how many were removed.
	/// </summary>
	public static int Trim( Scene scene, Guid ownerId, int keep )
	{
		if ( scene is null ) return 0;

		return AlignServerHost.Undo().Trim( ownerId, keep );
	}
}

/// <summary>
/// The scene's joints by the objects they tie, read once for one action, with the riders and own welds
/// worked out from them. Placing anything replaces joints, so it is not kept past that.
/// </summary>
public sealed class AlignLinks
{
	readonly Dictionary<GameObject, List<Joint>> joints = new();
	readonly Dictionary<GameObject, Joint> mounts = new();
	readonly Dictionary<GameObject, List<GameObject>> riders = new();

	public AlignLinks( Scene scene )
	{
		foreach ( var joint in scene.GetAllComponents<Joint>() )
		{
			if ( !joint.IsValid() || !joint.Active ) continue;
			var near = Root( Near( joint ) );
			var far = Root( joint.Body );
			Add( near, joint );
			if ( far != near ) Add( far, joint );
		}
	}

	/// <summary>Every working joint that ties this object to anything, wherever the joint itself sits.</summary>
	public List<Joint> Of( GameObject root ) => joints.ContainsKey( root ) ? joints[root] : new List<Joint>();

	/// <summary>The parts that move with <paramref name="target"/> (<see cref="AlignMover.Riders"/>).</summary>
	public List<GameObject> Riders( GameObject target )
	{
		if ( riders.ContainsKey( target ) ) return riders[target];

		var found = new List<GameObject> { target };
		for ( var i = 0; i < found.Count; i++ )
		{
			foreach ( var joint in Of( found[i] ) )
			{
				var part = Root( joint.GameObject );
				if ( part is null || found.Contains( part ) ) continue;

				var mount = Mount( part );
				if ( mount is not null && Root( mount.Body ) == found[i] ) found.Add( part );
			}
		}

		found.RemoveAt( 0 );
		riders.Add( target, found );
		return found;
	}

	/// <summary>
	/// The weld that holds a Circuit part, sign or turret mount to what it is on, or a wheel's joint: on
	/// the part itself or on its own child, as PartMount.Mounted finds it. A prop has none, and a weld made
	/// with the Weld tool is the player's: moving the part must not take it apart.
	/// </summary>
	public Joint Mount( GameObject target )
	{
		if ( !mounts.ContainsKey( target ) ) mounts.Add( target, Find( target ) );
		return mounts[target];
	}

	static Joint Find( GameObject target )
	{
		var part = target.Components.GetAll( FindMode.EverythingInSelf ).Any( x => x.Serialize() is System.Text.Json.Nodes.JsonObject saved &&
			(saved.ContainsKey( "CircuitFormat" ) || saved["__type"]?.ToString() is "SignScreen" or "KestrelTurret") );
		if ( !part ) return null;

		foreach ( var joint in target.Components.GetAll<Joint>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( !joint.IsValid() || !joint.Body.IsValid() ) continue;
			var holder = joint.GameObject;
			if ( holder == target ) { if ( joint is FixedJoint ) return joint; continue; }
			if ( holder.Parent != target || holder.Flags.HasFlag( GameObjectFlags.NotSaved ) ) continue;
			// The Weld tool's joint ends on a second weld object it made; a part's own ends on what it is on.
			if ( joint.Body.Name == "weld" && joint.Body.Tags.Has( "constraint" ) ) continue;
			if ( (holder.Name == "weld" && joint is FixedJoint) || (holder.Name == "circuit_wheel_hub" && joint is WheelJoint) ) return joint;
		}
		return null;
	}

	void Add( GameObject end, Joint joint )
	{
		if ( end is null ) return;
		if ( !joints.ContainsKey( end ) ) joints.Add( end, new List<Joint>() );
		joints[end].Add( joint );
	}

	/// <summary>A joint's first end; its other is Body.</summary>
	public static GameObject Near( Joint joint ) => joint.AnchorBody.IsValid() ? joint.AnchorBody : joint.GameObject;

	/// <summary>The object an end of a joint belongs to.</summary>
	public static GameObject Root( GameObject go ) => go.IsValid() ? go.Network.RootGameObject ?? go.Root : null;
}
