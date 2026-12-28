using DarkRPNext;

return GuardedRunner.Run( GameManager.PayClockChecks );

public sealed partial class GameManager
{
	public static void PayClockChecks()
	{
		var checks = 0;
		void Check( bool passed, string what )
		{
			if ( !passed ) throw new Exception( "FAIL: " + what );
			checks++;
		}

		var jobs = new HashSet<string> { "drn.citizen", "drn.courier" };
		var pay = SalaryPolicy.Parse( """{"IntervalSeconds":60,"PayAutomatically":true,"Amounts":{"drn.citizen":25,"drn.courier":40}}""", jobs );
		var scene = new Scene();
		var host = Current = new GameManager { Scene = scene };
		var system = new DrnPayClockSystem( scene );
		var session = new Session();
		var account = Guid.NewGuid();
		host.sessions[session.Owner.Id] = session;
		void Tick( double at ) { RealTime.NowDouble = at; system.Listener(); }
		void Salary( string job, double at, bool consume = false ) =>
			session.Salary.Schedule.TryConsume( 7, account, job, pay, SalaryTaxPolicy.Defaults, jobs, true, at, consume );
		(double Due, int Interval) Told() => host.payClockSent.GetValueOrDefault( session.Owner.Id );

		Tick( 10 );
		Check( Rpc.SentTo.Count == 0, "a player with no salary is told nothing" );
		session.Salary = new();
		Salary( "drn.citizen", 11 );
		Tick( 11 );
		Check( Rpc.SentTo.SequenceEqual( [session.Owner.Id] ) && Told() == (71, 60), "the first payday is sent, to its owner only" );
		Tick( 30 );
		Tick( 75 );
		Check( Rpc.SentTo.Count == 1, "nothing is sent while the payday stands, even when it is overdue" );
		Salary( "drn.citizen", 76, consume: true );
		Tick( 76 );
		Check( Rpc.SentTo.Count == 2 && Told() == (136, 60), "a payment sends the next payday" );
		Salary( "drn.courier", 80 );
		Tick( 80 );
		Check( Rpc.SentTo.Count == 3 && Told() == (140, 60), "a job change sends its payday" );
		session.Salary = null;
		Tick( 82 );
		Check( Rpc.SentTo.Count == 4 && Told() == (0, 0), "stopped pay sends no timer" );
		Tick( 84 );
		Check( Rpc.SentTo.Count == 4, "once" );

		RealTime.NowDouble = 90;
		host.PayClockOnHost( session.Owner );
		host.PayClockOnHost( session.Owner );
		Check( Rpc.SentTo.Count == 5, "a request is answered, at most once a second" );
		host.PayClockOnHost( new Connection() );
		host.PayClockOnHost( null );
		Check( Rpc.SentTo.Count == 5, "a caller without a session is not answered" );
		Application.IsDedicatedServer = false;
		RealTime.NowDouble = 95;
		host.PayClockOnHost( session.Owner );
		Check( Rpc.SentTo.Count == 5, "only a dedicated host answers" );
		Application.IsDedicatedServer = true;

		host.sessions.Clear();
		Tick( 100 );
		Check( host.payClockSent.Count == 0 && host.payClockNextRequest.Count == 0, "a player who left is forgotten" );

		var clock = DrnPayClock.From( 100, 60, 300 );
		Check( clock.TryRead( 130, out var left, out var interval ) && left == 30 && interval == 300, "the client counts down" );
		Check( clock.TryRead( 500, out left, out _ ) && left == 0, "and holds at zero until the next push" );
		Check( DrnPayClock.From( 0, 900, 300 ).TryRead( 0, out left, out _ ) && left == 300, "never more than one interval" );
		Check( !DrnPayClock.From( 0, 0, 0 ).TryRead( 0, out _, out _ ) && !default( DrnPayClock ).TryRead( 0, out _, out _ )
			&& !DrnPayClock.From( 0, float.NaN, 300 ).TryRead( 0, out _, out _ ), "no interval or a bad number is no timer" );
		Console.WriteLine( $"PayClock: {checks} checks passed" );
	}
}
