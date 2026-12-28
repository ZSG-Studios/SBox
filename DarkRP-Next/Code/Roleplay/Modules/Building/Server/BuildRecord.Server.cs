namespace DarkRPNext;

/// <summary>Creation and payment records stay local to the original build.</summary>
internal sealed class BuildRecord( long owner )
{
	internal long Owner { get; } = owner;
	internal bool Paid { get; private set; }
	internal void MarkPaid() => Paid = true;

	internal static bool Fits( int used, int added, int max ) =>
		used >= 0 && added >= 0 && used <= max && added <= max - used;
}

/// <summary>Repeated leave notifications never extend a pending deadline.</summary>
internal sealed class PropDepartures
{
	private readonly Dictionary<long, double> deadlines = new();
	internal void Leave( long id, double now, int grace ) => deadlines.TryAdd( id, now + grace );
	internal void Join( long id ) => deadlines.Remove( id );
	internal bool Offline( long id ) => deadlines.ContainsKey( id );
	internal bool Due( long id, double now ) => deadlines.TryGetValue( id, out var at ) && now >= at;
	internal void ForgetUnused( HashSet<long> owners )
	{
		foreach ( var id in deadlines.Keys.Where( id => !owners.Contains( id ) ).ToArray() )
			deadlines.Remove( id );
	}
}
