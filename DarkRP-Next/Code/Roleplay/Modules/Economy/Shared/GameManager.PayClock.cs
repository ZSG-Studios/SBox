using System;
using Sandbox;

// When the local player's next salary lands, for the HUD's pay timer ring. The host owns the clock
// (GameManager.PayClock.Requests.Server.cs) and pushes it on join, job change, payment and settings reload; the client
// only counts down. It asks for nothing about anyone else.
public sealed partial class GameManager
{
#if !SERVER
	private DarkRPNext.DrnPayClock payClock;
#endif

	/// <summary>
	/// Seconds to the local player's next salary and the pay interval, safe to read every frame. False means no timer to
	/// show: no automatic pay, a job that pays nothing, or the host hasn't said yet. Holds at 0 until the payment lands.
	/// </summary>
	internal static bool TryGetPayClock( out float secondsLeft, out int intervalSeconds )
	{
		secondsLeft = 0;
		intervalSeconds = 0;
#if !SERVER
		var now = RealTime.NowDouble;
		// The editor has no payroll: a 300 s clock, so the ring can be seen there.
		var clock = DarkRPNext.DrnDevSession.Active
			? DarkRPNext.DrnPayClock.From( now, (float)(300 - now % 300), 300 )
			: Current?.payClock ?? default;
		return clock.TryRead( now, out secondsLeft, out intervalSeconds );
#else
		return false;
#endif
	}

	/// <summary>Ask the host to send the clock again, for a ring mounted after it was pushed.</summary>
	internal static void RequestPayClock() => Current?.RequestPayClockRead();

	[Rpc.Host]
	private void RequestPayClockRead()
	{
#if SERVER
		PayClockOnHost( Rpc.Caller );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePayClock( Guid recipient, float secondsLeft, int intervalSeconds )
	{
#if !SERVER
		if ( HasLocalRecipient( recipient ) ) payClock = DarkRPNext.DrnPayClock.From( RealTime.NowDouble, secondsLeft, intervalSeconds );
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>A payday on the reader's own clock. The default value is "no timer".</summary>
	internal readonly record struct DrnPayClock( double Due, int Interval )
	{
		internal static DrnPayClock From( double now, float secondsLeft, int interval ) =>
			interval > 0 && float.IsFinite( secondsLeft ) && secondsLeft >= 0
				? new( now + Math.Min( secondsLeft, interval ), interval ) : default;

		internal bool TryRead( double now, out float secondsLeft, out int interval )
		{
			interval = Interval;
			secondsLeft = Interval > 0 ? (float)Math.Clamp( Due - now, 0, Interval ) : 0;
			return Interval > 0;
		}
	}
}
