#if !ENGINE
using DarkRPNext;
using DarkRPNext.Api;

// Only the command transport, profile readiness and reply sink are simulated here.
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
		const long account = 76561198000000111, guest = 76561198000000112;
		const string axis = "axis", collision = "collisions";
		const PropAction locks = PropAction.AxisLocks;
		var system = new PropProtection( Scene );
		Global.IConnectionEvents events = system;
		RealTime.NowDouble = 2000;
		Application.IsDedicatedServer = true;
		var saved = RpConfig.Current;
		Connection Join( long id )
		{
			var actor = new Connection( id );
			Connection.All.Add( actor );
			sessions.Add( actor.Id, new Session() );
			events.OnPlayerJoined( new PlayerData { Owner = actor } );
			return actor;
		}
		void Leave( Connection actor )
		{
			events.OnPlayerLeft( new PlayerData { Owner = actor } );
			Connection.All.Remove( actor );
			sessions.Remove( actor.Id );
		}
		var owner = Join( account );
		var builder = Join( guest );
		var observer = Join( guest + 1 );
		var target = new GameObject { Scene = Scene };
		var shared = new GameObject { Scene = Scene };
		target.SetParent( Scene );
		shared.SetParent( Scene );
		system.TrackSpawn( target, owner );
		system.TrackSpawn( shared, owner );
		string Call( Connection caller, Action action, double advance = 0.25 )
		{
			Rpc.Caller = caller;
			Time.NowDouble += advance;
			messages.Clear();
			action();
			if ( messages.Count == 0 ) return null;
			if ( messages.Single().Target != caller ) throw new Exception( "builder reply target" );
			return messages.Single().Text;
		}
		bool Allowed( PropAction right = locks ) => Rp.Props.Can( builder, target, right );
		string Offer( string action = axis )
		{
			var prompt = Call( owner, () => ManageBuilder( guest.ToString(), action, "grant" ) );
			var code = prompt.Split( "rp_builder_confirm " ).Last().Split( ' ' )[0];
			if ( !Guid.TryParseExact( code, "N", out _ ) || !prompt.Contains( guest.ToString() )
				|| !prompt.Contains( "current and future" ) ) throw new Exception( "missing builder confirmation scope" );
			return code;
		}
		string Confirm( Connection actor, string code ) => Call( actor, () => ConfirmBuilder( code ) );
		bool Granted( string code ) => Confirm( owner, code ).StartsWith( "Builder right granted" );
		string Revoke( Connection actor ) => Call( actor, () => ManageBuilder( guest.ToString(), axis, "revoke" ) );
		string Clear( Connection actor ) => Call( actor, () => ManageBuilder( "clear" ) );

		check( Call( owner, () => ManageBuilder( account.ToString(), axis, "grant" ) ).StartsWith( "Use " )
			&& Call( owner, () => ManageBuilder( guest.ToString(), "delete", "grant" ) ).StartsWith( "Use " ),
			"builder self and unsupported actions denied" );
		var code = Offer();
		check( !Allowed() && Call( owner, () => ConfirmBuilder( code ), 0 ) == null, "preview grants nothing and cooldown applies" );
		check( Confirm( observer, code ).StartsWith( "No matching" ) && !Allowed(), "observer cannot consume private offer" );
		var latest = Offer();
		check( !Granted( code ) && Granted( latest ) && Allowed() && !Allowed( PropAction.Collisions ),
			"old confirmation cannot consume replacement" );
		check( !Granted( latest ) && Allowed(), "confirmed code cannot replay" );
		check( !Revoke( observer ).StartsWith( "Builder right revoked" ) && Clear( observer ).StartsWith( "No builder" )
			&& Allowed(), "nonowner cannot revoke or clear another ledger" );
		check( Rp.Props.SetGrant( owner, shared, builder, locks, true ) && Granted( Offer( collision ) ),
			"separate object share and second builder action" );
		check( Revoke( owner ).StartsWith( "Builder right revoked" ) && !Allowed() && Allowed( PropAction.Collisions )
			&& Rp.Props.Can( builder, shared, locks ), "owner revoke leaves other action and direct grant" );
		check( Clear( owner ).StartsWith( "Builder grants cleared" ) && !Allowed( PropAction.Collisions )
			&& Rp.Props.Can( builder, shared, locks ), "clear preserves direct grant" );
		code = Offer();
		RealTime.NowDouble += 30;
		check( !Granted( code ) && !Allowed(), "exact thirty second confirmation expiry" );
		code = Offer();
		RpConfig.Current = new RpSettings();
		check( !Granted( code ) && !Allowed(), "identical settings replacement invalidates offer" );
		code = Offer();
		sessions[builder.Id] = new Session();
		check( !Granted( code ) && !Allowed(), "new recipient profile on same connection invalidates offer" );
		code = Offer();
		Leave( builder );
		check( !Granted( code ) && Call( owner, () => ManageBuilder( guest.ToString(), axis, "grant" ) )
			.StartsWith( "Builder grants require" ), "offline recipient cannot receive grant" );
		builder = Join( guest );
		check( !Granted( code ) && !Allowed(), "failed offer stays consumed after return" );
		code = Offer();
		Leave( builder );
		builder = Join( guest );
		check( !Granted( code ) && !Allowed(), "same account recipient reconnect rejects delayed confirm" );
		code = Offer();
		var old = owner;
		Leave( old );
		owner = Join( account );
		check( Confirm( old, code ) == null && !Granted( code ) && !Allowed(), "former and replacement owner cannot redeem old offer" );
		code = Offer();
		RealTime.NowDouble += 29.99;
		check( Granted( code ) && Allowed(), "fresh sessions confirm just before deadline" );
		RpConfig.Current = new RpSettings { MaxPropRecipients = 0 };
		check( Revoke( owner ).StartsWith( "Builder right revoked" ) && !Allowed(), "owner can revoke with grants disabled" );
		RpConfig.Current = saved;
		Leave( owner );
		Leave( builder );
		Leave( observer );
		system.Dispose();
		Application.IsDedicatedServer = false;
	}
}
#endif
