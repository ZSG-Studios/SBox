using DarkRPNext;

// Food and water drain faster the emptier the host's stamina is (ExertionFoodPercent, ExertionWaterPercent).
static class ExertionChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var policy = Policies.Parse( "{\"SecondsPerPoint\":100,\"WaterSecondsPerPoint\":100}" );
		var rules = policy.Stamina;
		check( (rules.FoodFactor( 100 ), rules.WaterFactor( 100 )) == (1, 1), "full stamina drains at the base rate" );
		check( (rules.FoodFactor( 50 ), rules.WaterFactor( 50 )) == (1.25, 1.5), "half stamina is halfway to the maximum" );
		check( (rules.FoodFactor( 0 ), rules.WaterFactor( 0 )) == (1.5, 2), "empty stamina: food 1.5 times, water 2 times" );
		var off = Policies.Parse( "{\"StaminaEnabled\":false}" ).Stamina;
		check( (off.FoodFactor( 0 ), off.WaterFactor( 0 )) == (1, 1), "stamina switched off has no effect on drain" );

		var life = new NeedsLifecycle();
		life.ApplyPolicy( policy );
		var session = Guid.NewGuid();
		life.TryJoin( session, true, out var h );
		life.Sample( session, h, 0, true, true, true );
		life.Sample( session, h, 1000, true, true, true );
		check( (h.Fullness, h.Water) == (90, 90), "a rested player is charged the base rate" );
		h.Stamina.Spend( 0, 1, rules with { JumpCost = 50 } );
		life.Sample( session, h, 2000, true, true, true );
		check( (h.Fullness, h.Water) == (78, 75), "at half stamina the same time costs more, water most" );
		life.Sample( session, h, 2040, true, true, true );
		check( h.Fullness == 77, "the fraction of a point is kept across samples, with no restart" );
		h.Stamina.Spend( 0, 1, rules with { JumpCost = 50 } );
		var (food, water) = (h.Fullness, h.Water);
		life.Sample( session, h, 3040, true, true, true );
		check( (food - h.Fullness, water - h.Water) == (15, 20), "a changed factor applies to its interval without a jump" );
	}
}
