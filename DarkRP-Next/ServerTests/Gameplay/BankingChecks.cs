using DarkRPNext;

// Bank and ATMs (CLAUDE.md "Bank and ATMs"; Banking f88b3b6, Server 45f3b21). Plan: Docs/QA/Banking-Coverage.md.
// Pure rules, the cash-drop claim, the activity wire and the real profile journal (Profiles : IBankLedger on TestJournal).
// GiveCash, the transfer journal leg and the opening cash row are not on main yet.
internal static class BankingChecks
{
	static readonly RpSettings On = RpSettings.Parse( "{}" );

	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		Moves( check );
		Rules( check );
		Claims( check );
		Wire( check );
		Ledger( check );
		Conservation( check );
		HostOrder( check, source( "GameManager.Banking.Server" ) );
		Donations( check, source );
		PendingWrites( check );
		// Banking 1009ecd: a drop logs "removed unclaimed" only on the host, once published, unclaimed and holding cash.
		var drop = source( "DrnCashDrop" ).ReplaceLineEndings( "\n" );
		var destroy = drop.Split( "protected override void OnDestroy()" ) is { Length: 2 } dp ? dp[1].Split( "\n\t}" )[0] : "";
		check( destroy.Contains( "if ( !Networking.IsHost || !published || Claim is null || Claim.Taken || Claim.Amount <= 0 ) return;" )
			&& destroy.IndexOf( "return;" ) < destroy.IndexOf( "removed unclaimed" ),
			"a cash drop logs removed unclaimed only on the host, when published, not taken and above zero" );
	}

	// CashMove (Banking) and ProfileJournal.CashDeltas (Server) must agree, or the host would plan moves the journal refuses.
	static void Moves( Action<bool, string> check )
	{
		var r = Guid.NewGuid();
		var d = Guid.NewGuid();
		check( new CashMove( CashMoveKind.Deposit, 100, 3, r, Guid.Empty ) is { CashDelta: -100, BankDelta: 97 }
			&& new CashMove( CashMoveKind.Withdraw, 100, 3, r, Guid.Empty ) is { CashDelta: 100, BankDelta: -103 }
			&& new CashMove( CashMoveKind.DeathDrop, 40, 0, r, d ) is { CashDelta: -40, BankDelta: 0 }
			&& new CashMove( CashMoveKind.Pickup, 40, 0, r, d ) is { CashDelta: 40, BankDelta: 0 }
			&& new CashMove( CashMoveKind.Opening, 25, 0, r, Guid.Empty ) is { CashDelta: 25, BankDelta: 0 },
			"cash move deltas: deposit fee comes out of the deposit, withdraw fee on top, drop and pickup never touch bank" );
		check( !new CashMove( CashMoveKind.Deposit, 0, 0, r, Guid.Empty ).Valid && !new CashMove( CashMoveKind.Deposit, -5, 0, r, Guid.Empty ).Valid
			&& !new CashMove( CashMoveKind.Deposit, 10, -1, r, Guid.Empty ).Valid && !new CashMove( CashMoveKind.Deposit, 10, 10, r, Guid.Empty ).Valid
			&& !new CashMove( CashMoveKind.Deposit, 10, 0, Guid.Empty, Guid.Empty ).Valid
			&& !new CashMove( CashMoveKind.DeathDrop, 10, 0, r, Guid.Empty ).Valid && !new CashMove( CashMoveKind.Pickup, 10, 1, r, d ).Valid
			&& !new CashMove( CashMoveKind.Opening, 10, 1, r, Guid.Empty ).Valid && !new CashMove( (CashMoveKind)9, 10, 0, r, Guid.Empty ).Valid
			&& !new CashMove( CashMoveKind.Withdraw, int.MaxValue, 1, r, Guid.Empty ).Valid,
			"invalid cash moves: zero or negative amount, negative fee, deposit fee not below amount, no receipt, drop or pickup without a drop id, fee on a drop, pickup or opening, unknown kind, withdraw overflow" );
		check( new CashMove( CashMoveKind.Deposit, 50, 0, r, Guid.Empty ).Fits( 50, 0 ) && !new CashMove( CashMoveKind.Deposit, 51, 0, r, Guid.Empty ).Fits( 50, 0 )
			&& new CashMove( CashMoveKind.Withdraw, 100, 5, r, Guid.Empty ).Fits( 0, 105 ) && !new CashMove( CashMoveKind.Withdraw, 100, 5, r, Guid.Empty ).Fits( 0, 104 )
			&& !new CashMove( CashMoveKind.Pickup, 1, 0, r, d ).Fits( int.MaxValue, 0 ) && !new CashMove( CashMoveKind.Deposit, 1, 0, r, Guid.Empty ).Fits( 1, int.MaxValue )
			&& !new CashMove( CashMoveKind.Pickup, 1, 0, r, d ).Fits( -1, 0 ),
			"Fits: never below zero or above int.MaxValue on either balance, exact amounts allowed" );

		var mismatches = new List<string>();
		foreach ( CashMoveKind kind in new[] { CashMoveKind.Opening, CashMoveKind.Deposit, CashMoveKind.Withdraw, CashMoveKind.DeathDrop, CashMoveKind.Pickup } )
			foreach ( var amount in new[] { -1, 0, 1, 2, 100, int.MaxValue - 1, int.MaxValue } )
				foreach ( var fee in new[] { -1, 0, 1, 99, 100, int.MaxValue } )
					foreach ( var reference in new[] { Guid.Empty, d } )
					{
						var move = new CashMove( kind, amount, fee, r, reference );
						var journal = ProfileJournal.CashDeltas( (int)kind, amount, fee, reference );
						if ( journal is { } j && (!move.Valid || j.Cash != move.CashDelta || j.Bank != move.BankDelta) )
							mismatches.Add( $"{kind} {amount} {fee} {reference != Guid.Empty}" );
						if ( journal is null && move.Valid && (reference == Guid.Empty) == kind is not (CashMoveKind.DeathDrop or CashMoveKind.Pickup) )
							mismatches.Add( $"refused by the journal only: {kind} {amount} {fee}" );
					}
		foreach ( var m in mismatches.Take( 3 ) ) Console.Error.WriteLine( m );
		check( mismatches.Count == 0, "every cash move the journal accepts is valid with the same deltas in Banking's CashMove, and the reverse" );
	}

	static void Rules( Action<bool, string> check )
	{
		check( BankRules.Enabled( On ) && !BankRules.Enabled( null ) && !BankRules.Enabled( RpSettings.Parse( """{"Modules":{"Bank":false}}""" ) )
			&& !BankRules.Enabled( RpSettings.Parse( """{"Modules":{"Economy":false}}""" ) ) && !BankRules.Enabled( RpSettings.Parse( """{"Modules":{"Characters":false}}""" ) ),
			"banking needs Characters, Economy and Bank" );

		bool Amount( string text, int expected ) => BankRules.ParseAmount( text, out var v ) && v == expected;
		check( Amount( "1", 1 ) && Amount( "2147483647", int.MaxValue ) && Amount( "250", 250 ), "whole positive amounts parse" );
		check( new[] { null, "", "0", "01", "-1", "+1", " 1", "1 ", "1.0", "1,000", "2147483648", "9999999999", "12345678901", "１" }
			.All( t => !BankRules.ParseAmount( t, out var v ) && v == 0 ), "zero, leading zeros, signs, spaces, decimals, separators, overflow and non-ASCII digits are refused" );

		var o = new Vector3( 0, 0, 0 );
		check( BankRules.InRange( o, new Vector3( 96, 0, 0 ), 96 ) && BankRules.InRange( o, new Vector3( 0, 0, -96 ), 96 )
			&& !BankRules.InRange( o, new Vector3( 96.01f, 0, 0 ), 96 ) && !BankRules.InRange( o, new Vector3( 60, 60, 60 ), 96 )
			&& !BankRules.InRange( o, o, 0 ) && !BankRules.InRange( o, o, -5 ),
			"InRange includes the exact distance in 3D, refuses beyond it, and refuses a zero or negative distance" );

		var r = Guid.NewGuid();
		var fees = RpSettings.Parse( """{"BankDepositFeePercent":10,"BankWithdrawFeePercent":5,"BankMaxPerTransaction":500,"BankDailyLimit":800}""" );
		var off = RpSettings.Parse( """{"Modules":{"Bank":false}}""" );
		check( BankRules.Deposit( off, 100, 0, 10, r, out _ ) == DrnBankRefusal.Disabled && BankRules.Deposit( fees, 100, 0, 0, r, out _ ) == DrnBankRefusal.InvalidAmount
			&& BankRules.Deposit( fees, 1000, 0, 501, r, out _ ) == DrnBankRefusal.OverTransactionLimit && BankRules.Deposit( fees, 100, 0, 101, r, out _ ) == DrnBankRefusal.NotEnoughCash,
			"deposit refusals: banking off, zero, over the per-transaction limit, more than carried" );
		check( BankRules.Deposit( fees, 100, 0, 100, r, out var dep ) == DrnBankRefusal.None && dep is { Kind: CashMoveKind.Deposit, Amount: 100, Fee: 10, CashDelta: -100, BankDelta: 90 }
			&& dep.Receipt == r, "deposit of all carried cash at 10%: fee 10 comes out of it" );
		check( BankRules.Deposit( fees, 9, 0, 9, r, out var small ) == DrnBankRefusal.None && small.Fee == 0, "a fee below one dollar rounds to nothing" );
		check( BankRules.Withdraw( fees, 0, 1000, 0, 0, r, out _ ) == DrnBankRefusal.InvalidAmount && BankRules.Withdraw( fees, 0, 1000, 501, 0, r, out _ ) == DrnBankRefusal.OverTransactionLimit
			&& BankRules.Withdraw( fees, 0, 1000, 400, 401, r, out _ ) == DrnBankRefusal.OverDailyLimit && BankRules.Withdraw( fees, 0, 1000, 400, 400, r, out _ ) == DrnBankRefusal.None
			&& BankRules.Withdraw( fees, 0, 104, 100, 0, r, out _ ) == DrnBankRefusal.NotEnoughBank && BankRules.Withdraw( fees, 0, 105, 100, 0, r, out var wd ) == DrnBankRefusal.None
			&& wd is { Fee: 5, CashDelta: 100, BankDelta: -105 } && BankRules.Withdraw( fees, int.MaxValue, 1000, 1, 0, r, out _ ) == DrnBankRefusal.RecipientFull,
			"withdraw: per-transaction and daily limits (today's spend counted), fee on top must fit the bank, carried cash cannot overflow" );
		check( BankRules.Transfer( fees, 1000, 400, 400 ) == DrnBankRefusal.None && BankRules.Transfer( fees, 1000, 400, 401 ) == DrnBankRefusal.OverDailyLimit
			&& BankRules.Transfer( fees, 300, 400, 0 ) == DrnBankRefusal.NotEnoughBank && BankRules.Transfer( fees, 1000, 501, 0 ) == DrnBankRefusal.OverTransactionLimit
			&& BankRules.Transfer( fees, 1000, -1, 0 ) == DrnBankRefusal.InvalidAmount && BankRules.Transfer( off, 1000, 1, 0 ) == DrnBankRefusal.Disabled,
			"transfer pre-checks: limits, bank balance, amount, banking off" );
		check( BankRules.Give( On, 50, 0, 50 ) == DrnBankRefusal.None && BankRules.Give( On, 50, 0, 51 ) == DrnBankRefusal.NotEnoughCash
			&& BankRules.Give( On, 50, 0, 0 ) == DrnBankRefusal.InvalidAmount && BankRules.Give( On, 50, int.MaxValue - 49, 50 ) == DrnBankRefusal.RecipientFull
			&& BankRules.Give( On, 50, -1, 50 ) == DrnBankRefusal.RecipientFull && BankRules.Give( off, 50, 0, 1 ) == DrnBankRefusal.Disabled,
			"give cash: only carried cash, never overflowing the recipient, and not to a recipient without a cash balance" );
		var quarter = RpSettings.Parse( """{"CashDropOnDeathPercent":25}""" );
		check( BankRules.DeathDrop( On, 237 ) == 237 && BankRules.DeathDrop( quarter, 237 ) == 59 && BankRules.DeathDrop( On, 0 ) == 0
			&& BankRules.DeathDrop( On, -5 ) == 0 && BankRules.DeathDrop( off, 237 ) == 0 && BankRules.DeathDrop( RpSettings.Parse( """{"CashDropOnDeathPercent":0}""" ), 237 ) == 0,
			"death drop: all carried cash by default, the set share rounded down, nothing at 0%, with no cash, or with banking off" );

		const long day = 86_400, noon = 20_000 * day + day / 2;
		MoneyActivity Row( MoneyActivityKind k, int cash, int bank, long time ) => new( 1, k, cash, bank, 0, time );
		var rows = new[]
		{
			Row( MoneyActivityKind.Withdraw, 100, -105, noon - 3600 ), Row( MoneyActivityKind.PaymentSent, 0, -50, noon - 60 ),
			Row( MoneyActivityKind.Deposit, -70, 70, noon ), Row( MoneyActivityKind.Withdraw, 30, -30, noon - day ),
			Row( MoneyActivityKind.PaymentSent, 0, -40, 0 ), Row( MoneyActivityKind.PaymentReceived, 0, 500, noon ),
			Row( MoneyActivityKind.Withdraw, 20, -20, 20_001 * day ), Row( MoneyActivityKind.Purchase, -10, -10, noon ),
		};
		check( BankRules.SpentToday( rows, noon ) == 150 && BankRules.SpentToday( rows, 20_000 * day ) == 150 && BankRules.SpentToday( rows, 20_001 * day - 1 ) == 150,
			"today's spend is withdrawals plus transfers sent in this UTC day, without fees, deposits, receipts, purchases, timeless rows or other days" );
		check( BankRules.SpentToday( null, noon ) == 0 && BankRules.SpentToday( rows, 0 ) == 0 && BankRules.Day( 0 ) == -1 && BankRules.Day( day ) == 1,
			"no rows or no clock: nothing spent" );

		var many = Enumerable.Range( 0, 15 ).Select( i => new MoneyActivity( i, MoneyActivityKind.Credit, 0, 5, -3, -9 ) ).ToArray();
		var shown = BankRules.Rows( many ).ToArray();
		check( shown.Length == DrnBanking.ActivityRows && shown.All( x => x.Counterparty == 0 && x.UnixSeconds == 0 && x.Kind == DrnBankActivityKind.Salary )
			&& BankRules.Rows( null ).Count() == 0, "the ATM shows at most 10 rows, never a negative counterparty or time" );
		check( Enum.GetValues<MoneyActivityKind>().Where( k => k != MoneyActivityKind.Other ).All( k => BankRules.Kind( k ) != DrnBankActivityKind.Other )
			&& Enum.GetValues<MoneyActivityKind>().Select( BankRules.Kind ).Distinct().Count() == Enum.GetValues<MoneyActivityKind>().Length,
			"every journal activity kind has its own ATM kind" );

		// Banking 31c9eec: a business leg in the player's activity. Money in is Credit, zero net is Other; a payment
		// for a sale or service is a Purchase, a deposit, registration or fine is a BusinessPayment, which the daily
		// limit does not count.
		check( BankRules.BusinessKind( 1, 0, 5 ) == MoneyActivityKind.Credit && BankRules.BusinessKind( 7, 10, -10 ) == MoneyActivityKind.Other
			&& new[] { 1, 2, 3 }.All( k => BankRules.BusinessKind( k, -5, 0 ) == MoneyActivityKind.Purchase && BankRules.BusinessKind( k, 0, -5 ) == MoneyActivityKind.Purchase )
			&& new[] { 7, 8, 11 }.All( k => BankRules.BusinessKind( k, 0, -5 ) == MoneyActivityKind.BusinessPayment )
			&& new[] { 0, 4, 5, 6, 9, 10, 12, 255 }.All( k => BankRules.BusinessKind( k, 0, -5 ) == MoneyActivityKind.Other )
			&& BankRules.BusinessKind( 1, int.MaxValue, int.MaxValue ) == MoneyActivityKind.Credit,
			"a business leg: net in is Credit, zero is Other, sale/service/NPC sale paying is Purchase, deposit/registration/fine paying is BusinessPayment" );
		check( BankRules.Kind( MoneyActivityKind.BusinessPayment ) == DrnBankActivityKind.BusinessPayment && (int)DrnBankActivityKind.BusinessPayment == 13
			&& BankRules.SpentToday( new[] { new MoneyActivity( 1, MoneyActivityKind.BusinessPayment, 0, -300, 0, 20_000L * 86_400 + 10 ) }, 20_000L * 86_400 + 20 ) == 0,
			"BusinessPayment is ATM kind 13 and never counts toward the daily limit" );
		// Banking c4e3901: the bank must cover the amount plus the sender's transfer fee (rounded down).
		var transferFee = RpSettings.Parse( """{"BankTransferFeePercent":10}""" );
		check( BankRules.Transfer( transferFee, 110, 100, 0, out var tf ) == DrnBankRefusal.None && tf == 10
			&& BankRules.Transfer( transferFee, 109, 100, 0 ) == DrnBankRefusal.NotEnoughBank
			&& BankRules.Transfer( transferFee, 10, 9, 0, out var small9 ) == DrnBankRefusal.None && small9 == 0,
			"a transfer needs amount + fee in the bank (100 at 10% needs 110); a fee under a dollar rounds to nothing" );
	}

	// The host claims a drop before the Pickup write (PickupOnHost, pinned below), so two players can never both get it.
	static void Claims( Action<bool, string> check )
	{
		var drop = new CashDropClaim( 120 );
		check( drop.TryClaim() && !drop.TryClaim() && drop.Taken && drop.Amount == 120, "the first claim wins and a second (another player, or a double Use) gets nothing" );
		drop.Release();
		check( !drop.Taken && drop.TryClaim(), "a claim released after a refused write can be taken again" );
		check( !new CashDropClaim( 0 ).TryClaim() && !new CashDropClaim( -7 ).TryClaim() && new CashDropClaim( -7 ).Amount == 0, "an empty drop cannot be claimed" );

		// Interleaved race: each player claims, writes only if the claim succeeded, and releases only when nothing was written.
		var credited = new Dictionary<string, int> { ["A"] = 0, ["B"] = 0 };
		var race = new CashDropClaim( 75 );
		foreach ( var (player, refused) in new[] { ("A", true), ("B", false), ("A", false), ("B", false) } )
		{
			if ( !race.TryClaim() ) continue;
			if ( refused ) { race.Release(); continue; }
			credited[player] += race.Amount;
		}
		check( credited["A"] + credited["B"] == 75 && credited["B"] == 75, "racing players: the drop is credited exactly once, to the first successful writer" );

		var a = new CashDropClaim( 30 );
		var b = new CashDropClaim( 45 );
		check( a.TryAbsorb( b ) && a.Amount == 75 && b.Taken && !b.TryClaim() && !a.TryAbsorb( b ), "a merge sums the cash and consumes the other drop for good" );
		var taken = new CashDropClaim( 10 );
		taken.TryClaim();
		var c = new CashDropClaim( 5 );
		check( !c.TryAbsorb( taken ) && !c.TryAbsorb( c ) && !c.TryAbsorb( null ) && c.Amount == 5 && taken.Amount == 10, "a claimed drop, itself or nothing is never merged" );
		check( !taken.TryAbsorb( new CashDropClaim( 3 ) ), "a drop being picked up does not absorb another" );
		var big = new CashDropClaim( int.MaxValue );
		var more = new CashDropClaim( 1 );
		check( !big.TryAbsorb( more ) && !more.Taken && big.Amount == int.MaxValue, "a merge that would overflow is refused and leaves both drops" );
		var old = new CashDropClaim( 50 );
		check( old.TryExpire() && !old.TryClaim() && !old.TryExpire(), "a despawned drop can never be claimed afterwards" );
		var picked = new CashDropClaim( 50 );
		picked.TryClaim();
		check( !picked.TryExpire(), "a drop already claimed by a pickup is not also expired" );
	}

	static void Wire( Action<bool, string> check )
	{
		var rows = new[] { new DrnBankActivityRow( DrnBankActivityKind.Withdraw, 100, -105, 0, 1_700_000_000 ),
			new DrnBankActivityRow( DrnBankActivityKind.PaymentSent, 0, -50, 76561198000000001, 0 ) };
		var back = DrnBanking.Unpack( DrnBanking.Pack( rows ) );
		check( back.SequenceEqual( rows ), "activity rows round-trip" );
		check( DrnBanking.Unpack( DrnBanking.Pack( Enumerable.Repeat( rows[0], 15 ) ) ).Count == 10, "at most 10 activity rows are sent" );
		var good = DrnBanking.Pack( rows );
		check( DrnBanking.Unpack( good + "\n7 1 2 3" ).Count == 0 && DrnBanking.Unpack( good + "\n99 1 2 3 4" ).Count == 0
			&& DrnBanking.Unpack( good + "\n7 1 2 -3 4" ).Count == 0 && DrnBanking.Unpack( good + "\n7 1 2 3 -4" ).Count == 0
			&& DrnBanking.Unpack( good + "\n7 x 2 3 4" ).Count == 0 && DrnBanking.Unpack( new string( '1', 2049 ) ).Count == 0
			&& DrnBanking.Unpack( null ).Count == 0 && DrnBanking.Unpack( "" ).Count == 0,
			"any bad activity line (field count, unknown kind, negative counterparty or time, not a number) or an oversized text gives no rows" );
		var reasons = Enum.GetValues<DrnBankRefusal>().Select( DrnBanking.Reason ).ToArray();
		check( reasons.Length == 14 && reasons.Distinct().Count() == reasons.Length && reasons.All( x => x.Length is > 0 and <= 60 && x != "Refused." ),
			"every refusal code has its own short English reason" );
		check( Enumerable.Range( 0, 2000 ).All( i => DrnBanking.Fee( i * 37, i % 51 ) == RpSettings.Fee( i * 37, i % 51 ) )
			&& DrnBanking.Fee( -5, 10 ) == 0 && DrnBanking.Fee( 100, -1 ) == 0,
			"the ATM screen's fee preview equals the fee the host charges" );
		check( DrnBanking.Money( 1250 ) == "$1.2K" && DrnBanking.Money( -5 ) == "-$5" && DrnBanking.Money( 0 ) == "$0", "money text" );
	}

	// The real journal: bank is the old balance, cash only moves through cash rows.
	static void Ledger( Action<bool, string> check )
	{
		var store = new TestJournal();
		var players = new Profiles( store );
		IBankLedger ledger = players;
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		players.Open( 1, a, 500 );
		players.Open( 2, b, 0 );
		Profile A() => players.Get( a );
		Profile B() => players.Get( b );
		var rows = store.Data.Count;

		// Migration: an account with only old rows is all bank, no cash; opening it again writes nothing.
		check( ledger.Cash( a ) == 0 && A().Balance == 500 && A().Cash == 0, "an account without cash rows is all bank (the old balance) and no cash" );
		players.Close( 1, a );
		a = Guid.NewGuid();
		players.Open( 1, a, 999 );
		check( A().Balance == 500 && A().Cash == 0 && store.Data.Count == rows, "reopening replays to the same bank and cash and writes no row" );
		check( ledger.Cash( Guid.NewGuid() ) is null && ledger.RecentActivity( Guid.NewGuid(), 5 ).Count == 0, "no ready session: no cash and no activity" );

		BankPostResult Post( Guid s, Profile before, CashMoveKind kind, int amount, int fee = 0, Guid receipt = default, Guid reference = default ) =>
			ledger.PostCash( s, before, new CashMove( kind, amount, fee, receipt == Guid.Empty ? Guid.NewGuid() : receipt, reference ) );

		var w = Guid.NewGuid();
		var before = A();
		check( Post( a, before, CashMoveKind.Withdraw, 100, 5, w ) == BankPostResult.Applied && A().Cash == 100 && A().Balance == 395 && store.Data.Count == rows + 1,
			"withdraw 100 with a 5 fee: cash 100, bank 395, one row" );
		check( Post( a, before, CashMoveKind.Withdraw, 100, 5 ) == BankPostResult.Refused && A().Cash == 100 && store.Data.Count == rows + 1,
			"a stale profile instance is refused and writes nothing" );
		check( Post( a, A(), CashMoveKind.Withdraw, 100, 5, w ) == BankPostResult.Repeated && A().Cash == 100 && A().Balance == 395
			&& Post( a, A(), CashMoveKind.Withdraw, 90, 5, w ) == BankPostResult.Refused && store.Data.Count == rows + 1,
			"the same receipt again is Repeated and moves nothing; with different content it is refused" );
		check( Post( b, A(), CashMoveKind.Withdraw, 1 ) == BankPostResult.Refused && Post( a, A(), CashMoveKind.Withdraw, 300, 96 ) == BankPostResult.Refused
			&& Post( a, A(), CashMoveKind.Deposit, 101 ) == BankPostResult.Refused && Post( a, A(), CashMoveKind.Deposit, 0 ) == BankPostResult.Refused
			&& Post( Guid.Empty, A(), CashMoveKind.Deposit, 1 ) == BankPostResult.Refused && ledger.PostCash( a, null, new CashMove( CashMoveKind.Deposit, 1, 0, Guid.NewGuid(), Guid.Empty ) ) == BankPostResult.Refused
			&& store.Data.Count == rows + 1 && A().Cash == 100 && A().Balance == 395,
			"refused: another session's profile, more than the bank with fees, more cash than carried, zero, no session, no profile; nothing written" );
		check( Post( a, A(), CashMoveKind.Deposit, 40, 4 ) == BankPostResult.Applied && A().Cash == 60 && A().Balance == 431, "deposit 40 with a 4 fee: cash 60, bank 431" );

		var drop = Guid.NewGuid();
		check( Post( a, A(), CashMoveKind.DeathDrop, 60, 0, default, drop ) == BankPostResult.Applied && A().Cash == 0 && A().Balance == 431,
			"a death drop takes all carried cash and never touches the bank" );
		check( Post( a, A(), CashMoveKind.DeathDrop, 1, 0, default, drop ) == BankPostResult.Refused, "one drop id cannot be dropped twice" );
		var bRows = store.Data.Count;
		check( Post( b, B(), CashMoveKind.Pickup, 60, 0, default, drop ) == BankPostResult.Applied && B().Cash == 60 && B().Balance == 0,
			"the pickup credits the picker's cash once; bank untouched" );
		check( Post( b, B(), CashMoveKind.Pickup, 60, 0, default, drop ) == BankPostResult.Refused && B().Cash == 60 && store.Data.Count == bRows + 1,
			"the same drop cannot be picked up twice by one account, even with a new receipt" );

		// Shop: cash first, then bank, in one row.
		check( players.TryPurchase( b, "goods.apple", 25, 5, Guid.NewGuid() ) && B().Cash == 35 && B().Balance == 0, "a purchase within carried cash takes only cash" );
		var bankBefore = A().Balance;
		check( Post( a, A(), CashMoveKind.Withdraw, 31 ) == BankPostResult.Applied && players.TryPurchase( a, "goods.apple", 100, 5, Guid.NewGuid() )
			&& A().Cash == 0 && A().Balance == bankBefore - 31 - 69, "a purchase above carried cash empties the cash first and the bank pays the rest" );
		var total = A().Cash + A().Balance;
		check( !players.TryPurchase( a, "goods.pear", total + 1, 5, Guid.NewGuid() ) && A().Cash + A().Balance == total, "a purchase above cash plus bank is refused" );

		// Activity: newest first, only the caller's account.
		var activity = ledger.RecentActivity( a, 50 );
		check( activity.Count > 0 && activity.Zip( activity.Skip( 1 ) ).All( p => p.First.Sequence > p.Second.Sequence )
			&& activity.Any( x => x.Kind == MoneyActivityKind.Withdraw && x.CashDelta == 100 && x.BankDelta == -105 && x.UnixSeconds > 0 )
			&& activity.Any( x => x.Kind == MoneyActivityKind.DeathDrop && x.CashDelta == -60 ) && !activity.Any( x => x.Kind == MoneyActivityKind.Pickup ),
			"activity is newest first, timed for cash rows, and holds only the caller's own rows" );
		check( ledger.RecentActivity( a, 2 ).Count == 2 && ledger.RecentActivity( a, 0 ).Count == 1 && ledger.RecentActivity( a, 500 ).Count == Math.Min( 50, activity.Count ),
			"activity count is kept within 1–50" );
		// Server ef883ed: a v6 row (purchase paid partly from cash) is a Purchase.
		check( activity.Count( x => x.Kind == MoneyActivityKind.Purchase ) == 1 && !activity.Any( x => x.Kind == MoneyActivityKind.Other ),
			"a purchase paid from cash and bank shows as a purchase in the activity, never as Other" );
		check( activity.Any( x => x.CashDelta == -31 && x.BankDelta == -69 ), "the split purchase is in the activity with its cash and bank parts" );

		// Replay after a restart: same balances, nothing new written.
		var cashA = A().Cash;
		var bankA = A().Balance;
		var cashB = B().Cash;
		var count = store.Data.Count;
		var restarted = new Profiles( store );
		var a2 = Guid.NewGuid();
		var b2 = Guid.NewGuid();
		restarted.Open( 1, a2, 0 );
		restarted.Open( 2, b2, 0 );
		check( restarted.Get( a2 ) is { } ra && ra.Cash == cashA && ra.Balance == bankA && restarted.Get( b2 ).Cash == cashB && store.Data.Count == count,
			"after a restart cash and bank replay to the same values and nothing is written" );
		check( ((IBankLedger)restarted).PostCash( b2, restarted.Get( b2 ), new CashMove( CashMoveKind.Pickup, 60, 0, Guid.NewGuid(), drop ) ) == BankPostResult.Refused,
			"after a restart the same drop still cannot be picked up again" );

		var failing = new TestJournal();
		var flaky = new Profiles( failing );
		var f = Guid.NewGuid();
		flaky.Open( 3, f, 200 );
		var fBefore = flaky.Get( f );
		failing.WriteOverride = ( path, json ) => { failing.Data.Add( path, json ); throw new IOException( "lost reply" ); };
		var threw = false;
		try { ((IBankLedger)flaky).PostCash( f, fBefore, new CashMove( CashMoveKind.Withdraw, 50, 0, Guid.NewGuid(), Guid.Empty ) ); }
		catch ( IOException ) { threw = true; }
		failing.WriteOverride = null;
		check( threw && flaky.Get( f ) is null, "a write whose reply is lost closes the session (the row may be committed)" );
		var f2 = Guid.NewGuid();
		flaky.Open( 3, f2, 0 );
		check( flaky.Get( f2 ) is { Cash: 50, Balance: 150 }, "after reloading, a committed row is counted exactly once" );
	}

	// Seeded random deposits and withdrawals with fees: money is conserved and a restart replays the same totals.
	static void Conservation( Action<bool, string> check )
	{
		var store = new TestJournal();
		var players = new Profiles( store );
		IBankLedger ledger = players;
		var s = Guid.NewGuid();
		players.Open( 9, s, 10_000 );
		var random = new Random( 7 );
		long fees = 0;
		int applied = 0, refused = 0;
		for ( var i = 0; i < 300; i++ )
		{
			var p = players.Get( s );
			var deposit = random.Next( 2 ) == 0;
			var amount = random.Next( 1, 400 );
			var percent = random.Next( 0, 51 );
			var fee = RpSettings.Fee( amount, percent );
			var move = new CashMove( deposit ? CashMoveKind.Deposit : CashMoveKind.Withdraw, amount, deposit && fee >= amount ? 0 : fee, Guid.NewGuid(), Guid.Empty );
			var fits = move.Fits( p.Cash, p.Balance );
			var result = ledger.PostCash( s, p, move );
			if ( result == BankPostResult.Applied ) { applied++; fees += move.Fee; }
			else refused++;
			if ( (result == BankPostResult.Applied) != fits ) { check( false, $"cash move {i}: Fits {fits} but {result}" ); return; }
		}
		var end = players.Get( s );
		check( applied > 100 && refused > 0 && end.Cash + end.Balance + fees == 10_000, $"money is conserved over {applied} random deposits and withdrawals; only fees leave" );
		var again = new Profiles( store );
		var s2 = Guid.NewGuid();
		again.Open( 9, s2, 0 );
		check( again.Get( s2 ) is { } r && r.Cash == end.Cash && r.Balance == end.Balance, "the random history replays to the same cash and bank" );
	}

	static void HostOrder( Action<bool, string> check, string host )
	{
		host = host.ReplaceLineEndings( "\n" );
		string Body( string signature )
		{
			var start = host.IndexOf( signature, StringComparison.Ordinal );
			if ( start < 0 ) return "";
			var end = host.IndexOf( "\n\t}", start, StringComparison.Ordinal );
			return end < 0 ? host[start..] : host[start..end];
		}
		void InOrder( string text, string label, params string[] steps )
		{
			var at = 0;
			foreach ( var step in steps )
			{
				var i = text.IndexOf( step, at, StringComparison.Ordinal );
				if ( i < 0 ) { check( false, $"{label}: missing or out of order: {step}" ); return; }
				at = i + step.Length;
			}
			check( true, label );
		}
		InOrder( Body( "private DrnBankRefusal BankActor(" ), "every banking request: host and ready caller, pacing, banking on, ledger, then the caller's own live pawn",
			"if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !ProfileReady( caller ) )",
			"if ( bankNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return DrnBankRefusal.Busy;",
			"if ( !BankRules.Enabled( settings ) ) return DrnBankRefusal.Disabled;",
			"if ( ledger is null || profile is null || ledger.Cash( caller.Id ) is null ) return DrnBankRefusal.Unavailable;",
			"pawn.Health <= 0 || !ReferenceEquals( pawn.Network.Owner, caller ) )", "return DrnBankRefusal.NotAlive;" );
		check( Body( "private DrnAtm NearAtm(" ).Contains( "BankRules.InRange( pawn.WorldPosition, found.WorldPosition, settings.AtmUseDistance )" ),
			"ATM range is measured on the host from the caller's own pawn" );
		// Banking bfccd97: no ATM through a wall. The eye-to-screen trace ignores the caller, the ATM's own root, players,
		// cash drops and ghosted props, and a hit within the slack of the end still counts as seen.
		check( Body( "private DrnAtm NearAtm(" ).Contains( "&& AtmInSight( pawn, found ) ? found : null;" )
			&& BankRules.AtmSightHeight == 44f && BankRules.AtmSightSlack == 8f, "NearAtm also needs the ATM in sight (44 up, 8 slack)" );
		InOrder( Body( "private bool AtmInSight(" ), "the ATM sight trace: caller eye to ATM + Up*44, ignoring the pawn, the ATM root, players, pickups and ghosts",
			"var eye = pawn.EyeTransform.Position;", "var target = atm.WorldPosition + Vector3.Up * BankRules.AtmSightHeight;",
			".IgnoreGameObjectHierarchy( pawn.GameObject )", ".IgnoreGameObjectHierarchy( atm.GameObject.Root )",
			".WithoutTags( \"player\", DrnWorldPickups.PickupTag, DrnWorldPickups.GhostTag )",
			"return !hit.Hit || hit.Distance >= distance - BankRules.AtmSightSlack;" );
		InOrder( Body( "private void OpenAtmOnHost(" ), "the ATM screen gets the real transfer fee (c4e3901), not 0",
			"ReceiveAtmOpened( caller.Id, atm,", "settings.BankDepositFeePercent, settings.BankWithdrawFeePercent, settings.BankTransferFeePercent," );
		foreach ( var handler in new[] { "private void OpenAtmOnHost(", "private void AtmMoveOnHost(", "private void AtmHistoryOnHost(", "private void AtmPaymentOnHost(" } )
		{
			var body = Body( handler );
			var actor = body.IndexOf( "BankActor( caller,", StringComparison.Ordinal );
			var near = body.IndexOf( "NearAtm( pawn, atm, settings )", StringComparison.Ordinal );
			var firstLedger = new[] { "ledger.", "PostCash(", "IssuePaymentQuote(", "CompletePayment(" }
				.Select( x => body.IndexOf( x, Math.Max( near, 0 ), StringComparison.Ordinal ) ).Where( x => x >= 0 ).DefaultIfEmpty( int.MaxValue ).Min();
			check( actor >= 0 && near > actor && firstLedger > near, $"{handler.Trim( '(' )[13..]} checks the actor, then the ATM range, before any ledger call" );
		}
		InOrder( Body( "private void PickupOnHost(" ), "pickup: actor, drop in reach, claim, then the Pickup write keyed by the drop id, then destroy; a refused write gives the claim back",
			"BankActor( caller,", "BankRules.InRange( pawn.WorldPosition, drop.WorldPosition, BankRules.PickupDistance )",
			"!drop.Claim.TryClaim() ) refusal = DrnBankRefusal.PickupGone;",
			"new CashMove( CashMoveKind.Pickup, amount, 0, Guid.NewGuid(), drop.DropId );",
			"drop.Claim.Release();", "result = ledger.PostCash( caller.Id, profile, move );",
			// Banking 5b0192b: a write that threw may have committed, so the same receipt is kept pending and retried.
			"catch ( Exception error )", "KeepPending( new PendingCash( caller.SteamId.Value, move, drop, drop.WorldPosition ) );",
			"ProfileUnavailable( caller );", "return;",
			"if ( result is BankPostResult.Applied or BankPostResult.Repeated )", "drop.GameObject.Destroy();",
			"else", "drop.Claim.Release();" );
		var pickup = Body( "private void PickupOnHost(" );
		var catchAt = pickup.IndexOf( "catch ( Exception error )", StringComparison.Ordinal );
		var catchEnd = pickup.IndexOf( "return;", catchAt < 0 ? 0 : catchAt, StringComparison.Ordinal );
		check( catchAt > 0 && catchEnd > catchAt && !pickup[catchAt..catchEnd].Contains( "Release" ) && !pickup[catchAt..catchEnd].Contains( "Destroy" ),
			"a write that may have committed keeps the claim and the drop, so it is never credited twice nor lost" );
		InOrder( Body( "internal void BankingDied(" ), "death drop: share from the rules, drop created unpublished, DeathDrop write keyed by its id, published only after the write",
			"var share = BankRules.DeathDrop( settings, cash );", "if ( share <= 0 ) return;",
			"var drop = DrnCashDrop.Create( Scene, player.WorldPosition, share, owner.SteamId.Value );",
			"new CashMove( CashMoveKind.DeathDrop, share, 0, Guid.NewGuid(), drop.DropId )",
			"catch ( Exception error )", "KeepPending( new PendingCash( owner.SteamId.Value, move, drop, drop.WorldPosition ) );", "return;",
			"if ( result is not (BankPostResult.Applied or BankPostResult.Repeated) )", "drop.GameObject.Destroy();", "return;",
			"drop.Publish();" );
		var died = Body( "internal void BankingDied(" );
		var diedCatch = died.IndexOf( "catch ( Exception error )", StringComparison.Ordinal );
		var diedCatchEnd = died.IndexOf( "return;", diedCatch < 0 ? 0 : diedCatch, StringComparison.Ordinal );
		check( diedCatch > 0 && diedCatchEnd > diedCatch && !died[diedCatch..diedCatchEnd].Contains( "Publish" ) && !died[diedCatch..diedCatchEnd].Contains( "Destroy" ),
			"an uncertain death-drop write keeps the drop hidden, neither shown nor thrown away" );
		// The uncertain row is retried by its own receipt: Applied/Repeated mean it is in the journal, Refused that it never was.
		check( BankRules.Resolve( BankPostResult.Applied ) == BankRules.PendingOutcome.Complete
			&& BankRules.Resolve( BankPostResult.Repeated ) == BankRules.PendingOutcome.Complete
			&& BankRules.Resolve( BankPostResult.Refused ) == BankRules.PendingOutcome.Undo
			&& BankRules.Resolve( null ) == BankRules.PendingOutcome.Wait,
			"a pending row completes on Applied or Repeated, undoes on Refused, and waits without an answer" );
		check( Enum.GetValues<BankPostResult>().All( r => r is BankPostResult.Applied or BankPostResult.Repeated or BankPostResult.Refused
			|| BankRules.Resolve( r ) == BankRules.PendingOutcome.Wait ), "any other write answer keeps the row waiting" );
		check( BankRules.MaxPendingCash > 0, "the pending list is bounded" );
		InOrder( Body( "private void ResolvePendingCash(" ), "pending cash: the same move again once the account is ready, then the outcome decides",
			"ProfileReady( x )", "ledger.PostCash( owner.Id, profile, pending.Move )", "var outcome = BankRules.Resolve( result );",
			"if ( outcome == BankRules.PendingOutcome.Wait ) continue;", "pendingCash.Remove( pending );",
			"if ( pending.Move.Kind == CashMoveKind.DeathDrop )", "if ( complete )", ".Publish();", "else drop?.GameObject.Destroy();",
			"else if ( complete ) drop?.GameObject.Destroy();", "else if ( drop is not null ) drop.Claim.Release();",
			"else DrnCashDrop.Create( Scene, pending.At, pending.Move.Amount, 0 )?.Publish();" );
		var resolve = Body( "private void ResolvePendingCash(" );
		var retryCatch = resolve.IndexOf( "catch ( Exception error )", StringComparison.Ordinal );
		var retryEnd = resolve.IndexOf( "continue;", retryCatch < 0 ? 0 : retryCatch, StringComparison.Ordinal );
		check( retryCatch > 0 && retryEnd > retryCatch && !resolve[retryCatch..retryEnd].Contains( "Remove" ),
			"a retry that throws again stays pending" );
		check( Body( "internal void AdvanceBanking(" ).Contains( "ResolvePendingCash();" ), "the host retries pending cash on its banking tick" );
	}

	// R-14: an uncertain death-drop or pickup write is on disk before the host goes on, so a restart sends the same
	// receipt again. PendingCashStore as it is, on files in memory; a second store on the same files is the restarted host.
	static void PendingWrites( Action<bool, string> check )
	{
		var files = new Dictionary<string, string>( StringComparer.Ordinal );
		PendingCashStore Open() => new(
			root => files.Keys.Where( f => f.StartsWith( root + "/", StringComparison.Ordinal ) ).ToArray(),
			path => files.GetValueOrDefault( path ),
			( path, bytes ) =>
			{
				if ( !files.TryAdd( path, System.Text.Encoding.UTF8.GetString( bytes ) ) ) throw new System.IO.IOException( "exists" );
			} );

		var death = new CashMove( CashMoveKind.DeathDrop, 250, 0, Guid.NewGuid(), Guid.NewGuid() );
		var pickup = new CashMove( CashMoveKind.Pickup, 40, 0, Guid.NewGuid(), Guid.NewGuid() );
		Open().Save( PendingCashRecord.From( 76561198000000001, death, new Vector3( 1, -2, 3.5f ) ) );
		Open().Save( PendingCashRecord.From( 76561198000000002, pickup, new Vector3( 0, 0, 0 ) ) );
		var open = Open().LoadOpen( out var broken );
		var first = open.SingleOrDefault( r => r.Receipt == death.Receipt );
		check( broken.Count == 0 && open.Count == 2 && first is not null && first.Move == death && first.Account == 76561198000000001
			&& first.X == 1 && first.Y == -2 && first.Z == 3.5f && open.Single( r => r.Receipt == pickup.Receipt ).Move == pickup,
			"an uncertain write comes back after a restart with its account, place and the same move and receipt" );

		Open().MarkDone( death.Receipt );
		Open().MarkDone( death.Receipt );
		check( Open().LoadOpen( out broken ).Single().Receipt == pickup.Receipt && broken.Count == 0
			&& files.ContainsKey( PendingCashStore.PendingPath( death.Receipt ) ),
			"a resolved write is not sent again after a restart, marking twice is harmless and nothing is deleted" );

		var torn = Guid.NewGuid();
		files[PendingCashStore.PendingPath( torn )] = files[PendingCashStore.PendingPath( pickup.Receipt )][..20];
		var renamed = Guid.NewGuid();
		files[PendingCashStore.PendingPath( renamed )] = files[PendingCashStore.PendingPath( pickup.Receipt )];
		check( Open().LoadOpen( out broken ).Single().Receipt == pickup.Receipt && broken.Count == 2,
			"a half-written or misnamed file is reported and skipped; the other writes still load" );

		var refused = 0;
		foreach ( var bad in new[] { PendingCashRecord.From( 0, pickup, new Vector3( 0, 0, 0 ) ),
			PendingCashRecord.From( 1, new CashMove( CashMoveKind.Deposit, 5, 0, Guid.NewGuid(), Guid.Empty ), new Vector3( 0, 0, 0 ) ),
			PendingCashRecord.From( 1, pickup, new Vector3( float.NaN, 0, 0 ) ) } )
		{
			try { Open().Save( bad ); }
			catch ( ArgumentException ) { refused++; }
		}
		check( refused == 3 && files.Count == 5, "only a valid death drop or pickup is ever saved" );
	}

	static void Donations( Action<bool, string> check, Func<string, string> source )
	{
		var off = RpSettings.Parse( """{"Modules":{"Bank":false}}""" );
		// Banking a4f5e11 (donations, P-23): cash first takes carried cash only when it covers the whole amount, else the bank;
		// Cash or Bank use only that one; no fee and no daily limit, but the per-transaction cap holds.
		var capped = RpSettings.Parse( """{"BankMaxPerTransaction":500,"BankDailyLimit":100}""" );
		check( BankRules.Donate( off, 100, 100, 10, DrnDonateFrom.CashFirst, out _ ) == DrnBankRefusal.Disabled
			&& BankRules.Donate( capped, 100, 100, 0, DrnDonateFrom.CashFirst, out _ ) == DrnBankRefusal.InvalidAmount
			&& BankRules.Donate( capped, 1000, 1000, 501, DrnDonateFrom.CashFirst, out _ ) == DrnBankRefusal.OverTransactionLimit
			&& BankRules.Donate( capped, 1000, 1000, 400, DrnDonateFrom.Bank, out var overDaily ) == DrnBankRefusal.None && !overDaily,
			"donation refusals: banking off, zero, over the per-transaction cap; the daily limit does not apply" );
		check( BankRules.Donate( capped, 50, 200, 50, DrnDonateFrom.CashFirst, out var allCash ) == DrnBankRefusal.None && allCash
			&& BankRules.Donate( capped, 49, 200, 50, DrnDonateFrom.CashFirst, out var bankInstead ) == DrnBankRefusal.None && !bankInstead
			&& BankRules.Donate( capped, 49, 49, 50, DrnDonateFrom.CashFirst, out _ ) == DrnBankRefusal.NotEnoughBank,
			"cash first: whole amount from cash when it covers it, else all from the bank, never split" );
		check( BankRules.Donate( capped, 49, 200, 50, DrnDonateFrom.Cash, out var cashOnly ) == DrnBankRefusal.NotEnoughCash && cashOnly
			&& BankRules.Donate( capped, 200, 49, 50, DrnDonateFrom.Bank, out var bankOnly ) == DrnBankRefusal.NotEnoughBank && !bankOnly,
			"Cash or Bank donations use only that balance" );
		check( BankRules.BusinessKind( 15, -10, 0 ) == MoneyActivityKind.BusinessPayment && BankRules.BusinessKind( 13, 0, -5 ) == MoneyActivityKind.BusinessPayment,
			"a donation (entry 15) and a city fee (entry 13) show as business payments in the donor's activity" );
		var donations = source( "GameManager.Donations.Server" ).ReplaceLineEndings( "\n" );
		check( donations.Contains( "$\"drn.bank.donation/{account}/{request:N}\"" ) && donations.Contains( "if ( request == Guid.Empty ) return;" )
			&& donations.Contains( "Businesses.Donate( caller, city ? \"\" : business.Id, value, DonationReceipt( caller.SteamId.Value, request ), fromCash )" )
			&& donations.Split( "Businesses.Donate(" ).Length == 2,
			"a donation's receipt comes from the donor and the client's request id, so a resend is Repeated, never a second gift" );
		var donate = donations.Split( "private void DonateOnHost(" ) is { Length: 2 } dp ? dp[1] : "";
		check( donate.IndexOf( "BankActor( caller" ) is > 0 and var actorAt && donate.IndexOf( "BankRules.Donate(" ) > actorAt
			&& donate.IndexOf( "Businesses.Donate(" ) > donate.IndexOf( "BankRules.Donate(" )
			&& donate.Contains( "if ( refusal == DrnBankRefusal.None && Businesses.Treasury is null ) refusal = DrnBankRefusal.Unavailable;" )
			&& donate.Contains( "if ( result == DrnBusinessRefusal.Unavailable )" ) && donate.Contains( "ProfileUnavailable( caller );" ),
			"donations validate the actor, then the rules, then post once; an Unavailable post reloads the donor" );
		// Banking 39ce2ed (BankCharge, Protection's prop cost): cash when it covers the whole amount, else the bank, never split;
		// one PayFee per receipt (the ledger answers a repeat), and an Unavailable answer reloads the actor.
		var charge = source( "GameManager.BankCharge.Server" ).ReplaceLineEndings( "\n" );
		check( charge.Contains( "if ( !Networking.IsHost || actor is null || !ProfileReady( actor ) ) return DrnBankRefusal.Unavailable;" )
			&& charge.Contains( "if ( amount <= 0 || receipt == Guid.Empty ) return DrnBankRefusal.InvalidAmount;" )
			&& charge.Contains( "var fromCash = amount <= cash;" ) && charge.Contains( "result = Businesses.PayFee( actor, amount, receipt, fromCash );" )
			&& charge.Split( "Businesses.PayFee(" ).Length == 2 && charge.Split( "ProfileUnavailable( actor );" ).Length == 3,
			"BankCharge: host only, receipt required, cash first all or nothing, one PayFee per receipt, an unknown outcome reloads the actor" );
	}
}
