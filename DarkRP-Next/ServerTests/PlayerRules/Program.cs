using DarkRPNext.Client;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string name )
	{
		checks++;
		if ( !ok ) throw new Exception( name );
	}

	// D-41: stamina and need speed limits on Sandbox's controller.
	var body = new Sandbox.GameObject();
	var controller = new PlayerController { GameObject = body, Velocity = new() { x = 320 } };
	var movement = new DrnStaminaMovement { GameObject = body };
	body.Parts.Add( controller );
	body.Parts.Add( movement );
	PlayerController.IEvents events = movement;

	Sandbox.Input.Held.Add( "run" );
	movement.Update();
	Check( controller.RunSpeed == 320 && controller.WalkSpeed == 110 && DrnSurvival.Meter.Value < 100, "sprinting drains and leaves speeds alone" );
	for ( var i = 0; i < 200; i++ ) movement.Update();
	Check( DrnSurvival.Meter.Value == 0 && controller.RunSpeed == 110, "an empty meter holds run speed at walk speed" );
	events.PreInput();
	Check( Sandbox.Input.Cleared.Contains( "jump" ), "no jump while exhausted" );
	Check( GameManager.SprintMs > 7000, "sprint time is reported to the host" );

	Sandbox.Input.Held.Clear();
	controller.Velocity = default;
	for ( var i = 0; i < 100; i++ ) movement.Update();
	Check( controller.RunSpeed == 320, "rest past the recover level gives sprint back" );
	Sandbox.Input.Cleared.Clear();
	events.PreInput();
	Check( Sandbox.Input.Cleared.Count == 0, "jumping is back" );

	var before = DrnSurvival.Meter.Value;
	events.OnJumped();
	Check( DrnSurvival.Meter.Value == before - DrnSurvival.Rules.JumpCost, "a jump costs stamina" );

	DrnSurvival.MoveSpeedPercent = 85;
	movement.Update();
	movement.Update();
	Check( MathF.Abs( controller.WalkSpeed - 93.5f ) < .01f && controller.RunSpeed == 272 && MathF.Abs( controller.DuckedSpeed - 59.5f ) < .01f,
		"low food or water slows walk, run and crouch once, not again each frame" );
	controller.RunSpeed = 400;
	movement.Update();
	Check( controller.RunSpeed == 340, "a speed something else set becomes the new base" );
	DrnSurvival.StaminaOn = false;
	DrnSurvival.MoveSpeedPercent = 70;
	movement.Update();
	Check( controller.WalkSpeed == 77, "needs still slow with stamina switched off" );
	DrnSurvival.MoveSpeedPercent = 100;
	movement.Update();
	Check( controller.WalkSpeed == 110 && controller.RunSpeed == 400 && controller.DuckedSpeed == 70, "speeds are put back" );
	DrnSurvival.MoveSpeedPercent = 70;
	movement.Update();
	movement.Disable();
	Check( controller.WalkSpeed == 110, "removing the component puts speeds back" );
	var proxy = new DrnStaminaMovement { GameObject = body, IsProxy = true };
	proxy.Update();
	Check( controller.WalkSpeed == 110, "another player's pawn is never touched" );

	// U4-15: pinned garage vehicles, per account.
	Check( DrnPlayerSettings.GaragePins().Count == 0 && DrnPlayerSettings.SetGaragePinned( "a", true )
		&& DrnPlayerSettings.GaragePins().Contains( "a" ), "a pin is saved" );
	DrnPlayerSettings.Account = 8;
	Check( DrnPlayerSettings.GaragePins().Count == 0, "another account has its own pins" );
	DrnPlayerSettings.Account = 7;
	Check( DrnPlayerSettings.SetGaragePinned( "a", false ) && DrnPlayerSettings.GaragePins().Count == 0, "unpinning is saved" );
	for ( var i = 0; i < 16; i++ ) DrnPlayerSettings.SetGaragePinned( "v" + i, true );
	Check( !DrnPlayerSettings.SetGaragePinned( "v16", true ) && DrnPlayerSettings.GaragePins().Count == 16, "at most 16 pins" );
	Check( DrnPlayerSettings.SetGaragePinned( "v0", true ), "pinning a pinned vehicle at the limit is fine" );
	Check( !DrnPlayerSettings.SetGaragePinned( "a,b", true ) && !DrnPlayerSettings.SetGaragePinned( "", true ), "bad ids are refused" );
	Sandbox.Game.Cookies.Lost = true;
	Check( !DrnPlayerSettings.SetGaragePinned( "v0", false ), "a write that did not stick is reported" );
	Sandbox.Game.Cookies.Lost = false;
	DrnPlayerSettings.Account = 0;
	Check( DrnPlayerSettings.GaragePins().Count == 0 && !DrnPlayerSettings.SetGaragePinned( "a", true ), "nothing without a joined account" );

	Console.WriteLine( $"PlayerRules: {checks} checks passed" );
} );
