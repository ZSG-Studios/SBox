using DarkRPNext;

/// <summary>Scene-local adapter. The addon owns the ledger, expiry, physics and ghosting.</summary>
public sealed class DrnSafeguardBridge : GameObjectSystem<DrnSafeguardBridge>
{
	private Func<DrnSafeguardRequest, bool> invoke;
	private Action<GameObject> reportCollision;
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

	/// <summary>The same callbacks again, made after a script load. Settings and rules stay as they are.</summary>
	public static void Renew( Scene scene, Func<DrnSafeguardRequest, bool> handler, Action<GameObject> collision )
	{
		if ( !Networking.IsHost || scene != Game.ActiveScene || Get( scene ) is not { } bridge ) return;
		bridge.invoke = handler;
		bridge.reportCollision = collision;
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

	/// <summary>Set by DrnAbsentOwners.</summary>
	internal static Func<Connection, GameObject, bool> Absence { get; set; }

	/// <summary>True for a stranger on a build whose owner is away: the addons' rule asks before anything else.</summary>
	public static bool HeldForAbsent( Connection actor, GameObject target ) => Absence?.Invoke( actor, target ) == true;

	/// <summary>Set by DrnAbsentOwners: bought or kept by account.</summary>
	internal static Func<GameObject, bool> Stored { get; set; }

	/// <summary>True when no copy of this may be made, by anyone: the addons' copy tools ask too.</summary>
	public static bool Kept( GameObject target ) => target.IsValid()
		&& (Stored?.Invoke( target ) == true || BuildLedger.Get( target.Scene )?.IsPaid( target.Root ) == true);

	/// <summary>A saved Parties grant for the Buildkit copy and edit guards (Align, Stack, Blueprint, Circuit).</summary>
	public static bool Shared( Connection actor, GameObject target, bool duplicate )
	{
		// Safeguard records a builder by connection, so one who came back is a stranger to it: the account decides.
		var mine = BuildLedger.Enabled && DrnBuildAccess.BuildingEnabled() && BuildLedger.Active( actor ) && target.IsValid()
			&& !DrnCityLock.IsCity( target.Root ) && BuildLedger.Get( target.Scene )?.OwnerAccount( target ) == actor.SteamId.Value
			&& !(duplicate && BuildLedger.Get( target.Scene ).IsPaid( target.Root ));
		if ( !mine && !DrnPropGrants.Shared( actor, target, duplicate ? DrnPartyPermission.Duplicate : DrnPartyPermission.Tool ) ) return false;
		// Either way it covers one account's build only, never another player's part parented into it.
		var ledger = BuildLedger.Get( target.Scene );
		var owner = ledger.OwnerAccount( target );
		return target.Root.GetAllObjects( false ).All( go => ledger.OwnerAccount( go ) is not { } other || other == owner );
	}

	/// <summary>The saved Use right: the only thing stock leaves closed to guests is a build's keypad.</summary>
	public static bool UseAllows( Connection actor, GameObject target ) =>
		DrnPropGrants.Shared( actor, target, DrnPartyPermission.Use );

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
				? settings.MaxPropRecipients : 0 } ) )
		{
			applied = settings;
			ApplyRules();
		}
	}

	// Two passes: MaxThrowSpeed and FreezeThrowAbove limit each other, so one may only fit after the other.
	private void ApplyRules()
	{
		var left = DrnSafeguardRules.Load();
		for ( var pass = 0; pass < 2 && left.Count > 0; pass++ )
			left = left.Where( rule => !Call( new() { Operation = "rule", Key = rule.Key, Limit = rule.Value } ) ).ToArray();
		foreach ( var (key, value) in left ) Log.Warning( $"{DrnSafeguardRules.File}: Safeguard refused {key} = {value}." );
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

	/// <summary>The live prop-safety rules. Empty when Safeguard is not bound. The caller checks permission.</summary>
	internal static IReadOnlyList<(string Key, int Value)> Rules( Scene scene )
	{
		var lines = new List<string>();
		if ( !scene.IsValid() || Get( scene ) is not { } bridge ) return [];
		bridge.Configure();
		if ( !bridge.Call( new() { Operation = "rules", Lines = lines } ) ) return [];
		var rules = new List<(string, int)>();
		foreach ( var line in lines )
		{
			var at = line.IndexOf( '=' );
			if ( at > 0 && int.TryParse( line[(at + 1)..], out var value ) ) rules.Add( (line[..at], value) );
		}
		return rules;
	}

	/// <summary>Change one rule until the next restart or settings reload; nothing is saved. False when Safeguard refuses
	/// the name or the value. The caller checks permission and records it.</summary>
	internal static bool SetRule( Scene scene, string key, int value )
	{
		if ( !scene.IsValid() || Get( scene ) is not { } bridge ) return false;
		bridge.Configure();
		return bridge.Call( new() { Operation = "rule", Key = key, Limit = value } );
	}

	/// <summary>The owner's live shares, as Safeguard writes them. Null when Safeguard is not bound. The caller checks
	/// that the actor owns the target.</summary>
	internal static IReadOnlyList<string> Shares( Connection actor, GameObject target )
	{
		if ( !target.IsValid() || Get( target.Scene ) is not { } bridge ) return null;
		bridge.Configure();
		var lines = new List<string>();
		return bridge.Call( new() { Operation = "grants", Caller = actor, Target = target, Lines = lines } ) ? lines : null;
	}

	internal static bool Change( Connection actor, GameObject target, Connection peer, string key, bool allow )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || !BuildLedger.Active( actor ) || Get( scene ) is not { } bridge ) return false;
		bridge.Configure();
		if ( allow && (bridge.applied == null || !ReferenceEquals( bridge.applied, RpConfig.Current ) ||
			!BuildLedger.Active( peer ) || !DrnBuildAccess.BuildingEnabled() ) ) return false;
		return bridge.Call( new() { Operation = "change", Caller = actor, Target = target, Recipient = peer, Key = key, Allow = allow } );
	}

	/// <summary>Map geometry: only the host and admins may repaint or uncollide it.
	/// DrnSandboxHooks asks before a repaint, and through Answer for collisions.</summary>
	internal static bool MayRestyle( GameObject target, Connection caller ) =>
		target.IsValid() && caller != null && (!target.Tags.Has( "world" ) || caller.IsHost || Permissions.Has( caller, Permissions.Admin ));

	/// <summary>DrnSandboxHooks' answer for the two physics edits: no, yes through a physics share, or Sandbox's own rule. A
	/// Delete or Tool share never opens them.</summary>
	internal static bool? Answer( GameObject target, Connection caller, string key ) =>
		!Inspector( target, caller, key ) ? false : Shares( target, caller, key ) ? true : null;

	// The two physics edits of the inspector. General access never inherits a physics share.
	internal static bool Inspector( GameObject target, Connection caller, string key )
	{
		if ( !target.IsValid() || caller == null || key is not ("axis" or "collisions") || !Physics( target, caller ) ) return false;
		var owner = target.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		return !owner.IsValid() || owner.Owner == caller || Permissions.Has( caller, Permissions.Admin ) || Shares( target, caller, key );
	}

	// The map is nobody's to change, whatever a share says.
	private static bool Physics( GameObject target, Connection caller ) =>
		MayRestyle( target, caller )
		// The object the map loads under has no owner (the ground is under it), and its collisions are the whole map's.
		&& (target.GetComponent<MapInstance>( true ) is null || Permissions.Has( caller, Permissions.Admin ));

	/// <summary>The owner's live physics share with this player, on a build that may be shared.</summary>
	private static bool Shares( GameObject target, Connection caller, string key )
	{
		var owner = target.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		if ( !owner.IsValid() || Get( target.Scene ) is not { } bridge ) return false;
		var originalOwner = owner.Owner;
		if ( !BuildLedger.Active( originalOwner ) || !BuildLedger.Active( caller ) ||
			!DrnBuildAccess.BuildingEnabled() || !BuildLedger.Enabled || target.Scene != bridge.Scene ||
			target.FindPlayer().IsValid() || DrnCityLock.IsCity( target.Root ) ||
			BuildLedger.Get( target.Scene )?.IsPaid( target.Root ) != false ) return false;
		bridge.Configure();
		return bridge.applied != null && ReferenceEquals( bridge.applied, RpConfig.Current ) &&
			bridge.Call( new() { Operation = "can", Target = target, Caller = caller, Key = key } );
	}

	public override void Dispose()
	{
		invoke = null;
		reportCollision = null;
		applied = null;
		base.Dispose();
	}
}
