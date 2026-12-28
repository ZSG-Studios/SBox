using Sandbox.Physics;

namespace DarkRPNext;

/// <summary>
/// Cash and inventory drops implement this interface on a component
/// of the pickup's root and call <see cref="DrnWorldPickups.RegisterPickup"/> once on the host after spawning it.
/// The game keeps it non-solid to players (touch triggers still fire), stops it hurting anyone, caps its speed,
/// merges pickups of the same kind that land close together, caps how many share an area and despawns old ones.
/// Every call below is made on the host only.
/// </summary>
public interface IDrnSafePickup
{
	/// <summary>Pickups merge only with the same kind (for example "cash").</summary>
	string PickupKind { get; }

	/// <summary>
	/// Host: move <paramref name="other"/>'s contents (same kind, nearby) into this pickup and return true; pickup handling
	/// then destroys <paramref name="other"/> without calling its <see cref="OnPickupExpired"/>. Return false to keep both.
	/// </summary>
	bool TryAbsorb( IDrnSafePickup other );

	/// <summary>Host: the game is about to destroy this pickup (too old, or over the area or server cap). Journal it here.</summary>
	void OnPickupExpired( string reason );
}

// World pickups: non-solid to players, harmless, merged, capped per area and despawned. See IDrnSafePickup.
public sealed class DrnWorldPickups : GameObjectSystem<DrnWorldPickups>, Component.IDamageable.IEvents
{
	/// <summary>Networked tag on a registered pickup's root and colliders: players only trigger it, pickups ignore each other.</summary>
	public const string PickupTag = "drn_pickup";

	private sealed class PickupEntry
	{
		public IDrnSafePickup Pickup;
		public GameObject Root;
		public RealTimeSince Age;
		public long Order;
	}

	private readonly List<PickupEntry> pickups = new();
	private RealTimeSince sincePickupTick = 10;

	/// <summary>Host: set by BuildAccess, called in the same frame a pickup appears (pick up only, no physgun).</summary>
	internal static System.Action<GameObject> Registered { get; set; }

	/// <summary>
	/// Host: put a pickup under pickup handling. Call once after it is spawned (networked). <paramref name="pickup"/> must be a
	/// component on the pickup's root object. Safe to call again; returns false when it cannot be registered.
	/// </summary>
	public static bool RegisterPickup( IDrnSafePickup pickup )
	{
		if ( !Networking.IsHost || pickup is not Component component || !component.IsValid() ) return false;
		if ( Current is not { } system || component.Scene != system.Scene ) return false;
		var root = component.GameObject.Root;
		if ( system.pickups.Any( x => x.Root == root ) ) return true;

		system.pickups.Add( new PickupEntry { Pickup = pickup, Root = root, Age = 0, Order = ++system.order } );
		if ( rules.PickupsOn ) SetPickupTag( root, true );
		Registered?.Invoke( root );
		return true;
	}

	/// <summary>True when <paramref name="go"/>'s root is a registered, protected pickup (any machine).</summary>
	public static bool IsPickup( GameObject go ) => go.IsValid() && go.Root.Tags.Has( PickupTag );

	private static void SetPickupTag( GameObject root, bool on )
	{
		SetTag( root, PickupTag, on );
		foreach ( var collider in root.Components.GetAll<Collider>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( collider.GameObject != root ) SetTag( collider.GameObject, PickupTag, on );
		}
	}

	private void PickupTick( WorldPickupRules current )
	{
		pickups.RemoveAll( x => x.Pickup is not Component c || !c.IsValid() || !x.Root.IsValid() || x.Root.IsDestroyed );
		if ( pickups.Count == 0 ) return;

		var on = current.PickupsOn;
		foreach ( var entry in pickups )
		{
			if ( entry.Root.Tags.Has( PickupTag ) != on ) SetPickupTag( entry.Root, on );
		}
		if ( !on ) return;

		foreach ( var entry in pickups ) LimitPickupSpeed( entry.Root, current.PickupMaxSpeed );

		if ( sincePickupTick < 0.25f ) return;
		sincePickupTick = 0;

		// Oldest first: an older pickup absorbs newer ones and survives caps longest.
		pickups.Sort( ( a, b ) => a.Order.CompareTo( b.Order ) );

		if ( current.PickupLifetime > 0 )
		{
			foreach ( var entry in pickups.Where( x => x.Age > current.PickupLifetime ).ToList() )
				Expire( entry, $"older than {current.PickupLifetime} s" );
		}

		if ( current.PickupMergeRadius > 0 ) MergeNear( current.PickupMergeRadius );

		if ( current.PickupsPerArea > 0 && current.PickupAreaRadius > 0 )
		{
			foreach ( var entry in pickups.ToList() )
			{
				if ( !Alive( entry ) ) continue;
				var area = pickups.Where( x => Alive( x ) && Near( x, entry, current.PickupAreaRadius ) ).ToList();
				var extra = area.Count - current.PickupsPerArea;
				// Over the area cap: fold the newest into an older one of the same kind, else remove the oldest.
				for ( var i = area.Count - 1; i >= 0 && extra > 0; i-- )
				{
					var newest = area[i];
					var into = area.Take( i ).FirstOrDefault( x => Alive( x ) && x.Pickup.PickupKind == newest.Pickup.PickupKind );
					if ( into is not null && Absorb( into, newest ) ) extra--;
				}
				foreach ( var oldest in area.Where( Alive ).Take( Math.Max( 0, extra ) ).ToList() )
					Expire( oldest, $"more than {current.PickupsPerArea} pickups within {current.PickupAreaRadius} units" );
			}
		}

		if ( current.MaxPickupsTotal > 0 )
		{
			var alive = pickups.Where( Alive ).ToList();
			foreach ( var entry in alive.Take( Math.Max( 0, alive.Count - current.MaxPickupsTotal ) ).ToList() )
				Expire( entry, $"more than {current.MaxPickupsTotal} pickups on the server" );
		}

		pickups.RemoveAll( x => !Alive( x ) );
	}

	private void MergeNear( int radius )
	{
		for ( var i = 0; i < pickups.Count; i++ )
		{
			var keep = pickups[i];
			if ( !Alive( keep ) ) continue;
			for ( var j = i + 1; j < pickups.Count; j++ )
			{
				var other = pickups[j];
				if ( !Alive( other ) || other.Pickup.PickupKind != keep.Pickup.PickupKind || !Near( keep, other, radius ) ) continue;
				// Merge once both have landed: a pickup still flying past is left alone.
				if ( Speed( other.Root ) > 30f ) continue;
				Absorb( keep, other );
			}
		}
	}

	private static bool Absorb( PickupEntry into, PickupEntry other )
	{
		bool merged;
		try { merged = into.Pickup.TryAbsorb( other.Pickup ); }
		catch ( Exception e ) { Log.Warning( $"[drn.pickups] pickup merge failed: {e.Message}" ); merged = false; }
		if ( !merged ) return false;
		other.Root.Destroy();
		return true;
	}

	private static void Expire( PickupEntry entry, string reason )
	{
		if ( !Alive( entry ) ) return;
		try { entry.Pickup.OnPickupExpired( reason ); }
		catch ( Exception e ) { Log.Warning( $"[drn.pickups] pickup expiry hook failed: {e.Message}" ); }
		Log.Info( $"[drn.pickups] removed pickup {entry.Root.Name} ({entry.Pickup.PickupKind}): {reason}" );
		entry.Root.Destroy();
	}

	private static bool Alive( PickupEntry entry ) => entry.Root.IsValid() && !entry.Root.IsDestroyed;

	private static bool Near( PickupEntry a, PickupEntry b, int radius ) =>
		a.Root.WorldPosition.DistanceSquared( b.Root.WorldPosition ) <= (float)radius * radius;

	private static float Speed( GameObject root )
	{
		var speed = 0f;
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( body.MotionEnabled ) speed = MathF.Max( speed, body.Velocity.Length );
		}
		return speed;
	}

	private static void LimitPickupSpeed( GameObject root, int maxSpeed )
	{
		if ( maxSpeed <= 0 ) return;
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( !body.MotionEnabled ) continue;
			var speed = body.Velocity.Length;
			if ( speed > maxSpeed ) body.Velocity = body.Velocity * (maxSpeed / speed);
			if ( body.AngularVelocity.Length > 20f ) body.AngularVelocity = body.AngularVelocity.Normal * 20f;
		}
	}

	// These tags are a compatibility contract, not an installation of the Safeguard addon.
	public const string GhostTag = "drn_ghost";
	public const string FixtureTag = "drn_fixture";
	private static readonly string[] playerTags = ["player", "playercontroller"];
	private static WorldPickupRules rules = WorldPickupRules.Defaults;
	internal static string RulesSource { get; set; } = "defaults";
	internal static void Apply( WorldPickupRules next ) => rules = next;
	private long order;
	private RealTimeSince sinceRulesCheck = 10;

	public DrnWorldPickups( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishFixedUpdate, 10, TickDrops, "World pickup lifecycle" );
		Listen( Stage.FinishUpdate, 10, EnsureCollisionRule, "World pickup contacts" );
	}

	private void TickDrops()
	{
		if ( Networking.IsHost && Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor ) PickupTick( rules );
	}

	void Component.IDamageable.IEvents.OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( e is null || e.Cancelled || !Networking.IsHost || !rules.PickupsOn || !e.Victim.IsValid()
			|| e.Victim.Components.Get<Player>() is null || e.DamageInfo is not { } hit ) return;
		if ( !IsPickup( hit.Attacker ) && !IsPickup( hit.Weapon ) ) return;
		e.Cancelled = true;
		e.AcceptedDamage = 0;
	}

	private static void SetTag( GameObject go, string tag, bool on )
	{
		if ( on ) go.Tags.Add( tag );
		else go.Tags.Remove( tag );
	}

	private void EnsureCollisionRule()
	{
		if ( !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || sinceRulesCheck < 1f ) return;
		sinceRulesCheck = 0;
		var world = Scene.PhysicsWorld;
		if ( world is null || !world.IsValid ) return;
		var current = world.CollisionRules;
		if ( current is null ) return;

		var missing = world.GetCollisionRule( PickupTag, PickupTag ) != CollisionRules.Result.Ignore;
		foreach ( var tag in playerTags )
		{
			if ( world.GetCollisionRule( tag, PickupTag ) != CollisionRules.Result.Trigger ) missing = true;
		}
		if ( !missing ) return;

		var next = new CollisionRules
		{
			Defaults = new Dictionary<string, CollisionRules.Result>( current.Defaults ?? new() ),
			Pairs = new Dictionary<CollisionRules.Pair, CollisionRules.Result>( current.Pairs ?? new() ),
		};
		foreach ( var tag in playerTags )
		{
			// Players walk through pickups but still touch them, so a pickup can be collected by its trigger.
			next.Pairs[new CollisionRules.Pair( tag, PickupTag )] = CollisionRules.Result.Trigger;
		}
		// Pickups never stack on or shove each other; they still land on the world and on props.
		next.Pairs[new CollisionRules.Pair( PickupTag, PickupTag )] = CollisionRules.Result.Ignore;
		world.CollisionRules = next;
	}

}
