using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Job applications (Business 894ef938). Members with Hire see the business's applications in an Applications card on
/// the Staff tab (<c>RequestBusinessApplications(business)</c>) and accept or decline each pending one
/// (<c>RequestApplicationAnswer</c>; accepting hires through the same checks as Invite and Accept). The Staff tab counts
/// pending ones. The applicant's own list is on the Jobs page. Answers come through <c>BusinessResultReply</c>.
/// Dev: <c>rp_dev_page_state business.applications loading|error</c>.
/// </summary>
public partial class DrnBusinessPage
{
	private List<DrnBusinessApplicationRow> applications = new();
	private Load applicationsState = Load.Idle;
	private Guid applicationsRequest;
	private double applicationsSince;

	private bool ShowsApplications => Can( DrnBusinessPermission.Hire );

	private int PendingApplications => applications.Count( a => a.State == DrnApplicationState.Pending );

	// Pending first (oldest first), then anything settled in the last day.
	private IReadOnlyList<DrnBusinessApplicationRow> ApplicationRows
	{
		get
		{
			var dayAgo = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 86400;
			return applications.Where( a => a.State == DrnApplicationState.Pending || a.Applied >= dayAgo )
				.OrderByDescending( a => a.State == DrnApplicationState.Pending ).ThenBy( a => a.Applied ).ToList();
		}
	}

	private static string ApplicationDetail( DrnBusinessApplicationRow row )
	{
		var parts = new List<string> { row.RoleName };
		var ago = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - row.Applied;
		parts.Add( ago < 60 ? "just now" : $"{DrnFormat.Duration( ago )} ago" );
		if ( !row.Online ) parts.Add( "offline" );
		if ( !string.IsNullOrWhiteSpace( row.Note ) ) parts.Add( $"“{row.Note}”" );
		return string.Join( " · ", parts.Where( p => !string.IsNullOrWhiteSpace( p ) ) );
	}

	private static DrnBadge.Tone ApplicationTone( DrnApplicationState state ) => state switch
	{
		DrnApplicationState.Pending => DrnBadge.Tone.Warning,
		DrnApplicationState.Accepted => DrnBadge.Tone.Success,
		DrnApplicationState.Declined => DrnBadge.Tone.Danger,
		_ => DrnBadge.Tone.Neutral,
	};

	private void LoadApplications()
	{
		if ( string.IsNullOrEmpty( businessId ) || !ShowsApplications ) return;
		Subscribe();
		applicationsRequest = Guid.NewGuid();
		applicationsSince = RealTime.NowDouble;
		applicationsState = Load.Loading;
		switch ( DrnDevPageState.For( "business.applications" ) )
		{
			case DrnDevPageState.Forced.Loading: return;
			case DrnDevPageState.Forced.Error: applicationsState = Load.Failed; return;
		}
#if !SERVER
		GameManager.RequestBusinessApplications( businessId, applicationsRequest );
#endif
	}

	private void ReceiveApplications( Guid request, string business, IReadOnlyList<DrnBusinessApplicationRow> rows )
	{
		if ( request != applicationsRequest || business != businessId ) return;
		applicationsState = Load.Ready;
		applications = rows?.ToList() ?? new();
	}

	private void ReceiveApplicationsRefusal( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( refusal != DrnBusinessRefusal.None && request == applicationsRequest && applicationsState == Load.Loading )
			applicationsState = Load.Failed;
	}

	private void AnswerApplication( DrnBusinessApplicationRow row, bool accept )
	{
		if ( Busy ) return;
#if !SERVER
		GameManager.RequestApplicationAnswer( row.Id, accept, Begin( accept ? DrnBusinessAction.ApplicationAccept : DrnBusinessAction.ApplicationDecline ) );
#endif
	}

	private static bool IsApplicationAction( DrnBusinessAction action ) =>
		action is DrnBusinessAction.ApplicationAccept or DrnBusinessAction.ApplicationDecline;

	private static string ApplicationDone( DrnBusinessAction action ) => action switch
	{
		DrnBusinessAction.ApplicationAccept => "Hired. They're on the staff list now.",
		DrnBusinessAction.ApplicationDecline => "Application declined.",
		_ => null,
	};

	private void TickApplications( double now )
	{
		if ( DrnDevPageState.For( "business.applications" ) == DrnDevPageState.Forced.Loading ) applicationsSince = now;
		if ( applicationsState == Load.Loading && now - applicationsSince > ReplySeconds ) applicationsState = Load.Failed;
	}

	private int HashApplications()
	{
		var hash = new HashCode();
		hash.Add( applicationsState );
		foreach ( var a in applications ) hash.Add( a );
		return hash.ToHashCode();
	}
}
