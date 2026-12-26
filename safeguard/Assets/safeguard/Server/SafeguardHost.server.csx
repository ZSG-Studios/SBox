/// <summary>Host rules as an object: override what you need and pass it to Install. A script reload moves
/// it to the rebuilt code; delegates keep running the old code or are dropped.</summary>
public class SafeguardHostPolicy
{
	/// <summary>True vetoes the action.</summary>
	public virtual bool Deny( Connection caller, GameObject target, int action ) => false;
	/// <summary>True grants a narrow action (locks, collisions).</summary>
	public virtual bool Allow( Connection caller, GameObject target, int action ) => false;
	/// <summary>False refuses the tool.</summary>
	public virtual bool Admit( Connection caller, ToolMode tool ) => true;
}

/// <summary>One non-networked listener and ledger per host scene.</summary>
public sealed class SafeguardHost : Component, IToolActionEvents, Global.ISpawnEvents, Component.IDamageable.IEvents
{
	readonly SafeguardPhysics physics = new();
	bool running;
	public SafeguardPhysics Physics => physics;

	// On awake, inside For(), so a host game's own values set afterwards are not overwritten by the owner's file.
	protected override void OnAwake()
	{
		if ( !Networking.IsHost ) return;
		try { SafeguardRuleFile.Apply( this ); }
		catch ( Exception e ) { Log.Warning( $"Safeguard: saved rules were not applied. {e.Message}" ); }
	}

	protected override void OnStart()
	{
		if ( !Networking.IsHost || running || For( Scene ) != this ) return;
		physics.Start( Scene );
		running = true;
	}

	// An override, not a stage hook: a script reload drops a hook the engine holds.
	protected override void OnFixedUpdate()
	{
		if ( !running || Scene != Game.ActiveScene ) return;
		if ( Protection && SafeguardProtection.State().Host is SafeguardProtectionHost host ) host.StopPulls( Scene );
		physics.FixedTick();
	}

	protected override void OnDestroy()
	{
		running = false;
		physics.Stop();
		if ( Scene.IsValid() ) Scene.GetSystem<SafeguardStartup>()?.Arm();
	}

	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( running ) physics.Damage( e );
	}

	readonly Dictionary<GameObject, SafeguardBuild> roots = new();
	readonly Dictionary<GameObject, SafeguardBuild> members = new();
	readonly Dictionary<Connection, SafeguardGrants> builders = new();
	readonly SafeguardBuddies buddies = new();
	// What each guest was last told is open to them.
	readonly Dictionary<Connection, string> told = new();
	double retell;
	double sweep;
	bool checking;
	int revision;
	System.Func<Connection, GameObject, int, bool> veto;
	System.Func<Connection, GameObject, int, bool> grant;
	System.Func<Connection, ToolMode, bool> admit;
	bool vetoSet;
	bool admitSet;
	SafeguardHostPolicy policy;
	public int Seconds { get; set; } = 300;
	public int Limit { get; set; } = 8;

	/// <summary>Whether another player's lock may be opened with a Lockpick or Hackpad.</summary>
	public bool LockPicking { get; set; } = true;

	/// <summary>Whether other players' builds refuse the physgun, tool gun and carry.</summary>
	bool protection = true;
	public bool Protection
	{
		get => protection;
		set
		{
			if ( protection == value ) return;
			protection = value;
			SafeguardForce.Change();
		}
	}

	/// <summary>The current server rules as key=value lines, with the keys SetSavedRule accepts.</summary>
	public void AppendRuleValues( List<string> lines ) => SafeguardAdminRules.AppendRules( this, lines );

	/// <summary>Set one server rule by its key, within the same bounds as Utilities. Host only.</summary>
	public bool SetSavedRule( string key, int value )
	{
		if ( !Networking.IsHost || !SafeguardAdminRules.SetRule( this, key, value ) ) return false;
		revision++;
		return true;
	}

	public static SafeguardHost For( Scene scene )
	{
		if ( !Networking.IsHost || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene ) return null;
		var existing = scene.GetAllComponents<SafeguardHost>().FirstOrDefault( x => x.IsValid() && !x.GameObject.IsDestroyed );
		if ( existing != null ) return existing;
		var go = scene.CreateObject( true );
		go.Name = "Safeguard";
		go.Flags |= GameObjectFlags.NotNetworked | GameObjectFlags.NotSaved;
		go.NetworkMode = NetworkMode.Never;
		var host = go.AddComponent<SafeguardHost>();
		host.Physics.Start( scene );
		return host;
	}

	bool Live( Connection actor ) => Networking.IsHost && Scene == Game.ActiveScene &&
		!Scene.IsDestroyed && !GameObject.IsDestroyed && SafeguardGrants.Online( actor );

	/// <summary>Install host veto, additional narrow grants and tool admission as one revision.</summary>
	public void Install( System.Func<Connection, GameObject, int, bool> deny,
		System.Func<Connection, GameObject, int, bool> allow, System.Func<Connection, ToolMode, bool> tool )
	{
		revision++;
		veto = deny;
		grant = allow;
		admit = tool;
		vetoSet = deny != null;
		admitSet = tool != null;
		policy = null;
	}

	/// <summary>Install a reload-safe policy. It replaces any delegates. Null clears it.</summary>
	public void Install( SafeguardHostPolicy value )
	{
		Install( null, null, null );
		policy = value;
	}

	public bool TrackSpawn( GameObject root, Connection actor )
	{
		if ( !Register( root, actor, out var added ) ) return false;
		if ( added ) physics.Track( root );
		return true;
	}

	bool Register( GameObject root, Connection actor, out bool added )
	{
		added = false;
		if ( !Live( actor ) || !SafeguardBuild.Safe( root, Scene ) || root.Root != root ) return false;
		if ( roots.TryGetValue( root, out var old ) ) return old.Owner == actor && old.Keep( Scene, members );
		var build = new SafeguardBuild { Root = root, Owner = actor, Session = actor.Id };
		foreach ( var go in root.GetAllObjects( false ) )
		{
			if ( !SafeguardBuild.Safe( go, Scene ) )
			{
				if ( SafeguardBuild.Passing( go ) ) continue;
				return false;
			}
			// A part of the same owner's smaller build moves into this one.
			var held = members.TryGetValue( go, out var other );
			if ( held && other.Owner != actor ) return false;
			if ( !held && build.Fixture( go ) ) continue;
			var item = go.GetComponent<Ownable>( true );
			if ( item.IsValid() && item.Owner != actor ) return false;
			if ( !build.LinkLeaf( go ) ) build.Members.Add( go );
		}
		if ( !build.Members.Contains( root ) ) return false;
		build.Item = root.GetComponent<Ownable>( true );
		if ( !build.Item.IsValid() ) build.Item = Ownable.Set( root, actor );
		if ( !build.Current( Scene, members ) ) return false;
		foreach ( var go in build.Members )
		{
			if ( members.TryGetValue( go, out var other ) )
			{
				other.Members.Remove( go );
				other.Away.Remove( go );
				build.Paid |= other.Paid;
			}
			members[go] = build;
		}
		roots.Add( root, build );
		added = true;
		revision++;
		return true;
	}

	/// <summary>A save load or map change restores objects without spawn events. Their owner is the one the
	/// game restored on the server's Ownable. A build whose owner left is forgotten and stays open.</summary>
	void Adopt( GameObject target )
	{
		if ( !Networking.IsHost || !SafeguardBuild.Safe( target, Scene ) ) return;
		var root = target.Root;
		if ( members.TryGetValue( target, out var build ) || members.TryGetValue( root, out build ) )
		{
			if ( SafeguardGrants.Online( build.Owner ) ) return;
			revision++;
			roots.Remove( build.Root );
			build.Forget( members );
		}
		var item = root.GetComponent<Ownable>( true );
		var owner = item.IsValid() ? item.Owner : null;
		if ( owner != null ) Register( root, owner, out _ );
	}

	SafeguardBuild Lookup( GameObject go )
	{
		if ( !go.IsValid() || !members.TryGetValue( go, out var build ) && !members.TryGetValue( go.Root, out build ) ) return null;
		// A new part is not a member until the record has been built again.
		if ( !build.Keep( Scene, members ) )
		{
			Explain( build );
			return null;
		}
		if ( go.Root != build.Root ||
			!members.TryGetValue( go, out var mine ) || mine != build ) return null;
		return build;
	}

	// The one refusal the owner cannot work out alone.
	void Explain( SafeguardBuild build )
	{
		if ( !build.LooseBody || !Live( build.Owner ) || RealTime.Now < build.Told ) return;
		build.Told = RealTime.Now + 5;
		Notices.SendLocalizedNotice( build.Owner, "block", Color.Red, "#safeguard.page.loose_body", new Dictionary<string, string>(), 6 );
	}

	public Connection Owner( GameObject go )
	{
		var build = Lookup( go );
		return build != null && Live( build.Owner ) ? build.Owner : null;
	}

	/// <summary>Only an active owner's unpaid root is selectable in Utilities.</summary>
	public GameObject ShareTarget( Connection caller, GameObject target )
	{
		if ( !Live( caller ) ) return null;
		Adopt( target );
		var build = Lookup( target );
		return build != null && build.Owner == caller && !build.Paid ? build.Root : null;
	}

	public void AppendGrants( Connection caller, GameObject target, List<string> lines )
	{
		if ( !Live( caller ) ) return;
		Adopt( target );
		var now = RealTime.Now;
		if ( builders.TryGetValue( caller, out var trusted ) ) trusted.Append( lines, "trust", now, Limit );
		var build = Lookup( target );
		if ( build != null && build.Owner == caller && !build.Paid ) build.Shares?.Append( lines, "prop", now, Limit );
		foreach ( var other in Connection.All )
		{
			if ( other == caller ) continue;
			if ( buddies.All( Account( caller ), Account( other ) ) ) lines.Add( $"trust.{other.Id:D}.build=1" );
			if ( build != null && build.Owner == caller && !build.Paid && buddies.Has( Account( caller ), Account( other ), build.Root ) )
				lines.Add( $"prop.{other.Id:D}.build=1" );
		}
	}

	/// <summary>Trim now so raising the cap cannot revive entries before the periodic sweep.</summary>
	public void ApplyLimit( int limit )
	{
		if ( !Networking.IsHost || limit < 0 || limit > 64 ) return;
		revision++;
		Limit = limit;
		var now = RealTime.Now;
		foreach ( var table in builders.Values ) table.Refresh( now, limit );
		foreach ( var build in roots.Values ) build.Shares?.Refresh( now, limit );
		buddies.Trim( limit );
		Shares();
	}

	public bool MarkPaid( GameObject go )
	{
		var build = Lookup( go );
		if ( build == null || !Live( build.Owner ) ) return false;
		revision++;
		build.Paid = true;
		build.Shares = null;
		SafeguardForce.Change();
		return true;
	}

	public bool SetGrant( Connection caller, GameObject target, Connection recipient, SafeguardAction action, bool allow )
	{
		if ( !Live( caller ) || recipient == caller || !SafeguardGrants.Narrow( action ) ) return false;
		Adopt( target );
		var build = Lookup( target );
		if ( build == null || build.Owner != caller || build.Paid ) return false;
		revision++;
		if ( build.Shares == null ) build.Shares = new SafeguardGrants();
		return build.Shares.Change( recipient, action, allow, RealTime.Now, Seconds, Limit );
	}

	public bool Trust( Connection caller, Connection recipient, SafeguardAction action, bool allow )
	{
		if ( !Live( caller ) || recipient == caller || !SafeguardGrants.Narrow( action ) ) return false;
		revision++;
		if ( !builders.TryGetValue( caller, out var shares ) )
		{
			shares = new SafeguardGrants();
			builders.Add( caller, shares );
		}
		return shares.Change( recipient, action, allow, RealTime.Now, Seconds, Limit );
	}

	public void RevokeAll( Connection caller )
	{
		if ( !Live( caller ) ) return;
		revision++;
		builders.Remove( caller );
		foreach ( var build in roots.Values )
			if ( build.Owner == caller ) build.Shares = null;
		buddies.Clear( Account( caller ) );
		Shares();
	}

	// Who a share is kept under. A second local client runs on the host's own Steam account, so it is told
	// apart by its connection; real players never share an account.
	static string Account( Connection actor ) => Account( actor, actor.IsHost ? null : Connection.Host );

	/// <summary>The same for a player on this server, or for the server itself when that is null. Compared as text:
	/// the script engine has no == for a SteamId, and only says so when it runs.</summary>
	public static string Account( Connection actor, Connection server )
	{
		var steam = actor.SteamId.ToString();
		return server is not null && server.SteamId.ToString() == steam ? steam + "/" + actor.Id.ToString( "N" ) : steam;
	}

	/// <summary>Let <paramref name="recipient"/> build and wire on the caller's things, or stop them: on the one
	/// build holding <paramref name="target"/>, or on all of them when it is null. It lasts until removed.</summary>
	public bool SetBuddy( Connection caller, GameObject target, Connection recipient, bool allow )
	{
		if ( !Live( caller ) || recipient is null || recipient == caller ) return false;
		GameObject root = null;
		if ( target is not null )
		{
			root = ShareTarget( caller, target );
			if ( root is null ) return false;
		}
		revision++;
		if ( !buddies.Set( Account( caller ), Account( recipient ), root, allow, Limit ) ) return false;
		Shares();
		return true;
	}

	/// <summary>Take back one remembered player, by account, for all the caller's builds and single ones.</summary>
	public void DropBuddy( Connection caller, string account )
	{
		if ( !Live( caller ) ) return;
		revision++;
		buddies.Remove( Account( caller ), account );
		Shares();
	}

	/// <summary>The caller's own machine remembers sharing all their builds with this account. Taken like a
	/// click on the page: the caller's builds only, within the limit.</summary>
	public bool KeepBuddy( Connection caller, string account )
	{
		if ( !Live( caller ) || account == caller.SteamId.ToString() ) return false;
		revision++;
		if ( !buddies.Set( Account( caller ), account, null, true, Limit ) ) return false;
		Shares();
		return true;
	}

	/// <summary>Whether <paramref name="owner"/> lets <paramref name="caller"/> build and wire on this root.
	/// Sharing one build covers what its owner joined to it, not what is wired to it. A paid build is never shared.</summary>
	public bool Shared( Connection owner, Connection caller, GameObject root )
	{
		if ( !buddies.Any || owner is null || caller is null || owner == caller || !root.IsValid() ) return false;
		var from = Account( owner );
		var to = Account( caller );
		if ( !buddies.Knows( from, to ) || members.TryGetValue( root, out var build ) && build.Paid ) return false;
		physics.Groups.Refresh( Scene );
		return buddies.Covers( from, to, owner.Id, root, physics.Groups );
	}

	readonly SafeguardLoans loans = new();

	/// <summary>The caller takes hold of a root they may grab. If only a share of one build lets them, they may finish
	/// moving it when that undoes its weld.</summary>
	public void Lend( Connection caller, GameObject root )
	{
		if ( !buddies.Any || caller is null || OwnerOf( root ) is not { } owner || owner == caller || Sold( root ) ) return;
		physics.Groups.Refresh( Scene );
		var from = buddies.From( Account( owner ), Account( caller ), owner.Id, root, physics.Groups );
		if ( from is not null && from != root )
			loans.Give( root, caller.Id, owner.Id, from, physics.Groups.Of( root, owner.Id ), RealTime.Now );
	}

	/// <summary>A part the caller is still moving, with what is on it, or null.</summary>
	public List<GameObject> Lent( Connection caller, GameObject root )
	{
		if ( !buddies.Any || caller is null ) return null;
		physics.Groups.Refresh( Scene );
		return loans.Take( root, caller.Id, physics.Groups, x => Stands( x ), RealTime.Now );
	}

	bool Stands( SafeguardLoan loan ) => OwnerOf( loan.Part ) is { } owner && owner.Id == loan.Owner && !Sold( loan.Part ) &&
		Connection.Find( loan.Guest ) is { } guest && buddies.Has( Account( owner ), Account( guest ), loan.From );

	/// <summary>Read the links as they were before a tool made these. A tool may also name something that was there
	/// already, which the ledger knows; that keeps its links.</summary>
	public void ReadBefore( List<GameObject> created )
	{
		var fresh = new HashSet<GameObject>();
		foreach ( var go in created )
			if ( go.IsValid() )
				foreach ( var part in go.GetAllObjects( false ) )
					if ( !members.ContainsKey( part ) ) fresh.Add( part );
		physics.Groups.Read( Scene, fresh );
	}

	/// <summary>Whether <paramref name="player"/> has themself shared all their builds with <paramref name="mover"/>.
	/// For trusting what the mover does to them: nobody can switch that on for someone else.</summary>
	public bool SharesAll( Connection player, Connection mover ) =>
		player is not null && mover is not null && player != mover && buddies.All( Account( player ), Account( mover ) );

	/// <summary>Whether this is part of a paid build.</summary>
	public bool Sold( GameObject go ) => go.IsValid() &&
		(members.TryGetValue( go, out var build ) || members.TryGetValue( go.Root, out build )) && build.Paid;

	/// <summary>A root and what is joined to it that counts for the caller, as of the last half second.</summary>
	public List<GameObject> Counted( Connection caller, GameObject root )
	{
		physics.Groups.Refresh( Scene );
		return physics.Groups.Joins.Counted( root, IdOf( root ), caller?.Id ?? Guid.Empty );
	}

	/// <summary>Whether another player joined this part of theirs to the caller's build, as of the last half second.</summary>
	public bool Attached( Connection caller, GameObject part, bool far )
	{
		if ( caller is null || !part.IsValid() || Sold( part ) ) return false;
		physics.Groups.Refresh( Scene );
		return physics.Groups.Joins.Attached( part, caller.Id, far, go => IdOf( go ) );
	}

	static Connection OwnerOf( GameObject go ) => go.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner;

	static Guid IdOf( GameObject go ) => OwnerOf( go ) is { } owner ? owner.Id : Guid.Empty;

	// Whether two players' builds are joined anywhere. Reading every link each second only for this is too dear.
	bool Mixed( HashSet<GameObject> paid )
	{
		if ( !Protection ) return false;
		foreach ( var joint in Scene.GetAllComponents<Joint>() )
			if ( joint.IsValid() && (Apart( joint.GameObject, joint.Body, paid ) || Apart( joint.GameObject, joint.AnchorBody, paid )) ) return true;
		foreach ( var link in Scene.GetAllComponents<ManualLink>() )
			if ( link.IsValid() && Apart( link.GameObject, link.Body, paid ) ) return true;
		return false;
	}

	// A paid build stands alone, also among its owner's.
	static Guid KeyOf( GameObject root, HashSet<GameObject> paid ) => paid.Contains( root ) ? root.Id : IdOf( root );

	// Something nobody owns may be in between, but not the map.
	static bool Apart( GameObject from, GameObject to, HashSet<GameObject> paid )
	{
		if ( !to.IsValid() || from.Root == to.Root ) return false;
		var one = KeyOf( from.Root, paid );
		var other = KeyOf( to.Root, paid );
		if ( one == other ) return false;
		return one != Guid.Empty && other != Guid.Empty ||
			(one == Guid.Empty ? from : to).Root.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is not null;
	}

	void Shares()
	{
		SafeguardForce.Change();
		Tell();
	}

	// Tell each guest whose things their machine should not refuse: owners, and single roots.
	void Tell()
	{
		if ( !Connection.All.Any( x => !x.IsHost && Live( x ) ) )
		{
			told.Clear();
			loans.Trim( RealTime.Now );
			return;
		}
		var paid = new HashSet<GameObject>();
		foreach ( var build in roots.Values )
			if ( build.Paid && build.Root.IsValid() ) paid.Add( build.Root );
		var mixed = Mixed( paid );
		if ( !buddies.Any && !mixed && told.Count == 0 ) return;
		if ( RealTime.Now >= retell )
		{
			// Said again now and then, for a machine whose scripts reloaded.
			retell = RealTime.Now + 10;
			foreach ( var guest in told.Keys.ToArray() )
				if ( !Live( guest ) ) told.Remove( guest );
				else if ( told[guest].Length > 0 ) told[guest] = null;
		}
		var online = new Dictionary<string, Guid>();
		foreach ( var owner in Connection.All ) online[Account( owner )] = owner.Id;
		var joined = new Dictionary<Guid, HashSet<Guid>>();
		loans.Trim( RealTime.Now );
		physics.Groups.Refresh( Scene );
		if ( mixed ) physics.Groups.Joins.Open( go => paid.Contains( go ) ? Guid.Empty : IdOf( go ), joined );
		// Worked out once for everyone: which builds a copy may take someone else's along with.
		var crossing = mixed ? physics.Groups.Joins.Crossing( go => KeyOf( go, paid ) ) : new HashSet<Guid>();
		foreach ( var guest in Connection.All )
		{
			if ( guest.IsHost || !Live( guest ) ) continue;
			var open = new HashSet<Guid>();
			buddies.Open( Account( guest ), online, paid, physics.Groups,
				part => OwnerOf( part ) is { } other ? Account( other ) : null, open );
			if ( joined.TryGetValue( guest.Id, out var parts ) ) open.UnionWith( parts );
			loans.Open( guest.Id, physics.Groups, x => Stands( x ), RealTime.Now, open );
			var closed = paid.Where( x => !crossing.Contains( x.Id ) && open.Contains( IdOf( x ) ) ).Select( x => x.Id ).Concat( crossing );
			var wire = string.Join( ",", open.OrderBy( x => x ).Select( x => x.ToString() )
				.Concat( closed.OrderBy( x => x ).Select( x => "!" + x.ToString() ) ) );
			told.TryGetValue( guest, out var last );
			if ( wire == (last ?? "") && !(told.ContainsKey( guest ) && last == null) ) continue;
			// With nothing open any more they are told once, then there is nothing to keep up to date.
			if ( wire == "" ) told.Remove( guest );
			else told[guest] = wire;
			SafeguardOpen.Send( guest, wire );
		}
	}

	bool Granted( Connection caller, GameObject target, int action ) =>
		policy != null ? policy.Allow( caller, target, action ) : grant != null && grant( caller, target, action );

	/// <summary>Additional veto only. Every consumer still checks stock rights at commit.</summary>
	public bool AllowsExisting( Connection caller, GameObject target, SafeguardAction action )
	{
		if ( checking ) { revision++; return false; }
		if ( !Networking.IsHost || !Scene.IsValid() || Scene.IsDestroyed || Scene != Game.ActiveScene || GameObject.IsDestroyed || !target.IsValid() || target.IsDestroyed || target.Scene != Scene ||
			(int)action < 0 || (int)action > (int)SafeguardAction.Duplicate ) return false;
		var root = target.Root;
		if ( !root.IsValid() || root.IsDestroyed || root == Scene ) return false;
		Adopt( target );
		if ( members.ContainsKey( target ) || members.ContainsKey( root ) ) return Can( caller, target, action );
		// A new parent must not hide a tracked subtree.
		foreach ( var go in root.GetAllObjects( false ) )
			if ( members.ContainsKey( go ) ) return false;
		// Something that could not join the ledger still belongs to its owner.
		var item = target.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		if ( item.IsValid() && item.Owner is { } owner && owner != caller ) return false;
		return true;
	}

	/// <summary>Explicit guest authorization only. Consumers verify the device and handle its owner separately.</summary>
	public bool AllowsKeypad( Connection caller, GameObject target )
	{
		// A keypad from before Safeguard was there is not in the ledger yet.
		if ( !checking ) Adopt( target );
		return Can( caller, target, SafeguardAction.Keypad );
	}

	bool failed;

	public bool Can( Connection caller, GameObject target, SafeguardAction action )
	{
		if ( checking ) { revision++; return false; }
		if ( !Live( caller ) || (int)action < (int)SafeguardAction.Edit || (int)action > (int)SafeguardAction.Keypad ) return false;
		checking = true;
		var before = revision;
		try
		{
			var build = Lookup( target );
			if ( build == null || build.Paid && (action == SafeguardAction.Delete || action == SafeguardAction.Duplicate) ) return false;
			var keypad = action == SafeguardAction.Keypad;
			if ( keypad && (caller == build.Owner || build.Paid || build.Root != target || !target.Active || !Active) ) return false;
			// A veto that was installed and then lost refuses.
			if ( vetoSet && veto == null ) return false;
			// Only a callback can change the build between the lookup above and the answer.
			var asked = veto != null || policy != null || caller != build.Owner;
			if ( veto != null && veto( caller, target, (int)action ) ) return false;
			if ( policy != null && policy.Deny( caller, target, (int)action ) ) return false;
			if ( caller != build.Owner )
			{
				if ( build.Paid ) return false;
				// Build and wire covers everything but the keypad, which is shared on its own.
				if ( keypad || !Shared( build.Owner, caller, build.Root ) )
				{
					if ( !SafeguardGrants.Narrow( action ) ) return false;
					var now = RealTime.Now;
					var shared = build.Shares != null && build.Shares.Allows( caller, action, now, Limit );
					if ( !shared && builders.TryGetValue( build.Owner, out var trusted ) )
						shared = trusted.Allows( caller, action, now, Limit );
					if ( !shared && (keypad || !Granted( caller, target, (int)action )) ) return false;
					// Keypad input never grants physical access to the linked assembly.
					if ( !keypad && !SafeguardLinks.Isolated( Scene, build.Root ) ) return false;
				}
			}
			return revision == before && Live( caller ) && (!asked || Lookup( target ) == build) && (!keypad || Active && target.Active);
		}
		catch ( Exception e )
		{
			// Still refused. Said once: the physgun asks every physics step.
			if ( !failed ) Log.Warning( e, "Safeguard: a permission check failed, so it refused." );
			failed = true;
			return false;
		}
		finally { checking = false; }
	}

	public void OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( Networking.IsHost && e.Player != null && !Live( e.Player ) ) e.Cancelled = true;
	}

	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		if ( !Networking.IsHost || e.Objects == null ) return;
		foreach ( var go in e.Objects )
		{
			physics.Track( go );
			TrackSpawn( go, e.Player );
		}
		SafeguardProtectionHost.Mark( Scene, Protection );
		SafeguardPhysicsTags.SendGhosts();
	}

	public void OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( !Networking.IsHost || e.Cancelled ) return;
		try
		{
			var before = revision;
			if ( !Live( e.Player ) || !e.Tool.IsValid() || e.Tool.Scene != Scene ||
				!e.Tool.Player.IsValid() || e.Tool.Player.Network.Owner != e.Player ||
				(admitSet && admit == null) || (admit != null && !admit( e.Player, e.Tool )) ||
				(policy != null && !policy.Admit( e.Player, e.Tool )) || revision != before ) e.Cancelled = true;
			else if ( Protection && !SafeguardProtectionHost.Aimed( e.Player, e.Tool, e.Input, e.UpdatingExisting ) ) e.Cancelled = true;		}
		catch ( Exception ) { e.Cancelled = true; }
	}

	public void OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( !Live( e.Player ) || e.CreatedObjects == null ) return;
		if ( Protection ) SafeguardProtectionHost.Unjoin( e.Player, e.CreatedObjects );
		foreach ( var go in e.CreatedObjects ) if ( go.IsValid() ) TrackSpawn( go, e.Player );
		SafeguardProtectionHost.Mark( Scene, Protection );
	}

	protected override void OnUpdate()
	{
		Scene.GetSystem<SafeguardStartup>()?.Rest();
		if ( running ) physics.Frame();
		SafeguardPhysicsTags.Flush();
		var now = RealTime.Now;
		if ( now < sweep ) return;
		sweep = now + 1;
		// A host already alive when a reload brought new code has not run OnStart under it.
		if ( !running ) OnStart();
		// A script reload drops the published delegate, so publish a fresh one.
		new SafeguardKeypad().Publish();
		new SafeguardForce().Publish();
		new SafeguardProtectionHost().Bind();
		SafeguardProtectionHost.Mark( Scene, Protection );		foreach ( var owner in builders.Keys.ToArray() )
		{
			if ( !Live( owner ) ) builders.Remove( owner );
			else builders[owner].Refresh( now, Limit );
		}
		foreach ( var build in roots.Values.ToArray() )
		{
			if ( build.Root.IsValid() && !build.Root.IsDestroyed )
			{
				build.Shares?.Refresh( now, Limit );
				continue;
			}
			if ( build.Members.Concat( build.Away ).Any( go => go.IsValid() && !go.IsDestroyed ) ) continue;
			roots.Remove( build.Root );
			build.Forget( members );
		}
		buddies.Trim( Limit );
		Tell();
	}
}
