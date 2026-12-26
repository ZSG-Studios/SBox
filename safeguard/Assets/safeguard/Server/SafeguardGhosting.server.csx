/// <summary>
/// Props are solid unless one is about to hit, trap or lift a player who is not safe from whoever moves it.
/// The build is judged as one and only the parts at that player become passable; a part someone else stands
/// on never does, and the build is braked instead. Touching, leaning on, walking on, riding and sitting in
/// leave props solid. On a build nobody holds or drives, whoever jumps aboard still rides it, so speed there is
/// measured against the build.
/// </summary>
public sealed class SafeguardGhosting
{
	/// <summary>A prop someone holds or drives threatens above this speed towards a player, in units per second.</summary>
	const float Handled = 5;
	const float Resting = 20;
	/// <summary>Seconds of the prop's own movement it is looked ahead by.</summary>
	const float Ahead = 0.1f;
	/// <summary>Seconds at rest after which someone who walked into a ghost no longer keeps it one.</summary>
	const float WalkedIn = 3;
	/// <summary>Seconds someone in the air above or inside a build still counts as riding it.</summary>
	const float Aloft = 1.5f;
	/// <summary>Seconds after letting go in which a fast prop counts as thrown.</summary>
	const float Throwing = 0.25f;

	private readonly Dictionary<GameObject, List<Player>> near = new();
	private readonly Dictionary<GameObject, List<Player>> stuck = new();
	private readonly Dictionary<GameObject, List<Player>> standing = new();
	private readonly Dictionary<GameObject, List<Player>> holders = new();
	private readonly List<Player> players = new();
	// The prop each player last stood on, kept while they are in the air.
	private readonly Dictionary<Player, SafeguardFloor> floorWas = new();
	// Which grabs a player was allowed, asked once and kept a moment.
	private readonly Dictionary<Connection, Dictionary<GameObject, bool>> grabs = new();
	private readonly HashSet<GameObject> fixtureContacts = new();
	private readonly HashSet<GameObject> heldRoots = new();
	// Who shared all their builds with whom, asked once and kept a moment.
	private readonly Dictionary<Connection, Dictionary<Connection, bool>> shares = new();
	private RealTimeSince sinceShares;

	public void Collect( Scene scene, List<SafeguardPropSafety> tracked, SafeguardFixtures fixtures, SafeguardPhysicsRules current )
	{
		CollectPlayers( scene );
		Cost?.Mark( "players" );
		CollectHeld( scene );
		if ( current.FixturesOn && current.AntiPush ) fixtures.CollectFixtureContacts( scene, fixtureContacts );
		else fixtureContacts.Clear();
		Cost?.Mark( "held" );
		Reach( tracked );
		Cost?.Mark( "scan" );
	}

	private void CollectPlayers( Scene scene )
	{
		NewTick();
		if ( floorWas.Count > 0 )
			foreach ( var gone in floorWas.Where( x => !x.Key.IsValid() || !x.Value.Root.IsValid() || x.Value.Since > Aloft ).Select( x => x.Key ).ToArray() )
				floorWas.Remove( gone );
		foreach ( var player in scene.GetAllComponents<Player>() )
		{
			if ( !player.IsValid() || player.GameObject.IsDestroyed || player.Health <= 0 ) continue;
			// Someone in a seat is part of what they sit in: nothing pushes them, and they stand on nothing.
			// Neither a seated nor a noclipping player can be pushed.
			if ( !Collides( player ) )
			{
				var chair = player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors );
				Seated( player, chair.IsValid() ? chair.GameObject.Root : null );
				continue;
			}
			players.Add( player );

			var around = PropsIn( scene, PlayerBox( player, 32 ), player );
			foreach ( var root in around ) Note( near, root, player );
			// What is in them is in that box too: nothing around them, nothing in them.
			if ( around.Count > 0 )
				foreach ( var root in PropsIn( scene, Body( player ), player ) ) Note( stuck, root, player );

			var ground = player.Controller?.GroundObject;
			if ( !ground.IsValid() ) continue;
			if ( ground.Root.Components.Get<SafeguardPropSafety>() is not null ) Stand( ground.Root, player );
			else floorWas.Remove( player );
		}
	}

	/// <summary>Someone seated or noclipping stands on nothing. A seat on a prop is remembered as their floor, so
	/// that standing up on a moving build is measured against it. <see cref="Collect"/> does this; tests say it directly.</summary>
	public void Seated( Player player, GameObject seat, float ago = 0 )
	{
		if ( seat.IsValid() && seat.Components.Get<SafeguardPropSafety>() is not null ) floorWas[player] = new SafeguardFloor { Root = seat, Since = ago, Seat = true };
		else floorWas.Remove( player );
	}

	/// <summary>Forget where players are, keeping what each last stood on. <see cref="Collect"/> does this; tests
	/// say a player has left the floor with it.</summary>
	public void NewTick()
	{
		players.Clear();
		near.Clear();
		stuck.Clear();
		standing.Clear();
	}

	void Stand( GameObject root, Player player )
	{
		Note( standing, root, player );
		// Who has just got up keeps counting as that, though they are on their feet on the craft by now.
		if ( floorWas.TryGetValue( player, out var was ) && was.Seat && was.Since <= Aloft ) return;
		floorWas[player] = new SafeguardFloor { Root = root, Since = 0 };
	}

	// The props this step has to look at, and whether a scan made the list: a test may judge without one.
	public readonly List<SafeguardPropSafety> Busy = new();
	private readonly HashSet<GameObject> touched = new();
	private bool scanned;

	/// <summary>Read every prop once and list those this step has to look at: anyone's near, under or in hand, one
	/// not settled, ghosted, newly placed, changed, or fast enough to reach someone. The rest are only noted as
	/// moving or not, and where they are. Everything read is read now, never kept from before.</summary>
	public void Reach( List<SafeguardPropSafety> tracked )
	{
		Busy.Clear();
		scanned = true;
		touched.Clear();
		touched.UnionWith( near.Keys );
		touched.UnionWith( standing.Keys );
		touched.UnionWith( heldRoots );
		touched.UnionWith( fixtureContacts );
		var time = RealTime.Now;
		foreach ( var safety in tracked )
		{
			if ( !safety.IsValid() ) continue;
			safety.Sampled = false;
			safety.Quiet = false;
			var root = safety.GameObject;
			var wanted = !safety.Settled || safety.Holders > 0 || safety.SpawnCheck || safety.Ghosted ||
				touched.Count > 0 && touched.Contains( root ) || root.Tags.Has( "noclip" ) != safety.WasNoclip;
			if ( wanted || time >= safety.ReadAt || root.Children.Count != safety.ChildCount ) safety.Bodies();
			var moves = false;
			var speed = 0f;
			var spin = 0f;
			foreach ( var body in safety.Known )
			{
				// Gone, or moved to another root: the list is read again by whoever asks next.
				if ( !body.IsValid() || !body.Active || body.GameObject != root && body.GameObject.Root != root )
				{
					safety.Forget();
					wanted = true;
					moves = false;
					break;
				}
				if ( !body.MotionEnabled ) continue;
				moves = true;
				// Written so that a number that is none takes the long way too.
				var velocity = body.Velocity.LengthSquared;
				var turning = body.AngularVelocity.LengthSquared;
				if ( !(velocity <= speed) ) speed = velocity;
				if ( !(turning <= spin) ) spin = turning;
			}
			if ( !(speed <= Handled * Handled && spin <= 0.01f) ) safety.SinceMoving = 0;
			var position = root.WorldPosition;
			// Set down somewhere by position, as Align does, which may freeze it in the same frame.
			if ( !moves && safety.LastPosition is { } last && position.Distance( last ) > 1 ) wanted = true;
			// 280 units a second is what reaches beyond the look around each player.
			if ( wanted || !(speed <= 78400f && spin <= 0.01f) )
			{
				if ( !safety.Sampled ) safety.Sample();
				ReachOne( safety, root );
				if ( !wanted && near.ContainsKey( root ) ) wanted = true;
			}
			if ( wanted )
			{
				Busy.Add( safety );
				continue;
			}
			safety.Quiet = true;
			safety.LastPosition = position;
		}
	}

	// Note the players a fast prop could reach within a moment. Each such prop is looked further out by itself, so
	// one of them widens nobody's physics query.
	void ReachOne( SafeguardPropSafety safety, GameObject root )
	{
		var speed = safety.Speed;
		var spin = safety.Spin;
		if ( spin <= 0.1f && speed * Ahead + 4 <= 32 ) return;
		// Nobody left to add: its size need not be asked.
		if ( near.TryGetValue( root, out var known ) && known.Count >= players.Count || players.Count == 0 ) return;
		var bounds = root.GetBounds();
		var grow = MathF.Min( (speed + spin * bounds.Size.Length * 0.5f) * Ahead + 4, 420 );
		if ( grow <= 32 ) return;
		var reached = new BBox( bounds.Mins - new Vector3( grow, grow, grow ), bounds.Maxs + new Vector3( grow, grow, grow ) );
		foreach ( var player in players )
			if ( reached.Overlaps( PlayerBox( player, 0 ) ) ) Note( near, root, player );
	}

	static List<GameObject> PropsIn( Scene scene, BBox box, Player player )
	{
		var found = new List<GameObject>();
		var seen = new HashSet<GameObject>();
		foreach ( var go in scene.FindInPhysics( box ) )
		{
			if ( !go.IsValid() ) continue;
			var root = go.Root;
			// Once a prop, however many of its colliders the box meets.
			if ( root != player.GameObject.Root && seen.Add( root ) && root.GetComponent<SafeguardPropSafety>( true ) is not null ) found.Add( root );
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
			if ( carry.IsValid() && carry.Held.IsValid() ) Holds( carry, carry.Held.Root, false );
		}
		foreach ( var physgun in scene.GetAllComponents<Physgun>() )
		{
			if ( !physgun.IsValid() || !physgun.Active ) continue;
			// Mirror Physgun.IsGrabbing. A valid hover only counts during a pull.
			var grab = physgun._state;
			if ( (grab.Active || grab.Pulling) && grab.IsValid() ) Holds( physgun, grab.GameObject.Root, !grab.Active );
			var hover = physgun._stateHovered;
			if ( hover.Pulling && hover.IsValid() ) Holds( physgun, hover.GameObject.Root, true );
		}
	}

	void Holds( Component tool, GameObject root, bool pulling )
	{
		var by = tool.GameObject.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors );
		var safety = root.GetComponent<SafeguardPropSafety>( true );
		if ( by.IsValid() && safety.IsValid() && !Counts( safety, by.Network.Owner, pulling ) ) return;
		Grip( root, by );
	}

	/// <summary>Whether what a player's machine says it holds is so. The grab state is written by that machine, so
	/// it counts only where they may grab the prop, and, where this host moves the prop, only once Sandbox has
	/// accepted the hold. A pull raises no pickup event.</summary>
	public bool Counts( SafeguardPropSafety safety, Connection who, bool pulling )
	{
		var root = safety.GameObject;
		if ( !pulling && !root.Network.IsProxy && safety.Holders == 0 ) return false;
		if ( who is null || !root.Tags.Has( SafeguardProtection.Tag ) || SafeguardProtection.Exempt( who ) ) return true;
		if ( SafeguardProtection.State().Host is not { } host ) return true;
		Refresh();
		if ( !grabs.TryGetValue( who, out var asked ) ) grabs[who] = asked = new();
		return asked.TryGetValue( root, out var may ) ? may : asked[root] = host.Allows( who, root, SafeguardTouch.Grab );
	}

	// Permissions are asked again after half a second.
	void Refresh()
	{
		if ( sinceShares <= 0.5f ) return;
		shares.Clear();
		grabs.Clear();
		sinceShares = 0;
	}

	/// <summary>A root is held, by a player or by a tool with none, such as a physgun mounted in the world.
	/// What <see cref="Collect"/> finds; tests say it directly.</summary>
	public void Grip( GameObject root, Player by )
	{
		heldRoots.Add( root );
		if ( by.IsValid() ) Note( holders, root, by );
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
		if ( stands ) Stand( root, player );
	}

	// What one tick decides: which roots become passable, why, and for whom.
	readonly Dictionary<GameObject, string> reasons = new();
	readonly Dictionary<GameObject, List<Player>> threatened = new();

	/// <summary>Set while the step is being timed.</summary>
	public SafeguardCost Cost;

	private long evaluations;

	public void Evaluate( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current, SafeguardBodyGroups groups )
	{
		reasons.Clear();
		threatened.Clear();
		evaluations++;
		var looked = scanned ? Busy : tracked;
		scanned = false;
		// Who is near, stood on or held is judged on what it has now.
		foreach ( var safety in looked )
		{
			var root = safety.GameObject;
			if ( near.ContainsKey( root ) || standing.ContainsKey( root ) || heldRoots.Contains( root ) ) safety.Forget();
		}
		foreach ( var safety in looked ) Watch( safety, current );
		Cost?.Mark( "watch" );

		var judged = new HashSet<GameObject>();
		foreach ( var safety in looked )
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
			if ( group.Count == 1 && Harmless( safety, current ) ) continue;
			Cost?.Count( "judged" );
			Judge( group, current, groups );
		}

		Cost?.Mark( "judge" );
		foreach ( var safety in looked )
		{
			// The step is over for what was read of it.
			safety.Sampled = false;
			Apply( safety );
		}
		// One passed over can still be given way through its build.
		foreach ( var root in reasons.Keys )
			if ( root.GetComponent<SafeguardPropSafety>( true ) is { } passed && passed.Quiet ) Apply( passed );
		Cost?.Count( "busy", looked.Count );
		Cost?.Mark( "apply" );
	}

	// Release, last holder and movement by position.
	void Watch( SafeguardPropSafety safety, SafeguardPhysicsRules current )
	{
		var root = safety.GameObject;
		if ( safety.Holders > 0 ) safety.ForgetStaleHolders();
		if ( !safety.Sampled ) safety.Sample();
		var movable = safety.Moves;
		var moving = movable && (safety.Speed > Handled || safety.Spin > 0.1f);
		// A real grab unfreezes; pointing the beam at a frozen prop holds nothing.
		safety.HeldBySync = movable && heldRoots.Contains( root );
		var held = safety.Holders > 0 || safety.HeldBySync;
		safety.ByHand = held && holders.ContainsKey( root );
		if ( moving ) safety.SinceMoving = 0;

		if ( held || safety.WasHeld )
		{
			if ( held && holders.TryGetValue( root, out var by ) && by[0].Network.Owner is { } holder ) safety.LastHolder = holder;
			var floor = holders.TryGetValue( root, out var hand ) ? hand[0].Controller?.GroundVelocity ?? Vector3.Zero : Vector3.Zero;
			if ( !safety.WasHeld && held )
			{
				safety.Carrier = floor;
				safety.Thrown = false;
			}
			if ( held ) safety.LetGo = floor;
			else safety.SinceReleased = 0;
			safety.WasHeld = held;
		}
		var since = (float)safety.SinceReleased;
		// A throw's or a launch's push comes just after the hold ends. Falling from the hand is neither. The throw is
		// over once it has stayed slow for a moment, one slow tick being also the top of its flight. Only a throw, or
		// what may yet become one, is timed.
		if ( safety.Thrown || since <= Throwing )
		{
			if ( !held && since <= Throwing && Against( safety, safety.LetGo, false ) > current.SurfSpeed ) safety.Thrown = true;
			if ( Against( safety, safety.LetGo, true ) > current.SurfSpeed * 0.5f ) safety.SinceFast = 0;
			else if ( !held && since > Throwing && safety.SinceFast > Throwing ) safety.Thrown = false;
		}

		// Set down somewhere by position, as Drive without physics and Align do: judged like a spawn.
		var noclip = root.Tags.Has( "noclip" );
		if ( safety.WasNoclip && !noclip || !movable && safety.LastPosition is { } last && root.WorldPosition.Distance( last ) > 1 )
			safety.SpawnCheck = true;
		safety.LastPosition = root.WorldPosition;
		safety.WasNoclip = noclip;
		safety.Settled = !safety.Ghosted && !held && !safety.Thrown && since > Throwing && safety.SinceAdopted >= 1;
	}

	// The fastest of its moving bodies, seen from a floor moving like this.
	static float Against( SafeguardPropSafety safety, Vector3 floor, bool falling )
	{
		var fastest = 0f;
		foreach ( var body in safety.Bodies() )
		{
			if ( !body.MotionEnabled ) continue;
			var relative = body.Velocity - floor;
			if ( !falling && relative.z < 0 ) relative = relative.WithZ( 0 );
			fastest = MathF.Max( fastest, relative.Length );
		}
		return fastest;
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

	static bool Movable( SafeguardPropSafety safety )
	{
		if ( !safety.Sampled ) safety.Sample();
		return safety.Moves;
	}

	// A prop on its own that nothing below could answer for, told before anything is looked up or made: nobody
	// holds, drives, rides or has just left it, and no point of it is as fast as a push.
	bool Harmless( SafeguardPropSafety safety, SafeguardPhysicsRules current )
	{
		var root = safety.GameObject;
		if ( safety.Held || heldRoots.Contains( root ) || standing.ContainsKey( root ) || fixtureContacts.Contains( root ) ) return false;
		foreach ( var was in floorWas.Values )
			if ( was.Root == root ) return false;
		var limit = current.PushSpeed * (safety.Ghosted ? 0.5f : 1f);
		if ( !safety.Sampled ) safety.Sample();
		if ( safety.Moves && safety.Speed + (safety.Spin > 0 ? safety.Spin * safety.Span() : 0) > limit ) return false;
		return SafeguardUse.Driver( root ) is null;
	}

	void Judge( List<GameObject> group, SafeguardPhysicsRules current, SafeguardBodyGroups groups )
	{
		var parts = group.Select( x => x.Components.Get<SafeguardPropSafety>() ).Where( x => x.IsValid() ).ToList();
		var holding = group.SelectMany( x => holders.TryGetValue( x, out var by ) ? by : new List<Player>() ).Distinct().ToList();
		// Gripped by something with no player behind it: nobody is known to be moving it, so nobody is safe.
		var unnamed = group.Any( x => heldRoots.Contains( x ) && !holders.ContainsKey( x ) );
		var held = parts.Any( x => x.Held );
		var driven = group.Any( x => SafeguardUse.Driver( x ) is not null );
		var reach = held && current.Ghosting && current.GhostHeld;

		// Only players this build could matter to: those at or on a part, and those within the held radius.
		var candidates = new HashSet<Player>();
		var floors = new Dictionary<Player, Rigidbody>();
		foreach ( var part in group )
		{
			if ( near.TryGetValue( part, out var close ) ) candidates.UnionWith( close );
			if ( stuck.TryGetValue( part, out var within ) ) candidates.UnionWith( within );
			if ( !standing.TryGetValue( part, out var on ) ) continue;
			candidates.UnionWith( on );
			foreach ( var rider in on ) floors[rider] = part.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
		}
		var boxes = new Dictionary<GameObject, BBox>();
		if ( reach && current.GhostHeldRadius > 0 )
		{
			var radius = (float)current.GhostHeldRadius;
			foreach ( var part in group )
			{
				var bounds = part.GetBounds();
				var box = new BBox( bounds.Mins - new Vector3( radius, radius, radius ), bounds.Maxs + new Vector3( radius, radius, radius ) );
				boxes[part] = box;
				foreach ( var player in players )
					if ( box.Overlaps( PlayerBox( player, 0 ) ) ) candidates.Add( player );
			}
		}
		else if ( reach ) candidates.UnionWith( players );
		if ( candidates.Count == 0 && fixtureContacts.Count == 0 ) return;

		// Riding, as far as speed and braking go, only on a build nobody holds or drives: a held or driven one
		// drops whoever is on it, and one they jumped from must not hit them as if it were at rest.
		var still = !held && !driven;
		// Who just got up from a seat of this build, unless someone picks it up: what comes at them gives way and
		// nothing is braked, so that the craft flies on. Looked a fifth of a second ahead, for a guest's game to hear
		// of it. What only slides under their feet stays solid, as does a parked or slow craft.
		if ( !held )
			foreach ( var player in players )
			{
				if ( !floorWas.TryGetValue( player, out var got ) || !got.Seat || got.Since > Aloft || !group.Contains( got.Root ) ) continue;
				candidates.Remove( player );
				if ( !current.AntiPush ) continue;
				var width = (player.Controller?.BodyRadius ?? 16f) * 0.5f + 2;
				foreach ( var safety in parts )
				{
					var coming = Approach( safety, player, null, false );
					if ( coming.Toward > current.PushSpeed && coming.Distance <= width + coming.Toward * Ahead * 2 &&
						!SafeguardBodies.DrivenVehicle( safety.GameObject ) ) Threaten( safety.GameObject, "pushing a player", player );
				}
			}
		// Who left a floor of this build a moment ago and is still above or inside it.
		var aloft = new Dictionary<Player, SafeguardFloor>();
		foreach ( var player in players )
		{
			if ( floors.ContainsKey( player ) || !floorWas.TryGetValue( player, out var was ) || was.Since > Aloft || !group.Contains( was.Root ) ) continue;
			// Forgotten for good, so that it does not count again at the release.
			if ( !still ) floorWas.Remove( player );
			else if ( Over( group, player ) ) aloft[player] = was;
		}

		// Looked up only when something would be done about somebody.
		List<Connection> movers = null;
		SafeguardHost host = null;
		// Safe: the one who moves it, or a player who shared all their builds with every mover. Never the
		// other way round, or an attacker would only have to share with their victim.
		bool Safe( Player player )
		{
			if ( !unnamed && holding.Count == 1 && holding[0] == player ) return true;
			if ( unnamed || player.Network.Owner is not { } who ) return false;
			if ( movers is null )
			{
				movers = SafeguardUse.Movers( group, holding.Where( x => x.Network.Owner is not null ).Select( x => x.Network.Owner ).ToList() );
				host = SafeguardHost.For( group[0].Scene );
			}
			return movers.Count > 0 && movers.All( x => x == who || Shared( host, who, x ) );
		}
		bool Ridden( GameObject part, Player except ) => standing.TryGetValue( part, out var on ) && on.Any( x => x != except ) ||
			aloft.Any( x => x.Key != except && x.Value.Root == part );
		var handled = held && current.GhostHeld || driven;
		var floor = handled ? Handled : current.PushSpeed;
		// Asked once and only when it matters. Not with ??=, whose result the script engine does not take as a condition.
		var looked = false;
		var occupied = false;
		bool Occupied()
		{
			if ( !looked ) occupied = SafeguardUse.Occupied( group );
			looked = true;
			return occupied;
		}
		var brakes = new Dictionary<Player, SafeguardApproach>();
		foreach ( var safety in parts )
		{
			var root = safety.GameObject;
			// A driven vehicle may hit players where the server allows it.
			if ( current.AllowVehicleDamage && SafeguardBodies.DrivenVehicle( root ) ) continue;
			var movable = Movable( safety );

			foreach ( var player in candidates )
			{
				if ( standing.TryGetValue( root, out var on ) && on.Contains( player ) )
				{
					// Lifting, also with others on it. What is itself held or driven gives way from the grab on. The rest
					// of its build is floor until it really carries them, however it is welded. One that can't move lifts
					// nobody, and a seated build was not thrown.
					var lift = !movable || groups.Pinned( root ) ? null
						: current.AntiClimb && (held || driven) && (safety.Held || SafeguardUse.Driver( root ) is not null || Carries( safety, player ))
							? "held under a player"
						: current.AntiSurf && safety.Thrown && safety.SinceReleased < DamageBlame.ThrowMemory &&
							Against( safety, safety.LetGo, true ) > current.SurfSpeed && !Occupied()
							? "thrown under a player" : null;
					if ( lift is not null && !Safe( player ) ) Threaten( root, lift, player );
					continue;
				}

				var close = near.TryGetValue( root, out var list ) && list.Contains( player );
				if ( !close && !(reach && (!boxes.TryGetValue( root, out var box ) || box.Overlaps( PlayerBox( player, 0 ) ))) ) continue;
				if ( held && current.Ghosting && stuck.TryGetValue( root, out var caught ) && caught.Contains( player ) )
				{
					if ( !Safe( player ) ) Threaten( root, "held into a player", player );
					continue;
				}
				if ( !movable || !current.AntiPush && !reach ) continue;

				// Someone on this build is measured against the floor under them, so what moves with it is at rest.
				floors.TryGetValue( player, out var under );
				// In the air they still ride it.
				if ( !under.IsValid() && aloft.TryGetValue( player, out var left ) )
					under = left.Root.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
				// Or they stand on loose cargo, which is no part of this build.
				var cargo = !under.IsValid() && still ? Cargo( player, group, groups ) : null;
				var coming = Approach( safety, player, under.IsValid() ? under : cargo, cargo.IsValid() );
				var width = (player.Controller?.BodyRadius ?? 16f) * 0.5f + 2;
				var within = coming.Distance <= width + MathF.Max( 0, coming.Toward ) * Ahead ||
					reach && (current.GhostHeldRadius <= 0 || coming.Distance <= current.GhostHeldRadius);
				// A ghost stays one until the prop has clearly stopped coming.
				var speed = safety.Ghosted ? floor * 0.5f : floor;
				if ( !within || coming.Toward <= speed || !held && !driven && coming.Relative <= speed ) continue;
				// Landing on a floor nobody handles, as after a jump on a rising platform, is not being hit by it.
				if ( !held && !driven && player.Controller?.GroundObject.IsValid() != true && coming.Direction.z > 0.7f ) continue;
				if ( Safe( player ) ) continue;

				// Only the part that would hit counts. Someone else riding that part: slow the whole build towards
				// this player instead of dropping the rider. Otherwise it turns passable and nothing is slowed.
				// A held or driven one can't be slowed, so it gives way when ridden too, once it is really there.
				if ( !Ridden( root, player ) || !still && coming.Distance <= width + MathF.Max( 0, coming.Toward ) * Ahead )
					Threaten( root, "pushing a player", player );
				else if ( still && (!brakes.TryGetValue( player, out var worst ) || coming.Toward > worst.Toward) ) brakes[player] = coming;
			}

			if ( current.AntiPush && fixtureContacts.Contains( root ) && !standing.ContainsKey( root ) &&
				SafeguardBodies.HorizontalSpeed( root ) > current.PushSpeed ) Threaten( root, "pushing a city fixture", null );
		}
		if ( brakes.Count > 0 ) Brake( group, brakes.Values.ToList(), current.PushSpeed * 0.5f );
	}

	// Moving them, at their feet, for more than a single step: a floor that quivers once carries nobody.
	bool Carries( SafeguardPropSafety safety, Player player )
	{
		var at = player.WorldPosition;
		var fast = false;
		foreach ( var body in safety.Bodies() )
		{
			if ( !body.MotionEnabled ) continue;
			// The engine answers for its own body, which for a prop another machine moves says nothing.
			var velocity = body.IsProxy ? body.Velocity + Vector3.Cross( body.AngularVelocity, at - body.WorldPosition )
				: body.GetVelocityAtPoint( at );
			if ( velocity.Length > Resting ) fast = true;
		}
		if ( !fast ) return false;
		if ( safety.CarryAt != evaluations )
		{
			safety.CarrySteps = safety.CarryAt == evaluations - 1 ? safety.CarrySteps + 1 : 1;
			safety.CarryAt = evaluations;
		}
		return safety.CarrySteps >= 2;
	}

	// Above or inside a build: within its bounds, and a jump's height over them.
	static bool Over( List<GameObject> group, Player player )
	{
		var whole = group[0].GetBounds();
		foreach ( var part in group ) whole = whole.AddBBox( part.GetBounds() );
		return new BBox( whole.Mins - new Vector3( 8, 8, 8 ), whole.Maxs + new Vector3( 8, 8, 96 ) ).Overlaps( PlayerBox( player, 0 ) );
	}

	// The loose prop a player stands on, or just jumped from, while nobody holds or drives it.
	Rigidbody Cargo( Player player, List<GameObject> group, SafeguardBodyGroups groups )
	{
		if ( !floorWas.TryGetValue( player, out var was ) || was.Since > Aloft || !was.Root.IsValid() || group.Contains( was.Root ) ) return null;
		var under = groups.Of( was.Root );
		if ( SafeguardUse.Held( under ) || under.Any( x => SafeguardUse.Driver( x ) is not null ) || !Over( under, player ) ) return null;
		return was.Root.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
	}

	bool Shared( SafeguardHost host, Connection player, Connection mover )
	{
		if ( !host.IsValid() ) return false;
		Refresh();
		if ( !shares.TryGetValue( player, out var with ) ) shares[player] = with = new();
		return with.TryGetValue( mover, out var known ) ? known : with[mover] = host.SharesAll( player, mover );
	}

	void Threaten( GameObject root, string reason, Player player )
	{
		reasons[root] = reason;
		if ( !threatened.TryGetValue( root, out var list ) ) threatened[root] = list = new();
		if ( player.IsValid() ) list.Add( player );
	}

	// One walk over the build, whoever it has to slow down for.
	static void Brake( List<GameObject> group, List<SafeguardApproach> towards, float keep )
	{
		foreach ( var part in group )
			foreach ( var body in part.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( !body.MotionEnabled ) continue;
				foreach ( var coming in towards )
				{
					var excess = Vector3.Dot( body.Velocity - coming.Carrier, coming.Direction ) - keep;
					if ( excess <= 0 ) continue;
					body.Velocity -= coming.Direction * excess;
					body.AngularVelocity *= 0.5f;
				}
			}
	}

	void Apply( SafeguardPropSafety safety )
	{
		var root = safety.GameObject;
		// Typed: the script engine gives a conditional no type, and then cannot match what is done with it.
		List<Player> inside = stuck.TryGetValue( root, out var found ) ? found : null;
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
			if ( inside.Any( x => safety.Caught.Contains( x ) ) ) return;
			if ( safety.SinceMoving < WalkedIn || safety.SinceGhosted < WalkedIn ) return;
		}
		if ( fixtureContacts.Contains( root ) ) return;
		safety.SinceSolid = 0;
		safety.Caught.Clear();
		SetGhost( safety, false, null );
	}

	// How far the prop is from the player's body, how fast it comes at them, and how fast counting their own
	// movement. A prop the player walked into moves away from them, so it never comes at them.
	// On loose cargo, what is at rest against either the world or that floor is not coming at them.
	static SafeguardApproach Approach( SafeguardPropSafety safety, Player player, Rigidbody under, bool loose )
	{
		var origin = player.WorldPosition;
		var height = player.Controller?.CurrentHeight ?? 72f;
		// The controller's velocity leaves out what the floor under the player does.
		var own = player.Controller is { } controller ? controller.Velocity + controller.GroundVelocity : Vector3.Zero;
		var found = new SafeguardApproach { Distance = float.MaxValue };
		foreach ( var body in safety.Bodies() )
		{
			var point = body.FindClosestPoint( origin + Vector3.Up * height * 0.5f );
			var axis = origin + Vector3.Up * Math.Clamp( point.z - origin.z, 0, height );
			var away = axis - point;
			var direction = away.Length > 1 ? away.Normal : (axis - body.WorldPosition).Normal;
			found.Distance = MathF.Min( found.Distance, away.Length );
			if ( !body.MotionEnabled ) continue;
			var velocity = body.GetVelocityAtPoint( point );
			var carrier = under.IsValid() ? under.GetVelocityAtPoint( point ) : Vector3.Zero;
			var coming = Vector3.Dot( velocity - carrier, direction );
			if ( loose && Vector3.Dot( velocity, direction ) < coming )
			{
				carrier = Vector3.Zero;
				coming = Vector3.Dot( velocity, direction );
			}
			if ( coming <= found.Toward ) continue;
			found.Toward = coming;
			found.Relative = Vector3.Dot( velocity - own, direction );
			found.Direction = direction;
			found.Carrier = carrier;
		}
		return found;
	}

	public static void SetGhost( SafeguardPropSafety safety, bool ghost, string reason )
	{
		safety.Ghosted = ghost;
		safety.Settled = false;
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

/// <summary>The prop a player last stood on, and how long ago.</summary>
public sealed class SafeguardFloor
{
	public GameObject Root;
	public RealTimeSince Since;
	/// <summary>They sat in it, and have not stood on anything since.</summary>
	public bool Seat;
}

/// <summary>How far a prop is from a player, how fast it comes at them, and how fast counting their own movement.</summary>
public sealed class SafeguardApproach
{
	public float Distance;
	public float Toward;
	public float Relative;
	/// <summary>From the prop towards the player.</summary>
	public Vector3 Direction;
	/// <summary>The velocity it is measured against: that of the floor the player stands on.</summary>
	public Vector3 Carrier;
}
