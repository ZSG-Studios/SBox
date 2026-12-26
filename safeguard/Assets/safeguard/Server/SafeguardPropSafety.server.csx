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
