namespace DarkRPNext;

public static partial class DrnBuildRefusals
{
	/// <summary>
	/// Sandbox's tool RPCs refuse a target the caller may not touch (<c>GameObject.HasAccess</c>) before any event fires,
	/// so the player would see nothing. The client reports which object it pressed a targeting tool on; the host repeats
	/// Sandbox's own check and, only when it fails, sends the reason: <see cref="DrnBuildRefusal.CityProperty"/> for a city
	/// object (DrnCityLock), otherwise <see cref="DrnBuildRefusal.NotYours"/>. The client never picks a reason, and the
	/// report grants or changes nothing.
	/// </summary>
	internal static readonly HashSet<string> TargetingModes = new()
	{
		"RemoverTool", "ColourTool", "MaterialTool", "InflatorTool", "WeldTool", "BallSocketTool", "NoCollideTool",
		"ElasticTool", "RopeTool", "SliderTool", "DuplicatorTool"
	};

	private const float ReachSquared = 8192f * 8192f;

	[Rpc.Host]
	internal static void ReportTarget( GameObject target )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( !Networking.IsHost || caller is null || caller.IsHost || !target.IsValid() || target.IsDestroyed ) return;
		var root = target.Root;
		if ( !root.IsValid() || root.Scene != Game.ActiveScene || root.Tags.Has( "world" ) ) return;
		if ( Player.FindForConnection( caller ) is not { } pawn || !pawn.IsValid() || pawn.Health <= 0 ) return;
		var mode = pawn.GetComponent<PlayerInventory>()?.ActiveWeapon is Toolgun gun ? gun.GetCurrentMode() : null;
		if ( mode is null || !TargetingModes.Contains( mode.GetType().Name ) ) return;
		if ( pawn.EyeTransform.Position.DistanceSquared( root.WorldPosition ) > ReachSquared ) return;
		if ( target.HasAccess( caller ) ) return;
		Send( caller, DrnCityLock.IsCity( target ) ? DrnBuildRefusal.CityProperty : DrnBuildRefusal.NotYours );
#endif
	}
}
