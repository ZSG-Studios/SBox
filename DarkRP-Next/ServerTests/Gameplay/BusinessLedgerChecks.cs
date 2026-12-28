// Server v2 (f8300e3): business entries (transfer intent v3) on the profile journal, Profiles as IBusinessLedger, and
// bank transfer intent v4 (fee and time). Engine-free; written by Server v2, made permanent by QA.
using DarkRPNext;
using S = DarkRPNext.ProfileJournal.BusinessPostStatus;
using P = DarkRPNext.ProfileJournal.BusinessPlayer;

internal static class BusinessLedgerChecks
{
	internal static void Run( Action<bool, string> Check )
	{
		void Throws( Action action, string name )
		{
			try { action(); }
			catch ( Exception e ) when ( e is InvalidOperationException or IOException ) { Check( true, name ); return; }
			Check( false, name + " (no throw)" );
		}
		const long T = 1_800_000_000;
		static Guid R( int i ) => new( i, 0, 0, new byte[8] );
		const long Treasury = 1, Shop = 1000;
		
		var disk = new TestJournal();
		disk.Data.Add( "drn_profiles/7/0.json", """{"Version":1,"Account":7,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":500,"Credit":500}""" );
		disk.Data.Add( "drn_profiles/8/0.json", """{"Version":1,"Account":8,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":100,"Credit":100}""" );
		var buyer = disk.TryPostCash( disk.Load( 7 ), (int)ProfileJournal.CashKinds.Opening, 40, 0, R( 90 ), Guid.Empty, T, out _ );
		var seller = disk.Load( 8 );
		Check( buyer.Cash == 40 && buyer.Balance == 500, "setup: buyer 40 cash, 500 bank" );
		
		// Opening: Outside -> treasury, no players.
		var opening = disk.TryPostBusiness( R( 1 ), 10, "", 0, T, Array.Empty<P>(), new[] { (Treasury, 1000) }, -1000, out var s );
		Check( s == S.Applied && opening is not null && disk.BusinessBalance( Treasury ) == 1000, "opening funds the treasury" );
		Check( disk.Data.ContainsKey( "drn_transfers/0.json" ) && disk.Data["drn_transfers/0.json"].Contains( "\"Version\":3" ), "entry is transfer intent v3" );
		Check( disk.BusinessBalance( Shop ) == 0, "unknown business account reads 0" );
		
		// Sale: buyer pays 40 cash + 60 bank; treasury tax 10, seller cut 20, business 70.
		var sale = disk.TryPostBusiness( R( 2 ), 1, "store.gun_1", 7, T + 1,
			new[] { new P( buyer, -60, -40 ), new P( seller, 20, 0 ) }, new[] { (Treasury, 10), (Shop, 70) }, 0, out s );
		Check( s == S.Applied && sale.Players.Length == 2 && sale.Accounts.Length == 2, "sale applied" );
		var b2 = disk.Load( 7 );
		var s2 = disk.Load( 8 );
		Check( b2.Cash == 0 && b2.Balance == 440 && b2.Sequence == buyer.Sequence + 1 && b2.Receipt == R( 2 ), "buyer: cash 0, bank 440, one step" );
		Check( s2.Balance == 120 && s2.Cash == 0 && s2.Sequence == 1, "seller: +20 bank, one step" );
		Check( disk.BusinessBalance( Treasury ) == 1010 && disk.BusinessBalance( Shop ) == 70, "treasury 1010, business 70" );
		
		// Exactly once.
		var files = disk.Data.Count;
		disk.TryPostBusiness( R( 2 ), 1, "store.gun_1", 7, T + 99,
			new[] { new P( b2, -60, -40 ), new P( s2, 20, 0 ) }, new[] { (Shop, 70), (Treasury, 10) }, 0, out s );
		Check( s == S.Repeated && disk.Data.Count == files, "same receipt + same request (time ignored) = Repeated, nothing written" );
		disk.TryPostBusiness( R( 2 ), 1, "store.gun_1", 7, T, new[] { new P( b2, -61, -40 ), new P( s2, 21, 0 ) }, new[] { (Treasury, 10), (Shop, 70) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files, "same receipt, other legs = Refused" );
		disk.TryPostBusiness( R( 2 ), 1, "store.gun_1", 7, T, new[] { new P( b2, -70, -30 ), new P( s2, 20, 0 ) }, new[] { (Treasury, 10), (Shop, 70) }, 0, out s );
		Check( s == S.Repeated && disk.Data.Count == files, "same receipt, same net per player, other cash/bank split = Repeated" );
		disk.TryPostBusiness( R( 90 ), 4, "store.gun_1", 0, T, new[] { new P( s2, 5, 0 ) }, new[] { (Shop, -5) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files, "receipt of a profile row = Refused" );
		
		// Refusals write nothing.
		disk.TryPostBusiness( R( 3 ), 4, "store.gun_1", 0, T, new[] { new P( s2, 71, 0 ) }, new[] { (Shop, -71) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files && disk.BusinessBalance( Shop ) == 70, "wage beyond the business balance refused" );
		disk.TryPostBusiness( R( 4 ), 1, "store.gun_1", 7, T, new[] { new P( b2, 0, -1 ) }, new[] { (Shop, 1) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files, "buyer cash below 0 refused" );
		disk.TryPostBusiness( R( 5 ), 1, "store.gun_1", 7, T, new[] { new P( buyer, -1, 0 ) }, new[] { (Shop, 1) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files, "stale buyer position refused" );
		disk.TryPostBusiness( R( 6 ), 1, "store.gun_1", 7, T, new[] { new P( b2, -10, 0 ) }, new[] { (Shop, 9) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files, "unbalanced entry refused" );
		disk.TryPostBusiness( R( 7 ), 9, "store.gun_1", 0, T, Array.Empty<P>(), new[] { (Shop, -1) }, 0, out s );
		Check( s == S.Refused && disk.Data.Count == files, "single-leg entry refused" );
		disk.TryPostBusiness( R( 8 ), 1, "Store.Gun", 0, T, new[] { new P( b2, -1, 0 ) }, new[] { (Shop, 1) }, 0, out s );
		Check( s == S.Refused, "invalid business id refused" );
		
		// Wholesale (business -> Outside) and a bank transfer still work after business entries.
		var wholesale = disk.TryPostBusiness( R( 9 ), 9, "store.gun_1", 8, T + 2, Array.Empty<P>(), new[] { (Shop, -30) }, 30, out s );
		Check( s == S.Applied && disk.BusinessBalance( Shop ) == 40, "wholesale leaves the economy" );
		var pair = Transfer.Plan( new( 7, b2.Sequence, b2.Balance, b2.Receipt ), new( 8, s2.Sequence, s2.Balance, s2.Receipt ), 15, R( 10 ) );
		Check( disk.TryAppend( pair ), "bank transfer after business entries" );
		
		// Restart: everything replays from storage.
		var again = new TestJournal();
		foreach ( var (path, json) in disk.Data ) again.Data.Add( path, json );
		var b3 = again.Load( 7 );
		var s3 = again.Load( 8 );
		Check( b3.Balance == 425 && b3.Cash == 0 && s3.Balance == 135, "restart: profiles replay through v3 legs" );
		Check( again.BusinessBalance( Treasury ) == 1010 && again.BusinessBalance( Shop ) == 40, "restart: business balances replay" );
		var recent = again.BusinessRecent( Shop, 10 );
		Check( recent.Count == 2 && recent[0].Receipt == R( 9 ) && recent[0].Delta == -30 && recent[1].Delta == 70 && recent[1].Actor == 7, "business history newest first" );
		var activity = again.RecentActivity( 7, 10 );
		Check( activity.Any( a => a.Version == 7 && a.Kind == 1 && a.CashDelta == -40 && a.BankDelta == -60 && a.UnixSeconds == T + 1 ), "player activity: version 7 sale row" );
		Check( activity.Any( a => a.Version == 0 && a.BankDelta == -15 && a.Counterparty == 8 ), "player activity: transfer row still has its counterparty" );
		again.TryPostBusiness( R( 2 ), 1, "store.gun_1", 7, T, new[] { new P( b3, -60, -40 ), new P( s3, 20, 0 ) }, new[] { (Treasury, 10), (Shop, 70) }, 0, out s );
		Check( s == S.Repeated, "restart: repeated receipt still Repeated" );
		
		// Tampering fails closed.
		void Tampered( Func<string, string> edit, string name )
		{
			var bad = new TestJournal();
			foreach ( var (path, json) in disk.Data ) bad.Data.Add( path, path == "drn_transfers/1.json" ? edit( json ) : json );
			Throws( () => bad.Load( 7 ), name );
		}
		Tampered( j => j.Replace( "\"Delta\":70", "\"Delta\":71" ), "edited business delta" );
		Tampered( j => j.Replace( "\"Outside\":0", "\"Outside\":0,\"Extra\":1" ), "unknown field" );
		Tampered( j => j.Replace( "\"Version\":3", "\"Version\":1" ), "v3 entry relabelled v1" );
		var chain = new TestJournal();
		foreach ( var (path, json) in disk.Data ) chain.Data.Add( path, path == "drn_transfers/0.json" ? json.Replace( "1000", "999" ).Replace( "-999", "-999" ) : json );
		Throws( () => chain.Load( 7 ), "broken business balance chain" );
		
		// Profiles adapter: ready sessions, wallet, exactly once.
		var store = new TestJournal();
		foreach ( var (path, json) in disk.Data ) store.Data.Add( path, json );
		var profiles = new Profiles( store );
		var buyerSession = Guid.NewGuid();
		Check( profiles.Open( 7, buyerSession, 0 ), "adapter: buyer session open" );
		IBusinessLedger ledger = profiles;
		var entry = new BusinessEntry( R( 20 ), BusinessEntryKind.Sale,
			new[] { new BusinessLeg( BusinessLegKind.PlayerBank, 7, -25 ), new BusinessLeg( BusinessLegKind.Business, Shop, 25 ) }, "store.gun_1", 7, T + 5 );
		Check( ledger.Post( entry ) == BankPostResult.Applied, "adapter: sale applied" );
		Check( profiles.Get( buyerSession ).Balance == 400 && profiles.Get( buyerSession ).Receipt == R( 20 ), "adapter: ready profile updated" );
		Check( ledger.Balance( Shop ) == 65, "adapter: business balance" );
		Check( ledger.Post( entry ) == BankPostResult.Repeated, "adapter: same entry Repeated" );
		Check( ledger.Post( entry with { Legs = new[] { new BusinessLeg( BusinessLegKind.PlayerBank, 7, -26 ), new BusinessLeg( BusinessLegKind.Business, Shop, 26 ) } } ) == BankPostResult.Refused,
			"adapter: same receipt other legs Refused" );
		var offline = new BusinessEntry( R( 21 ), BusinessEntryKind.Wage,
			new[] { new BusinessLeg( BusinessLegKind.Business, Shop, -5 ), new BusinessLeg( BusinessLegKind.PlayerBank, 8, 5 ) }, "store.gun_1", 0, T + 6 );
		Check( ledger.Post( offline ) == BankPostResult.Refused, "adapter: player leg without a ready profile refused" );
		Check( ledger.Balance( 999 ) is null && ledger.Balance( 76561197960265728 ) is null, "adapter: non-business account numbers read null" );
		var rows = ledger.Recent( Shop, 2 );
		Check( rows.Count == 2 && rows[0].Receipt == R( 20 ) && rows[0].Kind == BusinessEntryKind.Sale, "adapter: recent rows" );
		var cashSale = new BusinessEntry( R( 22 ), BusinessEntryKind.Sale,
			new[] { new BusinessLeg( BusinessLegKind.PlayerCash, 7, -1 ), new BusinessLeg( BusinessLegKind.Business, Shop, 1 ) }, "store.gun_1", 7, T + 7 );
		Check( ledger.Post( cashSale ) == BankPostResult.Refused, "adapter: cash leg beyond held cash refused" );
		var opposite = new BusinessEntry( R( 23 ), BusinessEntryKind.Sale,
			new[] { new BusinessLeg( BusinessLegKind.PlayerCash, 7, 0 ), new BusinessLeg( BusinessLegKind.PlayerBank, 7, -3 ), new BusinessLeg( BusinessLegKind.PlayerCash, 7, 1 ), new BusinessLeg( BusinessLegKind.Business, Shop, 2 ) }, "store.gun_1", 7, T + 8 );
		Check( ledger.Post( opposite ) == BankPostResult.Refused, "adapter: opposite-sign cash and bank legs for one player refused" );

		// Banking a4f5e11 (donations) and 39ce2ed (BankCharge -> PayFee): a Donation (entry 15) or a city Fee (entry 13) is one
		// entry, exactly once per receipt, and all or nothing.
		var shopBefore = ledger.Balance( Shop );
		var donation = new BusinessEntry( R( 24 ), BusinessEntryKind.Donation,
			new[] { new BusinessLeg( BusinessLegKind.PlayerBank, 7, -10 ), new BusinessLeg( BusinessLegKind.Business, Shop, 10 ) }, "store.gun_1", 7, T + 8 );
		Check( ledger.Post( donation ) == BankPostResult.Applied && ledger.Post( donation ) == BankPostResult.Repeated
			&& ledger.Balance( Shop ) == shopBefore + 10 && profiles.Get( buyerSession ).Balance == 390, "donation: one entry, exactly once per receipt" );
		var treasuryBefore = ledger.Balance( Treasury );
		var fee = new BusinessEntry( R( 25 ), BusinessEntryKind.Fee,
			new[] { new BusinessLeg( BusinessLegKind.PlayerBank, 7, -5 ), new BusinessLeg( BusinessLegKind.Business, Treasury, 5 ) }, "", 7, T + 9 );
		Check( ledger.Post( fee ) == BankPostResult.Applied && ledger.Post( fee ) == BankPostResult.Repeated
			&& ledger.Balance( Treasury ) == treasuryBefore + 5 && profiles.Get( buyerSession ).Balance == 385, "city fee: charged once per receipt" );
		var unaffordable = new BusinessEntry( R( 26 ), BusinessEntryKind.Fee,
			new[] { new BusinessLeg( BusinessLegKind.PlayerCash, 7, -1_000_000 ), new BusinessLeg( BusinessLegKind.Business, Treasury, 1_000_000 ) }, "", 7, T + 10 );
		Check( ledger.Post( unaffordable ) == BankPostResult.Refused && ledger.Balance( Treasury ) == treasuryBefore + 5
			&& profiles.Get( buyerSession ).Balance == 385, "a charge the player cannot cover moves nothing" );

		// Bank transfer intent v4: fee on top of the amount, time stamped; v1 unchanged without them.
		var v4 = new TestJournal();
		foreach ( var (path, json) in again.Data ) v4.Data.Add( path, json );
		var from = v4.Load( 7 );
		var to = v4.Load( 8 );
		var count = v4.Data.Count;
		Check( Transfer.Plan( new( 7, from.Sequence, from.Balance, from.Receipt ), new( 8, to.Sequence, to.Balance, to.Receipt ), from.Balance, R( 30 ), 1 ) is null, "v4: amount + fee beyond the bank refused" );
		var feePair = Transfer.Plan( new( 7, from.Sequence, from.Balance, from.Receipt ), new( 8, to.Sequence, to.Balance, to.Receipt ), 100, R( 30 ), 5, T + 9 );
		Check( feePair is not null && feePair.Debit.Delta == -105 && feePair.Credit.Delta == 100 && feePair.Valid, "v4: sender pays amount + fee" );
		Check( v4.TryAppend( feePair ), "v4: appended" );
		var written = v4.Data.Where( d => d.Key.StartsWith( "drn_transfers/" ) && !again.Data.ContainsKey( d.Key ) ).Select( d => d.Value ).Single();
		Check( written.Contains( "\"Version\":4" ) && written.Contains( "\"Fee\":5" ) && written.Contains( "\"Time\":" + (T + 9) ), "v4: intent version 4 with Fee and Time" );
		var v4again = new TestJournal();
		foreach ( var (path, json) in v4.Data ) v4again.Data.Add( path, json );
		Check( v4again.Load( 7 ).Balance == from.Balance - 105 && v4again.Load( 8 ).Balance == to.Balance + 100, "v4: restart replays fee and amount" );
		var sent = v4again.RecentActivity( 7, 3 );
		Check( sent[0].Version == 0 && sent[0].BankDelta == -105 && sent[0].Counterparty == 8 && sent[0].UnixSeconds == T + 9, "v4: sender activity row has its time" );
		void TamperV4( Func<string, string> edit, string name )
		{
			var bad = new TestJournal();
			foreach ( var (path, json) in v4.Data ) bad.Data.Add( path, json == written ? edit( json ) : json );
			Throws( () => bad.Load( 7 ), name );
		}
		TamperV4( j => j.Replace( "\"Fee\":5", "\"Fee\":4" ), "v4: edited fee fails closed" );
		TamperV4( j => j.Replace( "\"Version\":4", "\"Version\":1" ), "v4: relabelled v1 fails closed" );
		var plain = Transfer.Plan( new( 8, to.Sequence, to.Balance, to.Receipt ), new( 7, from.Sequence, from.Balance, from.Receipt ), 1, R( 31 ) );
		Check( plain is not null && !plain.Stamped && System.Text.Json.JsonSerializer.Serialize( plain ).Contains( "Fee" ) == false, "v1 pair writes no Fee or Time" );
		
	}
}
