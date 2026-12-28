using DarkRPNext;
using Sandbox.Movement;

// Police equipment (R-49): handcuffs and baton. The weapons only ask; the host decides (Server/GameManager.Police.Server.cs
// and the Arrest action). Results print in chat like a console command.
public sealed partial class GameManager
{
	/// <summary>Send a police action from a weapon; its result prints in the holder's chat.</summary>
	internal static void PoliceWeaponRequest( DrnGovernmentAction action, Guid target, string text ) =>
		Current?.SendGovernmentAction( (byte)action, target, DrnGovernmentWire.Clean( text, 256 ), 0, 0, ConsoleRequest() );

	/// <summary>The host's stun, for the struck player's own client only.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	private void ReceiveStun( Guid recipient, int seconds )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || seconds is < 1 or > 10 ) return;
		DrnStun.Until = RealTime.Now + seconds;
#endif
	}
}

/// <summary>Local stun state: while stunned the local player cannot move, jump or attack. Display and movement only.</summary>
public static class DrnStun
{
	internal static float Until { get; set; }

	/// <summary>Seconds of stun left for the local player (HUD may show it).</summary>
	public static float SecondsLeft => System.Math.Max( 0f, Until - RealTime.Now );
}

/// <summary>
/// Holds the local player still while <see cref="DrnStun"/> is active, on top of Sandbox's <see cref="PlayerController"/>
/// without editing it. Added at run time to the local player only, never networked, saved or cloned.
/// </summary>
[Hide]
public sealed class DrnStunMovement : Component, PlayerController.IEvents
{
#if !SERVER
	void PlayerController.IEvents.PreInput()
	{
		if ( IsProxy || DrnStun.SecondsLeft <= 0 ) return;
		Input.AnalogMove = Vector3.Zero;
		Input.Clear( "jump" );
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
	}
#endif
}

internal sealed class DrnStunSystem : GameObjectSystem
{
	public DrnStunSystem( Scene scene ) : base( scene )
	{
#if !SERVER
		Listen( Stage.StartUpdate, 0, Attach, "Police stun" );
#endif
	}

#if !SERVER
	private void Attach()
	{
		if ( Application.IsDedicatedServer || Scene.IsEditor ) return;
		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() || player.IsProxy || player.Scene != Scene || player.GetComponent<DrnStunMovement>() is not null ) return;
		var component = player.AddComponent<DrnStunMovement>( false );
		component.Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned;
		component.Enabled = true;
	}
#endif
}
