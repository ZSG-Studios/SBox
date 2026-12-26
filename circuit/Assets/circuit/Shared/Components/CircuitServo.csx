[Title( "#circuit.component.servo" ), Icon( "rotate_right" )]
public sealed class CircuitServo : CircuitForcePart
{
	float ownTorque = 10000;
	float ownSpeed = 90;
	[Property, ClientEditable, Range( 1, 360 ), Title( "#circuit.setting.speed" )] public float Speed { get => ownSpeed; set { if ( MayEditSettings( Rpc.Caller ) ) ownSpeed = Clean( value, 1, 360, 90 ); } }
	[Property, ClientEditable, Range( 1, 200000 ), Title( "#circuit.setting.torque" )] public float Torque { get => ownTorque; set { if ( MayEditSettings( Rpc.Caller ) ) ownTorque = Clean( value, 1, 200000, 10000 ); } }
	[Property, Hide] public List<HingeJoint> Targets { get; set; } = new();
	[Property, Hide] public bool Selected { get; set; }
	// Saved, so a copy or a load knows which hinge motors this Servo left on.
	[Property, Hide] public List<HingeJoint> Driven { get; set; } = new();
	// Where each hinge in Driven stood when it was taken up, in the same order. Empty in older saves.
	[Property, Hide] public List<float> DrivenStart { get; set; } = new();
	readonly List<HingeJoint> driving = new();
	readonly Dictionary<HingeJoint, float> oldTorque = new();
	readonly Dictionary<HingeJoint, float> oldTarget = new();
	// The angle each hinge had when it was taken up: where On off returns it.
	readonly Dictionary<HingeJoint, float> startAngle = new();
	bool ownToggleOn;
	/// <summary>Whether a press on On switches it on and the next one off, instead of holding.</summary>
	[Property, ClientEditable, Title( "#circuit.setting.toggle" )]
	public bool ToggleOn { get => ownToggleOn; set { if ( MayEditSettings( Rpc.Caller ) ) ownToggleOn = value; } }

	readonly CircuitSwitch power = new();

	public override bool Thinks => true;
	[Sync( SyncFlags.FromHost )] public float ShaftAngle { get; set; }
	GameObject rotor;
	float displayed;
	double setupUntil = Time.NowDouble + 1;

	protected override void OnUpdate()
	{
		if ( !Scene.Camera.IsValid() || !CircuitField.Uses( GameObject, "servo" ) ||
			GameObject.GetComponent<ModelRenderer>()?.Model?.IsError != false ||
			(rotor.IsValid() && rotor.GetComponent<ModelRenderer>()?.Model?.IsError != false) )
		{
			if ( rotor.IsValid() ) rotor.Destroy();
			rotor = null;
			return;
		}
		if ( !rotor.IsValid() )
		{
			if ( !CircuitField.Available( "servo_rotor" ) ) return;
			var model = CircuitLooks.Model( CircuitField.Root + "servo_rotor.vmdl" );
			if ( model is null || model.IsError ) return;
			rotor = new GameObject( true, "Circuit servo shaft" );
			rotor.NetworkMode = NetworkMode.Never;
			rotor.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
			rotor.AddComponent<ModelRenderer>().Model = model;
		}
		displayed += (ShaftAngle - displayed) * Math.Clamp( Time.Delta * 24, 0, 1 );
		rotor.WorldTransform = new Transform( WorldTransform.PointToWorld( new Vector3( 0, 0, 0.65f ) ),
			WorldRotation * Rotation.FromAxis( Vector3.Forward, displayed ), WorldScale );
	}

	/// <summary>Says what is missing before it can move.</summary>
	public override string Describe() =>
		(Targets.Count == 0 ? "No hinge linked: place a Sandbox Motor with Start Active off, then use Link mechanisms in the spawn tool | " : "") + (WireInto( "Angle" ) is null && WireInto( "On" ) is null && (!NewPush || WireInto( "Reverse" ) is null) ? "Wire On or Angle to drive | " : "") + base.Describe();

	protected override void DefinePorts( CircuitPorts ports )
	{
		ports.Input( "Angle", CircuitType.Number );
		ports.Input( "On", CircuitType.Bool );
		ports.Input( "Reverse", CircuitType.Bool );
		ports.Setting( "Speed", CircuitType.Number );
		ports.Output( "AngleNow", CircuitType.Number );
		ports.Output( "Reached", CircuitType.Bool );
		ports.Output( "Count", CircuitType.Number );
		ports.Output( "Active", CircuitType.Bool );
		ports.Setting( "Torque", CircuitType.Number );
	}

	/// <summary>As strong as a Sandbox motor starts out.</summary>
	protected override void OnFresh() => Torque = 100000;

	// The input that switches it. On a new part Reverse alone is the switch, and turns it the other way.
	string Switch() => IsWired( "On" ) ? "On" : NewPush && !IsWired( "Angle" ) && IsWired( "Reverse" ) ? "Reverse" : null;

	protected override void Evaluate()
	{
		if ( Switch() is { } key ) power.Read( Bool( key ), ToggleOn );
	}

	// A wired On goes to the Angle, or to the hinge's far limit (Reverse: its near one; 90 degrees
	// without limits) and back to where it started while off. Without On the Angle drives.
	float Goal( HingeJoint joint, bool on )
	{
		var key = Switch();
		var reverse = key == "Reverse" || Bool( "Reverse" );
		if ( key is not null )
		{
			if ( !on ) return startAngle.TryGetValue( joint, out var start ) ? start : joint.Angle;
			if ( !IsWired( "Angle" ) )
			{
				if ( Limits( joint, out var min, out var max ) ) return reverse ? min : max;
				return reverse ? -90 : 90;
			}
		}

		var angle = (float)Number( "Angle" );
		// Reverse goes to the other end of the travel; an older part turns to the opposite angle instead.
		if ( reverse && NewPush && Limits( joint, out var low, out var high ) ) return low + high - angle;
		return reverse ? -angle : angle;
	}

	bool AllowedEnd( GameObject end )
	{
		// A stock attachment may carry its own Ownable, distinct from the prop it drives.
		return CircuitMechanism.Allowed( this, end ) && (end == end.Root || CircuitMechanism.Allowed( this, end.Root ));
	}

	// Sandbox's Motor tool is the only one that makes a hinge, and it puts its motor on the same object.
	static MotorEntity StockMotor( HingeJoint joint )
	{
		foreach ( var motor in joint.GameObject.Components.GetAll<MotorEntity>( FindMode.EverythingInSelf ) )
			if ( motor.IsValid() && motor.Joint == joint ) return motor;
		return null;
	}

	// One that starts by itself runs as soon as anybody sits down. Any other is idle until a key or a signal
	// runs it, which changes the hinge's mode, and Eligible then lets go.
	static bool Reserved( HingeJoint joint )
	{
		var motor = StockMotor( joint );
		return motor.IsValid() && motor.StartActive;
	}

	// Sandbox's motor writes its limits to the hinge only once it is used, and 100000 degrees for none.
	static bool Limits( HingeJoint joint, out float min, out float max )
	{
		var motor = StockMotor( joint );
		if ( motor.IsValid() )
		{
			min = motor.MinAngle;
			max = motor.MaxAngle;
			return motor.Limited && min <= max;
		}
		min = joint.MinAngle;
		max = joint.MaxAngle;
		return (joint.LimitEnabled ?? (min < max)) && min <= max;
	}

	public bool Eligible( HingeJoint joint )
	{
		return joint.IsValid() && joint.Active && !joint.IsBroken && float.IsFinite( joint.Angle ) && joint.Scene == Scene && joint.Body.IsValid()
			&& AllowedEnd( joint.GameObject ) && AllowedEnd( joint.Body )
			&& (joint.AnchorBody is null || AllowedEnd( joint.AnchorBody ))
			&& (joint.Object1 is null || AllowedEnd( joint.Object1 ))
			&& (joint.Object2 is null || AllowedEnd( joint.Object2 ))
			&& !Reserved( joint )
			&& (joint.Motor == HingeJoint.MotorMode.Disabled || (joint.Motor == HingeJoint.MotorMode.TargetAngle
				&& (Networking.IsHost ? driving.Contains( joint ) : Targets.Contains( joint ))));
	}

	public bool Toggle( HingeJoint item )
	{
		if ( !Networking.IsHost || !Eligible( item ) ) return false;
		for ( int i = Targets.Count - 1; i >= 0; i-- ) if ( !Eligible( Targets[i] ) ) Targets.RemoveAt( i );
		if ( !Targets.Remove( item ) )
		{
			if ( Targets.Count >= CircuitMechanism.Limit ) return false;
			Targets.Add( item );
			if ( !driving.Contains( item ) ) startAngle.Remove( item );
		}
		Selected = true;
		RunThink( 0 );
		return true;
	}

	void Release( HingeJoint joint )
	{
		if ( joint.IsValid() && joint.Motor != HingeJoint.MotorMode.TargetVelocity )
		{
			joint.Motor = HingeJoint.MotorMode.Disabled;
			joint.MaxTorque = oldTorque[joint];
			joint.TargetAngle = oldTarget[joint];
		}
		oldTorque.Remove( joint );
		oldTarget.Remove( joint );
		startAngle.Remove( joint );
		Driven.Remove( joint );
		KeepStarts();
	}

	void KeepStarts()
	{
		DrivenStart.Clear();
		foreach ( var joint in Driven ) DrivenStart.Add( joint.IsValid() && startAngle.TryGetValue( joint, out var start ) ? start : 0 );
	}

	protected override void OnDisabled()
	{
		if ( Networking.IsHost ) foreach ( var joint in driving ) Release( joint );
		driving.Clear();
		oldTorque.Clear();
		oldTarget.Clear();
		startAngle.Clear();
		if ( rotor.IsValid() ) rotor.Destroy();
		base.OnDisabled();
	}

	protected override void Think( float delta )
	{
		if ( !Networking.IsHost ) return;
		CircuitLeftHinges.Step( Scene );
		if ( Targets.Count > 0 || Time.NowDouble > setupUntil ) Selected = true;
		var previous = Targets.Count;
		if ( !Selected )
		{
			var root = GameObject.Root;
			var found = new List<HingeJoint>();
			foreach ( var hinge in root.Components.GetAll<HingeJoint>( FindMode.EverythingInSelfAndDescendants ) )
				if ( Eligible( hinge ) ) found.Add( hinge );
			var welded = CircuitPhysics.Welded( this );
			if ( welded.IsValid() && welded.Root != root )
				foreach ( var hinge in welded.Root.Components.GetAll<HingeJoint>( FindMode.EverythingInSelfAndDescendants ) )
					if ( Eligible( hinge ) ) found.Add( hinge );
			if ( found.Count == 1 ) Targets.Add( found[0] );
			if ( found.Count > 0 ) Selected = true;
		}
		var kept = DrivenStart.Count == Driven.Count;
		for ( var i = Driven.Count - 1; i >= 0; i-- )
		{
			var joint = Driven[i];
			if ( driving.Contains( joint ) ) continue;
			// On off still returns it to where the first one started, not to where the copy was made.
			if ( kept && joint.IsValid() && Targets.Contains( joint ) && float.IsFinite( DrivenStart[i] ) ) startAngle[joint] = DrivenStart[i];
			// This motor arrived with a copy or a load. Switch it off so it can be taken up again.
			if ( joint.IsValid() && Targets.Contains( joint ) && joint.Motor == HingeJoint.MotorMode.TargetAngle )
				joint.Motor = HingeJoint.MotorMode.Disabled;
			Driven.RemoveAt( i );
			if ( kept ) DrivenStart.RemoveAt( i );
		}
		for ( int i = 0; i < Targets.Count; )
		{
			var item = Targets[i];
			if ( i >= CircuitMechanism.Limit || !Eligible( item ) || Targets.IndexOf( item ) != i ) Targets.RemoveAt( i );
			else i++;
		}
		if ( previous != Targets.Count ) CircuitMechanism.Refresh( this );
		var key = Switch();
		var on = key is null || power.Read( Bool( key ), ToggleOn );
		var rate = SettingNumber( "Speed", Speed );
		var torque = SettingNumber( "Torque", Torque );
		var active = (IsWired( "Angle" ) || key is not null) && float.IsFinite( (float)Number( "Angle" ) )
			&& float.IsFinite( rate ) && float.IsFinite( torque );
		for ( var i = driving.Count - 1; i >= 0; i-- )
		{
			var joint = driving[i];
			if ( active && Targets.Contains( joint ) )
			{
				// While anybody sits on the build, an idle Sandbox motor switches the hinge off every tick.
				if ( joint.Motor == HingeJoint.MotorMode.Disabled && StockMotor( joint ).IsValid() ) joint.Motor = HingeJoint.MotorMode.TargetAngle;
				if ( joint.Motor == HingeJoint.MotorMode.TargetAngle ) continue;
			}
			Release( joint );
			driving.RemoveAt( i );
		}
		var reached = active;
		int count = 0;
		foreach ( var joint in Targets )
		{
			if ( count++ == 0 ) Set( "AngleNow", (double)joint.Angle );
			if ( !active ) continue;
			if ( !driving.Contains( joint ) )
			{
				if ( joint.Motor != HingeJoint.MotorMode.Disabled ) { reached = false; continue; }
				oldTarget[joint] = joint.TargetAngle;
				oldTorque[joint] = joint.MaxTorque;
				driving.Add( joint );
				Driven.Add( joint );
				if ( !startAngle.ContainsKey( joint ) ) startAngle[joint] = joint.Angle;
				KeepStarts();
				joint.TargetAngle = joint.Angle;
				joint.Motor = HingeJoint.MotorMode.TargetAngle;
			}
			var target = Math.Clamp( Goal( joint, on ), -360, 360 );
			if ( Limits( joint, out var min, out var max ) ) target = Math.Clamp( target, min, max );
			var step = Math.Clamp( rate, NewPush ? 0 : 1, 360 ) * (float.IsFinite( delta ) ? Math.Max( delta, 0 ) : 0);
			joint.MaxTorque = Math.Clamp( torque, 1, NewPush ? 200000 : 100000 );
			joint.TargetAngle += Math.Clamp( target - joint.TargetAngle, -step, step );
			if ( Math.Abs( target - joint.Angle ) > 1 ) reached = false;
		}
		if ( count == 0 ) Set( "AngleNow", 0.0 );
		ShaftAngle = MathF.Round( (float)Output( "AngleNow" ).Number * 2 ) * 0.5f;
		Set( "Count", (double)count );
		Set( "Reached", count > 0 && reached );
		Set( "Active", active && on && count > 0 );
	}
}
