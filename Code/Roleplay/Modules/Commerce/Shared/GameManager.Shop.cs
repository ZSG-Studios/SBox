public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Private page in directory order. An empty ID marks an unused slot.</summary>
	internal static event Action<Guid, int, bool, string, string> ShopChoicesReply;
#endif

#if !SERVER
	/// <summary>Private vendor IDs for one exact product or a pair, in seller directory order.</summary>
	internal static event Action<Guid, int, bool, string, string> SellerChoicesReply;
#endif

	internal static void ReadJointSellerChoices( string first, string second, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page is >= 1 and <= 9999 && first != second
			&& DarkRPNext.AddonMetadata.ValidId( first ) && DarkRPNext.AddonMetadata.ValidId( second ) )
			Current?.RequestJointSellerChoices( first, second, page, french, request );
	}

	[Rpc.Host]
	private void RequestJointSellerChoices( string first, string second, int page, bool french, Guid request )
	{
#if SERVER
		if ( first != second && DarkRPNext.AddonMetadata.ValidId( first ) && DarkRPNext.AddonMetadata.ValidId( second ) )
			SendShopChoices( Rpc.Caller, page, french, request, sellerProduct: first, secondProduct: second );
#endif
	}

	internal static void ReadSellerChoices( string productId, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page is >= 1 and <= 9999 && DarkRPNext.AddonMetadata.ValidId( productId ) )
			Current?.RequestSellerChoices( productId, page, french, request );
	}

	[Rpc.Host]
	private void RequestSellerChoices( string productId, int page, bool french, Guid request )
	{
#if SERVER
		if ( DarkRPNext.AddonMetadata.ValidId( productId ) )
			SendShopChoices( Rpc.Caller, page, french, request, sellerProduct: productId );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSellerChoices( Guid recipient, Guid request, int page, bool hasNext, string firstId, string secondId )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| page is < 1 or > 9999 ) return;
		SellerChoicesReply?.Invoke( request, page, hasNext, firstId, secondId );
#endif
	}

	internal static void ReadVendorChoices( string vendorId, int page, bool french, Guid request )
	{
		if ( page is >= 1 and <= 8 && request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( vendorId ) )
			Current?.RequestVendorChoices( vendorId, page, french, request );
	}

	[Rpc.Host]
	private void RequestVendorChoices( string vendorId, int page, bool french, Guid request )
	{
#if SERVER
		if ( page is >= 1 and <= 8 && DarkRPNext.AddonMetadata.ValidId( vendorId ) )
			SendShopChoices( Rpc.Caller, page, french, request, vendorId: vendorId );
#endif
	}

	internal static void ReadShopMatches( string term, int page, bool french, Guid request )
	{
		if ( page is >= 1 and <= 9999 && request != Guid.Empty && DarkRPNext.Api.InventorySearch.IsValidPhrase( term ) )
			Current?.RequestShopMatches( term, page, french, request );
	}

	[Rpc.Host]
	private void RequestShopMatches( string term, int page, bool french, Guid request )
	{
#if SERVER
		if ( DarkRPNext.Api.InventorySearch.IsValidPhrase( term ) )
			SendShopChoices( Rpc.Caller, page, french, request, term );
#endif
	}

	internal static void ReadShopChoices( int page, bool french, Guid request )
	{
		if ( page is >= 1 and <= 9999 && request != Guid.Empty )
			Current?.RequestShopChoices( page, french, request );
	}

	[Rpc.Host]
	private void RequestShopChoices( int page, bool french, Guid request )
	{
#if SERVER
		SendShopChoices( Rpc.Caller, page, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveShopChoices( Guid recipient, Guid request, int page, bool hasNext, string firstId, string secondId )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| page is < 1 or > 9999 ) return;
		ShopChoicesReply?.Invoke( request, page, hasNext, firstId, secondId );
#endif
	}

	/// <summary>Check both product listings at one exact vendor and read approved catalog unit prices.</summary>
	public static void ReadVendorStockPair( string vendorId, string first, string second, bool french ) =>
		Current?.RequestVendorStockPair( vendorId, first, second, french );

	[Rpc.Host]
	private void RequestVendorStockPair( string vendorId, string first, string second, bool french )
	{
#if SERVER
		ShowFilteredShop( Rpc.Caller, 1, french, ShopView.VendorStockPair, term: first, second: second, vendorId: vendorId );
#endif
	}

	/// <summary>Privately list vendors whose approved product lists contain both exact IDs.</summary>
	public static void ReadJointSellers( string first, string second, int page, bool french ) =>
		Current?.RequestJointSellers( first, second, page, french );

	[Rpc.Host]
	private void RequestJointSellers( string first, string second, int page, bool french )
	{
#if SERVER
		ShowFilteredShop( Rpc.Caller, page, french, ShopView.JointSellers, term: first, second: second );
#endif
	}

	/// <summary>List current vendors offering one exact approved product without opening a quote.</summary>
	[ConCmd( "rp_sellers", Help = "Find vendors by product ID, page and optional French output. Example: rp_sellers papermill.notebook 1 true" )]
	public static void FindSellers( string productId, int page = 1, bool french = false ) =>
		Current?.RequestSellers( productId, page, french );

	[Rpc.Host]
	private void RequestSellers( string productId, int page, bool french )
	{
#if SERVER
		ShowFilteredShop( Rpc.Caller, page, french, ShopView.Sellers, term: productId );
#else
		DevShopRequest( "sellers", page, "", 0 );
#endif
	}

	/// <summary>List current approved vendors without requesting a purchase.</summary>
	[ConCmd( "rp_vendors", Help = "List vendors by page and optional French output. Example: rp_vendors 1 true" )]
	public static void BrowseVendors( int page = 1, bool french = false ) =>
		Current?.RequestVendorDirectory( page, french );

	[Rpc.Host]
	private void RequestVendorDirectory( int page, bool french )
	{
#if SERVER
		ShowVendorDirectory( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Read one vendor's approved listings without starting a purchase.</summary>
	[ConCmd( "rp_vendor", Help = "Browse one vendor by exact ID and page. Example: rp_vendor papermillvendor.canal 1" )]
	public static void BrowseVendor( string vendorId, int page = 1 ) => Current?.RequestVendorPage( vendorId, page );

	[Rpc.Host]
	private void RequestVendorPage( string vendorId, int page )
	{
#if SERVER
		ShowVendorPage( Rpc.Caller, vendorId, page );
#endif
	}

	/// <summary>Request one private page of the operator's featured listings.</summary>
	[ConCmd( "rp_shop_featured", Help = "Browse featured products by page and optional French output. Example: rp_shop_featured 1 true" )]
	public static void BrowseFeaturedShop( int page = 1, bool french = false ) =>
		Current?.RequestFeaturedShop( page, french );

	[Rpc.Host]
	private void RequestFeaturedShop( int page, bool french )
	{
#if SERVER
		ShowFeaturedShop( Rpc.Caller, page, french );
#else
		DevShopRequest( "featured", page, "", 0 );
#endif
	}

	/// <summary>Search a private page of approved product IDs, names, labels and tags.</summary>
	[ConCmd( "rp_shop_find", Help = "Search approved listings by phrase, page and optional French output. Example: rp_shop_find \"fresh fruit\" 1 true" )]
	public static void SearchShop( string term, int page = 1, bool french = false ) =>
		Current?.RequestShopSearch( term, page, french );

	[Rpc.Host]
	private void RequestShopSearch( string term, int page, bool french )
	{
#if SERVER
		ShowShopSearch( Rpc.Caller, term, page, french );
#else
		DevShopRequest( "search", page, term, 0 );
#endif
	}

	/// <summary>Search approved product IDs, names, localized labels and tags within a maximum unit price.</summary>
	[ConCmd( "rp_shop_find_budget", Help = "Search by phrase, positive maximum unit price, page and optional French output. Example: rp_shop_find_budget \"fresh fruit\" 25 1 true" )]
	public static void SearchShopBudget( string term, int maximum, int page = 1, bool french = false ) =>
		Current?.RequestShopBudgetSearch( term, maximum, page, french );

	[Rpc.Host]
	private void RequestShopBudgetSearch( string term, int maximum, int page, bool french )
	{
#if SERVER
		ShowShopBudgetSearch( Rpc.Caller, term, maximum, page, french );
#else
		DevShopRequest( "budget-search", page, term, maximum );
#endif
	}

	/// <summary>Request one private page filtered by maximum unit price.</summary>
	[ConCmd( "rp_shop_budget", Help = "Browse by maximum unit price, page and optional French output. Example: rp_shop_budget 25 1 true" )]
	public static void BrowseShopBudget( int maximum, int page = 1, bool french = false ) =>
		Current?.RequestShopBudget( maximum, page, french );

	[Rpc.Host]
	private void RequestShopBudget( int maximum, int page, bool french )
	{
#if SERVER
		ShowShopBudget( Rpc.Caller, maximum, page, french );
#else
		DevShopRequest( "budget", page, "", maximum );
#endif
	}

	/// <summary>Ask the host for a page of approved listings. Browsing never initiates a purchase.</summary>
	[ConCmd( "rp_shop", Help = "List approved products and prices. Use rp_shop 2 for page two." )]
	public static void BrowseShop( int page = 1 ) => Current?.RequestShopPage( page );

	[Rpc.Host]
	private void RequestShopPage( int page )
	{
#if SERVER
		ShowShopPage( Rpc.Caller, page );
#else
		DevShopRequest( "page", page, "", 0 );
#endif
	}

#if !SERVER
	// Editor dev session hook (GameManager.DevSession*.cs). Removed by the compiler where no implementation is built.
	partial void DevShopRequest( string view, int page, string term, int maximum );
#endif
}
