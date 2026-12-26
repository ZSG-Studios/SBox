/// <summary>
/// Physics: a driven wheel. Placed on a prop it hangs from it on a suspended Wheel Joint instead of
/// a weld, so a vehicle is one prop with wheels on its sides. Throttle (-1 to 1) drives toward the
/// prop's forward (its left for wheels on the front or back face), whichever side the wheel is on;
/// Brake (0 to 1) overrides it; Steer (-1 to 1, positive is right) turns the wheel once wired.
/// Speed, Rpm and Grounded report what it's doing. Placed on the world it's frozen, like any part.
///
/// A new wheel (<see cref="CircuitForcePart.NewPush"/>) pulls by its Pull setting, counting only the
/// wheels that drive, brakes by itself, drives backwards on Reverse alone, and reports Speed and Rpm
/// the way Reversed makes it go.
/// </summary>
[Title( "#circuit.component.wheel" ), Icon( "tire_repair" )]
public sealed class CircuitWheel : CircuitForcePart
{
	// Which way the engine's motor and steering angles run, checked by CircuitWheelTests.
	const float SpinSign = -1f;
	const float SteerSign = -1f;
	// The automatic torque speeds an older wheel's build up by this much (units per second squared;
	// gravity is about 850). Much more and a short build lifts its front wheels or flips.
	const float AutoAcceleration = 500f;
	// What a new wheel's automatic brake aims at, at Brake 1.
	const float BrakeAcceleration = 1500f;
	// The engine multiplies a joint's torque by this.
	const float EngineTorqueScale = 40f;

	// One weighing for every wheel on a build.
	CircuitWheelWeight _weight;

	float ownTopSpeed = 500;
	[Property, ClientEditable, Range( 0, 3000 ), Title( "#circuit.setting.top_speed" )]
	public float TopSpeed { get => ownTopSpeed; set { if ( MayEditSettings( Rpc.Caller ) ) ownTopSpeed = value; } }

	float ownTorque;
	/// <summary>0 matches the torque to the mass of the build.</summary>
	[Property, ClientEditable, Range( 0, 1000000 ), Title( "#circuit.setting.wheel_torque" )]
	public float Torque { get => ownTorque; set { if ( MayEditSettings( Rpc.Caller ) ) ownTorque = value; } }

	float ownPull = 500;
	/// <summary>How fast a new wheel's automatic torque speeds the build up, in units/s².</summary>
	[Property, ClientEditable, Range( 0, 3000 ), Title( "#circuit.setting.pull" )]
	public float Pull { get => ownPull; set { if ( MayEditSettings( Rpc.Caller ) ) ownPull = value; } }

	float ownBrakeTorque = 500000;
	/// <summary>On a new wheel 0, its default, works it out from the mass of the build.</summary>
	[Property, ClientEditable, Range( 0, 1000000 ), Title( "#circuit.setting.brake_torque" )]
	public float BrakeTorque { get => ownBrakeTorque; set { if ( MayEditSettings( Rpc.Caller ) ) ownBrakeTorque = value; } }

	float ownMaxSteer = 30;
	[Property, ClientEditable, Range( 0, 60 ), Title( "#circuit.setting.max_steer" )]
	public float MaxSteer { get => ownMaxSteer; set { if ( MayEditSettings( Rpc.Caller ) ) ownMaxSteer = value; } }

	float ownGrip = 1.5f;
	[Property, ClientEditable, Range( 0, 4 ), Title( "#circuit.setting.grip" )]
	public float Grip { get => ownGrip; set { if ( MayEditSettings( Rpc.Caller ) ) ownGrip = value; } }

	float ownSuspension = 4;
	[Property, ClientEditable, Range( 0, 16 ), Title( "#circuit.setting.suspension" )]
	public float Suspension { get => ownSuspension; set { if ( MayEditSettings( Rpc.Caller ) ) ownSuspension = value; } }

	float ownStiffness = 6;
	[Property, ClientEditable, Range( 1, 30 ), Title( "#circuit.setting.stiffness" )]
	public float Stiffness { get => ownStiffness; set { if ( MayEditSettings( Rpc.Caller ) ) ownStiffness = value; } }

	bool ownReversed;
	[Property, ClientEditable, Title( "#circuit.setting.reversed" )]
	public bool Reversed { get => ownReversed; set { if ( MayEditSettings( Rpc.Caller ) ) ownReversed = value; } }

	bool ownToggleOn;
	/// <summary>Whether a press on On switches it on and the next one off, instead of holding.</summary>
	[Property, ClientEditable, Title( "#circuit.setting.toggle" )]
	public bool ToggleOn { get => ownToggleOn; set { if ( MayEditSettings( Rpc.Caller ) ) ownToggleOn = value; } }

	readonly CircuitSwitch power = new();


	/// <summary>The hub holding the Wheel Joint, and the drive direction in the prop's space. Saved for copies.</summary>
	[Property, Hide] public GameObject Hub { get; set; }
	[Property, Hide] public Vector3 LocalForward { get; set; }
	[Property, Hide] public Vector3 LocalAxle { get; set; }
	/// <summary>Up for the joint, in the prop's space. Empty on a wheel fitted before: then it's the prop's up.</summary>
	[Property, Hide] public Vector3 LocalUp { get; set; }

	protected override void OnFresh() => ownBrakeTorque = 0;

	public override bool Thinks => true;

	// The wheel rolls, so its push is kept in the space of the prop it is on.
	public override Rotation PushFrame => Joint is { } joint && joint.IsValid() && joint.Body.IsValid() ? joint.Body.WorldRotation : WorldRotation;

	protected override void DefinePorts( CircuitPorts ports )
	{
		ports.Input( "Throttle", CircuitType.Number );
		ports.Input( "Brake", CircuitType.Number );
		ports.Input( "Steer", CircuitType.Number );
		ports.Input( "On", CircuitType.Bool );
		ports.Input( "Reverse", CircuitType.Bool );
		ports.Setting( "TopSpeed", CircuitType.Number );
		ports.Output( "Speed", CircuitType.Number );
		ports.Output( "Rpm", CircuitType.Number );
		ports.Output( "Grounded", CircuitType.Bool );
		ports.Output( "Active", CircuitType.Bool );
		ports.Setting( "Torque", CircuitType.Number );
		ports.Setting( "BrakeTorque", CircuitType.Number );
		ports.Setting( "MaxSteer", CircuitType.Number );
		ports.Setting( "Grip", CircuitType.Number );
		ports.Setting( "Pull", CircuitType.Number );
	}

	/// <summary>
	/// The throttle it drives with, before the wheel's own direction: a wired On gives full throttle
	/// (or the Throttle wired beside it) and nothing while off.
	/// </summary>
	public float Drive()
	{
		var throttle = (float)Number( "Throttle" );
		if ( IsWired( "On" ) )
		{
			if ( !power.Read( Bool( "On" ), ToggleOn ) ) return 0;
			if ( !IsWired( "Throttle" ) ) throttle = 1;
		}
		else if ( NewPush && !IsWired( "Throttle" ) && Bool( "Reverse" ) ) throttle = 1;

		throttle = Clean( throttle, -1, 1, 0 );
		return Bool( "Reverse" ) ? -throttle : throttle;
	}

	protected override void Evaluate() => Drive();

	/// <summary>The joint carrying this wheel, or null while it isn't on a prop.</summary>
	public WheelJoint Joint => Hub.IsValid() ? Hub.GetComponent<WheelJoint>() : null;

	public float Radius
	{
		get
		{
			var model = GameObject.GetComponent<ModelRenderer>()?.Model;
			var size = model is null || model.IsError ? 0 : model.Bounds.Size.z * WorldScale.z;
			return size > 1 ? size * 0.5f : 10;
		}
	}

	protected override void OnStart()
	{
		base.OnStart();
		if ( Networking.IsHost ) Mount();
	}

	/// <summary>
	/// Turns the weld the spawn and weld tools make into this wheel's joint, and rounds its collider.
	/// Host only. Returns whether the wheel is on a joint.
	/// </summary>
	public bool Mount()
	{
		if ( !Networking.IsHost ) return false;
		if ( Joint.IsValid() && Joint.Body.IsValid() ) return true;
		var weld = FindWeld( out var chassis );
		if ( weld is null ) return false;

		var axle = WorldRotation.Forward;
		var forward = Heading( chassis.WorldRotation, axle, out var up );
		LocalForward = chassis.WorldRotation.Inverse * forward;
		LocalAxle = chassis.WorldRotation.Inverse * axle;
		LocalUp = chassis.WorldRotation.Inverse * up;

		// A tool's weld is a child object made for it; the spawner's sits on the wheel itself.
		if ( weld.GameObject == GameObject ) weld.Destroy();
		else weld.GameObject.Destroy();
		if ( Hub.IsValid() ) Hub.Destroy();

		var radius = Radius;
		var box = GameObject.GetComponent<BoxCollider>();
		if ( box.IsValid() ) box.Destroy();
		var tyre = GameObject.GetComponent<SphereCollider>() ?? GameObject.AddComponent<SphereCollider>();
		tyre.Radius = radius / WorldScale.z;
		tyre.Friction = Math.Clamp( Grip, 0, 4 );

		var body = GameObject.GetComponent<Rigidbody>() ?? GameObject.AddComponent<Rigidbody>();
		body.MassOverride = 20;
		body.MotionEnabled = true;

		Hub = new GameObject( GameObject, true, "circuit_wheel_hub" );
		Hub.Tags.Add( "constraint" );
		// The joint's axle runs along the hub's forward and its suspension along the hub's left, so
		// that left is the prop's up: otherwise steering tilts the wheel instead of turning it.
		Hub.WorldRotation = Rotation.LookAt( -axle, Vector3.Cross( -axle, up ) );
		var joint = Hub.AddComponent<WheelJoint>( false );
		joint.Attachment = Sandbox.Joint.AttachmentMode.Auto;
		joint.EnableCollision = false;
		joint.Body = chassis;
		Fit( joint );
		joint.Enabled = true;
		if ( GameObject.Network.Active ) GameObject.Network.Refresh();
		return true;
	}

	/// <summary>
	/// The way a wheel about <paramref name="axle"/> drives on a prop turned like <paramref name="chassis"/>,
	/// and its up: the prop's axis nearest the world's up, so a prop lying on its back or side still drives
	/// right. The prop's forward (its left for a wheel on the front or back face) as long as it is level.
	/// </summary>
	public static Vector3 Heading( Rotation chassis, Vector3 axle, out Vector3 up )
	{
		var forward = Vector3.Zero;
		foreach ( var way in new[] { chassis.Forward, chassis.Left, chassis.Up } )
		{
			if ( MathF.Abs( Vector3.Dot( way, axle ) ) > 0.7f || MathF.Abs( way.z ) > 0.7f ) continue;
			forward = way;
			break;
		}
		if ( forward.IsNearZeroLength ) forward = Vector3.Cross( axle, Vector3.Up );
		forward = (forward - axle * Vector3.Dot( forward, axle )).Normal;

		up = chassis.Up;
		var best = -2f;
		foreach ( var way in new[] { chassis.Up, -chassis.Up, chassis.Forward, -chassis.Forward, chassis.Left, -chassis.Left } )
		{
			if ( MathF.Abs( Vector3.Dot( way, axle ) ) > 0.5f || MathF.Abs( Vector3.Dot( way, forward ) ) > 0.5f || way.z <= best + 0.001f ) continue;
			best = way.z;
			up = way;
		}
		return forward;
	}

	// The spawner welds the wheel itself; the Weld tool welds a child of whichever end was picked
	// first, so the weld may hang under the wheel or under the prop. Circuit's own joins (a latch's)
	// aren't saved and are left alone, so they can still let go.
	FixedJoint FindWeld( out GameObject chassis )
	{
		var welds = GameObject.Components.GetAll<FixedJoint>( FindMode.EverythingInSelfAndDescendants ).ToList();
		var body = GameObject.GetComponent<Rigidbody>();
		if ( body.IsValid() ) welds.AddRange( body.Joints.OfType<FixedJoint>() );

		foreach ( var weld in welds )
		{
			if ( !weld.IsValid() || (weld.GameObject != GameObject && weld.GameObject.Flags.HasFlag( GameObjectFlags.NotSaved )) ) continue;
			var other = Carrier( weld.Body );
			if ( other == GameObject ) other = Carrier( weld.GameObject );
			if ( other is null || other == GameObject || ToolMode.IsWorldObject( other ) || !CircuitMechanism.Allowed( this, other ) ) continue;
			chassis = other;
			return weld;
		}

		chassis = null;
		return null;
	}

	static GameObject Carrier( GameObject end ) =>
		end.IsValid() ? end.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors )?.GameObject ?? end : null;

	/// <summary>The last weighing of the build this wheel is on.</summary>
	public CircuitWheelWeight Weight => _weight;

	// Everything joined to the prop and the wheels on it, counted for all of them at once: again after a
	// second while one drives or brakes, and after ten while the build stands.
	void Weigh( GameObject chassis, bool working )
	{
		if ( _weight is not null && _weight.Carried > 0 && Time.NowDouble - _weight.At <= (working ? 1 : 10) ) return;

		var linked = new LinkedGameObjectBuilder();
		linked.AddConnected( chassis );
		var carried = 0f;
		var wheels = new List<CircuitWheel>();
		foreach ( var obj in linked.Objects )
		{
			if ( !obj.IsValid() ) continue;
			// The walk gives root objects; a body or a wheel may sit on a child. A seated player's body is off.
			carried += obj.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ).Sum( x => x.Mass );
			wheels.AddRange( obj.Components.GetAll<CircuitWheel>( FindMode.EnabledInSelfAndDescendants ) );
		}
		// A few ticks apart, so builds weighed together don't all come due on one tick.
		_weight = new CircuitWheelWeight
		{
			Carried = carried,
			Wheels = Math.Max( 1, wheels.Count ),
			Driven = Math.Max( 1, wheels.Count( x => x.IsWired( "Throttle" ) || x.IsWired( "On" ) || x.IsWired( "Reverse" ) ) ),
			Braking = Math.Max( 1, wheels.Count( x => x.IsWired( "Brake" ) ) ),
			At = Time.NowDouble + (Id.GetHashCode() & 7) * 0.0125
		};
		foreach ( var wheel in wheels ) wheel._weight = _weight;
	}

	// The torque that gives the build this acceleration when `wheels` of its wheels share the work.
	float Share( float acceleration, int wheels, float radius ) =>
		Math.Max( 1, _weight.Carried * acceleration * radius / (EngineTorqueScale * wheels) );

	// The motor's torque. An older wheel shares 500 with every wheel on the build.
	float Motor( float radius, float cap )
	{
		var torque = Clean( SettingNumber( "Torque", Torque ), 0, 1000000, 0 );
		if ( torque > 0 ) return Math.Min( torque, cap );
		if ( !NewPush ) return Math.Min( Share( AutoAcceleration, _weight.Wheels, radius ), cap );

		var pull = Clean( SettingNumber( "Pull", Pull ), 0, 3000, 0 );
		return Math.Min( Share( pull, _weight.Driven, radius ), Share( CircuitHost.Limits().MaxAcceleration, _weight.Driven, radius ) );
	}

	// The brake's torque at this much Brake.
	float Braking( float radius, float cap, float brake )
	{
		// An older wheel, as it always was: at least 1, so a wired 0 hardly brakes.
		if ( !NewPush ) return Math.Min( Clean( SettingNumber( "BrakeTorque", BrakeTorque ), 1, 1000000, 1 ) * brake, cap );

		var torque = Clean( SettingNumber( "BrakeTorque", BrakeTorque ), 0, 1000000, 0 );
		torque = torque >= 1 ? Math.Min( torque, cap )
			: Math.Min( Share( BrakeAcceleration, _weight.Braking, radius ), Share( CircuitHost.Limits().MaxAcceleration, _weight.Braking, radius ) );
		return Math.Max( 1, torque * brake );
	}

	void Fit( WheelJoint joint )
	{
		var travel = Math.Clamp( Suspension, 0, 16 );
		joint.EnableSuspension = travel > 0;
		joint.EnableSuspensionLimit = true;
		joint.SuspensionLimits = new Vector2( -travel, travel );
		joint.SuspensionHertz = Math.Clamp( Stiffness, 1, 30 );
		joint.SuspensionDampingRatio = 0.7f;
		var tyre = GameObject.GetComponent<SphereCollider>();
		if ( tyre.IsValid() ) tyre.Friction = Clean( SettingNumber( "Grip", Grip ), 0, 4, 1.5f );
	}

	protected override void Think( float delta )
	{
		if ( !Networking.IsHost ) return;
		var joint = Joint;
		if ( !joint.IsValid() || !joint.Body.IsValid() )
		{
			// A weld made after placing, by the weld tool, mounts the wheel.
			Mount();
			joint = Joint;
		}
		if ( !joint.IsValid() || !joint.Body.IsValid() )
		{
			ShowPush( Vector3.Zero, Vector3.Zero );
			Set( "Speed", 0.0 );
			Set( "Rpm", 0.0 );
			Set( "Grounded", false );
			Set( "Active", false );
			return;
		}

		Fit( joint );
		var chassis = joint.Body;
		var frame = chassis.GetComponent<Rigidbody>()?.PhysicsBody?.Rotation ?? chassis.WorldRotation;
		var forward = frame * LocalForward;
		var axle = frame * LocalAxle;
		var up = Vector3.Cross( forward, axle );
		if ( Vector3.Dot( up, LocalUp.IsNearZeroLength ? frame.Up : frame * LocalUp ) < 0 ) up = -up;
		// Rolling forward spins about up × forward; the motor runs about one side of the axle.
		var side = Vector3.Dot( Vector3.Cross( up, forward ), axle ) >= 0 ? 1f : -1f;

		var allowed = CircuitMechanism.Allowed( this, chassis );
		var throttle = allowed ? Drive() : 0;
		if ( Reversed ) throttle = -throttle;
		var brake = allowed ? Clean( (float)Number( "Brake" ), 0, 1, 0 ) : 0;
		var radius = Radius;
		var body = GameObject.GetComponent<Rigidbody>();
		// The motor can't push harder than the server's cap on what it carries, in the joint's own units.
		var mass = (body?.Mass ?? 0) + (chassis.GetComponent<Rigidbody>()?.Mass ?? 0);
		var cap = Math.Max( 1, mass * CircuitHost.Limits().MaxAcceleration * radius / EngineTorqueScale );

		Weigh( chassis, brake > 0 || MathF.Abs( throttle ) > 0.01f );
		if ( brake > 0 )
		{
			joint.SpinMotorSpeed = 0;
			joint.MaxSpinTorque = Braking( radius, cap, brake );
			joint.EnableSpinMotor = true;
		}
		else if ( MathF.Abs( throttle ) > 0.01f )
		{
			var speed = Clean( SettingNumber( "TopSpeed", TopSpeed ), 0, 3000, 0 ) * throttle / radius;
			joint.SpinMotorSpeed = speed.RadianToDegree() * side * SpinSign;
			joint.MaxSpinTorque = Motor( radius, cap );
			joint.EnableSpinMotor = true;
		}
		else joint.EnableSpinMotor = false;

		var active = brake <= 0 && MathF.Abs( throttle ) > 0.01f;
		Set( "Active", active );
		// The arrow: the build's gain from all the driving wheels together, the way this one drives.
		var gain = allowed && _weight.Carried > 0 ? Motor( radius, cap ) * EngineTorqueScale * _weight.Driven / (_weight.Carried * radius) : 0;
		// Standing, the way On would drive it, a Throttle wired below 0 included.
		var way = active ? MathF.Sign( throttle )
			: (Reversed ? -1 : 1) * (Bool( "Reverse" ) ? -1 : 1) * (IsWired( "Throttle" ) && Number( "Throttle" ) < 0 ? -1 : 1);
		ShowPush( active ? forward * (way * gain) : Vector3.Zero, active ? Vector3.Zero : forward * (way * gain) );
		var limit = Clean( SettingNumber( "MaxSteer", MaxSteer ), 0, 60, 0 );
		var steers = IsWired( "Steer" ) && limit > 0;
		joint.EnableSteering = steers;
		if ( steers )
		{
			joint.SteeringHertz = 8;
			joint.SteeringDampingRatio = 1;
			joint.MaxSteeringTorque = 500000;
			joint.EnableSteeringLimit = true;
			joint.SteeringLimits = new Vector2( -limit, limit );
			var steer = allowed ? Clean( (float)Number( "Steer" ), -1, 1, 0 ) : 0;
			joint.TargetSteeringAngle = steer * limit * SteerSign;
		}

		var velocity = body?.Velocity ?? Vector3.Zero;
		var sense = NewPush && Reversed ? -1 : 1;
		Set( "Speed", (double)MathF.Round( Vector3.Dot( velocity, forward ) * sense, 1 ) );
		Set( "Rpm", (double)MathF.Round( joint.SpinSpeed / 6 * side * SpinSign * sense, 1 ) );
		if ( MayQuery() )
		{
			var centre = body?.PhysicsBody?.Position ?? WorldPosition;
			var ground = Scene.Trace.Sphere( radius * 0.5f, centre, centre - up * (radius * 0.5f + 1.5f) )
				.IgnoreGameObjectHierarchy( GameObject ).IgnoreGameObjectHierarchy( chassis.Root ).Run();
			Set( "Grounded", ground.Hit );
		}
	}
}

/// <summary>What the wheels of one build share: its mass and how many of them drive and brake.</summary>
public sealed class CircuitWheelWeight
{
	public float Carried { get; set; }
	public int Wheels { get; set; }
	public int Driven { get; set; }
	public int Braking { get; set; }
	public double At { get; set; }
}
