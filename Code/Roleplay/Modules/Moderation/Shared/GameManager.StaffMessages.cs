public sealed partial class GameManager
{
#if !SERVER
	partial void OpenStaffComposer( Action<string> submit );
	partial void PresentStaffMessage( string text );
#endif

	/// <summary>Compose locally without passing message contents through the console.</summary>
	[ConCmd( "rp_staff", Help = "Compose a message to currently authorized staff." )]
	public static void ComposeStaffMessage()
	{
#if !SERVER
		var manager = Current;
		if ( manager != null ) manager.OpenStaffComposer( manager.SubmitStaffDraft );
#endif
	}

#if !SERVER
	internal void SubmitStaffDraft( string text )
	{
		if ( !ReferenceEquals( Current, this ) ) return;
		if ( DarkRPNext.Client.DrnMenu.FrenchSelected() )
			RequestFrenchStaffMessage( text );
		else
			RequestStaffMessage( text );
	}
#endif

#if !SERVER
	private Guid staffDraftRequest;
	private Connection staffDraftOwner;
	internal static event Action<Guid, bool> StaffDraftResult;
#endif

	internal static void SendStaffDraft( string text, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.staffDraftRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.staffDraftOwner = local;
		manager.staffDraftRequest = request;
		manager.RequestStaffDraft( text, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestStaffDraft( string text, bool french, Guid request )
	{
#if SERVER
		SendStaffDraft( Rpc.Caller, text, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffDraftResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != staffDraftRequest || !HasLocalRecipient( recipient )
			|| staffDraftOwner is null || !ReferenceEquals( staffDraftOwner, Connection.Local ) ) return;
		staffDraftOwner = null;
		StaffDraftResult?.Invoke( request, accepted );
#endif
	}

	[Rpc.Host]
	private void RequestFrenchStaffMessage( string text )
	{
#if SERVER
		SendStaffMessage( Rpc.Caller, text, french: true );
#endif
	}

#if !SERVER
	private Guid staffAccessRequest;
	private Connection staffAccessOwner;
	internal static event Action<Guid, bool, bool, bool, bool> StaffAccessSnapshotReply;
#endif

	internal static void ReadStaffAccessSnapshot( Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || Connection.Local is not { } local ) return;
		manager.staffAccessRequest = request;
		manager.staffAccessOwner = local;
		manager.RequestStaffAccessSnapshot( request );
#endif
	}

	[Rpc.Host]
	private void RequestStaffAccessSnapshot( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowMyStaffAccess( Rpc.Caller, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffAccessSnapshot( Guid recipient, Guid request, bool read, bool resolve, bool message, bool audit )
	{
#if !SERVER
		if ( request == Guid.Empty || request != staffAccessRequest || !HasLocalRecipient( recipient )
			|| !ReferenceEquals( staffAccessOwner, Connection.Local ) ) return;
		staffAccessRequest = Guid.Empty;
		staffAccessOwner = null;
		StaffAccessSnapshotReply?.Invoke( request, read, resolve, message, audit );
#endif
	}

	/// <summary>Privately check available staff actions. Each action still checks its own permissions.</summary>
	public static void ReadMyStaffAccess( bool french ) => Current?.RequestMyStaffAccess( french );

	[Rpc.Host]
	private void RequestMyStaffAccess( bool french )
	{
#if SERVER
		ShowMyStaffAccess( Rpc.Caller, french );
#endif
	}

#if !SERVER
	/// <summary>Request, one-use token and count of claimed reports with pending outgoing invitations.</summary>
	internal static event Action<Guid, Guid, int> ReviewCancellationReply;
#endif

	internal static void AbandonReviewDismissal( Guid token )
	{
		if ( token != Guid.Empty ) Current?.RequestAbandonReviewPreview( token, outgoing: false );
	}

	internal static void AbandonReviewCancellation( Guid token )
	{
		if ( token != Guid.Empty ) Current?.RequestAbandonReviewPreview( token, outgoing: true );
	}

	[Rpc.Host]
	private void RequestAbandonReviewPreview( Guid token, bool outgoing )
	{
#if SERVER
		AbandonReviewPreview( Rpc.Caller, token, outgoing );
#endif
	}

	internal static void ReadReviewCancellation( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestOutgoingReviewPreview( request );
	}

	[Rpc.Host]
	private void RequestOutgoingReviewPreview( Guid request )
	{
#if SERVER
		SendReviewCancellation( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewCancellation( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count < 0
			|| (token == Guid.Empty) != (count == 0) ) return;
		ReviewCancellationReply?.Invoke( request, token, count );
#endif
	}

#if !SERVER
	private Guid reviewBatchRequest;
	private static Action retireReviewBatch;
	private Connection reviewBatchOwner;
	internal static event Action<Guid, int> ReviewBatchResult;
#endif

	internal static void ConfirmReviewCancellation( Guid token, bool french, Guid request ) =>
		SubmitReviewBatch( token, true, french, request );

	internal static void ConfirmReviewDismissal( Guid token, bool french, Guid request ) =>
		SubmitReviewBatch( token, false, french, request );

	private static void SubmitReviewBatch( Guid token, bool outgoing, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || token == Guid.Empty || request == Guid.Empty || request == manager.reviewBatchRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reviewBatchOwner = local;
		manager.reviewBatchRequest = request;
		// Capture only the nonce. A listener can start another review during invalidation.
		StaffChoicesInvalidated -= retireReviewBatch;
		retireReviewBatch = ReviewBatchRetirement( request );
		StaffChoicesInvalidated += retireReviewBatch;
		manager.RequestReviewBatchConfirmation( token, outgoing, french, request );
#endif
	}

#if !SERVER
	private static Action ReviewBatchRetirement( Guid request ) => () =>
	{
		if ( Current is { } manager && manager.reviewBatchRequest == request )
			manager.reviewBatchOwner = null;
	};
#endif

	[Rpc.Host]
	private void RequestReviewBatchConfirmation( Guid token, bool outgoing, bool french, Guid request )
	{
#if SERVER
		ConfirmReviewBatch( Rpc.Caller, token, outgoing, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewBatchResult( Guid recipient, Guid request, int changed )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reviewBatchRequest || changed < -1
			|| !HasLocalRecipient( recipient ) || reviewBatchOwner is null || !ReferenceEquals( reviewBatchOwner, Connection.Local ) ) return;
		reviewBatchOwner = null;
		StaffChoicesInvalidated -= retireReviewBatch;
		retireReviewBatch = null;
		ReviewBatchResult?.Invoke( request, changed );
#endif
	}

	internal static void ConfirmReviewCancellation( Guid token, bool french )
	{
		if ( token != Guid.Empty ) Current?.RequestOutgoingReviewConfirmation( token, french );
	}

	[Rpc.Host]
	private void RequestOutgoingReviewConfirmation( Guid token, bool french )
	{
#if SERVER
		ConfirmReviewCancellation( Rpc.Caller, token, french );
#endif
	}

#if !SERVER
	private Guid singleCancellationRequest;
	private Connection singleCancellationOwner;
	private static Action retireSingleCancellation;
	internal static event Action<Guid, int> ReviewCancellationResult;
#endif

	internal static void CancelReviewRequests( string id, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.singleCancellationRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.singleCancellationOwner = local;
		manager.singleCancellationRequest = request;
		StaffChoicesInvalidated -= retireSingleCancellation;
		retireSingleCancellation = () =>
		{
			if ( Current is { } current && current.singleCancellationRequest == request )
				current.singleCancellationOwner = null;
		};
		StaffChoicesInvalidated += retireSingleCancellation;
		manager.RequestSingleReviewCancellation( id, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestSingleReviewCancellation( string id, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) CancelOwnReviewRequests( Rpc.Caller, id, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewCancellationResult( Guid recipient, Guid request, int stopped )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != singleCancellationRequest || stopped < -1
			|| !HasLocalRecipient( recipient ) || singleCancellationOwner is null
			|| !ReferenceEquals( singleCancellationOwner, Connection.Local ) ) return;
		singleCancellationOwner = null;
		StaffChoicesInvalidated -= retireSingleCancellation;
		retireSingleCancellation = null;
		ReviewCancellationResult?.Invoke( request, stopped );
#endif
	}

	/// <summary>Withdraw outstanding review requests on your exact claim without releasing it.</summary>
	public static void CancelReviewRequests( string id, bool french ) => Current?.RequestReviewCancellation( id, french );

	[Rpc.Host]
	private void RequestReviewCancellation( string id, bool french )
	{
#if SERVER
		CancelOwnReviewRequests( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, Guid, int> ReviewDismissalReply;
#endif

	internal static void ReadReviewDismissal( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestInboxDismissalReview( request );
	}

	[Rpc.Host]
	private void RequestInboxDismissalReview( Guid request )
	{
#if SERVER
		SendReviewDismissal( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewDismissal( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count < 0
			|| (token == Guid.Empty) != (count == 0) ) return;
		ReviewDismissalReply?.Invoke( request, token, count );
#endif
	}

	internal static void ConfirmReviewDismissal( Guid token, bool french )
	{
		if ( token != Guid.Empty ) Current?.RequestInboxDismissalConfirmation( token, french );
	}

	[Rpc.Host]
	private void RequestInboxDismissalConfirmation( Guid token, bool french )
	{
#if SERVER
		ConfirmReviewDismissal( Rpc.Caller, token, french );
#endif
	}

	/// <summary>Privately acknowledge one invitation without dismissing it or taking the case.</summary>
	public static void AcknowledgeReviewRequest( string id, bool french ) => Current?.RequestReviewAcknowledgment( id, french );

	[Rpc.Host]
	private void RequestReviewAcknowledgment( string id, bool french )
	{
#if SERVER
		AcknowledgeOwnReviewRequest( Rpc.Caller, id, french );
#endif
	}

	/// <summary>Privately tell the claimant you cannot help and dismiss only your invitation.</summary>
	public static void DeclineReviewRequest( string id, bool french ) => Current?.RequestReviewDecline( id, french );

	[Rpc.Host]
	private void RequestReviewDecline( string id, bool french )
	{
#if SERVER
		DeclineOwnReviewRequest( Rpc.Caller, id, french );
#endif
	}

	/// <summary>Dismiss one exact request from your own inbox without releasing or resolving a report.</summary>
	public static void DismissReviewRequest( string id, bool french ) => Current?.RequestReviewDismissal( id, french );

	[Rpc.Host]
	private void RequestReviewDismissal( string id, bool french )
	{
#if SERVER
		DismissOwnReviewRequest( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	/// <summary>Private second-review inbox IDs. Empty strings mark unused slots.</summary>
	internal static event Action<Guid, string, string, string> ReviewRequestChoicesReply;
#endif

	internal static void RequestReviewRequestChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchReviewRequestChoices( page, french, request );
	}

	[Rpc.Host]
	private void FetchReviewRequestChoices( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ShowMyReviewRequests( Rpc.Caller, page, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewRequestChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		ReviewRequestChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>List up to three current second-review requests sent to this admission. No claim is taken.</summary>
	public static void ReadMyReviewRequests( int page, bool french ) => Current?.RequestMyReviewRequests( page, french );

	[Rpc.Host]
	private void RequestMyReviewRequests( int page, bool french )
	{
#if SERVER
		ShowMyReviewRequests( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Pause only new invitations for five minutes. An indefinite pause takes priority.</summary>
	public static void PauseReviewRequestsForFiveMinutes( bool french ) => Current?.RequestFiveMinuteReviewBreak( french );

	[Rpc.Host]
	private void RequestFiveMinuteReviewBreak( bool french )
	{
#if SERVER
		PauseReviewRequestsForFiveMinutes( Rpc.Caller, french );
#endif
	}

	/// <summary>Pause new invitations for fifteen minutes without replacing an existing break.</summary>
	internal static void PauseReviewRequestsForFifteenMinutes( bool french ) => Current?.RequestFifteenMinuteReviewBreak( french );

	[Rpc.Host]
	private void RequestFifteenMinuteReviewBreak( bool french )
	{
#if SERVER
		PauseReviewRequestsForFifteenMinutes( Rpc.Caller, french );
#endif
	}

	/// <summary>Pause or resume new incoming second reviews for this session. Existing requests remain available.</summary>
	public static void SetReviewAvailability( bool available, bool french ) =>
		Current?.RequestReviewAvailability( available, french );

	[Rpc.Host]
	private void RequestReviewAvailability( bool available, bool french )
	{
#if SERVER
		ReviewAvailability( Rpc.Caller, available, french );
#endif
	}

#if !SERVER
	/// <summary>Seconds remaining, zero available, -1 indefinite, -2 unavailable.</summary>
	internal static event Action<Guid, int> ReviewPauseReply;
#endif

	internal static void ReadReviewPause( Guid request, bool french )
	{
		if ( request != Guid.Empty ) Current?.RequestReviewPause( request );
	}

	[Rpc.Host]
	private void RequestReviewPause( Guid request )
	{
#if SERVER
		SendReviewPause( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewPause( Guid recipient, Guid request, int seconds )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || seconds is < -2 or > 900 ) return;
		ReviewPauseReply?.Invoke( request, seconds );
#endif
	}

	public static void ReadReviewAvailability( bool french ) => Current?.RequestReviewAvailabilityStatus( french );

	[Rpc.Host]
	private void RequestReviewAvailabilityStatus( bool french )
	{
#if SERVER
		ReviewAvailability( Rpc.Caller, null, french );
#endif
	}

#if !SERVER
	/// <summary>Reviewer availability is independent of the send cooldown. -1 means unavailable.</summary>
	internal static event Action<Guid, bool, int> ReviewReadinessReply;
#endif

	internal static void ReadReviewReadiness( string id, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestReviewReadiness( id, french, request );
	}

	[Rpc.Host]
	private void RequestReviewReadiness( string id, bool french, Guid request )
	{
#if SERVER
		HandleReportAssistance( Rpc.Caller, id, french, statusOnly: true, request: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewReadiness( Guid recipient, Guid request, bool available, int waitMs )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || !HasLocalRecipient( recipient )
			|| waitMs is < -1 or > 60000 || (available && waitMs == -1) ) return;
		ReviewReadinessReply?.Invoke( request, available, waitMs );
#endif
	}

	/// <summary>Check whether another reviewer can be requested without contacting anyone.</summary>
	public static void ReadReportAssistanceStatus( string id, bool french ) => Current?.RequestAssistanceStatus( id, french );

	[Rpc.Host]
	private void RequestAssistanceStatus( string id, bool french )
	{
#if SERVER
		HandleReportAssistance( Rpc.Caller, id, french, statusOnly: true );
#endif
	}

#if !SERVER
	private Guid reviewDispatchRequest;
	private Connection reviewDispatchOwner;
	private static Action retireReviewDispatch;
	internal static event Action<Guid, int> ReviewDispatchReply;
#endif

	internal static void RequestReportAssistance( string id, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reviewDispatchRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reviewDispatchOwner = local;
		manager.reviewDispatchRequest = request;
		StaffChoicesInvalidated -= retireReviewDispatch;
		retireReviewDispatch = () =>
		{
			if ( Current is { } current && current.reviewDispatchRequest == request )
				current.reviewDispatchOwner = null;
		};
		StaffChoicesInvalidated += retireReviewDispatch;
		manager.RequestReviewDispatch( id, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewDispatch( string id, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) HandleReportAssistance( Rpc.Caller, id, french, statusOnly: false, request: request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReviewDispatch( Guid recipient, Guid request, int invitations )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reviewDispatchRequest || invitations < -1
			|| !HasLocalRecipient( recipient ) || reviewDispatchOwner is null
			|| !ReferenceEquals( reviewDispatchOwner, Connection.Local ) ) return;
		reviewDispatchOwner = null;
		StaffChoicesInvalidated -= retireReviewDispatch;
		retireReviewDispatch = null;
		ReviewDispatchReply?.Invoke( request, invitations );
#endif
	}

	/// <summary>Ask other authorized reviewers for help with this session's claimed report.</summary>
	public static void RequestReportAssistance( string id, bool french ) => Current?.RequestSecondReviewer( id, french );

	[Rpc.Host]
	private void RequestSecondReviewer( string id, bool french )
	{
#if SERVER
		AskForReportAssistance( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	/// <summary>Maximum UTF-16 units and remaining milliseconds. A wait of -1 means unavailable.</summary>
	internal static event Action<Guid, int, int> StaffSendLimitsReply;
#endif

	internal static void ReadStaffSendLimits( Guid request, bool french )
	{
		if ( request != Guid.Empty ) Current?.RequestStaffSendLimits( request, french );
	}

	[Rpc.Host]
	private void RequestStaffSendLimits( Guid request, bool french )
	{
#if SERVER
		ShowStaffSendLimits( Rpc.Caller, request, french );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffSendLimits( Guid recipient, Guid request, int maxLength, int remainingMs )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient )
			|| maxLength is < 1 or > 512 || remainingMs is < -1 or > 60000 ) return;
		StaffSendLimitsReply?.Invoke( request, maxLength, remainingMs );
#endif
	}

	/// <summary>Check your current staff message limits privately without posting.</summary>
	public static void ReadStaffMessageStatus( bool french ) => Current?.RequestStaffMessageStatus( french );

	[Rpc.Host]
	private void RequestStaffMessageStatus( bool french )
	{
#if SERVER
		ShowStaffMessageStatus( Rpc.Caller, french );
#endif
	}

	[Rpc.Host]
	private void RequestStaffMessage( string text )
	{
#if SERVER
		SendStaffMessage( Rpc.Caller, text );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffMessage( Guid recipient, string text )
	{
#if !SERVER
		if ( HasLocalRecipient( recipient ) ) PresentStaffMessage( text );
#endif
	}
}
