/// <summary>
/// Physics: pushes whatever its beam (straight out of its face) touches, every tick (within the
/// physics query budget; with Force 0 it doesn't trace and Hit reads off), along the beam: the push is an
/// acceleration of Force times Strength, in units per second squared (negative pulls). A new beam
/// (<see cref="CircuitForcePart.NewPush"/>) takes Force from -1 to 1, pushes the whole joined build it
/// hits and never its own, and pulls on Reverse alone. The
/// Length input overrides its beam length while above 0. The push stays within the policy's
/// MaxAcceleration and the beam within MaxRange. It leaves alone what its owner has no access to
/// (another player's props, another player). Force and Hit are also Sandbox signal ports.
/// </summary>
[Title( "#circuit.component.forcer" ), Icon( "keyboard_double_arrow_right" )]
public sealed class CircuitForcer : CircuitForcePart
{
	float length = 100;
	float strength = 1000;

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
	/// How far the beam reaches while the Length input is 0, in units.
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.length" ), Range( 1, 4096 )]
	public float Length
	{
		get => length;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			length = Clean( value, 1, 4096, 100 );
			Stir();
		}
	}

	/// <summary>
	/// How hard a Force of 1 pushes, in units per second squared. A button or switch sends 1, and
	/// gravity is normally 850.
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.push" ), Range( 1, 10000 )]
	public float Strength
	{
		get => strength;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			strength = Clean( value, 1, 10000, 1000 );
			Stir();
		}
	}

	/// <summary>
	/// The push, as a stock Sandbox signal input.
	/// </summary>
	[SignalInput]
	public float Force
	{
		get => (float)Number( "Force" );
		set
		{
			if ( value != 0 ) delivered = true;
			Receive( "Force", value );
		}
	}

	bool delivered;
	bool linked;
	double askLink;

	// Whether a stock Sandbox wire feeds Force. It sends nothing until its source first changes, so look for the link.
	bool Linked()
	{
		if ( delivered ) return true;
		if ( Time.NowDouble >= askLink )
		{
			askLink = Time.NowDouble + 1;
			linked = GameObject.Root.GetComponentsInChildren<ManualLink>( true )
				.Any( x => x.SignalTarget == this && string.Equals( x.SignalInputId, "Force", StringComparison.OrdinalIgnoreCase ) );
		}
		return linked;
	}

	/// <summary>
	/// Whether the beam touches something with physics, as a stock Sandbox signal output.
	/// </summary>
	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Bool]
	public SignalOutput Hit { get; set; } = new();

	/// <summary>
	/// The force applied last tick (zero when nothing was pushed). Host only.
	/// </summary>
	public Vector3 LastForce { get; set; }

	/// <summary>
	/// What it pushed last tick, or null. Host only.
	/// </summary>
	public GameObject LastTarget { get; set; }

	public override bool Thinks => true;

	/// <summary>
	/// How far the beam reaches now, within MaxRange.
	/// </summary>
	public float Reach => CircuitPhysics.Range( Number( "Length" ) > 0 ? (float)Number( "Length" ) : Length );

	protected override void DefinePorts( CircuitPorts ports )
	{
		ports.Input( "Force", CircuitType.Number );
		ports.Setting( "Length", CircuitType.Number );
		ports.Input( "On", CircuitType.Bool );
		ports.Input( "Reverse", CircuitType.Bool );
		ports.Setting( "Strength", CircuitType.Number );
		ports.Output( "Hit", CircuitType.Bool, native: true );
		ports.Output( "Active", CircuitType.Bool );
		ports.Input( "Filter", CircuitType.Entity );
	}

	/// <summary>
	/// The Force it works with now: the Force input, or 1 for a wired On with no Force wired. Off
	/// while a wired On is off; Reverse turns a push into a pull.
	/// </summary>
	public double Wanted()
	{
		var force = Number( "Force" );
		// A new beam with neither On nor an amount: Reverse alone is the switch.
		if ( NewPush && !IsWired( "On" ) && !IsWired( "Force" ) && force == 0 ) return Bool( "Reverse" ) && !Linked() ? -1 : 0;
		if ( IsWired( "On" ) )
		{
			if ( !power.Read( Bool( "On" ), ToggleOn ) ) return 0;
			if ( !IsWired( "Force" ) && force == 0 ) force = 1;
		}

		if ( !double.IsFinite( force ) ) return 0;
		if ( NewPush ) force = Math.Clamp( force, -1, 1 );
		return Bool( "Reverse" ) ? -force : force;
	}

	float Power() => Clean( SettingNumber( "Strength", Strength ), 0, 10000, 1000 );

	protected override void Evaluate() => Wanted();

	protected override SignalOutput NativeOutput( string id ) => id == "Hit" ? Hit : null;

	protected override void Think( float delta )
	{
		if ( !Stirred() && Resting() ) return;
		// Clear stale contact without spending a trace when switched off.
		var wanted = Wanted();
		var off = wanted == 0 || Reach <= 0;
		// Reverse alone waits on a stock link, and a reach of 0 on the server's limit: no input tells of either.
		Rest( wanted == 0 && !Bool( "Reverse" ) );
		if ( off || MayQuery() ) Gather();
		// Out of traces for this tick: a new beam goes on pushing what it just hit.
		else if ( NewPush && Time.NowDouble < keptUntil ) Apply( kept, Wanted() );
	}

	Rigidbody kept;
	double keptUntil;

	/// <summary>
	/// Traces the beam and pushes what it touches, for this tick, at once. Host only.
	/// </summary>
	public void Push()
	{
		Gather();
		CircuitPhysics.ApplyPushes();
	}

	// A push on a whole build waits for the other parts on it, and each body is pushed once.
	void Gather()
	{
		if ( !Networking.IsHost ) return;
		var wanted = Wanted();
		Set( "Active", wanted != 0 && Reach > 0 );
		if ( wanted == 0 || Reach <= 0 )
		{
			kept = null;
			Set( "Hit", false );
			LastTarget = null;
			LastForce = Vector3.Zero;
			Show( Vector3.Zero );
			return;
		}
		var trace = CircuitPhysics.Beam( this, Reach );
		var body = trace.Hit && trace.GameObject.IsValid() ? trace.GameObject.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) : null;
		if ( body is not null && (!CircuitMechanism.Allowed( this, body.GameObject )
			|| !FilterAllows( "Filter", CircuitPhysics.Whose( body.GameObject ) )) ) body = null;
		if ( body is not null && NewPush && Own( body ) ) body = null;

		kept = body;
		keptUntil = Time.NowDouble + 0.25;
		Apply( body, wanted );
	}

	// A new beam never pushes the build it is part of: with the whole build pushed, that would be a free thruster.
	bool Own( Rigidbody body )
	{
		var mine = CircuitPhysics.Body( this );
		return mine.IsValid() && (body == mine || CircuitPhysics.Joined( this, mine ).Members.Contains( body ));
	}

	// The bodies the Filter lets through, asking once for each owner and not once for each prop.
	public static List<Rigidbody> Passing( List<Rigidbody> bodies, Func<GameObject, bool> passes )
	{
		var asked = new Dictionary<Guid, bool>();
		var passing = new List<Rigidbody>();
		foreach ( var body in bodies )
		{
			var owner = body.GameObject.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors )?.Owner?.Id ?? Guid.Empty;
			if ( !asked.TryGetValue( owner, out var yes ) ) asked[owner] = yes = passes( CircuitPhysics.Whose( body.GameObject ) );
			if ( yes ) passing.Add( body );
		}
		return passing;
	}

	// Pushes what the beam hit, this tick. A new beam gives everything joined to it the same push.
	void Apply( Rigidbody body, double wanted )
	{
		if ( body is not null && (!body.IsValid() || !CircuitMechanism.Allowed( this, body.GameObject )) ) body = null;
		Set( "Hit", body is not null );
		LastTarget = body?.GameObject;
		var acceleration = WorldRotation.Forward * (float)wanted * Power();
		var given = Vector3.Zero;
		if ( body is null ) LastForce = Vector3.Zero;
		// A ragdoll keeps the push on the bone hit: its bones are joined, and the whole doll would fly.
		else if ( !NewPush || body.GameObject.Components.Get<ModelPhysics>( FindMode.EverythingInSelfAndAncestors ).IsValid() )
		{
			LastForce = CircuitPhysics.Push( body, acceleration );
			given = LastForce.IsNearZeroLength ? Vector3.Zero : LastForce / body.Mass;
		}
		// On a frozen prop nothing moves, the loose things jointed to it included.
		else if ( !body.MotionEnabled ) LastForce = Vector3.Zero;
		else
		{
			var build = CircuitPhysics.Joined( this, body );
			var passing = IsWired( "Filter" ) ? Passing( build.Bodies, x => FilterAllows( "Filter", x ) ) : null;
			if ( passing is null || passing.Count == build.Bodies.Count ) given = CircuitPhysics.AddPush( build, acceleration );
			else
			{
				var each = CircuitPhysics.Cap( acceleration );
				foreach ( var member in passing )
					if ( !CircuitPhysics.Push( member, each ).IsNearZeroLength ) given = each;
			}
			LastForce = given * body.Mass;
		}
		Show( given );
	}

	// The arrow and the number on the part: the push given, or what a Force of 1 would give.
	void Show( Vector3 given )
	{
		var back = Number( "Force" ) < 0;
		if ( Bool( "Reverse" ) ) back = !back;
		ShowPush( given, given.IsNearZeroLength
			? CircuitPhysics.Cap( WorldRotation.Forward * (back ? -Power() : Power()) ) : Vector3.Zero );
	}
}
