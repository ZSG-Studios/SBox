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

			// A moving deck under the local player: their own, then nobody's, then nobody's with a pilot.
			foreach ( var owned in new[] { true, false } )
			{
				var deck = Props( 2, true, owned );
				Launch( deck, 200 );
				var ghosting = new SafeguardGhosting();
				ghosting.Meet( deck[0].GameObject, player, true );
				ghosting.Evaluate( deck, rules, new SafeguardGroups() );
				check.True( deck.All( x => x.Ghosted == !owned ), owned ? "an owner rides their deck" : "a stranger's ride ghosts the whole deck" );
				if ( !owned )
				{
					foreach ( var part in deck ) SafeguardGhosting.SetGhost( part, false, null );
					var chair = new GameObject( deck[1].GameObject, true, "pilot" );
					chair.Components.Create<Player>( false );
					ghosting.Evaluate( deck, rules, new SafeguardGroups() );
					check.True( deck.All( x => !x.Ghosted ), "nothing ghosts with someone seated" );
				}
				Clear();
			}
		}
		finally { Clear(); }
		return check.Result();
	}
}
