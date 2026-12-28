using DarkRPNext;

// The host side of the HUD's pay timer (GameManager.PayClock.cs). Each player is told only their own payday, when it
// changes: the first one after joining, a new job, each payment, a settings reload, and "no timer" when pay stops.
// A player may also ask for it again, once a second.
public sealed partial class GameManager
{
	// What each connection was last told, on the host's clock.
	private readonly Dictionary<Guid, (double Due, int Interval)> payClockSent = new();
	private readonly Dictionary<Guid, double> payClockNextRequest = new();

	private static (double Due, int Interval) PayClockOf( Session session ) =>
		session.Salary is { } salary && salary.TryReadClock( out var due, out var interval ) ? (due, interval) : default;

	private void PayClockOnHost( Connection caller )
	{
		if ( caller is null || !Application.IsDedicatedServer || !Networking.IsHost
			|| !sessions.TryGetValue( caller.Id, out var session ) ) return;
		var now = RealTime.NowDouble;
		if ( payClockNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return;
		payClockNextRequest[caller.Id] = now + 1;
		SendPayClock( caller.Id, session, PayClockOf( session ), now );
	}

	internal void PushPayClocks()
	{
		var now = RealTime.NowDouble;
		foreach ( var (id, session) in sessions )
		{
			var clock = PayClockOf( session );
			// A player never told anything already shows no timer.
			if ( payClockSent.TryGetValue( id, out var sent ) ? sent == clock : clock.Interval == 0 ) continue;
			SendPayClock( id, session, clock, now );
		}
		foreach ( var gone in payClockSent.Keys.Where( x => !sessions.ContainsKey( x ) ).ToArray() ) payClockSent.Remove( gone );
		foreach ( var gone in payClockNextRequest.Keys.Where( x => !sessions.ContainsKey( x ) ).ToArray() ) payClockNextRequest.Remove( gone );
	}

	private void SendPayClock( Guid id, Session session, (double Due, int Interval) clock, double now )
	{
		var owner = session.Owner;
		if ( owner is null || !owner.IsActive ) return;
		payClockSent[id] = clock;
		var left = clock.Interval > 0 ? (float)Math.Max( 0, clock.Due - now ) : 0;
		using ( Rpc.FilterInclude( owner ) )
			ReceivePayClock( id, left, clock.Interval );
	}
}

namespace DarkRPNext
{
	/// <summary>Once a second, after the salary tick has had its turn.</summary>
	internal sealed class DrnPayClockSystem : GameObjectSystem
	{
		private double next;

		public DrnPayClockSystem( Scene scene ) : base( scene ) =>
			Listen( Stage.FinishUpdate, 0, Push, "DarkRP Next pay clock" );

		private void Push()
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || RealTime.NowDouble < next ) return;
			next = RealTime.NowDouble + 1;
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.PushPayClocks();
		}
	}
}
