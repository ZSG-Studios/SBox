/// <summary>
/// Props are solid unless one is about to hit, trap or lift a player who is not safe from whoever moves it.
/// The build is judged as one and only the parts at that player become passable; a part someone else stands
/// on never does, and the build is braked instead. Touching, leaning on, walking on, riding and sitting in
/// leave props solid.
/// </summary>
public sealed class SafeguardGhosting
{
	/// <summary>A prop someone holds or drives threatens above this speed towards a player, in units per second.</summary>
	const float Handled = 5;
	/// <summary>Seconds of the prop's own movement it is looked ahead by.</summary>
	const float Ahead = 0.1f;
	/// <summary>Seconds at rest after which someone who walked into a ghost no longer keeps it one.</summary>
	const float WalkedIn = 3;

	private readonly Dictionary<GameObject, List<Player>> near = new();
	private readonly Dictionary<GameObject, List<Player>> stuck = new();
	private readonly Dictionary<GameObject, List<Player>> standing = new();
	private readonly Dictionary<GameObject, List<Player>> holders = new();
	private readonly List<Player> players = new();
	private readonly HashSet<GameObject> fixtureContacts = new();
	private readonly HashSet<GameObject> heldRoots = new();
	private float margin = 32;

	public void Collect( Scene scene, List<SafeguardPropSafety> tracked, SafeguardFixtures fixtures, SafeguardPhysicsRules current )
	{
		// The faster something moves, the further out it has to be seen.
		var fastest = 0f;
		foreach ( var safety in tracked )
			if ( safety.IsValid() ) fastest = MathF.Max( fastest, SafeguardBodies.Speed( safety.GameObject ) );
		margin = Math.Clamp( fastest * Ahead + 4, 32, 420 );
		CollectPlayers( scene );
		CollectHeld( scene );
		if ( current.FixturesOn && current.AntiPush ) fixtures.CollectFixtureContacts( scene, fixtureContacts );
		else fixtureContacts.Clear();
	}

	private void CollectPlayers( Scene scene )
	{
		players.Clear();
		near.Clear();
		stuck.Clear();
		standing.Clear();
		foreach ( var player in scene.GetAllComponents<Player>() )
		{
			if ( !player.IsValid() || player.GameObject.IsDestroyed || player.Health <= 0 ) continue;
			// Someone in a seat is part of what they sit in: nothing pushes them, and they stand on nothing.
			// Neither a seated nor a noclipping player can be pushed.
			if ( !Collides( player ) ) continue;
			players.Add( player );

			foreach ( var root in PropsIn( scene, PlayerBox( player, margin ), player ) ) Note( near, root, player );
			foreach ( var root in PropsIn( scene, Body( player ), player ) ) Note( stuck, root, player );

			var ground = player.Controller?.GroundObject;
			if ( ground.IsValid() && ground.Root.Components.Get<SafeguardPropSafety>() is not null )
				Note( standing, ground.Root, player );
		}
	}

	static List<GameObject> PropsIn( Scene scene, BBox box, Player player )
	{
		var found = new List<GameObject>();
		foreach ( var go in scene.FindInPhysics( box ) )
		{
			if ( !go.IsValid() ) continue;
			var root = go.Root;
			if ( root != player.GameObject.Root && root.GetComponent<SafeguardPropSafety>( true ) is not null ) found.Add( root );
		}
		return found;
	}

	static void Note( Dictionary<GameObject, List<Player>> into, GameObject root, Player player )
	{
		if ( !into.TryGetValue( root, out var list ) ) into[root] = list = new List<Player>();
		if ( !list.Contains( player ) ) list.Add( player );
	}

	public static bool Collides( Player player ) => !player.GameObject.Tags.Has( "noclip" ) &&
		!player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid();

	/// <summary>Just inside a player's body: what only touches, or lies under their feet, is outside it.</summary>
	public static BBox Body( Player player )
	{
		var controller = player.Controller;
		var half = (controller?.BodyRadius ?? 16f) * 0.5f - 0.5f;
		var height = controller?.CurrentHeight ?? 72f;
		var origin = player.WorldPosition;
		return new BBox( origin + new Vector3( -half, -half, 8 ), origin + new Vector3( half, half, height - 2 ) );
	}

	/// <summary>
	/// Roots a player holds right now, from Sandbox's synced grab state. The physgun and carry events reach only the
	/// machine that simulates the prop, so the host also asks every physgun and carry directly.
	/// </summary>
	private void CollectHeld( Scene scene )
	{
		heldRoots.Clear();
		holders.Clear();
		if ( !Networking.IsHost || scene != Game.ActiveScene ) return;
		foreach ( var carry in scene.GetAllComponents<PlayerCarry>() )
		{
			if ( carry.IsValid() && carry.Held.IsValid() ) Holds( carry, carry.Held.Root );
		}
		foreach ( var physgun in scene.GetAllComponents<Physgun>() )
		{
			if ( !physgun.IsValid() || !physgun.Active ) continue;
			// Mirror Physgun.IsGrabbing. A valid hover only counts during a pull.
			var grab = physgun._state;
			if ( (grab.Active || grab.Pulling) && grab.IsValid() ) Holds( physgun, grab.GameObject.Root );
			var hover = physgun._stateHovered;
			if ( hover.Pulling && hover.IsValid() ) Holds( physgun, hover.GameObject.Root );
		}
	}

	void Holds( Component tool, GameObject root )
	{
		heldRoots.Add( root );
		if ( tool.GameObject.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors ) is { } player ) Note( holders, root, player );
	}

	public static BBox PlayerBox( Player player, float margin )
	{
		var controller = player.Controller;
		var radius = (controller?.BodyRadius ?? 16f) * 0.5f + margin;
		var height = (controller?.CurrentHeight ?? 72f) + margin;
		var origin = player.WorldPosition;
		return new BBox( origin + new Vector3( -radius, -radius, -margin ), origin + new Vector3( radius, radius, height ) );
	}

	/// <summary>Note where a player is to a prop this tick: near it, stuck inside it, or standing on it. What
	/// <see cref="Collect"/> finds by physics; tests say it directly.</summary>
	public void Meet( GameObject root, Player player, bool stands, bool inside )
	{
		if ( !players.Contains( player ) ) players.Add( player );
		Note( near, root, player );
		if ( inside ) Note( stuck, root, player );
		if ( stands ) Note( standing, root, player );
	}

	// What one tick decides: which roots become passable, why, and for whom.
	readonly Dictionary<GameObject, string> reasons = new();
	readonly Dictionary<GameObject, List<Player>> threatened = new();

	public void Evaluate( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current, SafeguardBodyGroups groups )
	{
		reasons.Clear();
		threatened.Clear();
		foreach ( var safety in tracked ) Watch( safety );

		var judged = new HashSet<GameObject>();
		foreach ( var safety in tracked )
		{
			var root = safety.GameObject;
			// Judged alone: what was just spawned or set down is not to take a build's deck away with it.
			if ( current.Ghosting && current.GhostOnSpawn && safety.SpawnCheck && stuck.ContainsKey( root ) )
				Threaten( root, "spawned inside a player", stuck[root][0] );
			safety.SpawnCheck = false;

			if ( judged.Contains( root ) || !Matters( safety, current ) ) continue;
			groups.Refresh( root.Scene );
			var group = groups.Of( root );
			foreach ( var part in group ) judged.Add( part );
			Judge( group, current );
		}

		foreach ( var safety in tracked ) Apply( safety );
	}

	// Release, last holder and movement by position.
	void Watch( SafeguardPropSafety safety )
	{
		var root = safety.GameObject;
		safety.ForgetStaleHolders();
		var moving = false;
		var movable = false;
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( !body.MotionEnabled ) continue;
			movable = true;
			moving |= body.Velocity.Length > Handled;
		}
		// A real grab unfreezes; pointing the beam at a frozen prop holds nothing.
		safety.HeldBySync = movable && heldRoots.Contains( root );
		if ( moving ) safety.SinceMoving = 0;

		if ( safety.Held && holders.TryGetValue( root, out var by ) && by[0].Network.Owner is { } holder ) safety.LastHolder = holder;
		if ( safety.WasHeld && !safety.Held ) safety.SinceReleased = 0;
		safety.WasHeld = safety.Held;

		// Set down somewhere by position, as Drive without physics and Align do: judged like a spawn.
		var noclip = root.Tags.Has( "noclip" );
		if ( !movable && safety.LastPosition is { } last && (root.WorldPosition.Distance( last ) > 1 || safety.WasNoclip && !noclip) )
			safety.SpawnCheck = true;
		safety.LastPosition = root.WorldPosition;
		safety.WasNoclip = noclip;
	}

	// Whether this prop could be a threat at all, before any joints are read.
	bool Matters( SafeguardPropSafety safety, SafeguardPhysicsRules current )
	{
		var root = safety.GameObject;
		if ( safety.Held ) return players.Count > 0;
		if ( current.AntiPush && fixtureContacts.Contains( root ) && SafeguardBodies.HorizontalSpeed( root ) > current.PushSpeed ) return true;
		if ( !near.ContainsKey( root ) && !standing.ContainsKey( root ) ) return false;
		return safety.SinceMoving < 0.5f || stuck.ContainsKey( root ) && SafeguardUse.Driver( root ) is not null;
	}

	void Judge( List<GameObject> group, SafeguardPhysicsRules current )
	{
		var parts = group.Select( x => x.Components.Get<SafeguardPropSafety>() ).Where( x => x.IsValid() ).ToList();
		var holding = group.SelectMany( x => holders.TryGetValue( x, out var by ) ? by : new List<Player>() ).ToList();
		var held = parts.Any( x => x.Held );
		var driven = group.Any( x => SafeguardUse.Driver( x ) is not null );
		var movers = SafeguardUse.Movers( group, holding.Where( x => x.Network.Owner is not null ).Select( x => x.Network.Owner ).ToList() );
		var host = SafeguardHost.For( group[0].Scene );
		// Safe: the one who moves it, or a player who shared all their builds with every mover. Never the
		// other way round, or an attacker would only have to share with their victim.
		bool Safe( Player player ) => holding.Count == 1 && holding[0] == player || movers.Count > 0 &&
			player.Network.Owner is { } who && movers.All( x => x == who || host.IsValid() && host.SharesAll( who, x ) );
		bool Ridden( GameObject part, Player except ) => standing.TryGetValue( part, out var on ) && on.Any( x => x != except );
		// Once per build, not once per part.
		var exposed = players.Where( x => !Safe( x ) ).ToList();
		var riders = new HashSet<Player>();
		foreach ( var part in group )
			if ( standing.TryGetValue( part, out var on ) )
				foreach ( var rider in on ) riders.Add( rider );

		var handled = held && current.GhostHeld || driven;
		var floor = handled ? Handled : current.PushSpeed;
		foreach ( var safety in parts )
		{
			var root = safety.GameObject;
			// A driven vehicle may hit players where the server allows it.
			if ( current.AllowVehicleDamage && SafeguardBodies.DrivenVehicle( root ) ) continue;

			foreach ( var player in exposed )
			{
				if ( riders.Contains( player ) )
				{
					// Lifting: the floor gives way at once when someone holds or drives it, or threw it.
					if ( !standing.TryGetValue( root, out var on ) || !on.Contains( player ) ) continue;
					var lift = current.AntiClimb && (held || driven) ? "held under a player"
						: current.AntiSurf && DamageBlame.GetThrownVelocity( root ) is not null && SafeguardBodies.Speed( root ) > current.SurfSpeed
							? "thrown under a player" : null;
					if ( lift is not null && !Ridden( root, player ) ) Threaten( root, lift, player );
					continue;
				}

				var close = near.TryGetValue( root, out var list ) && list.Contains( player );
				var reach = held && current.Ghosting && current.GhostHeld;
				if ( !close && !reach ) continue;
				if ( held && current.Ghosting && stuck.TryGetValue( root, out var caught ) && caught.Contains( player ) )
				{
					Threaten( root, "held into a player", player );
					continue;
				}
				if ( !current.AntiPush && !reach ) continue;

				var coming = Approach( root, player );
				var width = (player.Controller?.BodyRadius ?? 16f) * 0.5f + 2;
				var within = coming.Distance <= width + MathF.Max( 0, coming.Toward ) * Ahead ||
					reach && (current.GhostHeldRadius <= 0 || coming.Distance <= current.GhostHeldRadius);
				// A ghost stays one until the prop has clearly stopped coming.
				var speed = safety.Ghosted ? floor * 0.5f : floor;
				if ( !within || coming.Toward <= speed || !held && !driven && coming.Relative <= speed ) continue;

				// Ridden by someone else: slow the whole build towards this player instead of dropping the rider.
				if ( riders.Count > (riders.Contains( player ) ? 1 : 0) ) Brake( group, coming.Direction, current.PushSpeed * 0.5f );
				if ( !Ridden( root, player ) ) Threaten( root, "pushing a player", player );
			}

			if ( current.AntiPush && fixtureContacts.Contains( root ) && !standing.ContainsKey( root ) &&
				SafeguardBodies.HorizontalSpeed( root ) > current.PushSpeed ) Threaten( root, "pushing a city fixture", null );
		}
	}

	void Threaten( GameObject root, string reason, Player player )
	{
		reasons[root] = reason;
		if ( !threatened.TryGetValue( root, out var list ) ) threatened[root] = list = new();
		if ( player.IsValid() ) list.Add( player );
	}

	static void Brake( List<GameObject> group, Vector3 direction, float keep )
	{
		foreach ( var part in group )
			foreach ( var body in part.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( !body.MotionEnabled ) continue;
				var toward = Vector3.Dot( body.Velocity, direction );
				if ( toward <= keep ) continue;
				body.Velocity -= direction * (toward - keep);
				body.AngularVelocity *= 0.5f;
			}
	}

	void Apply( SafeguardPropSafety safety )
	{
		var root = safety.GameObject;
		var inside = stuck.TryGetValue( root, out var found ) ? found : null;
		if ( reasons.TryGetValue( root, out var reason ) )
		{
			if ( !safety.Ghosted )
			{
				// One that keeps flipping stays a ghost longer each time.
				safety.Settle = safety.SinceSolid < 3 ? MathF.Min( safety.Settle * 2, 2 ) : 0.5f;
				safety.Caught.Clear();
				if ( inside is not null ) safety.Caught.AddRange( inside );
				SetGhost( safety, true, reason );
			}
			else safety.SinceGhosted = 0;
			if ( threatened.TryGetValue( root, out var list ) )
				foreach ( var player in list )
					if ( !safety.Caught.Contains( player ) ) safety.Caught.Add( player );
			return;
		}
		if ( !safety.Ghosted || safety.SinceGhosted <= safety.Settle ) return;

		// Those caught at the start, or run into since, keep it while really inside. Someone who walks in later
		// only for a few seconds after it has come to rest.
		if ( inside is not null )
		{
			if ( inside.Any( safety.Caught.Contains ) ) return;
			if ( safety.SinceMoving < WalkedIn || safety.SinceGhosted < WalkedIn ) return;
		}
		if ( fixtureContacts.Contains( root ) ) return;
		safety.SinceSolid = 0;
		safety.Caught.Clear();
		SetGhost( safety, false, null );
	}

	// How far the prop is from the player's body, how fast it comes at them, and how fast counting their own
	// movement. A prop the player walked into moves away from them, so it never comes at them.
	static SafeguardApproach Approach( GameObject root, Player player )
	{
		var origin = player.WorldPosition;
		var height = player.Controller?.CurrentHeight ?? 72f;
		var own = player.Controller?.Velocity ?? Vector3.Zero;
		var found = new SafeguardApproach { Distance = float.MaxValue };
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			var point = body.FindClosestPoint( origin + Vector3.Up * height * 0.5f );
			var axis = origin + Vector3.Up * Math.Clamp( point.z - origin.z, 0, height );
			var away = axis - point;
			var direction = away.Length > 1 ? away.Normal : (axis - body.WorldPosition).Normal;
			found.Distance = MathF.Min( found.Distance, away.Length );
			if ( !body.MotionEnabled ) continue;
			var velocity = body.GetVelocityAtPoint( point );
			var coming = Vector3.Dot( velocity, direction );
			if ( coming <= found.Toward ) continue;
			found.Toward = coming;
			found.Relative = Vector3.Dot( velocity - own, direction );
			found.Direction = direction;
		}
		return found;
	}

	public static void SetGhost( SafeguardPropSafety safety, bool ghost, string reason )
	{
		safety.Ghosted = ghost;
		safety.GhostReason = reason;
		safety.SinceGhosted = 0;
		var root = safety.GameObject;
		SetTag( root, ghost );
		foreach ( var collider in root.Components.GetAll<Collider>( FindMode.EverythingInSelfAndDescendants ) )
		{
			// Never onto a seated player, who would keep it after getting up.
			if ( collider.GameObject == root || ghost && collider.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;
			SetTag( collider.GameObject, ghost );
		}
	}

	private static void SetTag( GameObject go, bool on ) => SafeguardPhysicsTags.SetTag( go, SafeguardPhysicsTags.GhostTag(), on );

	public static void ReleaseProp( GameObject root )
	{
		var state = root.GetComponent<SafeguardPropSafety>( true );
		if ( !state.IsValid() ) return;
		if ( state.Ghosted ) SetGhost( state, false, null );
		state.Destroy();
	}
}

/// <summary>How far a prop is from a player, how fast it comes at them, and how fast counting their own movement.</summary>
public sealed class SafeguardApproach
{
	public float Distance;
	public float Toward;
	public float Relative;
	/// <summary>From the prop towards the player.</summary>
	public Vector3 Direction;
}
