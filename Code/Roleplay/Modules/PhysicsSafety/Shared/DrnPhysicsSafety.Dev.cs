namespace DarkRPNext;

// Editor dev session only (DrnDevSession.Active): stage each prop safety case next to the local player and log what
// happened, so ghosting, anti-push, the throw limit, damage blocking and fixtures can be seen in editor play mode and
// read back from the console through sbox-cli. Never runs on a dedicated server or in a SERVER build.
//   rp_dev_physics inside    a crate spawned inside you: ghosted at once, you are not shoved; turns solid when you step away
//   rp_dev_physics step      move 160 units back (to watch "inside" turn solid)
//   rp_dev_physics push      a crate slides into you at 400 u/s: ghosted on contact, you are not moved
//   rp_dev_physics throw     a crate thrown at you at 3000 u/s is frozen; one at 1200 u/s is slowed to MaxThrowSpeed
//   rp_dev_physics hurt      50 impact damage from a player-made crate: your health is unchanged
//   rp_dev_physics fixture   a scientist NPC made a city fixture: 1000 damage leaves it alive, a crate pushed into it is ghosted
//   rp_dev_physics clerk     the real clerk outfit prefab (tag only, as Stores and Npcs spawn it): physgun refused, a crate pushed into it is ghosted
//   rp_dev_physics car       a buggy rolled at 600 u/s into the clerk prefab passes through it; the clerk is not moved
//   rp_dev_physics spam      the collision spam guard freezes a crate given one window of collisions over the limit (simulated count)
//   rp_dev_physics pile      eight crates spawned into each other (real collisions); logs how many the spam guard froze
//   rp_dev_physics cap       MaxUnfrozenPerPlayer + 5 crates in the air: the 5 newest are frozen (run clear first)
//   rp_dev_physics clear     remove everything this command placed
public sealed partial class DrnPhysicsSafety
{
#if !SERVER
	private const string DevName = "drn_physics (dev)";
	private const string DevCrateModel = "models/dev/box.vmdl";
	private const string DevNpcPrefab = "entities/sents/npc/scientist.prefab";

	[ConCmd( "rp_dev_physics", Help = "Editor dev session only: stage a prop safety case next to you. rp_dev_physics inside|step|push|throw|hurt|fixture|clerk|car|spam|pile|cap|clear" )]
	internal static void DevCommand( string what = "" )
	{
		if ( !DrnDevSession.Active || Current is not { } system )
		{
			Log.Info( "[drn.physics dev] Needs the editor dev session: rp_dev_session 1, then play." );
			return;
		}
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return;
		var forward = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
		if ( forward.IsNearlyZero() ) forward = Vector3.Forward;
		var feet = pawn.WorldPosition;

		switch ( what )
		{
			case "inside":
			{
				var crate = system.DevCrate( feet + Vector3.Up * 24f, pawn, "inside" );
				_ = system.DevReport( crate, pawn, feet, 0.6f, "ghosted (spawned inside a player), player moved 0" );
				break;
			}
			case "step":
				pawn.WorldPosition = feet - forward * 160f;
				Log.Info( "[drn.physics dev] stepped back 160 units; the 'inside' crate should turn solid within a second (rp_physics_status props)." );
				break;
			case "push":
			{
				var crate = system.DevCrate( feet + forward * 160f + Vector3.Up * 20f, pawn, "push" );
				system.DevLaunch( crate, -forward * 400f );
				_ = system.DevReport( crate, pawn, feet, 0.45f, "ghosted (pushing a player) while passing through, player moved under 4 units" );
				break;
			}
			case "throw":
			{
				var fast = system.DevCrate( feet + forward * 200f + Vector3.Up * 60f, pawn, "throw 3000" );
				DamageBlame.Blame( fast, pawn );
				system.DevLaunch( fast, -forward * 3000f );
				_ = system.DevReport( fast, pawn, feet, 0.5f, "frozen (thrown faster than FreezeThrowAbove)" );
				var slow = system.DevCrate( feet + forward * 200f + Vector3.Up * 140f + pawn.EyeTransform.Right * 80f, pawn, "throw 1200" );
				DamageBlame.Blame( slow, pawn );
				system.DevLaunch( slow, -forward * 1200f );
				_ = system.DevReport( slow, pawn, feet, 0.15f, $"speed at most {rules.MaxThrowSpeed} (throw limit)" );
				break;
			}
			case "hurt":
			{
				var crate = system.DevCrate( feet + forward * 120f + Vector3.Up * 20f, pawn, "hurt" );
				var before = pawn.Health;
				var damage = new DamageInfo( 50, crate, crate );
				damage.Tags.Add( DamageTags.Impact );
				pawn.OnDamage( damage );
				var ok = pawn.Health >= before;
				Log.Info( $"[drn.physics dev] hurt: health {before:0} -> {pawn.Health:0}. {(ok ? "PASS" : "FAIL")}: prop impact damage blocked" );
				break;
			}
			case "fixture":
				system.DevFixture( pawn, feet, forward );
				break;
			case "clerk":
				system.DevClerk( pawn, feet, forward );
				break;
			case "car":
				system.DevCar( pawn, feet, forward );
				break;
			case "spam":
			{
				// The guard's input is the per-prop collision count from ICollisionListener; set one window's count
				// above the limit (simulated rate) and watch the guard freeze it at the end of the window.
				var crate = system.DevCrate( feet + forward * 150f + Vector3.Up * 120f, pawn, "spam" );
				if ( crate.Components.Get<DrnPropSafety>() is { } safety ) safety.Collisions = Math.Max( 1, rules.CollisionSpamPerSecond ) * 3;
				_ = system.DevReport( crate, pawn, feet, 1.3f, $"frozen (collision spam over {rules.CollisionSpamPerSecond}/s, simulated count)" );
				break;
			}
			case "pile":
			{
				// Real collisions: eight crates spawned into each other. Logs how many the spam guard froze.
				var pile = new List<GameObject>();
				for ( var i = 0; i < 8; i++ )
					pile.Add( system.DevCrate( feet + forward * 180f + Vector3.Up * (40f + i * 4f), pawn, $"pile {i}" ) );
				_ = system.DevCount( pile, 1.6f, $"observed only: crates over {rules.CollisionSpamPerSecond} collision starts a second are frozen" );
				break;
			}
			case "cap":
			{
				var limit = rules.MaxUnfrozenPerPlayer;
				if ( limit <= 0 ) { Log.Info( "[drn.physics dev] cap: MaxUnfrozenPerPlayer is 0 (no limit)." ); break; }
				var crates = new List<GameObject>();
				var right = pawn.EyeTransform.Right.WithZ( 0 ).Normal;
				for ( var i = 0; i < limit + 5; i++ )
					crates.Add( system.DevCrate( feet + forward * (240f + (i / 9) * 70f) + right * ((i % 9) - 4) * 70f + Vector3.Up * 200f, pawn, $"cap {i}" ) );
				_ = system.DevCount( crates, 1.5f, $"exactly 5 frozen, the newest (limit {limit} unfrozen per player)" );
				break;
			}
			case "clear":
			{
				var removed = 0;
				foreach ( var go in system.Scene.GetAllObjects( false ).Where( x => x.IsRoot && x.Name.StartsWith( DevName, StringComparison.Ordinal ) ).ToList() )
				{
					go.Destroy();
					removed++;
				}
				Log.Info( $"[drn.physics dev] removed {removed} dev objects." );
				break;
			}
			default:
				Log.Info( "[drn.physics dev] rp_dev_physics inside|step|push|throw|hurt|fixture|clerk|car|spam|pile|cap|clear. Then rp_physics_status props." );
				break;
		}
	}

	private GameObject DevCrate( Vector3 position, Player owner, string label )
	{
		var go = Scene.CreateObject( false );
		go.Name = $"{DevName} {label}";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldPosition = position;
		var model = Model.Load( DevCrateModel );
		go.Components.Create<ModelRenderer>().Model = model;
		var box = go.Components.Create<BoxCollider>();
		var bounds = model is { IsError: false } ? model.Bounds : new BBox( Vector3.One * -16f, Vector3.One * 16f );
		var size = bounds.Size;
		box.Scale = new Vector3( MathF.Max( size.x, 8f ), MathF.Max( size.y, 8f ), MathF.Max( size.z, 8f ) );
		box.Center = bounds.Center;
		go.Components.Create<Rigidbody>();
		go.Enabled = true;
		go.NetworkSpawn();
		Ownable.Set( go, owner.Network.Owner ?? Connection.Local );
		Track( go );
		return go;
	}

	private void DevLaunch( GameObject go, Vector3 velocity )
	{
		foreach ( var body in go.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			body.Gravity = true;
			body.Velocity = velocity;
		}
	}

	private async Task DevReport( GameObject crate, Player pawn, Vector3 start, float delay, string expect )
	{
		await GameTask.DelaySeconds( delay );
		if ( !crate.IsValid() || !pawn.IsValid() ) return;
		var safety = crate.Components.Get<DrnPropSafety>();
		Log.Info( $"[drn.physics dev] {crate.Name}: ghosted={safety?.Ghosted}{(safety?.Ghosted == true ? $" ({safety.GhostReason})" : "")}"
			+ $" tag={crate.Tags.Has( GhostTag )} frozen={!Unfrozen( crate )} speed={Speed( crate ):0}"
			+ $" player moved {pawn.WorldPosition.Distance( start ):0} units, health {pawn.Health:0}. Expected: {expect}" );
	}

	private void DevFixture( Player pawn, Vector3 feet, Vector3 forward )
	{
		GameObject npc;
		try
		{
			npc = GameObject.Clone( DevNpcPrefab, new CloneConfig
			{
				Name = $"{DevName} fixture npc",
				StartEnabled = true,
				Transform = new Transform( feet + forward * 140f, Rotation.LookAt( -forward ) ),
			} );
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.physics dev] cannot spawn {DevNpcPrefab}: {e.Message}" );
			return;
		}
		if ( !npc.IsValid() ) { Log.Warning( $"[drn.physics dev] cannot spawn {DevNpcPrefab}" ); return; }
		npc.Flags |= GameObjectFlags.NotSaved;
		npc.NetworkSpawn();
		Protect( npc );

		var damageable = npc.Components.Get<Component.IDamageable>( FindMode.EverythingInSelfAndDescendants );
		if ( damageable is null ) Log.Warning( "[drn.physics dev] fixture npc has no IDamageable; damage not tried" );
		else
		{
			var damage = new DamageInfo( 1000, pawn.GameObject, null );
			damage.Tags.Add( DamageTags.Impact );
			damageable.OnDamage( damage );
		}
		var alive = npc.IsValid() && !npc.IsDestroyed;
		Log.Info( $"[drn.physics dev] fixture npc after 1000 damage: alive={alive}, physgun_disabled={npc.Tags.Has( NoPhysgunTag )}, {FixtureTag}={npc.Tags.Has( FixtureTag )}."
			+ $" {(alive ? "PASS" : "FAIL")}: fixtures cannot be killed" );

		var crate = DevCrate( feet + forward * 140f + pawn.EyeTransform.Right * 140f + Vector3.Up * 20f, pawn, "fixture push" );
		DevLaunch( crate, -pawn.EyeTransform.Right * 400f );
		_ = DevReport( crate, pawn, feet, 0.45f, "ghosted (pushing a city fixture) while it passes the NPC" );
	}

	private async Task DevCount( List<GameObject> crates, float delay, string expect )
	{
		await GameTask.DelaySeconds( delay );
		var alive = crates.Where( x => x.IsValid() && !x.IsDestroyed ).ToList();
		var frozen = alive.Where( x => !Unfrozen( x ) ).Select( x => x.Name.Substring( DevName.Length ).Trim() ).ToList();
		Log.Info( $"[drn.physics dev] {alive.Count} crates, {frozen.Count} frozen: {string.Join( ", ", frozen )}. Expected: {expect}" );
	}

	private const string DevClerkPrefab = "prefabs/drn/npc/outfit_clerk.prefab";

	/// <summary>The opt-in exactly as Stores and Npcs use it: the prefab's own drn_fixture tag, no Protect call.</summary>
	private void DevClerk( Player pawn, Vector3 feet, Vector3 forward )
	{
		GameObject clerk;
		try
		{
			clerk = GameObject.Clone( DevClerkPrefab, new CloneConfig
			{
				Name = $"{DevName} clerk",
				StartEnabled = true,
				Transform = new Transform( feet + forward * 140f, Rotation.LookAt( -forward ) ),
			} );
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.physics dev] cannot spawn {DevClerkPrefab}: {e.Message}" );
			return;
		}
		if ( !clerk.IsValid() ) { Log.Warning( $"[drn.physics dev] cannot spawn {DevClerkPrefab}" ); return; }
		clerk.Flags |= GameObjectFlags.NotSaved;
		clerk.NetworkSpawn();
		var start = clerk.WorldPosition;
		var crate = DevCrate( feet + forward * 140f + pawn.EyeTransform.Right * 140f + Vector3.Up * 20f, pawn, "clerk push" );
		DevLaunch( crate, -pawn.EyeTransform.Right * 400f );
		_ = DevReport( crate, pawn, feet, 0.45f, "ghosted (pushing a city fixture) while it passes the clerk" );
		_ = DevClerkReport( clerk, start );
	}

	private async Task DevClerkReport( GameObject clerk, Vector3 start )
	{
		await GameTask.DelaySeconds( 1.2f );
		if ( !clerk.IsValid() ) { Log.Info( "[drn.physics dev] clerk: gone. FAIL" ); return; }
		var moved = clerk.WorldPosition.Distance( start );
		var ok = clerk.Tags.Has( FixtureTag ) && clerk.Tags.Has( NoPhysgunTag ) && moved < 4f;
		Log.Info( $"[drn.physics dev] clerk: {FixtureTag}={clerk.Tags.Has( FixtureTag )} physgun_disabled={clerk.Tags.Has( NoPhysgunTag )}"
			+ $" moved {moved:0.0} units. {(ok ? "PASS" : "FAIL")}: tag-only fixture is ungrabbable and was not pushed" );
	}

	private const string DevCarPrefab = "vehicles/buggy/buggy.prefab";

	/// <summary>A buggy rolled at 600 u/s into the real clerk prefab: it passes through, the clerk stays put.</summary>
	private void DevCar( Player pawn, Vector3 feet, Vector3 forward )
	{
		var right = pawn.EyeTransform.Right.WithZ( 0 ).Normal;
		GameObject clerk, car;
		try
		{
			clerk = GameObject.Clone( DevClerkPrefab, new CloneConfig { Name = $"{DevName} car clerk", StartEnabled = true,
				Transform = new Transform( feet + forward * 220f, Rotation.LookAt( -forward ) ) } );
			car = GameObject.Clone( DevCarPrefab, new CloneConfig { Name = $"{DevName} car", StartEnabled = true,
				Transform = new Transform( feet + forward * 220f + right * 420f + Vector3.Up * 16f, Rotation.LookAt( -right ) ) } );
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.physics dev] car: cannot spawn the clerk or {DevCarPrefab}: {e.Message}" );
			return;
		}
		if ( !clerk.IsValid() || !car.IsValid() ) { Log.Warning( "[drn.physics dev] car: spawn failed" ); return; }
		clerk.Flags |= GameObjectFlags.NotSaved;
		car.Flags |= GameObjectFlags.NotSaved;
		clerk.NetworkSpawn();
		car.NetworkSpawn();
		DevLaunch( car, -right * 600f );
		_ = DevCarReport( car, clerk, clerk.WorldPosition );
	}

	private async Task DevCarReport( GameObject car, GameObject clerk, Vector3 start )
	{
		var passed = false;
		for ( var i = 0; i < 30; i++ )
		{
			await GameTask.DelaySeconds( 0.05f );
			if ( car.IsValid() && car.Tags.Has( VehicleGhostTag ) ) passed = true;
		}
		if ( !clerk.IsValid() ) { Log.Info( "[drn.physics dev] car: clerk gone. FAIL" ); return; }
		var moved = clerk.WorldPosition.Distance( start );
		var ok = passed && moved < 4f;
		Log.Info( $"[drn.physics dev] car: {VehicleGhostTag} seen={passed}, clerk moved {moved:0.0} units, car speed now {(car.IsValid() ? HorizontalSpeed( car ) : 0):0}."
			+ $" {(ok ? "PASS" : "FAIL")}: a vehicle passes through a fixture instead of pushing it" );
	}
#endif
}
