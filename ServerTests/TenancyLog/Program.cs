using DarkRPNext;

var failures = 0;
var count = 0;
void Check( bool ok, string what ) { count++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } }

var owner = new Connection( 1 );
var tenant = new Connection( 2 );
Connection.All.AddRange( new[] { owner, tenant } );
var host = new GameManager();

(string Action, long Actor, long Target, string Detail)[] Ask( Connection who, DrnTenancyAction action, string target,
	long player = 0, int amount = 0, long interval = 0, string text = "" )
{
	DrnAdminLog.Rows.Clear();
	RealTime.NowDouble += 60;
	host.Request( who, (byte)action, target, player, amount, interval, text );
	return DrnAdminLog.Rows.ToArray();
}
bool One( (string Action, long Actor, long Target, string Detail)[] rows, string action, long actor, long target ) =>
	rows.Length == 1 && rows[0].Action == action && rows[0].Actor == actor && rows[0].Target == target;

var rows = Ask( owner, DrnTenancyAction.CreateRoom, "hall", text: "Attic|d1" );
Check( One( rows, "room createroom", 1, 0 ) && rows[0].Detail.StartsWith( "hall" ), "creating a room is logged with its building" );
var room = host.Rooms.State.Rooms.Single().Id;
Check( One( Ask( owner, DrnTenancyAction.Offer, room, 2, 100, 3600 ), "room offer", 1, 2 ), "an offer is logged with who gets it" );
Check( One( Ask( tenant, DrnTenancyAction.Accept, room, 0, 100, 3600 ), "room accept", 2, 0 ), "accepting is logged" );
Check( One( Ask( tenant, DrnTenancyAction.Grant, room, 1, (int)DrnRoomRight.Open ), "room grant", 2, 1 ), "keys are logged" );
Check( Ask( owner, DrnTenancyAction.DeleteRoom, room ).Length == 0, "a refused request is not logged as done" );
Check( Ask( owner, DrnTenancyAction.List, "" ).Length == 0, "looking is not logged" );
host.Fail = true;
Check( Ask( tenant, DrnTenancyAction.EndLease, room ).Length == 0, "a change that was not saved is not logged" );
host.Fail = false;

// The rent tick: the period has passed and the tenant cannot pay, then the grace time runs out.
host.Rooms.State.Leases.Clear();
host.Rooms.State.Leases.Add( new() { Id = "lease", RoomId = room, TenantId = 2, Rent = 100, IntervalSeconds = 3600, PaidUntil = 1 } );
host.Charge = DrnCharge.Insufficient;
host.Rooms.GraceSeconds = 1;
DrnAdminLog.Rows.Clear();
RealTime.NowDouble += 60;
host.TickTenancy();
Check( One( DrnAdminLog.Rows.ToArray(), "room rent overdue", 0, 2 ), "overdue rent is logged" );
host.Rooms.State.Leases.Single().LastTried -= 10;
DrnAdminLog.Rows.Clear();
RealTime.NowDouble += 60;
host.TickTenancy();
Check( One( DrnAdminLog.Rows.ToArray(), "evicted", 0, 2 ), "eviction is logged" );

Console.WriteLine( failures == 0 ? $"TenancyLog passed {count} checks" : $"{failures} of {count} checks FAILED" );
return failures == 0 ? 0 : 1;

namespace Sandbox { }

namespace DarkRPNext
{
	internal enum DrnLogCategory { Property }

	internal static class DrnAdminLog
	{
		internal static readonly List<(string, long, long, string)> Rows = new();
		internal static void Account( DrnLogCategory category, string action, long actor, long target, string detail ) =>
			Rows.Add( (action, actor, target, detail) );
	}
}

public sealed class Connection( long steam )
{
	public static readonly List<Connection> All = new();
	public Guid Id { get; } = Guid.NewGuid();
	public long SteamId => steam;
	public string DisplayName => "Player " + steam;
}

public static class RealTime { public static double NowDouble = 1000; }

public static class Rpc { public static IDisposable FilterInclude( Connection caller ) => new MemoryStream(); }

public sealed partial class GameManager
{
	private const double TenancyTickSeconds = 30;
	private double tenancyNext;
	private readonly Dictionary<Guid, double> tenancyPace = new();
	private readonly Dictionary<long, double> offerPace = new();
	public readonly DrnTenancy Rooms;
	public bool Fail;
	public DrnCharge Charge = DrnCharge.Paid;

	public GameManager() => Rooms = new DrnTenancy( new(), b => 1, b => new[] { "d1", "d2" }, ( from, to, amount, key ) => Charge );

	public void Request( Connection caller, byte action, string target, long player, int amount, long interval, string text ) =>
		TenancyRequestOnHost( caller, Guid.NewGuid(), action, target, player, amount, interval, text );

	private DrnTenancy OpenTenancy() => Rooms;
	private bool SaveTenancy() => !Fail;
	private bool PropertyAccessActor( Connection caller ) => true;
	private object TenancyView( DrnTenancy rooms, long actor ) => new();
	private void ReceiveTenancy( Guid to, Guid request, byte result, string json ) { }
	private void Reply( Connection to, string message ) { }
}
