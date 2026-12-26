/// <summary>The motion guards judge a joined build as one thing. Needs a solo host with a player, in Play.</summary>
public static class SafeguardMotionTests
{
	public static string Run()
	{
		var check = new SafeguardCheck();
		var scene = Game.ActiveScene;
		var player = scene.GetAllComponents<Player>().FirstOrDefault( x => x.Network.Owner == Connection.Local );
		if ( !SafeguardHost.For( scene ).IsValid() || !player.IsValid() ) return "Requires solo host with a player";
		// What the scene holds now, it holds again at the end, and the camera is where it was.
		int Objects() => scene.GetAllObjects( false ).Count();
		int Players() => scene.GetAllObjects( false ).Count( x => x.Components.Get<Player>( FindMode.EverythingInSelf ).IsValid() );
		var objects = Objects();
		var players = Players();
		var camera = scene.Camera;
		var view = camera.WorldTransform;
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

		// By name as well: a seated player can outlive what they sat in, as a root the camera then finds.
		void Remove( string name )
		{
			foreach ( var go in scene.GetAllObjects( false ).Where( x => x.Name == name ).ToList() )
				if ( go.IsValid() ) go.DestroyImmediate();
		}

		void Clear()
		{
			Remove( "pilot" );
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

			// No part is over the limit yet, but the swing will line up with the flight.
			var spun = Props( 2, true, true );
			spun[0].GameObject.Components.Get<Rigidbody>().Velocity = new Vector3( 450, 200, 0 );
			spun[1].GameObject.Components.Get<Rigidbody>().Velocity = new Vector3( 450, -200, 0 );
			spun[0].SinceReleased = 0;
			guards = new SafeguardMotionGuards();
			guards.LimitThrow( spun[0], rules );
			var along = (spun[0].GameObject.Components.Get<Rigidbody>().Velocity + spun[1].GameObject.Components.Get<Rigidbody>().Velocity) * 0.5f;
			check.True( along.Length + (spun[0].GameObject.Components.Get<Rigidbody>().Velocity - along).Length < 501, "a thrown build's flight and swing together stay within the limit" );
			Clear();

			// What any weld holds to something frozen takes no place; a rope or spring joins nothing.
			foreach ( var rigid in new[] { false, true } )
			{
				var wall = Props( 1, false, true );
				wall[0].GameObject.Components.Get<Rigidbody>().MotionEnabled = false;
				var buttons = Props( 3, false, true );
				foreach ( var button in buttons )
				{
					// A new joint is springy, as the Weld tool's is by default.
					var weld = button.GameObject.AddComponent<FixedJoint>();
					if ( rigid )
					{
						weld.LinearFrequency = 0;
						weld.AngularFrequency = 0;
					}
					weld.Body = wall[0].GameObject;
				}
				var crate = Props( 1, false, true );
				guards = new SafeguardMotionGuards();
				guards.Guard( buttons.Concat( crate ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenPerPlayer = 1 } );
				check.True( crate[0].GameObject.Components.Get<Rigidbody>().MotionEnabled,
					rigid ? "rigid welds to a frozen wall take no slot" : "nor do springy ones" );
				Clear();
			}

			// A build leaving its frozen base counts again at once, with nobody aboard yet. It flies, whatever its size.
			foreach ( var size in new[] { 60, 200 } )
			{
				var craft = Props( size, true, true );
				var deck = craft[0].GameObject.Components.Get<Rigidbody>();
				deck.MotionEnabled = false;
				guards = new SafeguardMotionGuards();
				guards.Guard( craft, rules );
				check.Equal( 1, Frozen( craft ), $"{size} parts on a frozen base are left alone" );
				deck.MotionEnabled = true;
				guards = new SafeguardMotionGuards();
				guards.Guard( craft, rules );
				check.Equal( 0, Frozen( craft ), $"{size} parts fly as the base is let go" );
				Clear();
			}
			// On springs it counts again while it swings, with slack between starting and stopping.
			{
				var post = Props( 1, false, true );
				post[0].GameObject.Components.Get<Rigidbody>().MotionEnabled = false;
				var hung = Props( 3, false, true );
				foreach ( var piece in hung ) piece.GameObject.AddComponent<FixedJoint>().Body = post[0].GameObject;
				var one = new SafeguardPhysicsRules { MaxUnfrozenPerPlayer = 0, MaxUnfrozenBodiesPerPlayer = 0, MaxUnfrozenTotal = 1 };
				var every = hung.ToList();
				new SafeguardMotionGuards().Guard( every, one );
				check.Equal( 0, Frozen( hung ), "springy welds at rest take no slot" );
				Launch( hung, 12 );
				new SafeguardMotionGuards().Guard( every, one );
				check.Equal( 0, Frozen( hung ), "nor with a little sway once at rest" );
				Launch( hung, 100 );
				new SafeguardMotionGuards().Guard( every, one );
				check.True( Frozen( hung ) > 0, "swinging, they count" );
				Clear();
			}

			// One prop in the hand or in use does not take the kept place from a joined build.
			{
				var big = Props( 8, true, true );
				var single = Props( 1, false, true );
				new GameObject( single[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
				new SafeguardMotionGuards().Guard( big.Concat( single ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 5 } );
				check.True( Frozen( big ) == 0 && Frozen( single ) == 0, "a single prop in use neither takes the big build's place nor freezes" );
				Clear();
				var few = Props( 3, false, true );
				new GameObject( few[1].GameObject, true, "pilot" ).Components.Create<Player>( false );
				new SafeguardMotionGuards().Guard( few, new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 1 } );
				check.True( Frozen( few ) == 2 && few[1].GameObject.Components.Get<Rigidbody>().MotionEnabled,
					"among single props the one in use is kept" );
				Clear();
			}

			var roped = Props( 2, false, true );
			roped[1].GameObject.AddComponent<SpringJoint>().Body = roped[0].GameObject;
			var bodies = new SafeguardBodyGroups();
			bodies.Read( scene );
			check.Equal( 1, bodies.Of( roped[0].GameObject ).Count, "a rope merges nothing" );
			Clear();

			// A physgun with nobody behind it holds for no player: the limit takes what it holds.
			foreach ( var hand in new[] { false, true } )
			{
				var big = Props( 8, true, true );
				var single = Props( 1, false, true );
				single[0].Holders = 1;
				single[0].ByHand = hand;
				new SafeguardMotionGuards().Guard( big.Concat( single ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 5 } );
				check.True( Frozen( big ) == 0 && Frozen( single ) == (hand ? 0 : 1), hand ? "a prop in a player's hand stays loose" : "one nobody holds does not" );
				Clear();
			}

			// Whoever sits there who is no player, as Sandbox's driver NPC does, protects nothing from the limit.
			{
				var big = Props( 8, true, true );
				var single = Props( 1, false, true );
				single[0].GameObject.AddComponent<BaseChair>();
				var rider = new GameObject( single[0].GameObject, true, "npc" );
				rider.Components.Create<PlayerController>( false );
				check.True( !SafeguardUse.ByPlayer( new List<GameObject> { single[0].GameObject } ), "a seat with no player in it is not a player's" );
				new SafeguardMotionGuards().Guard( big.Concat( single ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 5 } );
				check.True( Frozen( big ) == 0 && Frozen( single ) == 1, "so the limit takes it" );
				Clear();
			}

			// A resting house with one swinging part never beats a flying craft, whatever its own size.
			{
				var post = Props( 1, false, true );
				post[0].GameObject.Components.Get<Rigidbody>().MotionEnabled = false;
				var house = Props( 8, true, true );
				foreach ( var piece in house ) piece.GameObject.AddComponent<FixedJoint>().Body = post[0].GameObject;
				Launch( house.Take( 1 ).ToList(), 100 );
				var craft = Props( 6, true, true );
				Launch( craft, 500 );
				new SafeguardMotionGuards().Guard( house.Concat( craft ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 6 } );
				check.True( Frozen( craft ) == 0 && Frozen( house ) > 0, "the craft keeps the place" );
				Clear();
			}

			// The part budget catches a welded heap. What a player sits in is never frozen by their own limit.
			var heap = Props( 8, true, true );
			var small = Props( 2, true, true );
			new GameObject( heap[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			new GameObject( small[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			guards = new SafeguardMotionGuards();
			guards.Guard( heap.Concat( small ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 9 } );
			check.True( Frozen( heap ) == 0 && Frozen( small ) == 0, "both builds sat in stay loose" );
			Clear();
			heap = Props( 8, true, true );
			small = Props( 2, true, true );
			new GameObject( heap[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			new SafeguardMotionGuards().Guard( heap.Concat( small ).ToList(), new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 9 } );
			check.True( Frozen( heap ) == 0 && Frozen( small ) == 2, "the empty one still counts and freezes" );
			Clear();
			heap = Props( 8, true, true );
			new GameObject( heap[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			guards = new SafeguardMotionGuards();
			guards.Guard( heap, new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 5 } );
			check.Equal( 0, Frozen( heap ), "the one build in use is kept whatever its size" );
			guards = new SafeguardMotionGuards();
			guards.Guard( heap, new SafeguardPhysicsRules { MaxUnfrozenBodiesPerPlayer = 5, MaxUnfrozenTotal = 5 } );
			check.Equal( 8, Frozen( heap ), "but not past the server's total" );
			Clear();

			var scattered = Props( 200, false, true );
			guards = new SafeguardMotionGuards();
			guards.Guard( scattered, rules );
			check.Equal( 160, Frozen( scattered ), "200 loose props are still frozen down to the limit" );
			Clear();

			var first = Props( 160, true, true );
			var second = Props( 160, true, true );
			guards = new SafeguardMotionGuards();
			guards.Guard( first.Concat( second ).ToList(), rules );
			check.True( Frozen( first ) + Frozen( second ) == 160 && (Frozen( first ) == 0 || Frozen( second ) == 0),
				"of two big builds one player keeps one" );
			Clear();

			// Letting go of something aboard a craft is no throw.
			var cargo = Props( 1, false, true );
			Launch( cargo, 1000 );
			cargo[0].Carrier = new Vector3( 1000, 0, 0 );
			cargo[0].SinceReleased = 0;
			guards = new SafeguardMotionGuards();
			guards.LimitThrow( cargo[0], rules );
			check.True( cargo[0].GameObject.Components.Get<Rigidbody>().Velocity.Length > 999, "cargo keeps the speed of the floor it was let go on" );
			Clear();

			// The lag guard spares what is in use once.
			var used = Props( 2, true, true );
			new GameObject( used[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			guards = new SafeguardMotionGuards();
			check.Equal( 0, guards.LagSpike( used, rules ), "a first spike leaves a build in use" );
			check.Equal( 1, guards.LagSpike( used, rules ), "lag that goes on does not" );
			Clear();

			Ghosts( check, player, new SafeguardPhysicsRules { GhostHeldRadius = 0 }, ( count, welded, owned ) => Props( count, welded, owned ), () => Clear() );
			Riders( check, player, ( count, welded, owned ) => Props( count, welded, owned ), () => Clear() );
		}
		finally
		{
			// Also after a check that threw half way, with a stranger still standing.
			Clear();
			Remove( "stranger" );
			camera.WorldTransform = view;
		}
		check.Equal( players, Players(), "no player is left behind" );
		check.Equal( objects, Objects(), "nothing else is" );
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
		// 0: nobody rides; 1: the owner rides the back; 2: the front; 3: and has just hopped above it.
		for ( var ride = 0; ride < 4; ride++ )
		{
			var ram = props( 2, true, true );
			var front = ram[1].GameObject;
			new GameObject( ram[0].GameObject, true, "pilot" ).Components.Create<Player>( false );
			if ( ride > 1 ) front.WorldPosition = player.WorldPosition + Vector3.Down * 30;
			bystander.WorldPosition = front.WorldPosition + new Vector3( 60, 0, -36 );
			foreach ( var part in ram ) part.GameObject.Components.Get<Rigidbody>().Velocity = new Vector3( 400, 0, 0 );
			var ghosting = new SafeguardGhosting();
			if ( ride > 0 ) ghosting.Meet( ride == 1 ? ram[0].GameObject : front, player, true, false );
			if ( ride == 3 )
			{
				// Each tick lists every player, the one in the air too.
				ghosting.NewTick();
				ghosting.Meet( front, player, false, false );
			}
			ghosting.Meet( front, victim, false, false );
			ghosting.Evaluate( ram, rules, new SafeguardBodyGroups() );
			var speed = front.Components.Get<Rigidbody>().Velocity.Length;
			if ( ride < 2 ) check.True( ram[1].Ghosted && !ram[0].Ghosted && speed > 399, $"ram {ride}: the part that hits ghosts and nothing is slowed" );
			else check.True( !ram[1].Ghosted && speed < 100, $"ram {ride}: a ridden part that would hit stays solid and is slowed" );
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

	// Floors, hands and fast props. The local player owns what is "owned"; the bystander is nobody's friend.
	static void Riders( SafeguardCheck check, Player player,
		System.Func<int, bool, bool, List<SafeguardPropSafety>> props, System.Action clear )
	{
		var rules = new SafeguardPhysicsRules();
		var bystander = new GameObject( true, "stranger" );
		var victim = bystander.Components.Create<Player>( false );
		var beside = player.WorldPosition + Vector3.Up * 36 + Vector3.Forward * 60;

		Rigidbody Body( SafeguardPropSafety safety ) => safety.GameObject.Components.Get<Rigidbody>();
		void Hold( SafeguardPropSafety safety )
		{
			safety.Holders = 1;
			DamageBlame.Blame( safety.GameObject, player );
		}
		void Judge( SafeguardGhosting ghosting, List<SafeguardPropSafety> build ) =>
			ghosting.Evaluate( build, rules, new SafeguardBodyGroups() );
		void Done( List<SafeguardPropSafety> build )
		{
			foreach ( var part in build ) SafeguardGhosting.SetGhost( part, false, null );
			clear();
		}

		// Landing on a platform that rises by itself is not being hit; one someone lifts is.
		foreach ( var held in new[] { false, true } )
		{
			var plate = props( 1, false, false );
			bystander.WorldPosition = plate[0].GameObject.WorldPosition + Vector3.Up * 30;
			Body( plate[0] ).Velocity = Vector3.Up * 100;
			if ( held ) Hold( plate[0] );
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( plate[0].GameObject, victim, false, false );
			Judge( ghosting, plate );
			check.True( plate[0].Ghosted == held, held ? "a plate lifted into someone ghosts" : "landing on a rising platform is safe" );
			Done( plate );
		}

		// Standing on one part gives up nothing against the others; what moves with the floor is at rest.
		foreach ( var together in new[] { false, true } )
		{
			var ship = props( 2, true, false );
			ship[1].GameObject.WorldPosition = beside;
			Body( ship[1] ).Velocity = Vector3.Backward * 400;
			if ( together ) Body( ship[0] ).Velocity = Vector3.Backward * 400;
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( ship[0].GameObject, player, true, false );
			ghosting.Meet( ship[1].GameObject, player, false, false );
			Judge( ghosting, ship );
			check.True( ship[1].Ghosted != together && !ship[0].Ghosted,
				together ? "a wall moving with the floor stays solid" : "a wall rushing someone on the floor ghosts" );
			Done( ship );
		}

		// Jumping in a moving cabin: the walls still move with the rider, and nothing is slowed.
		foreach ( var aboard in new[] { true, false } )
		{
			var cabin = props( 2, true, false );
			cabin[0].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30;
			cabin[1].GameObject.WorldPosition = beside;
			foreach ( var part in cabin ) Body( part ).Velocity = Vector3.Backward * 400;
			var ghosting = new SafeguardGhosting();
			// The other one never stood on it.
			if ( aboard ) ghosting.Meet( cabin[0].GameObject, player, true, false );
			ghosting.NewTick();
			ghosting.Meet( cabin[0].GameObject, victim, true, false );
			ghosting.Meet( cabin[1].GameObject, player, false, false );
			Judge( ghosting, cabin );
			if ( aboard ) check.True( !cabin[0].Ghosted && !cabin[1].Ghosted && Body( cabin[1] ).Velocity.Length > 399, "a jumper aboard keeps the wall solid and the craft fast" );
			else check.True( cabin[1].Ghosted, "someone who never stood on it is measured against the world" );
			Done( cabin );
		}

		// Hopping does not turn a held or driven build into one at rest, not even just after the release.
		var mast = props( 2, true, false );
		mast[0].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30;
		mast[1].GameObject.WorldPosition = beside;
		// Fast enough to reach them within the moment a prop nobody holds is looked ahead by.
		foreach ( var part in mast ) Body( part ).Velocity = Vector3.Backward * 400;
		var hop = new SafeguardGhosting();
		hop.Meet( mast[0].GameObject, player, true, false );
		hop.NewTick();
		hop.Meet( mast[1].GameObject, player, false, false );
		Hold( mast[1] );
		Judge( hop, mast );
		check.True( mast[1].Ghosted, "a held mast ghosts for someone who hopped off its floor" );
		mast[1].Holders = 0;
		SafeguardGhosting.SetGhost( mast[1], false, null );
		Judge( hop, mast );
		check.True( mast[1].Ghosted, "and still does just after the release" );
		Done( mast );

		// A friend on a held plate, or two hoppers over one, do not keep it solid: a held prop can't be braked.
		foreach ( var near in new[] { true, false } )
		{
			var plate = props( 1, false, true );
			plate[0].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30;
			bystander.WorldPosition = plate[0].GameObject.WorldPosition + new Vector3( near ? 60 : 200, 0, -36 );
			Body( plate[0] ).Velocity = new Vector3( near ? 400 : 20, 0, 0 );
			Hold( plate[0] );
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( plate[0].GameObject, player, true, false );
			ghosting.Meet( plate[0].GameObject, victim, false, false );
			Judge( ghosting, plate );
			check.True( plate[0].Ghosted == near, near ? "a held plate a friend rides ghosts for a stranger it reaches" : "but not for one far off" );
			Done( plate );
		}

		var shared = props( 1, false, false );
		shared[0].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30;
		bystander.WorldPosition = shared[0].GameObject.WorldPosition + new Vector3( 60, 0, -36 );
		Body( shared[0] ).Velocity = new Vector3( 400, 0, 0 );
		Hold( shared[0] );
		var hoppers = new SafeguardGhosting();
		hoppers.Meet( shared[0].GameObject, player, true, false );
		hoppers.Meet( shared[0].GameObject, victim, true, false );
		hoppers.NewTick();
		hoppers.Meet( shared[0].GameObject, player, false, false );
		hoppers.Meet( shared[0].GameObject, victim, false, false );
		Judge( hoppers, shared );
		check.True( shared[0].Ghosted, "two hoppers over a held plate do not cover for each other" );
		Done( shared );

		// Someone on loose cargo aboard a craft rides the craft; a wall rushing at them on resting cargo does not.
		foreach ( var flying in new[] { true, false } )
		{
			var crate = props( 1, false, false );
			var wall = props( 1, false, false );
			crate[0].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30;
			wall[0].GameObject.WorldPosition = beside;
			if ( flying ) Body( crate[0] ).Velocity = Vector3.Backward * 400;
			Body( wall[0] ).Velocity = Vector3.Backward * 400;
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( crate[0].GameObject, player, true, false );
			ghosting.Meet( wall[0].GameObject, player, false, false );
			var both = crate.Concat( wall ).ToList();
			Judge( ghosting, both );
			check.True( wall[0].Ghosted != flying, flying ? "a wall keeping pace with cargo stays solid" : "a wall rushing at someone on resting cargo ghosts" );
			Done( both );
		}

		// Just out of a seat the craft stays solid and is not slowed, the seat and every other part, also while it
		// is driven. After the moment it is like any other; another build coming at them gives way from the start.
		foreach ( var kind in new[] { 0, 1, 2, 3, 4 } )
		{
			var part = kind == 1 ? 1 : 0;
			var ago = kind == 2 ? 1f : 0f;
			var gives = kind == 2 || kind == 3;
			var bus = props( 2, true, false );
			bus[part].GameObject.WorldPosition = beside;
			bus[1 - part].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 300;
			// Fast enough to reach them within the moment a prop is looked ahead by, so that staying solid says something.
			foreach ( var piece in bus ) Body( piece ).Velocity = Vector3.Backward * 400;
			if ( kind == 4 ) new GameObject( bus[1].GameObject, true, "pilot" ).Components.Create<Player>( false );
			if ( kind == 3 )
			{
				var other = props( 1, false, false );
				bus[0].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30;
				other[0].GameObject.WorldPosition = beside;
				// Faster than the craft: at its speed it would be at rest for them.
				Body( other[0] ).Velocity = Vector3.Backward * 800;
				bus.AddRange( other );
				part = 2;
			}
			var rising = new SafeguardGhosting();
			rising.Seated( player, bus[0].GameObject, ago );
			rising.NewTick();
			rising.Meet( bus[part].GameObject, player, false, false );
			Judge( rising, bus );
			check.True( bus[part].Ghosted == gives && (gives || Body( bus[part] ).Velocity.Length > 99),
				$"out of a seat on a moving build, case {kind}" );
			Done( bus );
		}

		// The door of a house is held. Its floor stays through a quiver and gives way once it carries them, also by
		// turning. A held plank gives way at rest.
		foreach ( var kind in new[] { 0, 1, 2, 3, 4 } )
		{
			var plank = props( 2, true, false );
			plank[1].GameObject.WorldPosition = player.WorldPosition + Vector3.Down * 30 + Vector3.Forward * (kind == 3 ? 100 : 0);
			if ( kind == 1 ) Body( plank[1] ).Velocity = Vector3.Up * 10;
			if ( kind == 2 ) Body( plank[1] ).Velocity = Vector3.Up * 50;
			if ( kind == 3 ) Body( plank[1] ).AngularVelocity = new Vector3( 0, 0, 0.5f );
			Hold( plank[kind == 4 ? 1 : 0] );
			var bent = new SafeguardGhosting();
			bent.Meet( plank[1].GameObject, player, true, false );
			Judge( bent, plank );
			check.True( plank[1].Ghosted == (kind == 4), $"a floor of a held build in its first step, case {kind}" );
			if ( kind == 2 )
			{
				// One quiet step between: it starts counting again.
				Body( plank[1] ).Velocity = Vector3.Zero;
				Judge( bent, plank );
				Body( plank[1] ).Velocity = Vector3.Up * 50;
				Judge( bent, plank );
				check.True( !plank[1].Ghosted, "two quivers apart carry nobody" );
			}
			Judge( bent, plank );
			check.True( plank[1].Ghosted == (kind >= 2), $"and in its second, case {kind}" );
			Done( plank );
		}

		// Standing up takes the seat's velocity, turning included; a parked or frozen one gives none.
		{
			var seat = props( 1, false, false );
			var at = seat[0].GameObject.WorldPosition + Vector3.Forward * 100;
			Body( seat[0] ).Velocity = Vector3.Forward * 300;
			Body( seat[0] ).AngularVelocity = new Vector3( 0, 0, 1 );
			check.True( SafeguardGhostView.SeatVelocity( Body( seat[0] ), at ).Distance( Vector3.Forward * 300 + Vector3.Left * 100 ) < 2,
				"a turning craft's tail has its own speed" );
			Body( seat[0] ).Velocity = Vector3.Zero;
			Body( seat[0] ).AngularVelocity = Vector3.Zero;
			check.True( SafeguardGhostView.SeatVelocity( Body( seat[0] ), at ) == Vector3.Zero, "a parked seat gives nothing" );
			Body( seat[0] ).Velocity = new Vector3( 800, 0, -800 );
			check.True( SafeguardGhostView.SeatVelocity( Body( seat[0] ), at ).Distance( new Vector3( 800, 0, -500 ) ) < 2,
				"out of a dive only the fall is capped" );
			Done( seat );
		}

		// A long prop that only spins still hits with its end, also with its weight far from its origin.
		// The third is drawn small and turns slowly: only its collider's size says that its end is fast. Each is new,
		// as a paste is, so its bodies are looked up again while its size is asked.
		foreach ( var kind in new[] { 0, 1, 2 } )
		{
			var off = kind == 1 ? 100f : 0f;
			var length = kind == 2 ? 400f : 200f;
			var beam = props( 1, false, false );
			beam[0].SinceAdopted = 0;
			if ( kind == 2 ) beam[0].GameObject.Components.Create<ModelRenderer>().Model = Model.Load( "models/dev/box.vmdl" );
			var at = player.WorldPosition + Vector3.Up * 40 + new Vector3( -(off + length / 2 - 10), -18, 0 );
			beam[0].GameObject.WorldPosition = at;
			var box = beam[0].GameObject.Components.Get<BoxCollider>();
			box.Scale = new Vector3( length, 10, 10 );
			box.Center = new Vector3( off, 0, 0 );
			Body( beam[0] ).Velocity = Vector3.Zero;
			Body( beam[0] ).AngularVelocity = new Vector3( 0, 0, kind == 2 ? 0.35f : 5 );
			var spun = new SafeguardGhosting();
			spun.NewTick();
			spun.Meet( beam[0].GameObject, player, false, false );
			Judge( spun, beam );
			check.True( beam[0].Ghosted, $"a spinning beam's end gives way, case {kind}" );
			Done( beam );
		}

		// A settled prop nobody is near is passed over. Whatever could make it matter ends that in the same step.
		{
			var sleeper = props( 1, false, false );
			var one = sleeper[0];
			one.SinceAdopted = 10;
			one.GameObject.WorldPosition = player.WorldPosition + Vector3.Forward * 2000;
			var dozing = new SafeguardGhosting();
			void Step()
			{
				dozing.NewTick();
				dozing.Reach( sleeper );
				Judge( dozing, sleeper );
			}
			void Settle()
			{
				Body( one ).Velocity = Vector3.Zero;
				Body( one ).AngularVelocity = Vector3.Zero;
				Step();
				Step();
			}
			Settle();
			check.True( one.Quiet, "a settled prop far from everyone is passed over" );
			one.SinceMoving = 100;
			Body( one ).Velocity = Vector3.Backward * 100;
			Step();
			check.True( one.Quiet && one.SinceMoving < 1, "a slow one far off is only noted as moving" );
			Body( one ).Velocity = Vector3.Backward * 4000;
			Step();
			check.True( one.Quiet && !dozing.Busy.Contains( one ), "so is a fast one with nobody to reach" );
			Settle();
			one.Holders = 1;
			Step();
			check.True( !one.Quiet, "one taken in the hand is looked at" );
			one.Holders = 0;
			one.SinceReleased = 1000;
			one.WasHeld = false;
			// Moved and frozen in one go, as Align does.
			Settle();
			one.GameObject.WorldPosition += Vector3.Up * 50;
			Body( one ).MotionEnabled = false;
			Step();
			check.True( !one.Quiet, "so is one moved by position and frozen in the same step" );
			Body( one ).MotionEnabled = true;
			one.GameObject.WorldPosition = beside;
			Settle();
			Body( one ).Velocity = Vector3.Backward * 400;
			dozing.NewTick();
			dozing.Meet( one.GameObject, player, false, false );
			dozing.Reach( sleeper );
			Judge( dozing, sleeper );
			check.True( one.Ghosted, "one that comes at a player gives way in that step" );
			Done( sleeper );
		}

		// Two on a held plate do not cover for each other.
		var lifted = props( 1, false, false );
		Body( lifted[0] ).Velocity = Vector3.Up * 50;
		Hold( lifted[0] );
		var two = new SafeguardGhosting();
		two.Meet( lifted[0].GameObject, player, true, false );
		two.Meet( lifted[0].GameObject, victim, true, false );
		Judge( two, lifted );
		check.True( lifted[0].Ghosted, "a held plate drops both who stand on it" );
		Done( lifted );

		// A floor that can't move lifts nobody, whatever else of the build is held.
		var house = props( 2, true, false );
		Body( house[0] ).MotionEnabled = false;
		Hold( house[1] );
		var door = new SafeguardGhosting();
		door.Meet( house[0].GameObject, player, true, false );
		Judge( door, house );
		check.True( !house[0].Ghosted, "a frozen floor stays while the door is held" );
		Done( house );

		// Thrown under a rider counts only while nobody sits in it.
		foreach ( var seated in new[] { false, true } )
		{
			var sled = props( 2, true, false );
			if ( seated ) new GameObject( sled[1].GameObject, true, "pilot" ).Components.Create<Player>( false );
			Body( sled[0] ).Velocity = Vector3.Forward * 200;
			sled[0].SinceReleased = 0;
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( sled[0].GameObject, player, true, false );
			Judge( ghosting, sled );
			check.True( sled[0].Ghosted != seated, seated ? "a touched craft keeps its passenger at take-off" : "a platform thrown under someone ghosts" );
			Done( sled );
		}

		// A lift or crate set down and moving later, or with the deck it was set down on, was not thrown.
		foreach ( var deck in new[] { 0f, 300f } )
		{
			var lift = props( 1, false, false );
			Body( lift[0] ).Velocity = Vector3.Forward * deck;
			lift[0].LetGo = Vector3.Forward * deck;
			lift[0].SinceReleased = 0;
			var ghosting = new SafeguardGhosting();
			ghosting.Meet( lift[0].GameObject, player, true, false );
			Judge( ghosting, lift );
			lift[0].SinceReleased = 1;
			Body( lift[0] ).Velocity = Vector3.Forward * (deck + (deck > 0 ? 0 : 200));
			Judge( ghosting, lift );
			check.True( !lift[0].Ghosted, deck > 0 ? "a crate set down on a moving deck stays under its rider" : "a lift touched gently keeps its rider when it starts" );
			Done( lift );
		}

		// A throw is over once it has come to rest, and not while it still flies.
		foreach ( var flying in new[] { false, true } )
		{
			var nudged = props( 1, false, false );
			Body( nudged[0] ).Velocity = Vector3.Forward * 80;
			nudged[0].SinceReleased = 0;
			var ghosting = new SafeguardGhosting();
			Judge( ghosting, nudged );
			Body( nudged[0] ).Velocity = flying ? Vector3.Forward * 200 : Vector3.Zero;
			nudged[0].SinceReleased = 1;
			nudged[0].SinceFast = 1;
			Judge( ghosting, nudged );
			Body( nudged[0] ).Velocity = Vector3.Forward * 200;
			ghosting.Meet( nudged[0].GameObject, player, true, false );
			Judge( ghosting, nudged );
			check.True( nudged[0].Ghosted == flying, flying ? "what still flies is still thrown" : "a nudged lift that came to rest keeps its rider" );
			Done( nudged );
		}

		// A grab the host never accepted holds nothing; a pull has no pickup to wait for.
		var claimed = props( 1, false, false );
		var claims = new SafeguardGhosting();
		check.True( !claims.Counts( claimed[0], Connection.Local, false ), "a grab with no pickup is not believed" );
		check.True( claims.Counts( claimed[0], Connection.Local, true ), "a pull is" );
		claimed[0].Holders = 1;
		check.True( claims.Counts( claimed[0], Connection.Local, false ), "an accepted grab is" );
		claimed[0].Holders = 0;
		Done( claimed );

		// Held by their own hand a prop is safe for them; by a physgun with nobody behind it, it is not.
		foreach ( var mounted in new[] { false, true } )
		{
			var own = props( 1, false, true );
			own[0].GameObject.WorldPosition = beside;
			Body( own[0] ).Velocity = Vector3.Backward * 100;
			var ghosting = new SafeguardGhosting();
			ghosting.Grip( own[0].GameObject, mounted ? null : player );
			ghosting.Meet( own[0].GameObject, player, false, false );
			Judge( ghosting, own );
			check.True( own[0].Ghosted == mounted, mounted ? "an unmanned physgun makes nobody safe" : "your own held prop is solid to you" );
			Done( own );
		}

		// Beyond the held radius a held prop is left alone.
		var far = props( 1, false, false );
		far[0].GameObject.WorldPosition = bystander.WorldPosition + new Vector3( 1000, 0, 36 );
		Body( far[0] ).Velocity = new Vector3( -100, 0, 0 );
		Hold( far[0] );
		var distant = new SafeguardGhosting();
		distant.Meet( new GameObject( bystander, true, "elsewhere" ), victim, false, false );
		Judge( distant, far );
		check.True( !far[0].Ghosted, "a prop held far from everyone stays solid" );
		Done( far );

		// A fast prop finds the player ahead of it without anyone's query growing.
		var shot = props( 1, false, false );
		shot[0].GameObject.WorldPosition = bystander.WorldPosition + new Vector3( 200, 0, 36 );
		Body( shot[0] ).Velocity = new Vector3( -4000, 0, 0 );
		var ahead = new SafeguardGhosting();
		ahead.Meet( new GameObject( bystander, true, "elsewhere" ), victim, false, false );
		ahead.Reach( shot );
		Judge( ahead, shot );
		check.True( shot[0].Ghosted, "a fast prop is seen from far enough" );
		Done( shot );

		// Turning on the spot is moving.
		var blade = props( 1, false, false );
		Body( blade[0] ).AngularVelocity = new Vector3( 0, 0, 6 );
		Judge( new SafeguardGhosting(), blade );
		check.True( blade[0].SinceMoving < 0.5f, "a spinning prop is judged" );
		Done( blade );

		// Driven out of noclip inside someone, with physics on again in the same moment.
		var driven = props( 1, false, false );
		driven[0].WasNoclip = true;
		var landing = new SafeguardGhosting();
		landing.Meet( driven[0].GameObject, player, false, true );
		Judge( landing, driven );
		check.True( driven[0].Ghosted, "switching noclip off inside someone ghosts it" );
		Done( driven );

		// Having held something once is forgotten, and never stands in for the owner.
		var once = props( 1, false, false );
		var roots = once.Select( x => x.GameObject ).ToList();
		once[0].LastHolder = Connection.Local;
		once[0].SinceReleased = 0;
		check.Equal( 1, SafeguardUse.Movers( roots, new List<Connection>() ).Count, "who just let go is a mover" );
		once[0].SinceReleased = 100;
		check.Equal( 0, SafeguardUse.Movers( roots, new List<Connection>() ).Count, "and is not for good" );
		clear();
		bystander.DestroyImmediate();
	}
}
