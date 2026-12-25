using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class DowntownOverlay
{
	// Closed hatch centres in the map's original frame: the middle of each round shaft, measured from the map's
	// collision. The normal points out from the wall that carries the rungs.
	internal readonly record struct LadderSite( string Id, float X, float Y, float BottomZ, float TopZ,
		float Width, float Nx, float Ny );

	internal static readonly LadderSite[] LadderSites =
	{
		new( "downtown.manhole001", -3408.5f, 2306.5f, -256f, 10f, 22f, 0f, -1f ),
		new( "downtown.manhole002", -2754f, 1824.5f, -256f, 10f, 22f, 1f, 0f ),
	};

	// Open ladders have no hatch dependency. CSV X/Y locate the rung face, not the player.
	// The landing is the traced floor rather than the end of the decorative handrails.
	internal readonly record struct OpenLadder( float X, float Y, float Base, float Landing,
		float Width, float ExitY, bool Extension = false );
#if SANDBOX
	[SkipHotload]
#endif
	internal static readonly OpenLadder[] OpenLadders =
	{
		new( -6830.674f, 6951.958f, 32f, 176f, 22f, -48f ),
		new( -156.77182f, 1572.379761f, 16f, 704f, 22f, -48f ),
		new( -5373.870117f, 449.506748f, 144f, 600f, 31.8369f, -48f, true ),
	};

	private readonly List<GameObject> openLadderRoots = new();
	private MapInstance openLadderMap;

	private void InstallOpenLadders( MapInstance map )
	{
		bool Current() => ReferenceEquals( bound, map ) && ReferenceEquals( CurrentMap(), map );
		if ( map is null || ReferenceEquals( openLadderMap, map ) || openLadderRoots.Count != 0 || !Current() ) return;
		openLadderMap = map;
		try
		{
			var origin = map.NoOrigin ? Vector3.Zero : map.WorldPosition;
			for ( var i = 0; i < OpenLadders.Length && Current(); i++ )
			{
				var site = OpenLadders[i];
				// Stock ladder entry requires contact above half the standing height on descent.
				var height = site.Landing + 48f - site.Base;
				var root = Scene.CreateObject( false );
				openLadderRoots.Add( root );
				root.Name = $"Downtown open ladder {i + 1}";
				root.Flags |= GameObjectFlags.NotSaved;
				root.Tags.Add( "ladder" );
				root.WorldPosition = origin + new Vector3( site.X + (i == 0 ? 20f : 6f), site.Y, site.Base + height * 0.5f );
				root.WorldRotation = Rotation.LookAt( new Vector3( 1f, 0f, 0f ), Vector3.Up );
				var box = root.AddComponent<BoxCollider>();
				box.Scale = new Vector3( 10f, site.Width, height );
				box.IsTrigger = true;
				box.Static = true;
				root.AddComponent<DowntownOpenLadderExit>().Bind( i );
				if ( site.Extension ) root.AddComponent<DowntownLadderExtension>();
				if ( !Current() || !root.NetworkSpawn( true, null ) || !Current() ||
					!root.IsValid() || root.IsDestroyed || !root.Active || root.Scene != Scene ||
					!box.IsValid() || !box.Active || !box.IsTrigger ) throw new InvalidOperationException( $"Open ladder {i + 1} did not spawn." );
			}
			if ( Current() && openLadderRoots.Count == OpenLadders.Length ) return;
		}
		catch ( Exception e )
		{
			Log.Warning( $"Downtown open ladder installation failed: {e.Message}" );
		}
		RemoveLadderRoots( openLadderRoots );
	}

	// Kept separate from roots, whose indices are the authoritative door slots.
	private readonly List<GameObject> ladderRoots = new();
	private MapInstance ladderMap;

	partial void InstallLadders( MapInstance map )
	{
		InstallOpenLadders( map );
		bool Current() => ReferenceEquals( bound, map ) && ReferenceEquals( CurrentMap(), map );
		if ( map is null || ReferenceEquals( ladderMap, map ) || ladderRoots.Count != 0 || !Current() ) return;
		ladderMap = map;
		var installed = 0;
		try
		{
			// Match MapInstance's world-space legacy mode and translated map loader.
			var origin = map.NoOrigin ? Vector3.Zero : map.WorldPosition;
			foreach ( var site in LadderSites )
			{
				if ( !Current() ) break;
				var normal = new Vector3( site.Nx, site.Ny, 0 ).Normal;
				// MoveModeLadder uses the thinner horizontal axis as the face normal.
				const float depth = 10f;
				GameObject lid = null;
				foreach ( var leaf in verifiedLeaves )
				{
					if ( activeOpenings[leaf.Key].Id != site.Id ) continue;
					lid = leaf.Value.Root;
					break;
				}
				if ( !lid.IsValid() ) break;
				var root = Scene.CreateObject( false );
				ladderRoots.Add( root );
				root.Name = $"Downtown ladder {site.Id}";
				root.Flags |= GameObjectFlags.NotSaved;
				root.Tags.Add( "ladder" );
				root.WorldPosition = origin + new Vector3( site.X, site.Y, (site.BottomZ + site.TopZ) * 0.5f )
					- normal * 6f;
				root.WorldRotation = Rotation.LookAt( normal, Vector3.Up );
				var box = root.AddComponent<BoxCollider>();
				box.Scale = new Vector3( depth, site.Width, site.TopZ - site.BottomZ );
				box.IsTrigger = true;
				box.Static = true;
				root.AddComponent<DowntownLadderExit>().Bind( lid, box );
				// Publish the trigger to the owning player's stock movement controller.
				if ( !Current() || !root.NetworkSpawn( true, null ) || !Current() ||
					!root.IsValid() || root.IsDestroyed || root.Scene != Scene || !box.IsValid() || !box.Active ) break;
				installed++;
			}
			if ( installed == LadderSites.Length && Current() && ladderRoots.Count == installed && ladderRoots.TrueForAll( root =>
				root.IsValid() && !root.IsDestroyed && root.Active && root.Scene == Scene &&
				root.GetComponent<BoxCollider>( true ) is { Active: true, IsTrigger: true } ) )
			{
				Log.Info( $"Downtown ladders installed: {ladderRoots.Count}." );
				return;
			}
			if ( Current() ) Log.Warning( "Downtown ladder installation incomplete. Removing triggers." );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Downtown ladder installation failed: {e.Message}" );
		}
		RemoveLadderRoots( ladderRoots );
	}

	partial void RemoveLadders()
	{
		openLadderMap = null;
		RemoveLadderRoots( openLadderRoots );
		ladderMap = null;
		RemoveLadderRoots( ladderRoots );
	}

	private static void RemoveLadderRoots( List<GameObject> ladderRoots )
	{
		for ( var i = ladderRoots.Count - 1; i >= 0; --i )
		{
			var root = ladderRoots[i];
			try
			{
				if ( root.IsValid() && !root.IsDestroyed ) root.Destroy();
				ladderRoots.RemoveAt( i );
			}
			catch ( Exception )
			{
				Log.Warning( "Downtown ladder cleanup incomplete. Retaining the reference for the next map change." );
			}
		}
	}
}

internal sealed partial class DowntownDoor
{
	internal bool LadderExitOpen => IsOpen && !IsMoving;
}

/// <summary>Leave the two recessed shafts through a clear opening using stock movement.</summary>
public sealed class DowntownLadderExit : Component, Component.ITriggerListener
{
	[Sync( SyncFlags.FromHost )] private GameObject Lid { get; set; }
	private PlayerController climber;
	private BoxCollider trigger;
	private const float OpenHeight = 266f;
	private const float ClosedHeight = 244.35f;

	internal void Bind( GameObject lid, BoxCollider box )
	{
		Lid = lid;
		trigger = box;
		AdjustHeight( false );
	}

	private void AdjustHeight( bool open )
	{
		var height = open ? OpenHeight : ClosedHeight;
		if ( trigger.Scale.z != height ) trigger.Scale = trigger.Scale.WithZ( height );
		var offset = (height - OpenHeight) * 0.5f;
		if ( trigger.Center.z != offset ) trigger.Center = Vector3.Up * offset;
	}

#if SANDBOX && !SERVER
	// The map puts one solid block in front of each shaft's rungs, to hold a climber in place. Its top is 8 units above
	// the street, so it stands up through the closed lid as an unseen step. Turn it off for a player crossing the lid.
	// Movement runs on the owning client, so each client only settles this for its own player.
	private PhysicsShape mapRungs;
	private const float Street = OpenHeight * 0.5f - 18f;

	private void FitMapRungs( bool open )
	{
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return;
		var feet = WorldTransform.PointToLocal( pawn.WorldPosition );
		if ( feet.WithZ( 0 ).Length > 256f ) return;
		if ( !mapRungs.IsValid() )
		{
			// From the middle of the shaft to the rungs. Traces pass through our own trigger.
			var hit = Scene.Trace.Ray( WorldPosition, WorldPosition - WorldRotation.Forward * 30f ).WithTag( "ladder" ).Run();
			if ( !hit.Hit || !hit.Shape.IsValid() || hit.Shape.IsTrigger ) return;
			mapRungs = hit.Shape;
		}
		var above = feet.z > Street - 6f;
		var solid = open || !above;
		if ( solid != mapRungs.Tags.Has( "noclip" ) ) return;
		// The lid can open under a player who stands where the block is. Wait until they step off it.
		if ( solid && above && MathF.Abs( feet.x + 17.7f ) < 16f && MathF.Abs( feet.y ) < 24f && feet.z < Street + 9f ) return;
		if ( solid ) mapRungs.Tags.Remove( "noclip" );
		else mapRungs.Tags.Add( "noclip" );
	}

	private void RestoreMapRungs()
	{
		if ( mapRungs.IsValid() ) mapRungs.Tags.Remove( "noclip" );
		mapRungs = null;
	}
#endif

	void ITriggerListener.OnTriggerEnter( Collider other )
	{
		var controller = other.GetComponentInParent<PlayerController>();
		if ( controller.IsValid() && !controller.IsProxy ) climber = controller;
	}

	protected override void OnFixedUpdate()
	{
		if ( !trigger.IsValid() ) trigger = GetComponent<BoxCollider>();
		if ( !trigger.IsValid() || !trigger.Active || !trigger.IsTrigger ) return;
		var open = Lid.IsValid() && Lid.Scene == Scene && Lid.GetComponent<DowntownDoor>() is { Active: true, LadderExitOpen: true };
		AdjustHeight( open );
#if SANDBOX && !SERVER
		FitMapRungs( open );
#endif
		var pc = climber;
		if ( !pc.IsValid() || !pc.Active || pc.IsProxy || pc.Scene != Scene || !pc.Body.IsValid() ||
			pc.Mode is not Sandbox.Movement.MoveModeLadder mode || mode.ClimbingObject != GameObject ) return;

		var feet = pc.WorldPosition;
		var top = WorldPosition.z + OpenHeight * 0.5f;
		if ( pc.WishVelocity.z < 0 && feet.z <= top - OpenHeight + 1f )
		{
			var floor = pc.TraceBody( feet + Vector3.Up, feet - Vector3.Up * 2f );
			if ( !floor.StartedSolid && floor.Hit && floor.Normal.z >= 0.8f )
			{
				climber = null;
				mode.OnJump(); // Stock detach until clear. Walking resumes without a launch.
			}
			return;
		}
		if ( !open || feet.z <= top - 6f || feet.z > top + 2f ||
			pc.WishVelocity.z <= 0 || pc.Body.Velocity.z <= 0 ) return;
		var rise = feet + Vector3.Up * 16f;
		var across = rise - WorldRotation.Forward * 48f;
		var up = pc.TraceBody( feet, rise );
		if ( up.StartedSolid || up.Hit ) return;
		var over = pc.TraceBody( rise, across );
		if ( over.StartedSolid || over.Hit ) return;
		// The second shaft exits onto a curb up to eight units above the road.
		var street = top - 18f;
		var ground = pc.TraceBody( across, across.WithZ( street - 3f ) );
		if ( ground.StartedSolid || !ground.Hit || ground.Normal.z < 0.8f ||
			ground.EndPosition.z < street - 2f || ground.EndPosition.z > street + 9f ) return;

		climber = null;
		mode.OnJump(); // Leave once. Native physics still resolves the entire exit.
		pc.Body.Velocity = Vector3.Up * 125f - WorldRotation.Forward * 150f;
	}

	protected override void OnDisabled()
	{
		climber = null;
#if SANDBOX && !SERVER
		RestoreMapRungs();
#endif
	}
}


/// <summary>Stock climbing and gravity, with a checked side exit on the three open ladders.</summary>
public sealed class DowntownOpenLadderExit : Component, Component.ITriggerListener
{
	[Sync( SyncFlags.FromHost )] private int SiteIndex { get; set; } = -1;
	private PlayerController climber;

	internal void Bind( int index ) => SiteIndex = index;

	void ITriggerListener.OnTriggerEnter( Collider other )
	{
		var controller = other.GetComponentInParent<PlayerController>();
		if ( controller.IsValid() && !controller.IsProxy ) climber = controller;
	}

	protected override void OnFixedUpdate()
	{
		var pc = climber;
		if ( SiteIndex < 0 || SiteIndex >= DowntownOverlay.OpenLadders.Length ||
			!pc.IsValid() || !pc.Active || pc.IsProxy || pc.Scene != Scene || !pc.Body.IsValid() ||
			pc.Mode is not Sandbox.Movement.MoveModeLadder mode || mode.ClimbingObject != GameObject ) return;

		var site = DowntownOverlay.OpenLadders[SiteIndex];
		var bottom = WorldPosition.z - (site.Landing + 48f - site.Base) * 0.5f;
		var landing = bottom + site.Landing - site.Base;
		var feet = pc.WorldPosition;
		if ( pc.WishVelocity.z < 0 && feet.z <= bottom + 1f )
		{
			var floor = pc.TraceBody( feet + Vector3.Up, feet - Vector3.Up * 2f );
			if ( !floor.StartedSolid && floor.Hit && floor.Normal.z >= 0.8f )
			{
				climber = null;
				mode.OnJump();
			}
			return;
		}
		if ( pc.WishVelocity.z <= 0 || pc.Body.Velocity.z <= 0 || feet.z < landing + 8f || feet.z > landing + 32f ) return;
		// The tall shaft ends at a narrow ledge. Aim for the surveyed floor
		// instead of preserving the player's variable distance from the rungs.
		var ledge = SiteIndex == 1 ? WorldPosition.x + 4.8f - feet.x : 0f;
		var side = new Vector3( ledge, WorldPosition.y + site.ExitY - feet.y, 0 );
		if ( !TryExit( side ) && SiteIndex == 0 ) TryExit( new Vector3( WorldPosition.x + 58f - feet.x, 0, 0 ) );

		bool TryExit( Vector3 offset )
		{
			var gravity = -Scene.PhysicsWorld.Gravity.z;
			if ( !float.IsFinite( gravity ) || gravity <= 0 || offset.Length < 1f ) return false;
			// Six units of rise leave two units of clearance under the swept ceiling.
			var upward = MathF.Sqrt( 12f * gravity );
			var flight = (upward + MathF.Sqrt( upward * upward + 2f * gravity * (feet.z - landing) )) / gravity;
			var rise = feet + Vector3.Up * 8f;
			var across = rise + offset;
			var up = pc.TraceBody( feet, rise );
			if ( up.StartedSolid || up.Hit ) return false;
			var over = pc.TraceBody( rise, across );
			if ( over.StartedSolid || over.Hit ) return false;
			var floor = pc.TraceBody( across, across.WithZ( landing - 3f ) );
			if ( floor.StartedSolid || !floor.Hit || floor.Normal.z < 0.8f ||
				MathF.Abs( floor.EndPosition.z - landing ) > 2f ) return false;
			climber = null;
			mode.OnJump();
			pc.Body.Velocity = Vector3.Up * upward + offset / flight;
			return true;
		}
	}

	protected override void OnDisabled() => climber = null;
}
