using System.Text.Json;
using DarkRPNext;
using DarkRPNext.Api;

static partial class JournalBenchmark
{
	internal static void CheckAdmission( Action<bool,string> check )
	{
		foreach ( var ring in new[] { true, false } )
		{
			var disk = new Storage();
			var members = Enumerable.Range( 1, 64 ).Select( i => (Account:(long)i, Session:Guid.NewGuid()) ).ToArray();
			var positions = members.Select( m => disk.Credit( m.Account, 0, 500, 500 ) ).ToArray();
			foreach ( var m in members )
				for ( int n = 1; n <= 32; n++ )
					positions[m.Account - 1] = disk.Credit( m.Account, n, 500 + n * 2, 2 );

			var receipts = new Guid[64];
			var transfers = disk.Data["drn_transfers"] = new();
			for ( int i = 0; i < 1024; i++ )
			{
				int from = i % 64, to = ring ? (from + 1) % 64 : from ^ 1;
				var receipt = receipts[from] = receipts[to] = Guid.NewGuid();
				var pair = Transfer.Plan( positions[from], positions[to], 1, receipt );
				transfers.Add( $"{i}.json", JsonSerializer.Serialize( new { Version = 1, Index = i, Pair = pair } ) );
				positions[from] = pair.Debit.After;
				positions[to] = pair.Credit.After;
			}

			var sessions = new Profiles( disk );
			var first = members[0];
			bool Empty() => members.All( m => sessions.Get( m.Session ) == null );
			// D-78 (4c48a3c): a cold replay reads every row once; rows verified this session are trusted afterwards, so a warm
			// reopen reads nothing. The rolling verifier re-reads them. D-78 step 4 (facf3ac): a warm reopen lists nothing either
			// (the writer's own name sets; the host lists one folder a second). A fresh journal lists all 65 folders once; after a
			// refused attempt some may already be known.
			void Reopen( bool cold = false, bool partly = false, bool fresh = false )
			{
				disk.Reads = disk.Listings = 0;
				check( sessions.TryOpenExisting( members ) && (partly ? disk.Reads <= 3136 : disk.Reads == (cold ? 3136 : 0))
					&& (fresh ? disk.Listings == 65 : cold || partly ? disk.Listings <= 65 : disk.Listings == 0)
					&& members.All( m => sessions.Get( m.Session ) is { Balance:564, Sequence:64, Job:JobId.Citizen } p
						&& p.Account == m.Account && p.Receipt == receipts[m.Account - 1] ),
					$"exact one-pass batch replay ring={ring} cold={cold}" );
				foreach ( var m in members ) sessions.Close( m.Account, m.Session );
			}
			check( !sessions.TryOpenExisting( null ) && !sessions.TryOpenExisting( [] )
				&& !sessions.TryOpenExisting( [(0,first.Session)] ) && !sessions.TryOpenExisting( [(1,Guid.Empty)] )
				&& !sessions.TryOpenExisting( [first,(1,Guid.NewGuid())] )
				&& !sessions.TryOpenExisting( [first,(2,first.Session)] )
				&& !sessions.TryOpenExisting( [..members,(65,Guid.NewGuid())] ) && disk.Reads == 0,
				"invalid batch rejected before replay" );
			check( sessions.TryRestoreProperty( 1, Guid.NewGuid(), out var block ) && !sessions.TryOpenExisting( members )
				&& sessions.TryReleaseProperty( block ) && !sessions.TryOpenExisting( [first,(65,Guid.NewGuid())] )
				&& Empty() && !disk.Data.ContainsKey( "drn_profiles/65" ), "blocked or missing member cannot publish or create" );
			Reopen( partly: true ); // the blocked attempt above may already have replayed some rows
			Reopen();
			disk.Credit( 66, 0, 77, 77 );
			var peer = Guid.NewGuid();
			check( sessions.Open( 66, peer, 0 ) && !sessions.TryOpenExisting( [(66,Guid.NewGuid())] )
				&& !sessions.TryOpenExisting( [(1,peer)] ), "existing account or session refuses admission" );
			sessions.Close( 66, peer );
			// A warm batch reads and lists nothing (D-78 step 4), so the listing fault points (1, the middle, the last of 65) are
			// on a fresh journal.
			foreach ( var at in new[] { 1, 33, 65 } )
			foreach ( var fail in new[] { false, true } )
			{
				sessions = new Profiles( disk = new Storage( disk ) );
				disk.Listings = 0;
				var reached = false;
				disk.OnList = n =>
				{
					if ( n != at ) return;
					reached = true;
					check( Empty() && !sessions.TryOpenExisting( [first] )
						&& !sessions.Open( 65, Guid.NewGuid(), 0 ), "a fresh batch remains private and exclusive during listing" );
					if ( fail ) throw new IOException( "batch list" );
					sessions.Close( first.Account, first.Session );
				};
				var refused = false;
				try { refused = !sessions.TryOpenExisting( members ) && !fail; }
				catch ( IOException e ) when ( fail && e.Message == "batch list" ) { refused = true; }
				finally { disk.OnList = null; }
				check( reached && refused && Empty(), $"no partial publication after listing {at}, fault={fail}" );
				Reopen( partly: true );
				Reopen();
			}
			// A cold batch still reads every row once: fault at the first, a middle and the last read.
			foreach ( var at in new[] { 1, 1500, 3136 } )
			foreach ( var fail in new[] { false, true } )
			{
				sessions = new Profiles( disk = new Storage( disk ) );
				disk.Reads = 0;
				var reached = false;
				disk.OnRead = n =>
				{
					if ( n != at ) return;
					reached = true;
					check( Empty() && !sessions.TryOpenExisting( [first] )
						&& !sessions.Open( 65, Guid.NewGuid(), 0 ), "cold batch remains private and exclusive during read" );
					if ( fail ) throw new IOException( "batch read" );
					sessions.Close( first.Account, first.Session );
				};
				var refused = false;
				try { refused = !sessions.TryOpenExisting( members ) && !fail; }
				catch ( IOException e ) when ( fail && e.Message == "batch read" ) { refused = true; }
				finally { disk.OnRead = null; }
				check( reached && refused && Empty(), $"no partial publication after read {at}, fault={fail}" );
				Reopen( partly: true );
			}
			foreach ( var (folder,file) in new[] { ("drn_transfers","512.json"), ("drn_profiles/33","16.json") } )
			{
				var rows = disk.Data[folder];
				var original = rows[file];
				rows[file] = original.Replace( "\"Version\":1", "\"Version\":9" );
				check( rows[file] != original && rows[file].Length == original.Length, "same-length admission damage" );
				// Warm: trusted until the rolling verifier finds the change; then the journal fails closed.
				var steps = 0;
				while ( disk.VerifyRolling( VerifyBudget ) && ++steps <= Lap( 3136 ) ) { }
				check( disk.JournalTampered && steps <= Lap( 3136 ), $"rolling verifier finds damaged {folder}/{file} within one lap" );
				for ( var attempt = 0; attempt < 2; attempt++ )
				{
					if ( attempt == 1 ) sessions = new Profiles( disk = new Storage( disk ) );
					try { sessions.TryOpenExisting( members ); throw new Exception( "accepted corrupt batch" ); }
					catch ( InvalidOperationException ) { check( Empty(), "corrupt batch exposes no session" ); }
				}
				rows[file] = original;
				Reopen( cold: true );
			}
			sessions = new Profiles( disk = new Storage( disk ) );
			Reopen( cold: true, fresh: true );
			check( disk.Data.Values.Sum( rows => rows.Count ) == 3137, "admission never appends rows" );
		}
	}
}
