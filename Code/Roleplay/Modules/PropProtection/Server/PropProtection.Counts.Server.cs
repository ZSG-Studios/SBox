namespace DarkRPNext;

/// <summary>
/// DarkRP Next's own per-account prop count (Plan.md "reserve batch limits, release on failure and reconcile on removal").
/// Sandbox's native count is per connection and resets on reconnect, so a player rejoining inside the disconnect grace
/// would get their old build back plus a fresh allowance. This one is keyed by account and counts each tracked, unbought
/// root under its current owner (reassignment moves it). A placement or paste reserves its roots up front
/// (<see cref="ReserveRoots"/>, through BuildingModels.Reserve); settlement or disposal releases the reservation, so a
/// failed paste never leaves a count behind. Every removal path (delete, undo, cleanup, disconnect grace, damage) destroys
/// the root, and the cached counts are rebuilt from the live ledger whenever it changes and every 10 s as a safety net.
/// </summary>
internal sealed partial class PropProtection
{
	private readonly HashSet<GameObject> countedRoots = new();
	private readonly Dictionary<long, int> reservedRoots = new();
	private Dictionary<long, int> rootCounts = new();
	private bool countsDirty = true;
	private RealTimeSince sinceRecount;

	/// <summary>Host: the roots this account has live in the ledger, not counting pending reservations.</summary>
	internal int LiveRoots( long account )
	{
		Recount( false );
		return rootCounts.TryGetValue( account, out var count ) ? count : 0;
	}

	/// <summary>Host: live roots plus roots reserved by placements or pastes still in progress.</summary>
	internal int CountedRoots( long account ) =>
		LiveRoots( account ) + (reservedRoots.TryGetValue( account, out var held ) ? held : 0);

	/// <summary>
	/// Host: reserves <paramref name="roots"/> against the operator's <c>MaxProps</c> while PropProtection is on. Null when
	/// it would exceed the cap. The host and inactive actors get an empty claim (never limited here).
	/// </summary>
	internal RootClaim ReserveRoots( Connection actor, int roots )
	{
		if ( roots <= 0 || actor is null || actor.IsHost || !Active( actor ) || !Enabled ) return new RootClaim( null, 0, 0 );
		var account = (long)actor.SteamId;
		var cap = RpConfig.Current.MaxProps;
		if ( cap >= 0 && CountedRoots( account ) + roots > cap ) return null;
		reservedRoots[account] = (reservedRoots.TryGetValue( account, out var held ) ? held : 0) + roots;
		return new RootClaim( this, account, roots );
	}

	private void ReleaseRoots( long account, int roots )
	{
		if ( !reservedRoots.TryGetValue( account, out var held ) ) return;
		held -= roots;
		if ( held > 0 ) reservedRoots[account] = held;
		else reservedRoots.Remove( account );
	}

	/// <summary>A pending reservation. Released exactly once, on settlement or disposal.</summary>
	internal sealed class RootClaim( PropProtection owner, long account, int roots ) : IDisposable
	{
		private bool released = owner is null;
		internal void Release()
		{
			if ( released ) return;
			released = true;
			owner.ReleaseRoots( account, roots );
		}
		public void Dispose() => Release();
	}

	// Called from TrackSpawn for each tracked root, and from DrnPropGuard when a guarded root is destroyed.
	private void CountRoot( GameObject root )
	{
		if ( countedRoots.Add( root ) ) countsDirty = true;
	}

	/// <summary>Host: a tracked root is going away (DrnPropGuard.OnDestroy). Any removal path ends here or in the sweep.</summary>
	internal void RootGone( GameObject root )
	{
		if ( root is not null && countedRoots.Remove( root ) ) countsDirty = true;
	}

	/// <summary>Host: the ledger changed owners or paid state (reassign, purchase); rebuild counts on next read.</summary>
	internal void CountsChanged() => countsDirty = true;

	/// <summary>Rebuilds every account's count from the live ledger. Returns how many accounts' cached counts were wrong.</summary>
	internal int Recount( bool force )
	{
		if ( !force && !countsDirty && sinceRecount < 10 ) return 0;
		countedRoots.RemoveWhere( go => !go.IsValid() || go.IsDestroyed );
		var fresh = new Dictionary<long, int>();
		foreach ( var root in countedRoots )
		{
			if ( Policy( root ) is not { Paid: false } policy ) continue;
			fresh[policy.Owner] = (fresh.TryGetValue( policy.Owner, out var n ) ? n : 0) + 1;
		}
		var drift = countsDirty ? 0 : fresh.Count( x => !rootCounts.TryGetValue( x.Key, out var old ) || old != x.Value )
			+ rootCounts.Count( x => !fresh.ContainsKey( x.Key ) );
		if ( drift > 0 ) Log.Warning( $"Protection: prop counts drifted for {drift} account(s); rebuilt from the ledger" );
		rootCounts = fresh;
		countsDirty = false;
		sinceRecount = 0;
		return drift;
	}
}
