using DarkRPNext;

/// <summary>Marks the end of what the host sends a player on joining (Core/Server/GameManager.Resend.Server.cs), so the
/// arrival screen can stay until the HUD and menus have it all, and asks for it again when it did not arrive.</summary>
public sealed partial class GameManager
{
#if !SERVER
	private static Connection joinStateOwner;
	private static Scene joinStateScene;

	/// <summary>True once this connection has everything for the city it is in. A reconnect or a world load starts over.</summary>
	public static bool JoinStateReady => Connection.Local is { } local && ReferenceEquals( joinStateOwner, local )
		&& joinStateScene == Game.ActiveScene;

	/// <summary>Lets go of a removed scene, so this static never keeps it in memory.</summary>
	internal static void ForgetJoinState( Scene scene )
	{
		if ( !ReferenceEquals( joinStateScene, scene ) ) return;
		joinStateOwner = null;
		joinStateScene = null;
	}
#endif

	/// <summary>Ask the host to send everything again.</summary>
	internal static void RequestJoinState() => Current?.JoinStateRequest();

	[Rpc.Host]
	private void JoinStateRequest()
	{
#if SERVER
		JoinStateOnHost( Rpc.Caller );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveJoinState( Guid recipient )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		joinStateOwner = Connection.Local;
		joinStateScene = Scene;
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>While a joined client has a pawn but not the end of its join state, asks for it: the host's own push may
	/// have come before the client could take it.</summary>
	internal sealed class DrnJoinStateAsk : GameObjectSystem
	{
		private const int Asks = 12, QuickAsks = 8;

		public DrnJoinStateAsk( Scene scene ) : base( scene )
		{
#if !SERVER
			Listen( Stage.StartUpdate, 1, Ask, "Join state" );
#endif
		}

#if !SERVER
		public override void Dispose()
		{
			GameManager.ForgetJoinState( Scene );
			base.Dispose();
		}

		private int asked;
		private double next;

		private void Ask()
		{
			if ( !Networking.IsClient || Scene.IsEditor || Game.IsOnMenu || GameManager.JoinStateReady || asked >= Asks
				|| Connection.Local is not { IsActive: true } || !Player.FindLocalPlayer().IsValid() || RealTime.Now < next ) return;
			// The first wait lets the push already on its way arrive; then every 0.25 s for two seconds, then 1, 2 and 4 s.
			if ( next > 0 )
			{
				asked++;
				GameManager.RequestJoinState();
			}
			next = RealTime.Now + (asked < QuickAsks ? 0.25 : Math.Min( 4, 1 << (asked - QuickAsks) ));
		}
#endif
	}
}
