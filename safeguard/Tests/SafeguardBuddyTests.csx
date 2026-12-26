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

	static void Host( SafeguardCheck check, SafeguardHost host, Connection actor, GameObject root )
	{
		check.True( host.TrackSpawn( root, actor ), "tracked" );
		check.True( !host.SetBuddy( actor, null, actor, true ) && !host.SetBuddy( actor, root, null, true ) &&
			!host.Shared( actor, actor, root ), "no sharing with yourself or nobody" );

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
