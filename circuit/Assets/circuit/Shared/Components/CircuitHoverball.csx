/// <summary>
/// Physics: while it is on, holds the prop it's welded to (or itself), with everything joined to it, at a target
/// height against gravity, like a spring that doesn't bounce. The target starts where it was when it turned on and
/// moves at Speed (within the policy's MaxHoverSpeed), never far ahead of a build that can't follow; the push stays
/// within MaxAcceleration. On, ZVelocity and TargetZ are also Sandbox signal ports.
/// </summary>
[Title( "#circuit.component.hoverball" ), Icon( "flight" )]
public sealed class CircuitHoverball : CircuitForcePart
{
	float strength = 5;
	float speed = 100;
	bool wasOn;
	readonly CircuitHoverHold hold = new();
	// Where it switched on, and the climb its own inputs ask for.
	double start;
	double asked;
	// How many balls shared the build when it learned its load.
	int sharers;
	bool carried;
	// The other balls on the build, and the walk they were found in.
	readonly List<CircuitHoverball> others = new();
	CircuitAssembly found;
	double age;
	double raised;

	/// <summary>
	/// How far the target is above where it switched on. Saved, so Offset still counts from there after a load.
	/// </summary>
	[Property, Hide]
	public double Raised
	{
		get => raised;
		set { if ( MayEditSettings( Rpc.Caller ) ) raised = double.IsFinite( value ) ? value : 0; }
	}

	protected override void OnFresh() => strength = 10;

	public override bool SharesLift => wasOn;

	/// <summary>How fast Up and Down move the height, in units per second.</summary>
	[Property, ClientEditable, Title( "#circuit.setting.move_speed" ), Range( 1, 1000 )]
	public float Speed
	{
		get => speed;
		set { if ( MayEditSettings( Rpc.Caller ) ) speed = Clean( value, 1, 1000, 100 ); }
	}

	bool ownToggleOn;
	/// <summary>Whether a press on On switches it on and the next one off, instead of holding.</summary>
	[Property, ClientEditable, Title( "#circuit.setting.toggle" )]
	public bool ToggleOn
	{
		get => ownToggleOn;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			ownToggleOn = value;
			Stir();
		}
	}

	readonly CircuitSwitch power = new();

	/// <summary>
	/// How stiffly it holds the height (1–20).
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.hold_stiffness" ), Range( 1, 20 )]
	public float Strength
	{
		get => strength;
		set { if ( MayEditSettings( Rpc.Caller ) ) strength = Clean( value, 1, 20, 5 ); }
	}

	/// <summary>
	/// Holds the height while on, as a stock Sandbox signal input.
	/// </summary>
	[SignalInput]
	public bool On { get => Bool( "On" ); set => Receive( "On", value ); }

	/// <summary>
	/// How fast the target height moves, as a stock Sandbox signal input.
	/// </summary>
	[SignalInput]
	public float ZVelocity { get => (float)Number( "ZVelocity" ); set => Receive( "ZVelocity", value ); }

	/// <summary>
	/// The target height, as a stock Sandbox signal output.
	/// </summary>
	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Analog]
	public SignalOutput TargetZ { get; set; } = new();

	/// <summary>
	/// The height it holds now.
	/// </summary>
	public double Target => hold.Target;

	/// <summary>
	/// The force applied last tick. Host only.
	/// </summary>
	public Vector3 LastForce { get; set; }

	public override bool Thinks => true;

	/// <summary>Says what it waits for while nothing switches it on.</summary>
	public override string Describe() =>
		(WireInto( "On" ) is null && !Wants() ? "Wire On to hover | " : "") + base.Describe();

	protected override void DefinePorts( CircuitPorts ports )
	{
		ports.Input( "On", CircuitType.Bool );
		ports.Input( "ZVelocity", CircuitType.Number );
		ports.Input( "Up", CircuitType.Bool );
		ports.Input( "Down", CircuitType.Bool );
		ports.Input( "Height", CircuitType.Number );
		ports.Setting( "Speed", CircuitType.Number );
		ports.Output( "TargetZ", CircuitType.Number, native: true );
		ports.Output( "Z", CircuitType.Number );
		ports.Output( "Active", CircuitType.Bool );
		ports.Setting( "Strength", CircuitType.Number );
		ports.Input( "Climb", CircuitType.Number );
		ports.Input( "Offset", CircuitType.Number );
	}

	// With On unwired, wiring anything that sets or moves the height is enough to switch it on. On an old ball
	// ZVelocity isn't.
	bool Wants() => IsWired( "On" ) || Bool( "On" )
		? power.Read( Bool( "On" ), ToggleOn )
		: IsWired( "Up" ) || IsWired( "Down" ) || IsWired( "Height" ) || IsWired( "Climb" ) || IsWired( "Offset" )
			|| (NewPush && IsWired( "ZVelocity" )) || power.Read( false, ToggleOn );

	protected override SignalOutput NativeOutput( string id ) => id == "TargetZ" ? TargetZ : null;

	protected override void Evaluate() => Arm();

	protected override void Think( float delta )
	{
		if ( !float.IsFinite( delta ) || delta < 0 ) delta = 0;
		if ( !Stirred() && !wasOn && Resting() )
		{
			age += delta;
			if ( age > 2 ) raised = 0;
			Set( "Z", Height() );
			HoldIdle();
			return;
		}
		Arm();
		var body = CircuitPhysics.Body( this );
		if ( !wasOn )
		{
			// Switched on but not allowed to push, it goes on asking every tick.
			Rest( !Wants() );
			// After a load the wires take a moment to switch it on again.
			age += delta;
			if ( age > 2 ) raised = 0;
			LastForce = Vector3.Zero;
			Set( "Z", Height() );
			ShowPush( Vector3.Zero, Vector3.Up * (float)Weight( body ) );
			return;
		}

		var frozen = body.IsValid() && !body.MotionEnabled;
		carried = !frozen && NewPush && InHand( body );
		if ( (frozen || carried) && (NewPush || !IsWired( "Height" )) )
		{
			hold.Start( Height() );
			asked = 0;
		}
		else Move( delta );

		raised = hold.Target - start;
		Set( "TargetZ", hold.Target );
		if ( frozen )
		{
			LastForce = Vector3.Zero;
			Set( "Z", Height() );
			ShowPush( Vector3.Zero, Vector3.Up * (float)Weight( body ) );
			return;
		}

		Gather();
	}

	/// <summary>
	/// Starts holding at the current height when it turns on.
	/// </summary>
	void Arm()
	{
		var body = CircuitPhysics.Body( this );
		var on = Wants() && (!body.IsValid() || CircuitMechanism.Allowed( this, body.GameObject ));
		if ( !on )
		{
			LastForce = Vector3.Zero;
			if ( wasOn )
			{
				raised = 0;
				asked = 0;
			}
		}
		else if ( !wasOn )
		{
			hold.Start( Height() );
			asked = 0;
			start = hold.Target - raised;
			Set( "TargetZ", hold.Target );
		}

		wasOn = on;
		Set( "Active", on );
	}

	double Stiffness() => Clean( SettingNumber( "Strength", Strength ), 1, 20, 5 );

	// What holds a body up against the map's gravity.
	double Weight( Rigidbody body )
	{
		var gravity = -(double)CircuitPhysics.Gravity( Scene ).z;
		return !body.IsValid() ? gravity : body.Gravity ? gravity * body.GravityScale : 0;
	}

	/// <summary>
	/// Moves the target for this tick. Height comes first, then Offset, then everything that climbs.
	/// </summary>
	void Move( float delta )
	{
		var max = Math.Max( 0, CircuitHost.Limits().MaxHoverSpeed );
		var set = SettingNumber( "Speed", (double)Speed );
		// An old ball takes a negative Speed as its size.
		var step = double.IsFinite( set ) ? Math.Clamp( NewPush ? set : Math.Abs( set ), 0, max ) : 0;
		var climb = Number( "ZVelocity" ) + (Bool( "Up" ) ? step : 0) - (Bool( "Down" ) ? step : 0)
			+ Math.Clamp( Number( "Climb" ), -1, 1 ) * step;
		climb = double.IsFinite( climb ) ? Math.Clamp( climb, -max, max ) : 0;

		var toHeight = IsWired( "Height" ) && double.IsFinite( Number( "Height" ) );
		var toOffset = !toHeight && IsWired( "Offset" ) && double.IsFinite( Number( "Offset" ) );
		if ( toHeight || toOffset )
		{
			var goal = toHeight ? Number( "Height" ) : start + Number( "Offset" );
			var pace = toHeight && !NewPush ? max : step;
			climb = 0;
			if ( Math.Abs( goal - hold.Target ) < 0.001 ) hold.Target = goal;
			else if ( delta > 0 ) climb = Math.Clamp( (goal - hold.Target) / delta, -pace, pace );
		}

		asked = climb;
		// A ball with nothing to do goes along with the others on its build, or they would pull against each other.
		if ( climb == 0 && NewPush && !toHeight && !toOffset ) climb = Others();

		// Each ball's share is capped on its own.
		var strongest = (double)CircuitHost.Limits().MaxAcceleration * Math.Max( 1, sharers );
		hold.Move( climb, Height(), Stiffness(), CircuitPhysics.Gravity( Scene ).z, delta, NewPush, strongest );
	}

	// The fastest climb asked of another ball on the build.
	double Others()
	{
		// The build is walked again a few times a second, and the balls on it are looked up only then.
		var build = CircuitPhysics.Joined( this, CircuitPhysics.Body( this ) );
		if ( build != found )
		{
			found = build;
			others.Clear();
			foreach ( var member in build.Members )
				if ( member.IsValid() ) others.AddRange( member.GameObject.Components.GetAll<CircuitHoverball>( FindMode.EverythingInSelf ) );
		}

		var most = 0.0;
		foreach ( var ball in others )
			if ( ball.IsValid() && ball != this && ball.wasOn && Math.Abs( ball.asked ) > Math.Abs( most ) ) most = ball.asked;
		return most;
	}

	// Whether a physgun has hold of the build.
	bool InHand( Rigidbody body )
	{
		foreach ( var gun in Scene.GetAllComponents<Physgun>() )
		{
			if ( !gun.IsValid() || !gun.Active ) continue;
			var grab = gun._state;
			if ( !grab.Active && !grab.Pulling || !grab.IsValid() ) continue;
			if ( CircuitPhysics.Joined( this, body ).Members.Contains( grab.Body ) ) return true;
		}

		return false;
	}

	/// <summary>
	/// Pushes towards the target height for this tick, at once. Host only.
	/// </summary>
	public void Hold()
	{
		Gather();
		CircuitPhysics.ApplyPushes();
	}

	/// <summary>
	/// Adds this ball's push to what the build gets this tick. Everything welded or jointed to
	/// the prop is lifted with the same acceleration, so a load doesn't make it sink and the push
	/// doesn't strain the welds; hoverballs on one build share the weight.
	/// </summary>
	void Gather()
	{
		var body = CircuitPhysics.Body( this );
		var z = Height();
		Set( "Z", z );
		LastForce = Vector3.Zero;
		if ( !Networking.IsHost || !wasOn || !body.IsValid() || !CircuitMechanism.Allowed( this, body.GameObject ) ) return;

		var build = CircuitMechanism.Build( this, body );
		// A ball with no body of its own holds its prop without being one of them.
		var sharing = Math.Max( 1, build.Lifting + (build.Members.Any( x => x.IsValid() && x.GameObject == GameObject ) ? 0 : 1) );
		if ( sharing != sharers ) hold.Load = 0;
		sharers = sharing;

		// Height and speed at the same point.
		var moving = (double)body.GetVelocityAtPoint( body.WorldPosition ).z;
		// In the hand it only carries its weight.
		var spring = carried ? 0 : hold.Spring( z, moving, Stiffness() );
		var gravity = -(double)CircuitPhysics.Gravity( Scene ).z;
		LastForce = CircuitPhysics.AddPush( build, Vector3.Up * (float)((gravity + spring) / sharing) ) * build.Mass;
		// Only a body with a gravity of its own needs a push of its own.
		foreach ( var part in build.Bodies )
			if ( !part.Gravity || part.GravityScale != 1 )
				LastForce += CircuitPhysics.Push( part, Vector3.Up * (float)((Weight( part ) - gravity) / sharing) );

		ShowPush( CircuitPhysics.Cap( Vector3.Up * (float)((Weight( body ) + spring) / sharing) ), Vector3.Zero );
	}

	double Height()
	{
		var body = CircuitPhysics.Body( this );
		return body is null ? WorldPosition.z : body.WorldPosition.z;
	}
}
