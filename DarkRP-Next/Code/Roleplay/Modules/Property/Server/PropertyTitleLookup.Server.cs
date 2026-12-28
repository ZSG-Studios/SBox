#if SERVER
namespace DarkRPNext;

/// <summary>Only Found supplies a title. Authorization is a separate decision.</summary>
internal enum PropertyLookupStatus { Unavailable, Unbound, MissingTitle, Found }

/// <summary>Server-only observation for one exact marker. Never send it to a client or reuse it as permission.</summary>
internal readonly record struct PropertyDoorTitle( GameObject Target, PropertyDoorBinding Door, PropertySnapshot Title )
{
	internal int? Price { get; init; }
}

/// <summary>Host access to recovered titles for one dedicated gameplay scene.</summary>
internal sealed partial class PropertyTitleLookup : GameObjectSystem<PropertyTitleLookup>, ISceneStartup
{
	private readonly PropertyJournal journal = new LocalPropertyJournal( ResolveActor );
	private readonly PropertySharingConfig sharing = new();
	private bool sharingReady;
	private bool initialized;
	private bool disposed;

	private sealed record AccessGate( Func<PropertyKey, bool> Allows );
	private AccessGate accessGate;
	private bool checkingAccess;

	/// <summary>Host composition only. Return true only for cleared keys. The predicate must
	/// be read-only and may run more than once. Rebinding invalidates in-flight decisions.</summary>
	internal bool BindAccessGate( Func<PropertyKey, bool> canAccess )
	{
		if ( disposed || canAccess is null ) return false;
		accessGate = new AccessGate( canAccess );
		return true;
	}

	private bool AllowsAccess( AccessGate gate, PropertyKey key )
	{
		if ( disposed || checkingAccess || !ReferenceEquals( gate, accessGate ) ) return false;
		if ( gate is null ) return true;

		checkingAccess = true;
		try
		{
			return gate.Allows( key ) && ReferenceEquals( gate, accessGate )
				&& Live && ReferenceEquals( Get( Scene ), this );
		}
		catch ( Exception ) { return false; }
		finally { checkingAccess = false; }
	}

	public PropertyTitleLookup( Scene scene ) : base( scene ) { }

	private bool Live => initialized && !disposed && Application.IsDedicatedServer && Networking.IsHost
		&& !Game.IsOnMenu && Scene.IsValid() && !Scene.IsDestroyed && Game.ActiveScene == Scene;

	void ISceneStartup.OnHostInitialize()
	{
		initialized = !disposed && Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu;
		if ( !initialized ) return;

		// A bad sharing file blocks new grants only. Existing rights and revocations
		// still need the recovered journal, even when configuration is unavailable.
		sharingReady = sharing.TryReload( out _ );
		Recover();
	}

	internal bool CanGrant( PropertyAction right ) =>
		Live && sharingReady && ReferenceEquals( Get( Scene ), this ) && (right switch
		{
			PropertyAction.Use => sharing.AllowUseGrants,
			PropertyAction.Lock => sharing.AllowLockGrants,
			_ => false
		});

	// Recovery does not depend on the order of map settings and binding startup callbacks.
	private bool Recover()
	{
		ReleaseVacancies();
		try
		{
			journal.Recover();
			return true;
		}
		catch ( Exception error )
		{
			Log.Warning( $"Property titles unavailable. Recovery failed. {error.Message}" );
			return false;
		}
	}

	/// <summary>Explicit recovery after a storage outage. No lookup retries I/O or provisions a missing title.</summary>
	internal bool TryRecover() => Live && Recover();

	private static PropertyActor ResolveActor( Guid session )
	{
		if ( !Networking.IsHost || session == Guid.Empty || Connection.Find( session ) is not { } actor
			|| actor.Id != session || (long)actor.SteamId <= 0 ) return default;
		return new PropertyActor( (long)actor.SteamId, Permissions.Has( actor, Permissions.Admin ) );
	}

	private bool Available => Live && journal.Ready && RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Property" );

	/// <summary>Resolve the actual scene object. Missing records remain absent regardless of price.</summary>
	internal PropertyLookupStatus Lookup( GameObject target, out PropertyDoorTitle result )
	{
		result = default;
		if ( !Available || PropertyBindings.Get( Scene ) is not { } bindings ) return PropertyLookupStatus.Unavailable;
		if ( !target.IsValid() || target.IsDestroyed || target.Scene != Scene
			|| !bindings.TryResolve( target, out var door, out var price ) || door.Group is null
			|| string.IsNullOrEmpty( door.DoorKey ) ) return PropertyLookupStatus.Unbound;

		var key = new PropertyKey( door.Group.MapId, door.Group.GroupId );
		if ( !key.Valid ) return PropertyLookupStatus.Unbound;
		if ( journal.Find( key ) is not { } title ) return PropertyLookupStatus.MissingTitle;

		result = new( target, door, title ) { Price = price };
		return PropertyLookupStatus.Found;
	}

	/// <summary>
	/// Call immediately before acting. A title replay or a replaced binding invalidates the observation,
	/// even if a refreshed door still has the same public identifiers.
	/// </summary>
	internal PropertyDecision Check( Connection actor, GameObject target, PropertyDoorTitle expected,
		PropertyAction action, bool requestOverride = false )
	{
		if ( actor is null || !IsCurrent( target, expected ) || Connection.Find( actor.Id ) != actor )
			return PropertyDecision.Denied;

		var gate = accessGate;
		var session = actor.Id;
		long? account = actor.SteamId;
		var settings = RpConfig.Current;
		bool Authorized() => AllowsAccess( gate, expected.Title.Key )
			&& ReferenceEquals( settings, RpConfig.Current ) && IsCurrent( target, expected )
			&& actor.Id == session && account is > 0 && (long?)actor.SteamId == account
			&& ReferenceEquals( Connection.Find( session ), actor ) && Connection.All.Contains( actor );

		if ( gate is not null && !Authorized() ) return PropertyDecision.Denied;
		var decision = journal.Check( expected.Title, session, action, requestOverride );
		if ( decision == PropertyDecision.Denied || !ReferenceEquals( gate, accessGate ) ) return PropertyDecision.Denied;
		return gate is null || Authorized() ? decision : PropertyDecision.Denied;
	}

	private bool IsCurrent( GameObject target, PropertyDoorTitle expected, bool checkPrice = false ) =>
		ReferenceEquals( expected.Target, target ) && expected.Title is not null
		&& Lookup( target, out var current ) == PropertyLookupStatus.Found
		&& current.Door.DoorKey == expected.Door.DoorKey
		&& ReferenceEquals( current.Door.Group, expected.Door.Group )
		&& current.Title == expected.Title && (!checkPrice || current.Price == expected.Price);

	/// <summary>
	/// Set one use or lock right by stable account on the observed title. Only its current owner
	/// may change grants. Fetch a fresh observation after a successful change.
	/// </summary>
	internal bool SetCoOwner( Connection actor, GameObject target, PropertyDoorTitle expected,
		long account, PropertyAction action, bool allow )
	{
		if ( actor is null || account <= 0 || action is not (PropertyAction.Use or PropertyAction.Lock) ) return false;
		var session = actor.Id;
		var owner = (long)actor.SteamId;
		if ( session == Guid.Empty || owner <= 0 || owner == account || expected.Title?.Owner != owner ) return false;

		// The journal rechecks Grant through the policy. While it holds its writer guard, use
		// only the read-only binding lookup here. A recipient account needs no live session.
		var gate = accessGate;
		var settings = RpConfig.Current;
		bool StillOwner() => (!allow || CanGrant( action ))
			&& IsCurrent( target, expected ) && AllowsAccess( gate, expected.Title.Key )
			&& (gate is null || (ReferenceEquals( settings, RpConfig.Current ) && IsCurrent( target, expected )))
			&& RpConfig.Current.Enabled( "Characters" )
			&& ReferenceEquals( Connection.Find( session ), actor ) && Connection.All.Contains( actor )
			&& actor.Id == session && (long?)actor.SteamId == owner;

		if ( !StillOwner() ) return false;
		try
		{
			return journal.SetCoOwner( expected.Title, session, account, action, allow, StillOwner );
		}
		catch ( Exception error ) when ( !journal.Ready )
		{
			Log.Warning( $"Property grant write unconfirmed. Recover titles before retrying. {error.Message}" );
			return false;
		}
	}

	public override void Dispose()
	{
		disposed = true;
		accessGate = null;
		ReleaseVacancies();
		base.Dispose();
	}
}
#endif
