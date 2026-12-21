#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Api;

/// <summary>Personal report requests and local staff tools. The host checks staff access.</summary>
public static partial class ReportActions
{
	/// <summary>Ask privately which staff actions the host currently allows for the caller.
	/// The reply grants no permissions. Each subsequent request is checked independently.</summary>
	public static void RequestMyStaffAccess( bool french ) => GameManager.ReadMyStaffAccess( french );

	/// <summary>Ask the host about your staff access. True means local dispatch only.</summary>
	public static bool TryRequestMyStaffAccess( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestMyStaffAccess( french );
		return true;
	}

	/// <summary>Request a private workload and claim limit summary without taking or renewing a case.</summary>
	public static void RequestMyClaimCapacity( bool french ) => GameManager.ReadMyClaimCapacity( french );

	/// <summary>Check your claim workload and limit. True means local dispatch only.</summary>
	public static bool TryRequestMyClaimCapacity( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestMyClaimCapacity( french );
		return true;
	}

	/// <summary>Request private review of this session's next expiring timed claim.
	/// The host decides access. This read does not renew or resolve the claim.</summary>
	public static void RequestNextExpiringClaim( bool french ) => GameManager.ReadNextExpiringClaim( french );

	/// <summary>Check your next expiring claim without renewing it. True means local dispatch only.</summary>
	public static bool TryRequestNextExpiringClaim( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestNextExpiringClaim( french );
		return true;
	}

	/// <summary>Check second-review availability privately without notifying other staff.
	/// True means local dispatch only. The host rechecks every subsequent request.</summary>
	public static bool TryRequestReportAssistanceStatus( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.ReadReportAssistanceStatus( id, french );
		return true;
	}

	/// <summary>Check another reviewer's availability and the wait in milliseconds for this exact claim.
	/// False with -1 means the check is unavailable. False with a nonnegative wait means no reviewer
	/// is available. This sends no invitations. Dispose on case change or desk close.</summary>
	public static bool TryRequestReviewReadiness( string id, bool french, Action<bool, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new ReviewReadinessRequest( id, french, row => receive( row.Available, row.Wait ) ).TrySend( out request );
	}

	private sealed class ReviewReadinessRequest( string id, bool french, Action<(bool Available, int Wait)> receive )
		: DeskReviewRequest<(bool, int)>( receive )
	{
		protected override void SendReview( Guid nonce )
		{
			GameManager.ReviewReadinessReply += Reply;
			GameManager.ReadReviewReadiness( id, french, nonce );
		}

		protected override void DetachReview() => GameManager.ReviewReadinessReply -= Reply;

		private void Reply( Guid nonce, bool available, int waitMs ) =>
			Finish( nonce, waitMs is >= -1 and <= 60_000
				&& (waitMs >= 0 || !available), (available, waitMs) );
	}

	/// <summary>Ask other eligible staff for a second review of the caller's active claim.
	/// True validates the exact ID only. The host supplies the message and checks delivery.</summary>
	public static bool RequestReportAssistance( string id, bool french )
	{
		if ( !ValidReportId( id ) ) return false;
		GameManager.RequestReportAssistance( id, french );
		return true;
	}

	/// <summary>After explicit confirmation, request a second review once for this exact claim.
	/// The host returns invitations recorded, zero for no recipients, or -1 for refusal.
	/// Dispose on case change or desk close. A missing reply is inconclusive. Never retry automatically.</summary>
	public static bool TryRequestReportAssistance( string id, bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new ReviewDispatchRequest( id, french, receive ).TrySend( out request );
	}

	private sealed class ReviewDispatchRequest( string id, bool french, Action<int> receive )
		: DeskReviewRequest<int>( receive )
	{
		private static ReviewDispatchRequest pending;

		protected override void SendReview( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ReviewDispatchReply += Reply;
			GameManager.RequestReportAssistance( id, french, nonce );
		}

		protected override void DetachReview()
		{
			GameManager.ReviewDispatchReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, int invitations ) => Finish( nonce, invitations >= -1, invitations );
	}

	/// <summary>Request a claim on one exact open report. True means local dispatch only.</summary>
	public static bool TryClaimReport( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.ChangeReportClaimLocalized( id, release: false, french: french );
		return true;
	}

	/// <summary>Request release of the caller's claim without resolving the report.
	/// True means local dispatch only. The host checks the current claim.</summary>
	public static bool TryReleaseReportClaim( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.ChangeReportClaimLocalized( id, release: true, french: french );
		return true;
	}

	/// <summary>Request the exact claim once. Only a matching host reply confirms acceptance.
	/// Dispose on case, language or visit change. A newer claim, renewal or release supersedes this observer.</summary>
	public static bool TryClaimReport( string id, bool french, Action<bool> receive, out IDisposable request ) =>
		TryChangeClaim( id, nonce => GameManager.ChangeReportClaimLocalized( id, false, french, nonce ), receive, out request );

	/// <summary>Release your claim without resolving the report. The host can refuse a changed
	/// claim. Dispose on case, language or visit change. Never retry automatically.</summary>
	public static bool TryReleaseReportClaim( string id, bool french, Action<bool> receive, out IDisposable request ) =>
		TryChangeClaim( id, nonce => GameManager.ChangeReportClaimLocalized( id, true, french, nonce ), receive, out request );

	private static bool TryChangeClaim( string id, Action<Guid> send, Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new StaffChangeRequest( send, receive, resolution: false ).TrySend( out request );
	}

	private sealed class StaffChangeRequest( Action<Guid> send, Action<bool> receive, bool resolution )
		: InventoryActions.InventoryLookup<bool>( receive )
	{
		private static StaffChangeRequest pendingClaim;
		private static StaffChangeRequest pendingResolution;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			if ( resolution )
			{
				pendingResolution?.Dispose();
				pendingResolution = this;
				GameManager.ReportResolutionResult += Reply;
			}
			else
			{
				pendingClaim?.Dispose();
				pendingClaim = this;
				GameManager.ReportClaimResult += Reply;
			}
			GameManager.StaffChoicesInvalidated += Dispose;
			send( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			if ( resolution ) GameManager.ReportResolutionResult -= Reply;
			else GameManager.ReportClaimResult -= Reply;
			if ( ReferenceEquals( pendingResolution, this ) ) pendingResolution = null;
			if ( ReferenceEquals( pendingClaim, this ) ) pendingClaim = null;
		}

		private void Reply( Guid token, bool accepted )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( accepted );
		}
	}

	/// <summary>Request acknowledgment of one report claimed by this session.
	/// True means local dispatch only. The host checks permissions and claim ownership.</summary>
	public static bool TryAcknowledgeReport( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		AcknowledgmentRequest.RetirePending();
		GameManager.AcknowledgeReport( id, french );
		return true;
	}

	/// <summary>Explicitly acknowledge one claimed report. Only a true callback confirms a new
	/// acknowledgment. Either overload supersedes a prior listener. Dispose on case change or
	/// desk close. A missing reply is inconclusive and must not trigger an automatic resend.</summary>
	public static bool TryAcknowledgeReport( string id, bool french, Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new AcknowledgmentRequest( id, french, receive ).TrySend( out request );
	}

	private sealed class AcknowledgmentRequest( string id, bool french, Action<bool> receive )
		: DeskReviewRequest<bool>( receive )
	{
		private static AcknowledgmentRequest pending;

		internal static void RetirePending() => pending?.Dispose();

		protected override void SendReview( Guid nonce )
		{
			RetirePending();
			pending = this;
			GameManager.ReportAcknowledgmentResult += Reply;
			GameManager.AcknowledgeReport( id, french, nonce );
		}

		protected override void DetachReview()
		{
			GameManager.ReportAcknowledgmentResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, bool recorded ) => Finish( nonce, true, recorded );
	}

	/// <summary>Request one renewal of the caller's active timed claim. True means local dispatch only.</summary>
	public static bool TryRenewReportClaim( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.RenewReportClaim( id, french );
		return true;
	}

	/// <summary>Confirm renewal of the reviewed timed claim once. Only the matching host reply
	/// confirms renewal. Dispose on case, language or visit change. Review again on expiry.</summary>
	public static bool TryRenewReportClaim( string id, bool french, Action<bool> receive, out IDisposable request ) =>
		TryChangeClaim( id, nonce => GameManager.RenewReportClaim( id, french, nonce ), receive, out request );

	/// <summary>Open the local staff composer from idle. True means a new form opened.
	/// No message is sent and the host still decides whether the caller can post.</summary>
	public static bool TryOpenStaffComposer()
	{
		var scene = Game.ActiveScene;
		if ( Connection.Local is not { } local || !Networking.IsActive || Game.IsOnMenu ) return false;
		var audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
		if ( !audience.IsCurrent || Input.EscapePressed || InputFocus.Current is TextEntry
			|| InputFocus.Next is TextEntry || CityOverlay.ReportOpen( scene )
			|| scene.GetAllComponents<CityOverlay>().Any()
			|| scene.GetAllComponents<StaffInbox>().Any( inbox => inbox.Composer.IsValid() )
			|| scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor ) )
			return false;

		GameManager.ComposeStaffMessage();

		return scene == Game.ActiveScene && Networking.IsActive && !Game.IsOnMenu
			&& audience.IsCurrent && !CityOverlay.ReportOpen( scene )
			&& CityOverlay.ActiveOverlay( scene ) is StaffComposer composer && composer.IsValid()
			&& !composer.GameObject.IsDestroyed && scene.GetAllComponents<StaffInbox>().Any( inbox =>
				ReferenceEquals( inbox.Composer, composer ) && inbox.Recipient?.IsCurrent == true
				&& ReferenceEquals( inbox.Recipient.Local, local ) );
	}

	/// <summary>Ask for a private status update without submitting a report or opening staff review.</summary>
	public static void RequestOwnStatus( bool french = false ) => TryRequestOwnStatus( french );

	/// <summary>Request private report status. True means local dispatch only.</summary>
	public static bool TryRequestOwnStatus( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.RoleplayCommand( french ? "myreports fr" : "myreports" );
		return true;
	}

	private static bool CanReadOwnReports() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local && local.Id != Guid.Empty
		&& CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	/// <summary>Read private totals for the caller's own open reports, grouped by waiting,
	/// claimed and awaiting clarification. This does not select a receipt or staff case.</summary>
	public static void RequestOwnSummary( bool french = false ) => TryRequestOwnSummary( french );

	/// <summary>Request private open report totals. True means local dispatch only.</summary>
	public static bool TryRequestOwnSummary( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.ReadMyReportSummary( french );
		return true;
	}

	/// <summary>Ask privately about remaining personal slots and any submission cooldown.
	/// This read never reserves a slot or submits a report.</summary>
	public static void RequestOwnCapacity( bool french = false ) => TryRequestOwnCapacity( french );

	/// <summary>Request personal report slots and cooldown. True means local dispatch only.</summary>
	public static bool TryRequestOwnCapacity( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.ReadMyReportCapacity( french );
		return true;
	}

	/// <summary>Ask for your open report count and latest open receipt concerning another
	/// exact account. The subject need not be online. True indicates local dispatch only.</summary>
	public static bool TryRequestOwnReportsForPlayer( string account, bool french )
	{
		if ( !CanReadOwnTarget( account ) ) return false;

		GameManager.ReadMyReportsForPlayer( account, french );
		return true;
	}

	private static bool CanReadOwnTarget( string account ) =>
		account is { Length: > 0 and <= 19 } && account[0] != '0'
		&& account.All( c => c is >= '0' and <= '9' ) && long.TryParse( account, out var target )
		&& Connection.Local is { } local && local.SteamId.Value > 0 && local.SteamId.Value != target
		&& CanReadOwnReports();

	/// <summary>Request or stop private closure notices for the caller's reports this session.
	/// Alerts start off. Check the host's private reply for the result of each request.</summary>
	public static void SetReportResolutionAlerts( bool enabled, bool french ) =>
		TrySetReportResolutionAlerts( enabled, french );

	/// <summary>Request personal report resolution alerts. Pass false to opt out. True means local dispatch only.</summary>
	public static bool TrySetReportResolutionAlerts( bool enabled, bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.SetReportResolutionAlerts( enabled, french );
		return true;
	}

	/// <summary>Check your personal resolution alert status privately. The language applies
	/// only to this reply. This read does not subscribe you or change staff preferences.</summary>
	public static void RequestReportResolutionAlerts( bool french ) =>
		GameManager.ReadReportResolutionAlerts( french );

	/// <summary>Check your personal resolution alert setting. True means local dispatch only.</summary>
	public static bool TryRequestReportResolutionAlerts( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestReportResolutionAlerts( french );
		return true;
	}

	/// <summary>Explicitly request or stop private staff queue hints for this session.
	/// The host checks access. This request neither reviews nor claims a report.</summary>
	public static void SetStaffQueueAlerts( bool enabled, bool french ) =>
		TrySetStaffQueueAlerts( enabled, french );

	/// <summary>Request staff queue alerts. Pass false to opt out. True means local dispatch only.</summary>
	public static bool TrySetStaffQueueAlerts( bool enabled, bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.SetStaffQueueAlerts( enabled, french );
		return true;
	}

	/// <summary>Ask privately about current staff queue alerts. The language applies to
	/// the reply only. The host can retire stale enrollment but never subscribes on read.</summary>
	public static void RequestStaffQueueAlerts( bool french ) =>
		GameManager.ReadStaffQueueAlerts( french );

	/// <summary>Check your staff queue alert setting. True means local dispatch only.</summary>
	public static bool TryRequestStaffQueueAlerts( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestStaffQueueAlerts( french );
		return true;
	}

	/// <summary>Request or stop private alerts for answers to your claimed reports this session.
	/// The host checks eligibility separately from queue and personal closure alerts.</summary>
	public static void SetClaimAnswerAlerts( bool enabled, bool french ) =>
		TrySetClaimAnswerAlerts( enabled, french );

	/// <summary>Request claim answer alerts. Pass false to opt out. True means local dispatch only.</summary>
	public static bool TrySetClaimAnswerAlerts( bool enabled, bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.SetClaimAnswerAlerts( enabled, french );
		return true;
	}

	/// <summary>Check the alert language or off status for answers to your claimed reports.
	/// The language applies only to this reply. This read never enables alerts.</summary>
	public static void RequestClaimAnswerAlerts( bool french ) =>
		GameManager.ReadClaimAnswerAlerts( french );

	/// <summary>Check your alert setting for answers to claimed reports. True means local dispatch only.</summary>
	public static bool TryRequestClaimAnswerAlerts( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestClaimAnswerAlerts( french );
		return true;
	}

	/// <summary>Request one stop for staff queue and answer alerts together.
	/// Personal resolution alerts stay unchanged.</summary>
	public static void StopStaffAlerts( bool french ) => TryStopStaffAlerts( french );

	/// <summary>Opt out of queue and answer alerts together. True means local dispatch only.</summary>
	public static bool TryStopStaffAlerts( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.StopStaffAlerts( french );
		return true;
	}

	/// <summary>Stop queue and answer alerts and pause new second-review invitations.
	/// Existing cases, inbox entries and personal alerts stay unchanged.</summary>
	public static void PauseStaffNotifications( bool french ) => TryPauseStaffNotifications( french );

	/// <summary>Stop staff alerts and pause new review invitations. True means local dispatch only.</summary>
	public static bool TryPauseStaffNotifications( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.PauseStaffNotifications( french );
		return true;
	}

	/// <summary>Read your staff alert and review invitation settings privately.</summary>
	public static void RequestStaffNotificationStatus( bool french ) => GameManager.ReadStaffNotificationStatus( french );

	/// <summary>Check staff notification settings privately. True means local dispatch only.</summary>
	public static bool TryRequestStaffNotificationStatus( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestStaffNotificationStatus( french );
		return true;
	}

	/// <summary>Change delivery language for existing queue and answer alerts without subscribing.</summary>
	public static void SetStaffAlertLanguage( bool french ) => TrySetStaffAlertLanguage( french );

	/// <summary>Change the language of existing staff alerts without opting in. True means local dispatch only.</summary>
	public static bool TrySetStaffAlertLanguage( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.SetStaffAlertLanguage( french );
		return true;
	}

	/// <summary>Request the caller's latest still-open receipt privately, subject to host policy.</summary>
	public static void RequestLatestOwnReport( bool french = false ) => TryRequestLatestOwnReport( french );

	/// <summary>Request the latest open personal receipt. True means local dispatch only.</summary>
	public static bool TryRequestLatestOwnReport( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.ReadLatestOwnReport( french );
		return true;
	}

	/// <summary>Request up to three of the caller's open report receipts privately.
	/// True means local dispatch only. The host checks availability and ownership.</summary>
	public static bool TryRequestOwnOpenReports( int page, bool french )
	{
		if ( page is < 1 or > int.MaxValue / 3 || !CanReadOwnReports() ) return false;

		GameManager.ReadOwnOpenReports( page, french );
		return true;
	}

	/// <summary>Ask privately for the caller's unanswered clarification requests.
	/// True means local dispatch only. The host checks personal access and current claims.</summary>
	public static bool TryRequestPendingReportDetails( int page, bool french )
	{
		if ( page is < 1 or > int.MaxValue / 3 || !CanReadOwnReports() ) return false;

		GameManager.ReadPendingReportDetails( page, french );
		return true;
	}

	/// <summary>Request up to three of the caller's retained resolution receipts, newest first.
	/// True means local dispatch only. The host checks access and results.</summary>
	public static bool TryRequestOwnClosedReports( int page, bool french )
	{
		if ( page is < 1 or > 22 || !CanReadOwnReports() ) return false;

		GameManager.ReadOwnClosedReports( page, french );
		return true;
	}

	/// <summary>Request up to three of the caller's retained withdrawal receipts, newest first.
	/// True means local dispatch only. The host checks availability.</summary>
	public static bool TryRequestOwnWithdrawnReports( int page, bool french )
	{
		if ( page is < 1 or > 22 || !CanReadOwnReports() ) return false;

		GameManager.ReadMyWithdrawnReports( page, french );
		return true;
	}

	/// <summary>Request private progress on the caller's report without opening staff review.
	/// True means local dispatch only. The host checks ownership and availability.</summary>
	public static bool TryRequestOwnProgress( string id, bool french = false )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;

		GameManager.ReadOwnReportProgress( id, french );
		return true;
	}

	/// <summary>Correlate one Reports page read, including a paced retry, without opening a receipt.</summary>
	internal static bool TryRequestOwnProgress( string id, bool french, Guid request ) =>
		request != Guid.Empty && ValidReportId( id ) && CanReadOwnReports() &&
		GameManager.ReadOwnReportProgress( id, french, request );

	/// <summary>Request withdrawal of the caller's open, unclaimed report after confirmation.
	/// True means local dispatch only. The host checks authorship and current status.</summary>
	public static bool TryWithdrawOwnReport( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.WithdrawOwnReport( id, french );
		return true;
	}

	/// <summary>Submit one reviewed withdrawal and observe its private acceptance. A refusal
	/// leaves the receipt usable for progress checks. Dispose on receipt change, timeout or
	/// teardown. A newer withdrawal replaces the observer. Never retry automatically.</summary>
	public static bool TryWithdrawOwnReport( string id, bool french, Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new WithdrawalRequest( id, french, receive ).TrySend( out request );
	}

	private sealed class WithdrawalRequest( string id, bool french, Action<bool> receive )
		: InventoryActions.InventoryLookup<bool>( receive )
	{
		private static WithdrawalRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ReportWithdrawalResult += Reply;
			GameManager.WithdrawOwnReport( id, french, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.ReportWithdrawalResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, bool accepted )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( accepted );
		}
	}

	/// <summary>Request a change to the caller's need for help. Only the host confirms the result.</summary>
	public static bool TrySetReportHelpNeeded( string id, bool needed, bool french )
	{
		if ( !ValidReportId( id ) ) return false;
		GameManager.SetReportHelpNeeded( id, needed, french );
		return true;
	}

	/// <summary>Change the help flag for one reviewed receipt. Only the matching host result
	/// confirms a change. Dispose on receipt or visit change. Never retry automatically.</summary>
	public static bool TrySetReportHelpNeeded( string id, bool needed, bool french, Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new HelpChangeRequest( id, needed, french, receive ).TrySend( out request );
	}

	private sealed class HelpChangeRequest( string id, bool needed, bool french, Action<bool> receive )
		: InventoryActions.InventoryLookup<bool>( receive )
	{
		private static HelpChangeRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ReportHelpResult += Reply;
			GameManager.SetReportHelpNeeded( id, needed, french, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.ReportHelpResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, bool accepted )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language ) Dispose();
			else Complete( accepted );
		}
	}

	/// <summary>Request private staff messaging limits and remaining cooldown without posting.
	/// The host checks access. A status reply grants no permission to send.</summary>
	public static void RequestStaffMessageStatus( bool french = false ) =>
		TryRequestStaffMessageStatus( french );

	/// <summary>Check staff messaging limits without posting. True means local dispatch only.</summary>
	public static bool TryRequestStaffMessageStatus( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.ReadStaffMessageStatus( french );
		return true;
	}

	/// <summary>Request staff totals without selecting a report.</summary>
	public static void RequestStaffSummary( bool french = false ) => TryRequestStaffSummary( french );

	/// <summary>Request staff totals privately. True means local dispatch only. The host checks access.</summary>
	public static bool TryRequestStaffSummary( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.RequestReportSummary( french );
		return true;
	}

	/// <summary>Ask privately for claim, release and resolution counts in this scene's
	/// retained history. The host checks audit access separately from case review.</summary>
	public static void RequestStaffAudit( bool french = false ) =>
		TryRequestStaffAudit( french );

	/// <summary>Request private staff audit totals. True means local dispatch only.</summary>
	public static bool TryRequestStaffAudit( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.ReadStaffAudit( french );
		return true;
	}

	/// <summary>Request the oldest unclaimed report for staff review in the selected language.
	/// Reading it leaves the claim unchanged.</summary>
	public static void RequestOldestUnclaimed( bool french = false ) =>
		GameManager.ReadOldestOpenReport( french );

	/// <summary>Read the oldest unclaimed report without claiming it. True means local dispatch only.</summary>
	public static bool TryRequestOldestUnclaimed( bool french = false )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestOldestUnclaimed( french );
		return true;
	}

	/// <summary>Request private staff review of the oldest unclaimed report still needing help.
	/// The host checks access and selects the report. This request never claims it.</summary>
	public static void RequestOldestHelpReport( bool french ) =>
		GameManager.ReadOldestHelpReport( french );

	/// <summary>Read the oldest unclaimed report needing help. True means local dispatch only.</summary>
	public static bool TryRequestOldestHelpReport( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		RequestOldestHelpReport( french );
		return true;
	}

	/// <summary>Use a fresh nonce for each confirmed oldest claim and reuse it only for
	/// an explicit retry in the same session. True means the nonce passed local validation.</summary>
	public static bool TryClaimOldestReport( Guid nonce, bool french )
	{
		if ( nonce == Guid.Empty ) return false;
		GameManager.ClaimOldestReport( nonce.ToString( "N" ), french );
		return true;
	}

	/// <summary>Ask to claim only the oldest unclaimed report still needing help.
	/// Reuse the nonce only to retry this same request. True validates the nonce locally.</summary>
	public static bool TryClaimOldestHelpReport( Guid nonce, bool french )
	{
		if ( nonce == Guid.Empty ) return false;
		GameManager.ClaimOldestHelpReport( nonce.ToString( "N" ), french );
		return true;
	}

	/// <summary>Request up to three open references still needing help, including claimed reports.
	/// True means local dispatch only. The host checks access and availability.</summary>
	public static bool TryRequestHelpQueue( int page, bool french )
	{
		if ( page is < 1 or > 342 || !CanReadOwnReports() ) return false;

		GameManager.ReadHelpQueue( page, french );
		return true;
	}

	/// <summary>Request up to three unclaimed references, oldest first, without selecting a case.
	/// True means local dispatch only. The host checks access and availability.</summary>
	public static bool TryRequestUnclaimedPage( int page, bool french )
	{
		if ( page is < 1 or > 342 || !CanReadOwnReports() ) return false;

		GameManager.ReadUnclaimedReports( page, french );
		return true;
	}

	/// <summary>Request a private page of recent staff actions without selecting a report.
	/// True means local dispatch only. The host checks access.</summary>
	public static bool TryRequestHistoryPage( int page, bool french )
	{
		if ( page is < 1 or > 16 || !CanReadOwnReports() ) return false;

		GameManager.ReadReportHistory( page, french );
		return true;
	}

	private static readonly IReadOnlyList<string> HistoryFilters =
		Array.AsReadOnly( new[] { "claimed", "released", "resolved", "withdrawn", "handled", "duplicate", "no_action", "unspecified" } );

	/// <summary>Exact staff history keys in menu order. Resolved includes uncategorized
	/// entries. The history-only key "unspecified" selects these separately from "no_action".</summary>
	public static IReadOnlyList<string> GetHistoryFilters() => HistoryFilters;

	/// <summary>Request one private staff history page using an exact key from GetHistoryFilters.
	/// True means local dispatch only. The host checks access.</summary>
	public static bool TryRequestFilteredHistoryPage( int page, string filter, bool french )
	{
		if ( page is < 1 or > 16 || !HistoryFilters.Contains( filter, StringComparer.Ordinal )
			|| !CanReadOwnReports() ) return false;

		GameManager.ReadFilteredReportHistory( page, filter, french );
		return true;
	}

	/// <summary>Request up to four retained staff actions for one exact report ID.
	/// True means local dispatch only. The host checks history access.</summary>
	public static bool TryRequestReportTrail( string id, int page, bool french )
	{
		if ( !ValidReportId( id ) || page is < 1 or > 16 || !CanReadOwnReports() ) return false;

		GameManager.ReadReportTrail( id, page, french );
		return true;
	}

	/// <summary>Request one open report in submission order. True means local dispatch only.</summary>
	public static bool TryRequestOpenPage( int page, bool french )
	{
		if ( !ValidDeskPage( page ) || !CanReadOwnReports() ) return false;

		GameManager.ReadReportsLocalized( page, french );
		return true;
	}

	/// <summary>Ask to accept or pause new second-review requests for this staff session.
	/// Existing inbox entries stay available. The preference resets on rejoin.</summary>
	public static void SetReviewAvailability( bool available, bool french ) =>
		TrySetReviewAvailability( available, french );

	/// <summary>Request a change to second-review availability. True means local dispatch only.</summary>
	public static bool TrySetReviewAvailability( bool available, bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.SetReviewAvailability( available, french );
		return true;
	}

	/// <summary>Ask for a five-minute break from new second-review invitations only.
	/// Existing requests and claims stay in place. An indefinite pause remains in effect.</summary>
	public static void PauseReviewRequestsForFiveMinutes( bool french ) =>
		TryPauseReviewRequestsForFiveMinutes( french );

	/// <summary>Request a five-minute pause for new review invitations. True means local dispatch only.</summary>
	public static bool TryPauseReviewRequestsForFiveMinutes( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.PauseReviewRequestsForFiveMinutes( french );
		return true;
	}

	/// <summary>Request a fifteen-minute pause for new review invitations.
	/// True means local dispatch only. The host decides whether to start the pause.</summary>
	public static bool TryPauseReviewRequestsForFifteenMinutes( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.PauseReviewRequestsForFifteenMinutes( french );
		return true;
	}

	/// <summary>Check your availability for new second reviews without changing it.</summary>
	public static void RequestReviewAvailability( bool french ) =>
		TryRequestReviewAvailability( french );

	/// <summary>Check your availability for second reviews. True means local dispatch only.</summary>
	public static bool TryRequestReviewAvailability( bool french )
	{
		if ( !CanReadOwnReports() ) return false;
		GameManager.ReadReviewAvailability( french );
		return true;
	}

	/// <summary>Ask privately for outstanding second reviews delivered to this session.
	/// True means local dispatch only. Reading the inbox never takes a claim.</summary>
	public static bool TryRequestMyReviewRequests( int page, bool french )
	{
		if ( page is < 1 or > 342 || !CanReadOwnReports() ) return false;

		GameManager.ReadMyReviewRequests( page, french );
		return true;
	}

	/// <summary>Result of stopping second-review requests on one exact claimed report.</summary>
	public enum ReviewCancellationOutcome { Refused, NoRequests, Stopped }

	/// <summary>Classify a single-report result. A positive count includes removed receipts
	/// and any interrupted dispatch, so it is not a count of reviewers. Invalid values return null.</summary>
	public static ReviewCancellationOutcome? ClassifyReviewCancellation( int stopped ) => stopped switch
	{
		-1 => ReviewCancellationOutcome.Refused,
		0 => ReviewCancellationOutcome.NoRequests,
		> 0 => ReviewCancellationOutcome.Stopped,
		_ => null
	};

	/// <summary>Ask to cancel outstanding second review requests for one report you still claim.
	/// True only validates the ID. The host checks the claim and replies privately.</summary>
	public static bool TryCancelReviewRequests( string id, bool french )
	{
		if ( !ValidReportId( id ) ) return false;
		GameManager.CancelReviewRequests( id, french );
		return true;
	}

	/// <summary>After explicit confirmation, stop second-review requests for one exact report.
	/// The matching reply is -1 for refusal, zero for no requests, or the positive operation count.
	/// Dispose on case change or desk close. A new single cancellation replaces the prior observer.
	/// A missing reply gives no outcome. Never retry automatically.</summary>
	public static bool TryCancelReviewRequests( string id, bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new ReviewCancellationRequest( id, french, receive ).TrySend( out request );
	}

	private abstract class DeskReviewRequest<T>( Action<T> receive ) : InventoryActions.InventoryLookup<T>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;
		private CityOverlay desk;

		protected sealed override void Send( Guid nonce )
		{
			desk = CityOverlay.ActiveOverlay( Game.ActiveScene );
			GameManager.StaffChoicesInvalidated += Dispose;
			SendReview( nonce );
		}

		protected abstract void SendReview( Guid nonce );
		protected abstract void DetachReview();

		protected sealed override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			DetachReview();
			desk = null;
		}

		protected void Finish( Guid nonce, bool valid, T result )
		{
			if ( !Matches( nonce ) ) return;
			if ( !valid || !ReferenceEquals( desk, CityOverlay.ActiveOverlay( Game.ActiveScene ) )
				|| !DrnFocus.Has || (desk is not null && (!desk.IsValid() || !desk.Active))
				|| Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( result );
		}
	}

	private sealed class ReviewCancellationRequest( string id, bool french, Action<int> receive )
		: DeskReviewRequest<int>( receive )
	{
		private static ReviewCancellationRequest pending;

		protected override void SendReview( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ReviewCancellationResult += Reply;
			GameManager.CancelReviewRequests( id, french, nonce );
		}

		protected override void DetachReview()
		{
			GameManager.ReviewCancellationResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, int stopped ) =>
			Finish( nonce, ReferenceEquals( pending, this ) && ClassifyReviewCancellation( stopped ).HasValue, stopped );
	}

	/// <summary>Tell the claimant you saw this exact second-review invitation in your inbox.
	/// True only validates the ID. The host checks the receipt and keeps the claim and invitation intact.</summary>
	public static bool TryAcknowledgeReviewRequest( string id, bool french )
	{
		if ( !ValidReportId( id ) ) return false;
		GameManager.AcknowledgeReviewRequest( id, french );
		return true;
	}

	/// <summary>Ask to notify the claimant privately that you cannot help and dismiss only your
	/// matching invitation. True means local dispatch only. The host checks the receipt and keeps the assignment.</summary>
	public static bool TryDeclineReviewRequest( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.DeclineReviewRequest( id, french );
		return true;
	}

	/// <summary>Ask to dismiss one exact second review request from the caller's inbox only.
	/// True means local dispatch only. The host checks that the request is still current.</summary>
	public static bool TryDismissReviewRequest( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.DismissReviewRequest( id, french );
		return true;
	}

	/// <summary>List up to three current claims awaiting a requested clarification in report order.
	/// True means local dispatch only. This read sends no reminder.</summary>
	public static bool TryRequestAwaitingClaims( int page, bool french )
	{
		if ( page is < 1 or > 342 || !CanReadOwnReports() ) return false;

		GameManager.ReadAwaitingClaims( page, french );
		return true;
	}

	/// <summary>List up to three of this staff session's claimed reports with answers.
	/// True means local dispatch only. The host checks current claims and staff access.</summary>
	public static bool TryRequestAnsweredClaims( int page, bool french )
	{
		if ( page is < 1 or > 342 || !CanReadOwnReports() ) return false;

		GameManager.ReadAnsweredClaims( page, french );
		return true;
	}

	/// <summary>Read one live claim of this staff session whose author still needs help.
	/// True means local dispatch only. This request does not change claim ownership.</summary>
	public static bool TryRequestMyHelpClaims( int page, bool french )
	{
		if ( !ValidDeskPage( page ) || !CanReadOwnReports() ) return false;
		GameManager.ReadMyHelpClaims( page, french );
		return true;
	}

	/// <summary>Read one report claimed by this session. True means local dispatch only.</summary>
	public static bool TryRequestClaimedPage( int page )
	{
		if ( !ValidDeskPage( page ) || !CanReadOwnReports() ) return false;

		GameManager.ReadMyClaimedReport( page );
		return true;
	}

	/// <summary>Read one claim in the selected language. True means local dispatch only.</summary>
	public static bool TryRequestClaimedPage( int page, bool french )
	{
		if ( !ValidDeskPage( page ) || !CanReadOwnReports() ) return false;

		GameManager.ReadClaimedLocalized( page, french );
		return true;
	}

	/// <summary>Ask the host to prompt the author of the caller's claimed case for clarification.
	/// True means local dispatch only. The host checks the claim and controls the fixed prompt.</summary>
	public static bool TryRequestReportDetails( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;
		GameManager.RequestReportDetails( id, french );
		return true;
	}

	/// <summary>Request a fixed private guide hint for the author of a claimed report.
	/// True means local dispatch only. The host decides whether to deliver it.</summary>
	public static bool TrySendGuidance( string id, string topic, bool french )
	{
		if ( !ValidGuidance( id, topic ) || !CanReadOwnReports() ) return false;
		GameManager.SendReportGuidance( id, topic, french );
		return true;
	}

	private static bool ValidGuidance( string id, string topic ) =>
		ValidReportId( id ) && ValidGuidanceTopic( topic );

	private static bool ValidGuidanceTopic( string topic ) =>
		topic is "inventory" or "garage" or "appearance" or "jobs";

	/// <summary>Read the guidance recorded on one current claim. An empty string means no prior tip.
	/// Invalid or missing replies produce no callback. A new lookup replaces the previous one.
	/// Dispose on case change or desk close. This does not send guidance or establish permission.</summary>
	public static bool TryRequestClaimGuidance( string id, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new ClaimGuidanceRequest( id, receive ).TrySend( out request );
	}

	private sealed class ClaimGuidanceRequest( string id, Action<string> receive )
		: DeskReviewRequest<string>( receive )
	{
		private static ClaimGuidanceRequest pending;

		protected override void SendReview( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ClaimGuidanceReply += Reply;
			GameManager.ReadClaimGuidance( id, nonce );
		}

		protected override void DetachReview()
		{
			GameManager.ClaimGuidanceReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, string topic ) =>
			Finish( nonce, topic == "" || ValidGuidanceTopic( topic ), topic );
	}

	/// <summary>Submit one explicitly reviewed tip. The result indicates recording only.
	/// Dispose on case or topic change. A missing reply is inconclusive. Never resend automatically.</summary>
	public static bool TrySendGuidance( string id, string topic, bool french, Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidGuidance( id, topic ) ) return false;
		return new GuidanceRequest( id, topic, french, receive ).TrySend( out request );
	}

	private sealed class GuidanceRequest( string id, string topic, bool french, Action<bool> receive )
		: DeskReviewRequest<bool>( receive )
	{
		private static GuidanceRequest pending;

		protected override void SendReview( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ReportGuidanceResult += Reply;
			GameManager.SendReportGuidance( id, topic, french, nonce );
		}

		protected override void DetachReview()
		{
			GameManager.ReportGuidanceResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, bool recorded ) => Finish( nonce, true, recorded );
	}

	/// <summary>Explicitly request closure without a category for one reviewed ID.
	/// True means local dispatch only. The host checks resolution permission and case availability.</summary>
	public static bool TryResolveGeneric( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;

		GameManager.ResolveReportLocalized( id, french );
		return true;
	}

	/// <summary>Request closure of an exact claimed report after reviewing the outcome.
	/// True means local dispatch only. The host checks the current claim and permissions.</summary>
	public static bool TryResolveWithOutcome( string id, string outcome, bool french )
	{
		if ( !ValidReportId( id ) || outcome is not ("handled" or "duplicate" or "no_action")
			|| !CanReadOwnReports() ) return false;

		GameManager.ResolveReportWithOutcome( id, outcome, french );
		return true;
	}

	/// <summary>Request uncategorized closure only. Dispose when leaving the reviewed case.
	/// Only a matching host reply confirms closure. A newer resolution replaces this observer.</summary>
	public static bool TryResolveGeneric( string id, bool french, Action<bool> receive, out IDisposable request ) =>
		TryResolveReviewed( id, "generic", french, receive, out request );

	/// <summary>Request the reviewed category only. A contested claim never falls back to
	/// generic closure. Dispose on changing case or view. Do not retry automatically.</summary>
	public static bool TryResolveWithOutcome( string id, string outcome, bool french, Action<bool> receive, out IDisposable request )
	{
		request = null;
		return outcome is "handled" or "duplicate" or "no_action"
			&& TryResolveReviewed( id, outcome, french, receive, out request );
	}

	private static bool TryResolveReviewed( string id, string outcome, bool french, Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new StaffChangeRequest( nonce => GameManager.ResolveReportWithOutcome( id, outcome, french, nonce ),
			receive, resolution: true ).TrySend( out request );
	}

	/// <summary>Submit a reviewed private clarification for the caller's own open receipt.
	/// True means local dispatch only. Only the host can accept the clarification.</summary>
	public static bool TryAddClarification( string receipt, string text, bool french )
	{
		if ( !ValidReportId( receipt ) || !ReportPanel.ValidReportText( text )
			|| !CanReadOwnReports() ) return false;
		GameManager.AddReportClarification( receipt, text, french );
		return true;
	}

	/// <summary>Send once and receive the host's acceptance for this submission. Dispose on
	/// receipt or language change, timeout or teardown. Disposal cannot retract a sent note.
	/// A missing result is not a refusal. Never resend automatically.</summary>
	public static bool TryAddClarification( string receipt, string text, bool french,
		Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( receipt ) || !ReportPanel.ValidReportText( text ) ) return false;
		return new ClarificationRequest( receipt, text, french, receive ).TrySend( out request );
	}

	private sealed class ClarificationRequest( string receipt, string text, bool french, Action<bool> receive )
		: InventoryActions.InventoryLookup<bool>( receive )
	{
		private static ClarificationRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ClarificationDraftResult += Reply;
			try { GameManager.SendClarificationDraft( receipt, text, french, token ); }
			finally { text = null; }
		}

		protected override void Unsubscribe()
		{
			GameManager.ClarificationDraftResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, bool accepted )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( accepted );
		}
	}

	/// <summary>Request review by full report ID. True only indicates a valid ID format.</summary>
	public static bool TryRequestReview( string id )
	{
		if ( !ValidReportId( id ) ) return false;

		GameManager.ReadReportById( id );
		return true;
	}

	/// <summary>Request localized review by full report ID without claiming it. True means local dispatch only.</summary>
	public static bool TryRequestReview( string id, bool french )
	{
		if ( !ValidReportId( id ) || !CanReadOwnReports() ) return false;

		GameManager.ReadExactLocalized( id, french );
		return true;
	}

	private static bool ValidDeskPage( int page ) => page is >= 1 and <= 1024;

	private static bool ValidReportId( string id ) =>
		id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty;
}
#endif
