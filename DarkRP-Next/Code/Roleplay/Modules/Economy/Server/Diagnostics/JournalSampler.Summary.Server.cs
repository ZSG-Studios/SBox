namespace DarkRPNext;

internal sealed partial class JournalSampler
{
	internal readonly record struct Distribution( double Median, double P95, double Maximum );
	internal sealed record Group( int Pairs, long TotalReads, Distribution LoadMs,
		Distribution IdleFrameMs, Distribution ReadFrameMs, Distribution FrameDeltaMs );
	internal sealed record Summary( State Status, int Requested, int Paired, int Failed, int Missing,
		int Skipped, int Cancelled, Group First, Group Repeats );

	// Aggregate only after stopping. A trailing idle or unsuccessful load never enters a group.
	internal Summary Summarize()
	{
		if ( Status == State.Running ) return null;
		int paired = finished.Length / 2;
		if ( Status is State.Failed or State.Missing ) paired--;
		return new( Status, RequestedPairs, paired,
			Status == State.Failed ? 1 : 0, Status == State.Missing ? 1 : 0,
			Status == State.Skipped ? 1 : 0, Status == State.Cancelled ? 1 : 0,
			Aggregate( 0, Math.Min( 1, paired ) ), Aggregate( 1, paired - 1 ) );
	}

	private Group Aggregate( int first, int count )
	{
		if ( count <= 0 ) return null;
		long reads = 0;
		var load = new double[count];
		var idle = new double[count];
		var read = new double[count];
		var delta = new double[count];
		for ( int i = 0; i < count; i++ )
		{
			int index = (first + i) * 2;
			var sample = finished[index + 1];
			reads += sample.Reads;
			load[i] = sample.ElapsedMs;
			idle[i] = finished[index].FrameIntervalMs;
			read[i] = sample.FrameIntervalMs;
			delta[i] = read[i] - idle[i];
		}
		return new( count, reads, Describe( load ), Describe( idle ), Describe( read ), Describe( delta ) );
	}

	private static Distribution Describe( double[] values )
	{
		Array.Sort( values );
		int n = values.Length;
		double median = (values[(n - 1) / 2] + values[n / 2]) / 2;
		return new( median, values[(95 * n - 1) / 100], values[n - 1] );
	}
}
