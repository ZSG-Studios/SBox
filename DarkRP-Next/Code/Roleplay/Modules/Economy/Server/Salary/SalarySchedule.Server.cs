#if SERVER
namespace DarkRPNext;

/// <summary>One tracker per host session on the game thread. No posting or callbacks.</summary>
internal sealed class SalarySchedule
{
	// Above this limit a double can skip whole seconds.
	internal const double ClockLimit = 9_007_199_254_740_992d;
	private double lastTime;
	private double deadline;
	private long account;
	private Guid session;
	private string jobId;
	private SalaryPolicy salaries;
	private SalaryTaxPolicy tax;

	/// <summary>Report every eligibility transition, including disabled periods. Supply the current
	/// host job set and the policy pair used for the quote. A true result has already been consumed.</summary>
	internal bool TryConsume( long account, Guid session, string jobId, SalaryPolicy salaries,
		SalaryTaxPolicy tax, IReadOnlySet<string> activeJobIds, bool eligible, double now, bool consume = true )
	{
		if ( !double.IsFinite( now ) || now < lastTime || now > ClockLimit )
			return Reset();

		lastTime = now;
		if ( !eligible || account <= 0 || session == Guid.Empty || salaries is null || tax is null
			|| (this.jobId != jobId && !AddonMetadata.ValidId( jobId ))
			|| !salaries.TryGetAmount( jobId, activeJobIds, out var amount )
			|| amount <= 0 || salaries.IntervalSeconds <= 0 || now > ClockLimit - salaries.IntervalSeconds )
			return Reset();

		var continuing = this.account == account && this.session == session && this.jobId == jobId
			&& ReferenceEquals( this.salaries, salaries ) && ReferenceEquals( this.tax, tax );
		if ( continuing && now < deadline ) return false;
		// A rotation observes every session, but only its selected due session re-arms.
		if ( continuing && !consume ) return true;

		// Re-arm before returning control. Late ticks start a full interval from now.
		this.account = account;
		this.session = session;
		this.jobId = jobId;
		this.salaries = salaries;
		this.tax = tax;
		deadline = now + salaries.IntervalSeconds;
		return continuing;
	}

	/// <summary>The armed payday, for the HUD's pay timer. False while no salary is running.</summary>
	internal bool TryReadClock( out double due, out int interval )
	{
		due = deadline;
		interval = salaries?.IntervalSeconds ?? 0;
		return deadline > 0 && interval > 0;
	}

	private bool Reset()
	{
		// Preserve the high-water mark across interruptions, including clock rollback.
		account = 0;
		session = default;
		jobId = null;
		salaries = null;
		tax = null;
		deadline = 0;
		return false;
	}
}
#endif
