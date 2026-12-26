/// <summary>
/// Physics: pushes the prop it's welded to (or itself) every tick by the Force vector times
/// Multiplier (1 until wired), as an acceleration in units per second squared. Force is in its own directions
/// (forward, left, up) by default, or the world's. The push stays within the policy's MaxAcceleration.
/// Multiplier is also a Sandbox signal input.
///
/// The everyday controls: On, Power (1 is the Thrust setting, -1 the same backwards) and Reverse.
///
/// A new thruster (<see cref="CircuitForcePart.NewPush"/>) is a rocket, like Sandbox's: a positive
/// number pushes away from the nozzle, towards what it sits on, and it moves everything joined to it
/// alike. Thrust starts at <see cref="DefaultThrust"/>, 0 is 0, and it waits for a wire. An older one
/// pushes out of its nose, only the prop it is welded to, and with Thrust at 0 uses DefaultThrust while
/// On or Power is wired.
/// </summary>
[Title( "#circuit.component.vector_thruster" ), Icon( "rocket_launch" )]
public sealed class CircuitVectorThruster : CircuitForcePart
{
	/// <summary>A new thruster's Thrust, and what an older one uses at 0. Gravity is normally 850.</summary>
	public const float DefaultThrust = 1500;

	bool relative = true;
	bool scaled;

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
	/// Whether Force is in its own directions rather than the world's.
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.local" )]
	public bool Relative
	{
		get => relative;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			relative = value;
			Stir();
		}
	}

	float ownThrust;
	/// <summary>
	/// Force used while the Force input is unwired: an acceleration along <see cref="Along"/>,
	/// negative the other way.
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.thrust" ), Range( -10000, 10000 )]
	public float Thrust
	{
		get => ownThrust;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			ownThrust = value;
			Stir();
		}
	}

	bool ownAtMount;
	/// <summary>
	/// Push at the thruster's own position, so it can turn a build; off, it moves it straight.
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.at_mount" )]
	public bool AtMount
	{
		get => ownAtMount;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			ownAtMount = value;
			Stir();
		}
	}

	/// <summary>
	/// Scales Force, as a stock Sandbox signal input. Until it's wired or set it counts as 1.
	/// </summary>
	[SignalInput]
	public float Multiplier
	{
		get => (float)Number( "Multiplier" );
		set
		{
			// A stock wire writes it every tick, the same number too: only the first one is news by itself.
			if ( !scaled ) Stir();
			scaled = true;
			Receive( "Multiplier", value );
		}
	}

	/// <summary>
	/// What Force is multiplied by now: the Multiplier input once it's wired or set, else 1.
	/// </summary>
	public double Scale => scaled || WireInto( "Multiplier" ) is not null ? Number( "Multiplier" ) : 1;

	/// <summary>
	/// The force applied last tick. Host only.
	/// </summary>
	public Vector3 LastForce { get; set; }

	public override bool Thinks => true;

	/// <summary>The direction a positive Thrust pushes it, in the world.</summary>
	public Vector3 Along => NewPush ? WorldRotation.Backward : WorldRotation.Forward;

	protected override void OnFresh() => ownThrust = DefaultThrust;

	// Whether DefaultThrust stands for a Thrust of 0: on an old one, and on one switched over from the
	// old rules, so ticking the switch leaves it working and unticking it changes nothing back.
	bool StandsIn() => NewPush
		? !MadeNew && !IsWired( "Thrust" ) && (IsWired( "On" ) || IsWired( "Power" ) || IsWired( "Reverse" ))
		: IsWired( "On" ) || IsWired( "Power" );

	// Something other than On says how much.
	bool Amounted() => scaled || IsWired( "Power" ) || IsWired( "Force" ) || IsWired( "Multiplier" ) || IsWired( "Thrust" );

	/// <summary>Says why it is not pushing.</summary>
	public override string Describe() =>
		((NewPush ? !IsWired( "On" ) && !IsWired( "Reverse" ) && !Amounted() : Wanted().IsNearZeroLength && WireInto( "Force" ) is null && WireInto( "On" ) is null) ? "Wire On to fly | " : "") + (CircuitPhysics.Body( this ) is { } body && body.IsValid() && !body.MotionEnabled ? "Frozen: weld it to a loose prop | " : "") + base.Describe();

	protected override void DefinePorts( CircuitPorts ports )
	{
		ports.Input( "Force", CircuitType.Vector );
		ports.Input( "Multiplier", CircuitType.Number );
		ports.Input( "On", CircuitType.Bool );
		ports.Input( "Power", CircuitType.Number );
		ports.Input( "Reverse", CircuitType.Bool );
		ports.Output( "Active", CircuitType.Bool );
		ports.Output( "Thrust", CircuitType.Number );
		ports.Setting( "Thrust", CircuitType.Number );
		ports.Setting( "AtMount", CircuitType.Bool );
	}

	/// <summary>
	/// Whether it is switched on. With On unwired an older one always is; a new one only once something
	/// says how much, or while Reverse alone holds it backwards.
	/// </summary>
	public bool Running()
	{
		if ( IsWired( "On" ) ) return power.Read( Bool( "On" ), ToggleOn );
		return !NewPush || Amounted() || Bool( "Reverse" );
	}

	// A press can be over before the next tick, so the switch is read on every change.
	protected override void Evaluate()
	{
		Running();
		Stir();
	}

	/// <summary>
	/// The acceleration it asks for now, in world directions, before the cap.
	/// </summary>
	public Vector3 Wanted() => Running() ? Asked() : Vector3.Zero;

	// What it would ask for while on, in world directions.
	Vector3 Asked()
	{
		var amount = Asked( out var world );
		return world ? amount : WorldRotation * amount;
	}

	// The same in its own directions, unless the Force it is given is the world's.
	Vector3 Asked( out bool world )
	{
		world = false;
		var amount = (float)Scale;
		if ( IsWired( "Power" ) ) amount *= NewPush ? Math.Clamp( (float)Number( "Power" ), -1f, 1f ) : (float)Number( "Power" );
		if ( Bool( "Reverse" ) ) amount = -amount;
		if ( !float.IsFinite( amount ) ) return Vector3.Zero;

		var input = Vector( "Force" );
		if ( input.IsNearZeroLength && WireInto( "Force" ) is null )
		{
			var thrust = SettingNumber( "Thrust", Thrust );
			thrust = float.IsFinite( thrust ) ? thrust : 0f;
			if ( thrust == 0 && StandsIn() ) thrust = DefaultThrust;
			return (NewPush ? Vector3.Backward : Vector3.Forward) * (thrust * amount);
		}

		world = !Relative;
		return input * amount;
	}

	// What its inputs and settings come to, worked out again only when one of them changes.
	bool on;
	bool atMount;
	bool world;
	Vector3 asked;

	// What its outputs and arrow were last set from: -1 when that has to be done again.
	int shown = -1;
	float shownMax;

	void Look()
	{
		if ( !Stirred() ) return;
		on = Running();
		atMount = SettingBool( "AtMount", AtMount );
		asked = Asked( out world );
		shown = -1;
	}

	protected override void Think( float delta )
	{
		Look();
		if ( !on && shown >= 0 && Resting() )
		{
			if ( world ) HoldIdle();
			return;
		}
		Gather();
		Rest( !on );
	}

	/// <summary>
	/// Pushes for this tick, at once. Host only.
	/// </summary>
	public void Push()
	{
		Look();
		Gather();
		CircuitPhysics.ApplyPushes();
	}

	// A new one's push on a whole build waits for the others on it.
	void Gather()
	{
		if ( !Networking.IsHost ) return;
		var body = CircuitPhysics.Body( this );
		var may = body.IsValid() && CircuitMechanism.Allowed( this, body.GameObject );
		var given = Vector3.Zero;
		LastForce = Vector3.Zero;
		if ( may && on )
		{
			var wanted = world ? asked : WorldRotation * asked;
			given = NewPush ? PushBuild( body, wanted ) : PushProp( body, wanted );
		}

		// In its own directions the numbers stay the same however it turns, so they are worked out once.
		var max = CircuitHost.Limits().MaxAcceleration;
		var state = (may ? 1 : 0) + (given.IsNearZeroLength ? 0 : 2) + (LastForce.IsNearZeroLength ? 0 : 4);
		if ( !world && state == shown && max == shownMax ) return;
		shown = state;
		shownMax = max;

		var along = Vector3.Dot( given, Along );
		// A wired Force can push any way: the number is its whole size, backwards when it goes mostly back.
		if ( NewPush && IsWired( "Force" ) ) along = given.Length * (along < 0 ? -1 : 1);
		Set( "Active", !LastForce.IsNearZeroLength );
		Set( "Thrust", (double)MathF.Round( along ) );
		ShowPush( given, may && given.IsNearZeroLength ? CircuitPhysics.Cap( Asked() ) : Vector3.Zero );
	}

	// Everything joined to it gets the same acceleration, so the number means the same on any build.
	// Returns the acceleration.
	Vector3 PushBuild( Rigidbody body, Vector3 wanted )
	{
		// On a frozen prop nothing moves, the loose things jointed to it included.
		if ( !body.MotionEnabled ) return Vector3.Zero;

		var build = CircuitMechanism.Build( this, body );
		if ( !atMount )
		{
			var each = CircuitPhysics.AddPush( build, wanted );
			LastForce = each * build.Mass;
			return each;
		}

		wanted = CircuitPhysics.Cap( wanted );
		if ( wanted.IsNearZeroLength || build.Mass <= 0 ) return Vector3.Zero;

		LastForce = wanted * build.Mass;
		body.ApplyForceAt( WorldPosition, LastForce );
		return wanted;
	}

	// The older rule: the one prop, by its own mass.
	Vector3 PushProp( Rigidbody body, Vector3 wanted )
	{
		wanted = CircuitPhysics.Cap( wanted );
		if ( !atMount )
		{
			LastForce = CircuitPhysics.Push( body, wanted );
			return LastForce.IsNearZeroLength ? Vector3.Zero : wanted;
		}

		var force = wanted * body.Mass;
		if ( force.IsNearZeroLength ) return Vector3.Zero;

		body.ApplyForceAt( WorldPosition, force );
		LastForce = force;
		return wanted;
	}
}
