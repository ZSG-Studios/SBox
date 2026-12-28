/// <summary>Where the physics step's time goes, for a timing case: milliseconds by part, and how many builds
/// were judged, added up over the ticks it was set for.</summary>
public sealed class SafeguardCost
{
	public readonly Dictionary<string, double> Parts = new();
	DateTime last;
	// The step being timed, and the parts of the slowest one so far.
	readonly Dictionary<string, double> step = new();
	public double WorstMs;
	public string Worst = "";

	public void Start()
	{
		Close();
		last = DateTime.UtcNow;
	}

	/// <summary>Ends the last step. Call it before reading <see cref="Worst"/>.</summary>
	public void Close()
	{
		var total = 0.0;
		foreach ( var part in step ) total += part.Value;
		if ( total > WorstMs )
		{
			WorstMs = total;
			Worst = "";
			foreach ( var part in step ) Worst += $"{part.Key} {part.Value:0.000} ";
		}
		step.Clear();
	}

	public void Mark( string part )
	{
		var now = DateTime.UtcNow;
		var took = (now - last).TotalMilliseconds;
		Parts[part] = Parts.GetValueOrDefault( part ) + took;
		step[part] = step.GetValueOrDefault( part ) + took;
		last = now;
	}

	public void Count( string what, int many = 1 ) => Parts[what] = Parts.GetValueOrDefault( what ) + many;
}
