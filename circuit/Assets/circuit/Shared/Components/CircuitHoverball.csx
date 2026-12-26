/// <summary>
/// Physics: while it is on, holds the prop it's welded to (or itself), with everything joined to it, at a target
/// height against gravity, like a spring that doesn't bounce. The target starts where it was when it turned on and
/// moves at Speed (within the policy's MaxHoverSpeed), never far ahead of a build that can't follow; the push stays
/// within MaxAcceleration. On, ZVelocity and TargetZ are also Sandbox signal ports.
/// </summary>
[Title( "#circuit.component.hoverball" ), Icon( "flight" )]
public sealed class CircuitHoverball : CircuitForcePart
{
	// A new ball's correction for a load adds up to this many units of stretched spring, and at most the map's gravity.
	const double MaxLoadStretch = 20;

	float strength = 5;
	float speed = 100;
	bool wasOn;
	double target;
	// Where it switched on, how fast the target really moved this tick, and the climb its own inputs ask for.
	double start;
	double rate;
	double asked;
	// The push it has learned a load needs, and how many balls shared the build then.
	double load;
	int sharers;
	bool blocked;
	bool carried;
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
	public bool ToggleOn { get => ownToggleOn; set { if ( MayEditSettings( Rpc.Caller ) ) ownToggleOn = value; } }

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
	public double Target => target;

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
		Arm();
		var body = CircuitPhysics.Body( this );
		if ( !wasOn )
		{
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
			target = Height();
			Settle();
		}
		else Move( delta );

		raised = target - start;
		Set( "TargetZ", target );
		if ( frozen )
		{
			LastForce = Vector3.Zero;
			Set( "Z", Height() );
			ShowPush( Vector3.Zero, Vector3.Up * (float)Weight( body ) );
			return;
		}

		Hold();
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
				Settle();
			}
		}
		else if ( !wasOn )
		{
			target = Height();
			start = target - raised;
			Settle();
			Set( "TargetZ", target );
		}

		wasOn = on;
		Set( "Active", on );
	}

	void Settle()
	{
		rate = 0;
		asked = 0;
		load = 0;
		blocked = false;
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
			if ( Math.Abs( goal - target ) < 0.001 ) target = goal;
			else if ( delta > 0 ) climb = Math.Clamp( (goal - target) / delta, -pace, pace );
		}

		asked = climb;
		// A ball with nothing to do goes along with the others on its build, or they would pull against each other.
		if ( climb == 0 && NewPush && !toHeight && !toOffset ) climb = Others();

		var z = Height();
		// Held back until now, it stays where it got to instead of leaping there once it's free.
		if ( climb == 0 && blocked ) target = z;

		var before = target;
		var next = target + climb * delta;
		var lead = Lead( climb, Stiffness(), CircuitPhysics.Gravity( Scene ).z );
		target = Ahead( before, next, z, lead );
		blocked = climb != 0 && target != next;
		rate = delta > 0 ? (target - before) / delta : 0;

		if ( !NewPush || climb != 0 ) return;
		// Leans slowly towards what a load needs, so somebody standing on it doesn't leave it low.
		var k = Stiffness();
		var most = Math.Min( Math.Abs( CircuitPhysics.Gravity( Scene ).z ), MaxLoadStretch * k * k );
		load = Math.Clamp( load + k * k * k / 8 * (target - z) * delta, -most, most );
	}

	/// <summary>
	/// How far a target moving at <paramref name="climb"/> may lead the build: what the spring needs at that speed,
	/// and to lift the build's own weight again standing on it.
	/// </summary>
	public static double Lead( double climb, double stiffness, double gravity ) =>
		Math.Abs( climb ) / stiffness + Math.Abs( gravity ) / (stiffness * stiffness);

	/// <summary>
	/// The target after a move to <paramref name="next"/>, stopped where it would lead <paramref name="z"/> by more
	/// than <paramref name="lead"/>. It is never pulled back.
	/// </summary>
	public static double Ahead( double target, double next, double z, double lead )
	{
		if ( next > target ) return Math.Max( target, Math.Min( next, z + lead ) );
		if ( next < target ) return Math.Min( target, Math.Max( next, z - lead ) );
		return target;
	}

	// The fastest climb asked of another ball on the build.
	double Others()
	{
		var most = 0.0;
		foreach ( var member in CircuitPhysics.Joined( this, CircuitPhysics.Body( this ) ).Members )
		{
			if ( !member.IsValid() ) continue;
			foreach ( var ball in member.GameObject.Components.GetAll<CircuitHoverball>( FindMode.EverythingInSelf ) )
				if ( ball != this && ball.wasOn && Math.Abs( ball.asked ) > Math.Abs( most ) ) most = ball.asked;
		}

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
	/// Pushes towards the target height for this tick. Host only. Everything welded or jointed to
	/// the prop is lifted with the same acceleration, so a load doesn't make it sink and the push
	/// doesn't strain the welds; hoverballs on one build share the weight.
	/// </summary>
	public void Hold()
	{
		var body = CircuitPhysics.Body( this );
		var z = Height();
		Set( "Z", z );
		LastForce = Vector3.Zero;
		if ( !Networking.IsHost || !wasOn || !body.IsValid() || !CircuitMechanism.Allowed( this, body.GameObject ) ) return;

		var build = CircuitPhysics.Joined( this, body );
		// A ball with no body of its own holds its prop without being one of them.
		var sharing = Math.Max( 1, build.Lifting + (build.Members.Any( x => x.IsValid() && x.GameObject == GameObject ) ? 0 : 1) );
		if ( sharing != sharers ) load = 0;
		sharers = sharing;

		// Height and speed at the same point, and braking against the target's own speed, so it neither lags nor drifts on.
		var k = Stiffness();
		var moving = (double)body.GetVelocityAtPoint( body.WorldPosition ).z;
		// In the hand it only carries its weight.
		var spring = carried ? 0 : k * k * (target - z) - 2 * k * (moving - rate) + load;
		foreach ( var part in build.Bodies )
			LastForce += CircuitPhysics.Push( part, Vector3.Up * (float)((Weight( part ) + spring) / sharing) );

		ShowPush( CircuitPhysics.Cap( Vector3.Up * (float)((Weight( body ) + spring) / sharing) ), Vector3.Zero );
	}
	double Height()
	{
		var body = CircuitPhysics.Body( this );
		return body is null ? WorldPosition.z : body.WorldPosition.z;
	}
}
