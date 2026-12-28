public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Request, used units, held stacks and the unit, stack and per-stack limits. Zero limits are unlimited.</summary>
	internal static event Action<Guid, long, int, int, int, int> InventoryRoomReply;
#endif

#if !SERVER
	/// <summary>Request, exact held ID, saved units and physical room (-1 unlimited). No shop eligibility check.</summary>
	internal static event Action<Guid, string, int, long> HeldRoomReply;
#endif

	internal static void ReadHeldRoom( string id, Guid request )
	{
		if ( request != Guid.Empty && id is { Length: >= 3 and <= 65 } ) Current?.RequestHeldRoom( id, request );
	}

	[Rpc.Host]
	private void RequestHeldRoom( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && id is not null )
			ReadInventoryCatalog( Rpc.Caller, false, null, capacityOnly: true, roomId: id, roomRequest: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldRoom( Guid recipient, Guid request, string id, int held, long additionalRoom )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || id is not { Length: >= 3 and <= 65 }
			|| held <= 0 || additionalRoom < -1 ) return;
		HeldRoomReply?.Invoke( request, id, held, additionalRoom );
#endif
	}

#if !SERVER
	/// <summary>Request, both held IDs in order and room for equal pairs (-1 unlimited). Physical limits only.</summary>
	internal static event Action<Guid, string, string, long> HeldPairSpaceReply;
#endif

	internal static void ReadHeldPairSpace( string first, string second, Guid request )
	{
		if ( request != Guid.Empty && first != second && first is { Length: >= 3 and <= 65 }
			&& second is { Length: >= 3 and <= 65 } )
			Current?.RequestHeldPairSpace( first, second, request );
	}

	[Rpc.Host]
	private void RequestHeldPairSpace( string first, string second, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && first is not null && second is not null && first != second )
			ReadInventoryCatalog( Rpc.Caller, false, null, capacityOnly: true, roomId: first,
				secondRoomId: second, roomRequest: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldPairSpace( Guid recipient, Guid request, string first, string second, long pairs )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || first == second || pairs < -1
			|| first is not { Length: >= 3 and <= 65 } || second is not { Length: >= 3 and <= 65 } ) return;
		HeldPairSpaceReply?.Invoke( request, first, second, pairs );
#endif
	}

#if !SERVER
	/// <summary>Held IDs in request order and additional complete sets under physical limits. -1 means unlimited.</summary>
	internal static event Action<Guid, string, string, string, long> HeldTrioSpaceReply;
#endif

	private static bool ValidHeldTrioRequest( string first, string second, string third, Guid request ) =>
		request != Guid.Empty && first is { Length: >= 3 and <= 65 } && second is { Length: >= 3 and <= 65 }
		&& third is { Length: >= 3 and <= 65 } && first != second && first != third && second != third;

	internal static void ReadHeldTrioSpace( string first, string second, string third, Guid request )
	{
		if ( ValidHeldTrioRequest( first, second, third, request ) )
			Current?.RequestHeldTrioSpace( first, second, third, request );
	}

	[Rpc.Host]
	private void RequestHeldTrioSpace( string first, string second, string third, Guid request )
	{
#if SERVER
		if ( ValidHeldTrioRequest( first, second, third, request ) )
			ReadInventoryCatalog( Rpc.Caller, false, null, capacityOnly: true, roomId: first,
				secondRoomId: second, thirdRoomId: third, roomRequest: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldTrioSpace( Guid recipient, Guid request, string first, string second, string third, long additional )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || additional < -1 || !ValidHeldTrioRequest( first, second, third, request ) ) return;
		HeldTrioSpaceReply?.Invoke( request, first, second, third, additional );
#endif
	}

	internal static void ReadInventoryRoom( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestInventoryRoom( request );
	}

	[Rpc.Host]
	private void RequestInventoryRoom( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ReadInventoryCatalog( Rpc.Caller, false, null, capacityOnly: true, roomRequest: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveInventoryRoom( Guid recipient, Guid request, long usedUnits, int heldStacks, int unitLimit, int stackLimit, int perStackLimit )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || heldStacks < 0 || usedUnits < heldStacks
			|| (heldStacks == 0 && usedUnits != 0) || unitLimit < 0 || stackLimit < 0 || perStackLimit < 0 ) return;
		InventoryRoomReply?.Invoke( request, usedUnits, heldStacks, unitLimit, stackLimit, perStackLimit );
#endif
	}

	/// <summary>Privately check saved units and configured unit and stack limits for new shop purchases.</summary>
	public static void ReadInventoryCapacity( bool french ) => Current?.RequestInventoryCapacity( french );

	[Rpc.Host]
	private void RequestInventoryCapacity( bool french )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, french, null, capacityOnly: true );
#endif
	}

	/// <summary>Check room for equal additions to two distinct held stacks without requesting a quote.</summary>
	public static void ReadHeldPairRoom( string first, string second, bool french ) =>
		Current?.RequestHeldPairRoom( first, second, french );

	[Rpc.Host]
	private void RequestHeldPairRoom( string first, string second, bool french )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, french, null, roomId: first ?? string.Empty, secondRoomId: second ?? string.Empty );
#endif
	}

	/// <summary>Read capacity for one exact product without requesting a quote or checking funds.</summary>
	public static void ReadStackRoom( string id, bool french ) => Current?.RequestStackRoom( id, french );

	[Rpc.Host]
	private void RequestStackRoom( string id, bool french )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, french, null, roomId: id ?? string.Empty );
#endif
	}

	/// <summary>Read private totals for all saved holdings, including unavailable products.</summary>
	[ConCmd( "rp_inventory_summary", Help = "Show your total inventory units and stacks." )]
	public static void BrowseInventorySummary() => BrowseInventorySummary( false );

	/// <summary>Read the same private totals in English or French.</summary>
	public static void BrowseInventorySummary( bool french ) => Current?.RequestInventorySummary( french );

	[Rpc.Host]
	private void RequestInventorySummary( bool french )
	{
#if SERVER
		ShowInventorySummary( Rpc.Caller, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> TaggedStackChoicesReply;
#endif

	internal static void ReadTaggedStackChoices( string tag, int page, Guid request )
	{
		if ( request != Guid.Empty && page is >= 1 and <= 9999 && tag is { Length: >= 1 and <= 24 } )
			Current?.RequestTaggedStackChoices( tag, page, request );
	}

	[Rpc.Host]
	private void RequestTaggedStackChoices( string tag, int page, Guid request )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, false, null, heldTag: tag, tagChoices: (page, request) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTaggedStackChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		TaggedStackChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

	/// <summary>Read personal totals for one exact inventory tag, including saved delisted stacks.</summary>
	public static void ReadHeldTagSummary( string tag, bool french ) => Current?.RequestHeldTagSummary( tag, french );

	[Rpc.Host]
	private void RequestHeldTagSummary( string tag, bool french )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, french, null, heldTag: tag ?? string.Empty );
#endif
	}

	/// <summary>Inspect one held product, its session protection and current catalog status privately.</summary>
	public static void InspectHeldStack( string id, bool french ) => Current?.RequestHeldStackDetails( id, french );

	[Rpc.Host]
	private void RequestHeldStackDetails( string id, bool french )
	{
#if SERVER
		ShowHeldStack( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> DelistedStackChoicesReply;
#endif

	internal static void ReadDelistedStackChoices( int page, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 4 )
			Current?.RequestDelistedStackChoices( page, request );
	}

	[Rpc.Host]
	private void RequestDelistedStackChoices( int page, Guid request )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, false, page, delistedRequest: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDelistedStackChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		DelistedStackChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}
	/// <summary>Read four saved stacks absent from the current approved catalog, in item ID order.</summary>
	public static void BrowseDelistedStacks( int page, bool french ) => Current?.RequestDelistedStacks( page, french );

	[Rpc.Host]
	private void RequestDelistedStacks( int page, bool french )
	{
#if SERVER
		ReadInventoryCatalog( Rpc.Caller, french, page );
#endif
	}

	/// <summary>Request one private page of persistent holdings, including unavailable products.</summary>
	[ConCmd( "rp_inventory", Help = "Show your inventory. Use rp_inventory 2 for the next page." )]
	public static void BrowseInventory( int page = 1 ) => Current?.RequestInventoryPage( page );

	[Rpc.Host]
	private void RequestInventoryPage( int page )
	{
#if SERVER
		ShowInventoryPage( Rpc.Caller, page );
#endif
	}

	/// <summary>Request one private page with current display labels in the selected language.</summary>
	public static void BrowseLocalizedInventory( int page, bool french ) => Current?.RequestLocalizedInventoryPage( page, french );

	/// <summary>Search the displayed label or exact item ID for a literal fragment before paging.</summary>
	internal static void SearchInventoryByLabel( string term, int page, bool french )
	{
		if ( ValidInventoryLabelTerm( term ) ) Current?.RequestInventoryLabelSearch( term, page, french );
	}

	private static bool ValidInventoryLabelTerm( string term ) =>
		term is { Length: >= 1 and <= 64 } && !string.IsNullOrWhiteSpace( term ) && !term.Any( char.IsControl );

	[Rpc.Host]
	private void RequestInventoryLabelSearch( string term, int page, bool french )
	{
#if SERVER
		if ( ValidInventoryLabelTerm( term ) )
			ShowInventoryPage( Rpc.Caller, page, french, byLabel: true, term: term );
#endif
	}

#if !SERVER
	private Guid inventoryLabelRequest;
	private Connection inventoryLabelOwner;
	internal static event Action<Guid, string, string, string, string> InventoryLabelChoicesReply;
#endif

	internal static void ReadInventoryLabelChoices( string term, int page, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.inventoryLabelRequest
			|| !ValidInventoryLabelTerm( term ) || page is < 1 or > int.MaxValue / 4
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.inventoryLabelOwner = local;
		manager.inventoryLabelRequest = request;
		manager.RequestInventoryLabelChoices( term, page, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestInventoryLabelChoices( string term, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && ValidInventoryLabelTerm( term ) && page is >= 1 and <= int.MaxValue / 4 )
			ShowInventoryPage( Rpc.Caller, page, french, byLabel: true, term: term, choices: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveInventoryLabelChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != inventoryLabelRequest || !HasLocalRecipient( recipient )
			|| inventoryLabelOwner is null || !ReferenceEquals( inventoryLabelOwner, Connection.Local ) ) return;
		inventoryLabelOwner = null;
		InventoryLabelChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	private Guid inventoryLabelTotalsRequest;
	private Connection inventoryLabelTotalsOwner;
	internal static event Action<Guid, int, long> InventoryLabelTotalsReply;
#endif

	internal static void ReadInventoryLabelTotals( string term, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.inventoryLabelTotalsRequest
			|| !ValidInventoryLabelTerm( term )
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.inventoryLabelTotalsOwner = local;
		manager.inventoryLabelTotalsRequest = request;
		manager.RequestInventoryLabelTotals( term, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestInventoryLabelTotals( string term, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && ValidInventoryLabelTerm( term ) )
			ShowInventoryPage( Rpc.Caller, 1, french, byLabel: true, term: term, choices: request, totalsOnly: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveInventoryLabelTotals( Guid recipient, Guid request, int stacks, long units )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != inventoryLabelTotalsRequest || !HasLocalRecipient( recipient )
			|| inventoryLabelTotalsOwner is null || !ReferenceEquals( inventoryLabelTotalsOwner, Connection.Local ) ) return;
		inventoryLabelTotalsOwner = null;
		InventoryLabelTotalsReply?.Invoke( request, stacks, units );
#endif
	}

	/// <summary>Browse held stacks by displayed label, using the exact ID for unlabelled items and ties.</summary>
	internal static void ReadInventoryByLabel( int page, bool french ) => Current?.RequestInventoryByLabel( page, french );

	[Rpc.Host]
	private void RequestInventoryByLabel( int page, bool french )
	{
#if SERVER
		ShowInventoryPage( Rpc.Caller, page, french, byLabel: true );
#endif
	}

	[Rpc.Host]
	private void RequestLocalizedInventoryPage( int page, bool french )
	{
#if SERVER
		ShowInventoryPage( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	/// <summary>Private estimate. Bits 0, 1 and 2 correspond to the three requested slots in order.</summary>
	internal static event Action<Guid, int> AffordableQuickSetResult;
#endif

	internal static void ReadAffordableQuickSet( Guid request, string first, string second, string third, bool french )
	{
		if ( request != Guid.Empty ) Current?.RequestAffordableQuickSet( request, first, second, third, french );
	}

	[Rpc.Host]
	private void RequestAffordableQuickSet( Guid request, string first, string second, string third, bool french )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowQuickRestock( Rpc.Caller, first, second, third, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveAffordableQuickSet( Guid recipient, Guid request, int mask )
	{
#if !SERVER
		if ( request == Guid.Empty || mask is < 0 or > 7 || Connection.Local?.Id != recipient
			|| !HasLocalRecipient( recipient ) ) return;
		AffordableQuickSetResult?.Invoke( request, mask );
#endif
	}

	/// <summary>Estimate one unit for each depleted quick slot in order. No purchase or reservation.</summary>
	public static void ReadQuickRestock( string first, string second, string third, bool french ) =>
		Current?.RequestQuickRestock( first, second, third, french );

	[Rpc.Host]
	private void RequestQuickRestock( string first, string second, string third, bool french )
	{
#if SERVER
		ShowQuickRestock( Rpc.Caller, first, second, third, french );
#endif
	}

	/// <summary>Estimate two desired inventory totals in priority order. No items or funds are reserved.</summary>
	public static void ReadRestockList( string first, int firstTarget, string second, int secondTarget, bool french ) =>
		Current?.RequestRestockList( first, firstTarget, second, secondTarget, french );

	[Rpc.Host]
	private void RequestRestockList( string first, int firstTarget, string second, int secondTarget, bool french )
	{
#if SERVER
		ShowRestockList( Rpc.Caller, first, firstTarget, second, secondTarget, french );
#endif
	}

	/// <summary>Estimate three desired inventory totals in priority order. No items or funds are reserved.</summary>
	public static void ReadRestockTrio( string first, int firstTarget, string second, int secondTarget, string third, int thirdTarget, bool french ) =>
		Current?.RequestRestockTrio( first, firstTarget, second, secondTarget, third, thirdTarget, french );

	[Rpc.Host]
	private void RequestRestockTrio( string first, int firstTarget, string second, int secondTarget, string third, int thirdTarget, bool french )
	{
#if SERVER
		ShowRestockTrio( Rpc.Caller, first, firstTarget, second, secondTarget, third, thirdTarget, french );
#endif
	}

#if !SERVER
	/// <summary>Additional affordable units in requested order. Zero in all three slots is a valid estimate.</summary>
	internal static event Action<Guid, int, int, int> RestockAmountsReply;
#endif

	/// <summary>Estimate one target. RestockAmountsReply returns zero for both unused slots.</summary>
	internal static void ReadRestockSingleAmount( string id, int target, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestRestockSingleAmount( id, target, request );
	}

	[Rpc.Host]
	private void RequestRestockSingleAmount( string id, int target, Guid request )
	{
#if SERVER
		SendRestockSingleAmount( Rpc.Caller, id, target, request );
#endif
	}

	/// <summary>Estimate two targets in order. RestockAmountsReply returns zero for the unused third slot.</summary>
	internal static void ReadRestockPairAmounts( string first, int firstTarget, string second, int secondTarget, Guid request )
	{
		if ( request != Guid.Empty )
			Current?.RequestRestockPairAmounts( first, firstTarget, second, secondTarget, request );
	}

	[Rpc.Host]
	private void RequestRestockPairAmounts( string first, int firstTarget, string second, int secondTarget, Guid request )
	{
#if SERVER
		SendRestockPairAmounts( Rpc.Caller, first, firstTarget, second, secondTarget, request );
#endif
	}

	internal static void ReadRestockAmounts( string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget, Guid request )
	{
		if ( request != Guid.Empty )
			Current?.RequestRestockAmounts( first, firstTarget, second, secondTarget, third, thirdTarget, request );
	}

	[Rpc.Host]
	private void RequestRestockAmounts( string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget, Guid request )
	{
#if SERVER
		SendRestockAmounts( Rpc.Caller, first, firstTarget, second, secondTarget, third, thirdTarget, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveRestockAmounts( Guid recipient, Guid request, int a, int b, int c )
	{
#if !SERVER
		if ( request == Guid.Empty || a is < 0 or > 9999 || b is < 0 or > 9999 || c is < 0 or > 9999
			|| Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		RestockAmountsReply?.Invoke( request, a, b, c );
#endif
	}

	/// <summary>Estimate additional units toward a total of 1–9999 for one approved item. No order is placed.</summary>
	public static void ReadRestockEstimate( string id, int desiredTotal, bool french ) =>
		Current?.RequestRestockEstimate( id, desiredTotal, french );

	[Rpc.Host]
	private void RequestRestockEstimate( string id, int desiredTotal, bool french )
	{
#if SERVER
		ShowRestockEstimate( Rpc.Caller, id, desiredTotal, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> LowStackChoicesReply;
#endif

	internal static void ReadLowStackChoices( int maximumQuantity, int page, Guid request )
	{
		if ( request != Guid.Empty && maximumQuantity is >= 1 and <= 9999 && page is >= 1 and <= 9999 )
			Current?.RequestLowStackChoices( maximumQuantity, page, request );
	}

	[Rpc.Host]
	private void RequestLowStackChoices( int maximumQuantity, int page, Guid request )
	{
#if SERVER
		ShowLowStacks( Rpc.Caller, maximumQuantity, page, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveLowStackChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		LowStackChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> HighStackChoicesReply;
#endif

	internal static void ReadHighStackChoices( int minimumQuantity, int page, Guid request )
	{
		if ( request != Guid.Empty && minimumQuantity is >= 1 and <= 9999 && page is >= 1 and <= 9999 )
			Current?.RequestHighStackChoices( minimumQuantity, page, request );
	}

	[Rpc.Host]
	private void RequestHighStackChoices( int minimumQuantity, int page, Guid request )
	{
#if SERVER
		ShowStacksByQuantity( Rpc.Caller, minimumQuantity, page, false, request, high: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHighStackChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		HighStackChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

	/// <summary>Read four held stacks per page within the inclusive quantity range.</summary>
	internal static void ReadStackRangePage( int minimum, int maximum, int page, bool french ) =>
		Current?.RequestStackRangePage( minimum, maximum, page, french );

	[Rpc.Host]
	private void RequestStackRangePage( int minimum, int maximum, int page, bool french )
	{
#if SERVER
		ShowStacksByQuantity( Rpc.Caller, maximum, page, french, null, high: false, rangeMinimum: minimum );
#endif
	}

#if !SERVER
	private Guid stackRangeRequest;
	private Connection stackRangeOwner;
	internal static event Action<Guid, string, string, string, string> StackRangeReply;
#endif

	/// <summary>Both bounds are inclusive. Return the fewest units first, then exact ID.</summary>
	internal static void ReadStackRange( int minimum, int maximum, int page, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.stackRangeRequest
			|| minimum < 1 || minimum > maximum || maximum > 9999 || page is < 1 or > 9999
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.stackRangeOwner = local;
		manager.stackRangeRequest = request;
		manager.RequestStackRange( minimum, maximum, page, request );
#endif
	}

	[Rpc.Host]
	private void RequestStackRange( int minimum, int maximum, int page, Guid request )
	{
#if SERVER
		ShowStackRange( Rpc.Caller, minimum, maximum, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStackRange( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != stackRangeRequest || !HasLocalRecipient( recipient )
			|| stackRangeOwner is null || !ReferenceEquals( stackRangeOwner, Connection.Local ) ) return;
		stackRangeOwner = null;
		StackRangeReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	private Guid stackRangeTotalsRequest;
	private Connection stackRangeTotalsOwner;
	internal static event Action<Guid, int, long> StackRangeTotalsReply;
#endif

	/// <summary>Count all matching stacks and units across the inclusive range.</summary>
	internal static void ReadStackRangeTotals( int minimum, int maximum, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.stackRangeTotalsRequest
			|| minimum < 1 || minimum > maximum || maximum > 9999
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.stackRangeTotalsOwner = local;
		manager.stackRangeTotalsRequest = request;
		manager.RequestStackRangeTotals( minimum, maximum, request );
#endif
	}

	[Rpc.Host]
	private void RequestStackRangeTotals( int minimum, int maximum, Guid request )
	{
#if SERVER
		ShowStackRangeTotals( Rpc.Caller, minimum, maximum, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStackRangeTotals( Guid recipient, Guid request, int stacks, long units )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != stackRangeTotalsRequest || !HasLocalRecipient( recipient )
			|| stackRangeTotalsOwner is null || !ReferenceEquals( stackRangeTotalsOwner, Connection.Local ) ) return;
		stackRangeTotalsOwner = null;
		if ( stacks < 0 || units < stacks || units > (long)stacks * 9999 ) return;
		StackRangeTotalsReply?.Invoke( request, stacks, units );
#endif
	}

	/// <summary>Read positive saved stacks up to the inclusive quantity, fewest units first.</summary>
	public static void ReadLowStacks( int maximumQuantity, int page, bool french ) =>
		Current?.RequestLowStacks( maximumQuantity, page, french );

	[Rpc.Host]
	private void RequestLowStacks( int maximumQuantity, int page, bool french )
	{
#if SERVER
		ShowLowStacks( Rpc.Caller, maximumQuantity, page, french );
#endif
	}

	/// <summary>Read held stacks without session discard protection, largest first.</summary>
	public static void ReadUnprotectedStacks( int page, bool french ) => Current?.RequestUnprotectedStacks( page, french );

	[Rpc.Host]
	private void RequestUnprotectedStacks( int page, bool french )
	{
#if SERVER
		ShowInventoryPage( Rpc.Caller, page, french, largestFirst: true, unprotectedOnly: true );
#endif
	}

	/// <summary>Read four positive stacks per private page, smallest first with ties ordered by item ID.</summary>
	internal static void ReadSmallestStacks( int page, bool french ) => Current?.RequestSmallestStacks( page, french );

	[Rpc.Host]
	private void RequestSmallestStacks( int page, bool french )
	{
#if SERVER
		ShowInventoryPage( Rpc.Caller, page, french, smallestFirst: true );
#endif
	}

	/// <summary>Read four saved stacks per private page, largest first with ties ordered by item ID.</summary>
	public static void BrowseLargestStacks( int page, bool french ) => Current?.RequestLargestStacks( page, french );

	[Rpc.Host]
	private void RequestLargestStacks( int page, bool french )
	{
#if SERVER
		ShowInventoryPage( Rpc.Caller, page, french, largestFirst: true );
#endif
	}
}
