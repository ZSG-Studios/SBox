using DarkRPNext;
using static DarkRPNext.PropertyDebitResult;

static class PropertyPostingChecks
{
	private static TestJournal Restart( Dictionary<string,string> backup )
	{
		var disk = new TestJournal();
		foreach ( var row in backup ) disk.Data.Add( row.Key, row.Value );
		disk.PropertyRoster = () => disk.Data.Keys.Where( p => p.StartsWith( "drn_profiles/" ) )
			.Select( p => p.Split( '/' )[1] ).Distinct();
		return disk;
	}

	private static void Batch( Dictionary<string,string> backup, PropertyDebit paid, Guid unrelated, Action<bool,string> check )
	{
		var missing = paid with { Before = new( 2, 0, 100, Guid.Empty ), Price = 50, TransactionId = Guid.NewGuid(), PostingId = Guid.NewGuid() };
		PropertyDebit[] requests = [paid, missing, default, paid with { Price = 349 },
			missing with { PostingId = unrelated }, paid, missing with { TransactionId = paid.PostingId }];
		var single = Restart( backup );
		var baseline = requests.Select( single.CheckPropertyDebit ).ToArray();
		check( baseline.SequenceEqual( [Repeated, Missing, Rejected, Conflict, Conflict, Repeated, Conflict] ),
			"individual mixed debit decisions across paired history" );
		var batch = Restart( backup );
		var roster = batch.PropertyRoster;
		var scans = 0;
		batch.PropertyRoster = () => { scans++; return roster(); };
		var observed = batch.CheckPropertyDebits( requests );
		check( observed.SequenceEqual( baseline ) && scans == 1 && batch.Reads == backup.Count
			&& single.Reads == backup.Count, "batch reads every linked row once, invalid item skips standalone replay; since D-78 the individual checks also read each row once" );
		Console.WriteLine( $"Mixed paired debit reads {single.Reads} individual / {batch.Reads} batch" );
		check( batch.CheckPropertyDebits( Enumerable.Repeat( paid, 256 ).ToArray() ).All( item => item == Repeated )
			&& scans == 2 && batch.Reads == backup.Count, "maximum batch repeats one fresh scan and re-reads no verified row (D-78)" );
		foreach ( var invalid in new PropertyDebit[][] { null, [], new PropertyDebit[257] } )
		{
			try { batch.CheckPropertyDebits( invalid ); throw new Exception( "accepted invalid batch size" ); }
			catch ( ArgumentException ) { check( scans == 2, "invalid batch size before scan" ); }
		}
		batch.PropertyRoster = () => ["1","2","3","03"];
		try { batch.CheckPropertyDebits( requests ); throw new Exception( "accepted corrupt batch roster" ); }
		catch ( InvalidOperationException ) { check( batch.Data.SequenceEqual( backup ), "bad roster never repairs storage" ); }
		batch.PropertyRoster = roster;
		var path = "drn_profiles/3/1.json";
		batch.Data[path] = backup[path][..^1];
		// D-78: the warm batch trusts rows it verified; the rolling verifier finds the change, then the journal fails closed.
		var steps = 0;
		while ( batch.VerifyRolling( 32 ) && ++steps <= 4 ) { }
		check( batch.JournalTampered && steps <= 4, "rolling verifier finds unrelated corruption" );
		try { batch.CheckPropertyDebits( requests ); throw new Exception( "batch ignored unrelated corruption" ); }
		catch ( InvalidOperationException ) { check( observed.SequenceEqual( baseline ), "previous observations unchanged" ); }
		try { Restart( batch.Data ).CheckPropertyDebits( requests ); throw new Exception( "cold batch ignored unrelated corruption" ); }
		catch ( InvalidOperationException ) { check( true, "a cold batch still rejects unrelated corruption" ); }
		batch.Data[path] = backup[path];
		batch = Restart( batch.Data ); // the tamper mark holds until restart
		check( batch.CheckPropertyDebits( requests ).SequenceEqual( baseline ) && batch.Data.SequenceEqual( backup )
			&& batch.Load( 1 ).Balance == 135 && batch.Load( 2 ).Balance == 110, "paired batch retry after matched backup" );
	}

	private static void Collisions( Dictionary<string,string> backup, PropertyDebit paid, Action<bool,string> check )
	{
		var seed = Restart( backup );
		var setup = new Profiles( seed );
		var accounts = Enumerable.Range( 1, 260 ).Select( i => (long)i ).ToArray();
		foreach ( var account in accounts.Skip( 3 ) )
		{
			var session = Guid.NewGuid();
			if ( !setup.Open( account, session, 100 ) ) throw new Exception( "collision seed" );
			setup.Close( account, session );
		}

		foreach ( var warm in new[] { false, true } )
		foreach ( var receipt in new[] { paid.TransactionId, paid.PostingId } )
		foreach ( var operation in new[] { "credit", "purchase", "transfer" } )
		{
			var disk = Restart( seed.Data );
			if ( warm )
			{
				if ( !disk.TryVerifyPropertyRoster( accounts ) ) throw new Exception( "collision roster" );
				// Evict the original linked account pair from the bounded decode cache.
				foreach ( var account in accounts ) disk.Load( account );
			}
			var profiles = new Profiles( disk );
			var a = Guid.NewGuid();
			var b = Guid.NewGuid();
			if ( !profiles.Open( 3, a, 0 ) || !profiles.Open( 4, b, 0 ) ) throw new Exception( "collision pair" );
			var before = profiles.Get( a );
			bool denied;
			try
			{
				denied = operation switch
				{
					"credit" => !profiles.Commit( a, before, Rewards.Credit( before, 2, receipt ) ),
					"purchase" => !profiles.TryPurchase( a, "goods.apple", 1, 2, receipt ),
					_ => !profiles.TryTransfer( a, b, 1, receipt )
				};
			}
			catch ( InvalidOperationException e ) when ( operation == "credit" && e.Message == "Reserved property identity" )
			{
				denied = profiles.Get( a ) == null && profiles.Open( 3, a, 0 );
			}
			check( denied && disk.Data.SequenceEqual( seed.Data ) && profiles.Get( a ).Balance == 55
				&& profiles.Get( b ).Balance == 100 && profiles.GetInventory( a ).Count == 0
				&& disk.CheckPropertyDebit( paid ) == Repeated && disk.Load( 2 ).Balance == 110,
				$"{operation} rejects unrelated property {(receipt == paid.TransactionId ? "transaction" : "posting")} warm={warm}" );
			if ( !profiles.TryTransfer( a, b, 1, Guid.NewGuid() ) || disk.Load( 3 ).Balance != 54 || disk.Load( 4 ).Balance != 101 )
				throw new Exception( "fresh receipt retry" );
		}
	}

	private static void Checkpoints( Dictionary<string,string> prior, Dictionary<string,string> backup,
		PropertyDebit first, Guid initialTransfer, Guid finalTransfer, Guid unrelated, Action<bool,string> check )
	{
		AccountPosition[] early = [new( 1, 2, 460, initialTransfer ), new( 2, 1, 115, initialTransfer ), new( 3, 1, 55, unrelated )];
		AccountPosition[] positions = [new( 1, 5, 135, finalTransfer ), new( 2, 2, 110, finalTransfer ), early[2]];
		var reserved = Restart( backup );
		var hold = Guid.NewGuid();
		var cancelled = Guid.NewGuid();
		Guid[] ids = [hold, cancelled];
		foreach ( var collision in new[] { initialTransfer, finalTransfer, unrelated, first.TransactionId, first.PostingId, Guid.Empty } )
			check( !reserved.TryVerifyProfileCheckpoint( positions, [first], [collision] ), "reserved identity collision " + collision );
		check( !reserved.TryVerifyProfileCheckpoint( positions, [first], [hold, hold] )
			&& !reserved.TryVerifyProfileCheckpoint( positions, [first], null )
			&& reserved.TryVerifyProfileCheckpoint( positions, [first], ids ), "exact reservation recovery" );
		ids[0] = Guid.NewGuid();
		var profile = reserved.Load( 3 );
		check( reserved.TryPurchase( profile, "goods.apple", 1, 2, hold ) == null
			&& !reserved.TryVerifyProfileCheckpoint( positions, [first] )
			&& !reserved.TryVerifyProfileCheckpoint( positions, [first], [cancelled] )
			&& reserved.TryPurchase( profile, "goods.apple", 1, 2, ids[0] ) == null
			&& reserved.Data.SequenceEqual( backup )
			&& reserved.TryVerifyProfileCheckpoint( positions, [first], [cancelled, hold] )
			&& reserved.TryPurchase( profile, "goods.apple", 1, 2, ids[0] ) != null,
			"copied reservations survive downgrade and shrink attempts until exact retry" );
		var stale = Restart( prior );
		check( stale.TryVerifyProfileCheckpoint( early, [] ) && !stale.TryVerifyProfileCheckpoint( early, [first] )
			&& !stale.TryVerifyProfileCheckpoint( positions, [first] ) && stale.Data.SequenceEqual( prior ),
			"valid prior backup cannot prove a missing approved debit or later paired transfer" );
		var truncated = Restart( backup );
		truncated.Data.Remove( "drn_profiles/3/1.json" );
		check( truncated.TryVerifyPropertyRoster( [1,2,3] ) && !truncated.TryVerifyProfileCheckpoint( positions, [first] ),
			"intact roster with truncated unrelated credit fails exact checkpoint" );

		var disk = Restart( backup );
		var second = new PropertyDebit( positions[0], Guid.NewGuid(), Guid.NewGuid(), 35 );
		check( disk.TryVerifyProfileCheckpoint( positions, [first] )
			&& !disk.TryVerifyProfileCheckpoint( positions, [first,second] )
			&& !disk.TryVerifyProfileCheckpoint( positions, [first,first] )
			&& !disk.TryVerifyProfileCheckpoint( positions, [first with { Price = 349 }] )
			&& !disk.TryVerifyProfileCheckpoint( positions, null )
			&& !disk.TryVerifyProfileCheckpoint( positions, [] ), "exact debit set rejects absent, duplicate and altered evidence" );
		bool Locked() => !disk.TryVerifyProfileCheckpoint( positions ) && !disk.TryVerifyPropertyRoster( [1,2,3] )
			&& disk.CheckPropertyDebit( first ) == Repeated && disk.TryPurchase( disk.Load( 3 ), "goods.apple", 1, 2, Guid.NewGuid() ) == null;
		check( Locked() && disk.Data.SequenceEqual( backup ) && disk.TryVerifyProfileCheckpoint( positions, [first] ),
			"roster, position and historical reads cannot downgrade or reopen a failed complete verification" );

		var profiles = new Profiles( disk );
		var session = Guid.NewGuid();
		if ( !profiles.Open( 1, session, 0 ) || !profiles.TryBeginProperty( session, profiles.Get( session ), second.TransactionId, out var block ) )
			throw new Exception( "checkpoint posting fixture" );
		disk.WriteOverride = ( path, row ) => { disk.Data.Add( path, row ); throw new IOException(); };
		try { profiles.PostPropertyDebit( block, second ); throw new Exception( "expected ambiguous posting" ); }
		catch ( IOException ) { }
		finally { disk.WriteOverride = null; }
		check( Locked() && profiles.PostPropertyDebit( block, second ) == Unavailable
			&& !disk.TryVerifyProfileCheckpoint( positions, [first] ) && profiles.IsPropertyBlocked( 1 ),
			"uncertain debit requires complete updated checkpoint on same writer" );
		positions[0] = new( 1, 6, 100, second.PostingId );
		check( !disk.TryVerifyProfileCheckpoint( positions, [first] )
			&& disk.TryVerifyProfileCheckpoint( positions, [second,first] )
			&& profiles.PostPropertyDebit( block, second ) == Repeated && profiles.TryReleaseProperty( block )
			&& disk.Data.Count == backup.Count + 1, "reordered exact approvals restore without duplicate posting" );
		var credit = Guid.NewGuid();
		check( profiles.Open( 1, session, 0 ) && profiles.Commit( session, profiles.Get( session ),
			Rewards.Credit( profiles.Get( session ), 7, credit ) ), "fresh write after complete verification" );
		positions[0] = new( 1, 7, 107, credit );
		var cold = Restart( disk.Data );
		check( !cold.TryVerifyProfileCheckpoint( positions, [second] )
			&& cold.TryVerifyProfileCheckpoint( positions, [first,second] ) && cold.Load( 1 ).Balance == 107
			&& cold.Load( 2 ).Balance == 110, "two historical debits required after later credit and cold paired reopen" );
	}

	internal static void Run( Action<bool,string> check )
	{
		var disk = new TestJournal();
		var sessions = new Profiles( disk );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var c = Guid.NewGuid();
		var unrelated = Guid.NewGuid();
		var initialTransfer = Guid.NewGuid();
		var finalTransfer = Guid.NewGuid();
		check( sessions.Open( 1, a, 500 ) && sessions.Open( 2, b, 100 ) && sessions.Open( 3, c, 50 )
			&& sessions.TryPurchase( a, "goods.apple", 25, 2, Guid.NewGuid() )
			&& sessions.TryTransfer( a, b, 15, initialTransfer )
			&& sessions.Commit( c, sessions.Get( c ), Rewards.Credit( sessions.Get( c ), 5, unrelated ) ),
			"paired property posting history and independent credit" );
		var profile = sessions.Get( a );
		var request = new PropertyDebit( new( 1, 2, 460, profile.Receipt ), Guid.NewGuid(), Guid.NewGuid(), 350 );
		var before = new Dictionary<string,string>( disk.Data );
		check( disk.CheckPropertyDebit( request ) == Unavailable, "property posting requires account roster" );
		foreach ( var name in new[] { "1", "01", "0", "unknown" } )
		{
			disk.PropertyRoster = () => ["1","2","3",name];
			try { disk.CheckPropertyDebit( request ); throw new Exception( "accepted roster " + name ); }
			catch ( InvalidOperationException ) { check( disk.Data.Count == before.Count, "invalid roster writes nothing " + name ); }
		}

		disk = Restart( before );
		sessions = new Profiles( disk );
		check( sessions.Open( 1, a, 0 ) && sessions.Open( 2, b, 0 ) && disk.CheckPropertyDebit( request ) == Missing,
			"independent restart before property posting" );
		check( sessions.TryBeginProperty( a, sessions.Get( a ), request.TransactionId, out var block ), "exact posting exclusion" );
		check( sessions.PostPropertyDebit( new Profiles.PropertyBlock( 1, request.TransactionId, false ), request ) == Rejected
			&& sessions.PostPropertyDebit( block, request with { Before = request.Before with { Balance = 461 } } ) == Rejected
			&& sessions.PostPropertyDebit( block, request with { Price = 461 } ) == Rejected, "wrong token or position cannot post" );
		check( sessions.PostPropertyDebit( block, request with { PostingId = unrelated } ) == Conflict
			&& disk.CheckPropertyDebit( request with { TransactionId = unrelated } ) == Conflict
			&& disk.Data.Count == before.Count, "offline unrelated receipt conflicts across complete roster" );
		check( sessions.PostPropertyDebit( block, request ) == Applied && sessions.Get( a ) is { Balance:110, Sequence:3 }
			&& sessions.Get( a ).Receipt == request.PostingId && sessions.GetInventory( a )["goods.apple"] == 1,
			"version three debit preserves inventory" );
		check( sessions.PostPropertyDebit( block, request ) == Repeated
			&& sessions.PostPropertyDebit( block, request with { Price = 349 } ) == Conflict
			&& sessions.PostPropertyDebit( block, request with { PostingId = Guid.NewGuid() } ) == Conflict
			&& !sessions.TryTransfer( b, a, 1, Guid.NewGuid() ) && sessions.TryReleaseProperty( block ),
			"exact replay only until explicit release" );
		check( sessions.Commit( a, sessions.Get( a ), Rewards.Credit( sessions.Get( a ), 20, Guid.NewGuid() ) )
			&& sessions.TryTransfer( b, a, 5, finalTransfer ), "credit and linked payment after debit" );
		Checkpoints( before, disk.Data, request, initialTransfer, finalTransfer, unrelated, check );
		Batch( disk.Data, request, unrelated, check );
		Collisions( disk.Data, request, check );
		var paired = Restart( disk.Data );
		var restored = new Profiles( paired );
		check( restored.Open( 2, b, 0 ) && restored.Open( 1, a, 0 ) && restored.Get( a ).Balance == 135
			&& restored.Get( b ).Balance == 110 && restored.GetInventory( a )["goods.apple"] == 1,
			"paired backup restores both endpoints and prior inventory" );
		check( restored.TryBeginProperty( a, restored.Get( a ), request.TransactionId, out var history )
			&& restored.PostPropertyDebit( history, request ) == Repeated && restored.Get( a ).Balance == 135
			&& paired.Data.SequenceEqual( disk.Data ), "historical retry cannot replace later position" );

		const string path = "drn_profiles/1/3.json";
		var bytes = disk.Data[path];
		foreach ( var damage in new[] { bytes[..^1], bytes.Replace( request.TransactionId.ToString(), Guid.NewGuid().ToString() ) } )
		{
			var broken = Restart( disk.Data );
			broken.Data[path] = damage;
			try { broken.Load( 2 ); throw new Exception( "accepted damaged linked property debit" ); }
			catch ( InvalidOperationException ) { check( broken.Data[path] == damage, "damaged debit rejects linked peer without repair" ); }
			broken.Data[path] = bytes;
			check( broken.CheckPropertyDebit( request ) == Repeated && broken.Load( 2 ).Balance == 110,
				"matched backup restores paired evidence" );
		}

		foreach ( var fault in new[] { "before", "partial", "lost", "disconnect" } )
		{
			var journal = Restart( before );
			var live = new Profiles( journal );
			live.Open( 1, a, 0 );
			check( live.TryBeginProperty( a, live.Get( a ), request.TransactionId, out var token ), "posting fault " + fault );
			journal.WriteOverride = ( name, row ) =>
			{
				check( !live.TryReleaseProperty( token ) && live.PostPropertyDebit( token, request ) == Unavailable,
					"cannot release or post recursively " + fault );
				if ( fault != "before" ) journal.Data.Add( name, fault == "partial" ? row[..^1] : row );
				if ( fault == "disconnect" ) live.Close( 1, a );
				else throw new IOException( fault );
			};
			try { check( live.PostPropertyDebit( token, request ) == Applied && fault == "disconnect", "durable disconnect" ); }
			catch ( IOException ) when ( fault != "disconnect" ) { }
			check( live.Get( a ) == null && live.IsPropertyBlocked( 1 ), "uncertain session stays excluded " + fault );
			if ( fault == "lost" )
			{
				journal.WriteOverride = null;
				check( live.Open( 3, c, 0 ) && !live.TryPurchase( c, "goods.apple", 1, 2, request.TransactionId )
					&& !live.TryPurchase( c, "goods.apple", 1, 2, request.PostingId ) && journal.Data.Count == before.Count + 1,
					"lost acknowledgement reserves both identities on same writer before restart" );
			}
			var cold = Restart( journal.Data );
			if ( fault == "partial" )
			{
				try { cold.CheckPropertyDebit( request ); throw new Exception( "published partial debit" ); }
				catch ( InvalidOperationException ) { check( cold.Data[path] == bytes[..^1], "interrupted debit quarantined" ); }
				cold = Restart( before );
			}
			var recovery = new Profiles( cold );
			bool complete = fault is "disconnect" or "lost";
			check( recovery.TryRestoreProperty( 1, request.TransactionId, out var recovered )
				&& cold.CheckPropertyDebit( request ) == (complete ? Repeated : Missing)
				&& recovery.PostPropertyDebit( recovered, request ) == (complete ? Repeated : Applied)
				&& recovery.PostPropertyDebit( recovered, request ) == Repeated && recovery.TryReleaseProperty( recovered )
				&& recovery.Open( 1, a, 0 ) && recovery.Get( a ).Balance == 110 && cold.Load( 2 ).Balance == 115
				&& cold.Data.Count == before.Count + 1, "restart reconciles exactly one debit " + fault );
		}
	}
}
