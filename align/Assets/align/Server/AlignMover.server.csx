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
		if ( !target.IsValid() ) return;

		var moves = Moves( target, world );

		// Every weld is let go before anything moves, and made again when everything is in place.
		var supports = new Dictionary<GameObject, GameObject>();
		var wheels = new List<Joint>();
		foreach ( var part in moves.Keys )
		{
			var mount = Mount( part );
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
			var part = Root( wheel.GameObject );
			if ( part.Network.Active ) part.Network.Refresh();
		}
	}

	// Where the object and each part on it go when the object goes to world.
	static Dictionary<GameObject, Transform> Moves( GameObject target, Transform world )
	{
		var moves = new Dictionary<GameObject, Transform> { { target, world.WithScale( target.WorldScale ) } };
		foreach ( var rider in Riders( target ) ) moves.Add( rider, Carried( target, world, rider ) );
		return moves;
	}


	/// <summary>
	/// The parts that move with <paramref name="target"/>: those its own weld holds to it, and those held
	/// the same way to them.
	/// </summary>
	public static List<GameObject> Riders( GameObject target )
	{
		var found = new List<GameObject> { target };
		for ( var i = 0; i < found.Count; i++ )
		{
			foreach ( var joint in Joints( found[i] ) )
			{
				var part = Root( joint.GameObject );
				if ( part is null || found.Contains( part ) ) continue;

				var mount = Mount( part );
				if ( mount is not null && Root( mount.Body ) == found[i] ) found.Add( part );
			}
		}

		found.RemoveAt( 0 );
		return found;
	}

	/// <summary>
	/// Whether a joint that is not a part's own weld ties <paramref name="target"/>, or a part that moves
	/// with it, to something that stays: moving it would leave that joint pulling it back.
	/// </summary>
	public static bool Held( GameObject target )
	{
		var moving = Riders( target );
		moving.Add( target );
		// The object's own weld is made anew where it lands.
		var own = Mount( target );
		return moving.Any( member => Joints( member ).Any( joint => joint != own &&
			(!moving.Contains( Root( Near( joint ) ) ) || !moving.Contains( Root( joint.Body ) )) ) );
	}

	// Every working joint that ties this object to anything, wherever the joint itself sits. Asked of the
	// scene: a body's own list left out the weld that holds a part to it.
	static List<Joint> Joints( GameObject root ) => root.Scene.GetAllComponents<Joint>()
		.Where( x => x.IsValid() && x.Active && (Root( Near( x ) ) == root || Root( x.Body ) == root) ).ToList();

	// A joint's first end; its other is Body.
	static GameObject Near( Joint joint ) => joint.AnchorBody.IsValid() ? joint.AnchorBody : joint.GameObject;

	static GameObject Root( GameObject go ) => go.IsValid() ? go.Network.RootGameObject ?? go.Root : null;

	// Where a part lands when what it is on goes to world.
	static Transform Carried( GameObject target, Transform world, GameObject rider )
	{
		var turn = world.Rotation * target.WorldRotation.Inverse;
		return new Transform( world.Position + turn * (rider.WorldPosition - target.WorldPosition), turn * rider.WorldRotation, rider.WorldScale );
	}

	// The weld that holds a Circuit part, sign or turret mount to what it is on, or a wheel's joint: on the
	// part itself or on its own child, as PartMount.Mounted finds it. A prop has none: welds players made
	// are theirs.
	static Joint Mount( GameObject target )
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
			if ( (holder.Name == "weld" && joint is FixedJoint) || (holder.Name == "circuit_wheel_hub" && joint is WheelJoint) ) return joint;
		}
		return null;
	}

	/// <summary>
	/// Whether <paramref name="target"/>, set down at <paramref name="world"/> with the parts that move
	/// with it, would be inside a player, who it would then push or trap. A seated or noclipping player
	/// can't be.
	/// </summary>
	public static bool BlocksPlayer( GameObject target, Transform world )
	{
		if ( !target.IsValid() ) return false;

		var moves = Moves( target, world );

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
	public static AlignUndoMarker Move( Guid ownerId, GameObject target, Transform world )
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
		marker.Record( target, target.WorldTransform );
		index.Add( marker, ownerId );

		Place( target, world );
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
