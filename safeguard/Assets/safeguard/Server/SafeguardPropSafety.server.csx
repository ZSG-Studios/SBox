/// <summary>
/// Host-only state for one player-made root, added by <see cref="SafeguardPhysics"/> (never saved, cloned or networked).
/// Hears the physgun and carry events Sandbox sends to the held root and clamps throws. Collisions are fed to it:
/// Steam's scripts cannot name the engine's collision type. The ghost itself is the networked tag <see cref="SafeguardPhysics.GhostTag"/>, so clients need no copy of this.
/// </summary>

public sealed class SafeguardPropSafety : Component, IPhysgunEvent, ICarryEvent
{
	public int Holders;
	public bool SpawnCheck = true;
	public bool Ghosted;
	public string GhostReason;
	public RealTimeSince SinceGhosted;
	public RealTimeSince SinceAdopted;
	public RealTimeSince SinceReleased = 1000;
	public int Collisions;
	public long Order;

	// Host bookkeeping for the guards.
	public Connection LastHolder;
	public bool WasHeld;
	public bool WasNoclip;
	/// <summary>How fast the floor under its holder moved when the hold began: letting go of something aboard a
	/// craft is no throw.</summary>
	public Vector3 Carrier;
	/// <summary>How fast the floor under its holder moves, kept from when it was let go.</summary>
	public Vector3 LetGo;
	/// <summary>Let go of fast, measured against that floor: thrown, not set down.</summary>
	public bool Thrown;
	/// <summary>Since it last moved fast enough for a throw not to be over.</summary>
	public RealTimeSince SinceFast = 1000;
	public Vector3? LastPosition;
	/// <summary>Who was inside it, or about to be hit, when it became a ghost.</summary>
	public readonly List<Player> Caught = new();
	public float Settle = 0.5f;
	public RealTimeSince SinceSolid = 1000;
	public RealTimeSince SinceMoving = 1000;

	/// <summary>Host: a physgun or carry holds this root, from Sandbox's synced grab state (set every tick).</summary>
	public bool HeldBySync;

	public bool Held => Holders > 0 || HeldBySync;

	// What the tick asks of every prop, looked up once and kept: a walk of the prop's tree each time is what
	// the tick cost most.
	readonly List<Rigidbody> bodies = new();
	int children = -1;
	double readAt;
	double readTick = -1;
	float span = -1;
	Vector3 spanScale;

	/// <summary>Its bodies, disabled ones left out. A prop near, under or in the hand of anyone is looked through
	/// each tick (<see cref="Forget"/>). Any other keeps the list until its children change or a body goes, or its
	/// own beat within a second comes round. Read what the bodies are doing from them, never from before. Do not
	/// change the list.</summary>
	public List<Rigidbody> Bodies()
	{
		var count = GameObject.Children.Count;
		// One just taken up may still be growing its bodies: once a tick then.
		var fresh = bodies.Count > 0 && count == children && (SinceAdopted >= 1 ? RealTime.Now < readAt : readTick == Time.NowDouble);
		if ( fresh )
			foreach ( var body in bodies )
				if ( !body.IsValid() || !body.Active || body.GameObject.Root != GameObject ) fresh = false;
		if ( fresh ) return bodies;
		children = count;
		readAt = RealTime.Now + 0.5 + Order % 25 * 0.02;
		readTick = Time.NowDouble;
		span = -1;
		bodies.Clear();
		bodies.AddRange( GameObject.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) );
		return bodies;
	}

	/// <summary>It was hardly moving when last asked. It then takes more to say otherwise, so a build at rest on
	/// springs does not flicker in and out of a limit.</summary>
	public bool Resting;

	public bool Still()
	{
		var speed = Resting ? 20f : 5f;
		var spin = Resting ? 0.6f : 0.2f;
		var still = true;
		foreach ( var body in Bodies() )
			if ( body.MotionEnabled && (body.Velocity.Length > speed || body.AngularVelocity.Length > spin) ) still = false;
		return Resting = still;
	}

	/// <summary>Look the bodies up again at the next ask.</summary>
	public void Forget()
	{
		readAt = 0;
		readTick = -1;
	}

	/// <summary>No two points of it are further apart than this. Call <see cref="Bodies"/> first: this does not, so
	/// it may be asked while the list is walked.</summary>
	public float Span()
	{
		if ( span >= 0 && spanScale == GameObject.WorldScale ) return span;
		spanScale = GameObject.WorldScale;
		// What is drawn and what physics has: the bounds of an object need not hold its colliders.
		var box = GameObject.GetBounds();
		foreach ( var body in bodies )
			if ( body.IsValid() && body.PhysicsBody is { } physical ) box = box.AddBBox( physical.GetBounds() );
		return span = box.Size.Length;
	}

	protected override void OnAwake()
	{
		Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned | ComponentFlags.Hidden;
	}

	public void OnPhysgunPickup() => Holders++;

	public void OnPhysgunDrop() => Release();

	public void OnCarryPickup( Player player ) => Holders++;

	public void OnCarryDrop( Player player, bool thrown ) => Release();

	private void Release()
	{
		Holders = Math.Max( 0, Holders - 1 );
		SinceReleased = 0;
	}

	/// <summary>Host: forget holders when nobody has handled the root for a while (a missed drop event).</summary>
	public void ForgetStaleHolders()
	{
		if ( Holders > 0 && DamageBlame.GetThrownVelocity( GameObject ) is null ) Holders = 0;
	}

	/// <summary>Sandbox gives addons no collision events: a host game that has them, such as DarkRP Next, calls this once per collision start.</summary>
	public void RecordCollision()
	{
		if ( Networking.IsHost && Active && Scene == Game.ActiveScene && Collisions < int.MaxValue ) Collisions++;
	}
}
