/// <summary>Shared selection rules for the linking tool and the host.</summary>
public static class CircuitMechanism
{
	public const int Limit = 16;

	// While the host lets every part think, one after the other, hundreds on one build ask the same question. The
	// answer for one owner and one prop is kept for that pass only, and dropped as soon as an output changes in it:
	// that is the one moment other code runs in between. The next tick asks again.
	static readonly CircuitPass pass = new();

	/// <summary>The parts start thinking. <see cref="End"/> always follows.</summary>
	public static void Begin()
	{
		pass.Rights.Clear();
		pass.Running = true;
	}

	/// <summary>The parts have thought: every question is asked anew.</summary>
	public static void End()
	{
		pass.Running = false;
		pass.Rights.Clear();
	}

	/// <summary>Drops what this pass has kept.</summary>
	public static void Forget()
	{
		if ( pass.Rights.Count > 0 ) pass.Rights.Clear();
	}

	/// <summary>Whether the part may push or drive <paramref name="end"/>.</summary>
	public static bool Allowed( CircuitComponent controller, GameObject end )
	{
		if ( !end.IsValid() || end.Scene != controller.Scene ) return false;
		var owner = controller.Owner;
		if ( !pass.Running || owner is null ) return Judge( controller, owner, end );
		if ( pass.Rights.TryGetValue( end, out var known ) && known.Owner == owner.Id ) return known.May;

		var may = Judge( controller, owner, end );
		pass.Rights[end] = new CircuitRight { Owner = owner.Id, May = may };
		return may;
	}

	/// <summary><see cref="CircuitPhysics.Joined"/>, looked up once a pass for the parts of one owner on one prop.
	/// Ask <see cref="Allowed"/> first.</summary>
	public static CircuitAssembly Build( CircuitComponent controller, Rigidbody body )
	{
		if ( !pass.Running || !body.MotionEnabled || !pass.Rights.TryGetValue( body.GameObject, out var known ) ||
			controller.Owner is not { } owner || known.Owner != owner.Id ) return CircuitPhysics.Joined( controller, body );
		if ( known.Build is null || known.Body != body )
		{
			known.Build = CircuitPhysics.Joined( controller, body );
			known.Body = body;
		}
		return known.Build;
	}

	static bool Judge( CircuitComponent controller, Connection owner, GameObject end )
	{
		if ( end.Tags.Has( "player" ) || end.Root.Tags.Has( "player" ) || OwnableExtensions.FindPlayer( end ) is not null ) return false;
		if ( owner is null && controller.GameObject.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) return false;
		if ( owner is not null && !Connection.All.Any( c => c.Id == owner.Id ) ) return false;
		return CircuitPhysics.MayTouch( controller, end );
	}

	public static Component Pick( CircuitComponent controller, GameObject root, Vector3 at )
	{
		if ( !controller.IsValid() || !root.IsValid() || controller.Scene != root.Scene || !CircuitPlacement.IsFinite( at ) ) return null;
		if ( controller is CircuitServo servo )
			return root.Components.GetAll<HingeJoint>( FindMode.EverythingInSelfAndDescendants )
				.Where( x => servo.Eligible( x ) ).OrderBy( x => x.WorldPosition.Distance( at ) ).FirstOrDefault();
		if ( controller is CircuitHydraulicController hydraulic )
			return root.Components.GetAll<LengthConstraintEntity>( FindMode.EverythingInSelfAndDescendants )
				.Where( x => hydraulic.Eligible( x ) ).OrderBy( x => x.WorldPosition.Distance( at ) ).FirstOrDefault();
		return null;
	}

	// Resolve the current nearest eligible mechanism, never a fallback sibling.
	public static Component PickExpected( CircuitComponent controller, GameObject root, Vector3 at, Guid expected )
	{
		if ( expected == Guid.Empty || !controller.IsValid() || !controller.Active ||
			controller.GameObject.IsDestroyed || !root.IsValid() || root.IsDestroyed ) return null;
		var pick = Pick( controller, root, at );
		return pick.IsValid() && !pick.GameObject.IsDestroyed && pick.Id == expected ? pick : null;
	}

	public static void Refresh( CircuitComponent controller )
	{
		if ( Networking.IsHost && controller.GameObject.Network.Active ) controller.GameObject.Network.Refresh( controller );
	}
}

/// <summary>What <see cref="CircuitMechanism"/> keeps while the parts think.</summary>
public sealed class CircuitPass
{
	public bool Running { get; set; }
	public Dictionary<GameObject, CircuitRight> Rights { get; set; } = new();
}

/// <summary>Whether one owner's parts may push one prop, and the build it is part of, in this pass.</summary>
public sealed class CircuitRight
{
	public Guid Owner { get; set; }
	public bool May { get; set; }
	public Rigidbody Body { get; set; }
	public CircuitAssembly Build { get; set; }
}
