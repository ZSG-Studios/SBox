using DarkRPNext;

static class JournalRecovery
{
	private const string Root = "drn_profiles/15/";
	private const string Opening = """{"Version":1,"Account":15,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":500,"Credit":500}""";

	private static TestJournal Legacy()
	{
		var store = new TestJournal();
		store.Data.Add( Root + "0.json", Opening );
		for ( int i = 1; i <= 6; i++ )
			store.Data.Add( Root + i + ".json", $$"""{"Version":1,"Account":15,"Sequence":{{i}},"Receipt":"00000000-0000-0000-0000-00000000000{{i}}","Balance":{{500 + i * 75}},"Credit":75}""" );
		return store;
	}

	internal static void Run( Action<bool, string> check )
	{
		var owner = Guid.NewGuid();
		var store = Legacy();
		var tail = store.Load( 15 );
		check( tail.Sequence == 6 && tail.Balance == 950 && store.Data[Root + "0.json"] == Opening, "v1 compatibility" );
		var repeated = Rewards.Credit( tail, 75, Guid.Parse( "00000000-0000-0000-0000-000000000001" ) );
		try { store.Save( repeated ); throw new Exception( "old receipt credited twice" ); }
		catch ( InvalidOperationException ) { check( store.Data.Count == 7 && store.Load( 15 ) == tail, "reject replay before writing" ); }

		void Reject( string name, Action<Dictionary<string, string>> damage )
		{
			var journal = Legacy();
			damage( journal.Data );
			var before = journal.Data.ToArray();
			var sessions = new Profiles( journal );
			try { sessions.Open( 15, owner, 999 ); throw new Exception( name ); }
			catch ( InvalidOperationException )
			{
				check( sessions.Get( owner ) is null && journal.Data.SequenceEqual( before ), name );
			}
		}

		Reject( "missing opening and first credit", files => { files.Remove( Root + "0.json" ); files.Remove( Root + "1.json" ); } );
		Reject( "interior hole", files => files.Remove( Root + "3.json" ) );
		Reject( "isolated higher sequence", files => files.Add( Root + "99.json", Opening ) );
		Reject( "ambiguous name", files => files.Add( Root + "01.json", files[Root + "1.json"] ) );
		Reject( "duplicate historical receipt", files => files[Root + "4.json"] = files[Root + "4.json"].Replace( "000004", "000001" ) );
		Reject( "account mismatch inside history", files => files[Root + "2.json"] = files[Root + "2.json"].Replace( ":15,", ":16," ) );
		Reject( "broken historical arithmetic", files => files[Root + "2.json"] = files[Root + "2.json"].Replace( "650", "651" ) );
		Reject( "duplicate money field", files => files[Root + "6.json"] = files[Root + "6.json"].Replace( "950", "1,\"Balance\":950" ) );
		Reject( "missing opening fields", files => files[Root + "0.json"] = """{"Version":1,"Account":15}""" );
		Reject( "empty tail", files => files[Root + "6.json"] = "" );
		Reject( "truncated tail", files => files[Root + "6.json"] = files[Root + "6.json"][..^1] );

		foreach ( var phase in new[] { "before", "partial", "complete", "bad readback" } )
		{
			var journal = Legacy();
			var sessions = new Profiles( journal );
			sessions.Open( 15, owner, 0 );
			var current = sessions.Get( owner );
			var next = Rewards.Credit( current, 75, Guid.NewGuid() );
			journal.WriteOverride = ( path, json ) =>
			{
				if ( phase == "bad readback" ) { journal.Data.Add( path, json[..^1] ); return; }
				if ( phase != "before" ) journal.Data.Add( path, phase == "complete" ? json : json[..^1] );
				throw new IOException( "interrupted write" );
			};
			if ( phase == "bad readback" )
			{
				// a885dbe (D-78 follow-up): no reopen after a write, so a write that lands damaged is acknowledged. The rolling
				// verifier re-reads it from disk and fails the journal closed; a restart refuses it (below).
				check( sessions.Commit( owner, current, next ), "a damaged landing is acknowledged without a read-back" );
				journal.WriteOverride = null;
				var steps = 0;
				while ( journal.VerifyRolling( 32 ) && ++steps <= 64 ) { }
				check( journal.JournalTampered && steps <= 64, "the rolling verifier finds the damaged landing" );
				try { journal.Save( Rewards.Credit( next, 1, Guid.NewGuid() ) ); throw new Exception( "write after damaged landing" ); }
				catch ( InvalidOperationException ) { check( true, "a tampered journal refuses the next write" ); }
			}
			else
			{
				try { sessions.Commit( owner, current, next ); throw new Exception( "acknowledged interrupted write" ); }
				catch ( Exception e ) when ( e is IOException or InvalidOperationException )
				{
					check( sessions.Get( owner ) is null, "session closed " + phase );
				}
			}

			var reboot = new TestJournal();
			foreach ( var pair in journal.Data ) reboot.Data.Add( pair.Key, pair.Value );
			var restarted = new Profiles( reboot );
			if ( phase is "partial" or "bad readback" )
			{
				try { restarted.Open( 15, owner, 999 ); throw new Exception( "accepted partial write" ); }
				catch ( InvalidOperationException )
				{
					check( restarted.Get( owner ) is null && reboot.Data.SequenceEqual( journal.Data ), "preserve damaged tail " + phase );
				}
				continue;
			}
			check( restarted.Open( 15, owner, 999 ) && restarted.Get( owner ) == (phase == "complete" ? next : current), "restart " + phase );
			if ( phase == "before" ) reboot.Save( next );
			try { reboot.Save( next ); throw new Exception( "double payment" ); }
			catch ( InvalidOperationException ) { check( reboot.Load( 15 ) == next, "exactly once " + phase ); }
		}
	}
}
