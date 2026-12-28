namespace DarkRPNext;

internal sealed partial class JournalProfiler
{
	internal const int Limit = 128;
	internal readonly record struct Sample( Outcome Result, long Reads, double ElapsedMs, double FrameIntervalMs );

	private readonly Sample[] samples = new Sample[Limit];
	private Sample pending;
	private long pendingFrame;
	private TimeSpan frameStart;
	private bool measuring;
	private bool waiting;

	internal int Count { get; private set; }
	internal Outcome? LastOutcome => Count == 0 ? null : samples[Count - 1].Result;
	internal Sample[] Snapshot() => samples.Take( Count ).ToArray();

	// Call at the same phase each frame. A skipped callback invalidates the interval.
	internal bool BeginLoad( long frame, long account ) => account > 0 && Begin( frame, account );
	internal bool BeginIdle( long frame ) => Begin( frame, 0 );

	private bool Begin( long frame, long account )
	{
		if ( !OnHost || measuring || waiting || Count >= Limit || frame < 0 || frame == long.MaxValue )
			return false;

		measuring = true;
		try
		{
			frameStart = clock.Elapsed;
			pendingFrame = frame;
			if ( account == 0 )
				pending = new( Outcome.Idle, 0, 0, 0 );
			else
			{
				var result = Measure( account, out var reads, out var elapsedMs );
				pending = new( result, reads, elapsedMs, 0 );
			}
			waiting = true;
			return true;
		}
		finally { measuring = false; }
	}

	internal bool FinishFrame( long frame )
	{
		if ( !waiting || measuring ) return false;
		if ( !OnHost || frame > pendingFrame + 1 )
		{
			waiting = false;
			return false;
		}
		if ( frame != pendingFrame + 1 ) return false;

		var interval = (clock.Elapsed - frameStart).TotalMilliseconds;
		samples[Count++] = pending with { FrameIntervalMs = interval };
		waiting = false;
		return true;
	}
}
