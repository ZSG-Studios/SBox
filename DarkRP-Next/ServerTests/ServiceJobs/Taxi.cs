// The taxi company: a call, a driver on duty, the metered ride and the fare paid through the business.
using DarkRPNext;

public static class TaxiChecks
{
	public static void Run( GameManager game, Action<bool, string> Check )
	{
		const DrnServiceRefusal Ok = DrnServiceRefusal.None;
		Connection rider = game.Join( 11, "Rider" ), driver = game.Join( 12, "Drive" ), idle = game.Join( 13, "Idle" );
		var settings = game.Settings;
		Businesses.Types["cab"] = "service.taxi";
		Businesses.Fees["fare"] = 50;
		Businesses.PayResult = DrnBusinessRefusal.None;
		Businesses.Paid.Clear();
		Businesses.PaidTo.Clear();
		var at = game.Pawn( rider, default );
		var wheel = game.Pawn( driver, new Vector3( 40, 0, 0 ) );

		Check( game.Call( rider, "cab", 0 ) == DrnServiceRefusal.NoStaff && !game.HasCalls, "taxi: nobody on duty, no NPC driver" );
		Businesses.Duty.Add( (driver, "cab") );
		Check( game.Call( rider, "garage", 0 ) == DrnServiceRefusal.NoBusiness, "taxi: only a taxi company" );
		Check( game.Call( rider, "cab", 0 ) == Ok && game.Call( rider, "cab", 0 ) == DrnServiceRefusal.AlreadyActive, "taxi: one call per rider" );
		var id = game.OpenCall;
		Check( game.AcceptCall( rider, id ) == DrnServiceRefusal.OwnJob && game.AcceptCall( idle, id ) == DrnServiceRefusal.NotOnDuty, "taxi: not your own, on duty only" );
		Check( game.AcceptCall( driver, id ) == Ok && game.AcceptCall( idle, id ) == DrnServiceRefusal.Taken, "taxi: one driver takes it" );
		Check( game.EndFare( driver, 0 ) == DrnServiceRefusal.NotStarted && Businesses.Paid.Count == 0, "taxi: nothing charged before the meter" );
		if ( settings.RequireVehicle ) Check( game.StartFare( driver, 0 ) == DrnServiceRefusal.NotDriving, "taxi: the driver must be driving" );
		game.Driving.Add( wheel );
		at.WorldPosition = new Vector3( settings.StartRange + 100, 0, 0 );
		Check( game.StartFare( driver, 0 ) == DrnServiceRefusal.TooFar, "taxi: the rider must be at the car" );
		at.WorldPosition = default;
		Check( game.StartFare( driver, 0 ) == Ok && game.StartFare( driver, 0 ) == DrnServiceRefusal.AlreadyActive, "taxi: meter started once" );

		var step = Math.Min( 200f, settings.MaxRideSpeed / 2 );
		at.WorldPosition = new Vector3( step, 0, 0 );
		wheel.WorldPosition = at.WorldPosition;
		game.Advance( 1 );
		Check( game.Metered == step, "taxi: a ride in the car is metered" );
		at.WorldPosition = new Vector3( 1000000, 0, 0 );
		wheel.WorldPosition = at.WorldPosition;
		game.Advance( 2 );
		Check( game.Metered == step, "taxi: a teleport is not metered" );
		at.WorldPosition = new Vector3( 1000000 + step, 0, 0 );
		wheel.WorldPosition = new Vector3( 1000000 + settings.RideRange + 1000, 0, 0 );
		game.Advance( 3 );
		Check( game.Metered == step, "taxi: nothing metered while the rider is out of the car" );

		var fare = DrnServiceRules.Fare( 50, settings.FarePerThousandUnits, settings.FarePerMinute, settings.MinFare, settings.MaxFare, step, 60 )!.Value;
		Businesses.PayResult = DrnBusinessRefusal.Unavailable;
		Check( game.EndFare( driver, 60 ) == DrnServiceRefusal.Unavailable && game.HasCalls, "taxi: an unreachable ledger keeps the ride" );
		Businesses.PayResult = DrnBusinessRefusal.None;
		Check( game.EndFare( rider, 60 ) == Ok && !game.HasCalls && Businesses.PaidTo.Single() == ("cab", driver, rider, fare), "taxi: the rider pays the company, the driver is the performer" );
		Check( game.EndFare( driver, 61 ) == DrnServiceRefusal.NoSuchJob && Businesses.Paid.Count == 1, "taxi: paid once" );

		at.WorldPosition = default;
		wheel.WorldPosition = default;
		game.Call( rider, "", 100 );
		Check( game.AcceptCall( driver, game.OpenCall ) == Ok && game.CancelCall( driver, 100 ) == Ok && game.HasCalls && game.AcceptCall( driver, game.OpenCall ) == Ok, "taxi: a driver who drops it reopens it" );
		Businesses.Duty.Remove( (driver, "cab") );
		game.Advance( 101 );
		Businesses.Duty.Add( (driver, "cab") );
		Check( game.HasCalls && game.AcceptCall( driver, game.OpenCall ) == Ok, "taxi: a driver going off duty reopens it" );
		Check( game.CancelCall( rider, 102 ) == Ok && !game.HasCalls && game.CancelCall( rider, 102 ) == DrnServiceRefusal.NoSuchJob, "taxi: the rider withdraws it" );
		game.Call( rider, "cab", 200 );
		game.Advance( 201 + settings.CallSeconds );
		Check( !game.HasCalls, "taxi: an unanswered call lapses" );

		Businesses.Paid.Clear();
		game.Call( rider, "cab", 1000 ); game.AcceptCall( driver, game.OpenCall ); game.StartFare( driver, 1000 );
		game.Advance( 1001 + settings.MaxRideMinutes * 60d );
		Check( !game.HasCalls && Businesses.Paid.Count == 1, "taxi: a ride at its time limit is charged" );
		Businesses.Paid.Clear();
		game.Call( rider, "cab", 9000 ); game.AcceptCall( driver, game.OpenCall ); game.StartFare( driver, 9000 );
		rider.IsActive = false;
		game.Advance( 9001 );
		Check( !game.HasCalls && Businesses.Paid.Count == 0, "taxi: a rider who leaves is not charged" );
		rider.IsActive = true;
	}
}

public sealed partial class GameManager
{
	private readonly Dictionary<Guid, TaxiCall> taxiCalls = new();
	private readonly Dictionary<Connection, Player> pawns = new();
	public readonly HashSet<Player> Driving = new();
	private Player ServicePawn( Connection c ) => c is not null && pawns.TryGetValue( c, out var p ) ? p : null;
	private object DrivenVehicle( Player p ) => Driving.Contains( p ) ? p : null;
	internal ServicesPolicy Settings => ServicesSettings;
	public Player Pawn( Connection c, Vector3 at ) => pawns[c] = new Player { WorldPosition = at };
	public DrnServiceRefusal Call( Connection c, string business, double now ) => TaxiCallOnHost( c, ServicePawn( c ), business, now );
	public DrnServiceRefusal AcceptCall( Connection c, Guid id ) => TaxiAcceptOnHost( c, id );
	public DrnServiceRefusal CancelCall( Connection c, double now ) => TaxiCancelOnHost( c, now );
	public DrnServiceRefusal StartFare( Connection c, double now ) => FareStartOnHost( c, ServicePawn( c ), now );
	public DrnServiceRefusal EndFare( Connection c, double now ) => FareEndOnHost( c, now, out _ );
	public void Advance( double now ) => AdvanceTaxis( now );
	public Guid OpenCall => taxiCalls.Keys.Single();
	public bool HasCalls => taxiCalls.Count > 0;
	public float Metered => taxiCalls.Values.Single().Metered;
}
