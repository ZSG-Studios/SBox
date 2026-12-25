using System.Reflection;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( "FAIL " + label );
		checks++;
	}

	var me = Connection.Local = new( "Me" );
	var bob = new Connection( "Bob" );
	var server = new Connection( "Server" ) { IsHost = true };
	Connection.All.AddRange( [me, bob, server] );
	var prop = new GameObject { Item = new Ownable { Owner = me } };
	RealTime.Now = 100;

	Menu Card( GameObject target )
	{
		var root = new Menu( "", true );
		typeof( PropSharing ).GetMethod( "Build", BindingFlags.Static | BindingFlags.NonPublic )
			.Invoke( null, [new ContextMenuBuilder( target, root )] );
		return root;
	}
	Menu Share() => Card( prop ).Items.Single();
	Menu Of( string name ) => Share().Items.Single( m => m.Text == name );
	Menu Option( string player, string start ) => Of( player ).Items.Single( m => m.Text.StartsWith( start ) );
	void Answer( params (string Scope, Connection Who, string Right, int Seconds)[] rows ) => PropSharing.ReceiveShares( me.Id, prop.Id,
		string.Join( "\n", rows.Select( r => $"{r.Scope}.{r.Who.Id:D}.{r.Right}={r.Seconds}" ) ) );

	Check( Card( new GameObject { Item = new Ownable { Owner = bob } } ).Items.Count == 0, "another player's prop offers no sharing" );
	Check( !Share().Items.Any( m => m.Text is "Me" or "Server" ), "neither you nor a dedicated server's own connection is listed" );
	Check( Option( "Bob", "Allow keypad" ).Text == "Allow keypad" && Option( "Bob", "Revoke keypad" ).Enabled,
		"before the host answers nothing is claimed and Revoke stays offered" );

	Answer( ("prop", bob, "keypad", 252), ("trust", bob, "locks", 3700) );
	Check( Option( "Bob", "Renew keypad" ).Text == "Renew keypad (on, 4:12 left)", "a share on this prop shows its time left" );
	Check( Option( "Bob", "Allow axis locks" ).Text == "Allow axis locks (on for all builds, 1h 01m left)", "an all-builds grant says so" );
	Check( Option( "Bob", "Revoke keypad" ).Enabled && !Option( "Bob", "Revoke axis locks" ).Enabled
		&& !Option( "Bob", "Revoke collisions" ).Enabled, "Revoke is offered only for a share on this prop" );

	RealTime.Now = 112;
	Check( Option( "Bob", "Renew keypad" ).Text == "Renew keypad (on, 4:00 left)", "the time counts down between answers" );
	RealTime.Now = 400;
	Check( Option( "Bob", "Allow keypad" ).Text == "Allow keypad" && !Option( "Bob", "Revoke keypad" ).Enabled, "an expired share reads as off" );

	RealTime.Now = 500;
	Answer( ("prop", bob, "collisions", 60) );
	PropSharing.ReceiveShares( Guid.NewGuid(), prop.Id, "" );
	PropSharing.ReceiveShares( me.Id, prop.Id, null );
	Check( PropSharing.SecondsLeft( prop, bob.Id, PropAction.Collisions ) == 60, "a reply for someone else or an empty one changes nothing" );
	Answer();
	Check( PropSharing.SecondsLeft( prop, bob.Id, PropAction.Collisions ) == 0 && PropSharing.Known( prop ), "a later answer replaces the earlier one" );
	PropSharing.ReceiveShares( me.Id, prop.Id, $"other.{bob.Id}.keypad=9\nprop.x.keypad=9\nprop.{bob.Id}.keypad=x\nprop.{bob.Id}.fly=9\njunk" );
	Check( PropSharing.SecondsLeft( prop, bob.Id, PropAction.Keypad ) == 0, "rows that are not Safeguard's grants are ignored" );

	DrnDevSession.Active = true;
	var change = typeof( PropSharing ).GetMethod( "Send", BindingFlags.Static | BindingFlags.NonPublic );
	change.Invoke( null, [prop, PropSharing.StandIn, PropAction.Keypad, true] );
	Check( Option( "Test player (dev)", "Renew keypad" ).Text == "Renew keypad (on, 10:00 left)", "the editor stand-in shows a share and its time" );
	change.Invoke( null, [prop, PropSharing.StandIn, PropAction.Keypad, false] );
	Check( Option( "Test player (dev)", "Allow keypad" ).Text == "Allow keypad", "and its withdrawal" );
	DrnDevSession.Active = false;
	Check( !Share().Items.Any( m => m.Text == "Test player (dev)" ), "no stand-in outside the dev session" );

	Player.Playing.Add( server );
	var host = Of( "Server" ).Items.Single();
	Check( host.Text == "The host can't be given a share" && !host.Enabled, "a host who is playing is listed with no action" );

	Console.WriteLine( $"PropShare passed {checks} checks" );
} );

sealed class ContextMenuAttribute : Attribute { public int Order { get; set; } }

sealed class Menu( string text, bool enabled )
{
	public readonly string Text = text;
	public readonly bool Enabled = enabled;
	public readonly List<Menu> Items = [];
}

sealed class ContextMenuBuilder( GameObject target, Menu menu )
{
	public GameObject Target => target;
	public void AddOption( string text, Action action, string icon = null, bool enabled = true ) => menu.Items.Add( new( text, enabled ) );
	public ContextMenuBuilder AddSubmenu( string text, string icon = null )
	{
		var child = new Menu( text, true );
		menu.Items.Add( child );
		return new( target, child );
	}
}

sealed class GameObject
{
	public Guid Id { get; } = Guid.NewGuid();
	public Ownable Item;
	public T GetComponent<T>( bool disabled ) where T : class => Item as T;
	public Player FindPlayer() => null;
}

sealed class Ownable { public Connection Owner; }

sealed class Player
{
	public static readonly List<Connection> Playing = [];
	public static Player FindForConnection( Connection c ) => Playing.Contains( c ) ? new() : null;
}

static class Valid { public static bool IsValid( this object o ) => o is not null; }

sealed class Connection( string name )
{
	public static Connection Local;
	public static readonly List<Connection> All = [];
	public Guid Id { get; } = Guid.NewGuid();
	public string DisplayName => name;
	public bool IsHost { get; init; }
}

static class DrnDevSession { public static bool Active; }
static class Application { public static bool IsDedicatedServer => false; }
static class RealTime { public static float Now; }
enum NetFlags { HostOnly }

static class Rpc
{
	public sealed class HostAttribute : Attribute { }
	public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
}
