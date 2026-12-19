public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Private suggestion only. Empty ID and zero gain mean no current choice.</summary>
	internal static event Action<Guid, string, int> SuggestedMealReply;
#endif

	internal static void RequestSuggestedMeal( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchSuggestedMeal( french, request );
	}

	[Rpc.Host]
	private void FetchSuggestedMeal( bool french, Guid request )
	{
#if SERVER
		ReadSuggestedMeal( Rpc.Caller, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveSuggestedMeal( Guid recipient, Guid request, string id, int gain )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		SuggestedMealReply?.Invoke( request, id, gain );
#endif
	}

	/// <summary>Look up one exact saved stack on page one. Supply a fresh N-format nonce.</summary>
	internal static void RequestExactHeldItem( string id, string nonce ) =>
		Current?.RequestExactHeldPage( id, nonce );

	[Rpc.Host]
	private void RequestExactHeldPage( string id, string nonce )
	{
#if SERVER
		ReadExactHeldItem( Rpc.Caller, id, nonce );
#endif
	}

	/// <summary>Pick a positive stack up to the inclusive quantity, fewest first. Supply a fresh page nonce.</summary>
	internal static void RequestLowHeldItems( int page, string nonce, int maximumQuantity ) =>
		Current?.RequestLowHeldPage( page, nonce, maximumQuantity );

	[Rpc.Host]
	private void RequestLowHeldPage( int page, string nonce, int maximumQuantity )
	{
#if SERVER
		ReadLowHeldItems( Rpc.Caller, page, nonce, maximumQuantity );
#endif
	}

	/// <summary>Request a private page ordered by ID or by descending quantity with ordinal ID ties.</summary>
	internal static void RequestSortedHeldItems( int page, string nonce, bool byQuantity ) =>
		Current?.RequestHeldPage( page, nonce, byQuantity );

	[Rpc.Host]
	private void RequestHeldPage( int page, string nonce, bool byQuantity )
	{
#if SERVER
		ReadSortedHeldItems( Rpc.Caller, page, nonce, byQuantity );
#endif
	}

	/// <summary>Match a literal ID fragment up to 65 characters. Use a fresh nonce when changing the filter.</summary>
	internal static void RequestFilteredHeldItems( int page, string nonce, bool byQuantity, string filter ) =>
		Current?.RequestFilteredHeldPage( page, nonce, byQuantity, filter );

	[Rpc.Host]
	private void RequestFilteredHeldPage( int page, string nonce, bool byQuantity, string filter )
	{
#if SERVER
		ReadFilteredHeldItems( Rpc.Caller, page, nonce, byQuantity, filter );
#endif
	}

	/// <summary>Search approved held product names and localized labels. Rows retain exact IDs.</summary>
	internal static void RequestHeldByLabel( int page, string nonce, bool byQuantity, string filter, bool french ) =>
		Current?.RequestHeldLabelPage( page, nonce, byQuantity, filter, french );

	[Rpc.Host]
	private void RequestHeldLabelPage( int page, string nonce, bool byQuantity, string filter, bool french )
	{
#if SERVER
		ReadFilteredHeldItems( Rpc.Caller, page, nonce, byQuantity, filter, byLabel: true, french: french );
#endif
	}

#if !SERVER
	/// <summary>Three literal tags or empty slots. Unavailable data produces no tag page.</summary>
	internal static event Action<Guid, string, string, string> HeldTagsReply;
#endif

	internal static void RequestHeldTags( int page, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchHeldTags( page, request );
	}

	[Rpc.Host]
	private void FetchHeldTags( int page, Guid request )
	{
#if SERVER
		ReadHeldTags( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldTags( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		HeldTagsReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>Pick positive saved stacks with one exact configured tag. Use a fresh nonce per page.</summary>
	internal static void RequestHeldByTag( int page, string nonce, bool byQuantity, string tag ) =>
		Current?.RequestHeldTagPage( page, nonce, byQuantity, tag );

	[Rpc.Host]
	private void RequestHeldTagPage( int page, string nonce, bool byQuantity, string tag )
	{
#if SERVER
		ReadFilteredHeldItems( Rpc.Caller, page, nonce, byQuantity, tag, byTag: true );
#endif
	}

	/// <summary>Search held IDs missing from the current approved catalog. Use a fresh nonce per page.</summary>
	internal static void RequestDelistedHeldItems( int page, string nonce, bool byQuantity, string filter ) =>
		Current?.RequestDelistedHeldPage( page, nonce, byQuantity, filter );

	[Rpc.Host]
	private void RequestDelistedHeldPage( int page, string nonce, bool byQuantity, string filter )
	{
#if SERVER
		ReadFilteredHeldItems( Rpc.Caller, page, nonce, byQuantity, filter, delistedOnly: true );
#endif
	}

	/// <summary>Pick a held stack without discard protection, largest first. Use a fresh nonce per page.</summary>
	internal static void RequestUnprotectedHeldItems( int page, string nonce ) =>
		Current?.RequestUnprotectedHeldPage( page, nonce );

	[Rpc.Host]
	private void RequestUnprotectedHeldPage( int page, string nonce )
	{
#if SERVER
		ReadUnprotectedHeldItems( Rpc.Caller, page, nonce );
#endif
	}

	/// <summary>Read positive stacks without either discard protection. This reserves nothing.</summary>
	internal static void RequestDiscardCandidateItems( int page, string nonce, bool byQuantity, string filter ) =>
		Current?.RequestDiscardCandidatePage( page, nonce, byQuantity, filter );

	[Rpc.Host]
	private void RequestDiscardCandidatePage( int page, string nonce, bool byQuantity, string filter )
	{
#if SERVER
		ReadFilteredHeldItems( Rpc.Caller, page, nonce, byQuantity, filter, discardView: HeldDiscardView.Candidates );
#endif
	}

	/// <summary>Read held stacks protected by server product policy, independent of session locks.</summary>
	internal static void RequestServerProtectedHeldItems( int page, string nonce, bool byQuantity, string filter ) =>
		Current?.RequestServerProtectedHeldPage( page, nonce, byQuantity, filter );

	[Rpc.Host]
	private void RequestServerProtectedHeldPage( int page, string nonce, bool byQuantity, string filter )
	{
#if SERVER
		ReadFilteredHeldItems( Rpc.Caller, page, nonce, byQuantity, filter, discardView: HeldDiscardView.ServerProtected );
#endif
	}

	/// <summary>Choose from positive stacks protected in this session. Use a fresh nonce per request.</summary>
	internal static void RequestProtectedHeldItems( int page, string nonce, bool byQuantity, string filter ) =>
		Current?.RequestProtectedHeldPage( page, nonce, byQuantity, filter );

	[Rpc.Host]
	private void RequestProtectedHeldPage( int page, string nonce, bool byQuantity, string filter )
	{
#if SERVER
		ReadProtectedHeldItems( Rpc.Caller, page, nonce, byQuantity, filter );
#endif
	}

#if !SERVER
	/// <summary>Private held page after guide delivery. Match the page and request before reading rows.</summary>
	internal static event Action<int, Guid, string> HeldItemPageReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHeldItems( Guid recipient, int page, Guid requestId, string rows )
	{
#if !SERVER
		if ( Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		HeldItemPageReply?.Invoke( page, requestId, rows );
#endif
	}
}
