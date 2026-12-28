#if SERVER
using DarkRPNext;
using DarkRPNext.Api;

namespace DarkRPNext
{
	public sealed partial class PropertyDoorInteraction
	{
		partial void UseOnHost( Connection caller )
		{
			var manager = global::GameManager.Current;
			if ( manager is null || manager.Scene != Scene ) return;
			manager.TryUsePropertyDoor( caller, this );
		}

		partial void LockStateOnHost( Connection caller, bool locked )
		{
			var manager = global::GameManager.Current;
			if ( manager is null || manager.Scene != Scene ) return;
			manager.TrySetPropertyDoorLockState( caller, this, locked );
		}
	}
}

public sealed partial class GameManager
{
	internal void TryUsePropertyDoor( Connection caller, PropertyDoorInteraction interaction )
	{
		var scene = Scene;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
			|| !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene
			|| caller is null || !caller.IsActive || caller.Id == Guid.Empty || caller.SteamId.Value == 0
			|| !Connection.All.Contains( caller ) || !ReferenceEquals( Connection.Find( caller.Id ), caller )
			|| !ProfileReady( caller ) || interaction is null || !interaction.IsValid() ) return;

		var id = caller.Id;
		var session = sessions[id];
		var player = FindLivePlayer( caller );
		var controller = player.IsValid() ? player.Controller : null;
		if ( !player.IsValid() || !player.Active || !(player.Health > 0) || !controller.IsValid() || !controller.Active
			|| !ReferenceEquals( player.Controller, controller )
			|| player.Network.Owner != caller || !IsCurrentPlayerData( player.PlayerData, caller ) ) return;

		var target = interaction.GameObject;
		if ( !interaction.TryResolveHostDoor( out var door, out var marker ) ) return;

		bool CurrentRequest()
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
				|| Scene != scene || scene != Game.ActiveScene || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| caller.Id != id || !caller.IsActive || !Connection.All.Contains( caller )
				|| !ReferenceEquals( Connection.Find( id ), caller ) || sessions.GetValueOrDefault( id ) != session
				|| !ProfileReady( caller ) || !player.IsValid() || !player.Active || !(player.Health > 0)
				|| FindLivePlayer( caller ) != player || player.Network.Owner != caller || !controller.IsValid()
				|| !controller.Active || !ReferenceEquals( player.Controller, controller )
				|| !IsCurrentPlayerData( player.PlayerData, caller ) || !interaction.IsValid() || !interaction.Active
				|| interaction.GameObject != target || !target.IsValid() || target.IsDestroyed || !target.Active
				|| target.Scene != scene || !interaction.TryResolveHostDoor( out var currentDoor, out var currentMarker )
				|| !ReferenceEquals( currentDoor, door ) || !ReferenceEquals( currentMarker, marker ) ) return false;
			return !door.IsProxy && !door.IsUsable && !door.IsLocked && door.LinkedDoor is null;
		}

		bool ExactAim()
		{
			if ( !CurrentRequest() ) return false;
			var eye = player.EyeTransform;
			var origin = eye.Position;
			if ( !(origin.Distance( player.WorldPosition ) <= 100) ) return false;
			var hit = scene.Trace.Ray( origin, origin + eye.Forward * 110 )
				.IgnoreGameObjectHierarchy( player.GameObject ).Run();
			return hit.Hit && !hit.StartedSolid && ReferenceEquals( hit.GameObject, target )
				&& origin.Distance( hit.HitPosition ) <= 110 && CurrentRequest();
		}

		// Recheck both the physical aim and policy after the first complete pass. The final
		// authorization is followed only by the side-effect-free current-request guard.
		if ( !ExactAim() || !Rp.Property.CanUse( caller, target ) || !ExactAim()
			|| !Rp.Property.CanUse( caller, target ) || !CurrentRequest() ) return;
		door.Toggle( player.GameObject );
	}

	partial void LogDoorLock( Connection caller, GameObject door, bool locked );
	internal void TrySetPropertyDoorLockState( Connection caller, PropertyDoorInteraction interaction, bool locked )
	{
		var scene = Scene;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
			|| !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene
			|| caller is null || !caller.IsActive || caller.Id == Guid.Empty || caller.SteamId.Value == 0
			|| !Connection.All.Contains( caller ) || !ReferenceEquals( Connection.Find( caller.Id ), caller )
			|| !ProfileReady( caller ) || interaction is null || !interaction.IsValid() ) return;

		var id = caller.Id;
		var session = sessions[id];
		var player = FindLivePlayer( caller );
		var controller = player.IsValid() ? player.Controller : null;
		if ( !player.IsValid() || !player.Active || !(player.Health > 0) || !controller.IsValid() || !controller.Active
			|| !ReferenceEquals( player.Controller, controller )
			|| player.Network.Owner != caller || !IsCurrentPlayerData( player.PlayerData, caller ) ) return;

		var target = interaction.GameObject;
		if ( !interaction.TryResolveHostLockDoor( out var door, out var marker ) ) return;

		bool CurrentRequest()
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
				|| Scene != scene || scene != Game.ActiveScene || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
				|| caller.Id != id || !caller.IsActive || !Connection.All.Contains( caller )
				|| !ReferenceEquals( Connection.Find( id ), caller ) || sessions.GetValueOrDefault( id ) != session
				|| !ProfileReady( caller ) || !player.IsValid() || !player.Active || !(player.Health > 0)
				|| FindLivePlayer( caller ) != player || player.Network.Owner != caller || !controller.IsValid()
				|| !controller.Active || !ReferenceEquals( player.Controller, controller )
				|| !IsCurrentPlayerData( player.PlayerData, caller ) || !interaction.IsValid() || !interaction.Active
				|| interaction.GameObject != target || !target.IsValid() || target.IsDestroyed || !target.Active
				|| target.Scene != scene || !interaction.TryResolveHostLockDoor( out var currentDoor, out var currentMarker )
				|| !ReferenceEquals( currentDoor, door ) || !ReferenceEquals( currentMarker, marker ) ) return false;
			return !door.IsProxy && !door.IsUsable && door.LinkedDoor is null
				&& door.State == Sandbox.Mapping.Door.DoorState.Closed;
		}

		bool ExactAim()
		{
			if ( !CurrentRequest() ) return false;
			var eye = player.EyeTransform;
			var origin = eye.Position;
			if ( !(origin.Distance( player.WorldPosition ) <= 100) ) return false;
			var hit = scene.Trace.Ray( origin, origin + eye.Forward * 110 )
				.IgnoreGameObjectHierarchy( player.GameObject ).Run();
			return hit.Hit && !hit.StartedSolid && ReferenceEquals( hit.GameObject, target )
				&& origin.Distance( hit.HitPosition ) <= 110 && CurrentRequest();
		}

		if ( !ExactAim() || !Rp.Property.CanLock( caller, target ) || !ExactAim()
			|| !Rp.Property.CanLock( caller, target ) || !CurrentRequest() ) return;
		if ( door.IsLocked != locked ) door.IsLocked = locked;
		LogDoorLock( caller, target, locked );
	}
}
#endif
