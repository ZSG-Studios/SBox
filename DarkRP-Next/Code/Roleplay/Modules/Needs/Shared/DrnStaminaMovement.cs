using System;
using Sandbox.Movement;

namespace DarkRPNext;

/// <summary>
/// Limits sprint and jump by stamina on top of Sandbox's <see cref="PlayerController"/>, without editing it.
/// Added at run time to the local player by <see cref="DrnStaminaSystem"/>; never saved in a scene or prefab.
/// Movement is simulated on the owner, so this runs only there: it predicts stamina with the shared
/// <see cref="StaminaMeter"/>, reports sprint time and jumps to the host and takes the host's value from
/// DrnSurvival. While exhausted it lowers <c>RunSpeed</c> to <c>WalkSpeed</c> and drops the jump
/// input before the controller reads it. While Food or Water is low or empty it scales walk, run and crouch
/// speed by <c>DrnSurvival.MoveSpeedPercent</c>. It puts the controller's own speeds back afterwards.
/// </summary>
[Hide]
public sealed class DrnStaminaMovement : Component, PlayerController.IEvents
{
#if !SERVER
	private const float ReportInterval = 0.25f;

	// The controller's own speeds, taken before we change them, and the values we last wrote. NaN = not applied.
	private float baseWalk, baseRun, baseDucked;
	private float appliedWalk = float.NaN, appliedRun = float.NaN, appliedDucked = float.NaN;
	private float pendingSprint;
	private int pendingJumps;
	private float sinceReport;

	private PlayerController Controller => GetComponent<PlayerController>();

	private static bool SurvivalActive => DrnSurvival.Available && DrnSurvival.Enabled( DrnNeed.Stamina );

	void PlayerController.IEvents.PreInput()
	{
		if ( IsProxy || !SurvivalActive ) return;
		if ( !DrnSurvival.Meter.CanJump( DrnSurvival.Rules ) ) Input.Clear( "jump" );
	}

	void PlayerController.IEvents.OnJumped()
	{
		if ( IsProxy || !SurvivalActive ) return;
		DrnSurvival.Meter.Spend( 0, 1, DrnSurvival.Rules );
		pendingJumps++;
		DrnSurvival.StaminaMoved();
	}

	protected override void OnUpdate()
	{
		if ( IsProxy ) return;
		var controller = Controller;
		if ( !controller.IsValid() ) return;
		if ( !SurvivalActive )
		{
			// Food and water can still slow the player while stamina is off.
			ApplySpeeds( controller, DrnSurvival.MoveSpeedPercent, false );
			return;
		}

		var dt = Time.Delta;
		var meter = DrnSurvival.Meter;
		var rules = DrnSurvival.Rules;
		var walk = float.IsNaN( appliedWalk ) || controller.WalkSpeed != appliedWalk ? controller.WalkSpeed : baseWalk;
		var horizontal = controller.Velocity.WithZ( 0 ).Length;
		var runHeld = Input.Down( controller.AltMoveButton ) != controller.RunByDefault;
		var sprinting = runHeld && controller.IsOnGround && !controller.IsSwimming && !controller.IsClimbing
			&& controller.Mode is not (SitMoveMode or NoclipMoveMode) && horizontal > walk + 25;

		var before = meter.Value;
		if ( sprinting )
		{
			meter.Spend( dt, 0, rules );
			pendingSprint += dt;
		}
		else meter.Rest( dt, DrnSurvival.RegenPercent, rules );
		DrnSurvival.StaminaTrend = meter.Value < before ? -1 : meter.Value > before ? 1 : 0;

		// Slow down for low food or water, and hold run speed at walk speed while sprinting is not allowed.
		ApplySpeeds( controller, DrnSurvival.MoveSpeedPercent, !meter.CanSprint( rules ) );

		sinceReport += dt;
		if ( sinceReport >= ReportInterval && (pendingSprint > 0 || pendingJumps > 0) )
		{
			GameManager.ReportStamina( (int)MathF.Min( 5000, pendingSprint * 1000 ), Math.Min( 20, pendingJumps ) );
			pendingSprint = 0;
			pendingJumps = 0;
			sinceReport = 0;
		}
		DrnSurvival.StaminaMoved();
	}

	/// <summary>
	/// Write walk, run and crouch speeds as a percentage of the controller's own values, and clamp run to walk when
	/// asked. A value something else changed since our last write becomes the new base, so we never fight it.
	/// </summary>
	private void ApplySpeeds( PlayerController controller, int percent, bool clampRun )
	{
		percent = Math.Clamp( percent, 25, 100 );
		if ( percent >= 100 && !clampRun )
		{
			ReleaseSpeeds( controller );
			return;
		}
		if ( float.IsNaN( appliedWalk ) || controller.WalkSpeed != appliedWalk ) baseWalk = controller.WalkSpeed;
		if ( float.IsNaN( appliedRun ) || controller.RunSpeed != appliedRun ) baseRun = controller.RunSpeed;
		if ( float.IsNaN( appliedDucked ) || controller.DuckedSpeed != appliedDucked ) baseDucked = controller.DuckedSpeed;
		var scale = percent / 100f;
		appliedWalk = baseWalk * scale;
		appliedRun = clampRun ? MathF.Min( baseRun * scale, appliedWalk ) : baseRun * scale;
		appliedDucked = baseDucked * scale;
		controller.WalkSpeed = appliedWalk;
		controller.RunSpeed = appliedRun;
		controller.DuckedSpeed = appliedDucked;
	}

	private void ReleaseSpeeds( PlayerController controller )
	{
		// Only undo our own change. If something else set a new speed meanwhile, keep theirs.
		if ( !float.IsNaN( appliedWalk ) && controller.WalkSpeed == appliedWalk ) controller.WalkSpeed = baseWalk;
		if ( !float.IsNaN( appliedRun ) && controller.RunSpeed == appliedRun ) controller.RunSpeed = baseRun;
		if ( !float.IsNaN( appliedDucked ) && controller.DuckedSpeed == appliedDucked ) controller.DuckedSpeed = baseDucked;
		appliedWalk = appliedRun = appliedDucked = float.NaN;
	}

	/// <summary>Editor dev readout (rp_dev_needs): the speeds this component has written now, against the controller's own.</summary>
	internal string DevReadout()
	{
		if ( Controller is not { } c || !c.IsValid() ) return "no player controller";
		var ours = !float.IsNaN( appliedWalk );
		var sprint = !SurvivalActive || DrnSurvival.Meter.CanSprint( DrnSurvival.Rules );
		var jump = !SurvivalActive || DrnSurvival.Meter.CanJump( DrnSurvival.Rules );
		return $"walk {c.WalkSpeed:0} of {(ours ? baseWalk : c.WalkSpeed):0}, run {c.RunSpeed:0} of {(ours ? baseRun : c.RunSpeed):0}, "
			+ $"sprint {(sprint ? "allowed" : "blocked")}, jump {(jump ? "allowed" : "blocked")}";
	}

	protected override void OnDisabled()
	{
		if ( Controller is { } controller && controller.IsValid() ) ReleaseSpeeds( controller );
	}
#endif
}

/// <summary>Adds <see cref="DrnStaminaMovement"/> to the local player and clears survival state between sessions.</summary>
internal sealed class DrnStaminaSystem : GameObjectSystem
{
	public DrnStaminaSystem( Scene scene ) : base( scene )
	{
#if !SERVER
		DrnStatusEffects.Register( "survival", DrnSurvival.StatusEffects );
		Listen( Stage.StartUpdate, 0, Attach, "Survival stamina" );
#endif
	}

#if !SERVER
	// Static: a world load makes a new system while the connection it serves stays the same.
	private static Guid session;

	/// <summary>Forget another connection's values. A connection's first push can arrive before this system's first
	/// frame, so both call this and whichever comes first resets.</summary>
	internal static void Serve( Guid connection )
	{
		if ( connection == session ) return;
		session = connection;
		DrnSurvival.Reset();
		DrnStatusEffects.ResetSession();
	}

	private void Attach()
	{
		if ( Application.IsDedicatedServer || Scene.IsEditor ) return;
		var local = Connection.Local;
		var current = Networking.IsActive && local is not null ? local.Id : Guid.Empty;
		Serve( current );
		if ( current == Guid.Empty ) return;
		GameManager.Current?.DevSurvivalTick();

		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() || player.IsProxy || player.Scene != Scene || player.GetComponent<DrnStaminaMovement>() is not null ) return;
		var component = player.AddComponent<DrnStaminaMovement>( false );
		component.Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned;
		component.Enabled = true;
	}
#endif
}
