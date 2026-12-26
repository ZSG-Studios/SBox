//
// Copied from Buildkit's shared/PartMount.csx.tmpl, so the turret works without Circuit. Copy it again when that changes.
// Shared: lives in turret/Assets/turret/Shared. The host runs it.
//

/// <summary>What a pickup remembers until the part is let go.</summary>
public sealed class KestrelPartLift
{
	/// <summary>What the weld was let go of, or null when the part kept it or had none.</summary>
	public GameObject Support;
	public Transform SupportFrame;
	public Transform Pose;
}

/// <summary>
/// The weld that holds a placed part to the build it is on. A part never stays behind: the physgun
/// lifts it off a build that can't move and welds it to whatever it is let go on, and a frozen part
/// unfreezes when what its own weld holds can move.
/// </summary>
public static class KestrelPartMount
{
	// Closer than this to where it was picked up, and turned less, counts as a click, not a move.
	const float MovedDistance = 4;
	const float MovedAngle = 5;

	/// <summary>How far from a surface a dropped part still counts as touching it.</summary>
	public const float Reach = 3;

	// A walk along welds never visits more bodies than this.
	const int MaxBodies = 256;

	/// <summary>
	/// The part's own mounting joint: the weld placing it made, or a wheel's joint. Welds that
	/// players or latches make are theirs and are left alone.
	/// </summary>
	public static Joint Mounted( GameObject part )
	{
		foreach ( var joint in part.Components.GetAll<Joint>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( !joint.IsValid() || !joint.Body.IsValid() ) continue;
			var holder = joint.GameObject;
			if ( holder == part ) { if ( joint is FixedJoint ) return joint; continue; }
			if ( holder.Parent != part || holder.Flags.HasFlag( GameObjectFlags.NotSaved ) ) continue;
			if ( (holder.Name == "weld" && joint is FixedJoint) || (holder.Name == "circuit_wheel_hub" && joint is WheelJoint) ) return joint;
		}
		return null;
	}

	/// <summary>
	/// Removes the part's own welds that have no other end, which would hold it to the world. A
	/// disabled one is left alone: a running paste holds its welds back on purpose. With no other
	/// weld left the part is frozen where it is, not dropped.
	/// </summary>
	public static void DropDead( GameObject part )
	{
		var removed = false;
		foreach ( var joint in part.Components.GetAll<FixedJoint>( FindMode.EverythingInSelfAndDescendants ).ToList() )
		{
			if ( !joint.IsValid() || !joint.Active || joint.Body.IsValid() ) continue;
			var holder = joint.GameObject;
			if ( holder == part ) joint.Destroy();
			else if ( holder.Parent == part && holder.Name == "weld" && !holder.Flags.HasFlag( GameObjectFlags.NotSaved ) ) holder.Destroy();
			else continue;
			removed = true;
		}
		if ( !removed ) return;

		var body = part.Components.Get<Rigidbody>( FindMode.EverythingInSelf );
		if ( body.IsValid() && Neighbours( body ).Count == 0 ) body.MotionEnabled = false;
		part.Network.Refresh();
	}

	/// <summary>The physgun took hold. A part on a build that can't move comes free of it.</summary>
	public static KestrelPartLift Lift( GameObject part )
	{
		if ( !part.IsValid() ) return null;

		DropDead( part );
		var lifted = new KestrelPartLift { Pose = part.WorldTransform };
		var joint = Mounted( part );
		if ( joint is null || !Anchored( part, joint.Body ) ) return lifted;

		lifted.Support = joint.Body;
		lifted.SupportFrame = global::Sandbox.Joint.GetBodyLocalFrame( joint.Body, lifted.Pose );
		if ( joint.GameObject == part ) joint.Destroy();
		else joint.GameObject.DestroyImmediate();
		part.Network.Refresh();
		return lifted;
	}

	/// <summary>
	/// The physgun let go. A part that was never moved goes back on its weld. A moved part with no
	/// weld is welded to what it touches, if <paramref name="may"/> allows it and so does the tool
	/// permission of <paramref name="by"/>, who let go (null: the part's owner). True when it was
	/// welded anew.
	/// </summary>
	public static bool Drop( GameObject part, KestrelPartLift lifted, Connection by, System.Func<GameObject, bool> may )
	{
		if ( lifted is null || !part.IsValid() || part.IsDestroyed ) return false;
		DropDead( part );

		var moved = part.WorldPosition.Distance( lifted.Pose.Position ) > MovedDistance ||
			Rotation.Difference( part.WorldRotation, lifted.Pose.Rotation ).Angle() > MovedAngle;
		if ( !moved )
		{
			// A screen that is also a Circuit part is told twice.
			if ( !lifted.Support.IsValid() || Mounted( part ) is not null ) return false;
			part.WorldTransform = lifted.Pose;
			Still( part, Vector3.Zero );
			Weld( part, lifted.Support, lifted.SupportFrame );
			return true;
		}

		if ( Mounted( part ) is not null ) return false;
		var owned = part.Components.Get<Ownable>();
		by ??= owned?.Owner;
		// A part that never had an owner is asked nothing more.
		var ask = by is not null || owned is not null;
		var support = Touching( part, x => may( x ) && (!ask || Selectable( by, x )) );
		if ( !support.IsValid() ) return false;

		var body = support.Components.Get<Rigidbody>( FindMode.EverythingInSelf );
		Still( part, body.IsValid() ? body.Velocity : Vector3.Zero );
		Weld( part, support, global::Sandbox.Joint.GetBodyLocalFrame( support, part.WorldTransform ) );
		return true;
	}

	// The question Sandbox's tools ask before they touch an object, which build protection answers. A weld
	// joins the two builds, so it needs the same yes. With no listener, it is yes.
	static bool Selectable( Connection caller, GameObject target )
	{
		if ( caller is null ) return false;
		var asked = new IToolgunEvent.SelectEvent { User = caller };
		target.Root.RunEvent<IToolgunEvent>( ( IToolgunEvent x ) => x.OnToolgunSelect( asked ) );
		return !asked.Cancelled;
	}

	static void Still( GameObject part, Vector3 velocity )
	{
		if ( part.Components.Get<Rigidbody>( FindMode.EverythingInSelf ) is not { } body ) return;
		body.Velocity = velocity;
		body.AngularVelocity = Vector3.Zero;
	}

	static void Weld( GameObject part, GameObject support, Transform frame )
	{
		var joint = part.AddComponent<FixedJoint>();
		joint.Attachment = global::Sandbox.Joint.AttachmentMode.LocalFrames;
		joint.LocalFrame1 = new Transform();
		joint.LocalFrame2 = frame;
		joint.AngularFrequency = 0;
		joint.LinearFrequency = 0;
		joint.Body = support;
		joint.EnableCollision = false;
		part.Network.Refresh();
	}

	// The body nearest the part's surface, within reach. Only something with a body: the map stays free.
	static GameObject Touching( GameObject part, System.Func<GameObject, bool> may )
	{
		var body = part.Components.Get<Rigidbody>( FindMode.EverythingInSelf );
		if ( !body.IsValid() ) return null;

		// What already hangs on this part can't carry it.
		var own = Build( body );
		GameObject best = null;
		var bestGap = float.MaxValue;
		var bestMass = 0f;
		var bounds = part.GetBounds();
		foreach ( var found in part.Scene.FindInPhysics( new Sphere( bounds.Center, bounds.Size.Length * 0.5f + Reach ) ) )
		{
			var other = found.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors );
			if ( !other.IsValid() || own.Contains( other ) || other.GameObject.Root == part.Root ) continue;
			var gap = Gap( body, other, bounds.Center );
			if ( gap > Reach || gap > bestGap + 0.1f || (gap > bestGap - 0.1f && other.Mass <= bestMass) || !may( other.GameObject ) ) continue;
			best = other.GameObject;
			bestGap = gap;
			bestMass = other.Mass;
		}
		return best;
	}

	static float Gap( Rigidbody part, Rigidbody other, Vector3 centre )
	{
		var theirs = other.FindClosestPoint( centre );
		return part.FindClosestPoint( theirs ).Distance( theirs );
	}

	/// <summary>The bodies a weld or wheel joint ties straight to <paramref name="body"/>.</summary>
	public static List<Rigidbody> Neighbours( Rigidbody body )
	{
		var found = new List<Rigidbody>();
		foreach ( var joint in body.Joints )
		{
			if ( !joint.IsValid() || joint is not (FixedJoint or WheelJoint) ) continue;
			foreach ( var end in new[] { joint.Object1, joint.Object2 } )
			{
				var other = end.IsValid() ? end.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) : null;
				if ( other.IsValid() && other != body && !found.Contains( other ) ) found.Add( other );
			}
		}
		return found;
	}

	/// <summary><paramref name="body"/> and everything welded to it.</summary>
	public static HashSet<Rigidbody> Build( Rigidbody body ) => Build( body, null );

	static HashSet<Rigidbody> Build( Rigidbody body, Rigidbody without )
	{
		var seen = new HashSet<Rigidbody> { body };
		var queue = new Queue<Rigidbody>();
		queue.Enqueue( body );
		while ( queue.Count > 0 && seen.Count < MaxBodies )
		{
			foreach ( var next in Neighbours( queue.Dequeue() ) )
				if ( next != without && seen.Add( next ) ) queue.Enqueue( next );
		}
		return seen;
	}

	// Whether something frozen holds the support, other than through the part itself.
	static bool Anchored( GameObject part, GameObject support )
	{
		var body = support.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors );
		if ( !body.IsValid() ) return true;

		return Build( body, part.Components.Get<Rigidbody>( FindMode.EverythingInSelf ) ).Any( x => !x.MotionEnabled );
	}
}

/// <summary>A build as walked at one moment, shared by the parts on it.</summary>
public sealed class KestrelPartBuild
{
	public HashSet<Rigidbody> Bodies;
	public int Stamp;
	public double At;
}

/// <summary>Walks each build once a second at most, however many parts are on it.</summary>
public sealed class KestrelPartBuilds
{
	const double Fresh = 1;
	const double Forget = 10;

	readonly Dictionary<Rigidbody, KestrelPartBuild> known = new();
	double forgotAt;

	/// <summary>How often a build has been walked. For tests.</summary>
	public int Walks { get; private set; }

	public KestrelPartBuild Of( Rigidbody body )
	{
		var now = Time.NowDouble;
		if ( now - forgotAt > Forget )
		{
			known.Clear();
			forgotAt = now;
		}
		if ( known.TryGetValue( body, out var note ) && now - note.At < Fresh ) return note;

		Walks++;
		note = Walk( body );
		foreach ( var each in note.Bodies ) known[each] = note;
		return note;
	}

	public static KestrelPartBuild Walk( Rigidbody body )
	{
		var bodies = KestrelPartMount.Build( body );
		var stamp = bodies.Count;
		// The same bodies give the same stamp in any order.
		foreach ( var each in bodies ) stamp = unchecked(stamp + each.GetHashCode() * 397);
		return new KestrelPartBuild { Bodies = bodies, Stamp = stamp, At = Time.NowDouble };
	}
}

/// <summary>
/// Keeps one placed part from holding its build back. Host only; not saved. A part at rest costs
/// one look at its body and joint count; joints are walked only when they changed.
/// </summary>
public sealed class KestrelPartFollow
{
	// Visits between two looks at the rest of the build, about a second in the shared round.
	const int Slow = 5;

	readonly HashSet<Rigidbody> passed = new();
	List<Rigidbody> neighbours;
	Rigidbody body;
	Rigidbody carrier;
	bool mounted;
	int joints = -1;
	int stamp;
	int visits;

	/// <summary>How often the joints have been walked. For tests.</summary>
	public int Walks { get; private set; }

	/// <summary>A new weld: look again.</summary>
	public void Changed() => joints = -1;

	/// <summary>
	/// A part is never the brake: frozen while what its own weld holds can move, it unfreezes. Other
	/// welds, a latch's, a socket's or a player's, don't count. A mounted part also takes
	/// <paramref name="mass"/> (0 keeps its own), and a welded one stops colliding with the rest of
	/// its build where it touches it. Without <paramref name="builds"/> the build is looked at now.
	/// </summary>
	public void Step( GameObject part, float mass, KestrelPartBuilds builds = null )
	{
		if ( !body.IsValid() ) body = part.Components.Get<Rigidbody>( FindMode.EverythingInSelf );
		if ( !body.IsValid() ) return;

		var count = body.Joints.Count();
		var walked = count != joints || neighbours is null || neighbours.Any( x => !x.IsValid() ) || (mounted && !carrier.IsValid());
		if ( walked )
		{
			joints = count;
			Rewalk( part, mass );
		}
		if ( neighbours.Count == 0 ) return;

		if ( !body.MotionEnabled && carrier.IsValid() && carrier.MotionEnabled )
		{
			body.MotionEnabled = true;
			part.Network.Refresh();
		}

		// Welds made or removed elsewhere in the build. A part at rest need not look.
		if ( walked ) return;
		if ( builds is not null && (!body.MotionEnabled || body.Sleeping || ++visits < Slow) ) return;
		visits = 0;
		var build = builds is null ? KestrelPartBuilds.Walk( body ) : builds.Of( body );
		if ( build.Stamp != stamp ) PassThrough( part, build );
	}

	void Rewalk( GameObject part, float mass )
	{
		Walks++;
		KestrelPartMount.DropDead( part );
		var mount = KestrelPartMount.Mounted( part );
		mounted = mount is not null;
		carrier = mounted ? mount.Body.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) : null;
		mounted = carrier.IsValid();
		neighbours = KestrelPartMount.Neighbours( body );
		if ( neighbours.Count == 0 )
		{
			// Let go of its build, it collides with that build again.
			if ( passed.Count == 0 ) return;
			passed.Clear();
			foreach ( var child in part.Children.Where( x => x.Name == "part_nocollide" ).ToList() ) child.Destroy();
			return;
		}

		if ( mounted && mass > 0 && body.MassOverride <= 0 ) body.MassOverride = mass;
		PassThrough( part, KestrelPartBuilds.Walk( body ) );
	}

	// The direct weld doesn't collide already; the rest of the build gets a filter where it touches.
	void PassThrough( GameObject part, KestrelPartBuild build )
	{
		stamp = build.Stamp;
		foreach ( var child in part.Children.Where( x => x.Name == "part_nocollide" ).ToList() )
		{
			var target = child.GetComponent<PhysicsFilter>()?.Body;
			var theirs = target.IsValid() ? target.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) : null;
			if ( theirs.IsValid() && build.Bodies.Contains( theirs ) ) continue;

			if ( theirs is not null ) passed.Remove( theirs );
			child.Destroy();
		}

		var bounds = part.GetBounds();
		foreach ( var found in part.Scene.FindInPhysics( new Sphere( bounds.Center, bounds.Size.Length * 0.5f + KestrelPartMount.Reach ) ) )
		{
			var other = found.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors );
			if ( !other.IsValid() || other == body || !build.Bodies.Contains( other ) || neighbours.Contains( other ) || !passed.Add( other ) ) continue;

			var go = new GameObject( part, true, "part_nocollide" );
			go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			go.Tags.Add( "constraint" );
			go.AddComponent<PhysicsFilter>().Body = other.GameObject;
		}
	}
}

/// <summary>One part in the round.</summary>
public sealed class KestrelPartTurn
{
	public Component Owner;
	public KestrelPartFollow Follow;
	/// <summary>What it weighs while welded; 0 keeps its own mass.</summary>
	public float Mass;
}

/// <summary>
/// Every mounted part, visited a share at a time from one call a tick: all of them within
/// <see cref="Ticks"/> ticks, and never more than <see cref="Most"/> in one.
/// </summary>
public sealed class KestrelPartTurns
{
	/// <summary>Ticks for one round, a fifth of a second at 50 a second.</summary>
	public const int Ticks = 10;
	public const int Most = 256;

	static readonly KestrelPartTurns shared = new();

	/// <summary>The host's own round.</summary>
	public static KestrelPartTurns Shared() => shared;

	readonly List<KestrelPartTurn> parts = new();
	readonly Dictionary<Component, int> places = new();
	readonly KestrelPartBuilds builds = new();
	int next;

	public int Count => parts.Count;

	public void Add( Component owner, KestrelPartFollow follow, float mass )
	{
		if ( owner is null || places.ContainsKey( owner ) ) return;

		places[owner] = parts.Count;
		parts.Add( new KestrelPartTurn { Owner = owner, Follow = follow, Mass = mass } );
	}

	public void Remove( Component owner )
	{
		if ( owner is null || !places.TryGetValue( owner, out var place ) ) return;

		places.Remove( owner );
		var last = parts[parts.Count - 1];
		parts.RemoveAt( parts.Count - 1 );
		if ( place == parts.Count ) return;
		parts[place] = last;
		places[last.Owner] = place;
	}

	/// <summary>Visits this tick's share and returns how many that was.</summary>
	public int Step()
	{
		var share = Math.Min( Most, (parts.Count + Ticks - 1) / Ticks );
		for ( var i = 0; i < share && parts.Count > 0; i++ )
		{
			if ( next >= parts.Count ) next = 0;
			var turn = parts[next];
			if ( !turn.Owner.IsValid() )
			{
				Remove( turn.Owner );
				continue;
			}

			next++;
			turn.Follow.Step( turn.Owner.GameObject, turn.Mass, builds );
		}
		return share;
	}
}

/// <summary>
/// Steps the shared round from one hidden, unsaved object, where nothing else does. Host only.
/// </summary>
public sealed class KestrelPartRunner : Component
{
	protected override void OnFixedUpdate()
	{
		if ( Networking.IsHost ) KestrelPartTurns.Shared().Step();
	}

	public static void Ensure( Scene scene )
	{
		if ( scene is null || scene.GetAll<KestrelPartRunner>().Any() ) return;

		var go = new GameObject( true, "turret_parts" );
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		go.NetworkMode = NetworkMode.Never;
		go.AddComponent<KestrelPartRunner>();
	}
}
