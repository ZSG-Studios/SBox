using DarkRPNext;

static class SalaryRotationChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var disk = new TestJournal();
		var profiles = new Profiles( disk );
		var rotation = new SalaryRotation<SalarySettlement>();
		var sessions = new Dictionary<Guid,SalarySettlement>();
		var ids = Enumerable.Range( 1, 64 ).Select( i => new Guid( i, 0, 0, new byte[8] ) ).ToArray();
		foreach ( var id in ids.Reverse() )
		{
			sessions.Add( id, new( profiles ) );
			if ( !profiles.Open( Array.IndexOf( ids, id ) + 1, id, 500 ) ) throw new Exception( "rotation fixture" );
		}
		var jobs = new HashSet<string> { "drn.citizen" };
		var rates = SalaryPolicy.Parse( """{"IntervalSeconds":60,"PayAutomatically":true,"Amounts":{"drn.citizen":25}}""", jobs );
		bool stale = false;
		int probes = 0;
		SalaryCandidate Resolve( Guid id, SalarySettlement tracker )
		{
			var before = profiles.Get( id );
			if ( stale && id == ids[0] && ++probes == 2 ) before = before with { };
			return new( tracker, before.Account, before, "drn.citizen", rates, SalaryTaxPolicy.Defaults, jobs, true );
		}
		bool Tick( double now, Guid expected = default )
		{
			var count = disk.Data.Count;
			var success = rotation.TryAdvance( now, sessions, Resolve, out var attempt, out var credit );
			if ( expected == default ) return !success && credit == default && disk.Data.Count == count;
			return success && attempt.Id == expected && attempt.Session == sessions[expected]
				&& credit.Net == 25 && disk.Data.Count == count + 1;
		}
		check( Tick( 0 ) && Tick( 59 ) && Tick( 59 ), "rotation waits full interval" );
		bool nested = false;
		disk.WriteOverride = ( path, row ) =>
		{
			nested = Tick( 61 );
			disk.Data.Add( path, row );
		};
		check( Tick( 60, ids[0] ) && nested && Tick( 60 ), "rotation suppresses nested and repeated updates" );
		disk.WriteOverride = null;
		bool ordered = true;
		for ( int i = 1; i < ids.Length; ++i )
			ordered &= Tick( 60 + i / 60d, ids[i] );
		check( ordered && ids.All( id => profiles.Get( id ) is { Balance:525, Sequence:1 } )
			&& ids.Select( id => profiles.Get( id ).Receipt ).Distinct().Count() == ids.Length,
			"64 simultaneous deadlines in circular GUID order with one write per update" );
		stale = true;
		check( Tick( 200 ) && probes == 2 && Tick( 201, ids[1] ), "changed profile on fresh resolve loses turn without starving peer" );
		stale = false;
		check( Tick( 199 ) && Tick( 201 ) && Tick( 202 ) && Tick( 261 ) && Tick( 262, ids[2] ),
			"rollback resets every deadline and preserves cursor across full fresh interval" );
		var lost = ids[3];
		disk.WriteOverride = ( path, row ) => { disk.Data.Add( path, row ); throw new IOException(); };
		SalaryAttempt<SalarySettlement> failed = default;
		try { rotation.TryAdvance( 263, sessions, Resolve, out failed, out _ ); throw new Exception( "expected lost acknowledgement" ); }
		catch ( IOException ) { }
		finally { disk.WriteOverride = null; }
		check( failed.Id == lost && failed.Session == sessions[lost] && disk.Load( 4 ).Balance == 550,
			"lost acknowledgement identifies exact session for lifecycle eviction" );
		sessions.Remove( lost );
		profiles.Close( 4, lost );
		check( Tick( 263 ) && Tick( 264, ids[4] ) && disk.Load( 4 ).Balance == 550,
			"uncertain attempt consumes its turn without repeating or stalling peers" );
	}
}
