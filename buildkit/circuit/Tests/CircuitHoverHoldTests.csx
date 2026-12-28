/// <summary>
/// Flies a Hoverball's rule tick by tick, with a loose load, a ceiling and one or four balls, without the engine's
/// physics. A loose load isn't part of the build: the balls carry the build's weight and the spring has to find the rest.
/// </summary>
public static class CircuitHoverHoldTests
{
	const double Gravity = 850;
	const double Delta = 0.02;
	const double Speed = 100;

	public static string Run()
	{
		var check = new CircuitCheck();
		foreach ( var fresh in new[] { true, false } )
			foreach ( var count in new[] { 1, 4 } )
				foreach ( var build in new[] { 20.0, 40.0, 100.0 } )
					Loaded( check, fresh, count, build );
		foreach ( var fresh in new[] { true, false } )
		{
			FromGround( check, fresh );
			Ceiling( check, fresh );
		}
		Pressed( check );
		TooHeavy( check );
		// An old ball climbs with whatever the server's limit lets it lift, each ball for itself.
		foreach ( var build in new[] { 12.0, 15.0, 16.0, 18.0 } ) Loaded( check, false, 1, build );
		Loaded( check, false, 4, 5 );
		HeavyFromGround( check );
		Switched( check );
		return check.Result();
	}

	// A 90 kg load on, Up, release, Up again, load off.
	static void Loaded( CircuitCheck check, bool fresh, int count, double build )
	{
		var name = $"{(fresh ? "new" : "old")}, {count} on {build:0} kg: ";
		var flight = new CircuitHoverFlight( count, fresh, build );
		// The lighter the build under it, the longer the load swings.
		var wait = build < 20 ? 40 : 6;
		flight.Fly( 1, 0 );
		flight.Load = 90;
		flight.Fly( wait, 0 );
		var rest = flight.Z;
		check.True( rest > -Gravity * 90 / build / (flight.Stiffness * flight.Stiffness) - 1, name + $"the load leaves it at {rest:0.0}" );
		for ( var press = 1; press <= 2; press++ )
		{
			flight.Fly( 1, Speed );
			flight.Fly( wait, 0 );
			check.True( Math.Abs( flight.Z - rest - press * Speed ) < 3, name + $"press {press} climbs 100 each: {flight.Z - rest:0.0}" );
		}
		// A tap too short to get it moving must not lower it either.
		flight.Fly( 0.1, Speed );
		flight.Fly( wait, 0 );
		check.True( Math.Abs( flight.Z - rest - 2.1 * Speed ) < 3, name + $"a short tap climbs 10: {flight.Z - rest:0.0}" );
		flight.Load = 0;
		flight.Fly( 8, 0 );
		check.True( Math.Abs( flight.Z - 2.1 * Speed ) < 1, name + $"the load off, it is where Up put it: {flight.Z:0.0}" );
		flight.Fly( 1, -Speed );
		flight.Fly( wait, 0 );
		check.True( Math.Abs( flight.Z - 1.1 * Speed ) < 1, name + $"Down lowers it 100: {flight.Z:0.0}" );
	}

	// Switched on at rest with somebody already on it.
	static void FromGround( CircuitCheck check, bool fresh )
	{
		var flight = new CircuitHoverFlight( 1, fresh, 20 ) { Load = 90, Low = 0 };
		flight.Fly( 0.1, 0 );
		flight.Fly( 3, Speed );
		check.True( flight.Z > 50, $"{(fresh ? "new" : "old")}: lifts a player off the ground, {flight.Z:0.0}" );
	}

	// More than it can lift: Up does nothing, and never lowers it.
	static void TooHeavy( CircuitCheck check )
	{
		var flight = new CircuitHoverFlight( 1, true, 12 );
		flight.Load = 90;
		flight.Fly( 6, 0 );
		var rest = flight.Z;
		for ( var press = 0; press < 5; press++ )
		{
			flight.Fly( 0.1, Speed );
			flight.Fly( 1, 0 );
		}
		check.True( flight.Z > rest - 1, $"new: taps under too much don't drop it: {rest:0.0} to {flight.Z:0.0}" );
	}

	// An old ball under a load it carries, but which its first presses don't move: it lifts off and stays up.
	static void HeavyFromGround( CircuitCheck check )
	{
		var flight = new CircuitHoverFlight( 1, false, 15 ) { Load = 90, Low = 0 };
		flight.Fly( 0.1, 0 );
		flight.Fly( 4, Speed );
		var up = flight.Z;
		check.True( up > 100, $"old: Up lifts 90 kg off the ground on 15 kg, {up:0.0}" );
		flight.Fly( 6, 0 );
		check.True( Math.Abs( flight.Z - up ) < 25, $"and holds it there: {flight.Z:0.0}" );

		flight = new CircuitHoverFlight( 1, false, 15 ) { Load = 90, Low = 0 };
		for ( var press = 0; press < 4; press++ )
		{
			flight.Fly( 1, Speed );
			flight.Fly( 1, 0 );
		}
		check.True( flight.Z > 150, $"old: so do presses of a second, {flight.Z:0.0}" );
	}

	static void Ceiling( CircuitCheck check, bool fresh )
	{
		var name = fresh ? "new: " : "old: ";
		var flight = new CircuitHoverFlight( 1, fresh, 100 ) { High = 0 };
		flight.Fly( 3, Speed );
		flight.Fly( 2, 0 );
		flight.High = double.MaxValue;
		flight.Fly( 4, 0 );
		check.True( Math.Abs( flight.Z ) < 5, name + $"freed after a long press it stays: {flight.Z:0.0}" );

		flight = new CircuitHoverFlight( 1, fresh, 100 ) { High = 0 };
		for ( var tap = 0; tap < 100; tap++ )
		{
			flight.Fly( 0.1, Speed );
			flight.Fly( 0.1, 0 );
		}
		var most = CircuitHoverHold.Lead( Speed, flight.Stiffness, fresh ? Gravity : CircuitHoverFlight.Strongest / CircuitHoverHold.Reserve );
		check.True( flight.Balls[0].Target <= most + 0.01, name + $"taps under a ceiling stay within the lead: {flight.Balls[0].Target:0.0}" );

		// Up into it, then straight to Down: it answers at once.
		flight = new CircuitHoverFlight( 1, fresh, 100 ) { High = 0 };
		flight.Fly( 3, Speed );
		flight.Fly( 0.5, -Speed );
		check.True( flight.Z < -20, name + $"Down answers at once: {flight.Z:0.0}" );
	}

	// What stopped it comes 6 units further down once Up is let go, and is gone after two seconds.
	static void Pressed( CircuitCheck check )
	{
		var flight = new CircuitHoverFlight( 1, true, 100 );
		flight.Fly( 1, 0 );
		flight.High = 14;
		flight.Fly( 2, Speed );
		for ( var tick = 1; tick <= 100; tick++ )
		{
			flight.High = 14 - 6 * Math.Min( 1, tick / 10.0 );
			flight.Fly( 0.02, 0 );
		}
		var low = flight.Z;
		check.True( flight.Balls[0].Load == 0, "new: a press isn't learned as a load" );
		flight.High = double.MaxValue;
		var top = low;
		for ( var tick = 0; tick < 150; tick++ )
		{
			flight.Fly( 0.02, 0 );
			top = Math.Max( top, flight.Z );
		}
		check.True( top - low < 1, $"new: pressed down, then freed, it stays: {low:0.0} to {top:0.0}" );
	}

	// The new rules switched off under a load: what it learned goes.
	static void Switched( CircuitCheck check )
	{
		var flight = new CircuitHoverFlight( 1, true, 100 ) { Load = 90 };
		flight.Fly( 5, 0 );
		check.True( flight.Balls[0].Load > 700, "a new ball learns the load" );
		flight.Learns = false;
		flight.Load = 0;
		flight.Fly( 4, 0 );
		check.True( flight.Balls[0].Load == 0 && Math.Abs( flight.Z ) < 0.5, $"switched to the old rules it forgets it: {flight.Z:0.0}" );
	}
}

/// <summary>One build in the air for <see cref="CircuitHoverHoldTests"/>.</summary>
public sealed class CircuitHoverFlight
{
	/// <summary>The server's limit for one ball.</summary>
	public const double Strongest = 10000;

	public List<CircuitHoverHold> Balls { get; set; } = new();
	public bool Learns { get; set; }
	public double Stiffness { get; set; }
	public double Build { get; set; }
	/// <summary>The mass resting on it.</summary>
	public double Load { get; set; }
	public double Low { get; set; } = double.MinValue;
	public double High { get; set; } = double.MaxValue;
	public double Z { get; set; }
	public double Speed { get; set; }

	public CircuitHoverFlight( int count, bool fresh, double build )
	{
		Learns = fresh;
		Stiffness = fresh ? 10 : 5;
		Build = build;
		for ( var i = 0; i < count; i++ ) Balls.Add( new CircuitHoverHold() );
	}

	/// <summary>Flies <paramref name="seconds"/> with every ball asked to climb.</summary>
	public void Fly( double seconds, double climb )
	{
		for ( var tick = Math.Round( seconds * 50 ); tick > 0; tick-- )
		{
			var push = 0.0;
			foreach ( var ball in Balls )
			{
				ball.Move( climb, Z, Stiffness, 850, 0.02, Learns, Strongest * Balls.Count );
				push += Math.Clamp( (850 + ball.Spring( Z, Speed, Stiffness )) / Balls.Count, -Strongest, Strongest );
			}
			var gain = push * Build / (Build + Load) - 850;
			for ( var step = 0; step < 4; step++ )
			{
				Speed += gain * 0.005;
				Z += Speed * 0.005;
				if ( Z > High && Speed > 0 || Z < Low && Speed < 0 ) Speed = 0;
				Z = Math.Clamp( Z, Low, High );
			}
		}
	}
}
