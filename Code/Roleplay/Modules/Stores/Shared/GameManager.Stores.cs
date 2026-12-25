using DarkRPNext;

// Stores client API and wire: open a store (Use on its counter or clerk), review one unit, confirm or cancel.
// The dedicated host answers from Modules/Stores/Server/GameManager.Stores.Server.cs; the editor dev session from
// GameManager.Stores.Dev.cs. Requests carry only ids: the host resolves the buyer from Rpc.Caller, checks life,
// range and line of sight to the counter, prices the row itself and settles through the profile journal.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>The host accepted Use on a store: open the store screen with this catalogue.</summary>
	internal static event Action<DrnStoreSnapshot> StoreOpened;

	/// <summary>A store request was refused: the site or request id it named, and why (<see cref="DrnStoreRules.Reason"/>).</summary>
	internal static event Action<Guid, DrnStoreRefusal> StoreRefused;

	/// <summary>Private review of one unit: request, product, price, single-use code for <see cref="ConfirmStorePurchase"/>.</summary>
	internal static event Action<Guid, string, int, Guid> StoreReviewReply;

	/// <summary>Outcome of a confirmation: code, bought, refusal (None when bought), product.</summary>
	internal static event Action<Guid, bool, DrnStoreRefusal, string> StorePurchaseResult;
#endif

	/// <summary>Ask the host to open this store for the local player (Use). Answered by <c>StoreOpened</c> or <c>StoreRefused</c>.</summary>
	internal static void RequestStoreOpen( Guid site )
	{
		if ( site != Guid.Empty ) Current?.RequestStoreSession( site );
	}

	/// <summary>Quote one unit at this store. Answered by <c>StoreReviewReply</c> or <c>StoreRefused</c> with <paramref name="request"/>.
	/// Nothing is charged until <see cref="ConfirmStorePurchase"/>.</summary>
	internal static void RequestStoreReview( Guid site, string productId, Guid request )
	{
		if ( site != Guid.Empty && request != Guid.Empty && AddonMetadata.ValidId( productId ) )
			Current?.RequestStoreQuote( site, productId, request );
	}

	/// <summary>Buy the reviewed unit. Answered by <c>StorePurchaseResult</c>. A code works once, within 30 seconds.</summary>
	internal static void ConfirmStorePurchase( Guid code )
	{
		if ( code != Guid.Empty ) Current?.RequestStoreConfirm( code );
	}

	/// <summary>Withdraw the pending review with this code.</summary>
	internal static void CancelStoreReview( Guid code )
	{
		if ( code != Guid.Empty ) Current?.RequestStoreCancel( code );
	}

	[Rpc.Host]
	private void RequestStoreSession( Guid site )
	{
#if SERVER
		OpenStoreOnHost( Rpc.Caller, site );
#else
		DevStoreOpen( Rpc.Caller, site );
#endif
	}

	[Rpc.Host]
	private void RequestStoreQuote( Guid site, string productId, Guid request )
	{
		if ( site == Guid.Empty || request == Guid.Empty || !AddonMetadata.ValidId( productId ) ) return;
#if SERVER
		StoreQuoteOnHost( Rpc.Caller, site, productId, request );
#else
		DevStoreQuote( Rpc.Caller, site, productId, request );
#endif
	}

	[Rpc.Host]
	private void RequestStoreConfirm( Guid code )
	{
		if ( code == Guid.Empty ) return;
#if SERVER
		StoreConfirmOnHost( Rpc.Caller, code );
#else
		DevStoreConfirm( Rpc.Caller, code );
#endif
	}

	[Rpc.Host]
	private void RequestStoreCancel( Guid code )
	{
		if ( code == Guid.Empty ) return;
#if SERVER
		StoreCancelOnHost( Rpc.Caller, code );
#else
		DevStoreCancel( Rpc.Caller, code );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreOpened( Guid recipient, Guid site, string title, byte kind, byte mode, int markup, string rows )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || site == Guid.Empty
			|| kind > (byte)DrnStoreKind.Car || mode > (byte)DrnStoreMode.Closed ) return;
		StoreOpened?.Invoke( new DrnStoreSnapshot( site, title is { Length: > 0 and <= 64 } ? title : DrnStoreRules.KindName( (DrnStoreKind)kind ),
			(DrnStoreKind)kind, (DrnStoreMode)mode, Math.Clamp( markup, 0, DrnStoreRules.MaxMarkup ), DrnStoreRules.Unpack( rows ) ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreRefusal( Guid recipient, Guid request, byte refusal )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;
		StoreRefused?.Invoke( request, refusal <= (byte)DrnStoreRules.LastRefusal ? (DrnStoreRefusal)refusal : DrnStoreRefusal.Unavailable );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreReview( Guid recipient, Guid request, string productId, int cost, Guid code )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty || code == Guid.Empty
			|| cost <= 0 || !AddonMetadata.ValidId( productId ) ) return;
		StoreReviewReply?.Invoke( request, productId, cost, code );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStorePurchase( Guid recipient, Guid code, bool bought, byte refusal, string productId )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || code == Guid.Empty ) return;
		StorePurchaseResult?.Invoke( code, bought, refusal <= (byte)DrnStoreRules.LastRefusal ? (DrnStoreRefusal)refusal
			: DrnStoreRefusal.Unavailable, AddonMetadata.ValidId( productId ) ? productId : "" );
#endif
	}

#if !SERVER
	// Editor dev session hooks (GameManager.Stores.Dev.cs). Removed by the compiler where no implementation is built.
	partial void DevStoreOpen( Connection caller, Guid site );
	partial void DevStoreQuote( Connection caller, Guid site, string productId, Guid request );
	partial void DevStoreConfirm( Connection caller, Guid code );
	partial void DevStoreCancel( Connection caller, Guid code );
#endif
}

// Staff site editing commands. The host checks Admin and answers in the private reply.
public sealed partial class GameManager
{
	[ConCmd( "rp_store_add", Help = "Staff: add a store where you look. rp_store_add <general|gun|hardware|armour|car> <area.name> [\"Title\"]" )]
	public static void StoreAdd( string kind = "", string id = "", string title = "" ) => Current?.RequestStoreEdit( "add", kind, id, title );

	[ConCmd( "rp_store_remove", Help = "Staff: remove a store by id. rp_store_remove <area.name>" )]
	public static void StoreRemove( string id = "" ) => Current?.RequestStoreEdit( "remove", "", id, "" );

	[ConCmd( "rp_store_list", Help = "Staff: list this map's stores with their state." )]
	public static void StoreList() => Current?.RequestStoreEdit( "list", "", "", "" );

	[ConCmd( "rp_store_reload", Help = "Staff: reload darkrp/stores/<map>.json and respawn the stores." )]
	public static void StoreReload() => Current?.RequestStoreEdit( "reload", "", "", "" );

	[Rpc.Host]
	private void RequestStoreEdit( string action, string kind, string id, string title )
	{
		if ( action is not ("add" or "remove" or "list" or "reload") || kind is not { Length: <= 16 } || id is not { Length: <= 65 }
			|| title is not { Length: <= 64 } ) return;
#if SERVER
		switch ( action )
		{
			case "add": StoreAddOnHost( Rpc.Caller, kind, id, title ); break;
			case "remove": StoreRemoveOnHost( Rpc.Caller, id ); break;
			case "list": StoreListOnHost( Rpc.Caller ); break;
			default: StoreReloadOnHost( Rpc.Caller ); break;
		}
#else
		DevStoreEdit( Rpc.Caller, action, kind, id, title );
#endif
	}

#if !SERVER
	partial void DevStoreEdit( Connection caller, string action, string kind, string id, string title );
#endif
}

// The owner of a founded store places or moves its counter (GameManager.StoreCounter.Server.cs).
public sealed partial class GameManager
{
	[ConCmd( "rp_store_counter", Help = "Store owners: put your founded store's counter where you look, inside your building." )]
	public static void StoreCounterCommand() => Current?.RequestStoreCounter();

	[Rpc.Host]
	private void RequestStoreCounter()
	{
#if SERVER
		StoreCounterOnHost( Rpc.Caller );
#endif
	}
}

// Store staff commands: on-duty staff of the store they stand in. Business decides the permission; the host checks
// range, prices, the business account and the stock book, and answers in the private reply.
public sealed partial class GameManager
{
	[ConCmd( "rp_store_stock", Help = "Store staff: list this store's stock and prices." )]
	public static void StoreStockCommand() => Current?.RequestStoreStaff( "stock", "", 0 );

	[ConCmd( "rp_store_restock", Help = "Store staff: buy stock wholesale from the business account. rp_store_restock <product> <units>" )]
	public static void StoreRestockCommand( string product = "", int units = 0 ) => Current?.RequestStoreStaff( "restock", product, units );

	[ConCmd( "rp_store_price", Help = "Store staff: set what a product sells for while staff serve. rp_store_price <product> <price>" )]
	public static void StorePriceCommand( string product = "", int price = 0 ) => Current?.RequestStoreStaff( "price", product, price );

	[ConCmd( "rp_store_shelf", Help = "Store staff: place a shelf for a product where you look. rp_store_shelf <product>" )]
	public static void StoreShelfCommand( string product = "" ) => Current?.RequestStoreStaff( "shelf", product, 0 );

	[ConCmd( "rp_store_unshelf", Help = "Store staff: remove the store shelf you look at." )]
	public static void StoreUnshelfCommand() => Current?.RequestStoreStaff( "unshelf", "", 0 );

	[ConCmd( "rp_store_trade", Help = "Store staff: offer a stocked product to the player beside you. rp_store_trade <player> <product>" )]
	public static void StoreTradeCommand( string player = "", string product = "" ) => Current?.RequestStoreTrade( player, product );

	[Rpc.Host]
	private void RequestStoreTrade( string buyer, string productId )
	{
#if SERVER
		if ( string.IsNullOrWhiteSpace( buyer ) || buyer.Length > 64 || !AddonMetadata.ValidId( productId ) ) return;
#else
		if ( !DevStoreBuyerValid( buyer ) || !AddonMetadata.ValidId( productId ) ) return;
#endif
#if SERVER
		StoreTradeOnHost( Rpc.Caller, buyer, productId );
#else
		DevStoreTrade( Rpc.Caller, productId, Guid.Empty );
#endif
	}

	[Rpc.Host]
	private void RequestStoreStaff( string action, string productId, int amount )
	{
		if ( action is not ("stock" or "restock" or "price" or "shelf" or "unshelf") ) return;
		var named = action is not ("restock" or "price" or "shelf") || AddonMetadata.ValidId( productId );
#if SERVER
		if ( !named ) Reply( Rpc.Caller, "Name the product by its id, as the store screen shows it." );
		else StoreStaffOnHost( Rpc.Caller, action, productId ?? "", amount );
#else
		if ( !DrnDevSession.Active || !named ) return;
		DevStoreStaff( Rpc.Caller, action, productId ?? "", amount );
#endif
	}

#if !SERVER
	partial void DevStoreStaff( Connection caller, string action, string productId, int amount );
	partial void DevStoreTrade( Connection caller, string productId, Guid request );
#endif
}

// Structured staff stock for the store screen and the business manager's Stock tab. Keyed by business id, so the
// manager page can read it from anywhere: Business decides the permission (Stock or Prices, and its own duty rule);
// the host never trusts the client's prices, units or bounds.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Every product a store may sell, with base, current and highest staff price and units in stock.</summary>
	internal static event Action<Guid, string, IReadOnlyList<DrnStoreStockRow>> StoreStockReply;

	/// <summary>Outcome of a restock or price change: request, refusal (None when done), product.</summary>
	internal static event Action<Guid, DrnStoreRefusal, string> StoreStaffResult;
#endif

	/// <summary>Ask for a store's stock by business id. Answered by <c>StoreStockReply</c>, or <c>StoreStaffResult</c> on refusal.</summary>
	internal static void RequestStoreStock( string business, Guid request )
	{
		if ( request != Guid.Empty && StoreBusinessId( business ) ) Current?.RequestStoreStockList( business, request );
	}

	/// <summary>Buy <paramref name="units"/> wholesale from the business account. Answered by <c>StoreStaffResult</c>.</summary>
	internal static void RequestStoreRestock( string business, string productId, int units, Guid request )
	{
		if ( request != Guid.Empty && StoreBusinessId( business ) && AddonMetadata.ValidId( productId ) && units > 0 )
			Current?.RequestStoreStockChange( "restock", business, productId, units, request );
	}

	/// <summary>Set the staffed price. Answered by <c>StoreStaffResult</c>.</summary>
	internal static void RequestStorePrice( string business, string productId, int price, Guid request )
	{
		if ( request != Guid.Empty && StoreBusinessId( business ) && AddonMetadata.ValidId( productId ) && price > 0 )
			Current?.RequestStoreStockChange( "price", business, productId, price, request );
	}

	private static bool StoreBusinessId( string id ) => id is { Length: > 0 and <= 96 } && !id.Any( char.IsWhiteSpace );

	[Rpc.Host]
	private void RequestStoreStockList( string business, Guid request )
	{
#if SERVER
		if ( request == Guid.Empty || !StoreBusinessId( business ) ) return;
#else
		if ( request == Guid.Empty || !DevStoreBusinessValid( business ) ) return;
#endif
#if SERVER
		StoreStockListOnHost( Rpc.Caller, business, request );
#else
		DevStoreStockList( Rpc.Caller, business, request );
#endif
	}

	[Rpc.Host]
	private void RequestStoreStockChange( string action, string business, string productId, int amount, Guid request )
	{
#if SERVER
		if ( action is not ("restock" or "price") || request == Guid.Empty || !StoreBusinessId( business )
			|| !AddonMetadata.ValidId( productId ) ) return;
#else
		if ( action is not ("restock" or "price") || request == Guid.Empty || !DevStoreBusinessValid( business )
			|| !AddonMetadata.ValidId( productId ) ) return;
#endif
#if SERVER
		StoreStockChangeOnHost( Rpc.Caller, action, business, productId, amount, request );
#else
		DevStoreStockChange( Rpc.Caller, action, business, productId, amount, request );
#endif
	}

	// A trade or restock reply: the key and values (DrnStoreRules.Message), worded on the player's own client.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreMessage( Guid recipient, Guid ticket, string status, string[] note )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || note is not { Length: >= 1 and <= 5 } ) return;
		AcceptLocalTicket( recipient, ticket );
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient,
			(status ?? "") + DrnStoreRules.Message( note[0], note[1..] ), true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreStock( Guid recipient, Guid request, string business, string rows )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty || !StoreBusinessId( business ) ) return;
		StoreStockReply?.Invoke( request, business, DrnStoreRules.UnpackStock( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreStaffResult( Guid recipient, Guid request, byte refusal, string productId )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;
		StoreStaffResult?.Invoke( request, refusal <= (byte)DrnStoreRules.LastRefusal ? (DrnStoreRefusal)refusal : DrnStoreRefusal.Unavailable,
			AddonMetadata.ValidId( productId ) ? productId : "" );
#endif
	}

#if !SERVER
	partial void DevStoreStockList( Connection caller, string business, Guid request );
	partial void DevStoreStockChange( Connection caller, string action, string business, string productId, int amount, Guid request );
#endif
}

// Structured sale by trade for the staff store screen's "Offer to player" button (R-30).
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Outcome of a trade offer: request, refusal (None: offered), product, the buyer's name.</summary>
	internal static event Action<Guid, DrnStoreRefusal, string, string> StoreTradeResult;
#endif

	/// <summary>Offer a stocked product to <paramref name="buyer"/> (SteamID or display name). Answered by <c>StoreTradeResult</c>.</summary>
	internal static void RequestStoreTrade( string buyer, string productId, Guid request )
	{
		if ( request != Guid.Empty && !string.IsNullOrWhiteSpace( buyer ) && buyer.Length <= 64 && AddonMetadata.ValidId( productId ) )
			Current?.RequestStoreTradeOffer( buyer, productId, request );
	}

	[Rpc.Host]
	private void RequestStoreTradeOffer( string buyer, string productId, Guid request )
	{
#if SERVER
		if ( request == Guid.Empty || string.IsNullOrWhiteSpace( buyer ) || buyer.Length > 64 || !AddonMetadata.ValidId( productId ) ) return;
#else
		if ( request == Guid.Empty || !DevStoreBuyerValid( buyer ) || !AddonMetadata.ValidId( productId ) ) return;
#endif
#if SERVER
		StoreTradeOnHost( Rpc.Caller, buyer, productId, request );
#else
		DevStoreTrade( Rpc.Caller, productId, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStoreTradeResult( Guid recipient, Guid request, byte refusal, string productId, string buyer )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;
		StoreTradeResult?.Invoke( request, refusal <= (byte)DrnStoreRules.LastRefusal ? (DrnStoreRefusal)refusal : DrnStoreRefusal.Unavailable,
			AddonMetadata.ValidId( productId ) ? productId : "", (buyer ?? "").Length <= 64 ? buyer ?? "" : "" );
#endif
	}
}

// Store texts (refusals, kinds, shelf prompts) read the player's language: Localization/<lang>/drn_stores.json.
public sealed partial class GameManager
{
	private static readonly bool storePhrases = HookStorePhrases();

	private static bool HookStorePhrases()
	{
		DrnStoreRules.Phrase = key => Game.Language?.GetPhrase( key );
		return true;
	}
}
