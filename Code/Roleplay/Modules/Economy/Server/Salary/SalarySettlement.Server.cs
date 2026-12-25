#if SERVER
using DarkRPNext.Api;

namespace DarkRPNext;

/// <summary>One instance per ready session. The lifecycle owner supplies the current job,
/// active catalog and verified policy pair on the host game thread.</summary>
internal sealed class SalarySettlement( IProfileSession profiles )
{
	private readonly SalarySchedule schedule = new();
	private bool committing;

	/// <inheritdoc cref="SalarySchedule.TryReadClock"/>
	internal bool TryReadClock( out double due, out int interval ) => schedule.TryReadClock( out due, out interval );

	internal bool TrySettle( long account, Guid session, Profile expected, string jobId, SalaryPolicy salaries,
		SalaryTaxPolicy tax, IReadOnlySet<string> activeJobIds, bool eligible, double now, out SalaryBreakdown credited )
	{
		credited = default;
		if ( !Due( account, session, expected, jobId, salaries, tax, activeJobIds, eligible, now, true )
			|| !expected.ValidFor( account ) || !salaries.TryGetAmount( jobId, activeJobIds, out var gross )
			|| !tax.TryCalculate( gross, out var pay ) || pay.Net <= 0 ) return false;

		var after = Rewards.Credit( expected, pay.Net, Guid.NewGuid() );
		if ( after is null || !ReferenceEquals( profiles.Get( session ), expected ) ) return false;

		// Never retry an uncertain write. The lifecycle owner must evict and reload on exception.
		committing = true;
		try
		{
			if ( !profiles.Commit( session, expected, after ) ) return false;
		}
		finally { committing = false; }

		credited = pay;
		return true;
	}

	internal bool Due( long account, Guid session, Profile expected, string jobId, SalaryPolicy salaries,
		SalaryTaxPolicy tax, IReadOnlySet<string> activeJobIds, bool eligible, double now, bool consume = false )
	{
		if ( committing ) return false;

		var ready = eligible && salaries?.PayAutomatically == true && profiles is not null && account > 0 && session != Guid.Empty
			&& expected is not null && expected.Account == account && ReferenceEquals( profiles.Get( session ), expected )
			&& MatchesJob( expected.Job, jobId );

		return schedule.TryConsume( account, session, jobId, salaries, tax, activeJobIds, ready, now, consume );
	}

	// Approved addon jobs are session-only overlays on a Citizen profile.
	private static bool MatchesJob( JobId job, string jobId ) =>
		jobId == Rp.Jobs.GetCanonicalId( job )
		|| (job == JobId.Citizen && !Rp.Jobs.GetAll().Any( builtIn => Rp.Jobs.GetCanonicalId( builtIn.Id ) == jobId ));
}
#endif
