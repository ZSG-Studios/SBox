using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Keeps business NPC plates from being drawn over each other: of two that would overlap on screen, only the nearer
/// NPC's shows. An NPC that is out of range or behind a wall covers nothing.
/// </summary>
public static class DrnNpcPlates
{
	// The room a plate takes in the world, in units: the widest a name may run, and its two lines.
	private const float Width = 36f;
	private const float Height = 12f;

	/// <summary>True when a nearer NPC's plate would be drawn over <paramref name="npc"/>'s at <paramref name="head"/>.</summary>
	public static bool Covered( DrnBusinessNpc npc, CameraComponent camera, Vector3 head, float range )
	{
		var scene = npc.Scene;
		var eye = camera.WorldPosition;
		// Every plate hangs the same way above its NPC.
		var above = head - npc.GameObject.WorldPosition;
		var local = Player.FindLocalPlayer();
		foreach ( var other in scene.GetAll<DrnBusinessNpc>() )
		{
			if ( !other.IsValid() || other == npc ) continue;
			var front = other.GameObject.WorldPosition + above;
			if ( eye.Distance( front ) > range || !Covers( camera.WorldTransform, front, head, other.Id.CompareTo( npc.Id ) < 0 ) ) continue;
			var trace = scene.Trace.Ray( eye, front ).WithoutTags( "player", "trigger" );
			if ( local.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( local.GameObject );
			if ( !trace.IgnoreGameObjectHierarchy( other.GameObject.Root ).Run().Hit ) return true;
		}
		return false;
	}

	/// <summary>
	/// True when a plate at <paramref name="front"/> is nearer than one at <paramref name="back"/> and the two would
	/// overlap. <paramref name="frontWinsTie"/> settles two at the same distance.
	/// </summary>
	public static bool Covers( Transform camera, Vector3 front, Vector3 back, bool frontWinsTie )
	{
		var forward = camera.Rotation.Forward;
		var a = front - camera.Position;
		var b = back - camera.Position;
		var near = Vector3.Dot( a, forward );
		var far = Vector3.Dot( b, forward );
		if ( near <= 1f || far <= 1f || near > far || (near == far && !frontWinsTie) ) return false;
		// Both on a screen one unit ahead, where a plate's size shrinks with its distance.
		var room = 0.5f * (1f / near + 1f / far);
		return MathF.Abs( Vector3.Dot( a, camera.Rotation.Right ) / near - Vector3.Dot( b, camera.Rotation.Right ) / far ) < Width * room
			&& MathF.Abs( Vector3.Dot( a, camera.Rotation.Up ) / near - Vector3.Dot( b, camera.Rotation.Up ) / far ) < Height * room;
	}
}
