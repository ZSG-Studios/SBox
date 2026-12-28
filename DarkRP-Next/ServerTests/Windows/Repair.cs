using System;
using DarkRPNext;
using Sandbox;

/// <summary>Break and repair, run against DowntownGlass.cs as it is.</summary>
internal static class Repair
{
	internal static void Run( Action<bool, string> check )
	{
		var scene = new Scene();
		Game.ActiveScene = scene;
		var owner = new Connection();
		var gun = new Toolgun();
		var inventory = new PlayerInventory { ActiveWeapon = gun };
		// 50 units in front of the pane, looking straight at it.
		var pawn = new Player { Scene = scene, GameObject = new GameObject(), WorldPosition = new( -50, 0, 0 ) };
		pawn.GameObject.Add( inventory );
		pawn.Network.Owner = owner;
		Transform Look( float x, float y, float forward = 1 ) => new( new( x, y, 0 ), new( forward, 0, 0 ), new( 1, 1, 1 ) );
		pawn.EyeTransform = Look( -50, 0 );
		GameManager.Current.Pawn = pawn;
		Rpc.Caller = owner;

		(DowntownGlass Glass, ModelRenderer Visual, BoxCollider Solid) Pane()
		{
			var go = new GameObject();
			var visual = go.Add( new ModelRenderer { Scene = scene } );
			var solid = go.Add( new BoxCollider { Scene = scene } );
			var glass = go.Add( new DowntownGlass { Scene = scene, WorldScale = new( .016f, 1, 1 ) } );
			glass.Start();
			return (glass, visual, solid);
		}
		void Hit( DowntownGlass glass, float damage = 30 ) => ((Component.IDamageable)glass).OnDamage( new DamageInfo { Damage = damage, Normal = new( -1, 0, 0 ) } );

		var (glass, visual, solid) = Pane();
		Hit( glass, 0 );
		Hit( glass, float.NaN );
		check( !glass.Broken, "no damage, no break" );
		Hit( glass );
		check( glass.Broken && !visual.Enabled && !solid.Enabled, "a hit opens a plain pane" );

		// The timed sweep: only shards older than a minute.
		TimeSince.Now += 60;
		glass.RepairOnCycle();
		check( glass.Broken, "a fresh break survives the sweep" );
		TimeSince.Now += 1;
		scene.Trace.Blocked = true;
		glass.RepairOnCycle();
		check( glass.Broken, "no repair into something standing in the opening" );
		scene.Trace.Blocked = false;
		glass.RepairOnCycle();
		check( !glass.Broken && visual.Enabled && solid.Enabled, "the sweep restores glass and collision" );

		// The tool gun: each missing condition keeps it broken.
		Hit( glass );
		void Refused( string what, Action spoil, Action undo )
		{
			spoil();
			glass.ToolRepair();
			check( glass.Broken, "tool repair refused: " + what );
			undo();
		}
		Refused( "no tool gun", () => inventory.ActiveWeapon = null, () => inventory.ActiveWeapon = gun );
		Refused( "dead", () => pawn.Health = 0, () => pawn.Health = 100 );
		Refused( "someone else's pawn", () => pawn.Network.Owner = new Connection(), () => pawn.Network.Owner = owner );
		Refused( "gone", () => owner.IsActive = false, () => owner.IsActive = true );
		Refused( "eye far from the body", () => pawn.WorldPosition = new( -200, 0, 0 ), () => pawn.WorldPosition = new( -50, 0, 0 ) );
		Refused( "out of reach", () => { pawn.EyeTransform = Look( -130, 0 ); pawn.WorldPosition = new( -130, 0, 0 ); },
			() => { pawn.EyeTransform = Look( -50, 0 ); pawn.WorldPosition = new( -50, 0, 0 ); } );
		Refused( "looking away", () => pawn.EyeTransform = Look( -50, 0, -1 ), () => pawn.EyeTransform = Look( -50, 0 ) );
		Refused( "looking past the pane", () => pawn.EyeTransform = Look( -50, 40 ), () => pawn.EyeTransform = Look( -50, 0 ) );
		Refused( "through a wall", () => scene.Trace.Wall = 20, () => scene.Trace.Wall = null );
		Refused( "opening blocked", () => scene.Trace.Blocked = true, () => scene.Trace.Blocked = false );
		Refused( "not the host", () => Networking.IsHost = false, () => Networking.IsHost = true );
		glass.ToolRepair();
		check( !glass.Broken && visual.Enabled && solid.Enabled, "the tool gun repairs" );

		// Mesh keeps its barrier while broken, so a body against it does not stop the repair.
		var (meshed, meshVisual, meshSolid) = Pane();
		check( meshed.Fit( WindowUpgrade.Mesh ), "mesh fits" );
		Hit( meshed );
		check( meshed.Broken && !meshVisual.Enabled && meshSolid.Enabled, "mesh stays solid when the glass breaks" );
		scene.Trace.Blocked = true;
		meshed.ToolRepair();
		check( !meshed.Broken && meshVisual.Enabled, "meshed glass repairs with the opening occupied" );
		check( meshed.Upgrade == WindowUpgrade.Mesh, "repair keeps the mesh" );
		scene.Trace.Blocked = false;

		var (armoured, _, armourSolid) = Pane();
		Hit( armoured );
		scene.Trace.Blocked = true;
		check( !armoured.Fit( WindowUpgrade.Bulletproof ) && armoured.Broken, "bulletproof waits for a clear opening" );
		scene.Trace.Blocked = false;
		check( armoured.Fit( WindowUpgrade.Bulletproof ) && !armoured.Broken && armourSolid.Enabled, "fitting bulletproof replaces the broken pane" );
		Hit( armoured, 1000 );
		check( !armoured.Broken, "bulletproof does not break" );
	}
}
