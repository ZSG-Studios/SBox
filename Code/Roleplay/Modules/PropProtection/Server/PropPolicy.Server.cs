namespace DarkRPNext;

/// <summary>One instance per spawned object. No grants or payment state are copied into a paste.</summary>
internal sealed class PropPolicy( long owner )
{
	internal long Owner { get; } = owner;
	internal bool Paid { get; private set; }
	private PropShares shares;

	internal bool Can( long actor, PropAction action, ShareWindow window )
	{
		if ( actor <= 0 || Owner <= 0 || action is < PropAction.Edit or > PropAction.Duplicate ) return false;
		if ( Paid && action is PropAction.Delete or PropAction.Duplicate ) return false;
		return actor == Owner || shares?.Allows( actor, action, window ) == true;
	}

	internal ShareResult SetGrant( long actor, long recipient, PropAction action, bool allow, ShareWindow window )
	{
		if ( Paid || actor != Owner ) return ShareResult.Denied;
		return (shares ??= new PropShares( Owner )).Set( actor, recipient, action, allow, window );
	}

	internal void RefreshShares( ShareWindow window ) => shares?.Refresh( window );
	internal bool Shared => shares?.Any == true;

	internal void RevokeAll( long actor )
	{
		if ( actor == Owner ) shares?.Clear();
	}

	internal void MarkPaid()
	{
		Paid = true;
		shares = null;
	}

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
