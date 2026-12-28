#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Client half of <see cref="DrnBuildRefusals.ReportTarget"/>: when the local player presses a targeting tool's
/// primary, secondary or reload on an object that isn't plainly theirs, ask the host whether Sandbox will refuse it,
/// so a silent refusal (another player's prop, a city object) shows its reason. The host decides; this only asks.
/// </summary>
internal sealed class DrnBuildTargetReport : GameObjectSystem<DrnBuildTargetReport>
{
	public DrnBuildTargetReport( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 50, Check, "DarkRP build target report" );
	}

	private void Check()
	{
		if ( Networking.IsHost || !Networking.IsActive || Input.Suppressed ) return;
		if ( !Input.Pressed( "attack1" ) && !Input.Pressed( "attack2" ) && !Input.Pressed( "reload" ) ) return;
		if ( Player.FindLocalPlayer() is not { } pawn || !pawn.IsValid() ) return;
		if ( pawn.GetComponent<PlayerInventory>()?.ActiveWeapon is not Toolgun gun || gun.GetCurrentMode() is not { } mode ) return;
		if ( !DrnBuildRefusals.TargetingModes.Contains( mode.GetType().Name ) ) return;
		var target = mode.TraceSelect().GameObject;
		if ( !target.IsValid() ) return;
		var root = target.Root;
		if ( root.Tags.Has( "world" ) || root.Tags.Has( "player" ) ) return;
		// Plainly ours: no need to ask.
		if ( root.Components.Get<Ownable>( FindMode.EverythingInSelf ) is { } owner && owner.IsValid()
			&& owner.OwnedBy( Connection.Local.Id ) ) return;
		DrnBuildRefusals.ReportTarget( target );
	}
}
#endif
