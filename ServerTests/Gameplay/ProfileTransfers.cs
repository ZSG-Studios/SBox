using DarkRPNext;
using DarkRPNext.Api;

static class ProfileTransfers
{
	internal static void Run( Action<bool, string> check )
	{
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var receipt = Guid.NewGuid();
		var journal = new TestJournal();
		var sessions = new Profiles( journal );
		check( sessions.Open( 1, a, 500 ) && sessions.Open( 2, b, 200 ), "transfer participants" );
		check( !sessions.TryTransfer( a, a, 5, receipt ) && !sessions.TryTransfer( a, Guid.NewGuid(), 5, receipt )
			&& !sessions.TryTransfer( a, b, 501, receipt ) && journal.Data.Count == 2, "rejected requests write nothing" );

		var citizen = sessions.Get( a );
		var courier = citizen with { Job = JobId.Courier };
		var earned = Rewards.Credit( courier, 75, Guid.NewGuid() );
		check( sessions.Commit( a, citizen, courier ) && sessions.Commit( a, courier, earned ), "earning before transfer" );
		journal.WriteOverride = ( path, text ) =>
		{
			check( sessions.Get( a ) == earned && sessions.Get( b ).Balance == 200, "old balances during write" );
			check( !sessions.TryTransfer( b, a, 5, Guid.NewGuid() )
				&& !sessions.Commit( a, earned, Rewards.Credit( earned, 10, Guid.NewGuid() ) ), "nested writers excluded" );
			journal.Data.Add( path, text );
		};
		check( sessions.TryTransfer( a, b, 125, receipt ) && journal.Data.Count == 4, "one durable pair" );
		journal.WriteOverride = null;
		var paid = sessions.Get( a );
		check( paid is { Balance: 450, Sequence: 2, Job: JobId.Courier }
			&& sessions.Get( b ) is { Balance: 325, Sequence: 1 }, "live balances and temporary job" );
		check( !sessions.Commit( a, earned, Rewards.Credit( earned, 20, Guid.NewGuid() ) ), "stale credit rejected" );
		check( sessions.Commit( a, paid, Rewards.Credit( paid, 75, Guid.NewGuid() ) ), "earning after transfer" );
		check( sessions.TryTransfer( b, a, 50, Guid.NewGuid() ), "reverse direction" );
		var restarted = new Profiles( journal );
		check( restarted.Open( 2, b, 0 ) && restarted.Open( 1, a, 0 )
			&& restarted.Get( a ) is { Balance: 575, Job: JobId.Citizen } && restarted.Get( b ).Balance == 275, "mixed history restart" );
		check( !restarted.TryTransfer( a, b, 125, receipt ) && !restarted.TryTransfer( b, a, 100, receipt )
			&& journal.Data.Count == 6, "old receipt rejected after intervening actions" );

		journal.WriteOverride = ( path, text ) =>
		{
			restarted.Close( 2, b );
			check( !restarted.Open( 2, Guid.NewGuid(), 999 ), "reconnect during write blocked" );
			journal.Data.Add( path, text );
		};
		check( restarted.TryTransfer( a, b, 30, Guid.NewGuid() ) && restarted.Get( b ) is null
			&& restarted.Get( a ).Balance == 545, "disconnected recipient stays closed" );
		check( restarted.Open( 2, b, 0 ) && restarted.Get( b ).Balance == 305, "recipient sees durable credit" );

		var interrupted = Guid.NewGuid();
		journal.WriteOverride = ( path, text ) => { journal.Data.Add( path, text ); throw new IOException(); };
		try { restarted.TryTransfer( b, a, 5, interrupted ); throw new Exception( "lost reply accepted" ); }
		catch ( IOException ) { check( restarted.Get( a ) is null && restarted.Get( b ) is null, "ambiguous pair evicts both" ); }
		journal.WriteOverride = null;
		check( restarted.Open( 1, a, 0 ) && restarted.Open( 2, b, 0 ) && restarted.Get( a ).Balance == 550
			&& restarted.Get( b ).Balance == 300 && !restarted.TryTransfer( b, a, 5, interrupted ), "completed transfer recovered once" );

		check( restarted.Open( 3, Guid.NewGuid(), 77 ), "independent profile" );
		var before = journal.Data["drn_profiles/2/0.json"];
		journal.Data["drn_profiles/2/0.json"] = before.Replace( "200", "201" );
		// D-78 (4c48a3c): rows verified this session are trusted on warm loads; the rolling verifier re-reads them and, once it
		// finds the change, every replay fails closed until restart. A cold journal (a restart) still validates everything.
		var steps = 0;
		while ( journal.VerifyRolling( 32 ) && ++steps <= 64 ) { }
		check( journal.JournalTampered && steps <= 64, "rolling verifier finds the changed recipient row" );
		foreach ( var account in new long[] { 1, 3 } )
		{
			try { journal.Load( account ); throw new Exception( "tampered journal served account " + account ); }
			catch ( InvalidOperationException ) { check( true, "tampered journal refuses every load until restart, account " + account ); }
		}
		TestJournal Cold()
		{
			var copy = new TestJournal();
			foreach ( var (path, text) in journal.Data ) copy.Data[path] = text;
			return copy;
		}
		try { Cold().Load( 1 ); throw new Exception( "missing peer validation" ); }
		catch ( InvalidOperationException ) { check( true, "inconsistent recipient blocks sender on a cold load" ); }
		check( Cold().Load( 3 ).Balance == 77, "unrelated profile remains available after restart" );
		journal.Data["drn_profiles/2/0.json"] = before;
		journal.Data["drn_profiles/1/2.json"] = before;
		try { Cold().Load( 2 ); throw new Exception( "ambiguous slot" ); }
		catch ( InvalidOperationException ) { check( true, "credit and transfer cannot share sequence" ); }

		// Exercise create-new, close, reopen and recovery with actual isolated OS files.
		var root = Directory.CreateTempSubdirectory( "drn-gameplay-" );
		try
		{
			var disk = new Profiles( new DiskJournal( root.FullName ) );
			check( disk.Open( 1, a, 500 ) && disk.Open( 2, b, 0 ) && disk.TryTransfer( a, b, 500, receipt ), "disk commit" );
			var reopened = new DiskJournal( root.FullName );
			check( reopened.Load( 2 ).Balance == 500 && reopened.Load( 1 ).Balance == 0, "disk recovery" );
			File.WriteAllText( Path.Combine( root.FullName, "drn_transfers", "1.json" ), "{" );
			// D-78 step 4 (facf3ac): the warm journal reads its own name set, so the listing check finds the new file first.
			var listChecks = 0;
			while ( reopened.VerifyListing() && ++listChecks <= 8 ) { }
			check( reopened.JournalTampered && listChecks <= 8, "the folder-listing check finds an intent written from outside" );
			foreach ( var opened in new[] { reopened, new DiskJournal( root.FullName ) } )
			foreach ( var account in new[] { 1, 2 } )
			{
				try { opened.Load( account ); throw new Exception( "partial intent accepted" ); }
				catch ( InvalidOperationException ) { check( true, "partial intent blocks account " + account + (opened == reopened ? " warm" : " after restart") ); }
			}
		}
		finally { root.Delete( true ); }
	}

	internal sealed class DiskJournal( string root ) : ProfileJournal
	{
		protected override IEnumerable<string> Files( string directory )
		{
			var folder = Path.Combine( root, directory );
			return Directory.Exists( folder ) ? Directory.GetFiles( folder, "*.json" ).Select( Path.GetFileName ) : [];
		}

		protected override string Read( string path ) => File.ReadAllText( Path.Combine( root, path ) );
		protected override void Create( string path, byte[] bytes )
		{
			var file = Path.Combine( root, path );
			Directory.CreateDirectory( Path.GetDirectoryName( file ) );
			using var output = File.Open( file, FileMode.CreateNew );
			output.Write( bytes );
			output.Flush( true );
		}
	}
}
