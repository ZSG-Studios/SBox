namespace DarkRPNext;

/// <summary>Trusted session lookup result. A missing or disconnected session returns default.</summary>
internal readonly record struct PropertyActor( long Account, bool MayOverride = false );

/// <summary>Each request names exactly one operation. Zero is invalid.</summary>
internal enum PropertyAction { Use = 1, Lock, Grant, Sell, Transfer }

/// <summary>Keep overrides distinguishable for the eventual host audit log.</summary>
internal enum PropertyDecision { Denied, Owner, CoOwner, StaffOverride }

/// <summary>
/// Opaque, in-memory title snapshot. Reference identity distinguishes different properties
/// and successive titles, including a transfer back to a previous account.
/// </summary>
internal sealed class PropertyTitle
{
	internal long? Owner { get; }
	internal bool IsWorld { get; }

	public PropertyTitle( long? owner, bool world )
	{
		Owner = owner;
		IsWorld = world;
	}
}

/// <summary>
/// One instance per property, used by a single writer. Capture Title when a request starts
/// and supply that same snapshot when applying it. Resolve sessions from trusted current state.
/// </summary>
internal sealed class PropertyAccess
{
	private readonly Func<Guid, PropertyActor> resolve;
	private readonly HashSet<(long Account, PropertyAction Action)> grants = new();
	internal PropertyTitle Title { get; private set; }

	// A null initial owner represents protected world property. A sold property is vacant.
	internal PropertyAccess( long? owner, Func<Guid, PropertyActor> resolve )
	{
		if ( owner is <= 0 ) throw new ArgumentOutOfRangeException( nameof( owner ) );
		Title = new( owner, owner is null );
		this.resolve = resolve ?? throw new ArgumentNullException( nameof( resolve ) );
	}

	/// <summary>Copy a validated snapshot into a private working policy. Only the journal publishes changes.</summary>
	internal static PropertyAccess Restore( PropertySnapshot snapshot, Func<Guid, PropertyActor> resolve )
	{
		var policy = new PropertyAccess( snapshot.Owner, resolve )
		{
			Title = new( snapshot.Owner, snapshot.IsWorld )
		};
		foreach ( var grant in snapshot.Grants ) policy.grants.Add( (grant.Account, grant.Action) );
		return policy;
	}

	internal PropertySnapshot Capture( PropertyKey key, long revision ) =>
		new( key, revision, Title.Owner, Title.IsWorld, grants.Select( x => new PropertyGrant( x.Account, x.Action ) ) );

	/// <summary>Staff can explicitly override use or lock only. Existing rights take precedence.</summary>
	internal PropertyDecision Check( PropertyTitle expected, Guid session, PropertyAction action, bool requestOverride = false )
	{
		if ( expected != Title || expected.IsWorld || expected.Owner is null || session == Guid.Empty
			|| action is < PropertyAction.Use or > PropertyAction.Transfer ) return PropertyDecision.Denied;

		var actor = resolve( session );
		if ( actor.Account <= 0 || expected != Title ) return PropertyDecision.Denied;
		if ( actor.Account == expected.Owner ) return PropertyDecision.Owner;
		if ( action is not (PropertyAction.Use or PropertyAction.Lock) ) return PropertyDecision.Denied;
		if ( grants.Contains( (actor.Account, action) ) ) return PropertyDecision.CoOwner;
		return requestOverride && actor.MayOverride ? PropertyDecision.StaffOverride : PropertyDecision.Denied;
	}

	/// <summary>Set one co-owner right idempotently by stable account, including while offline.</summary>
	internal bool SetCoOwner( PropertyTitle expected, Guid session, long account, PropertyAction action, bool allow )
	{
		if ( account <= 0 || action is not (PropertyAction.Use or PropertyAction.Lock)
			|| Check( expected, session, PropertyAction.Grant ) != PropertyDecision.Owner || account == expected.Owner ) return false;
		if ( allow ) grants.Add( (account, action) );
		else grants.Remove( (account, action) );
		return true;
	}

	/// <summary>Apply only the title effect of a sale. No money moves here.</summary>
	internal bool Sell( PropertyTitle expected, Guid session )
	{
		if ( Check( expected, session, PropertyAction.Sell ) != PropertyDecision.Owner ) return false;
		ReplaceTitle( null );
		return true;
	}

	/// <summary>Transfer title directly to a different stable account, with no inherited grants.</summary>
	internal bool Transfer( PropertyTitle expected, Guid session, long account )
	{
		if ( account <= 0 || Check( expected, session, PropertyAction.Transfer ) != PropertyDecision.Owner
			|| account == expected.Owner ) return false;
		ReplaceTitle( account );
		return true;
	}

	private void ReplaceTitle( long? account )
	{
		Title = new( account, false );
		grants.Clear();
	}
}
