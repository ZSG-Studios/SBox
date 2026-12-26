/// <summary>
/// The height a Hoverball holds and how it moves: numbers only, so a test can fly it tick by tick.
/// </summary>
public sealed class CircuitHoverHold
{
	/// <summary>
	/// How many times the build's own weight a climb may pull with on top of it. 5 lifts a 90 kg player on 18 kg.
	/// </summary>
	public const double Reserve = 5;

	// The correction for a load adds up to this many units of stretched spring, and at most the map's gravity.
	const double MaxLoadStretch = 20;

	// Seconds after a new ball's climb was held back in which the target still follows the build down.
	const double Easing = 0.5;

	/// <summary>The height it holds now.</summary>
	public double Target { get; set; }

	/// <summary>How fast the target really moved this tick.</summary>
	public double Rate { get; set; }

	/// <summary>The push it has learned a load needs.</summary>
	public double Load { get; set; }

	/// <summary>Whether the build couldn't follow this tick, so the target waits for it.</summary>
	public bool Blocked { get; set; }

	// Which way it is climbing, and the target and how far the build hung behind it when that began.
	int heading;
	double from;
	double sag;
	// Where the build was a tick ago.
	double was = double.NaN;
	// Left of the easing, and which way that climb went.
	double easing;
	int eased;

	/// <summary>Holds height <paramref name="z"/> from now on, as if it had just been switched on there.</summary>
	public void Start( double z )
	{
		Target = z;
		Settle();
	}

	/// <summary>Forgets how it was moving and what it carried.</summary>
	public void Settle()
	{
		Rate = 0;
		Load = 0;
		Blocked = false;
		heading = 0;
		from = Target;
		sag = 0;
		was = double.NaN;
		easing = 0;
	}

	/// <summary>
	/// One tick of <paramref name="climb"/> units a second with the build at <paramref name="z"/>. A new ball
	/// <paramref name="learns"/> what a load needs; an old one climbs with all it has, which is
	/// <paramref name="strongest"/>, the acceleration the build's balls can give together.
	/// </summary>
	public void Move( double climb, double z, double stiffness, double gravity, double delta, bool learns, double strongest )
	{
		var way = Math.Sign( climb );
		if ( way != heading )
		{
			// Held back until now, it stays where it got to instead of leaping there once it's free. What a load
			// pulls it down by isn't being held back: it never ends behind where the climb began.
			easing = Blocked && way == 0 && learns ? Easing : 0;
			eased = heading;
			if ( Blocked ) Back( z );
			heading = way;
			if ( way != 0 )
			{
				from = Target;
				sag = Math.Max( 0, (Target - z) * way );
			}
		}

		// What stopped it may press it back a little further, which isn't a load to learn.
		var easy = easing > 0;
		if ( easy )
		{
			Back( z );
			easing -= delta;
		}

		var before = Target;
		var next = Target + climb * delta;
		var lead = Lead( climb, stiffness, gravity );
		Target = Ahead( before, next, z, learns ? lead : Math.Max( lead, Lead( climb, stiffness, strongest / Reserve ) ) );
		// An old one pulling harder than that is held back only if it isn't getting anywhere.
		Blocked = way != 0 && (Target != next ||
			!learns && (Target - z) * way > lead + sag && (z - was) * way < Math.Abs( climb ) * delta / 2);
		was = z;
		Rate = delta > 0 ? (Target - before) / delta : 0;

		if ( !learns ) Load = 0;
		else if ( way == 0 && !easy )
		{
			// Leans slowly towards what a load needs, so somebody standing on it doesn't leave it low.
			var most = Math.Min( Math.Abs( gravity ), MaxLoadStretch * stiffness * stiffness );
			Load = Math.Clamp( Load + stiffness * stiffness * stiffness / 8 * (Target - z) * delta, -most, most );
		}
	}

	void Back( double z ) => Target = eased > 0
		? Math.Max( from, Math.Min( Target, z + sag ) )
		: Math.Min( from, Math.Max( Target, z - sag ) );

	/// <summary>
	/// The acceleration on top of the build's weight, braking against the target's own speed, so it neither lags
	/// nor drifts on.
	/// </summary>
	public double Spring( double z, double speed, double stiffness ) =>
		stiffness * stiffness * (Target - z) - 2 * stiffness * (speed - Rate) + Load;

	/// <summary>
	/// How far a target moving at <paramref name="climb"/> may lead the build: what the spring needs at that speed,
	/// and to lift <see cref="Reserve"/> times the build's own weight standing on it.
	/// </summary>
	public static double Lead( double climb, double stiffness, double gravity ) =>
		Math.Abs( climb ) / stiffness + Reserve * Math.Abs( gravity ) / (stiffness * stiffness);

	/// <summary>
	/// The target after a move to <paramref name="next"/>, stopped where it would lead <paramref name="z"/> by more
	/// than <paramref name="lead"/>. It is never pulled back.
	/// </summary>
	public static double Ahead( double target, double next, double z, double lead )
	{
		if ( next > target ) return Math.Max( target, Math.Min( next, z + lead ) );
		if ( next < target ) return Math.Min( target, Math.Max( next, z - lead ) );
		return target;
	}
}
