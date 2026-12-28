using System.Globalization;

namespace DarkRPNext;

internal enum ReportStatus
{
	Invalid,
	Disabled,
	Cooldown,
	Full,
	Accepted,
	AlreadyOpen
}

// Do not auto-format the reason into logs or exceptions.
internal sealed class SessionReport( long reporter, long target, string reason, double submittedAt )
{
	internal Guid Id { get; } = Guid.NewGuid();
	internal long Reporter { get; } = reporter;
	internal long Target { get; } = target;
	internal string Reason { get; } = reason;
	internal string Clarification { get; private set; }

	internal bool HelpNeeded { get; set; } = true;
	internal string GuidanceTopic { get; private set; }

	internal bool TryGiveGuidance( ClaimState claim, string topic )
	{
		if ( claim is null || !ReferenceEquals( Claim, claim ) || GuidanceTopic is not null
			|| topic is not ("inventory" or "garage" or "appearance" or "jobs") ) return false;
		GuidanceTopic = topic;
		claim.SentGuidance = true;
		return true;
	}

	// One prompt per case. The pending state belongs only to the claim that sent it.
	internal bool DetailsRequested { get; private set; }
	internal bool DetailsPending => Claim?.RequestedDetails == true && Clarification is null;

	internal bool TryRequestDetails( ClaimState claim )
	{
		if ( claim is null || !ReferenceEquals( Claim, claim ) || DetailsRequested || Clarification is not null ) return false;
		DetailsRequested = true;
		claim.RequestedDetails = true;
		return true;
	}

	internal bool TryClarify( string text )
	{
		if ( Clarification is not null || !SessionReports.Plain( text ) ) return false;
		Clarification = text;
		return true;
	}

	internal double SubmittedAt { get; } = submittedAt;
	// Releasing or replacing the claim also retires its acknowledgment, even on same-session reclaim.
	internal sealed class ClaimState( Guid sessionId, object admission, double started = 0, double? deadline = null, int originalSeconds = 0 )
	{
		private double lastSample = started;
		internal int? RemainingSeconds => deadline is double end ? (int)Math.Ceiling( end - lastSample ) : null;

		// Selection reads the exact deadline without advancing the claim clock or pruning a case.
		internal double? ActiveDeadline( double now ) =>
			deadline is double end && double.IsFinite( now ) && now >= lastSample && now < end ? end : null;

		internal bool IsActiveAt( double now ) => deadline is null || ActiveDeadline( now ).HasValue;

		internal bool RenewalUsed { get; private set; }

		internal bool TryRenew( double now )
		{
			if ( RenewalUsed || ActiveDeadline( now ) is null || originalSeconds <= 0 ) return false;
			var next = now + originalSeconds;
			if ( !double.IsFinite( next ) || next <= now ) return false;
			deadline = next;
			lastSample = now;
			RenewalUsed = true;
			return true;
		}

		internal bool StillActive( double now )
		{
			if ( deadline is null ) return true;
			if ( ActiveDeadline( now ) is null ) return false;
			lastSample = now;
			return true;
		}

		internal Guid SessionId { get; } = sessionId;
		internal object Admission { get; } = admission;
		// Unlike the author topic, this marker expires on release, even for the same staff session.
		internal bool SentGuidance { get; set; }
		internal bool RequestedDetails { get; set; }
		internal bool Acknowledged { get; private set; }

		internal bool TryAcknowledge()
		{
			if ( Acknowledged ) return false;
			Acknowledged = true;
			return true;
		}
	}

	// Expiry retires only the current claim, never the open case or its history.
	internal ClaimState ClaimAt( double now )
	{
		if ( Claim is not null && !Claim.StillActive( now ) ) Claim = null;
		return Claim;
	}

	internal sealed record ReviewReceipt( object Admission, long Account, object Settings, int Length )
	{
		internal bool RequestFrench { get; init; }
		internal bool Acknowledged { get; set; }
	}

	// At most one receipt per connected reviewer on each bounded open report.
	internal Dictionary<Guid, ReviewReceipt> Reviewers { get; private set; }
	internal object ReviewDispatch { get; set; }
	private ClaimState claim;
	internal ClaimState Claim
	{
		get => claim;
		set
		{
			if ( !ReferenceEquals( claim, value ) )
			{
				Reviewers = null;
				ReviewDispatch = null;
			}
			claim = value;
		}
	}

	internal void RememberReview( ClaimState original, Guid reviewer, ReviewReceipt receipt )
	{
		if ( original is null || !ReferenceEquals( original, Claim ) ) return;
		Reviewers ??= new();
		Reviewers[reviewer] = receipt;
	}
}

/// <summary>Open reports in submission order for one scene. The host resolves both live sessions.</summary>
internal sealed class SessionReports
{
	internal const int MaxLength = 240;

	private readonly ReportConfig config = new();

	private readonly List<SessionReport> open = new();
	private readonly Dictionary<long, (double Until, int Seconds)> cooldowns = new();
	private double lastTime;

	internal int Count => open.Count;
	internal ReportPolicy CurrentPolicy => config.Current;
	internal bool AllowClaimRenewal => config.Current.AllowClaimRenewal;
	internal bool AllowWithdrawal => config.Current.AllowWithdrawal;
	internal bool AllowHelpUpdates => config.Current.AllowHelpUpdates;
	internal bool AllowStaffGuidance => config.Current.AllowStaffGuidance;
	internal bool CanRequestDetails => config.Current.AllowClarifications;
	internal bool AllowStaffQueueAlerts => config.Current.Enabled && config.Current.AllowStaffQueueAlerts;
	internal bool ShowMyReports => config.Current.ShowMyReports;

	// The queue stays in submission order after resolution. Reading does not
	// advance admission time or affect any reporter's cooldown.
	internal int? OldestAgeSeconds( double now ) => open.Count == 0 ? null : AgeSeconds( open[0], now );

	internal int? AgeSeconds( SessionReport report, double now )
	{
		if ( report is null || !double.IsFinite( now ) || now < lastTime ) return null;
		var age = now - report.SubmittedAt;
		if ( !double.IsFinite( age ) || age < 0 || age > int.MaxValue ) return null;
		return (int)Math.Floor( age );
	}

	private int CountFor( long reporter ) => open.Count( report => report.Reporter == reporter );

	internal bool TryOwnOpenPage( long reporter, int? page, out SessionReport[] rows, bool helpOnly = false )
	{
		const int size = 3;
		rows = null;
		if ( !config.Current.ShowMyReports || reporter <= 0 ) return false;
		if ( helpOnly && (!AllowHelpUpdates || page is null) ) return false;

		// Only the latest-receipt request omits a page. Submission order breaks clock ties.
		if ( page is null )
		{
			var latest = open.LastOrDefault( report => report.Reporter == reporter );
			rows = latest is null ? Array.Empty<SessionReport>() : new[] { latest };
			return true;
		}
		if ( page.Value < 1 || page.Value > int.MaxValue / size ) return false;
		rows = open.Where( report => report.Reporter == reporter && (!helpOnly || report.HelpNeeded) )
			.Skip( (page.Value - 1) * size ).Take( size ).ToArray();
		return true;
	}

	internal SessionReport FindOwnOpen( long reporter, string id )
	{
		if ( !config.Current.ShowMyReports || reporter <= 0 || id is not { Length: 32 }
			|| !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty ) return null;

		return open.FirstOrDefault( report => report.Reporter == reporter && report.Id == key );
	}

	// The host has refreshed claim ownership. Refuse any intervening claim or row change.
	internal bool CanWithdraw( long reporter, string id, SessionReport expected ) =>
		AllowWithdrawal && expected is { Claim: null }
		&& ReferenceEquals( FindOwnOpen( reporter, id ), expected );

	internal bool TryWithdraw( long reporter, string id, SessionReport expected ) =>
		CanWithdraw( reporter, id, expected ) && open.Remove( expected );

	internal bool TryAddClarification( long reporter, string id, string text ) =>
		CanRequestDetails && FindOwnOpen( reporter, id )?.TryClarify( text ) == true;

	// A hidden wait is distinct from an expired cooldown. Never infer admission from personal room.
	internal bool TryReadOwnCapacity( long reporter, double now, out int slots, out int? wait, out bool enabled )
	{
		slots = 0;
		wait = null;
		enabled = false;
		if ( !TryReadOwn( reporter, now, out var count, out var limit, out var seconds ) ) return false;
		var policy = config.Current;
		enabled = policy.Enabled;
		if ( !enabled ) return true;
		slots = Math.Max( 0, limit - count );
		if ( policy.ShowReportWait )
		{
			if ( !double.IsFinite( now ) || now < lastTime ) return false;
			wait = seconds;
		}
		return true;
	}

	internal bool TryReadOwn( long reporter, double now, out int count, out int limit, out int wait )
	{
		count = limit = wait = 0;
		var policy = config.Current;
		if ( !policy.ShowMyReports || reporter <= 0 ) return false;

		count = CountFor( reporter );
		limit = policy.PerReporter;
		// Resolution and policy reload never rewrite the deadline accepted at submission.
		if ( policy.ShowReportWait && double.IsFinite( now ) && now >= lastTime
			&& cooldowns.TryGetValue( reporter, out var entry ) && entry.Until > now )
			wait = (int)Math.Min( entry.Seconds, Math.Ceiling( entry.Until - now ) );
		return true;
	}

	// Only the admission snapshot changes. The queue belongs to the whole scene.
	internal bool TryReload( out string error ) => config.TryReload( out error );

	internal static bool Plain( string text )
	{
		if ( text is null || text.Length > MaxLength || string.IsNullOrWhiteSpace( text ) ) return false;
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] is '<' or '>' ) return false;
			var category = char.GetUnicodeCategory( text, i );
			if ( category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
				or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ) return false;
			if ( char.IsSurrogatePair( text, i ) ) i++;
		}
		return true;
	}

	internal ReportStatus Submit( Guid reporterSession, Guid targetSession, string text, double now,
		Func<Guid, long> activeAccount, out Guid reportId ) =>
		Submit( reporterSession, targetSession, text, now, activeAccount, out reportId, out _ );

	internal ReportStatus Submit( Guid reporterSession, Guid targetSession, string text, double now,
		Func<Guid, long> activeAccount, out Guid reportId, out int cooldownSeconds )
	{
		reportId = Guid.Empty;
		cooldownSeconds = 0;
		var policy = config.Current;
		if ( !policy.Enabled ) return ReportStatus.Disabled;
		if ( !double.IsFinite( now ) || now < lastTime || reporterSession == Guid.Empty
			|| targetSession == Guid.Empty || reporterSession == targetSession || !Plain( text ) )
			return ReportStatus.Invalid;
		lastTime = now;

		var reporter = activeAccount( reporterSession );
		var target = activeAccount( targetSession );
		if ( reporter <= 0 || target <= 0 || reporter == target ) return ReportStatus.Invalid;

		if ( policy.OneOpenPerTarget && open.Any( item => item.Reporter == reporter && item.Target == target ) )
			return ReportStatus.AlreadyOpen;

		// Retain cooldowns across resolution and reconnect, without retaining departed
		// accounts indefinitely or evicting another player's open report.
		foreach ( var entry in cooldowns.Where( pair => pair.Value.Until <= now ).ToArray() )
			cooldowns.Remove( entry.Key );
		if ( cooldowns.TryGetValue( reporter, out var previous ) )
		{
			// The reply describes the interval this account accepted, even after reload.
			cooldownSeconds = previous.Seconds;
			return ReportStatus.Cooldown;
		}
		if ( !policy.HasRoom( CountFor( reporter ), open.Count, cooldowns.Count ) )
			return ReportStatus.Full;

		var report = new SessionReport( reporter, target, text.Trim(), now );
		open.Add( report );
		cooldownSeconds = policy.CooldownSeconds;
		cooldowns[reporter] = (now + cooldownSeconds, cooldownSeconds);
		reportId = report.Id;
		return ReportStatus.Accepted;
	}

	// The host verifies both grants before inspecting this admission. Sample all deadlines at one instant.
	internal (int Count, int Limit, int Lifetime, int? Soonest) ReadClaimCapacity( Guid session, object admission, double now ) =>
		ReadClaimCapacityWithDueCount( session, admission, now, out _ );

	internal const int DueClaimSeconds = 60;

	internal (int Count, int Limit, int Lifetime, int? Soonest) ReadClaimCapacityWithDueCount(
		Guid session, object admission, double now, out int due )
	{
		due = 0;
		var count = 0;
		int? soonest = null;
		foreach ( var row in open )
		{
			if ( row.Claim is not { } claim || claim.SessionId != session || !ReferenceEquals( claim.Admission, admission )
				|| row.ClaimAt( now ) is null ) continue;
			count++;
			if ( claim.RemainingSeconds is not int remaining ) continue;
			if ( remaining <= DueClaimSeconds ) due++;
			if ( !soonest.HasValue || remaining < soonest.Value ) soonest = remaining;
		}
		return (count, config.Current.MaxClaimsPerStaff, config.Current.ClaimLifetimeSeconds, soonest);
	}

	internal bool TryStartClaim( SessionReport report, Guid session, object admission, double now,
		out (int Count, int Limit)? refusal )
	{
		refusal = null;
		if ( report is null || session == Guid.Empty || admission is null || report.Claim is not null
			|| !ReferenceEquals( FindOpen( report.Id, out _ ), report ) ) return false;

		var limit = config.Current.MaxClaimsPerStaff;
		if ( limit > 0 )
		{
			var count = ReadClaimCapacity( session, admission, now ).Count;
			if ( count >= limit )
			{
				refusal = (count, limit);
				return false;
			}
		}

		var seconds = config.Current.ClaimLifetimeSeconds;
		double? deadline = null;
		if ( seconds > 0 )
		{
			var end = now + seconds;
			if ( !double.IsFinite( now ) || now < lastTime || !double.IsFinite( end ) || end <= now ) return false;
			deadline = end;
		}
		report.Claim = new( session, admission, now, deadline, seconds );
		return true;
	}

	internal SessionReport AtPage( int page ) => page >= 1 && page <= open.Count ? open[page - 1] : null;

	internal SessionReport FindOpen( Guid id, out int page )
	{
		var index = open.FindIndex( report => report.Id == id );
		page = index + 1;
		return index < 0 ? null : open[index];
	}

	internal bool Resolve( Guid reportId )
	{
		var index = open.FindIndex( report => report.Id == reportId );
		if ( index < 0 ) return false;
		open[index].Claim = null;
		open.RemoveAt( index );
		return true;
	}
}
