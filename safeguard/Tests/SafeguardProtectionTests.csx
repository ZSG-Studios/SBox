/// <summary>Who may touch a build others joined something to. The rules alone with made-up players, then the
/// host's own answers for both sides when a second player is there.</summary>
public static class SafeguardProtectionTests
{
	public static string Run()
	{
		var actor = Connection.Local;
		if ( !Networking.IsHost || !SafeguardGrants.Online( actor ) ) return "Host required";
		var check = new SafeguardCheck();
		var made = new List<GameObject>();
		try
		{
			Joins( check, made );
			Makers( check, made, actor );
			Stretch( check, made, actor );
			Moving( check, made, actor );
			Copies( check, made, actor );
			Tools( check, made );
			Pointer( check, actor );
			Mounted( check, made, null, actor, false );
			Mounted( check, made, actor, actor, true );
			if ( Connection.All.FirstOrDefault( x => !x.IsHost ) is { } guest ) Players( check, made, actor, guest );
		}
		finally
		{
			foreach ( var go in made )
				if ( go.IsValid() && !go.IsDestroyed ) go.DestroyImmediate();
		}
		return check.Result();
	}

	// Far from the map and each other, held still.
	static GameObject Block( List<GameObject> made, Connection owner = null )
	{
		var go = Game.ActiveScene.CreateObject( true );
		go.WorldPosition = new Vector3( 0, made.Count * 100, 20000 );
		go.AddComponent<Rigidbody>().MotionEnabled = false;
		if ( owner is not null ) Ownable.Set( go, owner );
		made.Add( go );
		return go;
	}

	static GameObject Weld( GameObject on, GameObject to, Connection owner )
	{
		var go = new GameObject( on, false, "weld" );
		go.AddComponent<FixedJoint>().Body = to;
		if ( owner is not null ) Ownable.Set( go, owner );
		go.Enabled = true;
		return go;
	}

	static SafeguardJoin Link( GameObject from, GameObject to, Guid maker, bool placed = true, bool wire = false, bool known = true ) =>
		new() { From = from, To = to, Maker = maker, Placed = placed, Wire = wire, Known = known };

	static void Joins( SafeguardCheck check, List<GameObject> made )
	{
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var hull = Block( made );
		var wing = Block( made );
		var near = Block( made );
		var far = Block( made );
		var owners = new Dictionary<GameObject, Guid> { [hull] = a, [wing] = a, [near] = b, [far] = b };

		// B joined B's two parts to A's build of two.
		var joins = new SafeguardJoins();
		joins.Add( Link( hull, wing, a ) );
		joins.Add( Link( near, wing, b ) );
		joins.Add( Link( far, near, b ) );
		check.True( joins.Counted( hull, a, a ).Count == 2, "what another player joined does not count against the owner" );
		check.True( joins.Counted( near, b, a ).Count == 4, "from the other player's part, the owner reaches both builds" );
		check.True( joins.Counted( near, b, b ).Count == 3 && !joins.Counted( near, b, b ).Contains( hull ),
			"its own player reaches what they joined, and no further into the owner's build" );
		check.True( joins.Attached( near, a, false, go => owners[go] ) && joins.Attached( near, a, true, go => owners[go] ),
			"the owner may handle and tool a part joined to their build" );
		check.True( !joins.Attached( far, a, false, go => owners[go] ) && joins.Attached( far, a, true, go => owners[go] ),
			"and only handle what hangs on it further out" );
		check.True( !joins.Attached( wing, b, true, go => owners[go] ), "joining something gives no right to the owner's build" );
		check.True( !joins.Attached( near, Guid.NewGuid(), true, go => owners[go] ), "a third player gets nothing" );
		var open = new Dictionary<Guid, HashSet<Guid>>();
		joins.Open( go => owners[go], open );
		check.True( open.Count == 1 && open[a].SetEquals( new[] { near.Id, far.Id } ), "only the owner's machine is told of those parts" );

		// A joined A's build to B's prop: B has to agree, and gives nothing by it.
		joins = new SafeguardJoins();
		joins.Add( Link( hull, near, a ) );
		check.True( joins.Counted( hull, a, a ).Contains( near ) && !joins.Attached( near, a, true, go => owners[go] ),
			"a player's own weld to a stranger's prop counts, and gives no right to it" );

		// B's latch caught A's prop by itself, and a wire runs between them.
		joins = new SafeguardJoins();
		joins.Add( Link( near, hull, b, placed: false ) );
		joins.Add( Link( near, hull, a, placed: false, wire: true ) );
		check.True( joins.Counted( hull, a, a ).Count == 1, "a wire or a latch never locks the owner out" );
		check.True( !joins.Attached( near, a, true, go => owners[go] ), "and neither opens the other player's build" );

		// Nothing says who made it, and a build that is nobody's: strict, as before.
		joins = new SafeguardJoins();
		joins.Add( Link( hull, near, Guid.Empty, known: false ) );
		check.True( joins.Counted( hull, a, a ).Count == 2, "a joint nobody is named for counts" );
		joins = new SafeguardJoins();
		joins.Add( Link( hull, near, b ) );
		check.True( joins.Counted( hull, Guid.Empty, a ).Count == 2, "on an ownerless prop everything counts" );
	}

	static void Makers( SafeguardCheck check, List<GameObject> made, Connection actor )
	{
		var one = Block( made, actor );
		var two = Block( made, actor );
		var weld = Weld( one, two, actor );
		var caught = Weld( two, one, null );
		caught.Flags |= GameObjectFlags.NotNetworked;
		var joins = new SafeguardJoins();
		joins.Read( Game.ActiveScene );
		var mine = joins.All.Where( x => x.From == one || x.To == one ).ToList();
		check.True( mine.Count == 2 && mine.All( x => x.Known && x.Maker == actor.Id ), "a joint goes by its own owner, else its holder's" );
		check.True( mine.Count( x => x.Placed ) == 1, "one a part made by itself is told apart" );

		// Someone else's weld has no body, so it is passed over; their body is not.
		var host = SafeguardHost.For( Game.ActiveScene );
		weld.DestroyImmediate();
		caught.DestroyImmediate();
		check.True( host.TrackSpawn( one, actor ), "tracked" );
		var theirs = Weld( one, two, null );
		Ownable.Set( theirs, null );
		check.True( host.Can( actor, one, SafeguardAction.Edit ) && host.Owner( one ) == actor && host.Owner( theirs ) is null,
			"another player's weld on a build leaves it its owner's" );
		theirs.AddComponent<Rigidbody>().MotionEnabled = false;
		check.True( !host.Can( actor, one, SafeguardAction.Edit ), "another player's body on it still refuses" );
		theirs.DestroyImmediate();
	}

	static GameObject Wire( GameObject one, GameObject two, Connection owner )
	{
		var first = new GameObject( one, false, "link" );
		var second = new GameObject( two, false, "link" );
		first.AddComponent<ManualLink>().Body = second;
		second.AddComponent<ManualLink>().Body = first;
		foreach ( var end in new[] { first, second } )
		{
			if ( owner is not null )
			{
				Ownable.Set( end, owner );
				end.Flags |= GameObjectFlags.NotNetworked;
			}
			end.Enabled = true;
		}
		return first;
	}

	// The joint a tool of someone else's leaves under the first build. Alone, someone else is nobody who is here.
	static GameObject Theirs( GameObject on, GameObject to, string kind )
	{
		var go = new GameObject( on, false, kind );
		Joint joint = kind switch
		{
			"hinge" => go.AddComponent<HingeJoint>(),
			"slider" => go.AddComponent<SliderJoint>(),
			"ball" => go.AddComponent<BallJoint>(),
			"spring" => go.AddComponent<SpringJoint>(),
			_ => go.AddComponent<FixedJoint>()
		};
		joint.Body = to;
		Ownable.Set( go, null );
		go.Enabled = true;
		return go;
	}

	// One shared build and another of the same owner's, tied together in every way a guest can.
	static void Stretch( SafeguardCheck check, List<GameObject> made, Connection actor )
	{
		var scene = Game.ActiveScene;
		var shared = Block( made, actor );
		var closed = Block( made, actor );
		var buddies = new SafeguardBuddies();
		buddies.Set( "a", "b", shared, true, 8 );
		var groups = new SafeguardGroups();

		// Covered by the rule, and told to the guest's own machine.
		bool Reaches( GameObject root )
		{
			groups.Read( scene );
			var open = new HashSet<Guid>();
			buddies.Open( "b", new Dictionary<string, Guid> { ["a"] = actor.Id }, new(), groups, go => "a", open );
			var covers = buddies.Covers( "a", "b", actor.Id, root, groups );
			check.True( covers == open.Contains( root.Id ), "both machines agree" );
			return covers;
		}

		check.True( Reaches( shared ) && !Reaches( closed ), "one build only" );
		foreach ( var turn in new[] { false, true } )
		{
			var one = turn ? closed : shared;
			var two = turn ? shared : closed;
			var wire = Wire( one, two, null );
			check.True( !Reaches( closed ), "Sandbox's own wire stretches nothing" );
			wire.DestroyImmediate();
			wire = Wire( one, two, actor );
			check.True( !Reaches( closed ), "a Circuit wire stretches nothing, although it names the owner" );
			wire.DestroyImmediate();
			foreach ( var kind in new[] { "weld", "hinge", "slider", "ball", "spring" } )
			{
				var joint = Theirs( one, two, kind );
				check.True( !Reaches( closed ), $"someone else's {kind} stretches nothing" );
				joint.DestroyImmediate();
			}
			var rope = new GameObject( one, true, "rope" );
			rope.AddComponent<VerletRope>().Attachment = two;
			check.True( !Reaches( closed ), "a rope's look stretches nothing" );
			rope.DestroyImmediate();
			var caught = Weld( one, two, null );
			caught.Flags |= GameObjectFlags.NotNetworked;
			check.True( !Reaches( closed ), "what a latch or socket caught stretches nothing" );
			caught.DestroyImmediate();
		}

		// A guest's stacked copy, pasted prop or placed part is theirs, and so are its joints.
		var part = Block( made );
		Ownable.Set( part, null );
		var ties = new[] { Theirs( part, shared, "weld" ), Theirs( part, closed, "weld" ) };
		check.True( !Reaches( closed ), "nor does a guest's own part joined to both" );
		foreach ( var tie in ties ) tie.DestroyImmediate();
		part.AddComponent<FixedJoint>().Body = shared;
		part.AddComponent<FixedJoint>().Body = closed;
		check.True( !Reaches( closed ), "nor one with the joints on itself" );
		part.DestroyImmediate();

		// What the owner joined stays covered: by a tool, and by a part that holds itself.
		var weld = Weld( shared, closed, actor );
		check.True( Reaches( closed ), "the owner's own weld is covered" );
		groups.Read( scene, new HashSet<GameObject> { weld } );
		check.True( groups.Of( shared, actor.Id ).Count == 1, "a new weld can be left out" );
		weld.DestroyImmediate();
		closed.AddComponent<FixedJoint>().Body = shared;
		check.True( Reaches( closed ), "and so is the owner's part on it" );
	}

	// Sandbox's Duplicator takes along everything joined or wired to a build, also what is closed to the player.
	static void Copies( SafeguardCheck check, List<GameObject> made, Connection actor )
	{
		var shared = Block( made, actor );
		var wing = Block( made, actor );
		var closed = Block( made, actor );
		var beyond = Block( made, actor );
		var roped = Block( made, actor );
		Weld( shared, wing, actor );
		Weld( beyond, closed, actor );
		new GameObject( shared, true, "rope" ).AddComponent<VerletRope>().Attachment = roped;
		var groups = new SafeguardGroups();
		var open = new HashSet<GameObject> { shared, wing, beyond };
		foreach ( var kind in new[] { "Sandbox wire", "Circuit wire", "latch" } )
		{
			var tie = kind == "latch" ? Weld( shared, closed, null ) : Wire( shared, closed, kind == "Circuit wire" ? actor : null );
			if ( kind == "latch" ) tie.Flags |= GameObjectFlags.NotNetworked;
			groups.Read( shared.Scene );
			var left = new List<GameObject>();
			var parts = groups.Joins.Copied( shared, x => open.Contains( x ), left );
			check.True( parts.Count == 2 && parts.Contains( wing ), $"{kind}: a copy takes what is joined and open, not what is closed or beyond it" );
			check.True( left.Count == 1 && left[0] == closed, $"{kind}: and names what it left out once" );
			tie.DestroyImmediate();
		}
		groups.Read( shared.Scene );
		// Whose build is whose: only what is tied to another owner's needs the host to look at a copy.
		var mine = Guid.NewGuid();
		var theirs = Guid.NewGuid();
		var wire = Wire( shared, closed, null );
		groups.Read( shared.Scene );
		System.Func<GameObject, Guid> split = x => x == closed || x == beyond ? theirs : mine;
		check.True( groups.Joins.Crossing( x => made.Contains( x ) ? split( x ) : Guid.Empty )
			.SetEquals( new[] { shared.Id, wing.Id, closed.Id, beyond.Id } ), "all of a build that reaches another owner's is named" );
		check.True( groups.Joins.Crossing( x => made.Contains( x ) ? mine : Guid.Empty ).Count == 0, "one owner's joined builds are not" );
		check.True( groups.Joins.Crossing( x => x == wing ? mine : x == beyond ? theirs : Guid.Empty ).Count == 4,
			"what nobody owns in between passes it on" );
		wire.DestroyImmediate();
		groups.Read( shared.Scene );
		check.True( groups.Joins.Crossing( x => made.Contains( x ) ? split( x ) : Guid.Empty ).Count == 0, "without the wire, nothing is" );
		var none = new List<GameObject>();
		groups.Joins.Copied( shared, x => x != roped && x != closed, none );
		check.True( none.Count == 0, "with nothing tied to it, a build is copied as usual; a rope's look ties nothing" );
	}

	static bool Has( string copy, GameObject go )
	{
		if ( string.IsNullOrEmpty( copy ) ) return false;
		foreach ( var item in Json.Deserialize<DuplicationData>( copy ).Objects )
			if ( item["__guid"].ToString() == go.Id.ToString() ) return true;
		return false;
	}

	// Picking up a part undoes its weld. Whoever has it by a share of its build may finish the move.
	static void Moving( SafeguardCheck check, List<GameObject> made, Connection actor )
	{
		var scene = Game.ActiveScene;
		var guest = Guid.NewGuid();
		var hull = Block( made, actor );
		var part = Block( made, actor );
		var lamp = Block( made, actor );
		var other = Block( made, actor );
		var weld = Weld( part, hull, actor );
		Weld( lamp, part, actor );
		var groups = new SafeguardGroups();
		groups.Read( scene );
		var loans = new SafeguardLoans();
		var stands = true;
		var now = 100.0;
		void Give() => loans.Give( part, guest, actor.Id, hull, groups.Of( part, actor.Id ), now );
		List<GameObject> Take( GameObject root, Guid who ) => loans.Take( root, who, groups, x => stands, now );
		bool Told()
		{
			var open = new HashSet<Guid>();
			loans.Open( guest, groups, x => stands, now, open );
			return open.Contains( part.Id ) && open.Count == 1;
		}

		check.True( Take( part, guest ) is null, "nothing without a grab" );
		Give();
		weld.DestroyImmediate();
		groups.Read( scene );
		check.True( Take( part, guest ) is { Count: 2 } with && with.Contains( lamp ) && Told(), "the part and what is on it stay in hand" );
		check.True( Take( lamp, guest ) is null && Take( hull, guest ) is null && Take( other, guest ) is null &&
			Take( part, Guid.NewGuid() ) is null, "nothing else does, nor for anyone else" );
		now += SafeguardLoans.Seconds - 1;
		check.True( Take( part, guest ) is not null, "it can be picked up again" );
		now += SafeguardLoans.Seconds - 1;
		check.True( Take( part, guest ) is not null, "a hold keeps it going" );
		now += SafeguardLoans.Seconds + 1;
		check.True( !Told() && Take( part, guest ) is null, "a while after the hold it ends" );
		Give();
		stands = false;
		check.True( Take( part, guest ) is null, "taking the share back ends it" );
		stands = true;
		check.True( Take( part, guest ) is null, "for good" );

		// The owner puts it on another of their builds.
		weld = Weld( part, hull, actor );
		groups.Read( scene );
		Give();
		weld.DestroyImmediate();
		var elsewhere = Weld( part, other, actor );
		groups.Read( scene );
		check.True( !Told() && Take( part, guest ) is null, "it ends when the part is joined to something else" );
		elsewhere.DestroyImmediate();
	}

	// A physgun standing in the world, owned by one player, on a prop of another's.
	static void Mounted( SafeguardCheck check, List<GameObject> made, Connection owner, Connection victim, bool may )
	{
		var scene = Game.ActiveScene;
		var host = SafeguardProtection.State().Host as SafeguardProtectionHost;
		if ( host is null || SafeguardHost.For( scene ) is not { Protection: true } )
		{
			check.True( false, "protection is on for the mounted physgun test" );
			return;
		}
		var who = $"a mounted physgun of {(owner is null ? "nobody" : owner.DisplayName)} on a prop of {victim.DisplayName}";
		var prop = Block( made, victim );
		prop.Tags.Add( SafeguardProtection.Tag );
		var guard = prop.GetOrAddComponent<SafeguardGuard>();
		var stand = Block( made, owner );
		var gun = stand.AddComponent<Physgun>();
		check.True( Asks( guard ), $"{who}: nothing is held yet" );
		var body = prop.GetComponent<Rigidbody>();
		gun._state = new Physgun.GrabState { Active = true, Body = body };
		check.True( Asks( guard ) == may, $"{who}: the grab" );
		gun._state = default;
		gun._stateHovered = new Physgun.GrabState { Pulling = true, Body = body };
		host.StopPulls( scene );
		check.True( gun._stateHovered.Pulling == may, $"{who}: the pull" );
		gun._stateHovered = default;
		check.True( Asks( guard ) == may, $"{who}: the pull right after" );
		stand.DestroyImmediate();
	}

	static bool Asks( SafeguardGuard guard )
	{
		var grab = new IPhysgunEvent.GrabEvent();
		guard.OnPhysgunGrab( grab );
		return !grab.Cancelled;
	}

	static void Tools( SafeguardCheck check, List<GameObject> made )
	{
		var holder = Game.ActiveScene.CreateObject( false );
		made.Add( holder );
		var rope = holder.AddComponent<RopeTool>( false );
		check.True( SafeguardProtectionHost.Creates( rope, ToolInput.Primary, false ) &&
			SafeguardProtectionHost.Creates( holder.AddComponent<BuilderTool>( false ), ToolInput.Primary, false ), "tools that only create are not judged by aim" );
		check.True( !SafeguardProtectionHost.Creates( rope, ToolInput.Reload, false ) &&
			!SafeguardProtectionHost.Creates( holder.AddComponent<ThrusterTool>( false ), ToolInput.Primary, true ), "removing and changing are" );
		check.True( !SafeguardProtectionHost.Creates( holder.AddComponent<WeldTool>( false ), ToolInput.Primary, false ) &&
			!SafeguardProtectionHost.Creates( holder.AddComponent<TrailTool>( false ), ToolInput.Primary, false ) &&
			!SafeguardProtectionHost.Creates( holder.AddComponent<ColourTool>( false ), ToolInput.Primary, false ) &&
			!SafeguardProtectionHost.Creates( holder.AddComponent<RemoverTool>( false ), ToolInput.Primary, false ), "and so are tools that change what is there" );
	}

	static void Pointer( SafeguardCheck check, Connection actor )
	{
		var eyes = new Vector3( 10, 20, 30 );
		SafeguardPointer.Set( actor, eyes + Vector3.Up * 100, Vector3.Left * 3 );
		var aim = SafeguardPointer.Of( actor, eyes );
		check.True( aim is not null && aim.Forward.Distance( Vector3.Left ) < 0.01f, "the open menu's cursor is used" );
		check.True( SafeguardPointer.Of( actor, eyes + Vector3.Up * 5000 ) is null, "not from far away" );
		SafeguardPointer.Set( actor, eyes, new Vector3( float.NaN, 0, 0 ) );
		check.True( SafeguardPointer.Of( actor, eyes ) is null, "not a broken one" );
		SafeguardPointer.Set( actor, eyes, Vector3.Left );
		SafeguardPointer.Set( actor, Vector3.Zero, Vector3.Zero );
		check.True( SafeguardPointer.Of( actor, eyes ) is null, "and not once the menu is closed" );
	}

	static bool May( SafeguardHost ledger, Connection who, GameObject root, SafeguardTouch touch )
	{
		ledger.Physics.Groups.Read( root.Scene );
		return new SafeguardProtectionHost().Allows( who, root, touch );
	}

	static bool Every( SafeguardHost ledger, Connection who, GameObject root ) =>
		May( ledger, who, root, SafeguardTouch.Grab ) && May( ledger, who, root, SafeguardTouch.Tool ) &&
		May( ledger, who, root, SafeguardTouch.Undo ) && May( ledger, who, root, SafeguardTouch.Join );

	static bool None( SafeguardHost ledger, Connection who, GameObject root ) =>
		!May( ledger, who, root, SafeguardTouch.Grab ) && !May( ledger, who, root, SafeguardTouch.Tool ) &&
		!May( ledger, who, root, SafeguardTouch.Undo ) && !May( ledger, who, root, SafeguardTouch.Join );

	// The host stands in for the other player here: these answers come before its exemption.
	static void Players( SafeguardCheck check, List<GameObject> made, Connection actor, Connection guest )
	{
		var ledger = SafeguardHost.For( Game.ActiveScene );
		var craft = Block( made, guest );
		var part = Block( made, actor );
		var more = Block( made, actor );
		ledger.RevokeAll( actor );
		ledger.RevokeAll( guest );
		try
		{
			check.True( Every( ledger, guest, craft ) && None( ledger, actor, craft ) && None( ledger, guest, part ), "apart, each has their own" );

			// The host joins its own parts to the guest's craft, with nothing shared.
			Weld( craft, part, actor );
			Weld( more, part, actor );
			check.True( Every( ledger, guest, craft ), "the owner keeps a build someone else welded to" );
			check.True( May( ledger, guest, part, SafeguardTouch.Grab ) && May( ledger, guest, part, SafeguardTouch.Tool ) &&
				!May( ledger, guest, part, SafeguardTouch.Join ), "they may move and remove the part, not weld to it" );
			check.True( May( ledger, guest, more, SafeguardTouch.Grab ) && !May( ledger, guest, more, SafeguardTouch.Tool ), "and only move what hangs on it" );
			check.True( None( ledger, actor, craft ), "welding to a build gives no right to it" );

			// A buddy builds, and is then taken off again.
			var home = Block( made, actor );
			var bring = Block( made, guest );
			// Unjoin only looks at builds the host has tagged.
			home.Tags.Add( SafeguardProtection.Tag );
			check.True( ledger.SetBuddy( actor, null, guest, true ) && Every( ledger, guest, home ), "a buddy may build" );
			var weld = Weld( home, bring, guest );
			SafeguardProtectionHost.Unjoin( guest, new List<GameObject> { weld } );
			check.True( weld.IsValid() && !weld.IsDestroyed, "a buddy's weld stays" );
			check.True( Every( ledger, guest, home ) && Every( ledger, actor, home ), "and both keep the build" );
			check.True( ledger.SetBuddy( actor, null, guest, false ) && Every( ledger, actor, home ) && None( ledger, guest, home ),
				"taken off, only the owner does" );
			check.True( !May( ledger, guest, bring, SafeguardTouch.Grab ) && May( ledger, guest, bring, SafeguardTouch.Undo ),
				"the former buddy may take their part off, not swing the build by it" );

			// A part of the guest's pushing or catching a prop of the owner's.
			var prop = Block( made, actor );
			prop.Tags.Add( SafeguardProtection.Tag );
			bool Pushes( Connection who ) => SafeguardForce.Allows( who, prop, SafeguardTouch.Grab );
			bool Catches( Connection who ) => SafeguardForce.Allows( who, prop, SafeguardTouch.Join );
			int Changes() => Game.Scripting.Globals.Get<int>( "buildkit.safeguard.v1.sharing", 0 );
			check.True( !Pushes( guest ) && !Catches( guest ) && !Pushes( null ) && !Catches( null ) && Pushes( actor ),
				"a stranger's part, or one whose owner left, leaves a protected prop alone" );
			var at = Changes();
			check.True( ledger.SetBuddy( actor, prop, guest, true ) && Pushes( guest ) && Catches( guest ) && Changes() > at, "shared, it may, and the count moves" );
			at = Changes();
			check.True( ledger.SetBuddy( actor, prop, guest, false ) && !Pushes( guest ) && !Catches( guest ) && Changes() > at, "and no more once taken back" );
			at = Changes();
			ledger.Protection = false;
			check.True( Pushes( guest ) && Catches( null ) && Changes() > at, "with protection off it may" );
			ledger.Protection = true;

			// A keypad nothing told the ledger about, such as one that was there first.
			var pad = Block( made, actor );
			check.True( !ledger.AllowsKeypad( guest, pad ), "a keypad is closed" );
			check.True( ledger.Trust( actor, guest, SafeguardAction.Keypad, true ) && ledger.AllowsKeypad( guest, pad ) &&
				None( ledger, guest, pad ), "shared, it opens and nothing else does" );
			check.True( ledger.Trust( actor, guest, SafeguardAction.Keypad, false ) && !ledger.AllowsKeypad( guest, pad ), "taken back, it is closed" );

			// One build shared: the guest may join things to it, but not the owner's other build.
			var lent = Block( made, actor );
			var kept = Block( made, actor );
			var ofLent = Block( made, actor );
			foreach ( var go in new[] { lent, kept, ofLent } ) go.Tags.Add( SafeguardProtection.Tag );
			Weld( lent, ofLent, actor );
			check.True( ledger.SetBuddy( actor, lent, guest, true ) && Every( ledger, guest, lent ) && Every( ledger, guest, ofLent ) &&
				None( ledger, guest, kept ), "one shared build, with what its owner joined to it" );
			foreach ( var maker in new[] { guest, null } )
			{
				var reach = Weld( lent, kept, maker );
				SafeguardProtectionHost.Unjoin( guest, new List<GameObject> { reach } );
				check.True( !reach.IsValid() || reach.IsDestroyed, "a weld from it to the owner's other build does not vouch for itself" );
				if ( reach.IsValid() ) reach.DestroyImmediate();
				check.True( None( ledger, guest, kept ) && Every( ledger, actor, kept ), "and opens nothing there" );
			}
			foreach ( var drawn in new[] { null, actor } )
			{
				var wire = Wire( lent, kept, drawn );
				ledger.Physics.Groups.Read( lent.Scene );
				check.True( None( ledger, guest, kept ) && Every( ledger, guest, lent ) && Every( ledger, actor, kept ),
					"a wire from the shared build opens nothing and locks nobody out" );
				var left = new List<GameObject>();
				var copied = SafeguardProtectionHost.Copied( ledger, guest, lent, left );
				check.True( copied.Contains( lent ) && copied.Contains( ofLent ) && !copied.Contains( kept ) && left.Contains( kept ),
					"a copy of the shared build leaves the other build out" );
				var spot = new Transform( lent.WorldPosition );
				var without = SafeguardProtectionHost.Made( ledger, guest, lent, spot, false, null, new List<GameObject>() );
				check.True( Has( without, lent ) && Has( without, ofLent ) && !Has( without, kept ), "the guest gets a copy without it" );
				var theirs = Block( made, guest );
				var both = SafeguardProtectionHost.Made( ledger, guest, theirs, spot, true, without, new List<GameObject>() );
				check.True( Has( both, theirs ) && Has( both, lent ) && Has( both, ofLent ) && !Has( both, kept ), "and can add to that" );
				check.True( SafeguardProtectionHost.Made( ledger, guest, theirs, spot, false, without, new List<GameObject>() ) == "", "a plain copy of their own is Sandbox's" );
				var stolen = Json.Serialize( DuplicationData.CreateFromObjects( new[] { kept, lent }, spot ) );
				var dropped = new List<GameObject>();
				var clean = SafeguardProtectionHost.Made( ledger, guest, theirs, spot, true, stolen, dropped );
				check.True( Has( clean, theirs ) && Has( clean, lent ) && !Has( clean, kept ) && dropped.Contains( kept ), "what they hold that is closed is not copied again" );
				ledger.SetBuddy( actor, lent, guest, false );
				var after = SafeguardProtectionHost.Made( ledger, guest, theirs, spot, true, both, new List<GameObject>() );
				check.True( Has( after, theirs ) && !Has( after, lent ) && !Has( after, ofLent ), "nor what was taken back since" );
				ledger.SetBuddy( actor, lent, guest, true );
				wire.DestroyImmediate();
			}
			// Taking hold of a part of it undoes the part's weld, as Circuit's own parts do.
			var held = Block( made, actor );
			held.Tags.Add( SafeguardProtection.Tag );
			var mount = Weld( held, lent, actor );
			check.True( May( ledger, guest, held, SafeguardTouch.Grab ), "a part of the shared build can be taken" );
			mount.DestroyImmediate();
			check.True( May( ledger, guest, held, SafeguardTouch.Grab ) && !May( ledger, guest, held, SafeguardTouch.Tool ) &&
				!May( ledger, guest, held, SafeguardTouch.Undo ) && !May( ledger, guest, held, SafeguardTouch.Join ) &&
				None( ledger, guest, kept ), "and moved to the end, but nothing more" );
			var stretch = Weld( held, kept, guest );
			SafeguardProtectionHost.Unjoin( guest, new List<GameObject> { stretch } );
			check.True( !stretch.IsValid() || stretch.IsDestroyed, "a guest cannot join it to another build" );
			if ( stretch.IsValid() ) stretch.DestroyImmediate();
			mount = Weld( held, lent, actor );
			check.True( Every( ledger, guest, held ), "back on the build it is covered as before" );
			mount.DestroyImmediate();
			check.True( May( ledger, guest, held, SafeguardTouch.Grab ), "taken off again" );
			mount = Weld( held, kept, actor );
			check.True( None( ledger, guest, held ) && None( ledger, guest, kept ), "on the owner's other build it is closed, and so is that build" );
			mount.DestroyImmediate();
			mount = Weld( held, lent, actor );
			check.True( May( ledger, guest, held, SafeguardTouch.Grab ), "taken once more" );
			mount.DestroyImmediate();
			ledger.SetBuddy( actor, lent, guest, false );
			check.True( None( ledger, guest, held ), "revoking ends it at once" );
			ledger.SetBuddy( actor, lent, guest, true );

			var within = Weld( lent, ofLent, guest );
			SafeguardProtectionHost.Unjoin( guest, new List<GameObject> { within } );
			check.True( within.IsValid() && !within.IsDestroyed, "a weld inside the shared build stays" );
			ledger.SetBuddy( actor, lent, guest, false );

			// A stranger's joints are undone, a no-collide too.
			var closed = Block( made, actor );
			closed.Tags.Add( SafeguardProtection.Tag );
			var own = Block( made, guest );
			weld = Weld( own, closed, guest );
			SafeguardProtectionHost.Unjoin( guest, new List<GameObject> { weld } );
			var filter = new GameObject( own, true, "no collide" );
			filter.AddComponent<PhysicsFilter>().Body = closed;
			Ownable.Set( filter, guest );
			SafeguardProtectionHost.Unjoin( guest, new List<GameObject> { filter } );
			check.True( (!weld.IsValid() || weld.IsDestroyed) && (!filter.IsValid() || filter.IsDestroyed), "a stranger joins nothing" );

			// Sharing with someone gives them nothing to fear.
			check.True( ledger.SetBuddy( guest, null, actor, true ) && ledger.SharesAll( guest, actor ) && !ledger.SharesAll( actor, guest ),
				"trust is only ever one's own to give" );
			check.True( ledger.SetBuddy( guest, null, actor, false ) && ledger.SetBuddy( guest, own, actor, true ) &&
				!ledger.SharesAll( guest, actor ), "and one shared build is not all of them" );

			// A physgun mounted in the world counts as its owner.
			Mounted( check, made, guest, actor, false );
			Mounted( check, made, guest, guest, true );

			// A guard under another root, as on a passenger's weapon, answers for nothing.
			var seat = Block( made, guest );
			var weapon = new GameObject( seat, true, "weapon" );
			weapon.Tags.Add( SafeguardProtection.Tag );
			Ownable.Set( weapon, actor );
			var grab = new IPhysgunEvent.GrabEvent { Grabber = guest };
			weapon.AddComponent<SafeguardGuard>().OnPhysgunGrab( grab );
			check.True( !grab.Cancelled, "a passenger's weapon does not refuse the vehicle" );
			closed.GetOrAddComponent<SafeguardGuard>().OnPhysgunGrab( grab );
			check.True( grab.Cancelled, "a stranger's build does refuse" );
		}
		finally
		{
			ledger.RevokeAll( actor );
			ledger.RevokeAll( guest );
		}
	}
}
