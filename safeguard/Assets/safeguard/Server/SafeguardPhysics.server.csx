/// <summary>Single scene service owned by SafeguardHost. No additional global listener.</summary>
public sealed class SafeguardPhysics
{
	readonly SafeguardGhosting ghosting = new();
	readonly SafeguardFixtures fixtures = new();
	readonly SafeguardMotionGuards guards = new();
	/// <summary>Everything joined, links and ropes too: what sharing covers.</summary>
	public SafeguardGroups Groups { get; set; } = new();
	private readonly List<SafeguardPropSafety> tracked = new();
	// Steps taken. The half-second jobs each have their own step within the half second, or their costs pile up in one.
	long step;
	RealTimeSince sinceView;
	long order;
	Scene Scene;
	readonly SafeguardPhysicsRules rules = new();
	public SafeguardPhysicsRules Rules => rules;
	readonly SafeguardPickups pickups = new();

	/// <summary>Set by a timing case; null otherwise. See <see cref="SafeguardCost"/>.</summary>
	public SafeguardCost Cost;

	public void Start( Scene scene )
	{
		Scene = scene;
	}

	public void Stop()
	{
		if ( !Scene.IsValid() || Scene.IsDestroyed ) return;
		foreach ( var safety in Scene.GetAllComponents<SafeguardPropSafety>().ToArray() )
		{
			if ( !safety.IsValid() ) continue;
			if ( safety.Ghosted ) SafeguardGhosting.SetGhost( safety, false, null );
			safety.Destroy();
		}
		fixtures.Stop();
		Scene = null;
	}

	public bool Track( GameObject go ) => Networking.IsHost && Scene.IsValid() && go.IsValid() &&
		go.Scene == Scene && TrackNow( go );

	public void Frame()
	{
		// The host's own view, should the hook that makes it have been refused.
		if ( sinceView >= 1 )
		{
			sinceView = 0;
			SafeguardGhostView.For( Scene );
		}
		if ( Networking.IsHost && Scene.IsValid() && Scene == Game.ActiveScene && rules.GuardsOn ) guards.LagGuard( tracked, rules );
	}

	/// <summary>Delegate form, for callers that do not need to survive a script reload.</summary>
	public bool RegisterPickup( GameObject root, string kind, System.Func<GameObject, bool> absorb,
		System.Action<string> expire ) => RegisterPickup( root, kind, new SafeguardPickupDelegates( absorb, expire ) );

	public bool RegisterPickup( GameObject root, string kind, SafeguardPickupHooks hooks )
	{
		if ( !Networking.IsHost || !root.IsValid() || root.IsDestroyed || root.Root != root ||
			root.Scene != Scene || root.Tags.Has( FixtureTag() ) || SafeguardPhysicsTags.IsPlayer( root ) ) return false;
		if ( !pickups.Register( root, kind, hooks ) ) return false;
		SafeguardGhosting.ReleaseProp( root );
		return true;
	}

	public bool Protect( GameObject go ) => fixtures.Protect( Scene, go, rules );
	public void Damage( Component.IDamageable.DamageEvent e ) => SafeguardDamage.Apply( e, rules );

	public static string GhostTag() => SafeguardPhysicsTags.GhostTag();
	public static string PickupTag() => SafeguardPhysicsTags.PickupTag();
	public static string FixtureTag() => SafeguardPhysicsTags.FixtureTag();
	public static string VehicleGhostTag() => SafeguardPhysicsTags.VehicleGhostTag();
	public static void SetTag( GameObject go, string tag, bool on ) => SafeguardPhysicsTags.SetTag( go, tag, on );
	public static float Speed( GameObject root ) => SafeguardBodies.Speed( root );
	public static void Freeze( GameObject root ) => SafeguardBodies.Freeze( root );
	public static bool IsWeapon( GameObject root ) => SafeguardBodies.IsWeapon( root );
	public static string BlockReason( DamageInfo damage, Player victim, SafeguardPhysicsRules current )
		=> SafeguardDamage.BlockReason( damage, victim, current );

	private bool TrackNow( GameObject go )
	{
		if ( !go.IsValid() ) return false;
		var safety = Adopt( go.Root );
		if ( !safety.IsValid() ) return false;
		// A real spawn, not an old prop taken up again after a load.
		if ( safety.SinceAdopted < 1 ) safety.SpawnCheck = true;
		var current = rules;
		if ( !(current.Enabled && current.Ghosting && current.GhostOnSpawn) || safety.Ghosted ) return true;
		// Ghost in the same frame, before the first physics step can shove a player; the next tick unghosts
		// it again if its real shape turns out to be clear of everyone.
		var bounds = go.Root.GetBounds();
		foreach ( var player in Scene.GetAllComponents<Player>() )
		{
			if ( !player.IsValid() || player.Health <= 0 || !SafeguardGhosting.Collides( player ) || !SafeguardGhosting.Body( player ).Overlaps( bounds ) ) continue;
			SafeguardGhosting.SetGhost( safety, true, "spawned inside a player" );
			break;
		}
		return true;
	}

	private SafeguardPropSafety Adopt( GameObject root )
	{
		if ( !root.IsValid() || root.IsDestroyed || SafeguardPhysicsTags.IsPlayer( root ) ||
			root.GetComponent<Player>( true ).IsValid() ) return null;
		if ( root.Tags.Has( PickupTag() ) || pickups.Contains( root ) ) return null;
		if ( root.Tags.Has( FixtureTag() ) ) return null;
		var safety = root.GetComponent<SafeguardPropSafety>( true );
		// One taken up before is not searched through again, twice a second, for a weapon or a body.
		if ( safety is null && (IsWeapon( root ) || root.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is null) ) return null;
		if ( SafeguardBodies.IsCityRoot( root ) )
		{
			// Locked after it was adopted (map props at startup): hand it back to the city as it was.
			if ( safety is not null )
			{
				if ( safety.Ghosted ) SafeguardGhosting.SetGhost( safety, false, null );
				safety.Destroy();
			}
			return null;
		}
		if ( safety is not null ) return safety;
		safety = root.AddComponent<SafeguardPropSafety>();
		safety.Order = ++order;
		safety.SinceAdopted = 0;
		safety.SpawnCheck = false;
		// Copied from a ghosted original (duplicator, save): judged afresh like a new spawn.
		if ( root.Tags.Has( GhostTag() ) ) safety.Ghosted = true;
		return safety;
	}

	private void AdoptOwned()
	{
		foreach ( var ownable in Scene.GetAllComponents<Ownable>() )
		{
			if ( ownable.IsValid() && ownable.GameObject.IsRoot ) Adopt( ownable.GameObject );
		}
	}

	public void FixedTick()
	{
		if ( !Networking.IsHost || Scene is null || Scene.IsDestroyed || Scene != Game.ActiveScene ) return;
		var current = rules;
		ghosting.Cost = Cost;
		Cost?.Start();
		var period = Math.Max( 5, (int)MathF.Round( 0.5f / Time.Delta ) );
		var beat = step++ % period;
		pickups.Tick( current );
		fixtures.Tick( Scene, current, guards.LogState, beat == period / 3 );
		Cost?.Mark( "pickups" );
		if ( beat == 0 ) AdoptOwned();
		Cost?.Mark( "adopt" );
		CollectTracked();
		Cost?.Mark( "list" );

		if ( !current.Enabled )
		{
			foreach ( var safety in tracked )
				if ( safety.Ghosted ) SafeguardGhosting.SetGhost( safety, false, null );
			return;
		}

		ghosting.Collect( Scene, tracked, fixtures, current );
		ghosting.Evaluate( tracked, current, guards.Bodies );
		if ( current.ThrowOn )
			foreach ( var safety in ghosting.Busy )
				if ( safety.SinceReleased <= SafeguardMotionGuards.ThrowWindow ) guards.LimitThrow( safety, current );
		Cost?.Mark( "throw" );
		if ( current.GuardsOn ) guards.Guard( tracked, current, beat == period * 2 / 3 );
		Cost?.Mark( "guard" );
	}

	private void CollectTracked()
	{
		tracked.Clear();
		foreach ( var safety in Scene.GetAllComponents<SafeguardPropSafety>() )
		{
			if ( safety.IsValid() && !safety.GameObject.IsDestroyed ) tracked.Add( safety );
		}
	}
}
