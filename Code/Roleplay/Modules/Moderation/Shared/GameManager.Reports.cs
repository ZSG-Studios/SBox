public sealed partial class GameManager
{
#if !SERVER
	internal static event Action StaffChoicesInvalidated;
	internal static event Action PendingDetailsInvalidated;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffChoicesInvalidated( Guid recipient )
	{
#if !SERVER
		if ( recipient == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		staffAccessRequest = Guid.Empty;
		staffAccessOwner = null;
		staffDraftRequest = Guid.Empty;
		staffDraftOwner = null;
		reportClaimRequest = Guid.Empty;
		reportClaimOwner = null;
		reportResolutionRequest = Guid.Empty;
		reportResolutionOwner = null;
		reportDetailsRequest = Guid.Empty;
		reportDetailsOwner = null;
		claimReleaseRequest = Guid.Empty;
		claimReleaseOwner = null;
		StaffChoicesInvalidated?.Invoke();
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePendingDetailsInvalidated( Guid recipient )
	{
#if !SERVER
		if ( recipient == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		PendingDetailsInvalidated?.Invoke();
#endif
	}

	/// <summary>Open the local form. Never put report text in console history.</summary>
	[ConCmd( "rp_report", Help = "Open a private report form. Enter the other player's SteamID64 and reason there." )]
	public static void ReportPlayer()
	{
#if !SERVER
		var manager = Current;
		if ( manager != null )
			DarkRPNext.Client.ReportPanel.Open( manager, null, manager.SubmitReportForm );
#endif
	}

#if !SERVER
	internal void SubmitReportForm( string target, string reason )
	{
		if ( !ReferenceEquals( Current, this ) ) return;
		if ( DarkRPNext.Client.DrnMenu.FrenchSelected() )
			RequestFrenchReport( target, reason );
		else
			RequestReport( target, reason );
	}
#endif

	[Rpc.Host]
	private void RequestFrenchReport( string target, string reason )
	{
#if SERVER
		SubmitReport( Rpc.Caller, target, reason, french: true );
#endif
	}

#if !SERVER
	private Guid reportDraftRequest;
	private Connection reportDraftOwner;
	internal static event Action<Guid, bool> ReportDraftResult;
#endif

	internal static void SendReportDraft( string target, string reason, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportDraftRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportDraftOwner = local;
		manager.reportDraftRequest = request;
		manager.RequestReportDraft( target, reason, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReportDraft( string target, string reason, bool french, Guid request )
	{
#if SERVER
		SendReportDraft( Rpc.Caller, target, reason, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportDraftResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportDraftRequest || !HasLocalRecipient( recipient )
			|| reportDraftOwner is null || !ReferenceEquals( reportDraftOwner, Connection.Local ) ) return;
		reportDraftOwner = null;
		ReportDraftResult?.Invoke( request, accepted );
#endif
	}

#if !SERVER
	internal static event Action<Guid, bool> ResolutionPreferenceReply;
	internal static event Action<Guid, bool, bool, bool> ResolutionStatusReply;
#endif

	/// <summary>Read availability, enrollment and French delivery for this session without changing alerts.</summary>
	internal static void ReadResolutionStatus( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestResolutionStatus( request );
	}

	[Rpc.Host]
	private void RequestResolutionStatus( Guid request )
	{
#if SERVER
		SendResolutionStatus( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveResolutionStatus( Guid recipient, Guid request, bool allowed, bool enrolled, bool french )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || (!allowed && enrolled) || (!enrolled && french) ) return;
		ResolutionStatusReply?.Invoke( request, allowed, enrolled, french );
#endif
	}

	internal static void ReadResolutionPreference( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestResolutionPreference( request );
	}

	[Rpc.Host]
	private void RequestResolutionPreference( Guid request )
	{
#if SERVER
		SendResolutionPreference( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveResolutionPreference( Guid recipient, Guid request, bool enabled )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		ResolutionPreferenceReply?.Invoke( request, enabled );
#endif
	}

	/// <summary>Check private resolution notices and their delivery language for this session.</summary>
	public static void ReadReportResolutionAlerts( bool french ) => Current?.RequestReportResolutionAlertStatus( french );

	[Rpc.Host]
	private void RequestReportResolutionAlertStatus( bool french )
	{
#if SERVER
		ShowReportResolutionAlerts( Rpc.Caller, french );
#endif
	}

	/// <summary>Choose private resolution notices for your own reports during this admission only.</summary>
	public static void SetReportResolutionAlerts( bool enabled, bool french ) =>
		Current?.RequestReportResolutionAlerts( enabled, french );

	[Rpc.Host]
	private void RequestReportResolutionAlerts( bool enabled, bool french )
	{
#if SERVER
		ChangeReportResolutionAlerts( Rpc.Caller, enabled, french );
#endif
	}

#if !SERVER
	private Guid clarificationDraftRequest;
	private Connection clarificationDraftOwner;
	internal static event Action<Guid, bool> ClarificationDraftResult;
#endif

	internal static void SendClarificationDraft( string id, string text, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.clarificationDraftRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.clarificationDraftOwner = local;
		manager.clarificationDraftRequest = request;
		manager.RequestClarificationDraft( id, text, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestClarificationDraft( string id, string text, bool french, Guid request )
	{
#if SERVER
		SendClarificationDraft( Rpc.Caller, id, text, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveClarificationDraftResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != clarificationDraftRequest || !HasLocalRecipient( recipient )
			|| clarificationDraftOwner is null || !ReferenceEquals( clarificationDraftOwner, Connection.Local ) ) return;
		clarificationDraftOwner = null;
		ClarificationDraftResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Add one private clarification to your open report using its full receipt ID.</summary>
	public static void AddReportClarification( string id, string text, bool french ) =>
		Current?.RequestReportClarification( id, text, french );

	[Rpc.Host]
	private void RequestReportClarification( string id, string text, bool french )
	{
#if SERVER
		SubmitReportClarification( Rpc.Caller, id, text, french );
#endif
	}

	/// <summary>Recover your most recent still-open report receipt without selecting a staff case.</summary>
	public static void ReadLatestOwnReport( bool french ) => Current?.RequestLatestOwnReport( french );

	[Rpc.Host]
	private void RequestLatestOwnReport( bool french )
	{
#if SERVER
		ShowLatestOwnReport( Rpc.Caller, french );
#endif
	}

	/// <summary>List your open reports awaiting clarification, three receipts per page in submission order.</summary>
	public static void ReadPendingReportDetails( int page, bool french ) => Current?.RequestPendingReportDetails( page, french );

	[Rpc.Host]
	private void RequestPendingReportDetails( int page, bool french )
	{
#if SERVER
		ShowPendingReportDetails( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	/// <summary>Request nonce and up to three personal receipts in the order of the selected list.</summary>
	internal static event Action<Guid, string, string, string> OwnReportChoicesReply;
#endif

	internal static void RequestOwnRetainedChoices( int page, bool withdrawn, bool french, Guid request )
	{
		if ( request != Guid.Empty && page is >= 1 and <= 22 )
			Current?.FetchOwnRetainedChoices( page, withdrawn, french, request );
	}

	[Rpc.Host]
	private void FetchOwnRetainedChoices( int page, bool withdrawn, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page is >= 1 and <= 22 )
			ShowOwnRetainedReports( Rpc.Caller, page, french, withdrawn, request );
#endif
	}

	internal static void RequestPendingDetailChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchPendingDetailChoices( page, french, request );
	}

	[Rpc.Host]
	private void FetchPendingDetailChoices( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ShowPendingReportDetails( Rpc.Caller, page, french, request );
#endif
	}

	/// <summary>Return the latest own open receipt in the first slot of OwnReportChoicesReply.</summary>
	internal static void RequestLatestOwnOpenChoice( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchLatestOwnOpenChoice( french, request );
	}

	[Rpc.Host]
	private void FetchLatestOwnOpenChoice( bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowOwnReportReceipts( Rpc.Caller, null, french, request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int> OwnReportCountsReply;
#endif

	/// <summary>Read your open report counts in waiting and claimed order, including live clarification requests in claimed.</summary>
	internal static void ReadOwnReportCounts( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestOwnReportCounts( request );
	}

	[Rpc.Host]
	private void RequestOwnReportCounts( Guid request )
	{
#if SERVER
		SendOwnReportCounts( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnReportCounts( Guid recipient, Guid request, int unclaimed, int claimed )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || unclaimed < 0 || claimed < 0 ) return;
		OwnReportCountsReply?.Invoke( request, unclaimed, claimed );
#endif
	}

	/// <summary>Read your open receipts with or without a live reviewer via OwnReportChoicesReply.</summary>
	internal static void RequestOwnClaimStateChoices( int page, bool claimed, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchOwnClaimStateChoices( page, claimed, french, request );
	}

	[Rpc.Host]
	private void FetchOwnClaimStateChoices( int page, bool claimed, bool french, Guid request )
	{
#if SERVER
		SendOwnClaimStateChoices( Rpc.Caller, page, claimed, french, request );
#endif
	}

	internal static void RequestOwnReportChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchOwnReportChoices( page, french, request );
	}

	[Rpc.Host]
	private void FetchOwnReportChoices( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ShowOwnReportReceipts( Rpc.Caller, page, french, request );
#endif
	}

	internal static void RequestOwnHelpChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchOwnHelpChoices( page, french, request );
	}

	[Rpc.Host]
	private void FetchOwnHelpChoices( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ShowOwnReportReceipts( Rpc.Caller, page, french, request, helpOnly: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnReportChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		OwnReportChoicesReply?.Invoke( request, first, second, third );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, string> OwnTargetSummaryReply;
#endif

	/// <summary>Read your open count and latest receipt for one exact target. A zero count has an empty receipt.</summary>
	internal static void ReadOwnTargetSummary( string account, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestOwnTargetSummary( account, request );
	}

	[Rpc.Host]
	private void RequestOwnTargetSummary( string account, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowMyReportsForPlayer( Rpc.Caller, account, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnTargetSummary( Guid recipient, Guid request, int count, string latest )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count < 0 ) return;
		if ( count == 0 ? latest != "" : !Guid.TryParseExact( latest, "N", out var id )
			|| id == Guid.Empty || latest != id.ToString( "N" ) ) return;
		OwnTargetSummaryReply?.Invoke( request, count, latest );
#endif
	}

	/// <summary>Read your open count and latest receipt for one other account, even when offline.</summary>
	public static void ReadMyReportsForPlayer( string account, bool french ) =>
		Current?.RequestMyReportsForPlayer( account, french );

	[Rpc.Host]
	private void RequestMyReportsForPlayer( string account, bool french )
	{
#if SERVER
		ShowMyReportsForPlayer( Rpc.Caller, account, french );
#endif
	}

#if !SERVER
	/// <summary>Current reporter policy only. Each action still checks the selected case.</summary>
	internal static event Action<Guid, bool, bool, bool, bool, bool> ReporterOptionsReply;
#endif

	internal static void ReadReporterOptions( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestReporterOptions( request );
	}

	[Rpc.Host]
	private void RequestReporterOptions( Guid request )
	{
#if SERVER
		SendReporterOptions( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReporterOptions( Guid recipient, Guid request, bool enabled, bool lookup, bool help, bool clarify, bool withdraw )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient )
			|| ((!enabled || !lookup) && (help || clarify || withdraw)) ) return;
		ReporterOptionsReply?.Invoke( request, enabled, lookup, help, clarify, withdraw );
#endif
	}

#if !SERVER
	/// <summary>Request, submissions enabled, personal slots and visible cooldown (-1 when hidden or disabled).</summary>
	internal static event Action<Guid, bool, int, int> OwnReportRoomReply;
#endif

	internal static void RequestOwnReportRoom( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchOwnReportRoom( french, request );
	}

	[Rpc.Host]
	private void FetchOwnReportRoom( bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowMyReportCapacity( Rpc.Caller, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnReportRoom( Guid recipient, Guid request, bool enabled, int slots, int waitSeconds )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || slots < 0 || waitSeconds < -1
			|| (!enabled && (slots != 0 || waitSeconds != -1)) ) return;
		OwnReportRoomReply?.Invoke( request, enabled, slots, waitSeconds );
#endif
	}

	/// <summary>Read personal open slots and the visible submission cooldown without reserving a place.</summary>
	public static void ReadMyReportCapacity( bool french ) => Current?.RequestMyReportCapacity( french );

	[Rpc.Host]
	private void RequestMyReportCapacity( bool french )
	{
#if SERVER
		ShowMyReportCapacity( Rpc.Caller, french );
#endif
	}

	/// <summary>Privately count your open reports by current review state.</summary>
	public static void ReadMyReportSummary( bool french ) => Current?.RequestMyReportSummary( french );

	[Rpc.Host]
	private void RequestMyReportSummary( bool french )
	{
#if SERVER
		ShowMyReportSummary( Rpc.Caller, french );
#endif
	}

	/// <summary>Recover up to three of your own open report receipts in submission order.</summary>
	public static void ReadOwnOpenReports( int page, bool french ) => Current?.RequestOwnOpenReports( page, french );

	[Rpc.Host]
	private void RequestOwnOpenReports( int page, bool french )
	{
#if SERVER
		ShowOwnOpenReports( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Recover up to three of your retained withdrawal receipts, newest first.</summary>
	public static void ReadMyWithdrawnReports( int page, bool french ) => Current?.RequestMyWithdrawnReports( page, french );

	[Rpc.Host]
	private void RequestMyWithdrawnReports( int page, bool french )
	{
#if SERVER
		ShowOwnWithdrawnReports( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Recover up to three of your retained resolution receipts, newest first.</summary>
	public static void ReadOwnClosedReports( int page, bool french ) => Current?.RequestOwnClosedReports( page, french );

	[Rpc.Host]
	private void RequestOwnClosedReports( int page, bool french )
	{
#if SERVER
		ShowOwnClosedReports( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	private Guid reportHelpRequest;
	private Connection reportHelpOwner;
	internal static event Action<Guid, bool> ReportHelpResult;
#endif

	internal static void SetReportHelpNeeded( string id, bool needed, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportHelpRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportHelpOwner = local;
		manager.reportHelpRequest = request;
		manager.RequestReportHelpChange( id, needed, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReportHelpChange( string id, bool needed, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ChangeReportHelpNeeded( Rpc.Caller, id, needed, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportHelpResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportHelpRequest || !HasLocalRecipient( recipient )
			|| reportHelpOwner is null || !ReferenceEquals( reportHelpOwner, Connection.Local ) ) return;
		reportHelpOwner = null;
		ReportHelpResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Update whether you still need assistance on your own open report. The case remains open.</summary>
	public static void SetReportHelpNeeded( string id, bool needed, bool french ) =>
		Current?.RequestReportHelpNeeded( id, needed, french );

	[Rpc.Host]
	private void RequestReportHelpNeeded( string id, bool needed, bool french )
	{
#if SERVER
		ChangeReportHelpNeeded( Rpc.Caller, id, needed, french );
#endif
	}

#if !SERVER
	private Guid reportWithdrawalRequest;
	private Connection reportWithdrawalOwner;
	internal static event Action<Guid, bool> ReportWithdrawalResult;
#endif

	internal static void WithdrawOwnReport( string id, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportWithdrawalRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportWithdrawalOwner = local;
		manager.reportWithdrawalRequest = request;
		manager.RequestReportWithdrawal( id, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReportWithdrawal( string id, bool french, Guid request )
	{
#if SERVER
		ConfirmPersonalWithdrawal( Rpc.Caller, id, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportWithdrawalResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportWithdrawalRequest || !HasLocalRecipient( recipient )
			|| reportWithdrawalOwner is null || !ReferenceEquals( reportWithdrawalOwner, Connection.Local ) ) return;
		reportWithdrawalOwner = null;
		ReportWithdrawalResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Withdraw your own unclaimed open report using its full receipt ID.</summary>
	public static void WithdrawOwnReport( string id, bool french ) => Current?.RequestOwnReportWithdrawal( id, french );

	[Rpc.Host]
	private void RequestOwnReportWithdrawal( string id, bool french )
	{
#if SERVER
		WithdrawPersonalReport( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string> OwnGuidanceReply;
#endif

	internal static void ReadOwnGuidance( string id, Guid request )
	{
		if ( request != Guid.Empty && id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty )
			Current?.RequestOwnGuidance( id, request );
	}

	[Rpc.Host]
	private void RequestOwnGuidance( string id, Guid request )
	{
#if SERVER
		SendOwnGuidance( Rpc.Caller, id, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnGuidance( Guid recipient, Guid request, string topic )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient )
			|| topic is not ("" or "inventory" or "garage" or "appearance" or "jobs") ) return;
		OwnGuidanceReply?.Invoke( request, topic );
#endif
	}

	/// <summary>Check the current progress of your own report using its full receipt ID.</summary>
	public static void ReadOwnReportProgress( string id, bool french ) => Current?.RequestOwnReportProgress( id, french );

	[Rpc.Host]
	private void RequestOwnReportProgress( string id, bool french )
	{
#if SERVER
		ShowOwnReportProgress( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	private Connection progressReader;
	private Guid progressReadRequest;
	private Guid progressReadReport;
	internal static event Action<Guid, Guid, string, bool> OwnReportProgressReply;

	// One active personal progress selection. Each attempt supersedes the previous one.
	internal static bool ReadOwnReportProgress( string id, bool french, Guid request )
	{
		var manager = Current;
		if ( manager is null || request == Guid.Empty || !Guid.TryParseExact( id, "N", out var report ) ||
			report == Guid.Empty || Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return false;
		manager.progressReader = local;
		manager.progressReadRequest = request;
		manager.progressReadReport = report;
		manager.RequestSelectedReportProgress( report, french, request );
		return true;
	}
#endif

	[Rpc.Host]
	private void RequestSelectedReportProgress( Guid report, bool french, Guid request )
	{
#if SERVER
		if ( report != Guid.Empty && request != Guid.Empty )
			ShowOwnReportProgress( Rpc.Caller, report.ToString( "N" ), french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnReportProgress( Guid recipient, Guid request, Guid reportId, string message, bool canWithdraw )
	{
#if !SERVER
		if ( request == Guid.Empty || request != progressReadRequest || reportId != progressReadReport ||
			!HasLocalRecipient( recipient ) || !ReferenceEquals( progressReader, Connection.Local ) ) return;
		progressReader = null;
		progressReadRequest = progressReadReport = Guid.Empty;
		OwnReportProgressReply?.Invoke( request, reportId, message, canWithdraw );
#endif
	}

	/// <summary>Read retained actions for one exact report ID without selecting or claiming the case.</summary>
	public static void ReadReportTrail( string id, int page, bool french ) => Current?.RequestReportTrail( id, page, french );

	[Rpc.Host]
	private void RequestReportTrail( string id, int page, bool french )
	{
#if SERVER
		ReadReportTrailPage( Rpc.Caller, id, page, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int, int, int> ResolutionCountsReply;
#endif

	internal static void ReadResolutionCounts( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestResolutionCounts( request );
	}

	[Rpc.Host]
	private void RequestResolutionCounts( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowStaffAudit( Rpc.Caller, false, request, outcomesOnly: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveResolutionCounts( Guid recipient, Guid request, int handled, int duplicate, int noAction, int unspecified )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient )
			|| handled < 0 || duplicate < 0 || noAction < 0 || unspecified < 0
			|| (long)handled + duplicate + noAction + unspecified > 64 ) return;
		ResolutionCountsReply?.Invoke( request, handled, duplicate, noAction, unspecified );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int, int, int> StaffAuditCountsReply;
#endif

	internal static void ReadStaffAuditCounts( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestStaffAuditCounts( request );
	}

	[Rpc.Host]
	private void RequestStaffAuditCounts( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowStaffAudit( Rpc.Caller, false, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffAuditCounts( Guid recipient, Guid request, int claims, int releases, int resolutions, int withdrawn )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient )
			|| claims < 0 || releases < 0 || resolutions < 0 || withdrawn < 0
			|| (long)claims + releases + resolutions + withdrawn > 64 ) return;
		StaffAuditCountsReply?.Invoke( request, claims, releases, resolutions, withdrawn );
#endif
	}

	/// <summary>Privately count retained report actions in this scene. No individual cases are selected.</summary>
	public static void ReadStaffAudit( bool french ) => Current?.RequestStaffAudit( french );

	[Rpc.Host]
	private void RequestStaffAudit( bool french )
	{
#if SERVER
		ShowStaffAudit( Rpc.Caller, french );
#endif
	}

	/// <summary>Read four recent staff actions privately, newest first. No report is selected.</summary>
	public static void ReadReportHistory( int page, bool french ) => Current?.RequestReportHistory( page, french );

	[Rpc.Host]
	private void RequestReportHistory( int page, bool french )
	{
#if SERVER
		ReadReportHistoryPage( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string, string> HistoryChoicesReply;
#endif

	internal static void RequestHistoryChoices( int page, string filter, bool french, Guid request )
	{
		if ( request != Guid.Empty && page is >= 1 and <= 16
			&& filter is "all" or "claimed" or "released" or "resolved" or "withdrawn" or "handled" or "duplicate" or "no_action" or "unspecified" )
			Current?.FetchHistoryChoices( page, filter, french, request );
	}

	[Rpc.Host]
	private void FetchHistoryChoices( int page, string filter, bool french, Guid request )
	{
#if SERVER
		SendHistoryChoices( Rpc.Caller, page, filter, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHistoryChoices( Guid recipient, Guid request, string first, string second, string third, string fourth )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		HistoryChoicesReply?.Invoke( request, first, second, third, fourth );
#endif
	}

	/// <summary>Read one kind of retained report action or resolution outcome, newest first.</summary>
	public static void ReadFilteredReportHistory( int page, string filter, bool french ) =>
		Current?.RequestFilteredReportHistory( page, filter, french );

	[Rpc.Host]
	private void RequestFilteredReportHistory( int page, string filter, bool french )
	{
#if SERVER
		ReadFilteredReportHistoryPage( Rpc.Caller, page, filter, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int, int, int> QueueSnapshotReply;
#endif

	internal static void ReadQueueSnapshot( Guid request, bool french )
	{
		if ( request != Guid.Empty ) Current?.RequestQueueSnapshot( request, french );
	}

	[Rpc.Host]
	private void RequestQueueSnapshot( Guid request, bool french )
	{
#if SERVER
		SendQueueSnapshot( Rpc.Caller, request, french );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveQueueSnapshot( Guid recipient, Guid request, int open, int unclaimed, int unclaimedHelp, int oldestSeconds )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient )
			|| unclaimedHelp < 0 || unclaimedHelp > unclaimed || unclaimed > open
			|| oldestSeconds < -1 || (open == 0 && oldestSeconds != -1) ) return;
		QueueSnapshotReply?.Invoke( request, open, unclaimed, unclaimedHelp, oldestSeconds );
#endif
	}

	/// <summary>Request private staff totals without opening or selecting a report.</summary>
	public static void RequestReportSummary( bool french ) => Current?.RequestStaffReportSummary( french );

	[Rpc.Host]
	private void RequestStaffReportSummary( bool french )
	{
#if SERVER
		ReadReportSummary( Rpc.Caller, french );
#endif
	}

	/// <summary>Request one open report in submission order.</summary>
	[ConCmd( "rp_reports", Help = "Read one private staff report by page, starting at 1." )]
	public static void ReadReports( int page = 1 ) => Current?.RequestReportPage( page );

	/// <summary>Read one open report with localized staff labels.</summary>
	public static void ReadReportsLocalized( int page, bool french ) => Current?.RequestReportsLocalized( page, french );

	[Rpc.Host]
	private void RequestReportsLocalized( int page, bool french )
	{
#if SERVER
		ReadReportPage( Rpc.Caller, page, french );
#endif
	}

	/// <summary>List outstanding requests on this session's own claims. Review an exact ID separately.</summary>
	public static void ReadAwaitingClaims( int page, bool french ) => Current?.RequestAwaitingClaims( page, french );

	[Rpc.Host]
	private void RequestAwaitingClaims( int page, bool french )
	{
#if SERVER
		ReadAwaitingClaimsPage( Rpc.Caller, page, french );
#endif
	}

	/// <summary>List replies to this staff session's current requests without selecting a case.</summary>
	public static void ReadAnsweredClaims( int page, bool french ) => Current?.RequestAnsweredClaims( page, french );

	[Rpc.Host]
	private void RequestAnsweredClaims( int page, bool french )
	{
#if SERVER
		ReadAnsweredClaimsPage( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Review one of your current claims still needing help, in submission order.</summary>
	public static void ReadMyHelpClaims( int page, bool french ) => Current?.RequestMyHelpClaims( page, french );

	[Rpc.Host]
	private void RequestMyHelpClaims( int page, bool french )
	{
#if SERVER
		ReadMyHelpClaimsPage( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Read one report claimed by this session with localized staff labels.</summary>
	public static void ReadClaimedLocalized( int page, bool french ) => Current?.RequestClaimedLocalized( page, french );

	[Rpc.Host]
	private void RequestClaimedLocalized( int page, bool french )
	{
#if SERVER
		ReadClaimedReportPage( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Review an exact open report ID with localized staff labels.</summary>
	public static void ReadExactLocalized( string id, bool french ) => Current?.RequestExactLocalized( id, french );

	[Rpc.Host]
	private void RequestExactLocalized( string id, bool french )
	{
#if SERVER
		ReadExactReport( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string> OldestHelpChoiceReply;
#endif

	/// <summary>Read the oldest available help receipt, or an empty string if none is available.</summary>
	internal static void ReadOldestHelpChoice( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestOldestHelpChoice( french, request );
	}

	[Rpc.Host]
	private void RequestOldestHelpChoice( bool french, Guid request )
	{
#if SERVER
		SendOldestHelpChoice( Rpc.Caller, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOldestHelpChoice( Guid recipient, Guid request, string id )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		OldestHelpChoiceReply?.Invoke( request, id );
#endif
	}

	/// <summary>Review the oldest available request for help without taking the case.</summary>
	public static void ReadOldestHelpReport( bool french ) => Current?.RequestOldestHelpReport( french );

	[Rpc.Host]
	private void RequestOldestHelpReport( bool french )
	{
#if SERVER
		ShowOldestHelpReport( Rpc.Caller, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string> HelpQueueChoicesReply;
#endif

	/// <summary>Read three help-needed receipts in submission order, including taken reports.</summary>
	internal static void ReadHelpQueueChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.RequestHelpQueueChoices( page, french, request );
	}

	[Rpc.Host]
	private void RequestHelpQueueChoices( int page, bool french, Guid request )
	{
#if SERVER
		SendHelpQueueChoices( Rpc.Caller, page, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveHelpQueueChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		HelpQueueChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>List open references still needing help, including claimed cases, oldest first.</summary>
	public static void ReadHelpQueue( int page, bool french ) => Current?.RequestHelpQueue( page, french );

	[Rpc.Host]
	private void RequestHelpQueue( int page, bool french )
	{
#if SERVER
		ShowHelpQueue( Rpc.Caller, page, french );
#endif
	}

#if !SERVER
	/// <summary>Your active claim receipts in submission order. Empty strings mark unused slots.</summary>
	internal static event Action<Guid, string, string, string> MyClaimChoicesReply;
#endif

#if !SERVER
	private Guid unacknowledgedRequest;
	private Connection unacknowledgedOwner;
	internal static event Action<Guid, string, string, string> UnacknowledgedClaimsReply;
#endif

	internal static void ReadUnacknowledgedClaims( int page, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.unacknowledgedRequest
			|| page < 1 || page > int.MaxValue / 3 || Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.unacknowledgedOwner = local;
		manager.unacknowledgedRequest = request;
		manager.FetchUnacknowledgedClaims( page, request );
#endif
	}

	[Rpc.Host]
	private void FetchUnacknowledgedClaims( int page, Guid request )
	{
#if SERVER
		SendUnacknowledgedClaims( Rpc.Caller, page, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveUnacknowledgedClaims( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != unacknowledgedRequest || !HasLocalRecipient( recipient )
			|| unacknowledgedOwner is null || !ReferenceEquals( unacknowledgedOwner, Connection.Local ) ) return;
		unacknowledgedOwner = null;
		UnacknowledgedClaimsReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>Read your requested clarifications through MyClaimChoicesReply. False selects awaiting replies.</summary>
	internal static void RequestClaimFollowups( int page, bool answered, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchClaimFollowups( page, answered, french, request );
	}

	[Rpc.Host]
	private void FetchClaimFollowups( int page, bool answered, bool french, Guid request )
	{
#if SERVER
		SendMyClaimChoices( Rpc.Caller, page, false, french, request, answered );
#endif
	}

	/// <summary>Read your timed claims due within 60 seconds through MyClaimChoicesReply, earliest first.</summary>
	internal static void RequestDueClaimChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchDueClaimChoices( page, french, request );
	}

	[Rpc.Host]
	private void FetchDueClaimChoices( int page, bool french, Guid request )
	{
#if SERVER
		SendDueClaimChoices( Rpc.Caller, page, french, request );
#endif
	}

	internal static void RequestMyClaimChoices( int page, bool helpOnly, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchMyClaimChoices( page, helpOnly, french, request );
	}

	[Rpc.Host]
	private void FetchMyClaimChoices( int page, bool helpOnly, bool french, Guid request )
	{
#if SERVER
		SendMyClaimChoices( Rpc.Caller, page, helpOnly, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMyClaimChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		MyClaimChoicesReply?.Invoke( request, first, second, third );
#endif
	}

#if !SERVER
	/// <summary>Private staff receipt choices in submission order. Empty strings mark unused slots.</summary>
	internal static event Action<Guid, string, string, string> UnclaimedChoicesReply;
#endif

	internal static void RequestUnclaimedChoices( int page, bool helpOnly, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchUnclaimedChoices( page, helpOnly, french, request );
	}

	[Rpc.Host]
	private void FetchUnclaimedChoices( int page, bool helpOnly, bool french, Guid request )
	{
#if SERVER
		SendUnclaimedChoices( Rpc.Caller, page, helpOnly, french, request );
#endif
	}

	/// <summary>Read unclaimed reports waiting at least the requested whole minutes via UnclaimedChoicesReply.</summary>
	internal static void RequestWaitingMinutes( int page, bool helpOnly, int minutes, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 && minutes is >= 1 and <= 60 )
			Current?.FetchWaitingMinutes( page, helpOnly, minutes, french, request );
	}

	[Rpc.Host]
	private void FetchWaitingMinutes( int page, bool helpOnly, int minutes, bool french, Guid request )
	{
#if SERVER
		SendUnclaimedChoices( Rpc.Caller, page, helpOnly, french, request, waitingOnly: true, minutes: minutes );
#endif
	}

	internal static void RequestWaitingChoices( int page, bool helpOnly, bool french, Guid request )
	{
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			Current?.FetchWaitingChoices( page, helpOnly, french, request );
	}

	[Rpc.Host]
	private void FetchWaitingChoices( int page, bool helpOnly, bool french, Guid request )
	{
#if SERVER
		SendUnclaimedChoices( Rpc.Caller, page, helpOnly, french, request, waitingOnly: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveUnclaimedChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		UnclaimedChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>List up to three unclaimed references, oldest first. Review and claim by exact ID separately.</summary>
	public static void ReadUnclaimedReports( int page, bool french ) => Current?.RequestUnclaimedReports( page, french );

	[Rpc.Host]
	private void RequestUnclaimedReports( int page, bool french )
	{
#if SERVER
		ShowUnclaimedReports( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Choose the delivery language for active queue and answer alerts only.</summary>
	public static void SetStaffAlertLanguage( bool french ) => Current?.RequestStaffAlertLanguage( french );

	[Rpc.Host]
	private void RequestStaffAlertLanguage( bool french )
	{
#if SERVER
		ChangeStaffAlertLanguage( Rpc.Caller, french );
#endif
	}

#if !SERVER
	/// <summary>Queue and answers use 0 unavailable, 1 off, 2 English, 3 French. Review uses -2 unavailable, -1 paused, 0 accepting or seconds left.</summary>
	internal static event Action<Guid, int, int, int> StaffAlertSnapshotReply;
#endif

	internal static void ReadStaffAlertSnapshot( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestStaffAlertSnapshot( request );
	}

	[Rpc.Host]
	private void RequestStaffAlertSnapshot( Guid request )
	{
#if SERVER
		SendStaffAlertSnapshot( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveStaffAlertSnapshot( Guid recipient, Guid request, int queue, int answers, int reviewSeconds )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || queue is < 0 or > 3
			|| answers is < 0 or > 3 || reviewSeconds < -2 ) return;
		StaffAlertSnapshotReply?.Invoke( request, queue, answers, reviewSeconds );
#endif
	}

	/// <summary>Read this session's staff alert languages and availability for new second reviews.</summary>
	public static void ReadStaffNotificationStatus( bool french ) => Current?.RequestStaffNotificationStatus( french );

	[Rpc.Host]
	private void RequestStaffNotificationStatus( bool french )
	{
#if SERVER
		ShowStaffNotificationStatus( Rpc.Caller, french );
#endif
	}

	/// <summary>Stop staff alerts and pause incoming second-review invitations for this session.</summary>
	public static void PauseStaffNotifications( bool french ) => Current?.RequestPauseStaffNotifications( french );

	[Rpc.Host]
	private void RequestPauseStaffNotifications( bool french )
	{
#if SERVER
		PauseStaffNotifications( Rpc.Caller, french );
#endif
	}

	/// <summary>Stop both staff alert streams for this session. Personal resolution notices are independent.</summary>
	public static void StopStaffAlerts( bool french ) => Current?.RequestStopStaffAlerts( french );

	[Rpc.Host]
	private void RequestStopStaffAlerts( bool french )
	{
#if SERVER
		StopStaffAlerts( Rpc.Caller, french );
#endif
	}

	/// <summary>Check this session's queue hints and delivery language without changing them.</summary>
	public static void ReadStaffQueueAlerts( bool french ) => Current?.RequestStaffQueueAlertStatus( french );

	[Rpc.Host]
	private void RequestStaffQueueAlertStatus( bool french )
	{
#if SERVER
		ShowStaffQueueAlerts( Rpc.Caller, french );
#endif
	}

	/// <summary>Check this session's answer alerts and delivery language without subscribing.</summary>
	public static void ReadClaimAnswerAlerts( bool french ) => Current?.RequestClaimAnswerAlertStatus( french );

	[Rpc.Host]
	private void RequestClaimAnswerAlertStatus( bool french )
	{
#if SERVER
		ShowClaimAnswerAlerts( Rpc.Caller, french );
#endif
	}

	/// <summary>Opt in separately to private hints when your own active claim receives a requested answer.</summary>
	public static void SetClaimAnswerAlerts( bool enabled, bool french ) =>
		Current?.RequestClaimAnswerAlerts( enabled, french );

	[Rpc.Host]
	private void RequestClaimAnswerAlerts( bool enabled, bool french )
	{
#if SERVER
		ChangeClaimAnswerAlerts( Rpc.Caller, enabled, french );
#endif
	}

	/// <summary>Opt in to private unclaimed report hints for this staff admission only.</summary>
	public static void SetStaffQueueAlerts( bool enabled, bool french ) =>
		Current?.RequestStaffQueueAlerts( enabled, french );

	[Rpc.Host]
	private void RequestStaffQueueAlerts( bool enabled, bool french )
	{
#if SERVER
		ChangeStaffQueueAlerts( Rpc.Caller, enabled, french );
#endif
	}

	internal static void RequestNextExpiringClaimChoice( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchNextExpiringClaimChoice( french, request );
	}

	[Rpc.Host]
	private void FetchNextExpiringClaimChoice( bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowNextExpiringClaim( Rpc.Caller, french, request );
#endif
	}

	/// <summary>Review the current staff session's next expiring claim without renewing it.</summary>
	public static void ReadNextExpiringClaim( bool french ) => Current?.RequestNextExpiringClaim( french );

	[Rpc.Host]
	private void RequestNextExpiringClaim( bool french )
	{
#if SERVER
		ShowNextExpiringClaim( Rpc.Caller, french );
#endif
	}

#if !SERVER
	/// <summary>Request and seconds left on your claim. Zero means unavailable and -1 means untimed.</summary>
	internal static event Action<Guid, int> ClaimWindowReply;
#endif

	internal static void ReadClaimWindow( string id, Guid request )
	{
		if ( request != Guid.Empty && id is { Length: 32 } ) Current?.RequestClaimWindow( id, request );
	}

	[Rpc.Host]
	private void RequestClaimWindow( string id, Guid request )
	{
#if SERVER
		SendClaimWindow( Rpc.Caller, id, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveClaimWindow( Guid recipient, Guid request, int seconds )
	{
#if !SERVER
		if ( request == Guid.Empty || seconds < -1 || !HasLocalRecipient( recipient ) ) return;
		ClaimWindowReply?.Invoke( request, seconds );
#endif
	}

#if !SERVER
	/// <summary>Nonce, active count, limit (0 unlimited), new lifetime (0 untimed), soonest expiry (-1 none).</summary>
	internal static event Action<Guid, int, int, int, int> ClaimRoomReply;
#endif

	internal static void RequestClaimRoom( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchClaimRoom( french, request );
	}

	[Rpc.Host]
	private void FetchClaimRoom( bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowMyClaimCapacity( Rpc.Caller, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveClaimRoom( Guid recipient, Guid request, int count, int limit, int lifetime, int soonest )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count < 0 || limit < 0 || lifetime < 0
			|| soonest < -1 || (count == 0 && soonest != -1) ) return;
		ClaimRoomReply?.Invoke( request, count, limit, lifetime, soonest );
#endif
	}

	/// <summary>Read your active claim count, available slots and expiry policy privately.</summary>
	public static void ReadMyClaimCapacity( bool french ) => Current?.RequestMyClaimCapacity( french );

	[Rpc.Host]
	private void RequestMyClaimCapacity( bool french )
	{
#if SERVER
		ShowMyClaimCapacity( Rpc.Caller, french );
#endif
	}

	/// <summary>Use a fresh N-format GUID per deliberate claim. Reuse it only to retry that request.</summary>
	public static void ClaimOldestReport( string nonce, bool french ) =>
		Current?.RequestClaimOldestReport( nonce, french );

	[Rpc.Host]
	private void RequestClaimOldestReport( string nonce, bool french )
	{
#if SERVER
		TakeOldestReport( Rpc.Caller, nonce, french );
#endif
	}

	/// <summary>Claim only a case still requesting help. Retry with the same N-format GUID.</summary>
	public static void ClaimOldestHelpReport( string nonce, bool french ) =>
		Current?.RequestClaimOldestHelpReport( nonce, french );

	[Rpc.Host]
	private void RequestClaimOldestHelpReport( string nonce, bool french )
	{
#if SERVER
		TakeOldestAvailableReport( Rpc.Caller, nonce, french, helpOnly: true );
#endif
	}

	/// <summary>Review the oldest unclaimed report privately without claiming it.</summary>
	public static void ReadOldestOpenReport( bool french ) => Current?.RequestOldestOpenReport( french );

	[Rpc.Host]
	private void RequestOldestOpenReport( bool french )
	{
#if SERVER
		ShowOldestOpenReport( Rpc.Caller, french );
#endif
	}

	/// <summary>Read one report claimed by this staff session in submission order.</summary>
	public static void ReadMyClaimedReport( int page ) => Current?.RequestMyClaimedReport( page );

	[Rpc.Host]
	private void RequestMyClaimedReport( int page )
	{
#if SERVER
		ReadClaimedReportPage( Rpc.Caller, page );
#endif
	}

	/// <summary>Read an open report by its full 32-character ID.</summary>
	[ConCmd( "rp_report_find", Help = "Read one open report by its 32-character ID." )]
	public static void ReadReportById( string id ) => Current?.RequestReportById( id );

	[Rpc.Host]
	private void RequestReportById( string id )
	{
#if SERVER
		ReadExactReport( Rpc.Caller, id );
#endif
	}

#if !SERVER
	private Guid claimGuidanceRequest;
	private Connection claimGuidanceOwner;
	internal static event Action<Guid, string> ClaimGuidanceReply;
#endif

	internal static void ReadClaimGuidance( string id, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.claimGuidanceRequest
			|| id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.claimGuidanceOwner = local;
		manager.claimGuidanceRequest = request;
		manager.RequestClaimGuidance( id, request );
#endif
	}

	[Rpc.Host]
	private void RequestClaimGuidance( string id, Guid request )
	{
#if SERVER
		SendClaimGuidance( Rpc.Caller, id, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveClaimGuidance( Guid recipient, Guid request, string topic )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != claimGuidanceRequest || !HasLocalRecipient( recipient )
			|| claimGuidanceOwner is null || !ReferenceEquals( claimGuidanceOwner, Connection.Local )
			|| topic is not ("" or "inventory" or "garage" or "appearance" or "jobs") ) return;
		claimGuidanceOwner = null;
		ClaimGuidanceReply?.Invoke( request, topic );
#endif
	}

#if !SERVER
	private Guid reportGuidanceRequest;
	private Connection reportGuidanceOwner;
	internal static event Action<Guid, bool> ReportGuidanceResult;
#endif

	internal static void SendReportGuidance( string id, string topic, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportGuidanceRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportGuidanceOwner = local;
		manager.reportGuidanceRequest = request;
		manager.RequestReviewedReportGuidance( id, topic, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedReportGuidance( string id, string topic, bool french, Guid request )
	{
#if SERVER
		ConfirmReportGuidance( Rpc.Caller, id, topic, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportGuidanceResult( Guid recipient, Guid request, bool recorded )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportGuidanceRequest || !HasLocalRecipient( recipient )
			|| reportGuidanceOwner is null || !ReferenceEquals( reportGuidanceOwner, Connection.Local ) ) return;
		reportGuidanceOwner = null;
		ReportGuidanceResult?.Invoke( request, recorded );
#endif
	}

	/// <summary>Send one fixed guide direction to the author of an open report you currently claim.</summary>
	public static void SendReportGuidance( string id, string topic, bool french ) =>
		Current?.RequestReportGuidance( id, topic, french );

	[Rpc.Host]
	private void RequestReportGuidance( string id, string topic, bool french )
	{
#if SERVER
		GiveReportGuidance( Rpc.Caller, id, topic, french );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportGuidance( Guid recipient, string direction )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, direction, false );
#endif
	}

#if !SERVER
	private Guid reportDetailsRequest;
	private Connection reportDetailsOwner;
	private bool reportDetailsFeedbackShown;
	internal static event Action<Guid, bool> ReportDetailsResult;

	internal void RetireReportDetails( Guid request, Connection owner )
	{
		if ( request == Guid.Empty || request != reportDetailsRequest || owner is null
			|| !ReferenceEquals( owner, reportDetailsOwner ) ) return;
		reportDetailsRequest = Guid.Empty;
		reportDetailsOwner = null;
		reportDetailsFeedbackShown = false;
	}
#endif

	internal static void RequestReportDetails( string id, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportDetailsRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportDetailsOwner = local;
		manager.reportDetailsRequest = request;
		manager.reportDetailsFeedbackShown = false;
		manager.RequestReviewedReportDetails( id, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedReportDetails( string id, bool french, Guid request )
	{
#if SERVER
		ConfirmReportDetails( Rpc.Caller, id, french, request,
			( recipient, text ) => ReceiveReportDetailsFeedback( recipient, request, text ) );
#endif
	}

#if !SERVER
	private bool CurrentDetailsRequest( Guid recipient, Guid request ) =>
		Current == this && request != Guid.Empty && request == reportDetailsRequest && HasLocalRecipient( recipient )
		&& reportDetailsOwner is not null && ReferenceEquals( reportDetailsOwner, Connection.Local );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportDetailsFeedback( Guid recipient, Guid request, string text )
	{
#if !SERVER
		if ( reportDetailsFeedbackShown || !CurrentDetailsRequest( recipient, request ) ) return;
		reportDetailsFeedbackShown = true;
		DarkRPNext.Client.ReportPanel.Open( this, text, null, Guid.Empty );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportDetailsResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( !CurrentDetailsRequest( recipient, request ) ) return;
		reportDetailsOwner = null;
		ReportDetailsResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Ask the author of your claimed case for one clarification. The prompt is fixed by the host.</summary>
	public static void RequestReportDetails( string id, bool french ) => Current?.RequestClaimedReportDetails( id, french );

	[Rpc.Host]
	private void RequestClaimedReportDetails( string id, bool french )
	{
#if SERVER
		AskForReportDetails( Rpc.Caller, id, french );
#endif
	}

	/// <summary>Renew this staff session's current timed claim once from the current host time.</summary>
	public static void RenewReportClaim( string id, bool french ) => Current?.RequestClaimRenewal( id, french );

	[Rpc.Host]
	private void RequestClaimRenewal( string id, bool french )
	{
#if SERVER
		RenewClaimedReport( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	private Guid reportAcknowledgmentRequest;
	private Connection reportAcknowledgmentOwner;
	internal static event Action<Guid, bool> ReportAcknowledgmentResult;
#endif

	internal static void AcknowledgeReport( string id, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportAcknowledgmentRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportAcknowledgmentOwner = local;
		manager.reportAcknowledgmentRequest = request;
		manager.RequestReviewedReportAcknowledgment( id, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedReportAcknowledgment( string id, bool french, Guid request )
	{
#if SERVER
		ConfirmReportAcknowledgment( Rpc.Caller, id, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportAcknowledgmentResult( Guid recipient, Guid request, bool recorded )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportAcknowledgmentRequest || !HasLocalRecipient( recipient )
			|| reportAcknowledgmentOwner is null || !ReferenceEquals( reportAcknowledgmentOwner, Connection.Local ) ) return;
		reportAcknowledgmentOwner = null;
		ReportAcknowledgmentResult?.Invoke( request, recorded );
#endif
	}

	/// <summary>Acknowledge a report claimed by this staff session. The author can check its status privately.</summary>
	public static void AcknowledgeReport( string id, bool french ) => Current?.RequestReportAcknowledgment( id, french );

	[Rpc.Host]
	private void RequestReportAcknowledgment( string id, bool french )
	{
#if SERVER
		AcknowledgeClaimedReport( Rpc.Caller, id, french );
#endif
	}

#if !SERVER
	private Guid reportClaimRequest;
	private Connection reportClaimOwner;
	internal static event Action<Guid, bool> ReportClaimResult;
#endif

#if !SERVER
	private static GameManager BeginReportClaimAction( Guid request )
	{
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportClaimRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return null;
		manager.reportClaimOwner = local;
		manager.reportClaimRequest = request;
		return manager;
	}
#endif

	internal static void ChangeReportClaimLocalized( string id, bool release, bool french, Guid request )
	{
#if !SERVER
		BeginReportClaimAction( request )?.RequestReportClaimChange( id, release, french, request );
#endif
	}

	internal static void RenewReportClaim( string id, bool french, Guid request )
	{
#if !SERVER
		BeginReportClaimAction( request )?.RequestReviewedClaimRenewal( id, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedClaimRenewal( string id, bool french, Guid request )
	{
#if SERVER
		ConfirmReportClaimAction( Rpc.Caller, id, french, request, release: false, renew: true );
#endif
	}

	[Rpc.Host]
	private void RequestReportClaimChange( string id, bool release, bool french, Guid request )
	{
#if SERVER
		ConfirmReportClaimChange( Rpc.Caller, id, release, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportClaimResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportClaimRequest || !HasLocalRecipient( recipient )
			|| reportClaimOwner is null || !ReferenceEquals( reportClaimOwner, Connection.Local ) ) return;
		reportClaimOwner = null;
		ReportClaimResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Claim or release one exact report with a private localized outcome.</summary>
	public static void ChangeReportClaimLocalized( string id, bool release, bool french ) =>
		Current?.RequestLocalizedReportClaim( id, release, french );

	[Rpc.Host]
	private void RequestLocalizedReportClaim( string id, bool release, bool french )
	{
#if SERVER
		ChangeReportClaim( Rpc.Caller, id, release, french );
#endif
	}

#if !SERVER
	private Guid reportResolutionRequest;
	private Connection reportResolutionOwner;
	internal static event Action<Guid, bool> ReportResolutionResult;
#endif

	internal static void ResolveReportWithOutcome( string id, string outcome, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || request == Guid.Empty || request == manager.reportResolutionRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.reportResolutionOwner = local;
		manager.reportResolutionRequest = request;
		manager.RequestReviewedResolution( id, outcome, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestReviewedResolution( string id, string outcome, bool french, Guid request )
	{
#if SERVER
		ConfirmReportResolution( Rpc.Caller, id, outcome, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportResolutionResult( Guid recipient, Guid request, bool accepted )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != reportResolutionRequest || !HasLocalRecipient( recipient )
			|| reportResolutionOwner is null || !ReferenceEquals( reportResolutionOwner, Connection.Local ) ) return;
		reportResolutionOwner = null;
		ReportResolutionResult?.Invoke( request, accepted );
#endif
	}

	/// <summary>Resolve your claimed case as handled, duplicate or no_action.</summary>
	public static void ResolveReportWithOutcome( string id, string outcome, bool french ) =>
		Current?.RequestReportOutcome( id, outcome, french );

	[Rpc.Host]
	private void RequestReportOutcome( string id, string outcome, bool french )
	{
#if SERVER
		CloseReportWithOutcome( Rpc.Caller, id, outcome, french );
#endif
	}

	/// <summary>Resolve one exact report with a private localized outcome.</summary>
	public static void ResolveReportLocalized( string id, bool french ) =>
		Current?.RequestLocalizedReportResolution( id, french );

	[Rpc.Host]
	private void RequestLocalizedReportResolution( string id, bool french )
	{
#if SERVER
		CloseReport( Rpc.Caller, id, french );
#endif
	}

	/// <summary>Mark one exact open report as being handled by this staff session.</summary>
	[ConCmd( "rp_report_claim", Help = "Claim one open report by its 32-character ID." )]
	public static void ClaimReport( string id ) => Current?.RequestReportClaim( id, false );

#if !SERVER
	internal static event Action<Guid, Guid, int> ClaimReleaseReply;
#endif

	internal static void ReadClaimRelease( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestClaimReleasePreview( request );
	}

	[Rpc.Host]
	private void RequestClaimReleasePreview( Guid request )
	{
#if SERVER
		SendClaimRelease( Rpc.Caller, request );
#endif
	}

	internal static void ReadHelpClaimRelease( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestHelpClaimReleasePreview( request );
	}

	[Rpc.Host]
	private void RequestHelpClaimReleasePreview( Guid request )
	{
#if SERVER
		SendClaimRelease( Rpc.Caller, request, helpOnly: true );
#endif
	}

	internal static void ReadAnsweredClaimRelease( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestAnsweredClaimReleasePreview( request );
	}

	[Rpc.Host]
	private void RequestAnsweredClaimReleasePreview( Guid request )
	{
#if SERVER
		SendClaimRelease( Rpc.Caller, request, answeredOnly: true );
#endif
	}

	internal static void ReadAwaitingClaimRelease( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestAwaitingClaimReleasePreview( request );
	}

	[Rpc.Host]
	private void RequestAwaitingClaimReleasePreview( Guid request )
	{
#if SERVER
		SendClaimRelease( Rpc.Caller, request, awaitingOnly: true );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveClaimRelease( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || count < 0
			|| (token == Guid.Empty) != (count == 0) ) return;
		ClaimReleaseReply?.Invoke( request, token, count );
#endif
	}

#if !SERVER
	private Connection claimReleaseOwner;
	private Guid claimReleaseRequest;
	internal static event Action<Guid, int> ClaimReleaseResult;
#endif

	internal static void ConfirmClaimRelease( Guid token, bool french, Guid request )
	{
#if !SERVER
		var manager = Current;
		if ( manager is null || token == Guid.Empty || request == Guid.Empty || request == manager.claimReleaseRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.claimReleaseOwner = local;
		manager.claimReleaseRequest = request;
		manager.RequestClaimReleaseResult( token, french, request );
#endif
	}

	[Rpc.Host]
	private void RequestClaimReleaseResult( Guid token, bool french, Guid request )
	{
#if SERVER
		ConfirmClaimRelease( Rpc.Caller, token, french, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveClaimReleaseResult( Guid recipient, Guid request, int released )
	{
#if !SERVER
		if ( Current != this || request == Guid.Empty || request != claimReleaseRequest || released < -1
			|| !HasLocalRecipient( recipient ) || claimReleaseOwner is null || !ReferenceEquals( claimReleaseOwner, Connection.Local ) ) return;
		claimReleaseOwner = null;
		ClaimReleaseResult?.Invoke( request, released );
#endif
	}

	internal static void ConfirmClaimRelease( Guid token, bool french )
	{
		if ( token != Guid.Empty ) Current?.RequestClaimReleaseConfirmation( token, french );
	}

	[Rpc.Host]
	private void RequestClaimReleaseConfirmation( Guid token, bool french )
	{
#if SERVER
		ConfirmClaimRelease( Rpc.Caller, token, french );
#endif
	}

	internal static void AbandonClaimRelease( Guid token )
	{
		if ( token != Guid.Empty ) Current?.RequestClaimReleaseAbandon( token );
	}

	[Rpc.Host]
	private void RequestClaimReleaseAbandon( Guid token )
	{
#if SERVER
		AbandonClaimRelease( Rpc.Caller, token );
#endif
	}

	/// <summary>Release this staff session's claims without resolving any reports.</summary>
	public static void ReleaseMyReportClaims( bool french ) => Current?.RequestReleaseMyReportClaims( french );

	[Rpc.Host]
	private void RequestReleaseMyReportClaims( bool french )
	{
#if SERVER
		ReleaseOwnReportClaims( Rpc.Caller, french );
#endif
	}

	/// <summary>Release this session's claim without closing the report.</summary>
	[ConCmd( "rp_report_release", Help = "Release your claim on one open report by its 32-character ID." )]
	public static void ReleaseReportClaim( string id ) => Current?.RequestReportClaim( id, true );

	[Rpc.Host]
	private void RequestReportClaim( string id, bool release )
	{
#if SERVER
		ChangeReportClaim( Rpc.Caller, id, release );
#endif
	}

	/// <summary>Close exactly one report by its opaque identifier.</summary>
	[ConCmd( "rp_resolve", Help = "Close a report by its 32-character ID." )]
	public static void ResolveReport( string id = "" ) => Current?.RequestReportResolution( id );

	[Rpc.Host]
	private void RequestReport( string target, string reason )
	{
#if SERVER
		SubmitReport( Rpc.Caller, target, reason );
#endif
	}

	[Rpc.Host]
	private void RequestReportPage( int page )
	{
#if SERVER
		ReadReportPage( Rpc.Caller, page );
#endif
	}

	[Rpc.Host]
	private void RequestReportResolution( string id )
	{
#if SERVER
		CloseReport( Rpc.Caller, id );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReportReply( Guid recipient, string message, Guid reportId = default, Guid ownId = default,
		bool canWithdraw = false, bool ownProgress = false )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		if ( ownProgress )
		{
			DarkRPNext.Client.ReportPanel.OpenOwnProgress( this, message );
			return;
		}
		if ( ownId != Guid.Empty ) DarkRPNext.Client.DrnReportsPage.ObserveOwn( ownId, canWithdraw );
		DarkRPNext.Client.ReportPanel.Open( this, message, null, reportId );
#endif
	}
}
