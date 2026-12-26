/// <summary>
/// Props are solid unless one is a real threat to a stranger: coming at them by another's doing, or lifting them.
/// Touching, leaning on, walking on, riding and sitting in leave them solid, and so does anything of your own.
/// </summary>
public sealed class SafeguardGhosting
{
	/// <summary>How far (units) from a player a prop is looked at for pushing them.</summary>
	const float Near = 24;
	/// <summary>A held prop moving towards a stranger faster than this is closing on them.</summary>
	const float Closing = 5;
	/// <summary>Seconds without a reason before a ghost turns solid, so nothing flickers.</summary>
	const float Settle = 0.5f;

	private readonly Dictionary<GameObject, List<Player>> near = new();
	private readonly Dictionary<GameObject, List<Player>> stuck = new();
	private readonly Dictionary<GameObject, List<Player>> standing = new();
	private readonly Dictionary<GameObject, List<Player>> holders = new();
	private readonly List<Player> players = new();
	private readonly HashSet<GameObject> fixtureContacts = new();
	private readonly HashSet<GameObject> heldRoots = new();

	public void Collect( Scene scene, List<SafeguardPropSafety> tracked, SafeguardFixtures fixtures, SafeguardPhysicsRules current )
	{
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
			if ( player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;
			players.Add( player );

			foreach ( var root in PropsIn( scene, PlayerBox( player, Near ), player ) ) Note( near, root, player );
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

	/// <summary>Well inside a player's body: what only touches, or lies under their feet, is outside it.</summary>
	public static BBox Body( Player player )
	{
		var controller = player.Controller;
		var half = (controller?.BodyRadius ?? 16f) * 0.6f;
		var height = controller?.CurrentHeight ?? 72f;
		var origin = player.WorldPosition;
		return new BBox( origin + new Vector3( -half, -half, 8 ), origin + new Vector3( half, half, height - 6 ) );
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
		var radius = (controller?.BodyRadius ?? 16f) + margin;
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

	/// <summary>Ghost or unghost every tracked prop. A joined build is one thing: it ghosts whole.</summary>
	public void Evaluate( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current, SafeguardGroups groups )
	{
		foreach ( var safety in tracked )
		{
			safety.ForgetStaleHolders();
			safety.HeldBySync = heldRoots.Contains( safety.GameObject );
		}

		var reasons = new Dictionary<GameObject, string>();
		var judged = new HashSet<GameObject>();
		foreach ( var safety in tracked )
		{
			var root = safety.GameObject;
			// Judged alone: what was just spawned is not to take a build's deck away with it.
			if ( current.Ghosting && current.GhostOnSpawn && safety.SpawnCheck && stuck.ContainsKey( root ) && !safety.Ghosted )
				SetGhost( safety, true, "spawned inside a player" );
			safety.SpawnCheck = false;

			if ( judged.Contains( root ) || !Matters( safety, current ) ) continue;
			groups.Refresh( root.Scene );
			var group = groups.Of( root );
			foreach ( var part in group ) judged.Add( part );
			var reason = Threat( group, current );
			if ( reason is null ) continue;
			foreach ( var part in group ) reasons[part] = reason;
		}

		foreach ( var safety in tracked )
		{
			var root = safety.GameObject;
			if ( reasons.TryGetValue( root, out var reason ) )
			{
				if ( !safety.Ghosted ) SetGhost( safety, true, reason );
				else safety.SinceGhosted = 0;
				continue;
			}
			if ( !safety.Ghosted || safety.SinceGhosted <= Settle ) continue;

			// Solid again once nobody is stuck in any of it, also while someone stands on or beside it.
			groups.Refresh( root.Scene );
			if ( !groups.Of( root ).Any( x => stuck.ContainsKey( x ) || fixtureContacts.Contains( x ) ) )
				SetGhost( safety, false, null );
		}
	}

	// Whether this prop could be a threat at all, before any links are read.
	bool Matters( SafeguardPropSafety safety, SafeguardPhysicsRules current )
	{
		var root = safety.GameObject;
		if ( safety.Held ) return players.Count > 0;
		if ( current.AntiSurf && standing.ContainsKey( root ) && DamageBlame.GetThrownVelocity( root ) is not null ) return true;
		if ( current.AntiPush && fixtureContacts.Contains( root ) && SafeguardBodies.HorizontalSpeed( root ) > current.PushSpeed ) return true;
		return current.AntiPush && near.ContainsKey( root ) && SafeguardBodies.Speed( root ) > current.PushSpeed * 0.5f;
	}

	// Why a build must let players through, or null.
	string Threat( List<GameObject> group, SafeguardPhysicsRules current )
	{
		// A driven vehicle may hit players where the server allows it.
		if ( current.AllowVehicleDamage && group.Any( SafeguardBodies.DrivenVehicle ) ) return null;

		var friend = Friends( group );
		var parts = group.Select( x => x.Components.Get<SafeguardPropSafety>() ).Where( x => x.IsValid() ).ToList();
		var held = parts.Any( x => x.Held );
		var thrown = group.Any( x => DamageBlame.GetThrownVelocity( x ) is not null );
		var riders = group.SelectMany( x => standing.TryGetValue( x, out var on ) ? on : new List<Player>() ).ToList();

		// Lifting a stranger: the floor under them gives way.
		if ( riders.Any( x => !friend( x ) ) )
		{
			if ( current.AntiClimb && held ) return "held under a player";
			if ( current.AntiSurf && thrown && group.Any( x => SafeguardBodies.Speed( x ) > current.SurfSpeed ) )
				return "thrown under a player";
		}

		// A stranger beside it, whoever rides it: nobody may stand on their own build and ram with it.
		var strangers = players.Where( x => !friend( x ) && !riders.Contains( x ) ).ToList();
		// Someone holds it, threw it or drives it; a prop set going any other way is left solid.
		var driven = thrown || SafeguardUse.Occupied( group ) || SafeguardUse.Driven( group );
		foreach ( var safety in parts )
		{
			var root = safety.GameObject;
			// A ghost stays one until the prop has clearly stopped coming.
			var push = safety.Ghosted ? current.PushSpeed * 0.5f : current.PushSpeed;
			foreach ( var player in strangers )
			{
				if ( held && current.Ghosting && current.GhostHeld )
				{
					var coming = Approach( root, player );
					if ( (current.GhostHeldRadius <= 0 || coming.Distance <= current.GhostHeldRadius) &&
						(coming.Toward > Closing || stuck.TryGetValue( root, out var caught ) && caught.Contains( player )) )
						return "held against a player";
				}
				if ( current.AntiPush && (driven || held) && near.TryGetValue( root, out var close ) && close.Contains( player ) )
				{
					var coming = Approach( root, player );
					if ( coming.Toward > push && coming.Relative > push ) return "pushing a player";
				}
			}
		}

		// The floor under a rider stays for a city fixture.
		if ( riders.Count == 0 && current.AntiPush && !SafeguardUse.Occupied( group ) &&
			group.Any( x => fixtureContacts.Contains( x ) && SafeguardBodies.HorizontalSpeed( x ) > current.PushSpeed ) )
			return "pushing a city fixture";
		return null;
	}

	// How far the prop is from a player, how fast it comes at them, and how fast counting their own movement.
	// A prop the player walked into moves away from them, so it never comes at them.
	static SafeguardApproach Approach( GameObject root, Player player )
	{
		var centre = player.WorldPosition + Vector3.Up * 36;
		var own = player.Controller?.Velocity ?? Vector3.Zero;
		var distance = float.MaxValue;
		var toward = 0f;
		var relative = 0f;
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			var point = body.FindClosestPoint( centre );
			var away = centre - point;
			var direction = away.Length > 1 ? away.Normal : (centre - body.WorldPosition).Normal;
			distance = MathF.Min( distance, away.Length );
			if ( !body.MotionEnabled ) continue;
			var velocity = body.GetVelocityAtPoint( point );
			var coming = Vector3.Dot( velocity, direction );
			if ( coming <= toward ) continue;
			toward = coming;
			relative = Vector3.Dot( velocity - own, direction );
		}
		return new SafeguardApproach { Distance = distance, Toward = toward, Relative = relative };
	}

	// Whoever this can never be a threat to: its owners, those they let build on it, and whoever holds it.
	System.Func<Player, bool> Friends( List<GameObject> group )
	{
		var owners = new Dictionary<Connection, GameObject>();
		foreach ( var part in group )
			if ( SafeguardUse.Owner( part ) is { } owner ) owners[owner] = part;
		var holding = group.SelectMany( x => holders.TryGetValue( x, out var by ) ? by : new List<Player>() ).ToList();
		var host = SafeguardHost.For( group[0].Scene );
		return player => holding.Contains( player ) || player.Network.Owner is { } who &&
			owners.Any( x => x.Key == who || host.IsValid() && host.Shared( x.Key, who, x.Value ) );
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
			if ( collider.GameObject != root ) SetTag( collider.GameObject, ghost );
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
}
