// Custody moves: the host decides where a detained player stands, but Sandbox simulates player movement on the owning
// client, so a host-side move of a client-owned pawn is overwritten by the owner. The host sends the destination to the
// owner only (Rpc.FilterInclude), and the owner moves its own pawn. Host-only sender; the client accepts it only for
// itself and only from the host. The editor dev session uses the same client move (GameManager.Government.Dev.cs).
public sealed partial class GameManager
{
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	private void ReceiveCustodyMove( Guid recipient, Vector3 position, Rotation rotation )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		ApplyLocalCustodyMove( position, rotation );
#endif
	}

#if !SERVER
	/// <summary>Move the local player's own pawn (the owner simulates its movement) and stop it.</summary>
	private static bool ApplyLocalCustodyMove( Vector3 position, Rotation rotation )
	{
		if ( !position.IsFinite || !rotation.IsFinite ) return false;
		if ( Player.FindLocalPlayer() is not { } player || !player.IsValid() || player.IsProxy ) return false;
		var actor = player.GameObject;
		actor.WorldPosition = position;
		actor.WorldRotation = rotation;
		actor.Transform.ClearInterpolation();
		if ( player.Controller is { } controller && controller.IsValid() )
		{
			controller.WishVelocity = Vector3.Zero;
			controller.GroundVelocity = Vector3.Zero;
			if ( controller.Body is { } body && body.IsValid() )
			{
				body.Velocity = Vector3.Zero;
				body.AngularVelocity = Vector3.Zero;
			}
		}
		return true;
	}
#endif
}
