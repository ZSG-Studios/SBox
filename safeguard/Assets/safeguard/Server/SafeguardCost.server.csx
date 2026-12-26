/// <summary>Where the physics step's time goes, for a timing case: milliseconds by part, and how many builds
/// were judged, added up over the ticks it was set for.</summary>
public sealed class SafeguardCost
{
	public readonly Dictionary<string, double> Parts = new();
	DateTime last;

	public void Start() => last = DateTime.UtcNow;

	public void Mark( string part )
	{
		var now = DateTime.UtcNow;
		Parts[part] = Parts.GetValueOrDefault( part ) + (now - last).TotalMilliseconds;
		last = now;
	}

	public void Count( string what ) => Parts[what] = Parts.GetValueOrDefault( what ) + 1;
}
