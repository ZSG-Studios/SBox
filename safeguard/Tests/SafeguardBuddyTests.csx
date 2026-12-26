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
			Lists( check, root, other );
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

	static void Lists( SafeguardCheck check, GameObject root, GameObject other )
	{
		var buddies = new SafeguardBuddies();
		check.True( !buddies.Set( "a", "a", null, true, 8 ) && !buddies.Set( "a", "b", null, true, 0 ) && !buddies.Any, "no self, none at limit zero" );
		check.True( buddies.Set( "a", "b", root, true, 1 ) && buddies.Has( "a", "b", root ) && !buddies.Has( "a", "b", other ) &&
			!buddies.All( "a", "b" ), "one build only" );
		check.True( !buddies.Set( "a", "c", root, true, 1 ) && buddies.Set( "a", "c", other, true, 1 ), "the limit is per list" );
		check.True( !buddies.Has( "b", "a", root ), "sharing is one way" );
		check.True( buddies.Set( "a", "b", null, true, 8 ) && buddies.All( "a", "b" ), "all builds" );
		check.True( buddies.Set( "a", "b", null, false, 8 ) && !buddies.All( "a", "b" ) && buddies.Has( "a", "b", root ), "scopes are revoked apart" );
		buddies.Trim( 0 );
		check.True( !buddies.Any, "a lowered limit trims" );
		buddies.Set( "a", "b", null, true, 8 );
		buddies.Set( "z", "b", null, true, 8 );
		buddies.Clear( "a" );
		check.True( !buddies.All( "a", "b" ) && buddies.All( "z", "b" ), "clearing is the owner's own" );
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
					buddies.Open( "p" + i, builds, online, new(), groups, go => owners[go], opened );
				check.Equal( builds["p0"].Count, groups.Walks, "only the sharing owner's builds are walked" );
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
