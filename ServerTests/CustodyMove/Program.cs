// R-78: the client named by the host moves its own pawn there and stops; anyone else, or a broken position, does nothing.
// That the message travels between two machines is the engine's and is not covered.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	var me = Guid.NewGuid();
	var game = new GameManager { Local = me };
	Player Pawn( bool proxy = false ) => Player.Local = new Player { IsProxy = proxy, Controller = new() { Body = new(), WishVelocity = new( 5 ), GroundVelocity = new( 5 ) } };
	var release = new Vector3( 100 );

	var pawn = Pawn();
	pawn.Controller.Body.Velocity = new( 9 );
	game.Receive( me, release, new Rotation() );
	Check( pawn.GameObject.WorldPosition == release && pawn.GameObject.Transform.Cleared == 1, "the named client moves its own pawn there" );
	Check( pawn.Controller.WishVelocity == Vector3.Zero && pawn.Controller.GroundVelocity == Vector3.Zero && pawn.Controller.Body.Velocity == Vector3.Zero, "and stops it" );

	pawn = Pawn();
	game.Receive( Guid.NewGuid(), release, new Rotation() );
	Check( pawn.GameObject.WorldPosition == Vector3.Zero, "a move for another player is ignored" );

	pawn = Pawn( proxy: true );
	game.Receive( me, release, new Rotation() );
	Check( pawn.GameObject.WorldPosition == Vector3.Zero, "a pawn this client does not own is not moved" );

	pawn = Pawn();
	game.Receive( me, new Vector3( float.NaN ), new Rotation() );
	Check( pawn.GameObject.WorldPosition == Vector3.Zero, "a broken position is refused" );

	Player.Local = null;
	game.Receive( me, release, new Rotation() );
	Check( true, "no pawn: nothing happens" );

	Console.WriteLine( $"CustodyMove: {passed} checks passed" );
} );

public static class Rpc { public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } } }
[Flags] public enum NetFlags { HostOnly = 1, Reliable = 2 }
public record struct Vector3( float X )
{
	public static Vector3 Zero => new( 0f );
	public bool IsFinite => float.IsFinite( X );
}
public struct Rotation { public bool IsFinite => true; }
public sealed class Interp { public int Cleared; public void ClearInterpolation() => Cleared++; }
public sealed class GameObject { public Vector3 WorldPosition; public Rotation WorldRotation; public Interp Transform = new(); }
public sealed class Rigidbody { public Vector3 Velocity, AngularVelocity; public bool IsValid() => true; }
public sealed class Controller { public Vector3 WishVelocity, GroundVelocity; public Rigidbody Body; public bool IsValid() => true; }
public sealed class Player
{
	public static Player Local;
	public static Player FindLocalPlayer() => Local;
	public bool IsProxy;
	public Controller Controller;
	public GameObject GameObject = new();
	public bool IsValid() => true;
}
public sealed partial class GameManager
{
	public Guid Local;
	private bool HasLocalRecipient( Guid recipient ) => recipient == Local;
	public void Receive( Guid to, Vector3 position, Rotation rotation ) => ReceiveCustodyMove( to, position, rotation );
}
