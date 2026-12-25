using System.Text.Json;
using System.Text.RegularExpressions;
using DarkRPNext;

// Stores: staffed sales (a4d5f83, b53d414). A staffed store keeps its stock and staff prices in a create-only journal
// (drn_stores/<site>/<seq>.json), every row keyed by a receipt; the buyer pays through the shop journal first, then one
// Sold row by purchase receipt, then the sale is credited by its settlement receipt, retried until Credited or Refused.
var failures = 0;
var count = 0;
void Check( bool ok, string what )
{
	count++;
	if ( ok ) return;
	failures++;
	Console.WriteLine( "FAIL " + what );
}

Rules();
Journal();
HostOrder();
SiteChecks.Run( Check );
SaleChecks.Run( Check );
StockRpcChecks.Run( Check );
ShipmentChecks.Run( Check );
LotChecks.Run( Check );
AddonApiChecks.Run( Check );
RpStoresChecks.Run( Check );
Console.WriteLine( failures == 0 ? $"Stores passed {count} checks" : $"{failures} of {count} stores checks FAILED" );
return failures == 0 ? 0 : 1;

void Rules()
{
	Check( DrnStoreRules.Price( 100, 25 ) == 125 && DrnStoreRules.Price( 10, 25 ) == 13 && DrnStoreRules.Price( 1, 25 ) == 2
		&& DrnStoreRules.Price( 3, 75 ) == 6 && DrnStoreRules.Price( 4, 0 ) == 4, "price is base plus the markup rounded up" );
	Check( DrnStoreRules.Price( 0, 25 ) is null && DrnStoreRules.Price( -5, 25 ) is null && DrnStoreRules.Price( int.MaxValue, 25 ) is null
		&& DrnStoreRules.Price( 10, DrnStoreRules.MaxMarkup + 1 ) is null && DrnStoreRules.Price( 10, -1 ) is null,
		"no price for nothing, an overflow or a markup outside 0-" + DrnStoreRules.MaxMarkup );
	foreach ( var (b, m) in new[] { (1, 1), (7, 33), (100, 25), (999, 75), (12345, 200) } )
		Check( DrnStoreRules.MarkupShare( b, m ) == DrnStoreRules.Price( b, m ) - b, $"markup share is price minus base ({b} at {m}%)" );
	// Staff price bounds: [base, base + StaffMaxMarkup%] (GameManager.Stores.Server.cs StaffPriceCeiling).
	Check( DrnStoreRules.DefaultStaffMaxMarkup == 100 && DrnStoreRules.Price( 250, DrnStoreRules.DefaultStaffMaxMarkup ) == 500,
		"by default staff may charge up to twice the base price" );
	Check( DrnStoreRules.NpcSells( DrnStoreMode.City ) && DrnStoreRules.NpcSells( DrnStoreMode.OwnerAway )
		&& !DrnStoreRules.NpcSells( DrnStoreMode.Staffed ) && !DrnStoreRules.NpcSells( DrnStoreMode.Grace ) && !DrnStoreRules.NpcSells( DrnStoreMode.Closed ),
		"the NPC sells only while nobody is on duty" );
	Check( DrnStoreRules.NpcMarkup( DrnStoreMode.City, 70 ) == 25 && DrnStoreRules.NpcMarkup( DrnStoreMode.OwnerAway, 70 ) == 70
		&& DrnStoreRules.NpcMarkup( DrnStoreMode.Staffed, 70 ) is null, "unowned: city +25%; owner away: the owner's markup; staffed: staff prices" );
	Check( DrnStoreRules.Next( DrnStoreMode.City, 0, false, 1, 10, 60 ) == (DrnStoreMode.Staffed, 0), "staff on duty take over at once" );
	Check( DrnStoreRules.Next( DrnStoreMode.Staffed, 0, true, 0, 10, 60 ) == (DrnStoreMode.Grace, 70), "the last one off duty starts the grace" );
	Check( DrnStoreRules.Next( DrnStoreMode.Grace, 70, true, 0, 69.9, 60 ) == (DrnStoreMode.Grace, 70)
		&& DrnStoreRules.Next( DrnStoreMode.Grace, 70, true, 0, 70, 60 ) == (DrnStoreMode.OwnerAway, 0)
		&& DrnStoreRules.Next( DrnStoreMode.Grace, 70, false, 0, 71, 60 ) == (DrnStoreMode.City, 0), "after the grace the NPC returns" );
	Check( DrnStoreRules.Next( DrnStoreMode.Staffed, 0, false, 0, 10, 0 ) == (DrnStoreMode.City, 0)
		&& DrnStoreRules.Next( DrnStoreMode.Staffed, 0, false, 0, 10, double.NaN ) == (DrnStoreMode.City, 0), "no grace: the NPC returns at once" );
	var stock = new[] { new DrnStoreStockRow( "drn.apple", "Apple\tred", 10, 15, 20, 3 ), new DrnStoreStockRow( "drn.pear", "Pear", 5, 5, 10, 0 ) };
	var back = DrnStoreRules.UnpackStock( DrnStoreRules.PackStock( stock ) );
	Check( back.Count == 2 && back[0].ProductId == "drn.apple" && back[0].Price == 15 && back[0].MaxPrice == 20 && back[0].Stock == 3
		&& !back[0].Name.Contains( '\t' ) && back[1].Stock == 0, "stock rows round-trip, names without tabs" );
	var rows = DrnStoreRules.Unpack( DrnStoreRules.Pack( [new DrnStoreRow( "drn.apple", "Apple", 15, 5, 1, 3 )] ) );
	Check( rows is [{ Stock: 3, Price: 15 }], "shelf rows carry their stock" );
}

void Journal()
{
	var data = FileSystem.Data;
	data.Clear();
	const string apple = "drn.apple", pear = "drn.pear";
	var stock = new StoreStock( "downtown.general1" );
	Check( stock.Append( StoreStockKind.Restock, apple, 5, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Failed, "nothing changes before the journal is read" );
	Check( stock.Load( out var error ) && error is null && stock.Ready && stock.Units( apple ) == 0, "an empty store loads with no stock" );
	var restock = Guid.NewGuid();
	Check( stock.Append( StoreStockKind.Restock, apple, 5, 0, restock, 1 ) == StoreStockResult.Applied && stock.Units( apple ) == 5, "a restock adds units" );
	Check( stock.Append( StoreStockKind.Restock, apple, 5, 0, restock, 1 ) == StoreStockResult.Repeated && stock.Units( apple ) == 5,
		"a retried restock with the same receipt counts once" );
	Check( stock.Append( StoreStockKind.Price, apple, 0, 18, Guid.NewGuid(), 1 ) == StoreStockResult.Applied && stock.StaffPrice( apple ) == 18
		&& stock.StaffPrice( pear ) is null, "staff set a shelf price; an unpriced product has none" );
	var sale = Guid.NewGuid();
	Check( stock.Append( StoreStockKind.Sold, apple, -1, 18, sale, 2 ) == StoreStockResult.Applied && stock.Units( apple ) == 4 && stock.Seen( sale ),
		"one sale takes one unit, keyed by the buyer's receipt" );
	Check( stock.Append( StoreStockKind.Sold, apple, -1, 18, sale, 2 ) == StoreStockResult.Repeated && stock.Units( apple ) == 4,
		"the same sale again is Repeated" );
	Check( stock.Append( StoreStockKind.Sold, pear, -1, 5, Guid.NewGuid(), 2 ) == StoreStockResult.Refused, "nothing to sell: refused, never below zero" );
	Check( stock.Append( StoreStockKind.Sold, apple, -2, 18, Guid.NewGuid(), 2 ) == StoreStockResult.Refused
		&& stock.Append( StoreStockKind.Restock, apple, 0, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Refused
		&& stock.Append( StoreStockKind.Restock, apple, StoreStock.MaxUnits, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Refused
		&& stock.Append( StoreStockKind.Price, apple, 0, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Refused
		&& stock.Append( StoreStockKind.Restock, "Not An Id", 1, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Refused
		&& stock.Append( StoreStockKind.Restock, apple, 1, 0, Guid.Empty, 1 ) == StoreStockResult.Refused
		&& stock.Append( (StoreStockKind)9, apple, 1, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Refused,
		"sales take exactly one, restocks add at least one up to the cap, prices are positive, ids valid, receipts set" );
	var written = data.Files.Count;
	Check( written == 3 && data.Files.Keys.All( k => Regex.IsMatch( k, @"^drn_stores/downtown\.general1/\d{10}\.json$" ) ),
		"each applied change is one row file; refusals and repeats write nothing" );

	var again = new StoreStock( "downtown.general1" );
	Check( again.Load( out _ ) && again.Units( apple ) == 4 && again.StaffPrice( apple ) == 18 && again.Seen( sale ) && again.Seen( restock ),
		"a restart replays the same stock, prices and receipts" );
	Check( again.Append( StoreStockKind.Sold, apple, -1, 18, sale, 2 ) == StoreStockResult.Repeated, "and still knows the sale" );

	// Storage errors: the row may or may not exist, so the store stops until it reloads.
	data.FailNextWrite = true;
	Check( again.Append( StoreStockKind.Sold, apple, -1, 18, Guid.NewGuid(), 2 ) == StoreStockResult.Failed && !again.Ready && again.Units( apple ) == 4,
		"a failed write stops the store without changing its stock" );
	Check( again.Append( StoreStockKind.Restock, apple, 1, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Failed, "and refuses changes until reloaded" );
	var lost = Guid.NewGuid();
	Check( again.Load( out _ ) && again.Ready, "a reload starts it again" );
	data.WriteThenFail = true;
	Check( again.Append( StoreStockKind.Sold, apple, -1, 18, lost, 2 ) == StoreStockResult.Failed && !again.Ready, "a lost acknowledgement stops it too" );
	Check( again.Load( out _ ) && again.Units( apple ) == 3 && again.Seen( lost ), "the reload finds the row that did land" );
	Check( again.Append( StoreStockKind.Sold, apple, -1, 18, lost, 2 ) == StoreStockResult.Repeated && again.Units( apple ) == 3,
		"so the retried sale is not taken twice" );
	var stale = new StoreStock( "downtown.general1" );
	stale.Load( out _ );
	Check( again.Append( StoreStockKind.Restock, apple, 1, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Applied
		&& stale.Append( StoreStockKind.Restock, apple, 1, 0, Guid.NewGuid(), 1 ) == StoreStockResult.Failed && !stale.Ready,
		"rows are create-only: a stale copy never overwrites the next sequence number" );

	// A damaged journal stops the store instead of guessing.
	var files = data.Files.Keys.OrderBy( k => k, StringComparer.Ordinal ).ToArray();
	var original = data.Files[files[0]];
	void Damaged( string text, string what, bool named = true )
	{
		data.Files[files[0]] = text;
		var store = new StoreStock( "downtown.general1" );
		Check( !store.Load( out var why ) && !store.Ready && !string.IsNullOrEmpty( why ) && (!named || why.Contains( files[0] )), "a damaged row stops the store with a reason: " + what );
		data.Files[files[0]] = original;
	}
	Damaged( "{", "malformed json (the reader's own message)", named: false );
	Damaged( original.Replace( "\"Version\":1", "\"Version\":2" ), "unknown version" );
	Damaged( original.Replace( "\"Seq\":1", "\"Seq\":7" ), "sequence not matching its file name" );
	Damaged( original.Replace( "\"Delta\":5", "\"Delta\":-5" ), "a restock that takes units" );
	var row = JsonSerializer.Deserialize<StoreStockRow>( data.Files[files[2]] );
	data.Files["drn_stores/downtown.general1/0000000099.json"] = JsonSerializer.Serialize( row with { Seq = 99 } );
	Check( !new StoreStock( "downtown.general1" ).Load( out _ ), "a row repeating an earlier receipt stops the store" );
	data.Files.Remove( "drn_stores/downtown.general1/0000000099.json" );
	Check( new StoreStock( "downtown.general1" ).Load( out _ ), "the journal is whole again" );
	Check( new StoreStock( "downtown.gun1" ).Load( out _ ) && new StoreStock( "downtown.gun1" ).Units( apple ) == 0, "each store has its own journal" );
}

void HostOrder()
{
	string Read( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );
	var host = Read( "GameManager.Stores.Server.cs" );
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
			if ( i < 0 ) { Check( false, $"{label}: missing or out of order: {step}" ); return; }
			at = i + step.Length;
		}
		Check( true, label );
	}
	InOrder( host, "confirm: the quoted staffed seller is still the nearest on duty, the listing unchanged, then the buyer pays, then stock and credit",
		"var staffed = offer.Mode == DrnStoreMode.Staffed;", "seller = Connection.Find( offer.Seller );",
		"!ReferenceEquals( tradeSeller ?? StoreSeller( spawn, caller ), seller ) ) { Fail( DrnStoreRefusal.NoStaff ); return; }",
		"if ( !StillListed() ) { Fail( staffed && spawn.Stock?.Units( id ) <= 0 ? DrnStoreRefusal.OutOfStock : DrnStoreRefusal.Changed ); return; }",
		"purchased = Accounts.TryPurchase( caller.Id, id, offer.Cost,", "ProfileUnavailable( caller );", "return;",
		"if ( !purchased ) { Fail( DrnStoreRefusal.Declined ); return; }",
		"if ( staffed )", "PayStaffedSale( spawn, offer, seller, quote.Receipt, id );", "StoreRecordSale( seller.SteamId.Value );", "else PayStoreMarkup( offer, quote.Receipt, id );" ); // f376fe5: the Activities Sale metric follows the staffed payment
	Check( host.Contains( "private int? StaffPriceCeiling( int baseCost ) => DrnStoreRules.Price( baseCost, storeConfig?.StaffMaxMarkup ?? DrnStoreRules.DefaultStaffMaxMarkup );" ),
		"staff prices are capped at base + StaffMaxMarkup%" );
	Check( Regex.IsMatch( Body( "private static Guid StoreSettlementReceipt(" ),
		@"\Aprivate static Guid StoreSettlementReceipt\(\s*Guid purchase\s*\)\s*\{\s*var bytes = purchase\.ToByteArray\(\);\s*bytes\[7\] \^= 0xC0;\s*return new Guid\(\s*bytes\s*\);\s*\z" ),
		"settlement derives from the purchase by changing only the v4 version nibble to v8" );
	InOrder( Body( "private void PayStaffedSale(" ), "staffed sale: stock uses the purchase receipt and queued credit keeps the derived settlement receipt",
		"spawn.Stock?.Append( StoreStockKind.Sold, productId, -1, offer.Cost, receipt, seller.SteamId.Value )",
		"new StoreCredit( offer.BusinessId, seller.Id, offer.Cost, StoreSettlementReceipt( receipt ),",
		"if ( TryStoreCredit( credit, seller ) == StoreCreditResult.Retry )", "storeCredits.Add( credit with { NextTry =" );
	InOrder( Body( "private static void PayStoreMarkup(" ), "City and other NPC markup derive settlement from the same purchase receipt before crediting",
		"DrnStoreRules.MarkupShare( offer.Base, offer.Markup )", "if ( share <= 0 ) return;",
		"var settlement = StoreSettlementReceipt( receipt );", "business.CreditMarkup( offer.BusinessId, share, settlement )" );
	var tryCredit = Body( "private static StoreCreditResult TryStoreCredit(" );
	Check( tryCredit.Contains( "CreditSaleOnce( credit.BusinessId, seller, credit.Amount, credit.Receipt ) ?? StoreCreditResult.Retry" )
		&& Regex.IsMatch( tryCredit, @"catch \( Exception error \)\s*\{\s*Log\.Error\( error \);\s*result = StoreCreditResult\.Retry;" ),
		"no business side yet or an exception: retry with the same receipt" );
	var retry = Body( "private void RetryStoreCredits(" );
	Check( retry.Contains( "TryStoreCredit( credit, Connection.Find( credit.Seller ) ) != StoreCreditResult.Retry ) { storeCredits.RemoveAt( i ); continue; }" )
		&& !retry.Contains( "credit.Seller ) is null" ),
		"retries continue after the seller leaves (Business credits without a cut) and stop on Credited or Refused (b53d414)" );
	Check( retry.Contains( "if ( credit.Tries + 1 >= StoreCreditTries )" ) && host.Contains( "private const int StoreCreditTries = 30;" )
		&& host.Contains( "private const double StoreCreditRetrySeconds = 10;" ), "retries are bounded (30 tries, 10 s apart) and logged with the receipt" );
	var seam = Read( "StoreBusiness.Server.cs" );
	Check( Regex.IsMatch( seam, @"StoreCreditResult CreditSaleOnce\( string businessId, Connection seller, int amount, Guid receipt \) =>\s*CreditSale\( businessId, seller, amount, receipt \) \? StoreCreditResult\.Credited : StoreCreditResult\.Retry;" )
		&& seam.Contains( "internal enum StoreCreditResult { Credited, Retry, Refused }" ),
		"an adapter without CreditSaleOnce maps a failed credit to Retry, never to Refused" );
}
