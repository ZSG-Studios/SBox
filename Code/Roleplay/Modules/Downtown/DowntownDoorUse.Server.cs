#if SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext
{
	internal static class DowntownDoorUse
	{
		// Direction only. The use/key handler has already run TryUse's current-pawn and aim checks.
		internal static Vector3? ActorPosition( Connection caller, Component door ) =>
			caller is not null && door.IsValid() && global::GameManager.Current is { } manager &&
			manager.Scene == door.Scene ? manager.DowntownDoorActorPosition( caller ) : null;

		// Called only by the door's host RPC. The current revision comes from the host component.
		internal static bool TryUse( Connection caller, Component door, int expectedRevision, int currentRevision )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !ReferenceEquals( Rpc.Caller, caller ) ||
				expectedRevision < 1 || expectedRevision == int.MaxValue || expectedRevision != currentRevision ||
				door is not Component.IPressable || !door.IsValid() || !door.Active || door.IsProxy ||
				door.Scene != Game.ActiveScene || global::GameManager.Current is not { } manager ||
				manager.Scene != door.Scene ) return false;

			var scene = manager.Scene;
			if ( !scene.IsValid() || scene.IsDestroyed || scene.Get<DowntownOverlay>() is not { } overlay ) return false;
			return overlay.TryUseDoor( door, expectedRevision, target => manager.AimsAtDowntownDoor( caller, target ) );
		}
	}
}

public sealed partial class GameManager
{
	internal Vector3? DowntownDoorActorPosition( Connection caller )
	{
		if ( caller is null ) return null;
		var pawn = FindLivePlayer( caller );
		return pawn.IsValid() && pawn.Active && pawn.Scene == Scene && pawn.Health > 0 &&
			ReferenceEquals( pawn.Network.Owner, caller ) ? pawn.WorldPosition : null;
	}

	internal bool AimsAtDowntownDoor( Connection caller, GameObject target )
	{
		if ( !ProfileReady( caller ) || !caller.IsActive || caller.Id == Guid.Empty ||
			caller.SteamId.Value == 0 || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return false;
		var scene = Scene;
		var id = caller.Id;
		var session = sessions[id];
		var pawn = FindLivePlayer( caller );
		if ( !pawn.IsValid() ) return false;
		var controller = pawn.Controller;
		var data = pawn.PlayerData;

		bool CurrentPawn() => Scene == scene && ProfileReady( caller ) && caller.IsActive && caller.Id == id &&
			ReferenceEquals( Connection.Find( id ), caller ) && sessions.TryGetValue( id, out var current ) &&
			ReferenceEquals( current, session ) && pawn.IsValid() && pawn.Active && pawn.Scene == scene &&
			pawn.Health > 0 && ReferenceEquals( pawn.Network.Owner, caller ) && ReferenceEquals( FindLivePlayer( caller ), pawn ) &&
			controller.IsValid() && controller.Active && ReferenceEquals( pawn.Controller, controller ) &&
			ReferenceEquals( pawn.PlayerData, data ) && IsCurrentPlayerData( data, caller );

		if ( !CurrentPawn() ) return false;
		var position = pawn.WorldPosition;
		var eye = pawn.EyeTransform;
		if ( !eye.Forward.IsFinite || !(eye.Position.Distance( position ) <= 100f) ) return false;
		var hit = scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110f )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return hit.Hit && !hit.StartedSolid && ReferenceEquals( hit.GameObject, target ) &&
			eye.Position.Distance( hit.HitPosition ) <= 110f && CurrentPawn() &&
			pawn.WorldPosition == position && pawn.EyeTransform.Position == eye.Position && pawn.EyeTransform.Forward == eye.Forward;
	}
}
#endif
