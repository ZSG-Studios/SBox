using DarkRPNext;

public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Request and per-action limit. Zero means manual discard is disabled.</summary>
	internal static event Action<Guid, int> DiscardLimitReply;
#endif

	internal static void ReadDiscardLimit( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestDiscardLimit( request );
	}

	[Rpc.Host]
	private void RequestDiscardLimit( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowDiscardRules( Rpc.Caller, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDiscardLimit( Guid recipient, Guid request, int limit )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || limit is < 0 or > 8 ) return;
		DiscardLimitReply?.Invoke( request, limit );
#endif
	}

	/// <summary>Preview the change in held units and occupied stacks without requesting removal.</summary>
	public static void PreviewDiscardRoom( string id, int quantity, bool french ) =>
		Current?.RequestDiscardRoom( id, quantity, french );

	[Rpc.Host]
	private void RequestDiscardRoom( string id, int quantity, bool french )
	{
#if SERVER
		ShowDiscardRoom( Rpc.Caller, id, quantity, french );
#endif
	}

	/// <summary>Read the server's discard policy and per-action limit without changing any stack.</summary>
	public static void ReadDiscardRules( bool french ) => Current?.RequestDiscardRules( french );

	[Rpc.Host]
	private void RequestDiscardRules( bool french )
	{
#if SERVER
		ShowDiscardRules( Rpc.Caller, french );
#endif
	}

	/// <summary>Change a held stack’s personal protection only while its reviewed quantity and lock still match.</summary>
	internal static void SetReviewedProtection( string id, int expectedCount, bool expectedPersonal, bool enabled, bool french ) =>
		Current?.RequestReviewedProtection( id, expectedCount, expectedPersonal, enabled, french );

	[Rpc.Host]
	private void RequestReviewedProtection( string id, int expectedCount, bool expectedPersonal, bool enabled, bool french )
	{
#if SERVER
		HandleDiscardProtection( Rpc.Caller, id, enabled, french, expectedCount, expectedPersonal );
#endif
	}

#if !SERVER
	private Connection reviewedProtectionOwner;
	private Guid reviewedProtectionRequest;
	private string reviewedProtectionId;
	internal static event Action<Guid, string, int, bool, bool> ReviewedProtectionResult;
#endif

	internal static void SetReviewedProtection( string id, int expectedCount, bool expectedPersonal, bool enabled, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reviewedProtectionRequest
			|| expectedCount <= 0 || id is not { Length: >= 3 and <= 65 }
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reviewedProtectionOwner = local;
		manager.reviewedProtectionRequest = request;
		manager.reviewedProtectionId = id;
		manager.RequestReviewedProtectionResult( id, expectedCount, expectedPersonal, enabled, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedProtectionResult( string id, int expectedCount, bool expectedPersonal, bool enabled, bool french, Guid request )
	{
#if SERVER
		if ( request == Guid.Empty || expectedCount <= 0 || Current != this ) return;
		HandleDiscardProtection( Rpc.Caller, id, enabled, french, expectedCount, expectedPersonal, request );
#else
		DevProtectStack( Rpc.Caller, request, id, expectedCount, expectedPersonal, enabled );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewedProtectionResult( Guid recipient, Guid request, string id, int held, bool personal, bool serverProtected )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reviewedProtectionRequest
			|| id != reviewedProtectionId || held < 0 || !HasLocalRecipient( recipient )
			|| reviewedProtectionOwner is null || !ReferenceEquals( reviewedProtectionOwner, Connection.Local ) ) return;
		reviewedProtectionOwner = null;
		reviewedProtectionId = null;
		ReviewedProtectionResult?.Invoke( request, id, held, personal, serverProtected );
#endif
	}

	/// <summary>Protect a held product from discard for this session, or remove its protection.</summary>
	public static void SetDiscardProtection( string id, bool enabled, bool french ) =>
		Current?.RequestDiscardProtection( id, enabled, french );

	[Rpc.Host]
	private void RequestDiscardProtection( string id, bool enabled, bool french )
	{
#if SERVER
		HandleDiscardProtection( Rpc.Caller, id, enabled, french );
#endif
	}

#if !SERVER
	/// <summary>Current quantity and independent personal and server locks. No discard authorization.</summary>
	internal static event Action<Guid, string, int, bool, bool> StackProtectionReply;
#endif

#if !SERVER
	private Connection pairLockOwner;
	private Guid pairLockRequest;
	internal static event Action<Guid, int, bool, bool, int, bool, bool> PairLockStatusReply;
#endif

	internal static void ReadPairLockStatus( string first, string second, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.pairLockRequest || first == second
			|| first is not { Length: >= 3 and <= 65 } || second is not { Length: >= 3 and <= 65 }
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.pairLockOwner = local;
		manager.pairLockRequest = request;
		manager.RequestPairLockStatus( first, second, request );
#endif
	}

	[Rpc.Host]
	private void RequestPairLockStatus( string first, string second, Guid request )
	{
#if SERVER
		SendPairLockStatus( Rpc.Caller, first, second, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePairLockStatus( Guid recipient, Guid request, int firstHeld, bool firstPersonal, bool firstServer,
		int secondHeld, bool secondPersonal, bool secondServer )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != pairLockRequest || !HasLocalRecipient( recipient )
			|| pairLockOwner is null || !ReferenceEquals( pairLockOwner, Connection.Local )
			|| firstHeld < 0 || secondHeld < 0 || (firstHeld == 0 && !firstPersonal) || (secondHeld == 0 && !secondPersonal) ) return;
		pairLockOwner = null;
		PairLockStatusReply?.Invoke( request, firstHeld, firstPersonal, firstServer, secondHeld, secondPersonal, secondServer );
#endif
	}

	internal static void ReadStackProtection( string id, Guid request )
	{
		if ( request != Guid.Empty && id is { Length: >= 3 and <= 65 } )
			Current?.RequestStackProtection( id, request );
	}

	[Rpc.Host]
	private void RequestStackProtection( string id, Guid request )
	{
#if SERVER
		SendStackProtection( Rpc.Caller, id, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStackProtection( Guid recipient, Guid request, string id, int held, bool personal, bool serverProtected )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || id is not { Length: >= 3 and <= 65 }
			|| held < 0 || (held == 0 && !personal) ) return;
		StackProtectionReply?.Invoke( request, id, held, personal, serverProtected );
#endif
	}

#if !SERVER
	/// <summary>Request, personal locks, current limit and depleted locks. Existing locks can exceed a lowered limit.</summary>
	internal static event Action<Guid, int, int, int> ProtectionCapacityResult;
#endif

	internal static void ReadProtectionCapacity( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestProtectionCapacity( request );
	}

	[Rpc.Host]
	private void RequestProtectionCapacity( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowProtectedSummary( Rpc.Caller, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveProtectionCapacity( Guid recipient, Guid request, int total, int limit, int depleted )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || total is < 0 or > 64
			|| limit is < 1 or > 64 || depleted < 0 || depleted > total ) return;
		ProtectionCapacityResult?.Invoke( request, total, limit, depleted );
#endif
	}

	/// <summary>Preview discard protection use and whether all held stacks would fit this session.</summary>
	public static void ReadProtectedSummary( bool french ) => Current?.RequestProtectedSummary( french );

	[Rpc.Host]
	private void RequestProtectedSummary( bool french )
	{
#if SERVER
		ShowProtectedSummary( Rpc.Caller, french );
#endif
	}

	/// <summary>Review current discard protection coverage for one exact inventory tag.</summary>
	public static void ReadHeldTagProtection( string tag, bool french ) =>
		Current?.RequestHeldTagProtection( tag, false, french );

	/// <summary>Protect currently held stacks with one exact inventory tag for this session.</summary>
	public static void ProtectHeldTag( string tag, bool french ) =>
		Current?.RequestHeldTagProtection( tag, true, french );

	[Rpc.Host]
	private void RequestHeldTagProtection( string tag, bool apply, bool french )
	{
#if SERVER
		HandleHeldTagProtection( Rpc.Caller, tag, apply, french );
#endif
	}

#if !SERVER
	private Connection heldPageStatusOwner;
	private Guid heldPageStatusRequest;
	private int heldPageStatusRows;
	/// <summary>Bits 0 through 3 correspond to displayed rows in order.</summary>
	internal static event Action<Guid, int, int, int> HeldPageStatusReply;
#endif

	internal static void ReadHeldPageProtection( string first, string second, string third, string fourth, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.heldPageStatusRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.heldPageStatusOwner = local;
		manager.heldPageStatusRequest = request;
		manager.heldPageStatusRows = fourth != "" ? 15 : third != "" ? 7 : second != "" ? 3 : 1;
		manager.RequestHeldPageStatus( first, second, third, fourth, request );
#endif
	}

	[Rpc.Host]
	private void RequestHeldPageStatus( string first, string second, string third, string fourth, Guid request )
	{
#if SERVER
		SendHeldPageProtection( Rpc.Caller, first, second, third, fourth, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldPageStatus( Guid recipient, Guid request, int presentMask, int sessionMask, int serverMask )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != heldPageStatusRequest
			|| !HasLocalRecipient( recipient ) || ((presentMask | sessionMask) & ~heldPageStatusRows) != 0
			|| (serverMask & ~(presentMask | sessionMask)) != 0
			|| heldPageStatusOwner is null || !ReferenceEquals( heldPageStatusOwner, Connection.Local ) ) return;
		heldPageStatusOwner = null;
		HeldPageStatusReply?.Invoke( request, presentMask, sessionMask, serverMask );
#endif
	}

#if !SERVER
	private Connection heldPageQuantitiesOwner;
	private Guid heldPageQuantitiesRequest;
	/// <summary>Quantities in displayed order. Empty slots and depleted holdings return zero.</summary>
	internal static event Action<Guid, int, int, int, int> HeldPageQuantitiesReply;
#endif

	internal static void ReadHeldPageQuantities( string first, string second, string third, string fourth, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.heldPageQuantitiesRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.heldPageQuantitiesOwner = local;
		manager.heldPageQuantitiesRequest = request;
		manager.RequestHeldPageQuantities( first, second, third, fourth, request );
#endif
	}

	[Rpc.Host]
	private void RequestHeldPageQuantities( string first, string second, string third, string fourth, Guid request )
	{
#if SERVER
		SendHeldPageQuantities( Rpc.Caller, first, second, third, fourth, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldPageQuantities( Guid recipient, Guid request, int a, int b, int c, int d )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != heldPageQuantitiesRequest
			|| a < 0 || b < 0 || c < 0 || d < 0 || !HasLocalRecipient( recipient )
			|| heldPageQuantitiesOwner is null || !ReferenceEquals( heldPageQuantitiesOwner, Connection.Local ) ) return;
		heldPageQuantitiesOwner = null;
		HeldPageQuantitiesReply?.Invoke( request, a, b, c, d );
#endif
	}

#if !SERVER
	private Connection heldPageProtectionOwner;
	private Guid heldPageProtectionRequest;
	/// <summary>New session locks on this page, zero if already protected, or -1 on refusal.</summary>
	internal static event Action<Guid, int> HeldPageProtectionReply;
#endif

#if !SERVER
	private static GameManager BeginHeldPageProtection( Guid request )
	{
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.heldPageProtectionRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return null;
		manager.heldPageProtectionOwner = local;
		manager.heldPageProtectionRequest = request;
		return manager;
	}
#endif

	internal static void ProtectHeldPage( string first, string second, string third, string fourth, bool french, Guid request )
	{
#if !SERVER
		BeginHeldPageProtection( request )?.RequestHeldPageProtection( first, second, third, fourth, french, request );
#endif
	}

	internal static void ProtectReviewedPage( string first, string second, string third, string fourth,
		int a, int b, int c, int d, bool french, Guid request )
	{
#if !SERVER
		BeginHeldPageProtection( request )?.RequestReviewedPageProtection( first, second, third, fourth, a, b, c, d, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedPageProtection( string first, string second, string third, string fourth,
		int a, int b, int c, int d, bool french, Guid request )
	{
#if SERVER
		ProtectReviewedHeldPage( Rpc.Caller, first, second, third, fourth, a, b, c, d, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestHeldPageProtection( string first, string second, string third, string fourth, bool french, Guid request )
	{
#if SERVER
		ProtectDisplayedPage( Rpc.Caller, first, second, third, fourth, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldPageProtection( Guid recipient, Guid request, int newlyProtected )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != heldPageProtectionRequest
			|| newlyProtected is < -1 or > 4 || !HasLocalRecipient( recipient )
			|| heldPageProtectionOwner is null || !ReferenceEquals( heldPageProtectionOwner, Connection.Local ) ) return;
		heldPageProtectionOwner = null;
		HeldPageProtectionReply?.Invoke( request, newlyProtected );
#endif
	}

	/// <summary>Protect two distinct held stacks together against discard for this session.</summary>
	public static void ProtectHeldPair( string first, string second, bool french ) =>
		Current?.RequestProtectHeldPair( first, second, french );

	[Rpc.Host]
	private void RequestProtectHeldPair( string first, string second, bool french )
	{
#if SERVER
		ProtectHeldStackPair( Rpc.Caller, first, second, french );
#endif
	}

#if !SERVER
	/// <summary>One private inventory snapshot in request order. Match the nonce before using counts.</summary>
	internal static event Action<Guid, int, int, int> QuickCountsReply;
#endif

	internal static void ReadQuickCounts( string first, string second, string third, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestQuickCounts( first, second, third, request );
	}

	[Rpc.Host]
	private void RequestQuickCounts( string first, string second, string third, Guid request )
	{
#if SERVER
		SendQuickCounts( Rpc.Caller, first, second, third, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveQuickCounts( Guid recipient, Guid request, int first, int second, int third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		QuickCountsReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>Read held quantities and session discard protection in quick slot order, including empty stacks.</summary>
	public static void ReadQuickSet( string first, string second, string third, bool french ) =>
		Current?.RequestQuickSet( first, second, third, french );

	[Rpc.Host]
	private void RequestQuickSet( string first, string second, string third, bool french )
	{
#if SERVER
		ShowQuickSet( Rpc.Caller, first, second, third, french );
#endif
	}

	/// <summary>Protect all three distinct held stacks together against discard for this session.</summary>
	public static void ProtectQuickSet( string first, string second, string third, bool french ) =>
		Current?.RequestProtectQuickSet( first, second, third, french );

	[Rpc.Host]
	private void RequestProtectQuickSet( string first, string second, string third, bool french )
	{
#if SERVER
		ProtectHeldSelection( Rpc.Caller, french, first, second, third );
#endif
	}

#if !SERVER
	internal static event Action<Guid, Guid, int, int> HeldProtectionReviewReply;
#endif

#if !SERVER
	internal static event Action<Guid, Guid, int> TaggedUnlockReviewReply;
#endif

	/// <summary>Review both held stacks together. Confirm through the existing held protection token.</summary>
	internal static void ReadPairProtectionReview( string first, string second, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPairProtectionReview( first, second, request );
	}

	[Rpc.Host]
	private void RequestPairProtectionReview( string first, string second, Guid request )
	{
#if SERVER
		SendPairProtectionReview( Rpc.Caller, first, second, request );
#endif
	}

	/// <summary>Review personal lock removal for the selected pair. Both stacks must still be held.</summary>
	internal static void ReadPairUnlockReview( string first, string second, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPairUnlockReview( first, second, request );
	}

	[Rpc.Host]
	private void RequestPairUnlockReview( string first, string second, Guid request )
	{
#if SERVER
		SendPairUnlockReview( Rpc.Caller, first, second, request );
#endif
	}

	/// <summary>Review new personal locks for the selected held quick slots. Uses the held protection reply and confirmation.</summary>
	internal static void ReadQuickProtectionReview( string first, string second, string third, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestQuickProtectionReview( first, second, third, request );
	}

	[Rpc.Host]
	private void RequestQuickProtectionReview( string first, string second, string third, Guid request )
	{
#if SERVER
		SendQuickProtectionReview( Rpc.Caller, first, second, third, request );
#endif
	}

	/// <summary>Review personal locks on the held quick slots. Uses the tagged unlock reply and confirmation.</summary>
	internal static void ReadQuickUnlockReview( string first, string second, string third, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestQuickUnlockReview( first, second, third, request );
	}

	[Rpc.Host]
	private void RequestQuickUnlockReview( string first, string second, string third, Guid request )
	{
#if SERVER
		SendQuickUnlockReview( Rpc.Caller, first, second, third, request );
#endif
	}

	internal static void ReadTaggedUnlockReview( string tag, Guid request )
	{
		if ( request != Guid.Empty && tag is { Length: >= 1 and <= 24 } )
			Current?.RequestTaggedUnlockReview( tag, request );
	}

	[Rpc.Host]
	private void RequestTaggedUnlockReview( string tag, Guid request )
	{
#if SERVER
		SendTaggedUnlockReview( Rpc.Caller, tag, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveTaggedUnlockReview( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count is < 0 or > 64
			|| (token == Guid.Empty) != (count == 0) ) return;
		TaggedUnlockReviewReply?.Invoke( request, token, count );
#endif
	}

#if !SERVER
	private Connection protectionBatchOwner;
	private Guid protectionBatchRequest;
	internal static event Action<Guid, int, int> ProtectionBatchResult;
#endif

#if !SERVER
	private static GameManager BeginProtectionBatch( Guid token, Guid request )
	{
		var manager = Current;
		if ( manager is null || token == Guid.Empty || request == Guid.Empty || request == manager.protectionBatchRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return null;
		manager.protectionBatchOwner = local;
		manager.protectionBatchRequest = request;
		return manager;
	}
#endif

	internal static void ConfirmProtectionBatch( Guid token, bool unlock, bool french, Guid request )
	{
#if !SERVER
		BeginProtectionBatch( token, request )?.RequestProtectionBatchConfirmation( token, unlock, french, request );
#endif
	}

	internal static void ConfirmDepletedRemoval( Guid token, bool french, Guid request )
	{
#if !SERVER
		BeginProtectionBatch( token, request )?.RequestDepletedBatchConfirmation( token, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestDepletedBatchConfirmation( Guid token, bool french, Guid request )
	{
#if SERVER
		ConfirmPersonalLockReview( Rpc.Caller, token, french, request, unlock: true, depleted: true );
#endif
	}

	[Rpc.Host]
	private void RequestProtectionBatchConfirmation( Guid token, bool unlock, bool french, Guid request )
	{
#if SERVER
		ConfirmProtectionBatch( Rpc.Caller, token, unlock, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveProtectionBatchResult( Guid recipient, Guid request, int changed, int remaining )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != protectionBatchRequest || !HasLocalRecipient( recipient )
			|| protectionBatchOwner is null || !ReferenceEquals( protectionBatchOwner, Connection.Local )
			|| changed is < -1 or > 64 || remaining is < -1 or > 64 || (changed == -1) != (remaining == -1) ) return;
		protectionBatchOwner = null;
		ProtectionBatchResult?.Invoke( request, changed, remaining );
#endif
	}

	internal static void ConfirmTaggedUnlock( Guid token, bool french )
	{
		if ( token != Guid.Empty ) Current?.RequestTaggedUnlockConfirmation( token, french );
	}

	[Rpc.Host]
	private void RequestTaggedUnlockConfirmation( Guid token, bool french )
	{
#if SERVER
		ConfirmTaggedUnlock( Rpc.Caller, token, french );
#endif
	}

	internal static void AbandonTaggedUnlock( Guid token )
	{
		if ( token != Guid.Empty ) Current?.RequestTaggedUnlockAbandon( token );
	}

	[Rpc.Host]
	private void RequestTaggedUnlockAbandon( Guid token )
	{
#if SERVER
		AbandonTaggedUnlock( Rpc.Caller, token );
#endif
	}

	internal static void ReadTaggedProtectionReview( string tag, Guid request )
	{
		if ( request != Guid.Empty && tag is { Length: >= 1 and <= 24 } )
			Current?.RequestTaggedProtectionReview( tag, request );
	}

	[Rpc.Host]
	private void RequestTaggedProtectionReview( string tag, Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, tag ?? string.Empty );
#endif
	}

	internal static void ReadDelistedUnlockReview( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestDelistedUnlockReview( request );
	}

	[Rpc.Host]
	private void RequestDelistedUnlockReview( Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, unlock: true, delistedOnly: true );
#endif
	}

	internal static void ReadDelistedProtectionReview( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestDelistedProtectionReview( request );
	}

	[Rpc.Host]
	private void RequestDelistedProtectionReview( Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, delistedOnly: true );
#endif
	}

	internal static void ReadLowStockUnlockReview( int maximumQuantity, Guid request )
	{
		if ( request != Guid.Empty && maximumQuantity is >= 1 and <= 9999 )
			Current?.RequestLowStockUnlockReview( maximumQuantity, request );
	}

	[Rpc.Host]
	private void RequestLowStockUnlockReview( int maximumQuantity, Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, unlock: true, maximumQuantity: maximumQuantity );
#endif
	}

	internal static void ReadHighStockUnlockReview( int minimumQuantity, Guid request )
	{
		if ( request != Guid.Empty && minimumQuantity is >= 1 and <= 9999 )
			Current?.RequestHighStockUnlockReview( minimumQuantity, request );
	}

	[Rpc.Host]
	private void RequestHighStockUnlockReview( int minimumQuantity, Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, unlock: true, minimumQuantity: minimumQuantity );
#endif
	}

	internal static void ReadLowStockProtectionReview( int maximumQuantity, Guid request )
	{
		if ( request != Guid.Empty && maximumQuantity is >= 1 and <= 9999 )
			Current?.RequestLowStockProtectionReview( maximumQuantity, request );
	}

	[Rpc.Host]
	private void RequestLowStockProtectionReview( int maximumQuantity, Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, maximumQuantity: maximumQuantity );
#endif
	}

	internal static void ReadHighStockProtectionReview( int minimumQuantity, Guid request )
	{
		if ( request != Guid.Empty && minimumQuantity is >= 1 and <= 9999 )
			Current?.RequestHighStockProtectionReview( minimumQuantity, request );
	}

	[Rpc.Host]
	private void RequestHighStockProtectionReview( int minimumQuantity, Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request, minimumQuantity: minimumQuantity );
#endif
	}

	internal static void ReadHeldProtectionReview( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestHeldProtectionReview( request );
	}

	[Rpc.Host]
	private void RequestHeldProtectionReview( Guid request )
	{
#if SERVER
		SendHeldProtectionReview( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldProtectionReview( Guid recipient, Guid request, Guid token, int additions, int available )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || additions < 0 || available is < 0 or > 64
			|| (token == Guid.Empty) != (additions == 0 || additions > available) ) return;
		HeldProtectionReviewReply?.Invoke( request, token, additions, available );
#endif
	}

	internal static void ConfirmHeldProtection( Guid token, bool french )
	{
		if ( token != Guid.Empty ) Current?.RequestHeldProtectionConfirmation( token, french );
	}

	[Rpc.Host]
	private void RequestHeldProtectionConfirmation( Guid token, bool french )
	{
#if SERVER
		ConfirmHeldProtection( Rpc.Caller, token, french );
#endif
	}

	internal static void AbandonHeldProtection( Guid token )
	{
		if ( token != Guid.Empty ) Current?.RequestHeldProtectionAbandon( token );
	}

	[Rpc.Host]
	private void RequestHeldProtectionAbandon( Guid token )
	{
#if SERVER
		AbandonHeldProtection( Rpc.Caller, token );
#endif
	}

	/// <summary>Protect all currently held stacks against discard for this session if they fit.</summary>
	public static void ProtectHeldStacks( bool french ) => Current?.RequestProtectHeldStacks( french );

	[Rpc.Host]
	private void RequestProtectHeldStacks( bool french )
	{
#if SERVER
		ProtectAllHeldStacks( Rpc.Caller, french );
#endif
	}

	/// <summary>Remove one discard protection only if this exact item is still depleted on the host.</summary>
	public static void UnprotectDepletedStack( string id, bool french ) =>
		Current?.RequestUnprotectDepletedStack( id, french );

	[Rpc.Host]
	private void RequestUnprotectDepletedStack( string id, bool french )
	{
#if SERVER
		RemoveDepletedProtection( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> LargestStackChoicesReply;
#endif

	internal static void ReadLargestStackChoices( int page, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 4 )
			Current?.RequestLargestStackChoices( page, request );
	}

	[Rpc.Host]
	private void RequestLargestStackChoices( int page, Guid request )
	{
#if SERVER
		SendLargestStackChoices( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveLargestStackChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		LargestStackChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> UnprotectedChoicesReply;
#endif

	internal static void ReadUnprotectedChoices( int page, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 4 )
			Current?.RequestUnprotectedChoices( page, request );
	}

	[Rpc.Host]
	private void RequestUnprotectedChoices( int page, Guid request )
	{
#if SERVER
		SendUnprotectedChoices( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveUnprotectedChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		UnprotectedChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> SmallestStackChoicesReply;
#endif

	internal static void ReadSmallestStackChoices( int page, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 4 )
			Current?.RequestSmallestStackChoices( page, request );
	}

	[Rpc.Host]
	private void RequestSmallestStackChoices( int page, Guid request )
	{
#if SERVER
		SendSmallestStackChoices( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSmallestStackChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		SmallestStackChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	internal static event Action<Guid, Guid, int> DepletedRemovalReply;
#endif

	internal static void ReadDepletedRemoval( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestDepletedRemoval( request );
	}

	[Rpc.Host]
	private void RequestDepletedRemoval( Guid request )
	{
#if SERVER
		SendDepletedRemoval( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDepletedRemoval( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count is < 0 or > 64
			|| (token == Guid.Empty) != (count == 0) ) return;
		DepletedRemovalReply?.Invoke( request, token, count );
#endif
	}

	internal static void ConfirmDepletedRemoval( Guid token, bool french )
	{
		if ( token != Guid.Empty ) Current?.RequestDepletedConfirmation( token, french );
	}

	[Rpc.Host]
	private void RequestDepletedConfirmation( Guid token, bool french )
	{
#if SERVER
		ConfirmDepletedRemoval( Rpc.Caller, token, french );
#endif
	}

	internal static void AbandonDepletedRemoval( Guid token )
	{
		if ( token != Guid.Empty ) Current?.RequestDepletedAbandon( token );
	}

	[Rpc.Host]
	private void RequestDepletedAbandon( Guid token )
	{
#if SERVER
		AbandonDepletedRemoval( Rpc.Caller, token );
#endif
	}

	/// <summary>Remove session discard protections only for items no longer held.</summary>
	public static void UnprotectDepletedStacks( bool french ) => Current?.RequestUnprotectDepletedStacks( french );

	[Rpc.Host]
	private void RequestUnprotectDepletedStacks( bool french )
	{
#if SERVER
		RemoveDepletedProtections( Rpc.Caller, french );
#endif
	}

	/// <summary>Check this session's discard protection without changing it.</summary>
	public static void ReadDiscardProtection( string id, bool french ) =>
		Current?.RequestDiscardProtectionStatus( id, french );

	[Rpc.Host]
	private void RequestDiscardProtectionStatus( string id, bool french )
	{
#if SERVER
		HandleDiscardProtection( Rpc.Caller, id, null, french );
#endif
	}

#if !SERVER
	private Connection depletedLocksOwner;
	private Guid depletedLocksRequest;
	private int depletedLocksPage;

	/// <summary>Request, page and up to four newline-separated IDs. Empty text clears the page.</summary>
	public static event Action<Guid, int, string> DepletedLocksReply;
#endif

	/// <summary>Request one private page of depleted protections. Supply a fresh nonempty nonce per request.</summary>
	public static void RequestDepletedLocks( int page, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || page is < 1 or > 16 || request == Guid.Empty
			|| request == manager.depletedLocksRequest || Connection.Local is not { } local
			|| !manager.HasLocalRecipient( local.Id ) ) return;
		manager.depletedLocksOwner = local;
		manager.depletedLocksRequest = request;
		manager.depletedLocksPage = page;
		manager.FetchDepletedLocks( page, request );
#endif
	}

	[Rpc.Host]
	private void FetchDepletedLocks( int page, Guid request )
	{
#if SERVER
		SendDepletedLocks( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDepletedLocks( Guid recipient, Guid request, int page, string rows )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( Connection.Local, depletedLocksOwner )
			|| request == Guid.Empty || request != depletedLocksRequest || page != depletedLocksPage ) return;
		depletedLocksOwner = null;
		depletedLocksPage = 0;
		DepletedLocksReply?.Invoke( request, page, rows ?? "" );
#endif
	}

	/// <summary>Review up to three unprotected stacks that fit one discard. No items are removed.</summary>
	public static void ReadReclaimableStacks( int page, bool french ) =>
		Current?.RequestReclaimableStacks( page, french );

	[Rpc.Host]
	private void RequestReclaimableStacks( int page, bool french )
	{
#if SERVER
		ShowReclaimableStacks( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	private Connection reclaimableOwner;
	private Guid reclaimableRequest;
	internal static event Action<Guid, string, string, string, string> ReclaimableChoicesReply;
#endif

	internal static void ReadReclaimableChoices( int page, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( request == Guid.Empty || page < 1 || page > int.MaxValue / 4 || manager is null
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reclaimableOwner = local;
		manager.reclaimableRequest = request;
		manager.RequestReclaimableChoices( page, request );
#endif
	}

	[Rpc.Host]
	private void RequestReclaimableChoices( int page, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowReclaimableStacks( Rpc.Caller, page, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReclaimableChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || request != reclaimableRequest || !HasLocalRecipient( recipient )
			|| !ReferenceEquals( reclaimableOwner, Connection.Local ) ) return;
		reclaimableOwner = null;
		reclaimableRequest = Guid.Empty;
		ReclaimableChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

#if !SERVER
	private Connection personalLockOwner;
	private Guid personalLockRequest;
	internal static event Action<Guid, string, string, string, string> PersonalLockChoicesResult;
#endif

	internal static void ReadPersonalLockChoices( int page, Guid request ) =>
		ReadLockChoices( page, request, null );

	internal static void ReadLockedStockChoices( int minimum, int maximum, int page, Guid request )
	{
		if ( minimum >= 0 && maximum <= 9999 && minimum <= maximum )
			ReadLockChoices( page, request, (minimum, maximum) );
	}

	private static void ReadLockChoices( int page, Guid request, (int Minimum, int Maximum)? range )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || page is < 1 or > 16 || request == Guid.Empty || request == manager.personalLockRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.personalLockOwner = local;
		manager.personalLockRequest = request;
		if ( range is { } filter )
			manager.RequestLockedStockChoices( filter.Minimum, filter.Maximum, page, request );
		else
			manager.RequestPersonalLockChoices( page, request );
#endif
	}

	[Rpc.Host]
	private void RequestLockedStockChoices( int minimum, int maximum, int page, Guid request )
	{
#if SERVER
		ShowProtectedStacks( Rpc.Caller, page, false, (minimum, maximum), request );
#endif
	}

	[Rpc.Host]
	private void RequestPersonalLockChoices( int page, Guid request )
	{
#if SERVER
		SendPersonalLockChoices( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePersonalLockChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || request != personalLockRequest || !HasLocalRecipient( recipient )
			|| !ReferenceEquals( personalLockOwner, Connection.Local ) ) return;
		personalLockOwner = null;
		PersonalLockChoicesResult?.Invoke( request, first, second, third, fourth );
#endif
	}

	/// <summary>Inspect personal locks within an inclusive quantity range. Zero includes depleted stacks.</summary>
	internal static void ReadLockedStockRange( int minimum, int maximum, int page, bool french ) =>
		Current?.RequestLockedStockRange( minimum, maximum, page, french );

	[Rpc.Host]
	private void RequestLockedStockRange( int minimum, int maximum, int page, bool french )
	{
#if SERVER
		ShowProtectedStacks( Rpc.Caller, page, french, (minimum, maximum) );
#endif
	}

	/// <summary>Read four protected IDs and current quantities, including depleted stacks.</summary>
	public static void ReadProtectedStacks( int page, bool french ) =>
		Current?.RequestProtectedStacks( page, french );

	[Rpc.Host]
	private void RequestProtectedStacks( int page, bool french )
	{
#if SERVER
		ShowProtectedStacks( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	private sealed record DiscardNotice( Connection Owner, Guid Request, string Item, int Quantity, double Started )
	{
		internal double LastSample { get; set; } = Started;
	}
	private DiscardNotice discardNotice;

	private DiscardNotice TrackDiscardNotice( string id, int quantity, string requestId, bool reviewed )
	{
		discardNotice = null;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now < 0 || Connection.Local is not { } local || !HasLocalRecipient( local.Id )
			|| id is not { Length: >= 3 and <= 65 } || quantity <= 0 || requestId is not { Length: 32 }
			|| !Guid.TryParseExact( requestId, "N", out var request ) || request == Guid.Empty ) return null;
		return discardNotice = new( local, request, id, quantity, now );
	}

	private DiscardNotice CurrentDiscardNotice()
	{
		if ( discardNotice is not { } notice ) return null;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now < notice.LastSample || !ReferenceEquals( notice.Owner, Connection.Local )
			|| !HasLocalRecipient( notice.Owner.Id ) ) return discardNotice = null;
		notice.LastSample = now;
		return notice;
	}
#endif

	private void DispatchInventoryDiscard( string id, int quantity, string requestId, int? expectedCount )
	{
		void Send()
		{
			if ( expectedCount is int count ) DiscardReviewedStack( id, quantity, requestId, count );
			else DiscardHeldStack( id, quantity, requestId );
		}
#if SERVER
		Send();
#else
		var notice = TrackDiscardNotice( id, quantity, requestId, expectedCount.HasValue );
		try { Send(); }
		catch
		{
			// A nested submission may already own the notice.
			if ( ReferenceEquals( discardNotice, notice ) ) discardNotice = null;
			throw;
		}
#endif
	}

	/// <summary>Discard only from the reviewed stack count. Keep the same count and request GUID on retry.</summary>
	public static void RequestReviewedDiscard( string id, int quantity, string requestId, int expectedCount ) =>
		Current?.DispatchInventoryDiscard( id, quantity, requestId, expectedCount );

	[Rpc.Host]
	private void DiscardReviewedStack( string id, int quantity, string requestId, int expectedCount )
	{
#if SERVER
		DiscardInventory( Rpc.Caller, id, quantity, requestId, expectedCount );
#endif
	}

	/// <summary>Confirm removal from a held stack. Reuse the same nonempty request GUID on retry.</summary>
	public static void RequestInventoryDiscard( string id, int quantity, string requestId ) =>
		Current?.DispatchInventoryDiscard( id, quantity, requestId, null );

	[Rpc.Host]
	private void DiscardHeldStack( string id, int quantity, string requestId )
	{
#if SERVER
		DiscardInventory( Rpc.Caller, id, quantity, requestId );
#endif
	}

#if !SERVER
	/// <summary>Request, product, newly removed quantity and current held count. Match the pending visit and request.</summary>
	public static event Action<Guid, string, int, int> InventoryDiscardResult;

	/// <summary>Same result with why fewer units than asked were removed (<see cref="DrnDiscardRefusal.None"/> when all were):
	/// request, product, removed, remaining, reason. Raised right after <see cref="InventoryDiscardResult"/>.</summary>
	internal static event Action<Guid, string, int, int, DrnDiscardRefusal> InventoryDiscardOutcome;

	/// <summary>Matching queued request, product and confirmed units so far. Only the final result refreshes holdings.</summary>
	public static event Action<Guid, string, int> InventoryDiscardPending;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDiscardPending( Guid recipient, Guid request, string id, int removed )
	{
#if !SERVER
		if ( Current != this || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		CurrentDiscardNotice();
		InventoryDiscardPending?.Invoke( request, id, removed );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveInventoryDiscard( Guid recipient, Guid request, string id, int removed, int remaining, int reason = 0 )
	{
#if !SERVER
		if ( Current != this || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| !Enum.IsDefined( (DrnDiscardRefusal)reason ) ) return;
		var disabled = reason == (int)DrnDiscardRefusal.Disabled;
		var serverProtected = reason == (int)DrnDiscardRefusal.Protected;

		// Guide acceptance consumes its request. Check the live visit before delivering the result.
		var notice = CurrentDiscardNotice();
		if ( notice is not null && request == notice.Request && id == notice.Item )
		{
			discardNotice = null;
			if ( (disabled || serverProtected) && removed >= 0 && removed < notice.Quantity && remaining >= 0 )
			{
				var language = Game.Language?.SelectedCode;
				var french = string.Equals( language, "fr", StringComparison.OrdinalIgnoreCase )
					|| language?.StartsWith( "fr-", StringComparison.OrdinalIgnoreCase ) == true;
				var message = serverProtected
					? (french ? "Le serveur protège cet objet contre la suppression." : "The server protects this item from discard.")
					: (french ? "La suppression d’objets est désactivée sur ce serveur." : "Inventory discard is disabled on this server.");
				privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
			}
		}
		InventoryDiscardResult?.Invoke( request, id, removed, remaining );
		InventoryDiscardOutcome?.Invoke( request, id, removed, remaining, (DrnDiscardRefusal)reason );
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>Why a discard removed fewer units than asked. Values are sent; never renumber.</summary>
	public enum DrnDiscardRefusal
	{
		/// <summary>Every unit asked for was removed.</summary>
		None = 0,
		/// <summary>Discarding is off on this server.</summary>
		Disabled = 1,
		/// <summary>The server protects this item from discard.</summary>
		Protected = 2,
		/// <summary>The player locked this item against discard.</summary>
		Locked = 3,
		/// <summary>Not enough unequipped units held.</summary>
		NotOwned = 4,
		/// <summary>The stack changed since it was reviewed, or while units were being removed.</summary>
		AmountChanged = 5,
		/// <summary>More units than the server allows in one discard.</summary>
		OverLimit = 6,
		/// <summary>Not done for another reason (server busy, storage refused).</summary>
		Unavailable = 7,
	}
}
