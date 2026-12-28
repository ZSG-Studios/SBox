using DarkRPNext;

// Runs the production Downtown day and weather curve. Every machine samples it from scene time, so it must be a pure,
// continuous function of elapsed seconds.
return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string name )
	{
		checks++;
		if ( !ok ) throw new Exception( name );
	}

	static float[] Parts( DowntownWeather w ) => [w.Daylight, w.Cloud, w.Rain, w.Fog, w.Wind];

	Check( DowntownClimate.Sample( 0 ).Hour == 12, "a new scene starts at noon" );
	Check( DowntownClimate.Sample( 450 ).Hour == 18 && DowntownClimate.Sample( 900 ).Hour == 0, "a day lasts 30 minutes" );

	// Two whole days in 10 ms steps: in range, no jumps, and never rain under anything but full cloud.
	var previous = DowntownClimate.Sample( 0 );
	var wet = 0;
	var inRange = true;
	var smooth = true;
	var overcast = true;
	for ( var i = 1; i <= 360000; i++ )
	{
		var now = DowntownClimate.Sample( i / 100.0 );
		var values = Parts( now );
		var before = Parts( previous );
		for ( var k = 0; k < values.Length; k++ )
		{
			inRange &= float.IsFinite( values[k] ) && values[k] >= 0 && values[k] <= 1.0001f;
			smooth &= MathF.Abs( values[k] - before[k] ) < .002f;
		}
		inRange &= now.Hour >= 0 && now.Hour < 24;
		if ( now.Rain > 0 )
		{
			wet++;
			overcast &= now.Cloud >= .999f;
		}
		previous = now;
	}
	Check( inRange, "every value stays in range" );
	Check( smooth, "nothing jumps between frames, midnight included" );
	Check( overcast, "rain always means full overcast" );
	Check( wet > 0 && wet < 360000, "the day has both rain and dry spells" );

	// A late joiner and the host compute the same weather from the same scene time, days into a session.
	Check( DowntownClimate.Sample( 86400 * 30 + 450 ) == DowntownClimate.Sample( 450 ), "the curve repeats daily" );
	Check( DowntownClimate.Sample( 777.7 ) == DowntownClimate.Sample( 777.7 ), "the same time gives the same weather" );

	Check( DowntownClimate.Sample( double.NaN ) == DowntownClimate.Sample( 0 )
		&& DowntownClimate.Sample( double.PositiveInfinity ) == DowntownClimate.Sample( 0 ), "a bad time reads as the start" );
	Check( DowntownClimate.Sample( -450 ) == DowntownClimate.Sample( 1350 ), "negative time wraps" );

	Console.WriteLine( $"Weather: {checks} checks passed" );
} );
