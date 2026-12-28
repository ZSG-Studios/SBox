using DarkRPNext;
using K = DarkRPNext.ProfileJournal.CashKinds;
using S = DarkRPNext.ProfileJournal.CashPostStatus;

// Cash and bank in the profile journal (Server 3a0a8cd, 45f3b21, 6ca701e), from Server's scratch probe
// (server-cash-probe.cs, 45 checks), plus the Profiles adapter: GiveCash, wallet notices and closing on an exception.
internal static class CashJournalChecks
{
	internal static void Run( Action<bool, string> check )
	{
		Journal( check );
		Adapter( check );
	}

	static void Journal( Action<bool, string> Check )
	{
		const long T = 1_800_000_000;
		var R = new Func<int, Guid>( i => new Guid( i, 0, 0, new byte[8] ) );

		// Old account: v1 opening + credit, replays to Cash 0, Bank = old balance (implicit migration).
		var disk = new TestJournal();
		disk.Data.Add( "drn_profiles/7/0.json", """{"Version":1,"Account":7,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":500,"Credit":500}""" );
		var p = disk.Load( 7 );
		Check( p.Cash == 0 && p.Balance == 500 && p.Sequence == 0, "old account: cash 0, bank = old balance" );

		// Opening only as first cash row; second opening refused.
		var a = disk.TryPostCash( p, (int)K.Opening, 40, 0, R( 1 ), Guid.Empty, T, out var s );
		Check( s == S.Applied && a.Cash == 40 && a.Balance == 500 && a.Sequence == 1, "opening cash" );
		var again = disk.TryPostCash( a, (int)K.Opening, 40, 0, R( 2 ), Guid.Empty, T, out s );
		Check( again is null && s == S.Refused, "second opening refused" );
		var rep = disk.TryPostCash( a, (int)K.Opening, 40, 0, R( 1 ), Guid.Empty, T, out s );
		Check( rep is null && s == S.Repeated && disk.Data.Count == 2, "same receipt + same content = Repeated, nothing written" );
		disk.TryPostCash( a, (int)K.Opening, 41, 0, R( 1 ), Guid.Empty, T, out s );
		Check( s == S.Refused, "same receipt, other amount = Refused" );

		// Withdraw with fee, deposit with fee.
		var w = disk.TryPostCash( a, (int)K.Withdraw, 100, 5, R( 3 ), Guid.Empty, T + 1, out s );
		Check( s == S.Applied && w.Cash == 140 && w.Balance == 395, "withdraw 100 fee 5: cash +100, bank -105" );
		var d = disk.TryPostCash( w, (int)K.Deposit, 50, 2, R( 4 ), Guid.Empty, T + 2, out s );
		Check( s == S.Applied && d.Cash == 90 && d.Balance == 443, "deposit 50 fee 2: cash -50, bank +48" );
		Check( disk.TryPostCash( d, (int)K.Deposit, 91, 0, R( 5 ), Guid.Empty, T, out s ) is null && s == S.Refused, "deposit more cash than held refused" );
		Check( disk.TryPostCash( d, (int)K.Withdraw, 443, 1, R( 6 ), Guid.Empty, T, out s ) is null && s == S.Refused, "withdraw beyond bank+fee refused" );
		Check( disk.TryPostCash( w, (int)K.Deposit, 1, 0, R( 7 ), Guid.Empty, T, out s ) is null && s == S.Refused, "stale before refused" );

		// Death drop and pickup by reference; same reference twice refused per kind.
		var drop = Guid.NewGuid();
		var dd = disk.TryPostCash( d, (int)K.DeathDrop, 90, 0, R( 8 ), drop, T + 3, out s );
		Check( s == S.Applied && dd.Cash == 0 && dd.Balance == 443, "death drop all cash" );
		var pu = disk.TryPostCash( dd, (int)K.Pickup, 90, 0, R( 9 ), drop, T + 4, out s );
		Check( s == S.Applied && pu.Cash == 90, "pickup own drop" );
		Check( disk.TryPostCash( pu, (int)K.Pickup, 90, 0, R( 10 ), drop, T + 5, out s ) is null && s == S.Refused, "second pickup of same drop refused" );
		Check( disk.TryPostCash( pu, (int)K.Pickup, 5, 0, R( 11 ), Guid.Empty, T, out s ) is null, "pickup without reference refused" );

		// Fresh writer replays the same totals (restart).
		var reboot = new TestJournal();
		foreach ( var (k, v) in disk.Data ) reboot.Data.Add( k, v );
		var back = reboot.Load( 7 );
		Check( back.Cash == 90 && back.Balance == 443 && back.Sequence == pu.Sequence && back.Receipt == pu.Receipt, "restart replays cash and bank" );
		Check( reboot.TryPostCash( back, (int)K.Withdraw, 100, 5, R( 3 ), Guid.Empty, T + 1, out s ) is null && s == S.Repeated, "repeat after restart" );

		// Activity newest first.
		var act = reboot.RecentActivity( 7, 10 );
		Check( act.Count == 6 && act[0].Kind == (int)K.Pickup && act[0].CashDelta == 90 && act[^1].Version == 1 && act[^1].BankDelta == 500
			&& act[2].Kind == (int)K.Deposit && act[2].BankDelta == 48 && act[2].UnixSeconds == T + 2, "activity newest first with deltas and time" );

		// Tampered v5 row rejected on replay.
		var bad = new TestJournal();
		foreach ( var (k, v) in disk.Data ) bad.Data.Add( k, v );
		bad.Data["drn_profiles/7/2.json"] = bad.Data["drn_profiles/7/2.json"].Replace( "\"Cash\":140", "\"Cash\":1400" );
		try { bad.Load( 7 ); Check( false, "tamper accepted" ); } catch ( InvalidOperationException ) { Check( true, "tampered cash row rejected" ); }

		// Transfers (bank) still work beside cash, cash untouched.
		disk.Data.Add( "drn_profiles/8/0.json", """{"Version":1,"Account":8,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":10,"Credit":10}""" );
		var other = disk.Load( 8 );
		static AccountPosition Pos( Profile x ) => new( x.Account, x.Sequence, x.Balance, x.Receipt );
		var cur = disk.Load( 7 );
		Check( disk.TryAppend( Transfer.Plan( Pos( cur ), Pos( other ), 43, R( 20 ) ) ), "bank transfer after cash rows" );
		var after = disk.Load( 7 );
		Check( after.Cash == 90 && after.Balance == 400 && disk.Load( 8 ).Balance == 53, "transfer moves bank only" );
		var act2 = disk.RecentActivity( 7, 1 );
		Check( act2[0].Version == 0 && act2[0].BankDelta == -43 && act2[0].Counterparty == 8, "transfer leg in activity with counterparty" );
		var w2 = disk.TryPostCash( after, (int)K.Withdraw, 10, 0, R( 21 ), Guid.Empty, T + 9, out s );
		Check( s == S.Applied && w2.Cash == 100 && w2.Balance == 390, "cash row after a transfer leg" );
		// Step 2: purchases take cash first, then bank.
		var b1 = disk.TryPurchase( w2, "drn.coffee", 30, 10, R( 30 ) );
		Check( b1 is not null && b1.Cash == 70 && b1.Balance == 390 && b1.Inventory["drn.coffee"] == 1, "cost 30 paid all from cash" );
		Check( disk.Data["drn_profiles/7/" + b1.Sequence + ".json"].Contains( "\"Version\":6" ), "cash purchase writes v6" );
		var b2 = disk.TryPurchase( b1, "drn.coffee", 100, 10, R( 31 ) );
		Check( b2 is not null && b2.Cash == 0 && b2.Balance == 360 && b2.Inventory["drn.coffee"] == 2, "cost 100: 70 cash + 30 bank" );
		var b3 = disk.TryPurchase( b2, "drn.coffee", 10, 10, R( 32 ) );
		Check( b3 is not null && b3.Cash == 0 && b3.Balance == 350 && disk.Data["drn_profiles/7/" + b3.Sequence + ".json"].Contains( "\"Version\":2" ),
			"no cash: unchanged v2 row from bank" );
		Check( disk.TryPurchase( b3, "drn.coffee", 351, 10, R( 33 ) ) is null, "more than cash + bank refused" );
		var w3 = disk.TryPostCash( b3, (int)K.Withdraw, 50, 0, R( 34 ), Guid.Empty, T + 10, out s );
		Check( disk.TryPurchase( w3, "drn.coffee", 350, 10, R( 35 ) ) is not null, "cash + bank exactly covers 350" );
		var final = disk.Load( 7 );
		Check( final.Cash == 0 && final.Balance == 0 && final.Inventory["drn.coffee"] == 4, "drained to zero" );
		var reboot2 = new TestJournal();
		foreach ( var (k, v) in disk.Data ) reboot2.Data.Add( k, v );
		Check( reboot2.Load( 7 ) is { } re && re.Cash == final.Cash && re.Balance == final.Balance && re.Sequence == final.Sequence && re.Inventory["drn.coffee"] == 4, "restart replays purchases with cash" );
		var act3 = reboot2.RecentActivity( 7, 10 );
		Check( act3[0].Version == 6 && act3[0].CashDelta == -50 && act3[0].BankDelta == -300, "v6 activity split" );
		// Forged: a bank-only v2 row while cash was held must be rejected; a v6 with a wrong split too.
		var forge = new TestJournal();
		foreach ( var (k, v) in disk.Data ) forge.Data.Add( k, v );
		var key = "drn_profiles/7/" + b1.Sequence + ".json";
		forge.Data[key] = forge.Data[key].Replace( "\"Debit\":0", "\"Debit\":10" ).Replace( "\"Amount\":30", "\"Amount\":20" ).Replace( "\"Balance\":390", "\"Balance\":380" ).Replace( "\"Cash\":70", "\"Cash\":80" );
		try { forge.Load( 7 ); Check( false, "forged split accepted" ); } catch ( InvalidOperationException ) { Check( true, "v6 with bank share while cash covered it rejected" ); }
		// Step 3: give cash in one v2 transfer intent.
		Check( !disk.Data["drn_transfers/0.json"].Contains( "Cash" ) && disk.Data["drn_transfers/0.json"].StartsWith( "{\"Version\":1," ), "bank intent bytes unchanged (v1, no Cash)" );
		var o = disk.Load( 8 );
		var o2 = disk.TryPostCash( o, (int)K.Withdraw, 20, 0, R( 40 ), Guid.Empty, T + 20, out s );
		Check( s == S.Applied && o2.Cash == 20 && o2.Balance == 33, "account 8 withdraws 20" );
		var me = disk.Load( 7 );
		var files = disk.Data.Count;
		Check( disk.TryGiveCash( o2, me, 21, R( 41 ) ) is null && disk.Data.Count == files, "give more than held: refused, nothing written" );
		var gift = disk.TryGiveCash( o2, me, 15, R( 42 ) );
		Check( gift is not null && gift.Cash && disk.Data.ContainsKey( "drn_transfers/1.json" ) && disk.Data["drn_transfers/1.json"].StartsWith( "{\"Version\":2," ), "give 15 writes a v2 intent" );
		var o3 = disk.Load( 8 ); var me2 = disk.Load( 7 );
		Check( o3.Cash == 5 && o3.Balance == 33 && me2.Cash == 15 && me2.Balance == 0 && me2.Sequence == me.Sequence + 1, "cash moved, bank untouched, sequences advanced" );
		Check( disk.TryGiveCash( o2, me, 1, R( 43 ) ) is null, "stale positions refused" );
		Check( disk.TryGiveCash( o3, me2, 1, R( 42 ) ) is null, "reused receipt refused" );
		var act4 = disk.RecentActivity( 8, 1 ); var act5 = disk.RecentActivity( 7, 1 );
		Check( act4[0] is { Version: 0, Kind: 1, CashDelta: -15, BankDelta: 0, Counterparty: 7 } && act5[0] is { Kind: 1, CashDelta: 15, Counterparty: 8 }, "give in activity" );
		var reboot3 = new TestJournal();
		foreach ( var (k, v) in disk.Data ) reboot3.Data.Add( k, v );
		Check( reboot3.Load( 8 ).Cash == 5 && reboot3.Load( 7 ).Cash == 15, "restart replays the give" );
		// Cash after give still spends.
		var b5 = reboot3.TryPurchase( reboot3.Load( 7 ), "drn.coffee", 15, 10, R( 44 ) );
		Check( b5 is not null && b5.Cash == 0, "received cash buys" );
		// Tampering: inflate the give; flip a v1 intent to cash; put Cash on a v1.
		void Bad( string name, Func<string, string> edit, string file )
		{
			var j = new TestJournal();
			foreach ( var (k, v) in disk.Data ) j.Data.Add( k, v );
			j.Data[file] = edit( j.Data[file] );
			try { j.Load( 7 ); j.Load( 8 ); Check( false, name ); } catch ( InvalidOperationException ) { Check( true, name ); }
		}
		Bad( "inflated give rejected", t => t.Replace( "\"Delta\":-15", "\"Delta\":-50" ).Replace( "\"Delta\":15", "\"Delta\":50" ), "drn_transfers/1.json" );
		Bad( "v2 relabelled v1 rejected", t => t.Replace( "{\"Version\":2,", "{\"Version\":1," ), "drn_transfers/1.json" );
		Bad( "Cash on a v1 intent rejected", t => t.Replace( "\"Delta\":-43,", "\"Delta\":-43,\"Cash\":false," ), "drn_transfers/0.json" );
		// A forged give larger than held cash (positions valid) fails on replay.
	}

	// Profiles : IBankLedger for gifts: both ready instances, one all-or-nothing intent, a wallet notice for each side.
	static void Adapter( Action<bool, string> check )
	{
		var store = new TestJournal();
		var players = new Profiles( store );
		IBankLedger ledger = players;
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var c = Guid.NewGuid();
		players.Open( 11, a, 200 );
		players.Open( 12, b, 0 );
		players.Open( 13, c, 0 );
		check( ledger.PostCash( a, players.Get( a ), new CashMove( CashMoveKind.Withdraw, 80, 0, Guid.NewGuid(), Guid.Empty ) ) == BankPostResult.Applied
			&& players.WalletNotices.Count( x => x.Session == a && x.Account == 11 ) == 1, "a cash row sends one wallet notice to its owner" );
		players.WalletNotices.Clear();
		var rows = store.Data.Count;
		BankPostResult Give( Guid from, Profile fromBefore, Guid to, Profile toBefore, int amount, Guid receipt = default ) =>
			ledger.GiveCash( from, fromBefore, to, toBefore, amount, receipt == Guid.Empty ? Guid.NewGuid() : receipt );
		var aBefore = players.Get( a );
		var bBefore = players.Get( b );
		check( Give( a, aBefore, b, bBefore, 81 ) == BankPostResult.Refused && Give( a, aBefore, b, bBefore, 0 ) == BankPostResult.Refused
			&& Give( a, aBefore, b, bBefore, -5 ) == BankPostResult.Refused && Give( a, aBefore, a, aBefore, 10 ) == BankPostResult.Refused
			&& Give( a, aBefore, b, players.Get( c ), 10 ) == BankPostResult.Refused && Give( Guid.Empty, aBefore, b, bBefore, 10 ) == BankPostResult.Refused
			&& Give( a, null, b, bBefore, 10 ) == BankPostResult.Refused && store.Data.Count == rows && players.WalletNotices.Count == 0,
			"refused gifts (more than carried, zero, negative, to self, a profile that is not the recipient's, no sender): nothing written, no notice" );
		var receipt = Guid.NewGuid();
		check( Give( a, aBefore, b, bBefore, 30, receipt ) == BankPostResult.Applied && players.Get( a ) is { Cash: 50, Balance: 120 }
			&& players.Get( b ) is { Cash: 30, Balance: 0 } && players.WalletNotices.Count == 2
			&& players.WalletNotices.Contains( (a, 11) ) && players.WalletNotices.Contains( (b, 12) ),
			"a gift moves cash only, updates both ready profiles and notifies both wallets" );
		check( Give( a, aBefore, b, bBefore, 1 ) == BankPostResult.Refused && Give( a, players.Get( a ), b, players.Get( b ), 1, receipt ) == BankPostResult.Refused,
			"stale profiles and a reused receipt are refused" );
		var activity = ledger.RecentActivity( b, 1 );
		check( activity.Count == 1 && activity[0].CashDelta == 30 && activity[0].BankDelta == 0 && activity[0].Counterparty == 11,
			"the recipient's activity shows the gift's cash and the giver" );

		var count = store.Data.Count;
		store.WriteOverride = ( path, json ) => { store.Data.Add( path, json ); throw new IOException( "lost reply" ); };
		var threw = false;
		try { Give( a, players.Get( a ), b, players.Get( b ), 5 ); }
		catch ( IOException ) { threw = true; }
		store.WriteOverride = null;
		check( threw && players.Get( a ) is null && players.Get( b ) is null, "a gift whose write reply is lost closes both sessions" );
		var a2 = Guid.NewGuid();
		var b2 = Guid.NewGuid();
		players.Open( 11, a2, 0 );
		players.Open( 12, b2, 0 );
		var moved = store.Data.Count > count;
		check( players.Get( a2 ).Cash + players.Get( b2 ).Cash == 80 && players.Get( a2 ).Cash == (moved ? 45 : 50),
			"after reloading, the interrupted gift is on both sides or neither, and no cash is made or lost" );
	}
}

namespace DarkRPNext
{
	// Gameplay does not compile the HUD's NotifyWallet body (Economy/Server/Hud); this one records each notice.
	internal sealed partial class Profiles
	{
		internal readonly List<(Guid Session, long Account)> WalletNotices = new();
		partial void NotifyWallet( Guid id, long account ) => WalletNotices.Add( (id, account) );
	}
}
