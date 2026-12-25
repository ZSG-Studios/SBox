using DarkRPNext;
using System.Text.RegularExpressions;

// Host paths that need the engine (GameManager.Business.Server.cs and friends) are pinned as source; the pure parts
// they call (CreditSale with the Service kind, the budget Diff and its wire) are run as they are.
static partial class P2
{
	static string Source( string file ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );

	/// <summary>The body of the first member whose declaration contains <paramref name="signature"/>, up to its closing tab-brace.</summary>
	static string Body( string source, string signature )
	{
		var start = source.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = source.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? "" : source[start..end];
	}

	static void Host( BusinessRecord rec, Action<bool, string> check )
	{
		// --- CreditService (a264915): a service paid from outside, same split as a sale, logged as Service
		var sv = BusinessPayouts.CreditSale( rec, 77, 10, 100, 5, Guid.NewGuid(), 1, BusinessEntryKind.Service );
		check( sv?.Valid == true && sv.Kind == BusinessEntryKind.Service && BusinessPayouts.DeltaFor( sv, 1 ) == 5
			&& BusinessPayouts.PlayerBankDelta( sv, 77 ) == 9 && BusinessPayouts.DeltaFor( sv, 1000 ) == 86 && sv.Legs.Sum( l => l.Delta ) == 0,
			"service credit: Service kind, 5 tax / 9 cut / 86 business, balanced" );
		var svGone = BusinessPayouts.CreditSale( rec, 0, 10, 100, 5, Guid.NewGuid(), 1, BusinessEntryKind.Service );
		check( svGone?.Kind == BusinessEntryKind.Service && svGone.Legs.All( l => l.Kind != BusinessLegKind.PlayerBank )
			&& BusinessPayouts.DeltaFor( svGone, 1000 ) == 95, "service credit with no eligible performer: no cut, the rest to the business" );

		var biz = Source( "Businesses.Server.cs" );
		check( Regex.IsMatch( biz, @"CreditService\( string id, Connection performer, int amount, Guid receipt \) =>\s*Host\?\.BusinessCreditSale\( id, performer, amount, receipt, BusinessEntryKind\.Service \) \?\? DrnBusinessRefusal\.Unavailable;" ),
			"Businesses.CreditService goes through BusinessCreditSale with the Service kind, Unavailable without a host" );
		var credit = Body( biz, "internal DrnBusinessRefusal BusinessCreditSale(" );
		check( credit.Contains( "kind == BusinessEntryKind.Service ? DrnBusinessPermission.Serve : DrnBusinessPermission.Sell" )
			&& credit.Contains( "BusinessPayouts.CreditSale( record, account, cut, amount, SalesTaxPercent, receipt, unix, kind )" )
			&& credit.Contains( "kind == BusinessEntryKind.Service ? DrnBusinessLogKind.Service : DrnBusinessLogKind.Sale" ),
			"a service cut needs Serve (a sale needs Sell); the entry and the log row carry the kind" );

		// --- an uncertain post (085bf68): the kept entry is resent before any presence check
		foreach ( var (file, method) in new[] {
			("Businesses.Server.cs", "internal DrnBusinessRefusal BusinessPay("),
			("Businesses.Server.cs", "internal DrnBusinessRefusal BusinessNpcSale("),
			("Businesses.Server.cs", "internal DrnBusinessRefusal BusinessFine(") } )
		{
			var body = Body( Source( file ), method );
			var retry = body.IndexOf( "if ( RetryUncertain( receipt ) is { } retried ) return retried;", StringComparison.Ordinal );
			var ready = body.IndexOf( "ProfileReady(", StringComparison.Ordinal );
			check( retry > 0 && ready > retry, $"{method[28..^1]}: a pending receipt is resent before ProfileReady (the throw closed the profile session)" );
		}
		foreach ( var file in new[] { "Businesses.Server.cs", "BusinessRewards.Server.cs", "BusinessContracts.Server.cs" } )
		{
			var src = Source( file );
			var bad = Regex.Matches( src, @"\n\t(?:internal|private|public)[^\n]*\(([^\n]*)\n\t\{(?<b>.*?)\n\t\}", RegexOptions.Singleline )
				.Select( m => m.Groups["b"].Value )
				.Where( b => b.Contains( "RetryUncertain(" ) && b.Contains( "ProfileReady(" )
					&& b.IndexOf( "ProfileReady(", StringComparison.Ordinal ) < b.IndexOf( "RetryUncertain(", StringComparison.Ordinal ) )
				.Count();
			check( src.Contains( "RetryUncertain(" ) && bad == 0, $"{file}: every method that resends an uncertain receipt does it before ProfileReady" );
		}

		var gm = Source( "GameManager.Business.Server.cs" );
		var retryUncertain = Body( gm, "private DrnBusinessRefusal? RetryUncertain( Guid receipt )" );
		check( retryUncertain.Contains( "if ( receipt == Guid.Empty || !uncertainEntries.TryGetValue( receipt, out var prior ) ) return null;" )
			&& retryUncertain.Contains( "Refusal( PostBusiness( prior ), DrnBusinessRefusal.NotEnoughMoney )" )
			&& retryUncertain.Contains( "if ( answer == DrnBusinessRefusal.None ) LogConfirmed( prior );" ),
			"RetryUncertain: only a kept receipt (never Guid.Empty) is resent; otherwise null so the caller builds a fresh entry" );
		var post = Body( gm, "internal BankPostResult PostBusiness( BusinessEntry entry )" );
		int At( string s ) => post.IndexOf( s, StringComparison.Ordinal );
		var swap = At( "if ( uncertainEntries.TryGetValue( entry.Receipt, out var prior ) ) entry = prior;" );
		var send = At( "var result = ledger.Post( entry );" );
		var clear = At( "uncertainEntries.Remove( entry.Receipt );" );
		var keep = At( "uncertainEntries[entry.Receipt] = entry;" );
		var katch = At( "catch ( Exception e )" );
		check( At( "if ( entry?.Valid != true ) return BankPostResult.Refused;" ) >= 0 && At( "if ( BusinessLedger is not { } ledger ) return BankPostResult.Unavailable;" ) > 0
			&& swap > 0 && send > swap && clear > send && katch > clear && keep > katch && post.LastIndexOf( "return BankPostResult.Unavailable;", StringComparison.Ordinal ) > keep,
			"PostBusiness: a racing retry (new cash/bank split or seller) posts the kept entry, forgets it once the ledger answers, keeps it when the post throws" );
		check( post.Contains( "if ( uncertainEntries.Count >= 256 ) uncertainEntries.Clear();" ), "the uncertain list is bounded (256)" );

		// --- budget in force and BudgetChanged (a264915)
		var effective = Body( gm, "EffectiveBudget()\n" );
		check( effective.Contains( "cityBudgetRecord is { } r && head != 0 && (r.Mayor == head || !rules.ResetOnNewMayor)" )
			&& effective.Contains( "rules.ClampTax( r.SalesTaxPercent )" ) && effective.Contains( "Math.Min( l.PerTick, rules.LineMax( l.Target ) )" )
			&& effective.Contains( "return (rules.SalesTaxPercent, rules.DefaultLines, true, 0);" ),
			"EffectiveBudget: the Mayor's own budget while they hold office (or any Mayor when ResetOnNewMayor is off), clamped; else the defaults" );
		var add = Body( gm, "private void AddBudgetChange( DrnCityBudgetChange change )" );
		check( add.Contains( "cityBudgetChanges.Insert( 0, change );" ) && add.Contains( "Businesses.RaiseBudget( change );" ), "AddBudgetChange logs and raises BudgetChanged" );
		var load = Body( gm, "private void LoadCityBudget()" );
		check( load.Length > 0 && !load.Contains( "AddBudgetChange" ) && !load.Contains( "RaiseBudget" ) && load.Contains( "rules.ResetOnNewMayor" ),
			"LoadCityBudget rebuilds history without raising BudgetChanged (a new Mayor resets the base when ResetOnNewMayor)" );
		var set = Body( gm, "private DrnBusinessRefusal SetCityBudget(" );
		var notMayor = set.IndexOf( "if ( mayor == 0 || mayor != CityHead ) return DrnBusinessRefusal.NotMayor;", StringComparison.Ordinal );
		var bounds = set.IndexOf( "return DrnBusinessRefusal.OutOfBounds;", StringComparison.Ordinal );
		var write = set.IndexOf( "FileMode.CreateNew", StringComparison.Ordinal );
		var failed = set.IndexOf( "catch ( Exception ) { return DrnBusinessRefusal.Unavailable; }", StringComparison.Ordinal );
		var applied = set.IndexOf( "cityBudgetRecord = record;", StringComparison.Ordinal );
		var raised = set.IndexOf( "AddBudgetChange(", StringComparison.Ordinal );
		check( notMayor >= 0 && bounds > notMayor && write > bounds && failed > write && applied > failed && raised > applied,
			"SetCityBudget: Mayor, then bounds, then a create-only write; the budget applies and BudgetChanged fires only after the write" );
		var watch = Body( gm, "private void WatchBudgetDefault( long unix )" );
		check( watch.Contains( "if ( cityBudgetSeen is { } seen && now.IsDefault && !seen.IsDefault )" ) && watch.Contains( "AddBudgetChange( DrnBusinessWire.Diff( unix, 0, \"\", true," ),
			"a fall back to the defaults (no Mayor or a new one) is raised once, as a default change" );
		check( Regex.IsMatch( biz, @"internal static void RaiseBudget\( DrnCityBudgetChange change \)\s*\{\s*try \{ BudgetChanged\?\.Invoke\( change \); \}\s*catch \( Exception e \)" ),
			"a failing BudgetChanged listener never breaks the budget change" );

		var diff = DrnBusinessWire.Diff( 50, 9, "May\tor", false, 5, new[] { ("b", 20), ("a", 10) }, 7, new[] { ("b", 20), ("c", 5) }, t => "N" + t );
		check( diff.TaxBefore == 5 && diff.TaxAfter == 7 && diff.Mayor == 9 && !diff.IsDefault
			&& diff.Lines is [{ Target: "a", Before: 10, After: 0, Name: "Na" }, { Target: "c", Before: 0, After: 5 }],
			"budget Diff: changed lines only, in target order, removed lines go to 0" );
		var log = DrnBusinessWire.UnpackBudgetLog( DrnBusinessWire.Pack( new[] { diff, DrnBusinessWire.Diff( 60, 0, "", true, 7, null, 3, null, null ) } ) );
		check( log.Count == 2 && log[0].UnixSeconds == 50 && log[0].Lines.Count == 2 && log[0].Lines[1].After == 5 && !log[0].MayorName.Contains( '\t' )
			&& log[1].IsDefault && log[1].TaxAfter == 3 && log[1].Lines.Count == 0, "budget log wire round trip (default reset rows too)" );

		Rewards( check );
		RepeatCompletion( check );
	}

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	// --- R-03 (1147e8e): treasury-paid rewards under a daily cap; over the cap nothing is posted and the caller waits
	static void Rewards( Action<bool, string> check )
	{
		var src = Source( "BusinessRewards.Server.cs" );
		var cap = Body( src, "internal int RewardsCap" );
		check( InOrder( cap, "foreach ( var (target, amount) in EffectiveBudget().Lines )",
			"if ( target == DrnBusinessRules.RewardsLine ) return Math.Clamp( amount, 0, rules.RewardsDailyCapMax );", "return rules.RewardsDailyCap;" ),
			"rewards cap: the budget in force's city.rewards line, clamped to RewardsDailyCapMax, else RewardsDailyCap" );
		var spent = Body( src, "private long RewardsSpentToday(" );
		check( InOrder( spent, "var day = unix / 86400;", "if ( day == rewardsDay ) return rewardsSpent;", "var start = day * 86400;",
			"ledger.Recent( BusinessAccounts.Treasury, 2000 )", "r.Kind == BusinessEntryKind.Reward && r.UnixSeconds >= start && r.Delta < 0", "rewardsDay = day;" ),
			"rewards spent: per UTC day (resets at 00:00 UTC), rebuilt from the treasury's Reward rows so a restart keeps it" );
		var pay = Body( src, "internal DrnBusinessRefusal BusinessReward(" );
		check( InOrder( pay, "if ( LoadedBusinessBook is null || BusinessLedger is not { } ledger ) return DrnBusinessRefusal.Unavailable;",
			"if ( RetryUncertain( receipt ) is { } retried ) return retried;", "!ProfileReady( player ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;",
			"BusinessPayouts.Reward( player.SteamId.Value, amount, receipt, unix );", "if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;",
			"if ( RewardsSpentToday( ledger, unix ) + amount > RewardsCap ) return DrnBusinessRefusal.OverCap;", "var result = PostBusiness( entry );",
			"if ( result == BankPostResult.Applied )", "rewardsSpent += amount;", "return Refusal( result, DrnBusinessRefusal.NotEnoughFunds );" ),
			"reward: resend first, ready player and a receipt, cap checked before posting, counted only when applied" );
		check( Regex.Matches( pay, @"rewardsSpent\s*\+=" ).Count == 1, "reward: counted once" );
		var biz = Source( "Businesses.Server.cs" );
		check( biz.Contains( "internal static DrnBusinessRefusal PayReward( Connection player, int amount, Guid receipt ) =>\n\t\t\tHost?.BusinessReward( player, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;" )
			&& biz.Contains( "internal static int RewardsCap => Host?.RewardsCap ?? 0;" ), "Businesses.PayReward and RewardsCap: host only, Unavailable and 0 elsewhere" );
		var reward = BusinessPayouts.Reward( 77, 300, Guid.NewGuid(), 5 );
		check( reward?.Kind == BusinessEntryKind.Reward && BusinessPayouts.DeltaFor( reward, BusinessAccounts.Treasury ) == -300
			&& BusinessPayouts.Reward( 77, 0, Guid.NewGuid(), 5 ) is null && BusinessPayouts.Reward( 77, DrnBusinessRules.MaxAmount + 1, Guid.NewGuid(), 5 ) is null,
			"reward entry: the treasury pays, amount within 1..MaxAmount" );
	}

	// --- P-20: a repeated or resent completion pays once (contracts 5180e42; Services' deliveries use the same receipts)
	static void RepeatCompletion( Action<bool, string> check )
	{
		var pay = Body( Source( "BusinessContracts.Server.cs" ), "private DrnBusinessRefusal ContractPay(" );
		check( InOrder( pay, "businessBook.Check( c.Business, account, CityHead, DrnBusinessPermission.Hire, out var record, out _ );",
			"if ( RetryUncertain( c.Id ) is { } retried )", "if ( retried == DrnBusinessRefusal.None ) businessContracts.MarkPaid( c.Id, unix );", "return retried;",
			"if ( (refusal = businessContracts.CanPay( c.Id )) != DrnBusinessRefusal.None ) return refusal;",
			"BusinessPayouts.Contract( record, c.Contractor, c.Pay, c.Id, account, unix );", "var result = PostBusiness( entry );",
			"if ( refusal != DrnBusinessRefusal.None ) return refusal;", "businessContracts.MarkPaid( c.Id, unix );", "if ( result == BankPostResult.Applied )",
			"businessBook.Log(", "AfterPay( entry );", "Reply( contractor," ),
			"contract done: Hire, an uncertain post resent with the contract id, only an active contract, receipt = contract id, closed even on Repeated; log, AfterPay and the message only when applied" );
		check( Regex.Matches( pay, @"PostBusiness\(" ).Count == 1 && !pay.Contains( "Guid.NewGuid()" ), "contract done: one post, never a fresh receipt" );
		check( Regex.IsMatch( Source( "GameManager.Business.Server.cs" ), @"BankPostResult\.Applied or BankPostResult\.Repeated => DrnBusinessRefusal\.None," ),
			"a repeated receipt answers None (already paid), never a second payment" );
		var a = BusinessPayouts.Receipt( "services/delivery/abc" );
		check( a == BusinessPayouts.Receipt( "services/delivery/abc" ) && a != BusinessPayouts.Receipt( "services/delivery/abd" ) && a != Guid.Empty,
			"receipts from a key are stable, so a resent delivery maps to the same ledger receipt" );
	}
}
