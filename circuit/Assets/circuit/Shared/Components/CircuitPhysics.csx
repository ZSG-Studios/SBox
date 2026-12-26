/// <summary>
/// What physics components share: the object a component is welded to, the body it pushes,
/// the beam it traces out of its face, and pushing with the policy's cap. Host side.
/// </summary>
public static class CircuitPhysics
{
	/// <summary>
	/// The object <paramref name="component"/>'s weld (its FixedJoint) holds it to, or null.
	/// </summary>
	public static GameObject Welded( Component component )
	{
		if ( !component.IsValid() ) return null;

		var joint = component.GameObject.Components.Get<FixedJoint>( FindMode.EverythingInSelf );
		return joint is not null && joint.Body.IsValid() ? joint.Body : null;
	}

	/// <summary>
	/// The body a component pushes: the prop it's welded to, else its own.
	/// </summary>
	public static Rigidbody Body( Component component )
	{
		if ( !component.IsValid() ) return null;

		var welded = Welded( component );
		var body = welded.IsValid() ? welded.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) : null;
		return body ?? component.GameObject.Components.Get<Rigidbody>( FindMode.EverythingInSelf );
	}

	/// <summary>
	/// Traces <paramref name="length"/> units straight out of <paramref name="component"/>'s face
	/// (its forward), ignoring the component itself.
	/// </summary>
	public static SceneTraceResult Beam( Component component, float length )
	{
		var start = component.WorldPosition;
		var end = start + component.WorldRotation.Forward * length;
		return component.Scene.Trace.Ray( start, end ).IgnoreGameObjectHierarchy( component.GameObject ).Run();
	}

	/// <summary>
	/// <paramref name="acceleration"/> with its length capped at the policy's MaxAcceleration
	/// (zero when it isn't a real vector).
	/// </summary>
	public static Vector3 Cap( Vector3 acceleration )
	{
		if ( !CircuitPlacement.IsFinite( acceleration ) ) return Vector3.Zero;

		var max = CircuitHost.Limits().MaxAcceleration;
		return acceleration.Length > max ? acceleration.Normal * max : acceleration;
	}

	/// <summary>
	/// A length clamped to 0…the policy's MaxRange (0 when it isn't a real number).
	/// </summary>
	public static float Range( float length ) => float.IsFinite( length ) ? Math.Clamp( length, 0, CircuitHost.Limits().MaxRange ) : 0;

	/// <summary>
	/// Pushes <paramref name="body"/> with <paramref name="acceleration"/> (capped) for this tick, as
	/// a force of acceleration × mass. Returns the force applied.
	/// </summary>
	public static Vector3 Push( Rigidbody body, Vector3 acceleration )
	{
		if ( !body.IsValid() ) return Vector3.Zero;

		var force = Cap( acceleration ) * body.Mass;
		if ( force.IsNearZeroLength ) return Vector3.Zero;

		body.ApplyForce( force );
		return force;
	}

	/// <summary>The most bodies one build is walked to. Past it the parts go by the bodies found.</summary>
	public const int MaxJoined = 256;

	static readonly CircuitBuilds builds = new();
	// Build protection's two answers: what a push may do, and what a weld or plug may do, which is stricter.
	static readonly CircuitShares forces = new( "buildkit.safeguard.v1.force" );
	static readonly CircuitShares joins = new( "buildkit.safeguard.v1.join" );

	/// <summary>
	/// Everything joined to <paramref name="start"/> that moves, itself included: the one walk every force
	/// part uses. Springs and ropes don't count, nor do players, and the walk stops at a body
	/// <paramref name="component"/> may not touch. Shared by the parts of one owner on the build.
	/// </summary>
	public static CircuitAssembly Joined( CircuitComponent component, Rigidbody start )
	{
		return builds.Of( component, start );
	}

	/// <summary>Walks every build again at the next call. For tests, where time stands still.</summary>
	public static void Forget() => builds.Forget();

	/// <summary>
	/// Gives every moving body of <paramref name="assembly"/> the same <paramref name="acceleration"/>
	/// (capped) for this tick. Returns that acceleration, or zero when nothing was pushed.
	/// </summary>
	public static Vector3 PushAll( CircuitAssembly assembly, Vector3 acceleration )
	{
		var each = Cap( acceleration );
		if ( each.IsNearZeroLength || assembly.Bodies.Count == 0 ) return Vector3.Zero;

		foreach ( var body in assembly.Bodies ) Push( body, each );
		return each;
	}

	/// <summary>
	/// <see cref="PushAll"/> for a part that pushes every tick: the accelerations of all of them on one
	/// build add up, and <see cref="ApplyPushes"/> then pushes each body once. Each is capped on its own,
	/// so two still push twice as hard. Returns this one's share.
	/// </summary>
	public static Vector3 AddPush( CircuitAssembly assembly, Vector3 acceleration )
	{
		return builds.Add( assembly, acceleration );
	}

	/// <summary>Applies what <see cref="AddPush"/> gathered. After the parts have thought. Returns the bodies pushed.</summary>
	public static int ApplyPushes() => builds.Apply();

	/// <summary>The map's gravity, as an acceleration. Sandbox's is 850 down by default.</summary>
	public static Vector3 Gravity( Scene scene ) => scene.PhysicsWorld.Gravity;

	/// <summary>
	/// Joins <paramref name="anchor"/> to <paramref name="target"/> with a weld (else a no-collide)
	/// held by a new child of the anchor, which isn't saved or networked: whoever made it rebuilds
	/// it. Returns that child; destroy it to undo the join. Host only.
	/// </summary>
	public static GameObject Join( GameObject anchor, GameObject target, bool weld )
	{
		var go = new GameObject( anchor, true, weld ? "circuit_weld" : "circuit_nocollide" );
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		go.Tags.Add( "constraint" );

		if ( weld )
		{
			var joint = go.AddComponent<FixedJoint>();
			joint.Attachment = Joint.AttachmentMode.Auto;
			joint.Body = target;
			joint.EnableCollision = false;
			joint.AngularFrequency = 0;
			joint.LinearFrequency = 0;
		}
		else
		{
			go.AddComponent<PhysicsFilter>().Body = target;
		}

		return go;
	}

	/// <summary>
	/// Destroys a join made by <see cref="Join"/>, if it's still there. Returns null, for clearing the field holding it.
	/// </summary>
	public static GameObject Drop( GameObject join )
	{
		if ( join.IsValid() ) join.Destroy();
		return null;
	}

	/// <summary>
	/// Whether <paramref name="component"/> may act on <paramref name="target"/> (weld, no-collide,
	/// push or plug into it): it belongs to nobody and isn't a player, or the component's owner has
	/// access to it. So a latch can't grab, a forcer can't push and a socket can't take another
	/// player's props, or another player. Sandbox lets anyone handle a prop while its prop protection is
	/// off, so on the host build protection is asked about another player's prop too, without a notice.
	/// </summary>
	public static bool MayTouch( CircuitComponent component, GameObject target )
	{
		if ( !component.IsValid() || !target.IsValid() ) return false;

		var ownable = target.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors );
		var player = OwnableExtensions.FindPlayer( target );
		if ( !ownable.IsValid() && player is null ) return true;
		if ( !OwnableExtensions.HasAccess( target, component.Owner ) ) return false;

		// A player's own props are never asked about. One whose owner has left still is.
		if ( player is not null || !Networking.IsHost || component.Owner is not { } mine || ownable.Owner == mine ) return true;
		return forces.Allows( mine, target.Root ) ?? true;
	}

	/// <summary>
	/// The player a filter is asked about for <paramref name="target"/>: itself when it is a player,
	/// else its owner's player; null when it belongs to nobody, which no filter lets through.
	/// </summary>
	public static GameObject Whose( GameObject target )
	{
		if ( !target.IsValid() ) return null;

		var player = OwnableExtensions.FindPlayer( target );
		if ( player is not null ) return player.GameObject;

		var owner = target.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors )?.Owner;
		return owner is null ? null : Player.FindForConnection( owner )?.GameObject;
	}

	/// <summary>
	/// Whether <paramref name="component"/> may take <paramref name="target"/> as a plug: it may touch it, and on
	/// another player's prop build protection allows a join.
	/// </summary>
	public static bool MayPlug( CircuitComponent component, GameObject target )
	{
		if ( !MayTouch( component, target ) ) return false;
		var ownable = target.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors );
		if ( !Networking.IsHost || !ownable.IsValid() || component.Owner is not { } mine || ownable.Owner == mine ) return true;
		return joins.Allows( mine, target.Root ) ?? true;
	}

	/// <summary>
	/// Whether <paramref name="component"/> may weld or no-collide <paramref name="target"/>: it may touch it
	/// (see <see cref="MayTouch"/>) and its owner's tool gun may select it, which build protection answers.
	/// A join makes the two one build. A part that never had an owner is asked nothing more.
	/// </summary>
	public static bool MayJoin( CircuitComponent component, GameObject target )
	{
		if ( !MayTouch( component, target ) ) return false;
		if ( component.Owner is { } owner )
		{
			// On a protected prop a refused Tool Gun question sends a notice, each time a latch asks. So the silent
			// question goes first, and fresh: after a weld made within the half second a kept yes could be stale.
			// After a yes the Tool Gun is asked too, for every other addon's say.
			try { if ( target.Root.Tags.Has( "safeguard_guard" ) && joins.Ask( owner, target.Root ) == false ) return false; }
			catch ( Exception ) { return false; }
			return CircuitToolSelect.Allows( owner, target );
		}
		return !component.GameObject.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors ).IsValid();
	}
}

/// <summary>
/// A part's On button: held, or in toggle mode flipped by each new press. Not saved, so a loaded or
/// copied toggle starts off.
/// </summary>
public sealed class CircuitSwitch
{
	bool held;
	bool latched;

	/// <summary>Takes the On input's level now and says whether the part is on.</summary>
	public bool Read( bool input, bool toggle )
	{
		// Held, the latch follows the button, so turning Toggle on keeps what the part was doing.
		if ( !toggle ) latched = input;
		else if ( input && !held ) latched = !latched;
		held = input;
		return latched;
	}
}

/// <summary>The builds walked lately, each under every member.</summary>
public sealed class CircuitBuilds
{
	// The members are walked again this often, and sooner when one is gone or gains or loses a joint.
	const double Fresh = 0.25;

	readonly Dictionary<Rigidbody, List<CircuitAssembly>> known = new();
	double forgetAt;
	int walked;
	int shared;

	// The builds holding a push for this tick. Apart from `known`, which may drop one before it is applied.
	readonly List<CircuitAssembly> pushed = new();

	public void Forget() => known.Clear();

	public Vector3 Add( CircuitAssembly assembly, Vector3 acceleration )
	{
		var each = CircuitPhysics.Cap( acceleration );
		if ( each.IsNearZeroLength || assembly.Bodies.Count == 0 ) return Vector3.Zero;

		if ( !assembly.Queued )
		{
			assembly.Queued = true;
			pushed.Add( assembly );
		}
		assembly.Sum += each;
		return each;
	}

	public int Apply()
	{
		var count = 0;
		foreach ( var assembly in pushed )
		{
			foreach ( var body in assembly.Members )
			{
				if ( !body.IsValid() || !body.MotionEnabled || assembly.Sum.IsNearZeroLength ) continue;
				body.ApplyForce( assembly.Sum * body.Mass );
				count++;
			}
			assembly.Sum = Vector3.Zero;
			assembly.Queued = false;
		}
		pushed.Clear();
		return count;
	}

	public CircuitAssembly Of( CircuitComponent component, Rigidbody start )
	{
		var now = Time.NowDouble;
		// A share was given or taken back: every walk is made again.
		var revision = CircuitShares.Revision();
		if ( revision != shared )
		{
			shared = revision;
			known.Clear();
		}
		if ( now > forgetAt )
		{
			known.Clear();
			forgetAt = now + 10;
		}

		if ( !component.IsValid() || !start.IsValid() ) return new CircuitAssembly();

		var owner = component.Owner?.Id ?? Guid.Empty;
		if ( !known.TryGetValue( start, out var here ) ) known[start] = here = new List<CircuitAssembly>();
		// From a frozen body nothing is to be pushed, so that walk is its own.
		var anchor = start.MotionEnabled ? null : start;
		var found = here.FirstOrDefault( x => x.Owner == owner && x.Anchor == anchor );
		if ( found is not null && found.Holds( now ) ) return found;

		// A few ticks apart, so builds placed together aren't all walked on one tick.
		found = new CircuitAssembly { Owner = owner, Anchor = anchor, Until = now + Fresh + (walked++ % 8) * 0.0125 };
		found.Walk( component, start );
		here.RemoveAll( x => x.Owner == owner );
		// A walk from a frozen body reaches what only hangs on it, so the others walk for themselves.
		foreach ( var member in start.MotionEnabled ? found.Members : new List<Rigidbody> { start } )
		{
			if ( !known.TryGetValue( member, out var list ) ) known[member] = list = new List<CircuitAssembly>();
			list.RemoveAll( x => x.Owner == owner );
			list.Add( found );
		}

		found.Holds( now );
		return found;
	}
}

/// <summary>
/// One of build protection's answers about one player's parts and another's build, kept for half a second so a part
/// may ask every tick. Safeguard publishes the question, which sends no notice, and a number it raises when a share is
/// given or taken back.
/// </summary>
public sealed class CircuitShares
{
	const double Fresh = 0.5;

	readonly string question;
	readonly Dictionary<Guid, Dictionary<GameObject, bool>> answers = new();
	double until;
	int revision;

	public CircuitShares( string question ) => this.question = question;

	public static int Revision() => Game.Scripting.Globals.Get<int>( "buildkit.safeguard.v1.sharing", 0 );

	/// <summary>Null when nobody publishes the question.</summary>
	public bool? Allows( Connection caller, GameObject root )
	{
		var now = Time.NowDouble;
		var latest = Revision();
		if ( now > until || latest != revision )
		{
			answers.Clear();
			until = now + Fresh;
			revision = latest;
		}

		if ( !answers.TryGetValue( caller.Id, out var here ) ) answers[caller.Id] = here = new Dictionary<GameObject, bool>();
		if ( here.TryGetValue( root, out var known ) ) return known;

		// One that can't be answered refuses, and is asked again next time.
		try
		{
			var answer = Ask( caller, root );
			if ( answer is { } given ) here[root] = given;
			return answer;
		}
		catch ( Exception ) { return false; }
	}

	/// <summary>Asked now, past what is kept. Null when nobody publishes the question. Throws when it can't be answered.</summary>
	public bool? Ask( Connection caller, GameObject root )
	{
		// Fetched each time: a script reload replaces it.
		var ask = Game.Scripting.Globals.Get<System.Func<Connection, GameObject, bool>>( question, null );
		if ( ask is null ) return null;
		return ask( caller, root );
	}
}

/// <summary>A joined build as <see cref="CircuitPhysics.Joined"/> found it.</summary>
public sealed class CircuitAssembly
{
	/// <summary>Every body of the walk.</summary>
	public List<Rigidbody> Members { get; set; } = new();

	/// <summary>The members that move this tick.</summary>
	public List<Rigidbody> Bodies { get; set; } = new();

	/// <summary>Their mass together.</summary>
	public float Mass { get; set; }

	/// <summary>How many parts on them share lifting the build (hoverballs that are on).</summary>
	public int Lifting { get; set; }

	public Guid Owner { get; set; }
	public double Until { get; set; }

	/// <summary>The frozen body the walk started at, or null. Then no body of it is pushed.</summary>
	public Rigidbody Anchor { get; set; }

	/// <summary>The accelerations added up for this tick, and whether it waits to be applied.</summary>
	public Vector3 Sum { get; set; }
	public bool Queued { get; set; }

	List<int> joints = new();
	List<CircuitComponent> parts = new();
	double read = -1;

	public void Walk( CircuitComponent component, Rigidbody start )
	{
		if ( !May( component, start ) ) return;

		var seen = new HashSet<Rigidbody> { start };
		// Mounted parts weigh next to nothing and each prop may carry hundreds, so they are taken after
		// the bodies that carry the mass: at the limit it is parts that are left out.
		var waiting = new List<Rigidbody>();
		var next = 0;
		Members.Add( start );
		for ( var i = 0; ; i++ )
		{
			if ( i >= Members.Count )
			{
				if ( next >= waiting.Count || Members.Count >= CircuitPhysics.MaxJoined ) break;
				Members.Add( waiting[next++] );
			}

			var count = 0;
			foreach ( var joint in Members[i].Joints )
			{
				count++;
				if ( !joint.IsValid() || joint is SpringJoint ) continue;
				for ( var end = 0; end < 2; end++ )
				{
					var go = end == 0 ? joint.Object1 : joint.Object2;
					var other = go.IsValid() ? go.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) : null;
					if ( !other.IsValid() || !other.MotionEnabled || !seen.Add( other ) || !May( component, other ) ) continue;
					if ( other.GameObject.Components.Get<CircuitComponent>( FindMode.EverythingInSelf ) is { } light && light.MountedMass > 0 ) waiting.Add( other );
					else if ( Members.Count < CircuitPhysics.MaxJoined ) Members.Add( other );
				}
			}
			joints.Add( count );
			parts.AddRange( Members[i].GameObject.Components.GetAll<CircuitComponent>( FindMode.EverythingInSelf ) );
		}
	}

	static bool May( CircuitComponent component, Rigidbody body )
	{
		var go = body.GameObject;
		return !go.Root.Tags.Has( "player" ) && OwnableExtensions.FindPlayer( go ) is null && CircuitPhysics.MayTouch( component, go );
	}

	/// <summary>Reads this tick's moving bodies, mass and lifting parts, once. False when it must be walked again.</summary>
	public bool Holds( double now )
	{
		if ( now > Until ) return false;
		if ( now == read ) return true;

		Bodies.Clear();
		Mass = 0;
		for ( var i = 0; i < Members.Count; i++ )
		{
			var body = Members[i];
			if ( !body.IsValid() || body.Joints.Count() != joints[i] ) return false;
			// What only hangs on a frozen start stays a member, so a beam or a ball still knows it as its build.
			if ( !body.MotionEnabled || Anchor is not null ) continue;
			Bodies.Add( body );
			Mass += body.Mass;
		}

		Lifting = parts.Count( x => x.IsValid() && x.SharesLift );
		read = now;
		return true;
	}
}
