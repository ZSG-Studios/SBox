// Apply the same exclusions to saved contraptions before copy or paste.
DrnBuildkit.ConfigureParts();

/// <summary>
/// Remembers the keypad press Circuit is handling right now. During one, Circuit asks to unlock only after it accepted
/// the typed PIN (CircuitDoorAccessServer.Pad), so that request may come from a guest. Everything else keeps door rights.
/// </summary>
public sealed class DrnPinPress
{
	static readonly DrnPinPress state = new();
	public static DrnPinPress State() => state;
	CircuitDoorPress current;

	// Circuit's two host objects are wrapped once. A new Circuit host is wrapped again; ours is never wrapped twice.
	public void Bind()
	{
		BindFit();
		var hooks = CircuitDoorAccess.Hooks();
		if ( hooks.Host is null || hooks.Host is DrnDoorPresses ) return;
		hooks.Host = new DrnDoorPresses { Inner = hooks.Host };
	}

	void BindFit()
	{
		var hooks = CircuitDoorInstall.Hooks();
		if ( hooks.Host is null || hooks.Host is DrnDoorFitting ) return;
		hooks.Host = new DrnDoorFitting { Inner = hooks.Host };
	}

	public void Submit( CircuitDoorAccessApi inner, CircuitDoorPress request )
	{
		var previous = current;
		current = request;
		try { DrnCircuitHost.Press( request?.Device?.GameObject, () => inner.Submit( request ) ); }
		finally { current = previous; }
	}

	// An empty OK press is quick entry, not a PIN.
	public bool Typed( GameObject root, Connection caller, string action ) =>
		action == "unlock" && current is not null && caller is not null && current.Caller == caller && current.Key >= 0 &&
		CircuitKeypadSession.Valid( current.Entry ) && current.Device is CircuitDoorDevice door && door.IsValid() &&
		door.GameObject == root && door.Hardware == "keypad";
}

public sealed class DrnDoorPresses : CircuitDoorAccessApi
{
	public CircuitDoorAccessApi Inner { get; set; }
	public override void Submit( CircuitDoorPress request ) => DrnPinPress.State().Submit( Inner, request );
	public override void Tick( CircuitDoorDevice door ) => Inner.Tick( door );
	public override void Forget( Component device ) => Inner.Forget( device );
}

public sealed class DrnDoorFitting : CircuitDoorInstallApi
{
	public CircuitDoorInstallApi Inner { get; set; }

	public override CircuitHostResult Apply( CircuitDoorRequest request )
	{
		var root = request?.Target;
		// Circuit would tell the owner of a locked or open door that it isn't theirs.
		if ( DrnDoorHardware.OwnsDoor( root, request?.Caller ) && (DrnCircuitHost.Locked( root ) || DrnCircuitHost.Open( root )) )
			return CircuitHostResult.Refuse( "circuit.refuse.door_busy" );
		CircuitHostResult result = null;
		DrnCircuitHost.Fit( request?.Target, () => result = Inner.Apply( request ) );
		return result;
	}

	public override string EditFade( CircuitFadeEdit request ) => Inner.EditFade( request );
}

/// <summary>Our host in front of Circuit's: a turret needs the same right here as from the Q menu. All else goes to Circuit.</summary>
public sealed class DrnCircuitGate : CircuitHostApi
{
	public static void Bind()
	{
		var hooks = CircuitHost.Hooks();
		if ( hooks.Host is null || hooks.Host is DrnCircuitGate ) return;
		hooks.Host = new DrnCircuitGate { Next = hooks.Host };
	}

	// MayPlace has told the player why. An empty reason is still a refusal, and Circuit sends no message of its own for it.
	public override CircuitHostResult Spawn( CircuitSpawnRequest request ) =>
		request?.Entry == "kestrel.turret" && !DrnTurretAccess.MayPlace( request.Caller )
			? CircuitHostResult.Refuse( "" ) : base.Spawn( request );
}

/// <summary>
/// Our host in front of Sign's: the city's limits, the tool's switches, and every sign's text in the staff log.
/// Sign's own host still makes every check of its own and does the work.
/// </summary>
public sealed class DrnSignHost : SignHostApi
{
	public SignHostApi Inner { get; set; }

	public static void Bind()
	{
		var policy = SignServerHost.Policy();
		policy.MaxScreensPerPlayer = DrnAddonTools.SignsPerPlayer;
		policy.MaxCharsPerLine = DrnAddonTools.SignLineLength;
		// The staff log keeps at most 80 building entries per player in 10 seconds.
		policy.MaxRequestsPerSecond = 3;
		var hooks = SignHost.Hooks();
		if ( hooks.Host is null || hooks.Host is DrnSignHost ) return;
		hooks.Host = new DrnSignHost { Inner = hooks.Host };
	}

	static void Tell( Connection who, string action, GameObject sign )
	{
		var design = sign.GetComponent<SignScreen>()?.Current();
		if ( design is not null ) DrnAddonTools.LogSign( who, action, sign, design.Lines.Select( line => line.Text ) );
	}

	public override SignResult Place( SignRequest request )
	{
		if ( !DrnAddonTools.MayUse( "SignTool", request?.Caller ) ) return SignResult.Quiet();
		var result = Inner.Place( request );
		if ( result.Ok() ) Tell( request.Caller, "placed", result.Screen );
		return result;
	}

	public override SignResult Update( SignRequest request )
	{
		if ( !DrnAddonTools.MayUse( "SignTool", request?.Caller ) ) return SignResult.Quiet();
		var result = Inner.Update( request );
		if ( result.Ok() ) Tell( request.Caller, "edited", result.Screen );
		return result;
	}

	// A pasted or loaded sign.
	public override void Arrived( SignScreen screen )
	{
		if ( !screen.IsValid() || screen.Admitted ) return;
		var go = screen.GameObject;
		var owner = go.GetComponent<Ownable>()?.Owner;
		if ( owner is not null && !DrnAddonTools.MayUse( "SignTool", owner ) )
		{
			go.Destroy();
			return;
		}
		Inner.Arrived( screen );
		if ( !screen.IsValid() || !screen.Admitted || go.IsDestroyed ) return;
		Tell( owner, "pasted", go );
		if ( owner is null ) DrnAddonTools.AwaitOwner( screen );
	}

	public override void Removed( SignScreen screen ) => Inner.Removed( screen );
}

/// <summary>
/// Our host in front of Surface's: only materials the city allows, never invisible, and never a prop's physics.
/// </summary>
public sealed class DrnSurfaceHost : SurfaceHostApi
{
	// A texture stretched further can show one see-through spot of its picture on the whole prop.
	const float LeastScale = 0.25f;

	public SurfaceHostApi Inner { get; set; }

	public static void Bind()
	{
		var policy = SurfaceServerHost.Policy();
		// The footstep surface also carries friction and bounce.
		policy.AllowSurface = false;
		policy.Ranges.MinOpacity = DrnAddonTools.MinOpacity( "" );
		var hooks = SurfaceHost.Hooks();
		if ( hooks.Host is null || hooks.Host is DrnSurfaceHost ) return;
		hooks.Host = new DrnSurfaceHost { Inner = hooks.Host };
	}

	static float Least( float scale ) => scale < 0f ? MathF.Min( scale, -LeastScale ) : MathF.Max( scale, LeastScale );

	static void Limit( SurfaceSettings settings )
	{
		settings.Scale = new Vector2( Least( settings.Scale.x ), Least( settings.Scale.y ) );
		settings.Opacity = MathF.Max( settings.Opacity, DrnAddonTools.MinOpacity( settings.Material ) );
	}

	// Before the addon looks a name up: a refused one is never fetched.
	public override bool Resolve( SurfaceRequest request, System.Action proceed, System.Action<SurfaceRefusal> refuse )
	{
		if ( !DrnAddonTools.Material( request?.Settings?.Material ) )
		{
			DrnAddonTools.RefuseMaterial( request.Caller );
			return true;
		}
		return Inner.Resolve( request, proceed, refuse );
	}

	public override SurfaceRefusal Apply( SurfaceRequest request )
	{
		if ( !DrnAddonTools.MayUse( "SurfaceTool", request?.Caller ) ) return SurfaceRefusal.Quiet();
		request.Settings ??= new SurfaceSettings();
		if ( !DrnAddonTools.Material( request.Settings.Material ) )
		{
			DrnAddonTools.RefuseMaterial( request.Caller );
			return SurfaceRefusal.Quiet();
		}
		Limit( request.Settings );
		// Picked up with a look or kept in an old preset; the row for it is hidden.
		request.Surface = "";
		return Inner.Apply( request );
	}

	public override SurfaceRefusal Reset( SurfaceRequest request ) =>
		DrnAddonTools.MayUse( "SurfaceTool", request?.Caller ) ? Inner.Reset( request ) : SurfaceRefusal.Quiet();

	// A look that came with a paste or a save. The addon then puts back a changed footstep surface itself.
	public override void Arrived( SurfaceState look )
	{
		if ( !look.IsValid() || look.Admitted ) return;
		var hadLook = !string.IsNullOrEmpty( look.Look );
		var owned = look.GameObject.GetComponent<Ownable>()?.Owner is not null;
		if ( hadLook )
		{
			var owner = look.GameObject.GetComponent<Ownable>()?.Owner;
			var document = SurfaceDocument.Read( look.Look );
			if ( owner is not null && !DrnAddonTools.MayUse( "SurfaceTool", owner ) ) document.Set( -1, new SurfaceSettings() );
			var all = document.Slots.Values.ToList();
			all.Add( document.All );
			foreach ( var settings in all )
			{
				if ( !DrnAddonTools.Material( settings.Material ) ) settings.Material = "";
				Limit( settings );
			}
			look.Look = document.Write();
		}
		Inner.Arrived( look );
		if ( hadLook && !owned && look.IsValid() ) DrnAddonTools.AwaitOwner( look );
	}
}

/// <summary>One host binding per live DarkRP scene. Never construct a new ledger during a permission check.</summary>
public sealed class DrnBuildkit : GameObjectSystem
{
	System.IDisposable startup;
	SafeguardHost ledger, bound;

	public static void ConfigureParts()
	{
		DrnCircuitParts.Configure();
		BlueprintCircuitFormat.ExcludeParts( DrnCircuitParts.Excluded() );
	}

	public DrnBuildkit( Scene scene ) : base( scene )
	{
		ConfigureParts();
		startup = scene.AddHook( GameObjectSystem.Stage.StartUpdate, -90, Begin, "DarkRP", "Buildkit" );
	}

	void Begin()
	{
		if ( !Networking.IsHost || Scene != Game.ActiveScene || Scene.IsEditor || Scene.IsDestroyed ) return;
		// Every frame: a script reload puts the addons' own hosts and limits back.
		DrnSignHost.Bind();
		DrnSurfaceHost.Bind();
		DrnCircuitGate.Bind();
		Recheck();
		// A save load or map change can clear the scene and keep this system: bind the new ledger then.
		if ( bound.IsValid() && !bound.GameObject.IsDestroyed )
		{
			OwnProtection( bound );
			// Loading a script file, as the first turret does, ends every callback the scripts handed out.
			BindCallbacks();
			DrnSafeguardBridge.Renew( Scene, Handle, CollisionStarted );
			return;
		}
		ledger = SafeguardHost.For( Scene );
		OwnProtection( ledger );
		if ( !Ready() ) return;
		// Everything installed here is an object, never a delegate: a script reload keeps it and its methods. Use and
		// Install replace, so nothing stacks.
		ledger.Install( new DrnSafeguardPolicy { Kit = this } );
		AlignBuildGuard.Use( new DrnAlignRule { Kit = this } );
		BlueprintBuildGuard.Use( new DrnBlueprintRule { Kit = this } );
		CircuitBuildGuard.Use( new DrnCircuitRule { Kit = this } );
		StackBuildGuard.Use( new DrnStackRule { Kit = this } );
		SignBuildGuard.Use( new DrnSignRule { Kit = this } );
		SurfaceBuildGuard.Use( new DrnSurfaceRule { Kit = this } );
		// A delegate left from before this change would override the rule and refuse once a reload dropped it.
		AlignBuildGuard.Install( null );
		BlueprintBuildGuard.Install( null );
		CircuitBuildGuard.Install( null );
		StackBuildGuard.Install( null );
		SignBuildGuard.Install( null );
		SurfaceBuildGuard.Install( null );
		BindCallbacks();
		AccessDoorBridge.Install( new DrnDoorApi { Kit = this } );
		DrnSafeguardBridge.Bind( Scene, Handle, CollisionStarted );
		bound = ledger;
	}

	// Safeguard's "Protect builds" lets only the owner and admins near a build. DarkRP protects builds itself and also knows
	// the friends, parties and staff an owner allowed, so that rule stays off, also when it is switched on in play.
	static void OwnProtection( SafeguardHost safeguard )
	{
		if ( safeguard.IsValid() && safeguard.Protection ) safeguard.SetSavedRule( "Protection", 0 );
	}

	// Every frame too: Circuit's fitting and keypad hosts can arrive after ours, or be put back by a script load.
	void BindCallbacks()
	{
		DrnPinPress.State().Bind();
		var doors = CircuitDoorApi.Hooks();
		doors.Supported = root => DrnCircuitPreview.Supported( root );
		doors.Open = root => Ready() && DrnCircuitHost.Open( root );
		doors.Locked = root => !Ready() || DrnCircuitHost.Locked( root );
		doors.Allowed = ( root, caller, action ) => Ready() &&
			DrnCircuitHost.Request( root, caller, DrnPinPress.State().Typed( root, caller, action ) ? "pin" : action, false, CircuitDoorAccess.Hooks().Forget );
		doors.Act = ( root, caller, action ) => Ready() &&
			DrnCircuitHost.Request( root, caller, DrnPinPress.State().Typed( root, caller, action ) ? "pin" : action, true, CircuitDoorAccess.Hooks().Forget );
		doors.Detach = root => Ready() && !DrnCircuitHost.Open( root ) && !DrnCircuitHost.Locked( root );
	}

	// What arrived before its owner was known goes through every arrival check again, now with the job and the limit.
	static void Recheck()
	{
		foreach ( var part in DrnAddonTools.Claimed() )
		{
			if ( part is SignScreen screen )
			{
				screen.Admitted = false;
				SignHost.Hooks().Arrived( screen );
			}
			else if ( part is SurfaceState look )
			{
				look.Admitted = false;
				SurfaceHost.Hooks().Arrived( look );
			}
		}
	}

	/// <summary>The extra rule behind all six build guards.</summary>
	public bool MayBuild( Connection caller, GameObject target, bool duplicate ) =>
		Ready() && DrnDoorHardware.MayEdit( target, caller ) &&
		// Nobody stacks or blueprints a second bought car or dropped cash.
		!(duplicate && DrnSafeguardBridge.Kept( target )) &&
		// Our own record refuses a stranger while the owner is away, whatever the addon's ledger has forgotten.
		(!DrnSafeguardBridge.HeldForAbsent( caller, target ) || DrnSafeguardBridge.Shared( caller, target, duplicate )) &&
		(ledger.AllowsExisting( caller, target, duplicate ? SafeguardAction.Duplicate : SafeguardAction.Edit ) ||
			// A saved grant never reaches a build jointed or roped to something else; that stays Safeguard's rule.
			(DrnSafeguardBridge.Shared( caller, target, duplicate ) && SafeguardLinks.Isolated( Scene, target.Root ))) && Ready();

	/// <summary>
	/// Circuit's rule. The city holds the ownership record of every property door, so Safeguard refuses its buyer; for the
	/// door itself the property title decides instead.
	/// </summary>
	public bool MayFit( Connection caller, GameObject target, bool duplicate ) =>
		(Ready() && !duplicate && DrnDoorHardware.OwnsDoor( target, caller )) || MayBuild( caller, target, duplicate );

	/// <summary>The narrow grants DarkRP adds to Safeguard's ledger.</summary>
	public bool Grants( Connection caller, GameObject target, int action ) => Ready() &&
		(action == (int)SafeguardAction.Keypad ? DrnSafeguardBridge.UseAllows( caller, target ) :
			(action == (int)SafeguardAction.AxisLocks || action == (int)SafeguardAction.Collisions) &&
			!DrnSafeguardBridge.HeldForAbsent( caller, target ) &&
			DrnSafeguardBridge.GroupAllows( ledger.Owner( target ), caller, target ));

	public bool DoorsReady() => Ready();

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
		if ( request.Operation == "rules" )
		{
			DrnSafeguardRules.Append( ledger, request.Lines );
			return true;
		}
		if ( request.Operation == "rule" ) return DrnSafeguardRules.Set( ledger, request.Key, request.Limit );
		if ( request.Operation == "configure" )
		{
			ledger.Seconds = request.Seconds;
			ledger.ApplyLimit( request.Limit );
			return true;
		}
		var actor = request.Caller;
		var target = request.Target;
		if ( !SafeguardGrants.Online( actor ) ) return false;
		if ( request.Operation == "grants" )
		{
			ledger.AppendGrants( actor, target, request.Lines );
			return true;
		}
		if ( request.Operation == "change" && request.Key == "clear" ) return ClearScope( actor, target );
		if ( request.Operation == "change" && request.Key == "clearall" )
		{
			ledger.RevokeAll( actor );
			return true;
		}
		if ( request.Key != "axis" && request.Key != "collisions" && request.Key != "keypad" ) return false;
		var action = request.Key == "axis" ? SafeguardAction.AxisLocks
			: request.Key == "keypad" ? SafeguardAction.Keypad : SafeguardAction.Collisions;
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
			if ( !fields[2].StartsWith( "locks=" ) && !fields[2].StartsWith( "collisions=" ) && !fields[2].StartsWith( "keypad=" ) ) continue;
			var action = fields[2].StartsWith( "locks=" ) ? SafeguardAction.AxisLocks
				: fields[2].StartsWith( "keypad=" ) ? SafeguardAction.Keypad : SafeguardAction.Collisions;
			if ( target == null ) changed |= ledger.Trust( actor, peer, action, false );
			else changed |= ledger.SetGrant( actor, target, peer, action, false );
		}
		return changed;
	}
}

// The objects Buildkit's guards keep. A missing kit refuses.
public sealed class DrnSafeguardPolicy : SafeguardHostPolicy
{
	public DrnBuildkit Kit;
	public override bool Allow( Connection caller, GameObject target, int action ) => Kit is not null && Kit.Grants( caller, target, action );
}

public sealed class DrnAlignRule : AlignBuildRule
{
	public DrnBuildkit Kit;
	public override bool Allows( Connection caller, GameObject target, bool duplicate ) => Kit is not null && Kit.MayBuild( caller, target, duplicate );
}

public sealed class DrnBlueprintRule : BlueprintBuildRule
{
	public DrnBuildkit Kit;
	public override bool Allows( Connection caller, GameObject target, bool duplicate ) => Kit is not null && Kit.MayBuild( caller, target, duplicate );
}

public sealed class DrnCircuitRule : CircuitBuildRule
{
	public DrnBuildkit Kit;
	public override bool Allows( Connection caller, GameObject target, bool duplicate ) => Kit is not null && Kit.MayFit( caller, target, duplicate );
}

public sealed class DrnStackRule : StackBuildRule
{
	public DrnBuildkit Kit;
	public override bool Allows( Connection caller, GameObject target, bool duplicate ) => Kit is not null && Kit.MayBuild( caller, target, duplicate );
}

// Sign and Surface never touch the map, doors or city property, whoever asks.
public sealed class DrnSignRule : SignBuildRule
{
	public DrnBuildkit Kit;
	public override bool Allows( Connection caller, GameObject target, bool duplicate ) =>
		Kit is not null && DrnAddonTools.PlayerBuild( target ) && Kit.MayBuild( caller, target, duplicate );
}

public sealed class DrnSurfaceRule : SurfaceBuildRule
{
	public DrnBuildkit Kit;
	public override bool Allows( Connection caller, GameObject target, bool duplicate ) =>
		Kit is not null && DrnAddonTools.PlayerBuild( target ) && Kit.MayBuild( caller, target, duplicate );
}

public sealed class DrnDoorApi : AccessDoorApi
{
	public DrnBuildkit Kit;
	bool Ready() => Kit is not null && Kit.DoorsReady();
	public override Component Resolve( GameObject hit ) => CircuitDoorExtension.Resolve( hit );
	public override bool Locked( GameObject root, bool electronic ) => CircuitDoorExtension.Locked( root, electronic );
	public override bool Allowed( GameObject root, GameObject actor, bool electronic ) => Ready() && CircuitDoorExtension.Allowed( root, actor, electronic );
	public override bool Unlock( GameObject root, GameObject actor, bool electronic ) => Ready() && CircuitDoorExtension.Unlock( root, actor, electronic );
	public override string Stamp( GameObject root ) => CircuitDoorExtension.Stamp( root );
}
