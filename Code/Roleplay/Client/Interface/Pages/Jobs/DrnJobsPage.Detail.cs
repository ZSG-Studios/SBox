using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Status row U4-02: one job's details on the Jobs page. Details on a job card asks
/// <c>GameManager.RequestJobDetail( id, request )</c> (Server APIs c9ab9d0), answered by <c>JobDetailReply</c>: category,
/// salary, seats, this player's eligibility (and why not), switch cooldown, return delay, the refusing requirement,
/// uniform and equipment. Read-only: Apply still goes through the job request. Busy retries by itself; Unavailable or no
/// answer shows Retry. Dev: <c>rp_dev_page_state jobs.detail loading|error</c>.
/// </summary>
public partial class DrnJobsPage
{
	private enum DetailLoad { Idle, Loading, Ready, Failed }

	private string detailId;
	private DrnJobDetail detail;
	private DetailLoad detailState = DetailLoad.Idle;
	private Guid detailRequest;
	private double detailSince;
	private double detailRetryAt;
	private double detailReadAt;
#if !SERVER
	private bool detailSubscribed;
#endif
	private int detailDevRevision = DrnDevPageState.Revision;

	private Job DetailJob => detailId is null ? null : jobs.FirstOrDefault( j => j.Id == detailId );

	private void ToggleDetail( Job job )
	{
		if ( detailId == job.Id ) { CloseDetail(); return; }
		detailId = job.Id;
		detail = null;
		LoadDetail();
	}

	private void CloseDetail()
	{
		detailId = null;
		detail = null;
		detailState = DetailLoad.Idle;
		detailRequest = Guid.Empty;
	}

	private void LoadDetail()
	{
		if ( detailId is null ) return;
		SubscribeDetail();
		detailRequest = Guid.NewGuid();
		detailSince = RealTime.NowDouble;
		detailRetryAt = 0;
		detailState = DetailLoad.Loading;
#if !SERVER
		switch ( DrnDevPageState.For( "jobs.detail" ) )
		{
			case DrnDevPageState.Forced.Loading: return;
			case DrnDevPageState.Forced.Error: detailState = DetailLoad.Failed; return;
		}
		GameManager.RequestJobDetail( detailId, detailRequest );
#endif
	}

	private void ReceiveDetail( Guid request, DrnJobDetailStatus status, DrnJobDetail job )
	{
		if ( request != detailRequest ) return;
		if ( status == DrnJobDetailStatus.Busy ) { detailRetryAt = RealTime.NowDouble + 0.6; return; }
		detailRequest = Guid.Empty;
		if ( status == DrnJobDetailStatus.Ok && job is not null && job.Id == detailId )
		{
			detail = job;
			detailReadAt = RealTime.NowDouble;
			detailState = DetailLoad.Ready;
		}
		else detailState = DetailLoad.Failed;
	}

	// ------------------------------------------------------------------ text

	private static string CategoryText( DrnJobCategory category ) => category switch
	{
		DrnJobCategory.Citizen => "Default job",
		DrnJobCategory.BuiltIn => "City job",
		DrnJobCategory.City => "Public service",
		_ => "Server job",
	};

	private static string SeatsText( DrnJobDetail d ) =>
		d.Seats == 0 ? $"{DrnFormat.Number( d.Occupied )} · no limit" : $"{d.Occupied} of {d.Seats}";

	// Seconds left on a timer the host sent, counted down locally since the reply.
	private int Left( int seconds ) => Math.Max( 0, seconds - (int)Math.Floor( RealTime.NowDouble - detailReadAt ) );

	private string EligibilityText( DrnJobDetail d ) => d.Eligibility switch
	{
		DrnJobEligibility.Eligible => "You can take this job now.",
		DrnJobEligibility.Current => "This is your job.",
		DrnJobEligibility.Full => "Every seat is taken. Try again when someone leaves.",
		DrnJobEligibility.Cooldown => Left( d.CooldownSeconds ) > 0
			? $"You changed jobs recently. Wait {DrnFormat.Duration( Left( d.CooldownSeconds ) )}."
			: "Your job switch wait is over. Refresh to check again.",
		DrnJobEligibility.RejoinWait => Left( d.RejoinSeconds ) > 0
			? $"You left this job recently. You can return in {DrnFormat.Duration( Left( d.RejoinSeconds ) )}."
			: "Your return delay is over. Refresh to check again.",
		DrnJobEligibility.Requirement => string.IsNullOrWhiteSpace( d.Rule )
			? "You don't meet this job's requirement."
			: $"You don't meet this job's requirement ({d.Rule}).",
		DrnJobEligibility.BusinessDuty => "Join its business on the Business page and go on duty to work this job.",
		DrnJobEligibility.NotAlive => "Respawn to take a job.",
		_ => "This job isn't available right now.",
	};

	private static bool EligibleNow( DrnJobDetail d ) => d.Eligibility == DrnJobEligibility.Eligible;

	private static string EligibilityClass( DrnJobDetail d ) => d.Eligibility switch
	{
		DrnJobEligibility.Eligible or DrnJobEligibility.Current => "drn-caption drn-success-text",
		_ => "drn-caption drn-warning-text",
	};

	private static string UniformText( DrnJobDetail d )
	{
		if ( d.UniformTint <= 0 && string.IsNullOrWhiteSpace( d.UniformHue ) ) return "None";
		var hue = string.IsNullOrWhiteSpace( d.UniformHue ) ? "Job colours" : Pretty( d.UniformHue );
		return d.UniformRequired ? $"{hue} · required while you work" : hue;
	}

	private static string CooldownText( DrnJobDetail d ) =>
		d.CooldownTotal <= 0 ? "None" : $"{DrnFormat.Duration( d.CooldownTotal )} between job changes";

	// A weapon prefab path ("weapons/stunbaton/stunbaton.prefab") as a name ("Stunbaton").
	private static string EquipmentName( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) ) return null;
		var name = path.Replace( '\\', '/' );
		name = name[(name.LastIndexOf( '/' ) + 1)..];
		var dot = name.IndexOf( '.' );
		if ( dot > 0 ) name = name[..dot];
		return Pretty( name );
	}

	private static string Pretty( string text )
	{
		var words = text.Replace( '_', ' ' ).Replace( '-', ' ' ).Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		return string.Join( " ", words.Select( w => char.ToUpperInvariant( w[0] ) + w[1..] ) );
	}

	private static IReadOnlyList<string> Equipment( DrnJobDetail d ) =>
		(d.Loadout ?? Array.Empty<string>()).Select( EquipmentName ).Where( n => n is not null ).ToList();

	// ------------------------------------------------------------------ hooks

	private void TickDetail()
	{
		if ( detailDevRevision != DrnDevPageState.Revision )
		{
			detailDevRevision = DrnDevPageState.Revision;
			if ( detailId is not null ) LoadDetail();
		}
		if ( detailState != DetailLoad.Loading ) return;
		var now = RealTime.NowDouble;
		if ( DrnDevPageState.For( "jobs.detail" ) == DrnDevPageState.Forced.Loading ) { detailSince = now; return; }
		if ( detailRetryAt > 0 && now >= detailRetryAt ) { LoadDetail(); return; }
		if ( detailRetryAt == 0 && now - detailSince > ReplySeconds )
		{
			detailRequest = Guid.Empty;
			detailState = DetailLoad.Failed;
		}
	}

	private void HashDetail( ref HashCode hash )
	{
		hash.Add( detailId );
		hash.Add( detailState );
		hash.Add( detail );
		if ( detail is { } d && detailState != DetailLoad.Failed )
		{
			if ( d.Eligibility == DrnJobEligibility.Cooldown ) hash.Add( Left( d.CooldownSeconds ) );
			else if ( d.Eligibility == DrnJobEligibility.RejoinWait ) hash.Add( Left( d.RejoinSeconds ) );
		}
	}

	private void SubscribeDetail()
	{
#if !SERVER
		if ( detailSubscribed ) return;
		detailSubscribed = true;
		GameManager.JobDetailReply += ReceiveDetail;
#endif
	}

	private void UnsubscribeDetail()
	{
#if !SERVER
		if ( !detailSubscribed ) return;
		detailSubscribed = false;
		GameManager.JobDetailReply -= ReceiveDetail;
#endif
	}
}
