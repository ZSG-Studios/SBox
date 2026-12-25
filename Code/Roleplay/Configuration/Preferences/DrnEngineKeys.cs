#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Applies the player's engine keys (<see cref="DrnControlCatalog.Engine"/>) to their s&amp;box actions each frame, before
/// Sandbox and DarkRP Next code reads input. An engine key left on its action's own key is not touched. A moved key
/// clears the action from its old key and presses it from the new one (<c>Input.Clear</c> / <c>Input.SetAction</c>,
/// the calls Sandbox's own seat and camera code use), so everything that reads <c>Input.Pressed( "Use" )</c>,
/// <c>Slot1</c>, <c>SpawnMenu</c> or a vehicle's Forward follows the player's choice; Off clears the action. Walking
/// uses <c>Input.AnalogMove</c>, so when a move key has moved it is rebuilt from the four move actions.
/// Controllers keep the engine's own bindings. Sandbox files are not edited.
/// </summary>
internal sealed class DrnEngineKeys : GameObjectSystem<DrnEngineKeys>
{
	public DrnEngineKeys( Scene scene ) : base( scene ) =>
		// Before CameraViewSystem (-100), so camera bindings and everything after see the rebound actions.
		Listen( Stage.StartUpdate, -200, Apply, "DarkRP Next engine keys" );

	private void Apply()
	{
		if ( Scene.IsEditor || Application.IsDedicatedServer || Scene != Game.ActiveScene ) return;
		try
		{
			if ( DrnPlayerSettings.Saved != null && !Input.UsingController )
			{
				var moved = false;
				foreach ( var definition in DrnControlCatalog.Engine )
				{
					if ( Native( definition ) ) continue;
					var down = DrnControls.EngineDown( definition.Id );
					Input.Clear( definition.EngineAction );
					if ( down ) Input.SetAction( definition.EngineAction, true );
					moved |= definition.Id is DrnControl.MoveForward or DrnControl.MoveBackward or DrnControl.MoveLeft or DrnControl.MoveRight;
				}
				if ( moved ) Input.AnalogMove = Move();
			}
			// Controllers too: their own Drop binding goes through the same host request.
			DropHeldWeapon( Scene );
		}
		catch ( Exception error )
		{
			if ( !warned ) Log.Warning( $"[drn.controls] engine keys not applied: {error.Message}" );
			warned = true;
		}
	}

	private static bool warned;

	// The drop key (DrnControl.Drop, action Drop) asks the host to drop the weapon in the player's hands as a DarkRP Next
	// item drop, which refuses starting tools and job gear. Sandbox's own drop is cleared so a weapon
	// never leaves through both paths. Runs before Sandbox's PlayerInventory reads the action.
	private static void DropHeldWeapon( Scene scene )
	{
		if ( !Input.Pressed( "Drop" ) ) return;
		Input.Clear( "Drop" );
		// The press is taken either way: a menu, dialog, reply reader or typed text is above play and nothing drops.
		if ( Game.IsMainMenuVisible || DrnUsePrompt.OtherUiOwnsHint( scene ) ) return;
		global::GameManager.RequestHeldWeaponDrop( Guid.NewGuid() );
	}

	/// <summary>True when the engine already handles the action: the player never chose a key for it here, or chose the action's own key.</summary>
	private static bool Native( DrnControlDefinition definition )
	{
		// Never chosen here: keep whatever the player set in the game's own controls, so an existing s&box binding still works.
		if ( DrnPlayerSettings.Saved?.Has( definition.SettingId ) != true ) return true;
		var chord = DrnControls.Binding( definition.Id );
		if ( chord.IsOff || chord.Alt ) return false;
		var own = Input.GetButtonOrigin( definition.EngineAction, false );
		return !string.IsNullOrWhiteSpace( own ) && string.Equals( own.Trim(), chord.Key, StringComparison.OrdinalIgnoreCase );
	}

	// +X forward, +Y left, as Input.AnalogMove.
	private static Vector3 Move() => new(
		(Input.Down( "Forward" ) ? 1 : 0) - (Input.Down( "Backward" ) ? 1 : 0),
		(Input.Down( "Left" ) ? 1 : 0) - (Input.Down( "Right" ) ? 1 : 0),
		0 );
}
#endif
