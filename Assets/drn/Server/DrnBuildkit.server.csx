/// <summary>One host binding per live DarkRP scene. Never construct a new ledger during a permission check.</summary>
public sealed class DrnBuildkit : GameObjectSystem
{
	System.IDisposable startup;
	SafeguardHost ledger;

	public DrnBuildkit( Scene scene ) : base( scene )
	{
		startup = scene.AddHook( GameObjectSystem.Stage.StartUpdate, -90, Begin, "DarkRP", "Buildkit" );
	}

	void Begin()
	{
		if ( !Networking.IsHost || Scene != Game.ActiveScene || Scene.IsEditor || Scene.IsDestroyed ) return;
		ledger = SafeguardHost.For( Scene );
		if ( !Ready() ) return;
		ledger.Install( null, ( caller, target, action ) => Ready() &&
			(action == (int)SafeguardAction.AxisLocks || action == (int)SafeguardAction.Collisions) &&
			DrnSafeguardBridge.GroupAllows( ledger.Owner( target ), caller, target ), null );
		System.Func<Connection, GameObject, bool, bool> check = ( caller, target, duplicate ) =>
			Ready() && ledger.AllowsExisting( caller, target, duplicate ? SafeguardAction.Duplicate : SafeguardAction.Edit ) && Ready();
		AlignBuildGuard.Install( check );
		BlueprintBuildGuard.Install( check );
		CircuitBuildGuard.Install( check );
		StackBuildGuard.Install( check );
		AccessDoorBridge.Install( root => CircuitDoorExtension.Resolve( root ),
			( root, electronic ) => CircuitDoorExtension.Locked( root, electronic ),
			( root, actor, electronic ) => Ready() && CircuitDoorExtension.Allowed( root, actor, electronic ),
			( root, actor, electronic ) => Ready() && CircuitDoorExtension.Unlock( root, actor, electronic ),
			root => CircuitDoorExtension.Stamp( root ) );
		DrnSafeguardBridge.Bind( Scene, Handle, CollisionStarted );
		startup.Dispose();
		startup = null;
	}

	void CollisionStarted( GameObject root )
	{
		if ( Ready() && root.IsValid() && root.Scene == Scene ) root.GetComponent<SafeguardPropSafety>( true )?.RecordCollision();
	}

	bool Ready() => Networking.IsHost && ledger.IsValid() && ledger.Active && !ledger.GameObject.IsDestroyed &&
		ledger.Scene == Scene && Scene == Game.ActiveScene && !Scene.IsDestroyed;

	bool Handle( DrnSafeguardRequest request )
	{
		if ( !Ready() ) return false;
		if ( request.Operation == "ready" ) return true;
		if ( request.Operation == "configure" )
		{
			ledger.Seconds = request.Seconds;
			ledger.ApplyLimit( request.Limit );
			return true;
		}
		var actor = request.Caller;
		var target = request.Target;
		if ( !SafeguardGrants.Online( actor ) ) return false;
		if ( request.Operation == "change" && request.Key == "clear" ) return ClearScope( actor, target );
		if ( request.Key != "axis" && request.Key != "collisions" ) return false;
		var action = request.Key == "axis" ? SafeguardAction.AxisLocks : SafeguardAction.Collisions;
		if ( request.Operation == "can" ) return ledger.Can( actor, target, action );
		if ( request.Operation != "change" || !SafeguardGrants.Online( request.Recipient ) ) return false;
		if ( target == null ) return ledger.Trust( actor, request.Recipient, action, request.Allow );
		return ledger.SetGrant( actor, target, request.Recipient, action, request.Allow );
	}

	// RevokeAll clears BOTH scopes. Use the addon's live grant snapshot for a scoped clear.
	bool ClearScope( Connection actor, GameObject target )
	{
		if ( target != null && !ledger.ShareTarget( actor, target ).IsValid() ) return false;
		var rows = new List<string>();
		ledger.AppendGrants( actor, target, rows );
		var changed = false;
		var scope = target == null ? "trust" : "prop";
		foreach ( var row in rows )
		{
			var fields = row.Split( '.' );
			if ( fields.Length != 3 || fields[0] != scope || !Guid.TryParse( fields[1], out var id ) ) continue;
			var peer = Connection.Find( id );
			if ( !SafeguardGrants.Online( peer ) || peer.Id != id ) continue;
			if ( !fields[2].StartsWith( "locks=" ) && !fields[2].StartsWith( "collisions=" ) ) continue;
			var action = fields[2].StartsWith( "locks=" ) ? SafeguardAction.AxisLocks : SafeguardAction.Collisions;
			if ( target == null ) changed |= ledger.Trust( actor, peer, action, false );
			else changed |= ledger.SetGrant( actor, target, peer, action, false );
		}
		return changed;
	}
}
