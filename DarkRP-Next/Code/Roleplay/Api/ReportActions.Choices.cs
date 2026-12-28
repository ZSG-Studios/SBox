#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class ReportActions
{
	// The report pages (DrnReportsPage, Staff/DrnStaffQueuePage) show up to 1,024 reports in three-row choice pages.
	private const int LastStaffChoicePage = 342;

	/// <summary>Read the saved guidance topic for your own open receipt. Empty means unavailable.
	/// Dispose on receipt, language or visit change. Keep a PendingDetailGuard while showing advice.</summary>
	public static bool TryRequestOwnGuidance( string id, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidReportId( id ) ) return false;
		return new OwnGuidanceRequest( id, receive ).TrySend( out request );
	}

	private sealed class OwnGuidanceRequest( string id, Action<string> receive ) : InventoryActions.InventoryLookup<string>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.PendingDetailsInvalidated += Dispose;
			GameManager.OwnGuidanceReply += Reply;
			GameManager.ReadOwnGuidance( id, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.PendingDetailsInvalidated -= Dispose;
			GameManager.OwnGuidanceReply -= Reply;
		}

		private void Reply( Guid token, string topic )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| topic is not ("" or "inventory" or "garage" or "appearance" or "jobs") )
			{
				Dispose();
				return;
			}
			Complete( topic );
		}
	}

	/// <summary>Read your current session's resolution alert preference. This does not
	/// establish eligibility or guarantee delivery. Dispose on edits, language change or exit.</summary>
	public static bool TryRequestResolutionPreference( Action<bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ResolutionPreferenceRequest( receive ).TrySend( out request );
	}

	private sealed class ResolutionPreferenceRequest( Action<bool> receive ) : InventoryActions.InventoryLookup<bool>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.ResolutionPreferenceReply += Reply;
			GameManager.ReadResolutionPreference( token );
		}

		protected override void Unsubscribe() => GameManager.ResolutionPreferenceReply -= Reply;

		private void Reply( Guid token, bool enabled )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( enabled );
		}
	}

	/// <summary>Read server availability and your session's resolution alert enrollment.
	/// French identifies the alert language only when enrolled. Dispose on preference edits,
	/// language change or exit. This read never changes enrollment.</summary>
	public static bool TryRequestResolutionStatus( Action<(bool Allowed, bool Enrolled, bool French)> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ResolutionStatusRequest( receive ).TrySend( out request );
	}

	private sealed class ResolutionStatusRequest( Action<(bool Allowed, bool Enrolled, bool French)> receive )
		: InventoryActions.InventoryLookup<(bool, bool, bool)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.ResolutionStatusReply += Reply;
			GameManager.ReadResolutionStatus( token );
		}

		protected override void Unsubscribe() => GameManager.ResolutionStatusReply -= Reply;

		private void Reply( Guid token, bool allowed, bool enrolled, bool french )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| (enrolled && !allowed) || (french && !enrolled) )
			{
				Dispose();
				return;
			}
			Complete( (allowed, enrolled, french) );
		}
	}

	/// <summary>Privately read new submissions, personal lookup, help updates, clarification and withdrawal policy.
	/// These flags do not establish eligibility for a specific report. Dispose on view or language change.</summary>
	public static bool TryRequestReporterOptions( Action<bool, bool, bool, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ReporterOptionsRequest( row => receive( row.Enabled, row.Lookup, row.Help, row.Clarify, row.Withdraw ) )
			.TrySend( out request );
	}

	private sealed class ReporterOptionsRequest( Action<(bool Enabled, bool Lookup, bool Help, bool Clarify, bool Withdraw)> receive )
		: InventoryActions.InventoryLookup<(bool, bool, bool, bool, bool)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.ReporterOptionsReply += Reply;
			GameManager.ReadReporterOptions( token );
		}

		protected override void Unsubscribe() => GameManager.ReporterOptionsReply -= Reply;

		private void Reply( Guid token, bool enabled, bool lookup, bool help, bool clarify, bool withdraw )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| ((!enabled || !lookup) && (help || clarify || withdraw)) )
			{
				Dispose();
				return;
			}
			Complete( (enabled, lookup, help, clarify, withdraw) );
		}
	}

	/// <summary>Read your open report counts, unclaimed first and claimed second.
	/// Claimed includes active claims awaiting your clarification. Zero counts are valid.
	/// Dispose on language or view change even if the host never replies.</summary>
	public static bool TryRequestOwnReportCounts( Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadOwnReports() ) return false;
		return new OwnReportCountsRequest( row => receive( row.Unclaimed, row.Claimed ) ).TrySend( out request );
	}

	private sealed class OwnReportCountsRequest( Action<(int Unclaimed, int Claimed)> receive )
		: InventoryActions.InventoryLookup<(int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.OwnReportCountsReply += Reply;
			GameManager.ReadOwnReportCounts( token );
		}

		protected override void Unsubscribe() => GameManager.OwnReportCountsReply -= Reply;

		private void Reply( Guid token, int unclaimed, int claimed )
		{
			if ( !Matches( token ) ) return;
			if ( unclaimed < 0 || claimed < 0 || !CanReadOwnReports()
				|| Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (unclaimed, claimed) );
		}
	}

	/// <summary>Read your open report count for another exact SteamID64 and the latest open
	/// receipt, empty for zero reports. Dispose on target, language or visit change.</summary>
	public static bool TryRequestOwnTargetSummary( string account, Action<int, string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadOwnTarget( account ) ) return false;
		return new OwnTargetSummaryRequest( account, row => receive( row.Count, row.Latest ) ).TrySend( out request );
	}

	private sealed class OwnTargetSummaryRequest( string target, Action<(int Count, string Latest)> receive )
		: InventoryActions.InventoryLookup<(int, string)>( receive )
	{
		private readonly long reporter = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.OwnTargetSummaryReply += Reply;
			GameManager.ReadOwnTargetSummary( target, token );
		}

		protected override void Unsubscribe() => GameManager.OwnTargetSummaryReply -= Reply;

		private void Reply( Guid token, int count, string latest )
		{
			if ( !Matches( token ) ) return;
			if ( !CanReadOwnReports() || Connection.Local?.SteamId.Value != reporter
				|| Game.Language?.SelectedCode != language || count < 0
				|| (count == 0 ? latest != "" : !ValidReportId( latest ) || latest.Any( char.IsUpper )) )
			{
				Dispose();
				return;
			}
			Complete( (count, latest) );
		}
	}

	/// <summary>Read whether reporting is enabled, your remaining slots and the disclosed wait
	/// in seconds (-1 when undisclosed). Disabled reports return false, 0, -1. True indicates
	/// local dispatch only. Dispose when leaving the view or changing language, even without a reply.</summary>
	public static bool TryRequestOwnReportRoom( bool french, Action<bool, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new OwnReportRoomRequest( french, row => receive( row.Enabled, row.Slots, row.WaitSeconds ) )
			.TrySend( out request );
	}

	private sealed class OwnReportRoomRequest( bool french, Action<(bool Enabled, int Slots, int WaitSeconds)> receive )
		: InventoryActions.InventoryLookup<(bool, int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.OwnReportRoomReply += Reply;
			GameManager.RequestOwnReportRoom( french, token );
		}

		protected override void Unsubscribe() => GameManager.OwnReportRoomReply -= Reply;

		private void Reply( Guid token, bool enabled, int slots, int waitSeconds )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| !ValidOwnReportRoom( enabled, slots, waitSeconds ) )
			{
				Dispose();
				return;
			}
			Complete( (enabled, slots, waitSeconds) );
		}
	}

	// A hidden wait (-1) differs from a visible cooldown that has elapsed (0).
	private static bool ValidOwnReportRoom( bool enabled, int slots, int waitSeconds ) =>
		enabled ? slots is >= 0 and <= 128 && waitSeconds is >= -1 and <= 3600
			: slots == 0 && waitSeconds == -1;

	/// <summary>Read your claim count, limit (zero for unlimited), configured lifetime in seconds
	/// (zero for no expiry) and seconds to the earliest expiry (-1 for none). True means local
	/// dispatch only. Dispose on view or language change. The snapshot reserves no capacity.</summary>
	public static bool TryRequestClaimRoom( bool french, Action<int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		return new ClaimRoomRequest( french, row => receive( row.Count, row.Limit, row.Lifetime, row.Soonest ) )
			.TrySend( out request );
	}

	private sealed class ClaimRoomRequest( bool french, Action<(int Count, int Limit, int Lifetime, int Soonest)> receive )
		: InventoryActions.InventoryLookup<(int, int, int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.ClaimRoomReply += Reply;
			GameManager.RequestClaimRoom( french, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.ClaimRoomReply -= Reply;
		}

		private void Reply( Guid token, int count, int limit, int lifetime, int soonest )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| !ValidClaimRoom( count, limit, lifetime, soonest ) )
			{
				Dispose();
				return;
			}
			Complete( (count, limit, lifetime, soonest) );
		}
	}

	/// <summary>Read the staff message limit in UTF-16 units and wait in milliseconds
	/// (-1 when unavailable). No draft is sent. Dispose on language or visit change.
	/// Use StaffChoiceGuard while displaying the result. The host checks each send.</summary>
	public static bool TryRequestStaffSendLimits( bool french, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new StaffSendLimitsRequest( french, row => receive( row.Maximum, row.Wait ) ).TrySend( out request );
	}

	private sealed class StaffSendLimitsRequest( bool french, Action<(int Maximum, int Wait)> receive )
		: InventoryActions.InventoryLookup<(int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.StaffSendLimitsReply += Reply;
			GameManager.ReadStaffSendLimits( token, french );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.StaffSendLimitsReply -= Reply;
		}

		private void Reply( Guid token, int maximum, int wait )
		{
			if ( !Matches( token ) ) return;
			if ( maximum is < 1 or > 512 || wait is < -1 or > 60_000
				|| Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (maximum, wait) );
		}
	}

	/// <summary>Read queue and answer alerts independently (0 unavailable, 1 off, 2 English,
	/// 3 French). ReviewSeconds is -2 unavailable, -1 paused indefinitely, 0 accepting or
	/// the remaining timed pause in seconds. Dispose on edits, language change or exit.
	/// Use StaffChoiceGuard to retire displayed values on staff reload.</summary>
	public static bool TryRequestStaffAlertSnapshot( Action<(int Queue, int Answers, int ReviewSeconds)> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		return new StaffAlertSnapshotRequest( receive ).TrySend( out request );
	}

	private sealed class StaffAlertSnapshotRequest( Action<(int Queue, int Answers, int ReviewSeconds)> receive )
		: InventoryActions.InventoryLookup<(int, int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.StaffAlertSnapshotReply += Reply;
			GameManager.ReadStaffAlertSnapshot( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.StaffAlertSnapshotReply -= Reply;
		}

		private void Reply( Guid token, int queue, int answers, int reviewSeconds )
		{
			if ( !Matches( token ) ) return;
			if ( queue is < 0 or > 3 || answers is < 0 or > 3 || reviewSeconds < -2
				|| !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (queue, answers, reviewSeconds) );
		}
	}

	/// <summary>Read availability for new second reviews. Zero means available, 1–900 is the
	/// remaining pause in seconds, -1 is indefinite and -2 unavailable. Dispose on preference,
	/// language or visit change. Use StaffChoiceGuard while displaying the snapshot.</summary>
	public static bool TryRequestReviewPause( bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ReviewPauseRequest( french, receive ).TrySend( out request );
	}

	private sealed class ReviewPauseRequest( bool french, Action<int> receive ) : InventoryActions.InventoryLookup<int>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.ReviewPauseReply += Reply;
			GameManager.ReadReviewPause( token, french );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.ReviewPauseReply -= Reply;
		}

		private void Reply( Guid token, int seconds )
		{
			if ( !Matches( token ) ) return;
			if ( seconds is < -2 or > 900 || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( seconds );
		}
	}

	/// <summary>Read open, unclaimed and unclaimed needing help counts, then the oldest
	/// open age in seconds (-1 if unavailable). Dispose on exit or language change.
	/// Use StaffChoiceGuard to retire displayed values on staff reload. No case is claimed.</summary>
	public static bool TryRequestQueueSnapshot( bool french, Action<int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new QueueSnapshotRequest( french, row => receive( row.Open, row.Unclaimed, row.UnclaimedHelp, row.OldestSeconds ) )
			.TrySend( out request );
	}

	private sealed class QueueSnapshotRequest( bool french,
		Action<(int Open, int Unclaimed, int UnclaimedHelp, int OldestSeconds)> receive )
		: InventoryActions.InventoryLookup<(int, int, int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.QueueSnapshotReply += Reply;
			GameManager.ReadQueueSnapshot( token, french );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.QueueSnapshotReply -= Reply;
		}

		private void Reply( Guid token, int open, int unclaimed, int unclaimedHelp, int oldestSeconds )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| open is < 0 or > 1024 || unclaimed < 0 || unclaimed > open
				|| unclaimedHelp < 0 || unclaimedHelp > unclaimed
				|| oldestSeconds < -1 || (open == 0 && oldestSeconds != -1) )
			{
				Dispose();
				return;
			}
			Complete( (open, unclaimed, unclaimedHelp, oldestSeconds) );
		}
	}

	/// <summary>Read retained claims, releases, resolutions and withdrawals for this scene.
	/// Dispose on view change. Use StaffChoiceGuard to retire displayed counts on staff reload.</summary>
	public static bool TryRequestStaffAuditCounts( Action<int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new AuditCountsRequest( false, receive ).TrySend( out request );
	}

	/// <summary>Read retained resolutions in order: handled, duplicate, no action, unspecified.
	/// Withdrawals are excluded. Dispose on exit and retire results with StaffChoiceGuard.</summary>
	public static bool TryRequestResolutionCounts( Action<int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new AuditCountsRequest( true, receive ).TrySend( out request );
	}

	private sealed class AuditCountsRequest( bool outcomesOnly, Action<int, int, int, int> receive )
		: InventoryActions.InventoryLookup<(int, int, int, int)>( row => receive( row.Item1, row.Item2, row.Item3, row.Item4 ) )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			if ( outcomesOnly )
			{
				GameManager.ResolutionCountsReply += Reply;
				GameManager.ReadResolutionCounts( nonce );
			}
			else
			{
				GameManager.StaffAuditCountsReply += Reply;
				GameManager.ReadStaffAuditCounts( nonce );
			}
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			if ( outcomesOnly ) GameManager.ResolutionCountsReply -= Reply;
			else GameManager.StaffAuditCountsReply -= Reply;
		}

		private void Reply( Guid nonce, int first, int second, int third, int fourth )
		{
			if ( !Matches( nonce ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| first < 0 || second < 0 || third < 0 || fourth < 0
				|| (long)first + second + third + fourth > 64 )
			{
				Dispose();
				return;
			}
			Complete( (first, second, third, fourth) );
		}
	}

	/// <summary>Read your own report read, resolve, staff message and audit flags, in order.
	/// Display only. Only the latest request can reply. Dispose on view change and retire displayed results with StaffChoiceGuard.
	/// The host checks each operation separately.</summary>
	public static bool TryRequestStaffAccessSnapshot( Action<bool, bool, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new StaffAccessRequest( row => receive( row.Read, row.Resolve, row.Message, row.Audit ) ).TrySend( out request );
	}

	private sealed class StaffAccessRequest( Action<(bool Read, bool Resolve, bool Message, bool Audit)> receive )
		: InventoryActions.InventoryLookup<(bool, bool, bool, bool)>( receive )
	{
		private static StaffAccessRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.StaffAccessSnapshotReply += Reply;
			GameManager.ReadStaffAccessSnapshot( nonce );
		}

		protected override void Unsubscribe()
		{
			if ( ReferenceEquals( pending, this ) ) pending = null;
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.StaffAccessSnapshotReply -= Reply;
		}

		private void Reply( Guid nonce, bool read, bool resolve, bool message, bool audit )
		{
			if ( !Matches( nonce ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (read, resolve, message, audit) );
		}
	}

	/// <summary>Check your claim on this exact report. Zero means unavailable, -1 means no
	/// expiry and a positive value estimates seconds left. Dispose on selection or view change.</summary>
	public static bool TryRequestClaimWindow( string id, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !ValidReportId( id ) ) return false;
		return new ClaimWindowRequest( id, receive ).TrySend( out request );
	}

	private sealed class ClaimWindowRequest( string id, Action<int> receive )
		: InventoryActions.InventoryLookup<int>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			GameManager.ClaimWindowReply += Reply;
			GameManager.ReadClaimWindow( id, nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			GameManager.ClaimWindowReply -= Reply;
		}

		private void Reply( Guid nonce, int seconds )
		{
			if ( !Matches( nonce ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| seconds is < -1 or > 86_400 ) { Dispose(); return; }
			Complete( seconds );
		}
	}

	// Existing claims retain their own deadlines across policy changes.
	private static bool ValidClaimRoom( int count, int limit, int lifetime, int soonest ) =>
		count is >= 0 and <= 1024 && limit is >= 0 and <= 1024
		&& (lifetime == 0 || lifetime is >= 60 and <= 86_400)
		&& (soonest == -1 || (count > 0 && soonest is >= 1 and <= 86_400));

	/// <summary>Keep this guard while displaying a staff choice after its request has completed.
	/// Dispose on view change. A current guard does not establish staff access.</summary>
	public sealed class StaffChoiceGuard : IDisposable
	{
		public bool IsCurrent { get; private set; } = true;

		public StaffChoiceGuard() => GameManager.StaffChoicesInvalidated += Dispose;

		public void Dispose()
		{
			if ( !IsCurrent ) return;
			IsCurrent = false;
			GameManager.StaffChoicesInvalidated -= Dispose;
		}
	}

	/// <summary>Review dismissal of your pending second-review invitations without removing any.
	/// An empty inbox returns Guid.Empty and zero. True means local dispatch only. Dispose on
	/// view change and discard any returned token on cancellation, staff reload or visit change.</summary>
	public static bool TryRequestReviewDismissal( Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ReviewPreviewRequest( PreviewKind.Inbox, row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Preview cancellation of your outgoing second-review requests. Count is the
	/// number of claimed reports with pending invitations. Empty returns Guid.Empty and zero.
	/// Dispose on view change. No invitations are cancelled by this read.</summary>
	public static bool TryRequestReviewCancellation( Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ReviewPreviewRequest( PreviewKind.Outgoing, row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review your active claims without releasing any. Zero returns Guid.Empty.
	/// Dispose on view change. Discard the token on reload, session change or expiry.</summary>
	public static bool TryRequestClaimRelease( Action<Guid, int> receive, out IDisposable request )
		=> RequestReleasePreview( PreviewKind.Claims, receive, out request );

	/// <summary>Review only your claims still needing help without a claim answer.
	/// This replaces the previous claim release preview. Use the returned token for
	/// explicit confirmation or abandonment. Dispose on view change.</summary>
	public static bool TryRequestHelpClaimRelease( Action<Guid, int> receive, out IDisposable request )
		=> RequestReleasePreview( PreviewKind.HelpClaims, receive, out request );

	/// <summary>Review only your claims with answered follow-ups. Replaces the prior release review.
	/// Confirm or abandon the token separately. Dispose on view change.</summary>
	public static bool TryRequestAnsweredClaimRelease( Action<Guid, int> receive, out IDisposable request )
		=> RequestReleasePreview( PreviewKind.AnsweredClaims, receive, out request );

	/// <summary>Review only your claims awaiting a follow-up reply. Dispose on scope change.
	/// Confirm or abandon separately. Claims answered since review are excluded on confirmation.</summary>
	public static bool TryRequestAwaitingClaimRelease( Action<Guid, int> receive, out IDisposable request )
		=> RequestReleasePreview( PreviewKind.AwaitingClaims, receive, out request );

	private static bool RequestReleasePreview( PreviewKind kind, Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ReviewPreviewRequest( kind, row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Explicitly release only still-matching claims from a ten-second review.
	/// True means the token was nonempty. Check the host reply for the actual count.</summary>
	public static bool TryConfirmClaimRelease( Guid token, bool french )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.ConfirmClaimRelease( token, french );
		return true;
	}

	/// <summary>Confirm one reviewed release. The host returns the number actually released,
	/// including zero, or -1 for refusal. Dispose on leaving the view. Never replay the token.</summary>
	public static bool TryConfirmClaimRelease( Guid token, bool french, Action<int> receive, out IDisposable request ) =>
		TryConfirmBatch( token, french, GameManager.ConfirmClaimRelease, true, receive, out request );

	private static bool TryConfirmBatch( Guid token, bool french, Action<Guid, bool, Guid> confirm, bool claims,
		Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( token == Guid.Empty || receive is null ) return false;
		return new BatchConfirmation( nonce => confirm( token, french, nonce ), claims, receive ).TrySend( out request );
	}

	private sealed class BatchConfirmation( Action<Guid> confirm, bool claims, Action<int> receive )
		: InventoryActions.InventoryLookup<int>( receive )
	{
		// The host tracks separate nonces for releases and invitation changes.
		private static BatchConfirmation release;
		private static BatchConfirmation invitations;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			if ( claims )
			{
				release?.Dispose();
				release = this;
				GameManager.ClaimReleaseResult += Reply;
			}
			else
			{
				invitations?.Dispose();
				invitations = this;
				GameManager.ReviewBatchResult += Reply;
			}
			GameManager.StaffChoicesInvalidated += Dispose;
			confirm( nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			if ( claims ) GameManager.ClaimReleaseResult -= Reply;
			else GameManager.ReviewBatchResult -= Reply;
			if ( ReferenceEquals( release, this ) ) release = null;
			if ( ReferenceEquals( invitations, this ) ) invitations = null;
		}

		private void Reply( Guid nonce, int changed )
		{
			if ( !Matches( nonce ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| changed is < -1 or > 1024 ) Dispose();
			else Complete( changed );
		}
	}

	/// <summary>Keep your claims and retire only this release preview.</summary>
	public static bool TryAbandonClaimRelease( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonClaimRelease( token );
		return true;
	}

	private enum PreviewKind { Inbox, Outgoing, Claims, HelpClaims, AnsweredClaims, AwaitingClaims }

	private sealed class ReviewPreviewRequest( PreviewKind kind, Action<(Guid Token, int Count)> receive )
		: InventoryActions.InventoryLookup<(Guid, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		private bool IsRelease => kind is PreviewKind.Claims or PreviewKind.HelpClaims
			or PreviewKind.AnsweredClaims or PreviewKind.AwaitingClaims;

		protected override void Send( Guid nonce )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			if ( IsRelease )
			{
				GameManager.ClaimReleaseReply += Reply;
				if ( kind == PreviewKind.HelpClaims ) GameManager.ReadHelpClaimRelease( nonce );
				else if ( kind == PreviewKind.AnsweredClaims ) GameManager.ReadAnsweredClaimRelease( nonce );
				else if ( kind == PreviewKind.AwaitingClaims ) GameManager.ReadAwaitingClaimRelease( nonce );
				else GameManager.ReadClaimRelease( nonce );
			}
			else if ( kind == PreviewKind.Outgoing )
			{
				GameManager.ReviewCancellationReply += Reply;
				GameManager.ReadReviewCancellation( nonce );
			}
			else
			{
				GameManager.ReviewDismissalReply += Reply;
				GameManager.ReadReviewDismissal( nonce );
			}
		}

		protected override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			if ( IsRelease ) GameManager.ClaimReleaseReply -= Reply;
			else if ( kind == PreviewKind.Outgoing ) GameManager.ReviewCancellationReply -= Reply;
			else GameManager.ReviewDismissalReply -= Reply;
		}

		private void Reply( Guid nonce, Guid token, int count )
		{
			if ( !Matches( nonce ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| count is < 0 or > 1024 || (token == Guid.Empty) != (count == 0) )
			{
				Dispose();
				return;
			}
			Complete( (token, count) );
		}
	}

	/// <summary>Call only after explicit confirmation of the reviewed count. True means the
	/// token was nonempty. The host checks expiry, reviewer access and invitation identity.</summary>
	public static bool TryConfirmReviewDismissal( Guid token, bool french )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.ConfirmReviewDismissal( token, french );
		return true;
	}

	/// <summary>Confirm reviewed inbox dismissal only. Receive the actual count, including zero,
	/// or -1 for refusal. Dispose on leaving. A new dismissal or cancellation replaces this observer.</summary>
	public static bool TryConfirmReviewDismissal( Guid token, bool french, Action<int> receive, out IDisposable request ) =>
		TryConfirmBatch( token, french, GameManager.ConfirmReviewDismissal, false, receive, out request );

	/// <summary>Keep incoming invitations by retiring only the reviewed inbox token.
	/// True means the token was nonempty. Stale tokens have no effect.</summary>
	public static bool TryAbandonReviewDismissal( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonReviewDismissal( token );
		return true;
	}

	/// <summary>Explicitly confirm cancellation of reviewed outgoing requests. The host
	/// checks the snapshot and expiry. True means only that the token was nonempty.</summary>
	public static bool TryConfirmReviewCancellation( Guid token, bool french )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.ConfirmReviewCancellation( token, french );
		return true;
	}

	/// <summary>Confirm reviewed outgoing cancellation only. Receive the number of affected reports,
	/// including zero, or -1 for refusal. Dispose on leaving. Never retry automatically.</summary>
	public static bool TryConfirmReviewCancellation( Guid token, bool french, Action<int> receive, out IDisposable request ) =>
		TryConfirmBatch( token, french, GameManager.ConfirmReviewCancellation, false, receive, out request );

	/// <summary>Keep outgoing requests by retiring only the reviewed cancellation token.
	/// True means the token was nonempty. Stale tokens have no effect.</summary>
	public static bool TryAbandonReviewCancellation( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonReviewCancellation( token );
		return true;
	}

	/// <summary>Read up to three report IDs from your private second-review inbox.
	/// True means local dispatch only. The host checks reviewer access. No case is opened or claimed.
	/// Dispose before changing inbox, page, language or visit.</summary>
	public static bool TryRequestReviewRequestChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > LastStaffChoicePage ) return false;
		return new ReviewInboxPageRequest( page, french, receive ).TrySend( out request );
	}

	// Staff access can change within the same visit. Personal receipts keep their own lifetime.
	private abstract class StaffChoiceRequest( Action<IReadOnlyList<string>> receive, bool singleton = false )
		: ReportChoiceRequest( receive, singleton )
	{
		protected sealed override void Send( Guid token )
		{
			GameManager.StaffChoicesInvalidated += Dispose;
			SendStaffRequest( token );
		}

		protected sealed override void Unsubscribe()
		{
			GameManager.StaffChoicesInvalidated -= Dispose;
			DetachStaffReply();
		}

		protected abstract void SendStaffRequest( Guid token );
		protected abstract void DetachStaffReply();
	}

	/// <summary>Read distinct case IDs from one four-action history page, newest first.
	/// Use "all" or an exact key from GetHistoryFilters. True means local dispatch only.
	/// Dispose when changing page, filter, language or visit. No case is selected.</summary>
	public static bool TryRequestHistoryChoices( int page, string filter, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > 16
			|| (filter != "all" && !HistoryFilters.Contains( filter, StringComparer.Ordinal )) ) return false;
		return new HistoryPageRequest( page, filter, french, receive ).TrySend( out request );
	}

	private sealed class HistoryPageRequest( int page, string filter, bool french, Action<IReadOnlyList<string>> receive )
		: StaffChoiceRequest( receive )
	{
		protected override void SendStaffRequest( Guid token )
		{
			GameManager.HistoryChoicesReply += ReceiveHistory;
			GameManager.RequestHistoryChoices( page, filter, french, token );
		}

		protected override void DetachStaffReply() => GameManager.HistoryChoicesReply -= ReceiveHistory;

		private void ReceiveHistory( Guid token, string first, string second, string third, string fourth )
		{
			if ( !DrnFocus.Has )
			{
				if ( Matches( token ) ) Dispose();
				return;
			}
			ReplyFour( token, first, second, third, fourth );
		}
	}

	private sealed class ReviewInboxPageRequest( int page, bool french, Action<IReadOnlyList<string>> receive )
		: StaffChoiceRequest( receive )
	{
		protected override void SendStaffRequest( Guid token )
		{
			GameManager.ReviewRequestChoicesReply += ReceiveChoices;
			GameManager.RequestReviewRequestChoices( page, french, token );
		}

		protected override void DetachStaffReply() => GameManager.ReviewRequestChoicesReply -= ReceiveChoices;
	}

	/// <summary>Read up to three IDs currently claimed by your staff session, optionally limited
	/// to requests for help. True indicates local dispatch only. This does not renew a claim.
	/// Dispose on scope, filter, page, language or visit change even if the host never replies.</summary>
	public static bool TryRequestMyClaimChoices( int page, bool helpOnly, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestClaimPage( page, token => GameManager.RequestMyClaimChoices( page, helpOnly, french, token ),
			receive, out request );

	/// <summary>Read up to three of your timed claims due within 60 seconds, soonest first.
	/// Pages 1–342 may be empty. True means local dispatch only. No claim is renewed.
	/// Dispose on scope, page, language or visit change even if no reply arrives.</summary>
	public static bool TryRequestDueClaimChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestClaimPage( page, token => GameManager.RequestDueClaimChoices( page, french, token ),
			receive, out request );

	/// <summary>Read up to three of this staff session's open claims without acknowledgment.
	/// Empty pages are valid. A new lookup supersedes the last. Dispose on desk close or page change. This never acknowledges
	/// a report or renews a claim.</summary>
	public static bool TryRequestUnacknowledgedClaims( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > LastStaffChoicePage ) return false;
		return new UnacknowledgedClaimsRequest( page, receive ).TrySend( out request );
	}

	private sealed class UnacknowledgedClaimsRequest( int page, Action<IReadOnlyList<string>> receive )
		: StaffChoiceRequest( receive )
	{
		private static UnacknowledgedClaimsRequest pending;
		private CityOverlay desk;

		protected override void SendStaffRequest( Guid token )
		{
			pending?.Dispose();
			pending = this;
			desk = CityOverlay.ActiveOverlay( Game.ActiveScene );
			GameManager.UnacknowledgedClaimsReply += ReceivePage;
			GameManager.ReadUnacknowledgedClaims( page, token );
		}

		protected override void DetachStaffReply()
		{
			GameManager.UnacknowledgedClaimsReply -= ReceivePage;
			if ( ReferenceEquals( pending, this ) ) pending = null;
			desk = null;
		}

		private void ReceivePage( Guid token, string first, string second, string third )
		{
			if ( !Matches( token ) ) return;
			if ( DrnFocus.Has && ReferenceEquals( desk, CityOverlay.ActiveOverlay( Game.ActiveScene ) )
				&& (desk is null || (desk.IsValid() && desk.Active)) )
				Reply( token, first, second, third );
			// A malformed matching page also consumes this request.
			Dispose();
		}
	}

	/// <summary>Read up to three of your active claim IDs awaiting a reply (false) or already
	/// answered (true). Dispose before changing filter, page, locale or visit. No reminder is sent.</summary>
	public static bool TryRequestClaimFollowups( int page, bool answered, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestClaimPage( page, token => GameManager.RequestClaimFollowups( page, answered, french, token ),
			receive, out request );

	private static bool RequestClaimPage( int page, Action<Guid> send,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > LastStaffChoicePage ) return false;
		return new MyClaimPageRequest( send, receive ).TrySend( out request );
	}

	/// <summary>Read the next expiring claim for this staff session as one ID or an empty list.
	/// No claim is renewed. Dispose on scope, language or visit change even if no reply arrives.</summary>
	public static bool TryRequestNextExpiringClaimChoice( bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		return new MyClaimPageRequest( token => GameManager.RequestNextExpiringClaimChoice( french, token ),
			receive, singleton: true ).TrySend( out request );
	}

	private abstract class ReportChoiceRequest( Action<IReadOnlyList<string>> receive, bool singleton )
		: ExactIdPageRequest( receive )
	{
		protected void ReceiveChoices( Guid token, string first, string second, string third )
		{
			if ( !DrnFocus.Has )
			{
				if ( Matches( token ) ) Dispose();
				return;
			}
			if ( singleton && (second != "" || third != "") ) return;
			Reply( token, first, second, third );
		}
	}

	private sealed class MyClaimPageRequest( Action<Guid> send,
		Action<IReadOnlyList<string>> receive, bool singleton = false ) : StaffChoiceRequest( receive, singleton )
	{
		protected override void SendStaffRequest( Guid token )
		{
			GameManager.MyClaimChoicesReply += ReceiveChoices;
			send( token );
		}

		protected override void DetachStaffReply() => GameManager.MyClaimChoicesReply -= ReceiveChoices;
	}

	/// <summary>Request the oldest available help report ID or an empty string when none qualifies.
	/// Dispose on language or visit change. This read does not claim the report.</summary>
	public static bool TryRequestOldestHelpChoice( bool french, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadOwnReports() ) return false;
		return new OldestHelpRequest( french, receive ).TrySend( out request );
	}

	private sealed class OldestHelpRequest( bool french, Action<string> receive )
		: StaffChoiceRequest( ids => receive( ids.Count == 0 ? "" : ids[0] ), true )
	{
		protected override void SendStaffRequest( Guid token )
		{
			GameManager.OldestHelpChoiceReply += ReceiveOldest;
			GameManager.ReadOldestHelpChoice( french, token );
		}

		private void ReceiveOldest( Guid token, string id ) => ReceiveChoices( token, id, "", "" );

		protected override void DetachStaffReply() => GameManager.OldestHelpChoiceReply -= ReceiveOldest;
	}

	/// <summary>Read up to three IDs in staff help queue order, including claimed and unclaimed
	/// reports. Pages 1–342 may be empty. Dispose on page, language or visit change.
	/// This read does not open or claim a report.</summary>
	public static bool TryRequestHelpQueueChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > LastStaffChoicePage || !CanReadOwnReports() ) return false;
		return new HelpQueuePageRequest( page, french, receive ).TrySend( out request );
	}

	private sealed class HelpQueuePageRequest( int page, bool french, Action<IReadOnlyList<string>> receive )
		: StaffChoiceRequest( receive )
	{
		protected override void SendStaffRequest( Guid token )
		{
			GameManager.HelpQueueChoicesReply += ReceiveChoices;
			GameManager.ReadHelpQueueChoices( page, french, token );
		}

		protected override void DetachStaffReply() => GameManager.HelpQueueChoicesReply -= ReceiveChoices;
	}

	/// <summary>Read the oldest unclaimed report ID across all categories, or an empty string
	/// if none is available. Dispose on language or visit change. No claim is made.</summary>
	public static bool TryRequestOldestUnclaimedChoice( bool french, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return TryRequestUnclaimedChoices( 1, false, french,
			ids => receive( ids.Count == 0 ? "" : ids[0] ), out request );
	}

	/// <summary>Read unclaimed IDs on staff queue pages 1–342, optionally limited to requests for help.
	/// True means local dispatch only. The host checks staff access. No case is selected or claimed.
	/// Dispose on changing queue, page, locale or visit even when no reply arrives.</summary>
	public static bool TryRequestUnclaimedChoices( int page, bool helpOnly, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestUnclaimedPage( page, token => GameManager.RequestUnclaimedChoices( page, helpOnly, french, token ),
			receive, out request );

	/// <summary>Read unclaimed cases open at least five minutes, optionally only those needing help.
	/// Pages 1–342. Dispose on page, filter, language or visit change. No claim is made.</summary>
	public static bool TryRequestWaitingChoices( int page, bool helpOnly, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestUnclaimedPage( page, token => GameManager.RequestWaitingChoices( page, helpOnly, french, token ),
			receive, out request );

	/// <summary>Read unclaimed cases open for at least the requested 1–60 minutes, optionally
	/// limited to help requests. Pages 1–342. Dispose on page, filter, language or visit change.
	/// True means local dispatch only. No claim is made.</summary>
	public static bool TryRequestWaitingChoices( int page, bool helpOnly, int minutes, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( minutes is < 1 or > 60 ) return false;
		return RequestUnclaimedPage( page, token => GameManager.RequestWaitingMinutes( page, helpOnly, minutes, french, token ),
			receive, out request );
	}

	private static bool RequestUnclaimedPage( int page, Action<Guid> send,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > LastStaffChoicePage ) return false;
		return new UnclaimedPageRequest( send, receive ).TrySend( out request );
	}

	private sealed class UnclaimedPageRequest( Action<Guid> send,
		Action<IReadOnlyList<string>> receive ) : StaffChoiceRequest( receive )
	{
		protected override void SendStaffRequest( Guid token )
		{
			GameManager.UnclaimedChoicesReply += ReceiveQueue;
			send( token );
		}

		protected override void DetachStaffReply() => GameManager.UnclaimedChoicesReply -= ReceiveQueue;

		private void ReceiveQueue( Guid token, string first, string second, string third )
		{
			if ( !DrnFocus.Has )
			{
				if ( Matches( token ) ) Dispose();
				return;
			}
			Reply( token, first, second, third );
		}
	}

	/// <summary>Read up to three of your open receipt IDs in submission order, without case text.
	/// True means local dispatch only. Dispose on page, locale or visit change even if no reply arrives.</summary>
	public static bool TryRequestOwnReportChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestReceipts( page, french, GameManager.RequestOwnReportChoices, receive, out request );

	/// <summary>Read your open report IDs without an active claim held by a live staff member.
	/// Reports awaiting your clarification stay in the claimed list while that claim is active.
	/// Dispose on filter, page, language or visit change.</summary>
	public static bool TryRequestOwnWaitingChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		TryRequestOwnClaimStateChoices( page, false, french, receive, out request );

	/// <summary>Read your open report IDs with an active claim held by a live staff member,
	/// including reports awaiting your clarification. Dispose on filter, page, language or visit change.</summary>
	public static bool TryRequestOwnClaimedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		TryRequestOwnClaimStateChoices( page, true, french, receive, out request );

	/// <summary>Read up to three of your open report IDs currently claimed (true) or waiting
	/// for a claim (false). No staff identity is returned. Dispose on filter, page, language
	/// or visit change. True means local dispatch only.</summary>
	public static bool TryRequestOwnClaimStateChoices( int page, bool claimed, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestReceipts( page, french,
			(number, language, token) => GameManager.RequestOwnClaimStateChoices( number, claimed, language, token ),
			receive, out request );

	/// <summary>Read up to three of your open receipt IDs still marked as needing help.
	/// Use PendingDetailGuard to retire displayed choices after a policy change.
	/// Dispose on page, language or visit change. No progress lookup or update is sent.</summary>
	public static bool TryRequestOwnHelpChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestReceipts( page, french, GameManager.RequestOwnHelpChoices, receive, out request, pendingDetails: true );

	/// <summary>Read up to three of your retained receipt IDs, resolved when withdrawn is false
	/// or withdrawn when true. Pages 1–22 are accepted locally. The first page may be empty.
	/// Dispose before changing scope, page, language or visit, even without a reply.</summary>
	public static bool TryRequestOwnRetainedChoices( int page, bool withdrawn, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > 22 ) return false;
		return new ReceiptPageRequest( token => GameManager.RequestOwnRetainedChoices( page, withdrawn, french, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Keep while displaying personal clarification or help choices, selected targets or guidance.
	/// Dispose on exit. A current guard does not guarantee that a case still accepts replies.</summary>
	public sealed class PendingDetailGuard : IDisposable
	{
		public bool IsCurrent { get; private set; } = true;

		public PendingDetailGuard() => GameManager.PendingDetailsInvalidated += Dispose;

		public void Dispose()
		{
			if ( !IsCurrent ) return;
			IsCurrent = false;
			GameManager.PendingDetailsInvalidated -= Dispose;
		}
	}

	/// <summary>Read only personal receipt IDs awaiting your clarification. No case text or reply.
	/// Use PendingDetailGuard to retire displayed results after a policy change.
	/// Dispose before switching between pending and all open receipts, pages, locales or visits.</summary>
	public static bool TryRequestPendingDetailChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestReceipts( page, french, GameManager.RequestPendingDetailChoices, receive, out request, pendingDetails: true );

	private static bool RequestReceipts( int page, bool french, Action<int, bool, Guid> send,
		Action<IReadOnlyList<string>> receive, out IDisposable request, bool pendingDetails = false )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || page is < 1 or > int.MaxValue / 3 ) return false;
		return new ReceiptPageRequest( token => send( page, french, token ), receive, pendingDetails: pendingDetails ).TrySend( out request );
	}

	/// <summary>Read your latest open report receipt as one ID or an empty list.
	/// No follow-up is sent. Dispose on scope, language or visit change even if no reply arrives.</summary>
	public static bool TryRequestLatestOwnOpenChoice( bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		return new ReceiptPageRequest( token => GameManager.RequestLatestOwnOpenChoice( french, token ),
			receive, singleton: true ).TrySend( out request );
	}

	private sealed class ReceiptPageRequest( Action<Guid> send, Action<IReadOnlyList<string>> receive,
		bool singleton = false, bool pendingDetails = false )
		: ReportChoiceRequest( receive, singleton )
	{
		protected override void Send( Guid token )
		{
			if ( pendingDetails ) GameManager.PendingDetailsInvalidated += Dispose;
			GameManager.OwnReportChoicesReply += ReceiveReceipts;
			send( token );
		}

		private void ReceiveReceipts( Guid token, string first, string second, string third )
		{
			if ( !DrnFocus.Has )
			{
				if ( Matches( token ) ) Dispose();
				return;
			}
			ReceiveChoices( token, first, second, third );
		}

		protected override void Unsubscribe()
		{
			if ( pendingDetails ) GameManager.PendingDetailsInvalidated -= Dispose;
			GameManager.OwnReportChoicesReply -= ReceiveReceipts;
		}
	}
}
#endif
