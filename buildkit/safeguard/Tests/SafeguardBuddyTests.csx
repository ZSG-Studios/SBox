/// <summary>Build and wire sharing: the lists alone, then the host with a second player when one is there.</summary>
public static class SafeguardBuddyTests
{
	public static string Run()
	{
		var actor = Connection.Local;
		if ( !Networking.IsHost || !SafeguardGrants.Online( actor ) ) return "Solo host required";
		var check = new SafeguardCheck();
		var scene = Game.ActiveScene;
		var root = scene.CreateObject( true );
		var other = scene.CreateObject( true );
		var holder = scene.CreateObject( true );
		try
		{
			Accounts( check, actor );
			Lists( check, root, other );
			Orders( check, root, other );
			Walks( check, scene );
			Remembered( check );
			Host( check, holder.AddComponent<SafeguardHost>(), actor, root );
		}
		finally
		{
			if ( root.IsValid() && !root.IsDestroyed ) root.DestroyImmediate();
			if ( other.IsValid() && !other.IsDestroyed ) other.DestroyImmediate();
			if ( holder.IsValid() && !holder.IsDestroyed ) holder.DestroyImmediate();
		}
		return check.Result();
	}

	// The host is never asked which server it is on, so alone the guests' half only runs when it is called for.
	static void Accounts( SafeguardCheck check, Connection actor )
	{
		var steam = actor.SteamId.ToString();
		check.Equal( steam, SafeguardHost.Account( actor, null ), "the host goes by its Steam account" );
		var local = SafeguardHost.Account( actor, actor );
		check.True( local != steam && local.StartsWith( steam + "/" ), "a second client on the host's account is told apart" );
		// The host and two guests on one account, as in a local test.
		var buddies = new SafeguardBuddies();
		check.True( buddies.Set( steam, local, null, true, 8 ) && buddies.Set( local, steam + "/2", null, true, 8 ), "they can share" );
		check.True( buddies.All( steam, local ) && !buddies.All( local, steam ) && !buddies.All( steam, steam + "/2" ) &&
			buddies.All( local, steam + "/2" ), "and none is taken for another" );
		buddies.Clear( steam );
		check.True( !buddies.All( steam, local ) && buddies.All( local, steam + "/2" ), "one clearing leaves the others' lists" );
	}

	// Everything a player's own list goes through, for any two players.
	static void Between( SafeguardCheck check, SafeguardHost ledger, Connection from, Connection to, GameObject build )
	{
		var who = $"{(from.IsHost ? "host" : "guest")} to {(to.IsHost ? "host" : "guest")}: ";
		check.True( !ledger.SharesAll( from, to ) && !ledger.Shared( from, to, build ), who + "nothing at first" );
		check.True( ledger.SetBuddy( from, null, to, true ) && ledger.SharesAll( from, to ) && ledger.Shared( from, to, build ) &&
			!ledger.SharesAll( to, from ), who + "all builds, one way" );
		check.True( Listed( ledger, from, build, $"trust.{to.Id:D}.build=1" ) && !Listed( ledger, to, build, $"trust.{from.Id:D}.build=1" ),
			who + "only the owner's page lists it" );
		check.True( ledger.SetBuddy( from, null, to, false ) && !ledger.SharesAll( from, to ), who + "taken back" );
		check.True( ledger.SetBuddy( from, build, to, true ) && ledger.Shared( from, to, build ) && !ledger.SharesAll( from, to ) &&
			Listed( ledger, from, build, $"prop.{to.Id:D}.build=1" ), who + "one build" );
		ledger.DropBuddy( from, SafeguardHost.Account( to, to.IsHost ? null : Connection.Host ) );
		check.True( !ledger.Shared( from, to, build ), who + "dropped by account" );
		check.True( ledger.SetBuddy( from, null, to, true ) && ledger.SetBuddy( to, null, from, true ), who + "both ways" );
		ledger.RevokeAll( from );
		check.True( !ledger.SharesAll( from, to ) && ledger.SharesAll( to, from ), who + "revoke all is one's own" );
		ledger.RevokeAll( to );
		check.True( ledger.KeepBuddy( from, "111" ), who + "a remembered player" );
		ledger.RevokeAll( from );
	}

	static bool Listed( SafeguardHost ledger, Connection caller, GameObject target, string line )
	{
		var lines = new List<string>();
		ledger.AppendGrants( caller, target, lines );
		return lines.Contains( line );
	}

	static void Lists( SafeguardCheck check, GameObject root, GameObject other )
	{
		var buddies = new SafeguardBuddies();
		check.True( !buddies.Set( "a", "a", null, true, 8 ) && !buddies.Set( "a", "b", null, true, 0 ) && !buddies.Any, "no self, none at limit zero" );
		check.True( buddies.Set( "a", "b", root, true, 1 ) && buddies.Has( "a", "b", root ) && !buddies.Has( "a", "b", other ) &&
			!buddies.All( "a", "b" ), "one build only" );
		check.True( !buddies.Set( "a", "c", root, true, 1 ) && buddies.Set( "a", "c", other, true, 1 ), "the limit is per list" );
		check.True( !buddies.Has( "b", "a", root ), "sharing is one way" );
		check.True( buddies.Set( "a", "b", null, true, 8 ) && buddies.All( "a", "b" ), "all builds" );
		check.True( buddies.Set( "a", "b", null, false, 8 ) && !buddies.All( "a", "b" ) && !buddies.Has( "a", "b", root ), "taking all back takes single builds too" );
		buddies.Set( "a", "b", null, true, 8 );
		buddies.Set( "a", "b", root, true, 8 );
		check.True( buddies.Set( "a", "b", root, false, 8 ) && buddies.All( "a", "b" ), "taking one back leaves all builds shared" );
		buddies.Set( "a", "c", other, true, 8 );
		buddies.Trim( 0 );
		check.True( !buddies.Any, "a lowered limit trims" );
		buddies.Set( "a", "b", null, true, 8 );
		buddies.Set( "z", "b", null, true, 8 );
		buddies.Clear( "a" );
		check.True( !buddies.All( "a", "b" ) && buddies.All( "z", "b" ), "clearing is the owner's own" );
	}

	const int Clicks = 8;

	// One click of the owner's: give or take back all builds, the first or the second, revoke all, or drop the player.
	static void Expect( int click, bool[] open )
	{
		if ( click == 0 ) open[0] = true;
		else if ( click == 2 ) open[1] = true;
		else if ( click == 4 ) open[2] = true;
		else if ( click == 3 ) open[1] = false;
		else if ( click == 5 ) open[2] = false;
		else open[0] = open[1] = open[2] = false;
	}

	// Every order of four clicks: what is open afterwards is what was given and not taken back since.
	static void Orders( SafeguardCheck check, GameObject one, GameObject two )
	{
		var groups = new SafeguardGroups();
		var owner = Guid.NewGuid();
		for ( var order = 0; order < Clicks * Clicks * Clicks * Clicks; order++ )
		{
			var buddies = new SafeguardBuddies();
			var open = new bool[3];
			var left = order;
			for ( var i = 0; i < 4; i++ )
			{
				var click = left % Clicks;
				left /= Clicks;
				if ( click < 6 ) buddies.Set( "a", "b", click < 2 ? null : click < 4 ? one : two, click % 2 == 0, 8 );
				else if ( click == 6 ) buddies.Clear( "a" );
				else buddies.Remove( "a", "b" );
				Expect( click, open );
			}
			if ( buddies.Covers( "a", "b", owner, one, groups ) == (open[0] || open[1]) &&
				buddies.Covers( "a", "b", owner, two, groups ) == (open[0] || open[2]) && buddies.Any == (open[0] || open[1] || open[2]) ) continue;
			check.True( false, $"clicks in order {order} leave the wrong builds open" );
			return;
		}
	}

	// The same on the host with a real guest, for what the guest may then do: every order of three.
	static void Taken( SafeguardCheck check, SafeguardHost ledger, Connection owner, Connection guest )
	{
		var one = Game.ActiveScene.CreateObject( true );
		var two = Game.ActiveScene.CreateObject( true );
		try
		{
			foreach ( var go in new[] { one, two } )
			{
				Ownable.Set( go, owner );
				check.True( ledger.TrackSpawn( go, owner ), "a build for the clicks" );
			}
			var rules = new SafeguardProtectionHost();
			for ( var order = 0; order < Clicks * Clicks * Clicks; order++ )
			{
				ledger.RevokeAll( owner );
				var open = new bool[3];
				var left = order;
				for ( var i = 0; i < 3; i++ )
				{
					var click = left % Clicks;
					left /= Clicks;
					if ( click < 6 ) ledger.SetBuddy( owner, click < 2 ? null : click < 4 ? one : two, guest, click % 2 == 0 );
					else if ( click == 6 ) ledger.RevokeAll( owner );
					else ledger.DropBuddy( owner, SafeguardHost.Account( guest, Connection.Host ) );
					Expect( click, open );
				}
				var good = true;
				foreach ( var touch in new[] { SafeguardTouch.Grab, SafeguardTouch.Tool, SafeguardTouch.Undo, SafeguardTouch.Join } )
					good &= rules.Allows( guest, one, touch ) == (open[0] || open[1]) && rules.Allows( guest, two, touch ) == (open[0] || open[2]);
				if ( good ) continue;
				check.True( false, $"clicks in order {order} leave the guest the wrong builds" );
				return;
			}
		}
		finally
		{
			ledger.RevokeAll( owner );
			one.DestroyImmediate();
			two.DestroyImmediate();
		}
	}

	// A full server: 64 players and 2000 builds, one buddy. Nobody else's builds are walked.
	static void Walks( SafeguardCheck check, Scene scene )
	{
		var builds = new Dictionary<string, List<GameObject>>();
		var owners = new Dictionary<GameObject, string>();
		var online = new Dictionary<string, Guid>();
		for ( var i = 0; i < 64; i++ )
		{
			builds["p" + i] = new();
			online["p" + i] = Guid.NewGuid();
		}
		try
		{
			for ( var i = 0; i < 2000; i++ )
			{
				var go = scene.CreateObject( true );
				builds["p" + i % 64].Add( go );
				owners[go] = "p" + i % 64;
			}
			foreach ( var one in new[] { null, builds["p0"][0] } )
			{
				var buddies = new SafeguardBuddies();
				var groups = new SafeguardGroups();
				buddies.Set( "p0", "p1", one, true, 8 );
				var opened = new HashSet<Guid>();
				for ( var i = 0; i < 64; i++ )
					buddies.Open( "p" + i, online, new(), groups, go => owners[go], opened );
				check.Equal( one is null ? 0 : 1, groups.Walks, "only a build shared on its own is walked" );
				check.True( opened.SetEquals( new[] { one is null ? online["p0"] : one.Id } ), "and only the buddy is told" );
			}
		}
		finally
		{
			foreach ( var go in owners.Keys ) go.DestroyImmediate();
		}
	}

	// The player's own list, in a file of the test's own.
	static void Remembered( SafeguardCheck check )
	{
		var real = SafeguardRemember.File();
		const string scratch = "safeguard_buddies_test.json";
		SafeguardRemember.Use( scratch );
		try
		{
			SafeguardRemember.Add( "111", "one" );
			SafeguardRemember.Add( "222", "two" );
			SafeguardRemember.Add( Connection.Local.SteamId.ToString(), "me" );
			check.True( SafeguardRemember.List().Count == 2 && SafeguardRemember.List()["111"] == "one", "others are remembered" );
			SafeguardRemember.Asked( "drop", Guid.Empty, "111", 0 );
			check.True( SafeguardRemember.List().Count == 1, "one who is away is forgotten" );
			SafeguardRemember.Asked( "clear", Guid.Empty, "", 0 );
			check.True( SafeguardRemember.List().Count == 0, "revoke all forgets everyone" );
			FileSystem.Data.WriteAllText( scratch, "[]" );
			SafeguardRemember.Add( "333", "three" );
			check.True( SafeguardRemember.List().Count == 1, "a damaged file starts over" );
		}
		finally
		{
			SafeguardRemember.Use( real );
			if ( FileSystem.Data.FileExists( scratch ) ) FileSystem.Data.DeleteFile( scratch );
		}
		check.True( SafeguardMenu.Valid( "drop", Guid.Empty, Guid.Empty, "76561198000000000", 0 ) &&
			!SafeguardMenu.Valid( "drop", Guid.Empty, Guid.Empty, "bob", 0 ) &&
			!SafeguardMenu.Valid( "drop", Guid.Empty, Guid.NewGuid(), "1", 0 ), "dropping takes an account only" );
	}

	static void Host( SafeguardCheck check, SafeguardHost host, Connection actor, GameObject root )
	{
		check.True( host.TrackSpawn( root, actor ), "tracked" );
		check.True( !host.SetBuddy( actor, null, actor, true ) && !host.SetBuddy( actor, root, null, true ) &&
			!host.Shared( actor, actor, root ), "no sharing with yourself or nobody" );

		var limit = host.Limit;
		host.Limit = 1;
		check.True( !host.KeepBuddy( actor, actor.SteamId.ToString() ) && host.KeepBuddy( actor, "111" ) &&
			!host.KeepBuddy( actor, "222" ), "a remembered player is checked like a click" );
		host.DropBuddy( actor, "111" );
		check.True( host.KeepBuddy( actor, "222" ), "and can be taken off while away" );
		host.DropBuddy( actor, "222" );
		host.Limit = limit;

		var guest = Connection.All.FirstOrDefault( x => !x.IsHost );
		if ( guest is null ) return;
		var protection = new SafeguardProtectionHost();
		var ledger = SafeguardHost.For( root.Scene );
		Taken( check, ledger, actor, guest );
		var players = Connection.All.Where( x => SafeguardGrants.Online( x ) ).Take( 3 ).ToList();
		// This revokes what these players shared, so it must not run on a server with real shares.
		foreach ( var from in players )
		{
			var build = root.Scene.CreateObject( true );
			try
			{
				check.True( ledger.TrackSpawn( build, from ), "a build of their own" );
				foreach ( var to in players )
					if ( to != from ) Between( check, ledger, from, to, build );
			}
			finally
			{
				ledger.RevokeAll( from );
				build.DestroyImmediate();
			}
		}
		try
		{
			check.True( ledger.TrackSpawn( root, actor ) && !protection.Allows( guest, root ), "locked out without sharing" );
			foreach ( var one in new[] { root, null } )
			{
				check.True( ledger.SetBuddy( actor, one, guest, true ), "share" );
				check.True( protection.Allows( guest, root ) && ledger.Can( guest, root, SafeguardAction.Edit ) &&
					ledger.Can( guest, root, SafeguardAction.Delete ) && ledger.Can( guest, root, SafeguardAction.Duplicate ), "a buddy builds" );
				check.True( !ledger.AllowsKeypad( guest, root ), "the keypad is shared on its own" );
				check.True( !ledger.SetBuddy( guest, one, actor, true ) || one is null, "a buddy cannot share another's build" );
				check.True( ledger.SetBuddy( actor, one, guest, false ) && !protection.Allows( guest, root ) &&
					!ledger.Can( guest, root, SafeguardAction.Edit ), "revoked at once" );
			}
			check.True( ledger.SetBuddy( actor, null, guest, true ) && ledger.MarkPaid( root ) &&
				!protection.Allows( guest, root ) && !ledger.Can( guest, root, SafeguardAction.Edit ), "paid builds stay the owner's" );
		}
		finally
		{
			ledger.RevokeAll( actor );
			ledger.RevokeAll( guest );
		}
	}
}
