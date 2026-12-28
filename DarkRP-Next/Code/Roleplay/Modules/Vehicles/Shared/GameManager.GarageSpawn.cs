public sealed partial class GameManager
{
	private const float GarageSpawnAhead = 220f;

	/// <summary>
	/// Where the garage puts a car it takes out: flat ground a few metres ahead of the player, facing where they look.
	/// Null when there is no floor or it is too steep. Used by the host and by the editor dev session.
	/// </summary>
	internal static Transform? GarageSpawnPose( Scene scene, Player pawn )
	{
		if ( scene is null || !pawn.IsValid() ) return null;
		var forward = pawn.EyeTransform.Forward.WithZ( 0 );
		if ( forward.IsNearlyZero() ) forward = Vector3.Forward;
		forward = forward.Normal;
		var eye = pawn.EyeTransform.Position;
		var ahead = scene.Trace.Ray( eye, eye + forward * GarageSpawnAhead ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		// A wall that close leaves no room: a car put short of it would come down on top of the player.
		if ( ahead.Hit ) return null;
		var spot = ahead.EndPosition;
		var down = scene.Trace.Ray( spot + Vector3.Up * 64f, spot + Vector3.Down * 512f ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !down.Hit || down.Normal.z < 0.8f ) return null;
		return new Transform( down.EndPosition + Vector3.Up * 16f, Rotation.LookAt( forward ) );
	}

	/// <summary>True when anyone sits in the car or a player or NPC is parented to it.</summary>
	internal static bool GarageSeatsTaken( GameObject root ) =>
		root.GetComponentsInChildren<BaseChair>( true ).Any( seat => seat.IsOccupied )
		|| root.GetComponentsInChildren<PlayerController>( true ).Any();
}
