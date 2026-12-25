#if SANDBOX
using System;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownOverlay
{
	// The hatch has no property slot. Share the exact launch-map and teardown gates.
	internal MapInstance TransferMap => !updating && !removing && bound.IsValid() &&
		roots.Count == activeOpenings.Count && ReferenceEquals( bound, CurrentMap() ) ? bound : null;
}

internal sealed class DowntownGunAirlockSystem : GameObjectSystem
{
	private MapInstance map;
	private GameObject hatch;
	private double retry;

	public DowntownGunAirlockSystem( Scene scene ) : base( scene )
	{
		if ( DowntownHost.MayRun && !scene.IsEditor )
			Listen( Stage.StartUpdate, 1, Reconcile, "Ammonation transfer hatch" );
	}

	internal bool Owns( GameObject target ) => map.IsValid() && ReferenceEquals( hatch, target ) &&
		ReferenceEquals( map, Scene.Get<DowntownOverlay>()?.TransferMap );

	private void Reconcile()
	{
		var current = Scene.Get<DowntownOverlay>()?.TransferMap;
		if ( !ReferenceEquals( current, map ) )
		{
			Detach();
			if ( !current.IsValid() ) return;
			map = current;
			map.OnMapUnloaded += Detach;
		}
		if ( !map.IsValid() || hatch.IsValid() || RealTime.NowDouble < retry ) return;
		retry = RealTime.NowDouble + 2;
		if ( !DowntownGunAirlock.Clear( Scene, 1 ) ) return;
		var root = Scene.CreateObject( false );
		try
		{
			root.Name = "Ammonation transfer hatch";
			root.Tags.Add( "drn_fixture" );
			root.Flags |= GameObjectFlags.NotSaved;
			root.WorldPosition = DowntownGunAirlock.Center;
			var box = root.AddComponent<BoxCollider>();
			box.Scale = DowntownGunAirlock.Size;
			box.Center = DowntownGunAirlock.Offset( 1 );
			box.Static = true;
			root.AddComponent<DowntownGunAirlock>();
			if ( root.NetworkSpawn( true, null ) && root.IsValid() && box.Active &&
				ReferenceEquals( current, map ) && ReferenceEquals( map, Scene.Get<DowntownOverlay>()?.TransferMap ) )
				hatch = root;
		}
		finally
		{
			if ( !ReferenceEquals( hatch, root ) && root.IsValid() ) root.Destroy();
		}
	}

	private void Detach()
	{
		if ( map.IsValid() ) map.OnMapUnloaded -= Detach;
		map = null;
		if ( hatch.IsValid() ) hatch.Destroy();
		hatch = null;
		retry = 0;
	}

	public override void Dispose()
	{
		try { Detach(); }
		finally { base.Dispose(); }
	}
}

// Survey 155: X -3758..-3706, Z 50..78, lips Y 2814 and 2858.
// Interlocked shutters reserve both mouths during transfer.
internal sealed class DowntownGunAirlock : Component, Component.IPressable
{
	internal static readonly Vector3 Center = new( -3732, 2836, 64 );
	internal static readonly Vector3 Size = new( 51, 2, 27 );
	internal static Vector3 Offset( int revision ) => new( 0, (revision & 1) == 1 ? 21 : -21, 0 );

	[Sync] internal int Revision { get; private set; } = 1;
	private const float Travel = .48f;
	private const float LiftAt = Travel + .14f;
	private const float Duration = LiftAt + Travel;
	[Sync] private double startedAt { get; set; }
	private bool cycling;
	private BoxCollider interlock;
	private int applied;
	private double nextUse;
	private BoxCollider barrier;
#if !SERVER
	private GameObject panel, other;
	private float lastElapsed;
#endif

	internal static bool Clear( Scene scene, int revision )
	{
		var at = Center + Offset( revision );
		var hit = scene.Trace.Box( BBox.FromPositionAndSize( Vector3.Zero, Size ), at, at ).Run();
		return !hit.Hit && !hit.StartedSolid;
	}

	protected override void OnStart()
	{
		barrier = GameObject.GetComponent<BoxCollider>( true );
		ApplySide();
	}

	private bool Cycling => Revision > 1 && Time.NowDouble < startedAt + Duration;

	protected override void OnUpdate()
	{
		if ( applied != Revision ) ApplySide();
		else if ( cycling ) Animate();
	}

	private void ApplySide()
	{
		// Reserve the clear destination immediately. Keep the original opening
		// blocked until its shutter has fully lifted, without sweeping through cargo.
		if ( !interlock.IsValid() )
		{
			var guard = Scene.CreateObject( false );
			guard.Name = "Transfer interlock";
			guard.NetworkMode = NetworkMode.Never;
			guard.Flags |= GameObjectFlags.NotSaved;
			guard.SetParent( GameObject, false );
			interlock = guard.AddComponent<BoxCollider>();
			interlock.Scale = Size;
			interlock.Static = true;
		}
		interlock.Center = Offset( Revision - 1 );
		interlock.GameObject.Enabled = Cycling;
		barrier.Center = Offset( Revision );
#if !SERVER
		panel ??= MakePanel();
		other ??= MakePanel();
		// A late join receives the current pose without replaying past sounds.
		lastElapsed = applied == 0 ? (float)(Time.NowDouble - startedAt) : -1f;
#endif
		applied = Revision;
		Animate();
	}

	private void Animate()
	{
		var elapsed = (float)(Time.NowDouble - startedAt);
		cycling = Cycling;
		if ( !cycling ) interlock.GameObject.Enabled = false;
#if !SERVER
		var arriving = Offset( Revision );
		var leaving = Offset( Revision - 1 );
		SetHeight( panel, arriving, cycling ? Ease( elapsed / Travel ) : 1f );
		SetHeight( other, leaving, cycling ? 1f - Ease( (elapsed - LiftAt) / Travel ) : 0f );
		if ( Revision > 1 )
		{
			Cue( 0, "metal_close", arriving );
			Cue( Travel, "metal_close_end", arriving );
			Cue( LiftAt, "metal_open", leaving );
		}
		lastElapsed = elapsed;

		void Cue( float at, string sound, Vector3 side )
		{
			if ( lastElapsed < at && elapsed >= at && elapsed - at < .25f )
				Sound.Play( $"sounds/drn/door/{sound}.sound", WorldPosition + side );
		}
#endif
	}

#if !SERVER
	private GameObject MakePanel()
	{
		var shutter = Scene.CreateObject( false );
		shutter.Name = "Transfer shutter";
		shutter.NetworkMode = NetworkMode.Never;
		shutter.Flags |= GameObjectFlags.NotSaved;
		shutter.SetParent( GameObject, false );
		// The garage shutters' curtain and bar at counter size. Their depth is local X, so turn them to face along Y.
		shutter.LocalRotation = Rotation.FromYaw( 90 );
		var curtain = shutter.AddComponent<ModelRenderer>();
		curtain.Tint = DowntownShutter.SlatTint;
		var bar = Scene.CreateObject( true );
		bar.Name = "Transfer shutter bar";
		bar.NetworkMode = NetworkMode.Never;
		bar.Flags |= GameObjectFlags.NotSaved;
		bar.SetParent( shutter, false );
		var steel = bar.AddComponent<ModelRenderer>();
		steel.Model = DowntownShutter.BottomBar( Size.x, Size.z );
		steel.Tint = DowntownShutter.SteelTint;
		return shutter;
	}

	private static float Ease( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		return t * t * (3f - 2f * t);
	}

	private static void SetHeight( GameObject shutter, Vector3 side, float fraction )
	{
		if ( fraction <= 0f )
		{
			shutter.Enabled = false;
			return;
		}
		// The bar rises and the slats above it run up behind the lip.
		var rise = Size.z * (1f - fraction);
		var slats = (int)MathF.Ceiling( (Size.z - rise - DowntownShutter.Bar) / DowntownShutter.Pitch );
		var curtain = shutter.GetComponent<ModelRenderer>( true );
		curtain.Enabled = slats > 0;
		if ( slats > 0 ) curtain.Model = DowntownShutter.Curtain( Size.x, Size.z, slats );
		shutter.LocalPosition = side + Vector3.Up * (rise - Size.z * .5f + DowntownShutter.Bar);
		shutter.Children[0].LocalPosition = Vector3.Down * DowntownShutter.Bar;
		shutter.Transform.ClearInterpolation();
		shutter.Enabled = true;
	}
#endif

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && !Cycling && e.Source is PlayerController;

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		Cycling ? null : new Component.IPressable.Tooltip( "Switch hatch", "swap_horiz", "Clear the opposite opening first" );
	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || Cycling || e.Source is not PlayerController ) return false;
#if !SERVER
		if ( DrnDevSession.Active && Networking.IsHost )
		{
			var pawn = Player.FindLocalPlayer();
			if ( !pawn.IsValid() || !ReferenceEquals( e.Source, pawn.Controller ) ) return false;
			HandleTransfer( Connection.Local, Revision );
			return true;
		}
#endif
		RequestTransfer( Revision );
		return true;
	}

	[Rpc.Host]
	private void RequestTransfer( int expected )
	{
#if SERVER
		HandleTransfer( Rpc.Caller, expected );
#endif
	}

	private void HandleTransfer( Connection caller, int expected )
	{
		if ( !DowntownHost.Active || !Networking.IsHost || IsProxy || !Active || !barrier.IsValid() || !barrier.Active ||
			Cycling || expected != Revision || expected < 1 || expected == int.MaxValue || RealTime.NowDouble < nextUse ||
			Scene != Game.ActiveScene || Scene.Get<DowntownGunAirlockSystem>() is not { } system || !system.Owns( GameObject ) ) return;
#if SERVER
		if ( caller is null || global::GameManager.Current is not { } manager || manager.Scene != Scene ||
			!manager.AimsAtDowntownDoor( caller, GameObject ) ) return;
#else
		if ( !DrnDevSession.Active || !ReferenceEquals( caller, Connection.Local ) || !DowntownDoorUse.LocalPawnAims( GameObject ) ) return;
#endif
		nextUse = RealTime.NowDouble + 0.4;
		if ( !Clear( Scene, expected + 1 ) || !system.Owns( GameObject ) || Revision != expected ) return;
		startedAt = Time.NowDouble;
		Revision++;
		ApplySide();
	}
}
#endif
