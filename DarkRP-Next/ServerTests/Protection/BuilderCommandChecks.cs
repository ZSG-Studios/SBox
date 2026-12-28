#if !ENGINE
using DarkRPNext;

// Exercise the real command handlers with a recording stand-in for the host script.
internal static class DrnSafeguardBridge
{
	internal static bool Online;
	internal static readonly List<(Connection Owner, Connection Peer, string Key, bool Allow)> Calls = [];
	internal static bool Ready( Scene scene ) => Online && scene == Game.ActiveScene;
	internal static bool Change( Connection actor, GameObject target, Connection peer, string key, bool allow )
	{
		if ( !Online ) return false;
		Calls.Add( (actor, peer, key, allow) );
		return true;
	}
	internal static IReadOnlyList<string> Shares( Connection actor, GameObject target ) => Online ? ["first", "second"] : null;
}
internal static class PropSharing
{
	internal static readonly List<(Guid Recipient, Guid Target, string Rows)> Sent = [];
	internal static void ReceiveShares( Guid recipient, Guid target, string rows ) => Sent.Add( (recipient, target, rows) );
}
internal static partial class Rpc
{
	internal sealed class HostAttribute : Attribute { }
	internal static Connection Caller;
}
internal static class Time { internal static double NowDouble; }

public sealed partial class GameManager
{
	private static GameManager Current;
	private readonly Scene Scene = Game.ActiveScene;
	private sealed partial class Session { internal double NextRequest; }
	private readonly Dictionary<Guid,Session> sessions = [];
	private bool ProfileReady( Connection actor ) => actor != null && sessions.ContainsKey( actor.Id );
	private readonly List<(Connection Target,string Text)> messages = [];
	private void Reply( Connection actor, string text ) => messages.Add( (actor,text) );

	internal static void CheckBuilderCommands( Action<bool,string> check )
	{
		Game.ActiveScene = new Scene();
		Current = new GameManager();
		Current.ExerciseBuilders( check );
		Current = null;
	}

	private void ExerciseBuilders( Action<bool,string> check )
	{
		var actor = new Connection( 76561198000000111 );
		Connection.All.Add( actor );
		sessions.Add( actor.Id, new Session() );
		Application.IsDedicatedServer = true;
		Rpc.Caller = actor;
		Time.NowDouble = 1;
		ManageBuilder( "76561198000000112", "axis", "grant" );
		ConfirmBuilder( Guid.NewGuid().ToString( "N" ) );
		check( messages.Count == 1 && messages[0] == (actor, "Safeguard is not ready."), "no grant, reply only to caller, throttled" );
		Time.NowDouble = 2;
		ConfirmBuilder( Guid.NewGuid().ToString( "N" ) );
		check( messages.Count == 2 && messages[1] == (actor, "No matching builder request.") && DrnSafeguardBridge.Calls.Count == 0,
			"confirmation cannot create access" );
		var peer = new Connection( 76561198000000112 );
		Connection.All.Add( peer );
		sessions.Add( peer.Id, new Session() );
		DrnSafeguardBridge.Online = true;
		Time.NowDouble = 3;
		ManageBuilder( "76561198000000112", "axis", "grant" );
		var code = sessions[actor.Id].Builder.Code.ToString( "N" );
		check( DrnSafeguardBridge.Calls.Count == 0, "preview grants nothing" );
		Time.NowDouble = 4;
		ConfirmBuilder( code );
		check( DrnSafeguardBridge.Calls.Single() == (actor, peer, "axis", true), "confirmation grants the reviewed action only" );
		ManageBuilder( "76561198000000112", "axis", "revoke" );
		check( DrnSafeguardBridge.Calls.Last() == (actor, peer, "axis", false), "withdrawal bypasses ordinary cooldown" );
		Time.NowDouble = 5;
		ConfirmBuilder( code );
		check( DrnSafeguardBridge.Calls.Count == 2, "replay cannot restore a revoked grant" );
		Time.NowDouble = 6;
		ManageBuilder( "76561198000000112", "collisions", "grant" );
		code = sessions[actor.Id].Builder.Code.ToString( "N" );
		sessions[peer.Id] = new Session();
		Time.NowDouble = 7;
		ConfirmBuilder( code );
		check( DrnSafeguardBridge.Calls.Count == 2, "replacement session invalidates the offer" );
		var prop = new GameObject { Scene = Scene };
		prop.Item = new Ownable { GameObject = prop, Owner = actor };
		Time.NowDouble = 8;
		ChangePropShare( actor, prop, peer.Id, PropAction.Collisions, true );
		check( DrnSafeguardBridge.Calls.Last() == (actor, peer, "collisions", true), "an owner shares one of their props" );
		DrnSafeguardBridge.Calls.RemoveAt( 2 );
		PropSharing.Sent.Clear();
		SendPropShares( actor, prop );
		check( PropSharing.Sent.Single() == (actor.Id, prop.Id, "first\nsecond"), "an owner is told what is shared on their prop" );
		SendPropShares( peer, prop );
		check( PropSharing.Sent.Count == 1, "nobody else is told" );
		for ( var i = 0; i < 10; i++ ) SendPropShares( actor, prop );
		check( PropSharing.Sent.Count == 4, "reads are paced to four a second" );
		Time.NowDouble = 20;
		SendPropShares( actor, prop );
		check( PropSharing.Sent.Count == 5, "and resume after the second" );
		Connection.All.Remove( peer );
		DrnSafeguardBridge.Online = false;
		DrnSafeguardBridge.Calls.Clear();
		Rpc.Caller = null;
		Connection.All.Remove( actor );
		Application.IsDedicatedServer = false;
	}
}
#endif
