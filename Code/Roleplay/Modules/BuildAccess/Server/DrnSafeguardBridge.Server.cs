using DarkRPNext;

/// <summary>Scene-local adapter. The addon owns the ledger, expiry, physics and ghosting.</summary>
public sealed class DrnSafeguardBridge : GameObjectSystem<DrnSafeguardBridge>, IOwnableAccessEvents
{
	private Func<DrnSafeguardRequest, bool> invoke;
	private Action<GameObject> reportCollision;
	private Ownable pending;
	private Connection viewer;
	private RpSettings applied;

	public DrnSafeguardBridge( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, -80, Configure, "DarkRP Safeguard settings" );
	}

	public static void Bind( Scene scene, Func<DrnSafeguardRequest, bool> handler, Action<GameObject> collision )
	{
		if ( !Networking.IsHost || scene != Game.ActiveScene || !scene.IsValid() || scene.IsDestroyed ) return;
		var bridge = Get( scene );
		if ( bridge == null ) return;
		bridge.invoke = handler;
		bridge.reportCollision = collision;
		bridge.applied = null;
		bridge.Configure();
	}

	// Safeguard consults this only after its owner, paid-build and explicit-grant checks.
	public static bool GroupAllows( Connection owner, Connection actor, GameObject target )
	{
		if ( !BuildLedger.Enabled || !DrnBuildAccess.BuildingEnabled() || !BuildLedger.Active( owner ) ||
			!BuildLedger.Active( actor ) || actor == owner || !target.IsValid() || target.IsDestroyed ||
			target.Scene != Game.ActiveScene || DrnCityLock.IsCity( target.Root ) ||
			BuildLedger.Get( target.Scene )?.IsPaid( target.Root ) != false ) return false;
		if ( GameManager.Current is not { } game || game.Scene != target.Scene ) return false;
		return DrnParties.Allows( owner.SteamId.Value, actor.SteamId.Value, DrnPartyPermission.Tool )
			|| game.BusinessInteriorAllows( owner.SteamId.Value, actor, target.WorldPosition );
	}

	internal static void CollisionStarted( GameObject root )
	{
		if ( root.Scene != Game.ActiveScene || Get( root.Scene ) is not { } bridge || bridge.reportCollision == null ) return;
		try { bridge.reportCollision( root ); }
		catch ( Exception e )
		{
			bridge.reportCollision = null;
			Log.Warning( e, "Safeguard collision reporting stopped for this scene." );
		}
	}

	private void Configure()
	{
		if ( invoke == null || Scene != Game.ActiveScene || !Networking.IsHost || !RpConfig.EnsureLoaded() ) return;
		var settings = RpConfig.Current;
		if ( settings == null || ReferenceEquals( settings, applied ) ) return;
		if ( Call( new() { Operation = "configure", Seconds = settings.PropShareSeconds,
			Limit = settings.Enabled( "Building" ) && settings.Enabled( "PropProtection" ) && settings.Enabled( "Characters" )
				? settings.MaxPropRecipients : 0 } ) ) applied = settings;
	}

	private bool Call( DrnSafeguardRequest request )
	{
		if ( !Networking.IsHost || Scene != Game.ActiveScene || Scene.IsDestroyed || invoke == null ) return false;
		try { return invoke( request ); }
		catch ( Exception e )
		{
			invoke = null;
			Log.Warning( e, "Safeguard binding failed. Sharing disabled for this scene." );
			return false;
		}
	}

	internal static bool Ready( Scene scene ) => Get( scene )?.Call( new() { Operation = "ready" } ) == true;

	internal static bool Change( Connection actor, GameObject target, Connection peer, string key, bool allow )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || !BuildLedger.Active( actor ) || Get( scene ) is not { } bridge ) return false;
		bridge.Configure();
		if ( allow && (bridge.applied == null || !ReferenceEquals( bridge.applied, RpConfig.Current ) ||
			!BuildLedger.Active( peer ) || !DrnBuildAccess.BuildingEnabled() ) ) return false;
		return bridge.Call( new() { Operation = "change", Caller = actor, Target = target, Recipient = peer, Key = key, Allow = allow } );
	}

	// Only the two inspector RPCs open this scope. General HasAccess never inherits a physics grant.
	internal static bool Inspector( GameObject target, Connection caller, string key )
	{
		if ( !target.IsValid() || caller == null || key is not ("axis" or "collisions") ) return false;
		var owner = target.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		if ( !owner.IsValid() || owner.Owner == caller || Permissions.Has( caller, Permissions.Admin ) ) return target.HasAccess( caller );
		if ( !BuildLedger.Active( caller ) || !DrnBuildAccess.BuildingEnabled() || !BuildLedger.Enabled ||
			target.FindPlayer().IsValid() || DrnCityLock.IsCity( target.Root ) || Get( target.Scene ) is not { } bridge ||
			bridge.pending != null || BuildLedger.Get( target.Scene )?.IsPaid( target.Root ) != false ) return false;
		bridge.Configure();
		if ( !bridge.Call( new() { Operation = "can", Target = target, Caller = caller, Key = key } ) ) return false;
		bridge.pending = owner;
		bridge.viewer = caller;
		try { return target.HasAccess( caller ); }
		finally { bridge.pending = null; bridge.viewer = null; }
	}

	void IOwnableAccessEvents.OnAccessDenied( OwnableAccessEvent e )
	{
		if ( pending.IsValid() && e.Caller == viewer && e.Target == pending.GameObject && e.Owner == pending.Owner )
		{
			pending = null;
			e.Grant();
		}
	}

	public override void Dispose()
	{
		invoke = null;
		reportCollision = null;
		applied = null;
		base.Dispose();
	}
}
