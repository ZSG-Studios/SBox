#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext;

// Editor dev session stand-in for DowntownDoorUse.Server.cs (see DrnDevSession). Never compiled with SERVER,
// inert unless DrnDevSession.Active, and it answers only the editor's own connection and pawn. The slot,
// revision and aim checks are the dedicated host's; only the profile and session checks are absent,
// because the editor has no profiles.
internal static class DowntownDoorUse
{
	internal static Vector3? ActorPosition( Connection caller, Component door )
	{
		if ( !DrnDevSession.Active || !door.IsValid() || !ReferenceEquals( caller ?? Connection.Local, Connection.Local ) ) return null;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Active && pawn.Scene == door.Scene && pawn.Health > 0 ? pawn.WorldPosition : null;
	}

	// Called only by the door's host RPC. The current revision comes from the host component.
	internal static bool TryUse( Connection caller, Component door, int expectedRevision, int currentRevision )
	{
		if ( !DrnDevSession.Active || !Networking.IsHost || !ReferenceEquals( Rpc.Caller, caller ) ||
			!ReferenceEquals( caller ?? Connection.Local, Connection.Local ) ||
			expectedRevision < 1 || expectedRevision == int.MaxValue || expectedRevision != currentRevision ||
			door is not Component.IPressable || !door.IsValid() || !door.Active || door.IsProxy ||
			door.Scene != Game.ActiveScene || door.Scene.IsEditor ) return false;

		var scene = door.Scene;
		if ( !scene.IsValid() || scene.IsDestroyed || scene.Get<DowntownOverlay>() is not { } overlay ) return false;
		return overlay.TryUseDoor( door, expectedRevision, LocalPawnAims );
	}

	// Shared by live client hover, press and editor use. The dedicated host repeats the trace.
	internal static bool LocalPawnAims( GameObject target )
	{
		var pawn = Player.FindLocalPlayer();
		if ( !target.IsValid() || !pawn.IsValid() || !pawn.Active || pawn.Health <= 0 ||
			pawn.Scene != Game.ActiveScene || pawn.Scene != target.Scene ) return false;
		var position = pawn.WorldPosition;
		var eye = pawn.EyeTransform;
		if ( !eye.Forward.IsFinite || !(eye.Position.Distance( position ) <= 100f) ) return false;
		var hit = pawn.Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110f )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return hit.Hit && !hit.StartedSolid && ReferenceEquals( hit.GameObject, target ) &&
			eye.Position.Distance( hit.HitPosition ) <= 110f;
	}
}
#endif
