#if SANDBOX
using DarkRPNext;

/// <summary>
/// Circuit fittings on property doors: who may edit one, and removal with the Remover tool. Circuit's own undo works
/// once, in the session that fitted it, so the owner needs a way that survives a failed undo or a reconnect.
/// </summary>
public static class DrnDoorHardware
{
	/// <summary>Extra veto for the building addons. Anything that is not a downtown door is left to their own checks.</summary>
	public static bool MayEdit( GameObject target, Connection caller )
	{
		if ( !target.IsValid() || !target.Root.IsValid() ) return false;
		if ( target.Root.GetComponent<DowntownDoor>( true ) is not { } door ) return true;
#if SERVER
		return door.CircuitOwner( caller );
#else
		return false;
#endif
	}

	/// <summary>Host: this is a property door itself, nothing on or below it, and the caller holds its title.</summary>
	public static bool OwnsDoor( GameObject target, Connection caller )
	{
#if SERVER
		return target.IsValid() && target.Root == target && target.GetComponent<DowntownDoor>( true ) is { } door && door.CircuitOwner( caller );
#else
		return false;
#endif
	}

	internal static RemoverTool Remover( Player player ) =>
		player.IsValid() && player.Active && player.Health > 0 &&
		player.GetComponent<PlayerInventory>()?.ActiveWeapon is Toolgun gun && gun.IsValid() && gun.Active &&
		gun.Owner == player && gun.GetCurrentMode() is RemoverTool { Active: true } tool ? tool : null;

	[Rpc.Host]
	internal static void RequestRemove( GameObject root )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( caller is null || !root.IsValid() || !DrnCircuitPreview.HasHardware( root ) ||
			root.GetComponent<DowntownDoor>() is not { } door || root.Scene != Game.ActiveScene ||
			GameManager.Current is not { } manager || !manager.AimsAtDowntownDoor( caller, root ) ||
			Remover( Player.FindForConnection( caller ) ) is not { } tool ) return;
		if ( !door.CircuitOwner( caller ) )
		{
			DrnBuildRefusals.Send( caller, DrnBuildRefusal.NotYours );
			return;
		}
		// The same veto and reasons as any other Remover action. Ownership and aim are checked again after it.
		var action = new IToolActionEvents.ActionData { Tool = tool, Input = ToolInput.Primary, Player = caller };
		root.Scene.RunEvent<IToolActionEvents>( x => x.OnToolAction( action ) );
		if ( action.Cancelled || !tool.IsValid() || !door.IsValid() || !door.RemoveCircuit( caller ) ) return;
		var point = tool.TraceSelect();
		if ( point.IsValid() ) tool.ShootEffects( point );
		root.Scene.RunEvent<IToolActionEvents>( x => x.OnPostToolAction(
			new IToolActionEvents.PostActionData { Tool = tool, Input = ToolInput.Primary, Player = caller } ) );
#endif
	}
}

#if !SERVER
/// <summary>Stock Remover never sends a door to the host. Ask for the fitting on the aimed door instead.</summary>
internal sealed class DrnDoorHardwareInput : GameObjectSystem<DrnDoorHardwareInput>
{
	public DrnDoorHardwareInput( Scene scene ) : base( scene )
	{
		if ( !scene.IsEditor ) Listen( Stage.StartUpdate, -80, Tick, "Property door fitting removal" );
	}

	private void Tick()
	{
		if ( Scene != Game.ActiveScene || !Input.Pressed( "attack1" ) ||
			DrnDoorHardware.Remover( Player.FindLocalPlayer() ) is not { } tool ) return;
		var point = tool.TraceSelect();
		if ( !point.IsValid() || point.IsPlayer || point.GameObject is not { } root ||
			root.GetComponent<DowntownDoor>() is null || !DrnCircuitPreview.HasHardware( root ) ||
			!DowntownDoorUse.LocalPawnAims( root ) ) return;
		DrnDoorHardware.RequestRemove( root );
	}
}
#endif
#endif
