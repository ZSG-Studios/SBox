using DarkRPNext;

// Sale by trade (Business-Plan section 2): on-duty staff of a staffed store offer one stocked product to a player standing
// beside them. The buyer's store screen opens with that row; for 60 s they may buy it where they stand, through the usual
// quote and confirm, with the offering staff member as the seller (cut and stock as any staffed sale).
public sealed partial class GameManager
{

	private sealed record StoreTrade( Guid Site, string Product, Guid Seller, double Until );
	private readonly Dictionary<Guid, StoreTrade> storeTrades = new();

	private void StoreTradeOnHost( Connection caller, string buyerName, string productId, Guid request = default )
	{
		// The console command answers in the private reply; the store screen (a request id) gets StoreTradeResult.
		void Answer( DrnStoreRefusal why, string text, string buyer = "" )
		{
			if ( request == Guid.Empty ) { Reply( caller, text ?? DrnStoreRules.Reason( why ) ); return; }
			if ( caller is null || !Connection.All.Contains( caller ) ) return;
			using ( Rpc.FilterInclude( caller ) ) ReceiveStoreTradeResult( caller.Id, request, (byte)why, productId ?? "", buyer ?? "" );
		}
		var refusal = StoreActor( caller, out var pawn, out _, out _ );
		if ( refusal == DrnStoreRefusal.Busy ) return;
		if ( refusal != DrnStoreRefusal.None ) { Answer( refusal, null ); return; }
		var spawn = storeSpawns.Where( x => x.Site.IsValid() && x.Site.Scene == Scene )
			.Select( x => (Spawn: x, Distance: x.Site.WorldPosition.Distance( pawn.WorldPosition )) )
			.Where( x => x.Distance <= DrnStoreRules.StaffServeDistance )
			.OrderBy( x => x.Distance ).Select( x => x.Spawn ).FirstOrDefault();
		if ( spawn is null ) { Answer( DrnStoreRefusal.TooFar, "Stand in the store you work at, near its counter." ); return; }
		if ( spawn.Spec.Kind == DrnStoreKind.Car ) { Answer( DrnStoreRefusal.NotListed, "Cars are sold at the counter." ); return; }
		if ( spawn.Site.Mode != DrnStoreMode.Staffed ) { Answer( DrnStoreRefusal.Closed, "Trades work only while staff run the store." ); return; }
		if ( !StoreTradeSeller( spawn, caller ) ) { Answer( DrnStoreRefusal.NoPermission, null ); return; }

		var name = (buyerName ?? "").Trim();
		var matches = name.Length == 0 ? new List<Connection>() : Connection.All.Where( c => c is not null && !ReferenceEquals( c, caller )
			&& (c.SteamId.Value.ToString() == name || (c.DisplayName ?? "").Contains( name, StringComparison.OrdinalIgnoreCase )) ).ToList();
		if ( matches.Count == 0 ) { Answer( DrnStoreRefusal.NoBuyer, "No player by that name is online." ); return; }
		if ( matches.Count > 1 ) { Answer( DrnStoreRefusal.NoBuyer, "Several players match that name; type more of it." ); return; }
		var buyer = matches[0];
		var buyerPawn = FindLivePlayer( buyer );
		var profile = Accounts.Get( buyer.Id );
		if ( profile is null || !buyerPawn.IsValid() || buyerPawn.Health <= 0
			|| buyerPawn.WorldPosition.Distance( pawn.WorldPosition ) > StoreTradeDistance )
		{
			Answer( DrnStoreRefusal.NoBuyer, "Stand next to the player you're selling to.", buyer.DisplayName );
			return;
		}

		var rows = StoreRows( spawn, profile ).Where( r => r.ProductId == productId ).ToList();
		if ( rows.Count == 0 ) { Answer( DrnStoreRefusal.OutOfStock, null, buyer.DisplayName ); return; }
		storeTrades[buyer.Id] = new StoreTrade( spawn.Site.SiteKey, productId, caller.Id, RealTime.NowDouble + StoreTradeSeconds );
		var site = spawn.Site;
		using ( Rpc.FilterInclude( buyer ) )
			ReceiveStoreOpened( buyer.Id, site.SiteKey, site.DisplayTitle, (byte)site.Kind, (byte)site.Mode, site.Markup, DrnStoreRules.Pack( rows ) );
		Answer( DrnStoreRefusal.None, $"Offered {rows[0].Name} for ${rows[0].Price} to {buyer.DisplayName}. They have {StoreTradeSeconds:0} seconds to buy it.", buyer.DisplayName );
		Reply( buyer, $"{caller.DisplayName} offers you {rows[0].Name} for ${rows[0].Price}." );
	}

	private bool StoreTradeSeller( StoreSpawn spawn, Connection seller )
	{
		var staff = StoreBusinessStaff.Current;
		if ( staff is null || spawn.Site.BusinessId is not { } id ) return false;
		try { return staff.CanSell( id, seller ); }
		catch ( Exception error )
		{
			Log.Error( error );
			return false;
		}
	}

	/// <summary>The store <paramref name="buyer"/> may buy <paramref name="productId"/> from by a live trade, with its seller,
	/// or null: the trade is unexpired, the seller still may sell, stands in the store and beside the buyer.</summary>
	private StoreSpawn TradeStore( Connection buyer, Player pawn, Guid siteKey, string productId, out Connection seller )
	{
		seller = null;
		if ( buyer is null || !pawn.IsValid() || !storeTrades.TryGetValue( buyer.Id, out var trade ) ) return null;
		if ( RealTime.NowDouble > trade.Until ) { storeTrades.Remove( buyer.Id ); return null; }
		if ( trade.Site != siteKey || trade.Product != productId ) return null;
		var spawn = SpawnFor( siteKey );
		if ( spawn is null || spawn.Site.Mode != DrnStoreMode.Staffed || spawn.Spec.Kind == DrnStoreKind.Car ) return null;
		var c = Connection.Find( trade.Seller );
		var at = c is null ? null : FindLivePlayer( c );
		if ( !at.IsValid() || at.Health <= 0 || at.WorldPosition.Distance( pawn.WorldPosition ) > StoreTradeDistance
			|| at.WorldPosition.Distance( spawn.Site.WorldPosition ) > DrnStoreRules.StaffServeDistance || !StoreTradeSeller( spawn, c ) ) return null;
		seller = c;
		return spawn;
	}
}

public sealed partial class GameManager
{
	// From the store file (TradeSeconds, TradeDistance); the defaults when it isn't loaded.
	private float StoreTradeDistance => storeConfig?.TradeDistance ?? StoreSites.DefaultTradeDistance;
	private double StoreTradeSeconds => storeConfig?.TradeSeconds ?? StoreSites.DefaultTradeSeconds;
}
