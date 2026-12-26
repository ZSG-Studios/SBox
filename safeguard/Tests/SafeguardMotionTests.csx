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
			Launch( thrown, 1000 );
			DamageBlame.Blame( thrown[0].GameObject, player );
			guards = new SafeguardMotionGuards();
			guards.LimitThrow( thrown[0], rules );
			check.True( thrown.All( x => x.GameObject.Components.Get<Rigidbody>().Velocity.Length < 501 ), "a thrown build slows as one" );
			var engine = new GameObject( thrown[2].GameObject, true, "engine" );
			engine.Components.Create<ThrusterEntity>( false );
			Launch( thrown, 1000 );
			new SafeguardMotionGuards().LimitThrow( thrown[0], rules );
			check.True( thrown.All( x => x.GameObject.Components.Get<Rigidbody>().Velocity.Length > 999 ), "a launched build with a thruster is not slowed" );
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
		// held, stood on, with the player inside it, sat in, thrown.
		bool Case( bool owned, float speed, bool held, bool stands, bool inside, bool seated, bool thrown, int count, string what, bool ghost )
		{
			var build = props( count, true, owned );
			var first = build[0].GameObject;
			var centre = player.WorldPosition + Vector3.Up * 36;
			foreach ( var part in build )
				part.GameObject.Components.Get<Rigidbody>().Velocity = (centre - first.WorldPosition).Normal * speed;
			if ( held ) build[0].Holders = 1;
			if ( thrown ) DamageBlame.Blame( first, player );
			if ( seated ) new GameObject( build[count - 1].GameObject, true, "pilot" ).Components.Create<Player>( false );
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( first, player, stands, inside );
			ghosting.Evaluate( build, rules, new SafeguardGroups() );
			var right = build.All( x => x.Ghosted == ghost );
			check.True( right, what );
			foreach ( var part in build ) SafeguardGhosting.SetGhost( part, false, null );
			clear();
			return right;
		}

		// Blocked: killing and pushing, trapping, lifting; a joined build as one, sat in or not.
		Case( false, 400, false, false, false, false, true, 1, "a prop flung at a stranger ghosts", true );
		Case( false, 400, false, false, false, false, true, 2, "and a whole joined build with it", true );
		Case( false, 400, false, false, false, true, false, 2, "a stranger may not ram with a build they sit in", true );
		Case( false, 20, true, false, false, false, false, 1, "a held prop closing on a stranger ghosts", true );
		Case( false, 20, true, false, false, false, false, 2, "so does a held joined build", true );
		Case( false, 0, true, false, true, false, false, 1, "and one held into them", true );
		Case( false, 0, true, true, false, false, false, 1, "and one lifting them", true );
		Case( false, 300, false, true, false, false, true, 1, "and one thrown under them", true );

		// Solid: your own, a nudge, standing, leaning, riding, sitting.
		Case( true, 400, false, false, false, false, true, 2, "your own build stays solid", false );
		Case( true, 20, true, false, false, false, false, 1, "so does what you may hold as its owner", false );
		Case( false, 400, false, false, false, false, false, 1, "a prop nobody holds, threw or drives", false );
		Case( false, -400, false, false, false, false, true, 1, "one moving away stays solid", false );
		Case( false, 0, false, false, false, false, false, 1, "leaning on a still prop", false );
		Case( false, 0, true, false, false, false, false, 1, "a prop held still beside someone", false );
		Case( false, 400, false, true, false, false, false, 2, "the floor under a rider", false );
		Case( false, 0, false, false, false, true, false, 2, "a still build someone sits in", false );

		// A thruster drives a build.
		var rocket = props( 2, true, false );
		new GameObject( rocket[1].GameObject, true, "engine" ).Components.Create<ThrusterEntity>( false );
		check.True( SafeguardUse.Driven( rocket.Select( x => x.GameObject ).ToList() ), "a thruster is known as a drive" );
		clear();

		// The owner rides their flung build at a stranger: riding lets nobody off.
		var bystander = new GameObject( true, "stranger" );
		var victim = bystander.Components.Create<Player>( false );
		var ram = props( 2, true, true );
		var front = ram[1].GameObject;
		bystander.WorldPosition = front.WorldPosition + new Vector3( 100, 0, -36 );
		foreach ( var part in ram ) part.GameObject.Components.Get<Rigidbody>().Velocity = new Vector3( 400, 0, 0 );
		DamageBlame.Blame( ram[0].GameObject, player );
		var riding = new SafeguardGhosting();
		riding.Meet( ram[0].GameObject, player, true, false );
		riding.Evaluate( ram, rules, new SafeguardGroups() );
		check.True( ram.All( x => !x.Ghosted ), "an owner riding their own build leaves it solid" );
		riding.Meet( front, victim, false, false );
		riding.Evaluate( ram, rules, new SafeguardGroups() );
		check.True( ram.All( x => x.Ghosted ), "but it ghosts for a stranger in its way" );
		foreach ( var part in ram ) SafeguardGhosting.SetGhost( part, false, null );
		bystander.DestroyImmediate();
		clear();

		// Coming back: not at once, and not while someone is stuck in it, but with someone standing on it.
		var prop = props( 1, false, false );
		var safety = prop[0];
		SafeguardGhosting.SetGhost( safety, true, "test" );
		var fresh = new SafeguardGhosting();
		fresh.Meet( safety.GameObject, player, false, false );
		fresh.Evaluate( prop, rules, new SafeguardGroups() );
		check.True( safety.Ghosted, "a ghost does not flicker back at once" );
		safety.SinceGhosted = 1;
		var caught = new SafeguardGhosting();
		caught.Meet( safety.GameObject, player, false, true );
		caught.Evaluate( prop, rules, new SafeguardGroups() );
		check.True( safety.Ghosted, "it stays one while someone is stuck in it" );
		var stoodOn = new SafeguardGhosting();
		stoodOn.Meet( safety.GameObject, player, true, false );
		stoodOn.Evaluate( prop, rules, new SafeguardGroups() );
		check.True( !safety.Ghosted, "and turns solid with someone only on it" );
		clear();
	}
}
