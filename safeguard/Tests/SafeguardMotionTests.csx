/// <summary>The motion guards judge a joined build as one thing. Needs a solo host with a player, in Play.</summary>
public static class SafeguardMotionTests
{
	public static string Run()
	{
		var check = new SafeguardCheck();
		var scene = Game.ActiveScene;
		var player = scene.GetAllComponents<Player>().FirstOrDefault( x => x.Network.Owner == Connection.Local );
		if ( !SafeguardHost.For( scene ).IsValid() || !player.IsValid() ) return "Requires solo host with a player";
		var made = new List<GameObject>();
		long order = 0;

		// Loose props high above the map; welded ones are a chain, one build.
		List<SafeguardPropSafety> Props( int count, bool welded, bool owned )
		{
			var list = new List<SafeguardPropSafety>();
			for ( var i = 0; i < count; i++ )
			{
				var go = scene.CreateObject( true );
				go.WorldPosition = new Vector3( made.Count * 100, 0, 20000 );
				made.Add( go );
				go.AddComponent<Rigidbody>();
				go.AddComponent<BoxCollider>();
				if ( welded && i > 0 ) go.AddComponent<FixedJoint>().Body = list[i - 1].GameObject;
				if ( owned ) Ownable.Set( go, Connection.Local );
				var safety = go.AddComponent<SafeguardPropSafety>();
				safety.Order = ++order;
				safety.SpawnCheck = false;
				list.Add( safety );
			}
			return list;
		}

		int Frozen( List<SafeguardPropSafety> list ) => list.Count( x => !x.GameObject.Components.Get<Rigidbody>().MotionEnabled );

		void Launch( List<SafeguardPropSafety> list, float speed )
		{
			foreach ( var safety in list ) safety.GameObject.Components.Get<Rigidbody>().Velocity = new Vector3( speed, 0, 0 );
		}

		void Clear()
		{
			foreach ( var go in made ) go.DestroyImmediate();
			made.Clear();
		}

		try
		{
			var rules = new SafeguardPhysicsRules();

			var build = Props( 60, true, true );
			var guards = new SafeguardMotionGuards();
			guards.Guard( build, rules );
			check.True( Frozen( build ) == 0 && guards.Told == 0, "60 welded parts stay unfrozen" );
			Clear();

			var loose = Props( 60, false, true );
			guards = new SafeguardMotionGuards();
			guards.Guard( loose, rules );
			check.Equal( 20, Frozen( loose ), "60 loose props are still limited" );
			check.Equal( 1, guards.Told, "their owner is told once" );
			check.True( loose[59].GameObject.Components.Get<Rigidbody>().MotionEnabled == false, "the newest freeze" );
			Clear();

			loose = Props( 41, false, true );
			var piloted = Props( 2, true, true );
			var seat = new GameObject( piloted[1].GameObject, true, "pilot" );
			seat.Components.Create<Player>( false );
			guards = new SafeguardMotionGuards();
			guards.Guard( loose.Concat( piloted ).ToList(), rules );
			check.True( Frozen( piloted ) == 0 && Frozen( loose ) == 2, "a build with a pilot is spared, loose props are not" );
			check.Equal( 0, guards.LagSpike( piloted, rules ), "and the lag guard leaves it" );
			Clear();

			loose = Props( 2, false, true );
			var parked = Props( 3, true, true );
			var all = loose.Concat( parked ).ToList();
			guards = new SafeguardMotionGuards();
			check.Equal( 2, guards.LagSpike( all, rules ), "a lag spike takes the loose props first" );
			check.True( Frozen( loose ) == 2 && Frozen( parked ) == 0 && guards.Told == 1, "not the build, and says so" );
			check.Equal( 1, guards.LagSpike( all, rules ), "then the build" );
			check.Equal( 3, Frozen( parked ), "whole" );
			Clear();

			var thrown = Props( 3, true, true );
			var engine = new GameObject( thrown[2].GameObject, true, "engine" );
			engine.Components.Create<ThrusterEntity>( false );
			Launch( thrown, 1000 );
			thrown[0].SinceReleased = 0;
			guards = new SafeguardMotionGuards();
			guards.LimitThrow( thrown[0], rules );
			check.True( thrown.All( x => x.GameObject.Components.Get<Rigidbody>().Velocity.Length < 501 ), "a released build slows as one, thruster or not" );
			Launch( thrown, 1000 );
			thrown[0].SinceReleased = 1;
			guards.LimitThrow( thrown[0], rules );
			check.True( thrown.All( x => x.GameObject.Components.Get<Rigidbody>().Velocity.Length > 999 ), "a moment later its speed is its own" );
			Launch( thrown, 3000 );
			thrown[0].SinceReleased = 0;
			guards.LimitThrow( thrown[0], new SafeguardPhysicsRules { FreezeThrowAbove = 2500 } );
			check.Equal( 3, Frozen( thrown ), "a saved freeze speed takes the whole build" );
			Clear();

			// What a weld holds to something frozen takes no place; a rope or spring joins nothing.
			var wall = Props( 1, false, true );
			wall[0].GameObject.Components.Get<Rigidbody>().MotionEnabled = false;
			var buttons = Props( 3, false, true );
			foreach ( var button in buttons ) button.GameObject.AddComponent<FixedJoint>().Body = wall[0].GameObject;
			var crate = Props( 1, false, true );
			guards = new SafeguardMotionGuards();
			guards.Guard( buttons.Concat( crate ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenPerPlayer = 1 } );
			check.True( crate[0].GameObject.Components.Get<Rigidbody>().MotionEnabled, "buttons on a frozen wall take no slot" );
			var roped = Props( 2, false, true );
			roped[1].GameObject.AddComponent<SpringJoint>().Body = roped[0].GameObject;
			var bodies = new SafeguardBodyGroups();
			bodies.Read( scene );
			check.Equal( 1, bodies.Of( roped[0].GameObject ).Count, "a rope merges nothing" );
			Clear();

			// The part budget catches a welded heap, sparing one build in use.
			var heap = Props( 8, true, true );
			var small = Props( 2, true, true );
			new GameObject( heap[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			new GameObject( small[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			guards = new SafeguardMotionGuards();
			guards.Guard( heap.Concat( small ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 5 } );
			check.True( Frozen( heap ) == 0 && Frozen( small ) == 2, "one build in use is spared, not any number" );
			Clear();

			// The lag guard spares what is in use once.
			var used = Props( 2, true, true );
			new GameObject( used[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			guards = new SafeguardMotionGuards();
			check.Equal( 0, guards.LagSpike( used, rules ), "a first spike leaves a build in use" );
			check.Equal( 1, guards.LagSpike( used, rules ), "lag that goes on does not" );
			Clear();

			Ghosts( check, player, new SafeguardPhysicsRules { GhostHeldRadius = 0 }, Props, Clear );
		}
		finally { Clear(); }
		return check.Result();
	}

	// The local player stands in for whoever is near. What they own is a friend's; what nobody owns is a
	// stranger's, held or thrown by someone else.
	static void Ghosts( SafeguardCheck check, Player player, SafeguardPhysicsRules rules,
		System.Func<int, bool, bool, List<SafeguardPropSafety>> props, System.Action clear )
	{
		// What happens to a build of this many parts: owned or not, moving at this speed towards the player,
		// held, stood on, with the player inside it.
		void Case( bool owned, float speed, bool held, bool stands, bool inside, int count, string what, bool ghost )
		{
			var build = props( count, true, owned );
			var first = build[0].GameObject;
			var centre = player.WorldPosition + Vector3.Up * 36;
			// Beside the player, so the distance is a real one.
			first.WorldPosition = centre + Vector3.Forward * 60;
			foreach ( var part in build )
				part.GameObject.Components.Get<Rigidbody>().Velocity = Vector3.Backward * speed;
			if ( held )
			{
				build[0].Holders = 1;
				DamageBlame.Blame( first, player );
			}
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( first, player, stands, inside );
			ghosting.Evaluate( build, rules, new SafeguardBodyGroups() );
			check.True( build[0].Ghosted == ghost, what );
			// Only the part at the player, never the rest of the build.
			check.True( build.Skip( 1 ).All( x => !x.Ghosted ), what + ": only the part at the player" );
			foreach ( var part in build ) SafeguardGhosting.SetGhost( part, false, null );
			clear();
		}

		// Blocked: killing and pushing, trapping, lifting; the owner of the prop is whoever moves it.
		Case( false, 400, false, false, false, 1, "a prop coming at a stranger ghosts", true );
		Case( false, 400, false, false, false, 3, "so does the front of a build", true );
		Case( false, 20, true, false, false, 1, "a held prop closing slowly ghosts", true );
		Case( false, 0, true, false, true, 1, "and one held into them", true );
		Case( false, 0, true, true, false, 1, "and one lifting them", true );

		// Solid: your own, a nudge, standing, leaning, riding.
		Case( true, 400, false, false, false, 2, "your own build stays solid", false );
		Case( false, 20, false, false, false, 1, "a slow prop nobody handles", false );
		Case( false, -400, false, false, false, 1, "one moving away stays solid", false );
		Case( false, 0, false, false, false, 1, "leaning on a still prop", false );
		Case( false, 400, false, true, false, 2, "the floor under a rider", false );

		// A stranger ram: seated in or not, and past a rider, which is braked instead of dropped.
		var bystander = new GameObject( true, "stranger" );
		var victim = bystander.Components.Create<Player>( false );
		foreach ( var ridden in new[] { false, true } )
		{
			var ram = props( 2, true, true );
			var front = ram[1].GameObject;
			new GameObject( ram[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			bystander.WorldPosition = front.WorldPosition + new Vector3( 60, 0, -36 );
			foreach ( var part in ram ) part.GameObject.Components.Get<Rigidbody>().Velocity = new Vector3( 400, 0, 0 );
			var ghosting = new SafeguardGhosting();
			// The owner rides the back of it.
			if ( ridden ) ghosting.Meet( ram[0].GameObject, player, true, false );
			ghosting.Meet( front, victim, false, false );
			ghosting.Evaluate( ram, rules, new SafeguardBodyGroups() );
			check.True( ram[1].Ghosted && !ram[0].Ghosted, "a ram ghosts where it meets a stranger, sat in or ridden" );
			check.True( !ridden || front.Components.Get<Rigidbody>().Velocity.Length < 100, "a ridden one is braked too" );
			foreach ( var part in ram ) SafeguardGhosting.SetGhost( part, false, null );
			clear();
		}
		bystander.DestroyImmediate();

		// Moved by position, as Drive without physics and Align do; a floor that was always there is not.
		var moved = props( 1, false, false );
		moved[0].GameObject.Components.Get<Rigidbody>().MotionEnabled = false;
		var placing = new SafeguardGhosting();
		placing.Meet( moved[0].GameObject, player, false, true );
		placing.Evaluate( moved, rules, new SafeguardBodyGroups() );
		check.True( !moved[0].Ghosted, "a frozen prop that stays put is solid" );
		moved[0].GameObject.WorldPosition += Vector3.Forward * 20;
		placing.Evaluate( moved, rules, new SafeguardBodyGroups() );
		check.True( moved[0].Ghosted, "moved into a player it is a ghost" );
		SafeguardGhosting.SetGhost( moved[0], false, null );
		clear();

		// Release: not at once; kept by those caught while inside; not by the one only standing on it.
		var prop = props( 1, false, false );
		var safety = prop[0];
		var caught = new SafeguardGhosting();
		caught.Meet( safety.GameObject, player, false, true );
		safety.SpawnCheck = true;
		caught.Evaluate( prop, rules, new SafeguardBodyGroups() );
		check.True( safety.Ghosted, "spawned around a player it is a ghost" );
		safety.SinceGhosted = 10;
		caught.Evaluate( prop, rules, new SafeguardBodyGroups() );
		check.True( safety.Ghosted, "and stays one while they are inside" );
		var stoodOn = new SafeguardGhosting();
		stoodOn.Meet( safety.GameObject, player, true, false );
		safety.SinceGhosted = 0;
		stoodOn.Evaluate( prop, rules, new SafeguardBodyGroups() );
		check.True( safety.Ghosted, "it does not flicker back at once" );
		safety.SinceGhosted = 1;
		stoodOn.Evaluate( prop, rules, new SafeguardBodyGroups() );
		check.True( !safety.Ghosted, "and turns solid once nobody is inside" );
		safety.Ghosted = true;
		safety.SinceGhosted = 10;
		safety.SinceMoving = 10;
		var walkedIn = new SafeguardGhosting();
		walkedIn.Meet( safety.GameObject, player, false, true );
		walkedIn.Evaluate( prop, rules, new SafeguardBodyGroups() );
		check.True( !safety.Ghosted, "someone who walks in later does not keep it a ghost" );
		clear();
	}
}
