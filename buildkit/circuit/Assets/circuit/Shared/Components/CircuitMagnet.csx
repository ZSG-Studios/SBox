/// <summary>Spring pickup, with no persistent weld or ownership transfer. A new magnet
/// (<see cref="CircuitForcePart.NewPush"/>) holds a prop by its nearest point, pulls everything joined to
/// it the same, counts a joined build as one load, and pushes away on Reverse alone. Magnets on one load
/// share its weight.</summary>
[Title( "#circuit.component.magnet" ), Icon( "attractions" )]
public sealed class CircuitMagnet : CircuitForcePart
{
	bool ownToggleOn;
	float ownThrowSpeed = 1000;
	float ownRange = 96;
	bool ownMultiple;
	[Property, ClientEditable, Title( "#circuit.setting.multiple" )] public bool Multiple { get => ownMultiple; set { if ( MayEditSettings( Rpc.Caller ) ) ownMultiple = value; } }
	int ownLimit = 4;
	[Property, ClientEditable, Range( 1, 8 ), Title( "#circuit.setting.pickup_limit" )] public int Limit { get => ownLimit; set { if ( MayEditSettings( Rpc.Caller ) ) ownLimit = value; } }
	[Property, ClientEditable, Range( 1, 512 ), Title( "#circuit.setting.range" )] public float Range { get => ownRange; set { if ( MayEditSettings( Rpc.Caller ) ) ownRange = value; } }
	float ownStrength = 2000;
	[Property, ClientEditable, Range( 0, 10000 ), Title( "#circuit.setting.pull" )] public float Strength
	{
		get => ownStrength;
		set
		{
			if ( !MayEditSettings( Rpc.Caller ) ) return;
			ownStrength = value;
			Stir();
		}
	}
	[Property, ClientEditable, Range( 0, 4000 ), Title( "#circuit.setting.throw_speed" )] public float ThrowSpeed { get => ownThrowSpeed; set { if ( MayEditSettings( Rpc.Caller ) ) ownThrowSpeed = value; } }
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

	bool throwHeld;
	double grabAfter;
	public float Reach => CircuitPhysics.Range( Math.Clamp( SettingNumber( "Range", Range ), 0, 512 ) );
	readonly List<Rigidbody> held = new();
	readonly CircuitMechanismAssembly assembly = new();
	double next;
	// Where on each held load the magnet has it, in that body's own space: fixed at pickup.
	readonly Dictionary<Rigidbody, Vector3> grips = new();
	public bool Holds( Rigidbody body ) => body.IsValid() && held.Contains( body );
	/// <summary>How many grip points it keeps.</summary>
	public int Grips => grips.Count;

	// Who is lifting each body, so magnets on one load carry its weight between them and not each all of it.
	static readonly Dictionary<Rigidbody, List<CircuitMagnet>> lifters = new();
	readonly List<Rigidbody> carrying = new();

	void Carry( Rigidbody body )
	{
		if ( !lifters.TryGetValue( body, out var list ) ) lifters[body] = list = new List<CircuitMagnet>();
		list.Add( this );
		carrying.Add( body );
	}

	void LetGo()
	{
		foreach ( var body in carrying )
			if ( lifters.TryGetValue( body, out var list ) && list.Remove( this ) && list.Count == 0 ) lifters.Remove( body );
		carrying.Clear();
	}

	int Sharing( Rigidbody body ) => lifters.TryGetValue( body, out var list ) ? Math.Max( 1, list.Count( x => x.IsValid() ) ) : 1;
	/// <summary>What it is pulling now. Host only.</summary>
	public IReadOnlyList<Rigidbody> Holding => held;

	protected override void OnDisabled()
	{
		LetGo();
		held.Clear();
		grips.Clear();
		assembly.Clear();
		next = 0;
		if ( Networking.IsHost ) Powered = false;
		base.OnDisabled();
	}
	public override bool Thinks => true;
	[Sync( SyncFlags.FromHost )] public bool Powered { get; set; }
	float glow;
	protected override void OnUpdate()
	{
		if ( !CircuitField.Uses( GameObject, "magnet" ) ) return;
		var target = Powered ? 1f : 0f;
		glow += (target - glow) * Math.Clamp( Time.Delta * 18f, 0, 1 );
		var model = GameObject.GetComponent<ModelRenderer>();
		if ( model.IsValid() ) model.Tint = Color.Lerp( new Color( 0.18f, 0.21f, 0.2f ), new Color( 1f, 0.45f, 0.05f ), glow );
	}

	/// <summary>Says what it waits for while nothing switches it on.</summary>
	public override string Describe() =>
		(WireInto( "On" ) is null && !Input( "On" ).IsOn ? "Wire On to start | " : "") + base.Describe();

	protected override void DefinePorts( CircuitPorts ports )
	{
		ports.Input( "On", CircuitType.Bool );
		ports.Setting( "Strength", CircuitType.Number );
		ports.Setting( "Range", CircuitType.Number );
		ports.Input( "Release", CircuitType.Bool );
		ports.Input( "Throw", CircuitType.Bool );
		ports.Input( "Reverse", CircuitType.Bool );
		ports.Output( "Holding", CircuitType.Bool );
		ports.Output( "Count", CircuitType.Number );
		ports.Output( "Active", CircuitType.Bool );
		ports.Input( "Filter", CircuitType.Entity );
		ports.Setting( "ThrowSpeed", CircuitType.Number );
		ports.Setting( "Multiple", CircuitType.Bool );
		ports.Setting( "Limit", CircuitType.Number );
	}

	protected override void Evaluate()
	{
		if ( !Networking.IsHost ) return;
		power.Read( Bool( "On" ), ToggleOn );
		Fling();
	}

	// How fast the magnet itself moves, where it sits: the load is braked and thrown relative to that.
	Vector3 Carried() => CircuitPhysics.Body( this ) is { } own && own.IsValid() ? own.GetVelocityAtPoint( WorldPosition ) : Vector3.Zero;

	// The point of a load that counts: a new magnet takes the nearest, so a big prop is reached and not pulled into the face.
	Vector3 Nearest( Rigidbody body ) => NewPush ? body.FindClosestPoint( WorldPosition ) : body.WorldPosition;

	Vector3 Grip( Rigidbody body )
	{
		if ( !NewPush ) return body.WorldPosition;
		if ( !grips.TryGetValue( body, out var local ) ) grips[body] = local = body.WorldTransform.PointToLocal( Nearest( body ) );
		return body.WorldTransform.PointToWorld( local );
	}

	// What a load is joined to comes with it, for a new magnet; an old one pulls only the body it grabbed.
	List<Rigidbody> LoadOf( Rigidbody body )
	{
		if ( !NewPush ) return new List<Rigidbody> { body };
		var bodies = CircuitPhysics.Joined( this, body ).Bodies;
		return IsWired( "Filter" ) ? CircuitForcer.Passing( bodies, x => FilterAllows( "Filter", x ) ) : bodies.ToList();
	}

	bool SameBuild( Rigidbody a, Rigidbody b ) => a == b || CircuitPhysics.Joined( this, a ).Members.Contains( b );

	// A new press on Throw sends what it holds out of its face and waits a second before grabbing again.
	void Fling()
	{
		var press = Bool( "Throw" );
		if ( press && !throwHeld && held.Count > 0 )
		{
			var velocity = Carried() + WorldRotation.Forward * Clean( SettingNumber( "ThrowSpeed", ThrowSpeed ), 0, 4000, 1000 );
			var thrown = new HashSet<Rigidbody>();
			foreach ( var load in held )
				if ( load.IsValid() && CircuitPhysics.MayTouch( this, load.GameObject ) )
					foreach ( var body in LoadOf( load ) )
						if ( thrown.Add( body ) ) body.Velocity = velocity;
			LetGo();
			held.Clear();
			grips.Clear();
			grabAfter = Time.NowDouble + 1;
		}
		throwHeld = press;
	}

	bool Eligible( Rigidbody body, float reach )
	{
		if ( !body.IsValid() || !body.MotionEnabled || !body.Active ) return false;
		var root = body.GameObject.Root;
		return root != GameObject.Root && root != CircuitPhysics.Welded( this )?.Root &&
			!body.GameObject.Tags.Has( "player" ) && !root.Tags.Has( "player" ) && OwnableExtensions.FindPlayer( root ) is null &&
			!ToolMode.IsWorldObject( root ) && Nearest( body ).Distance( WorldPosition ) <= reach &&
			OwnableExtensions.FindPlayer( body.GameObject ) is null && CircuitPhysics.MayTouch( this, body.GameObject ) && !assembly.Excludes( root ) &&
			FilterAllows( "Filter", CircuitPhysics.Whose( body.GameObject ) );
	}

	protected override void Think( float delta )
	{
		if ( !Networking.IsHost || (!Stirred() && Resting()) ) return;
		var reach = Reach;
		var strength = Clean( SettingNumber( "Strength", Strength ), 0,
			Math.Clamp( CircuitHost.Limits().MaxAcceleration, 0, 10000 ), 0 );
		var count = SettingBool( "Multiple", Multiple ) ? (int)Math.Clamp( SettingNumber( "Limit", (double)Limit ), 1, 8 ) : 1;
		var owner = Owner;
		var on = power.Read( Bool( "On" ), ToggleOn );
		// A new magnet with nothing on On: Reverse alone switches it on, pushing away.
		if ( NewPush && !IsWired( "On" ) && !Bool( "On" ) && Bool( "Reverse" ) ) on = true;
		Rest( !on );
		Fling();
		Powered = on && !Bool( "Release" ) && owner is not null && strength > 0 && reach > 0 && Connection.All.Any( c => c.Id == owner.Id );
		var pulling = Vector3.Zero;
		if ( !Powered )
		{
			LetGo();
			held.Clear();
			grips.Clear();
			next = 0;
		}
		else
		{
			var search = Time.NowDouble >= next && Time.NowDouble >= grabAfter && MayQuery();
			if ( (search || held.Count > 0) && !assembly.Collect( GameObject ) )
			{
				held.Clear();
				grips.Clear();
				search = false;
				next = Time.NowDouble + 0.1;
			}
			if ( search )
			{
				next = Time.NowDouble + 0.1;
				var found = Scene.FindInPhysics( new Sphere( WorldPosition, reach ) )
					.Select( x => x.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) )
					.Where( x => Eligible( x, reach ) ).Distinct()
					.OrderBy( x => Nearest( x ).Distance( WorldPosition ) ).ToList();
				var before = held.ToList();
				held.Clear();
				foreach ( var near in found )
				{
					if ( held.Count >= count ) break;
					var body = near;
					if ( NewPush )
					{
						// One load for a whole build, and it keeps the prop it had, so two near ones don't swap.
						if ( held.Any( x => SameBuild( x, near ) ) ) continue;
						body = before.FirstOrDefault( x => found.Contains( x ) && SameBuild( x, near ) ) ?? near;
					}
					held.Add( body );
				}
				foreach ( var gone in grips.Keys.Where( x => !held.Contains( x ) ).ToList() ) grips.Remove( gone );
			}
			var carried = Carried();
			for ( var i = held.Count - 1; i >= 0; i-- )
				if ( i >= count || !Eligible( held[i], reach ) ) { grips.Remove( held[i] ); held.RemoveAt( i ); }
			// Nearest first: of two loads that have since been joined, the nearer decides.
			var pulled = new HashSet<Rigidbody>();
			var loads = held.Select( x => LoadOf( x ).Where( y => pulled.Add( y ) ).ToList() ).ToList();
			var reverse = Bool( "Reverse" );
			LetGo();
			if ( !reverse )
				foreach ( var member in pulled ) Carry( member );
			for ( var i = 0; i < held.Count; i++ )
			{
				if ( loads[i].Count == 0 ) continue;
				var body = held[i];
				Vector3 pull;
				if ( reverse )
				{
					grips.Remove( body );
					pull = (body.WorldPosition - WorldPosition).Normal * strength;
				}
				else
				{
					pull = (WorldPosition + WorldRotation.Forward * 5 - Grip( body )) * 100 - (body.Velocity - carried) * 20;
					// Hold the weight up as well, so a load sits at the face and not below it.
					var weight = body.Gravity ? CircuitPhysics.Gravity( Scene ) * -body.GravityScale : Vector3.Zero;
					// Magnets on one load share the weight; new ones share the whole hold.
					var share = Sharing( body );
					pull = NewPush ? (pull + weight) / share : pull + weight / share;
				}
				if ( pull.Length > strength ) pull = pull.Normal * strength;
				pulling = pull;
				foreach ( var member in loads[i] ) CircuitPhysics.Push( member, pull );
			}
		}
		// The arrow: toward the face, or away on Reverse, at the hardest it may pull.
		var way = WorldRotation.Forward * (Bool( "Reverse" ) ? strength : -strength);
		ShowPush( pulling.IsNearZeroLength ? Vector3.Zero : way, pulling.IsNearZeroLength ? way : Vector3.Zero );
		assembly.Clear();
		Set( "Count", (double)held.Count );
		Set( "Holding", held.Count > 0 );
		Set( "Active", Powered );
	}
}
