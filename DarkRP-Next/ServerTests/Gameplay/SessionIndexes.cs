using DarkRPNext;

static class SessionIndexes
{
	internal static void Run( Action<bool, string> check )
	{
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var data = new TestJournal();
		var sessions = new Profiles( data );
		check( sessions.Open( 1, a, 500 ) && sessions.Open( 2, b, 500 ), "index fixture" );
		var initial = data.DecodedRows;
		var old = Guid.NewGuid();
		for ( int i = 0; i < 64; i++ )
		{
			var before = sessions.Get( a );
			if ( !sessions.Commit( a, before, Rewards.Credit( before, 2, Guid.NewGuid() ) )
				|| !sessions.TryTransfer( a, b, 1, i == 0 ? old : Guid.NewGuid() ) )
				throw new Exception( "index seed failed" );
		}

		check( data.DecodedRows - initial == 128, "only new records decoded on sequential appends" );
		var warm = data.DecodedRows;
		check( data.Load( 1 ).Balance == 564 && data.Load( 2 ).Balance == 564
			&& !sessions.TryTransfer( a, b, 1, old ) && data.DecodedRows == warm, "reuse during login and retry" );

		TestJournal Restart()
		{
			var copy = new TestJournal();
			foreach ( var row in data.Data ) copy.Data.Add( row.Key, row.Value );
			return copy;
		}
		var restart = Restart();
		check( restart.Load( 2 ) == data.Load( 2 ) && restart.DecodedRows == data.Data.Count, "cold rebuild covers every linked record" );
		check( restart.Load( 1 ) == data.Load( 1 ) && restart.DecodedRows == data.Data.Count, "second open reuses validated indexes" );

		void Reject( Action operation, string label )
		{
			try { operation(); throw new Exception( label ); }
			catch ( InvalidOperationException ) { check( true, label ); }
		}

		// D-78 (4c48a3c): a warm journal trusts rows it verified this session (their names must still exist); the rolling
		// verifier re-reads them and, on a change, fails every later replay closed until restart. Each warm case runs on its
		// own warm copy, since a tamper mark is permanent for that journal.
		TestJournal Warm( Action<Dictionary<string,string>> edit )
		{
			var warmCopy = Restart();
			warmCopy.Load( 1 );
			warmCopy.Load( 2 );
			edit( warmCopy.Data );
			return warmCopy;
		}
		void Verified( TestJournal journal, string label )
		{
			var steps = 0;
			while ( journal.VerifyRolling( 32 ) && ++steps <= 64 ) { }
			check( journal.JournalTampered && steps <= 64, label + " found by the rolling verifier" );
		}
		// D-78 step 4 (facf3ac): a warm replay reads the writer's own name sets instead of listing folders, so a name removed or
		// added from outside is found by the folder-listing check (one known folder a call; the host lists one a second).
		void Listed( TestJournal journal, string label )
		{
			var steps = 0;
			while ( journal.VerifyListing() && ++steps <= 16 ) { }
			check( journal.JournalTampered && steps <= 16, label + " found by the folder-listing check" );
		}
		TestJournal Cold( TestJournal journal )
		{
			var copy = new TestJournal();
			foreach ( var row in journal.Data ) copy.Data.Add( row.Key, row.Value );
			return copy;
		}
		const string intent = "drn_transfers/22.json";
		const string credit = "drn_profiles/1/21.json";
		var edited = Warm( rows => rows[intent] = rows[intent].Replace( "\"Index\":22", "\"Index\":23" ) );
		Verified( edited, "same-length interior intent edit" );
		Reject( () => edited.Load( 1 ), "same-length interior intent edit" );
		Reject( () => edited.Load( 3 ), "a tampered journal refuses unrelated accounts too" );
		var restartedEdit = new TestJournal();
		foreach ( var row in edited.Data ) restartedEdit.Data.Add( row.Key, row.Value );
		Reject( () => restartedEdit.Load( 2 ), "edited intent after restart" );
		edited = Warm( rows => rows[credit] = rows[credit].Replace( "\"Credit\":2", "\"Credit\":3" ) );
		Verified( edited, "same-length linked credit edit" );
		Reject( () => edited.Load( 2 ), "same-length linked credit edit" );
		var gap = Warm( rows => rows.Remove( credit ) );
		Listed( gap, "warm credit gap (a verified name is missing)" );
		Reject( () => gap.Load( 1 ), "warm credit gap (a verified name is missing)" );
		Reject( () => Cold( gap ).Load( 1 ), "credit gap after restart" );
		var extra = Warm( rows => rows["drn_profiles/1/9999.json"] = rows[credit] );
		Listed( extra, "a profile row added from outside" );
		Reject( () => extra.Load( 2 ), "a profile row added from outside" );
		const string tail = "drn_transfers/63.json";
		var truncated = Warm( rows => rows.Remove( tail ) );
		Listed( truncated, "warm intent truncation" );
		Reject( () => truncated.Load( 2 ), "warm intent truncation" );
		check( data.Load( 1 ).Balance == 564 && !data.JournalTampered, "the shared journal is untouched" );

		foreach ( string mode in new[] { "before", "partial", "after" } )
		{
			var journal = Restart();
			var players = new Profiles( journal );
			players.Open( 1, a, 0 );
			players.Open( 2, b, 0 );
			var receipt = Guid.NewGuid();
			journal.WriteOverride = ( path, json ) =>
			{
				Reject( () => journal.Load( 2 ), "no speculative balance " + mode );
				if ( mode != "before" ) journal.Data.Add( path, mode == "partial" ? json[..^1] : json );
				throw new IOException();
			};
			try { players.TryTransfer( a, b, 10, receipt ); throw new Exception( "unexpected acknowledgement" ); }
			catch ( IOException ) { check( players.Get( a ) is null && players.Get( b ) is null, "evict both " + mode ); }
			journal.WriteOverride = null;
			if ( mode == "partial" )
			{
				Reject( () => journal.Load( 1 ), "partial append invalidates index" );
				Reject( () => journal.Load( 2 ), "partial append remains blocked" );
				continue;
			}
			check( players.Open( 1, a, 0 ) && players.Open( 2, b, 0 )
				&& players.Get( a ).Balance == (mode == "before" ? 564 : 554), "reload durable state " + mode );
			check( players.TryTransfer( a, b, 10, receipt ) == (mode == "before")
				&& journal.Load( 1 ).Balance == 554 && journal.Load( 2 ).Balance == 574, "exactly once after " + mode );
		}

		// Miss several unrelated intents, then merge the groups and validate both histories.
		var c = Guid.NewGuid();
		var d = Guid.NewGuid();
		sessions.Open( 3, c, 100 );
		sessions.Open( 4, d, 100 );
		check( sessions.TryTransfer( c, d, 1, Guid.NewGuid() ) && sessions.TryTransfer( c, d, 1, Guid.NewGuid() )
			&& sessions.TryTransfer( a, c, 5, Guid.NewGuid() ), "merge stale and recent indexes" );
		var fresh = Restart();
		check( fresh.Load( 3 ).Balance == 103 && fresh.Load( 1 ).Balance == 559
			&& fresh.Load( 4 ) == data.Load( 4 ) && fresh.Load( 2 ) == data.Load( 2 ), "merged restart agrees" );

		// A restart validates the non-endpoint peers too. D-78 (4c48a3c): the first login after a restart replays every linked
		// row (135 of the 136 here), so a changed or unreadable third-account row now stops the join itself; the first
		// mutation then only adds the roster scan and reads what it appends.
		foreach ( var transient in new[] { false, true } )
		{
			var writer = Restart();
			var scans = 0;
			writer.PropertyRoster = () => { scans++; return ["1", "2", "3", "4"]; };
			var active = new Profiles( writer );
			bool Join() => active.Open( 1, a, 0 ) && active.Open( 2, b, 0 );
			const string linked = "drn_profiles/3/0.json";
			var opening = writer.Data[linked];
			var payment = Guid.NewGuid();
			if ( transient )
			{
				writer.FailReadAt = linked;
				try { Join(); throw new Exception( "missing peer read failure" ); }
				catch ( IOException error ) when ( error.Message == linked )
				{
					check( writer.Data.SequenceEqual( data.Data ), "third-account read failure preserves every row" );
				}
				writer.FailReadAt = null;
			}
			else
			{
				writer.Data[linked] = opening.Replace( "100", "101" );
				Reject( () => Join(), "first login after restart rejects an altered linked opening" );
				writer.Data[linked] = opening;
			}
			check( scans == 0 && writer.Data.SequenceEqual( data.Data ) && active.Get( a ) == null && active.Get( b ) == null,
				"failed first login posts nothing and publishes neither endpoint" );
			var before = writer.Reads;
			check( Join() && writer.Reads > before && scans == 0, "merged sessions ready before first roster scan" );
			before = writer.Reads;
			check( active.TryTransfer( a, b, 1, payment ) && scans == 1 && writer.Reads - before <= 1,
				"first mutation scans the roster once and re-reads no verified row" );
			check( scans == 1
				&& !active.TryTransfer( a, b, 1, payment ) && writer.Data.Count == data.Data.Count + 1
				&& active.Get( a ).Balance == 558 && active.Get( b ).Balance == 565 && writer.Load( 3 ).Balance == 103
				&& active.Get( a ).Receipt == payment && active.Get( b ).Receipt == payment,
				"the same receipt posts once" );
		}
	}
}
