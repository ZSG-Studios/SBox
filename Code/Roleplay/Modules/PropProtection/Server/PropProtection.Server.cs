namespace DarkRPNext;

/// <summary>Scene-local ownership ledger. Network control never confers build rights.</summary>
internal sealed partial class PropProtection : GameObjectSystem<PropProtection>, Global.IConnectionEvents
{
	private readonly Dictionary<Ownable, PropPolicy> policies = new();
	private readonly Dictionary<GameObject, long> spawned = new();
	// Both ends can appear below an undo target. Pin the original attachment
	// independently of the spring, which can disappear before native cleanup.
	private readonly Dictionary<GameObject, GameObject> ropeAnchors = new();
	private readonly PropDepartures departed = new();
	internal TrustedBuilders Builders { get; }
	private RealTimeSince sinceSweep;

	public PropProtection( Scene scene ) : base( scene )
	{
		Builders = new( this );
		Listen( Stage.StartUpdate, 0, Sweep, "PropProtection.Sweep" );
	}

	public override void Dispose()
	{
		Builders.Dispose();
		base.Dispose();
	}

	internal static bool Active( Connection actor ) => Networking.IsHost && actor is not null
		&& (long)actor.SteamId > 0 && Connection.Find( actor.Id ) == actor;

	internal static bool Enabled => Networking.IsHost && RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "PropProtection" );

	// Called only after Enabled has ensured a valid settings snapshot.
	private static ShareWindow ShareSettings( double now ) =>
		new( now, RpConfig.Current.PropShareSeconds, RpConfig.Current.MaxPropRecipients );

	internal void Register( Ownable item, Connection actor )
	{
		if ( !Active( actor ) ) return;
		var id = (long)actor.SteamId;
		if ( policies.TryGetValue( item, out var existing ) )
		{
			if ( existing.Owner != id || item.Owner == actor ) return;
		}
		else policies.Add( item, new PropPolicy( id ) );
		item.Owner = actor;
	}

	internal void TrackRope( GameObject body, GameObject anchor )
	{
		ropeAnchors[body] = anchor;
		ropeAnchors[anchor] = anchor;
	}

	/// <summary>Set by BuildAccess (DrnBuildHooks.Install): called for each root the ledger attributes (adds DrnPropGuard).</summary>
	internal static Action<GameObject> Tracked { get; set; }

	// Only post-spawn objects are eligible for cleanup. A map object with an Ownable is never enough.
	internal void TrackSpawn( GameObject root, Connection actor )
	{
		if ( !Active( actor ) || !root.IsValid() || root.Scene != Scene || Protected( root ) ) return;
		var item = root.GetComponent<Ownable>( true );
		if ( !item.IsValid() ) item = Ownable.Set( root, actor );
		Register( item, actor );
		if ( !policies.TryGetValue( item, out var policy ) || policy.Owner != (long)actor.SteamId ) return;
		Tracked?.Invoke( root );
		CountRoot( root );
		foreach ( var go in root.GetAllObjects( false ) )
		{
			if ( Protected( go ) ) continue;
			var child = go.GetComponent<Ownable>( true );
			if ( child.IsValid() ) Register( child, actor );
			spawned.TryAdd( go, policy.Owner );
		}
	}

	private static bool Protected( GameObject go ) => go.Tags.Has( "world" ) || go.Tags.Has( "player" )
		|| go.GetComponent<Player>( true ).IsValid() || go.GetComponent<Terrain>( true ).IsValid();

	// Serialized owner fields do not establish authority. Only this scene's host ledger does.
	internal bool CanAttributePaste( GameObject go, long account )
	{
		if ( go.Scene != Scene || Protected( go ) || spawned.ContainsKey( go ) ) return false;
		var item = go.GetComponent<Ownable>( true );
		return !item.IsValid() || !policies.TryGetValue( item, out var policy )
			|| (policy.Owner == account && !policy.Paid);
	}

	// Automation runs without a player RPC. Network control and serialized owner
	// fields alone cannot select an account to charge.
	internal Connection AutomationOwner( GameObject source )
	{
		if ( !Networking.IsHost || !source.IsValid() || source.IsDestroyed || source.Scene != Scene
			|| !spawned.TryGetValue( source, out var account ) || departed.Offline( account ) ) return null;

		var item = source.GetComponentInParent<Ownable>( true );
		if ( !item.IsValid() || !policies.TryGetValue( item, out var policy ) || policy.Owner != account ) return null;
		var actor = item.Owner;
		return Active( actor ) && (long)actor.SteamId == account ? actor : null;
	}

	/// <summary>Every live object this scene's ledger attributes to a player (spawned roots and their parts).</summary>
	internal IEnumerable<GameObject> TrackedObjects() => spawned.Keys.Where( go => go.IsValid() && !go.IsDestroyed ).ToArray();

	/// <summary>The account that owns <paramref name="go"/> in the ledger (its Ownable's policy), or null when untracked.</summary>
	internal long? OwnerAccount( GameObject go ) => go.IsValid() ? Policy( go )?.Owner : null;

	/// <summary>True when the ledger records <paramref name="go"/>'s owner policy as bought or handed over (never undone by its creator).</summary>
	internal bool IsPaid( GameObject go ) => go.IsValid() && Policy( go ) is { Paid: true };

	internal bool AttributedTo( GameObject go, long account ) =>
		spawned.TryGetValue( go, out var creator ) && creator == account
		&& Policy( go ) is { Paid: false } policy && policy.Owner == account;

	private PropPolicy Policy( GameObject go )
	{
		var item = go.GetComponentInParent<Ownable>( true );
		return item.IsValid() && policies.TryGetValue( item, out var policy ) ? policy : null;
	}

	internal bool Can( Connection actor, GameObject target, PropAction action )
	{
		if ( !Active( actor ) || !Enabled || !target.IsValid() || target.Scene != Scene
			|| action is < PropAction.Edit or > PropAction.Duplicate ) return false;

		var window = ShareSettings( RealTime.NowDouble );
		var admin = Permissions.Has( actor, Permissions.Admin );
		var id = (long)actor.SteamId;
		bool Allowed( GameObject go )
		{
			if ( Protected( go ) ) return false;
			var policy = Policy( go );
			if ( policy is null ) return false;
			if ( admin && !policy.Paid )
			{
				if ( policy.Owner != id ) AdminOverride?.Invoke( actor, go.Root ?? go, action, policy.Owner );
				return true;
			}
			if ( departed.Offline( id ) || departed.Offline( policy.Owner ) ) return false;
			return policy.Can( id, action, window ) || GrantAllows( policy, id, action ) || BusinessAllows( policy, actor, go, action );
		}

		if ( !target.Root.IsValid() || !Allowed( target.Root ) ) return false;
		for ( var parent = target.Parent; parent.IsValid() && parent != Scene; parent = parent.Parent )
			if ( !Allowed( parent ) ) return false;

		return action == PropAction.Delete
			? CanRemoveTree( target, Allowed )
			: target.GetAllObjects( false ).All( Allowed );
	}

	// ConstraintCleanup.OnDestroy can delete an object outside the requested
	// subtree. Check the entire cascade once, including disabled children.
	private bool CanRemoveTree( GameObject target, Func<GameObject, bool> allowed )
	{
		foreach ( var go in RemovalTargets( [target] ) )
		{
			if ( !go.IsValid() || go.IsDestroyed || go.Scene != Scene || !allowed( go ) ) return false;
			if ( !ropeAnchors.TryGetValue( go, out var expected ) ) continue;
			if ( !spawned.TryGetValue( go, out var owner )
				|| go.GetAllObjects( false ).Any( member => !EligibleMember( member, owner ) ) ) return false;
			foreach ( var cleanup in go.Components.GetAll().OfType<ConstraintCleanup>() )
				if ( cleanup.Attachment.IsValid() && (go == expected || cleanup.Attachment != expected) ) return false;
		}
		return true;
	}

	private static IEnumerable<GameObject> RemovalTargets( IEnumerable<GameObject> roots )
	{
		var pending = new Stack<GameObject>( roots );
		var seen = new HashSet<GameObject>();
		while ( pending.TryPop( out var go ) )
		{
			if ( !seen.Add( go ) ) continue;
			yield return go;
			if ( !go.IsValid() ) continue;
			foreach ( var child in go.Children ) pending.Push( child );
			foreach ( var component in go.Components.GetAll() )
				if ( component is ConstraintCleanup cleanup && cleanup.Attachment.IsValid() )
					pending.Push( cleanup.Attachment );
		}
	}

	internal bool SetGrant( Connection actor, GameObject target, Connection recipient, PropAction action, bool allow )
		=> ChangeGrant( actor, target, recipient, action, allow ).Succeeded;

	private ShareReply ChangeGrant( Connection actor, GameObject target, Connection recipient, PropAction action, bool allow, PropPolicy expected = null )
	{
		if ( !Enabled || !Active( actor ) || departed.Offline( (long)actor.SteamId )
			|| !target.IsValid() || target.IsDestroyed || target.Scene != Scene || target.FindPlayer().IsValid() ) return default;
		if ( !Active( recipient ) || departed.Offline( (long)recipient.SteamId ) ) return new( ShareResult.Offline );
		if ( allow && !Can( actor, target, action ) ) return default;
		var window = ShareSettings( RealTime.NowDouble );
		var policy = Policy( target );
		if ( expected is not null && (policy != expected || InspectedPolicy( actor, target ) != expected) ) return default;
		var result = policy?.SetGrant( (long)actor.SteamId, (long)recipient.SteamId, action, allow, window );
		return new( result ?? ShareResult.Denied, action, window );
	}


	internal bool MarkPaid( GameObject target )
	{
		if ( !Networking.IsHost || !RpConfig.EnsureLoaded() || Policy( target ) is not { } policy ) return false;
		Builders.InvalidateCheck();
		policy.MarkPaid();
		CountsChanged();
		return true;
	}

	void Global.IConnectionEvents.OnPlayerJoined( PlayerData data )
	{
		var actor = data.Network.Owner;
		if ( !Active( actor ) ) return;
		var id = (long)actor.SteamId;
		if ( departed.Offline( id ) ) RestoreBuilds( id );
		departed.Join( id );
		foreach ( var (item, policy) in policies )
			if ( item.IsValid() && policy.Owner == id ) item.Owner = actor;
	}

	void Global.IConnectionEvents.OnPlayerLeft( PlayerData data )
	{
		if ( !Networking.IsHost || data.Network.Owner is not { } actor ) return;
		Builders.Disconnect( actor );
		if ( !RpConfig.EnsureLoaded() ) return;
		var id = (long)actor.SteamId;
		if ( id <= 0 || departed.Offline( id ) || Connection.All.Any( c => c != actor && (long)c.SteamId == id ) ) return;
		var grace = RpConfig.Current.DisconnectGraceSeconds;
		departed.Leave( id, RealTime.NowDouble, grace );
		if ( grace > 0 && Enabled ) FreezeBuilds( id );
	}

	private void Sweep()
	{
		if ( !Networking.IsHost ) return;
		if ( frozen.Count > 0 ) ObserveFrozen();
		if ( sinceSweep < 1 ) return;
		sinceSweep = 0;
		foreach ( var item in policies.Keys.Where( item => !item.IsValid() ).ToArray() ) policies.Remove( item );
		foreach ( var go in spawned.Keys.Where( go => !go.IsValid() ).ToArray() ) spawned.Remove( go );
		foreach ( var go in ropeAnchors.Keys.Where( go => !go.IsValid() ).ToArray() ) ropeAnchors.Remove( go );
		departed.ForgetUnused( policies.Values.Select( p => p.Owner ).ToHashSet() );
		Recount( false );
		if ( !Enabled ) return;

		var now = RealTime.NowDouble;
		var window = ShareSettings( now );
		var due = new HashSet<long>();
		foreach ( var policy in policies.Values )
		{
			policy.RefreshShares( window );
			if ( !policy.Paid && departed.Due( policy.Owner, now ) ) due.Add( policy.Owner );
		}
		if ( due.Count == 0 ) return;
		foreach ( var connection in Connection.All ) due.Remove( (long)connection.SteamId );
		if ( due.Count == 0 ) return;

		// Rebuild after grace. A new link, occupant or paid child can veto cleanup.
		foreach ( var (root, owner) in EligibleBuilds( due.Contains ) )
			if ( departed.Due( owner, now ) && EligibleRoot( root, owner ) )
				root.Destroy();
	}
}
