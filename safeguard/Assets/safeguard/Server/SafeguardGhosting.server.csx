/// <summary>Player contacts and held roots determine when a prop may become solid again.</summary>
public sealed class SafeguardGhosting
{
	private readonly Dictionary<GameObject, List<Player>> touching = new();
	private readonly Dictionary<GameObject, List<Player>> standing = new();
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
		touching.Clear();
		standing.Clear();
		foreach ( var player in scene.GetAllComponents<Player>() )
		{
			if ( !player.IsValid() || player.GameObject.IsDestroyed || player.Health <= 0 ) continue;
			players.Add( player );
			// Someone in a seat is part of what they sit in: nothing pushes them, and they stand on nothing.
			if ( player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) continue;

			foreach ( var go in scene.FindInPhysics( PlayerBox( player, 2f ) ) )
			{
				if ( !go.IsValid() ) continue;
				var root = go.Root;
				if ( root == player.GameObject.Root || root.GetComponent<SafeguardPropSafety>( true ) is null ) continue;
				if ( !touching.TryGetValue( root, out var list ) ) touching[root] = list = new List<Player>();
				if ( !list.Contains( player ) ) list.Add( player );
			}

			var ground = player.Controller?.GroundObject;
			if ( ground.IsValid() && ground.Root.Components.Get<SafeguardPropSafety>() is not null )
			{
				if ( !standing.TryGetValue( ground.Root, out var on ) ) standing[ground.Root] = on = new List<Player>();
				on.Add( player );
			}
		}
	}

	/// <summary>
	/// Roots a player holds right now, from Sandbox's synced grab state. The physgun and carry events reach only the
	/// machine that simulates the prop, so the host also asks every physgun and carry directly.
	/// </summary>
	private void CollectHeld( Scene scene )
	{
		heldRoots.Clear();
		if ( !Networking.IsHost || scene != Game.ActiveScene ) return;
		foreach ( var carry in scene.GetAllComponents<PlayerCarry>() )
		{
			if ( carry.IsValid() && carry.Held.IsValid() ) heldRoots.Add( carry.Held.Root );
		}
		foreach ( var physgun in scene.GetAllComponents<Physgun>() )
		{
			if ( !physgun.IsValid() || !physgun.Active ) continue;
			// Mirror Physgun.IsGrabbing. A valid hover only counts during a pull.
			var grab = physgun._state;
			if ( (grab.Active || grab.Pulling) && grab.IsValid() ) heldRoots.Add( grab.GameObject.Root );
			var hover = physgun._stateHovered;
			if ( hover.Pulling && hover.IsValid() ) heldRoots.Add( hover.GameObject.Root );
		}
	}

	public static BBox PlayerBox( Player player, float margin )
	{
		var controller = player.Controller;
		var radius = (controller?.BodyRadius ?? 16f) + margin;
		var height = (controller?.CurrentHeight ?? 72f) + margin;
		var origin = player.WorldPosition;
		return new BBox( origin + new Vector3( -radius, -radius, -margin ), origin + new Vector3( radius, radius, height ) );
	}

	/// <summary>Note that a player touches, or stands on, a prop this tick. What <see cref="Collect"/> finds by
	/// physics; tests say it directly.</summary>
	public void Meet( GameObject root, Player player, bool stands )
	{
		if ( !touching.TryGetValue( root, out var list ) ) touching[root] = list = new List<Player>();
		if ( !list.Contains( player ) ) list.Add( player );
		if ( !stands ) return;
		if ( !standing.TryGetValue( root, out var on ) ) standing[root] = on = new List<Player>();
		on.Add( player );
	}

	/// <summary>Ghost or unghost every tracked prop. A joined build is one thing: it ghosts whole, and never for
	/// its owners' riding, or at all while someone sits in it or a player holds it.</summary>
	public void Evaluate( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current, SafeguardGroups groups )
	{
		foreach ( var safety in tracked )
		{
			safety.ForgetStaleHolders();
			safety.HeldBySync = heldRoots.Contains( safety.GameObject );
		}

		var reasons = new Dictionary<GameObject, string>();
		foreach ( var safety in tracked )
		{
			var root = safety.GameObject;
			var inside = touching.ContainsKey( root );
			// Judged alone: what was just spawned is not to take a build's deck away with it.
			if ( current.Ghosting && current.GhostOnSpawn && safety.SpawnCheck && inside && !safety.Ghosted )
				SetGhost( safety, true, "spawned inside a player" );
			safety.SpawnCheck = false;

			var vehicle = SafeguardBodies.DrivenVehicle( root );
			var speed = SafeguardBodies.Speed( root );
			var pushing = current.AntiPush && inside && speed > current.PushSpeed;
			var fixture = current.AntiPush && fixtureContacts.Contains( root ) && SafeguardBodies.HorizontalSpeed( root ) > current.PushSpeed;
			var stoodOn = standing.ContainsKey( root );
			// Nothing to judge, and no links to read.
			if ( !safety.Held && !pushing && !fixture && !(stoodOn && speed > current.SurfSpeed) ) continue;

			groups.Refresh( root.Scene );
			var group = groups.Of( root );
			if ( SafeguardUse.Occupied( group ) || group.Count > 1 && SafeguardUse.Held( group ) ) continue;

			string reason = null;
			if ( safety.Held && current.Ghosting && current.GhostHeld && NearPlayer( root, current.GhostHeldRadius ) )
				reason = "held near a player";

			if ( reason is null && !vehicle )
			{
				var friends = Friends( group );
				var aboard = group.Any( x => standing.TryGetValue( x, out var on ) && on.Any( friends ) );
				if ( pushing && touching[root].Any( p => !friends( p ) && !(aboard && group.Any( x => standing.TryGetValue( x, out var on ) && on.Contains( p ) )) ) )
					reason = "pushing a player";
				else if ( stoodOn && current.AntiSurf && !aboard && speed > current.SurfSpeed )
					reason = "moving under a player";
			}
			if ( reason is null && !vehicle && fixture ) reason = "pushing a city fixture";
			if ( reason is null && stoodOn && current.AntiClimb && safety.Held ) reason = "held under a player";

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
			if ( !safety.Ghosted || safety.SinceGhosted <= 0.3f ) continue;

			// Solid again only when nobody is inside or on any of it, so a build comes back whole.
			groups.Refresh( root.Scene );
			if ( !groups.Of( root ).Any( x => touching.ContainsKey( x ) || fixtureContacts.Contains( x ) || standing.ContainsKey( x ) ) )
				SetGhost( safety, false, null );
		}
	}

	// Whether a player is an owner of some part, or someone an owner lets build on it.
	static System.Func<Player, bool> Friends( List<GameObject> group )
	{
		var owners = new Dictionary<Connection, GameObject>();
		foreach ( var part in group )
			if ( SafeguardUse.Owner( part ) is { } owner ) owners[owner] = part;
		var host = SafeguardHost.For( group[0].Scene );
		return player => player.Network.Owner is { } who &&
			owners.Any( x => x.Key == who || host.IsValid() && host.Shared( x.Key, who, x.Value ) );
	}

	private bool NearPlayer( GameObject root, int radius )
	{
		if ( radius <= 0 ) return true;
		var bounds = root.GetBounds();
		var reach = radius + bounds.Size.Length * 0.5f;
		foreach ( var player in players )
		{
			if ( player.WorldPosition.Distance( bounds.Center ) <= reach ) return true;
		}
		return false;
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
