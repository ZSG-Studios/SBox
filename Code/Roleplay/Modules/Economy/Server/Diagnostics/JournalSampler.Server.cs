namespace DarkRPNext;

// One private reader per explicit trial. No scheduler or lifecycle subscription.
internal sealed partial class JournalSampler
{
	internal const int MaxPairs = JournalProfiler.Limit / 2;
	internal enum State { Running, Completed, Cancelled, Skipped, Failed, Missing }

	private JournalProfiler probe;
	private long account;
	private JournalProfiler.Sample[] finished = Array.Empty<JournalProfiler.Sample>();

	internal int RequestedPairs { get; }
	internal State Status { get; private set; } = State.Running;

	private JournalSampler( JournalProfiler probe, long account, int pairs )
	{
		this.probe = probe;
		this.account = account;
		RequestedPairs = pairs;
	}

	internal static JournalSampler Start( long syntheticAccount, int pairs )
	{
		if ( syntheticAccount <= 0 || pairs is < 1 or > MaxPairs ) return null;
		var probe = JournalProfiler.Start();
		return probe is null ? null : new JournalSampler( probe, syntheticAccount, pairs );
	}

	private long nextFrame = -1;
	private bool waiting;
	private bool ticking;

	// One call per consecutive host frame. Leave a quiet interval after each finish.
	internal State Tick( long frame )
	{
		if ( Status != State.Running || ticking ) return Status;
		if ( frame < 0 || (nextFrame >= 0 && frame != nextFrame) || (!waiting && frame == long.MaxValue) )
			return Stop( State.Skipped );

		ticking = true;
		try
		{
			if ( !waiting )
			{
				bool started = probe.Count % 2 == 0
					? probe.BeginIdle( frame )
					: probe.BeginLoad( frame, account );
				if ( !started ) return Stop( State.Cancelled );
			}
			else
			{
				if ( !probe.FinishFrame( frame ) ) return Stop( State.Cancelled );
				if ( probe.LastOutcome == JournalProfiler.Outcome.Failed ) return Stop( State.Failed );
				if ( probe.LastOutcome == JournalProfiler.Outcome.Missing ) return Stop( State.Missing );
				if ( probe.Count == RequestedPairs * 2 ) return Stop( State.Completed );
				if ( frame == long.MaxValue ) return Stop( State.Skipped );
			}

			waiting = !waiting;
			nextFrame = frame + 1;
			return Status;
		}
		finally { ticking = false; }
	}

	internal void Cancel() => Stop( State.Cancelled );

	private State Stop( State reason )
	{
		if ( Status != State.Running ) return Status;
		Status = reason;
		finished = probe.Snapshot();
		probe = null;
		account = 0;
		return reason;
	}
}
