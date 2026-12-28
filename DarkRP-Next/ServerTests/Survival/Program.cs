using System.Reflection;
using System.Text.Json;
using DarkRPNext;

// Survival suite (Survival role, 2026-12-18). Production Needs files compiled as they are (Survival.csproj); host-only
// GameManager partials are pinned by source. Run: dotnet run --project ServerTests/Survival
return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	PolicyChecks.Run( Check );
	RateChecks.Run( Check );
	ConsumableChecks.Run( Check );
	ExertionChecks.Run( Check );
	RespawnChecks.Run( Check );
	ToggleChecks.Run( Check );
	StaminaChecks.Run( Check );
	RestChecks.Run( Check );
	StatusChecks.Run( Check );
	ReloadChecks.Run( Check );
	SourceChecks.Run( Check );
	Console.WriteLine( $"Survival passed {checks} checks" );
}

static class Policies
{
	internal static NeedsPolicy Parse( string json ) => NeedsPolicy.Parse( json );

	internal static bool Rejects( string json )
	{
		try { NeedsPolicy.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}
}

static class PolicyChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var d = NeedsPolicy.Defaults;
		check( d.Enabled && d.FoodOn && d.WaterOn && d.StaminaOn, "survival is on by default, every need on" );
		check( d.SecondsPerPoint == NeedsDefaults.FoodSecondsPerPoint && d.WaterSecondsPerPoint == NeedsDefaults.WaterSecondsPerPoint
			&& d.LowLevel == NeedsDefaults.LowLevel && d.LowStaminaRegenPercent == NeedsDefaults.LowRegenPercent
			&& d.LowMoveSpeedPercent == NeedsDefaults.LowMoveSpeedPercent && d.EmptyMoveSpeedPercent == NeedsDefaults.EmptyMoveSpeedPercent
			&& d.RespawnLevel == NeedsDefaults.RespawnLevel, "policy defaults are the shared NeedsDefaults the dev session also uses" );
		check( (NeedsDefaults.FoodSecondsPerPoint, NeedsDefaults.WaterSecondsPerPoint, NeedsDefaults.LowLevel, NeedsDefaults.LowRegenPercent,
			NeedsDefaults.LowMoveSpeedPercent, NeedsDefaults.EmptyMoveSpeedPercent, NeedsDefaults.RespawnLevel) == (120, 90, 25, 50, 85, 70, 50)
			&& (d.StarveDamage, d.StarveIntervalSeconds, d.StarveMinHealth, d.RememberMinutes) == (1, 5, 0, 30),
			"documented defaults (NeedsPolicy.md): 120/90 s per point, low 25, regen 50 %, move 85/70 %, respawn 50, starve 1 per 5 s, remember 30 min" );
		check( d.Stamina == StaminaRules.Default, "the stamina rules pushed by default equal StaminaRules.Default" );

		check( Policies.Parse( "{}" ) is { Enabled: true, LowMoveSpeedPercent: 85 }, "{} restores the defaults" );
		var off = Policies.Parse( "{\"Enabled\":false}" );
		check( !off.FoodOn && !off.WaterOn && !off.StaminaOn && !off.Stamina.Enabled, "Enabled false switches every need off, stamina rules included" );
		var noWater = Policies.Parse( "{\"WaterEnabled\":false}" );
		check( noWater.FoodOn && !noWater.WaterOn && noWater.StaminaOn, "one need can be switched off on its own" );

		check( Policies.Parse( "{\"LowMoveSpeedPercent\":25,\"EmptyMoveSpeedPercent\":25}" ) is { LowMoveSpeedPercent: 25, EmptyMoveSpeedPercent: 25 }
			&& Policies.Parse( "{\"LowMoveSpeedPercent\":100,\"EmptyMoveSpeedPercent\":100}" ) is { EmptyMoveSpeedPercent: 100 },
			"move percents accept 25 and 100" );
		foreach ( var bad in new[] { "{\"LowMoveSpeedPercent\":24}", "{\"LowMoveSpeedPercent\":101}", "{\"EmptyMoveSpeedPercent\":\"70\"}",
			"{\"EmptyMoveSpeedPercent\":70.5}", "{\"EmptyMoveSpeedPercent\":null}", "{\"LowMoveSpeedPercent\":60,\"EmptyMoveSpeedPercent\":80}",
			"{\"EmptyMoveSpeedPercent\":90}", "{\"SecondsPerPoint\":0}", "{\"WaterSecondsPerPoint\":3601}", "{\"LowLevel\":100}",
			"{\"StarveMinHealth\":100}", "{\"Speed\":1}", "{\"LowLevel\":10,\"LowLevel\":10}", "[]" } )
			check( Policies.Rejects( bad ), $"needs.json rejects {bad}" );

		var p = Policies.Parse( "{\"LowLevel\":30,\"LowMoveSpeedPercent\":80,\"EmptyMoveSpeedPercent\":60}" );
		check( p.MoveSpeedPercent( 100, 100 ) == 100 && p.MoveSpeedPercent( 31, 31 ) == 100, "no slowdown above LowLevel" );
		check( p.MoveSpeedPercent( 30, 100 ) == 80 && p.MoveSpeedPercent( 100, 1 ) == 80, "Low at or below LowLevel for either need" );
		check( p.MoveSpeedPercent( 0, 100 ) == 60 && p.MoveSpeedPercent( 20, 0 ) == 60, "Empty when either need is 0, even if the other is only low" );
		check( Policies.Parse( "{\"FoodEnabled\":false}" ).MoveSpeedPercent( 0, 100 ) == 100 && off.MoveSpeedPercent( 0, 0 ) == 100,
			"a need that is switched off never slows the player" );
	}
}

static class RateChecks
{
	// Behaviour is checked at fixed rates, so a new default does not move the numbers.
	private const string OldRates = "{\"SecondsPerPoint\":60,\"WaterSecondsPerPoint\":45}";
	internal static void Run( Action<bool, string> check )
	{
		var life = new NeedsLifecycle();
		check( life.ApplyPolicy( Policies.Parse( OldRates ) ), "policy applies" );
		var session = Guid.NewGuid();
		check( life.TryJoin( session, true, out var h ) && h is not null && !life.TryJoin( session, true, out _ ), "join once per session" );
		check( !life.TryJoin( Guid.NewGuid(), false, out _ ), "no join before the profile is ready" );

		life.Sample( session, h, 0, true, true, true );
		life.Sample( session, h, 600, true, true, true );
		check( h.Fullness == 90 && h.Water == 87, "600 s of play: Food 100-600/60 = 90, Water 100-600/45 = 87 (13.3 points)" );

		life.Sample( session, h, 900, true, false, true );
		life.Sample( session, h, 5000, true, false, true );
		life.Sample( session, h, 5001, true, true, true );
		life.Sample( session, h, 5060, true, true, true );
		check( h.Fullness == 90, "time while dead is not charged (sampled every second in play, so only the death sample's own gap is skipped)" );
		life.Sample( session, h, 5061, true, true, true );
		check( h.Fullness == 89, "play resumes from the next live sample: 60 s later one point is gone" );

		life.Sample( session, h, 5100, false, true, true );
		life.Sample( session, h, 9000, true, true, true );
		check( h.Fullness == 89, "a profile that is not ready pauses drain as well" );

		for ( var t = 9000.0; t <= 9000 + 60 * 100; t += 60 ) life.Sample( session, h, t, true, true, true );
		check( h.Fullness == 0 && h.Water == 0, "Food and Water stop at 0, never below" );

		// Switching water off: water stops draining and the interval is not charged later.
		var w = new NeedsLifecycle();
		w.ApplyPolicy( Policies.Parse( "{\"WaterEnabled\":false,\"SecondsPerPoint\":60}" ) );
		var ws = Guid.NewGuid();
		w.TryJoin( ws, true, out var wh );
		w.Sample( ws, wh, 0, true, true, true );
		w.Sample( ws, wh, 4500, true, true, true );
		check( wh.Water == 100 && wh.Fullness == 25, "with WaterEnabled false only Food drains (4500 s: Food 25, Water 100)" );
		w.ApplyPolicy( Policies.Parse( OldRates ) );
		w.Sample( ws, wh, 9000, true, true, true );
		check( wh.Water == 100, "turning a need back on does not charge the time it was off" );
		w.Sample( ws, wh, 9045, true, true, true );
		check( wh.Water == 99, "and it drains again from the next sample" );

		// A changed rate pauses, so a gap is never charged at the new rate.
		var r = new NeedsLifecycle();
		r.ApplyPolicy( Policies.Parse( OldRates ) );
		var rs = Guid.NewGuid();
		r.TryJoin( rs, true, out var rh );
		r.Sample( rs, rh, 0, true, true, true );
		r.ApplyPolicy( Policies.Parse( "{\"SecondsPerPoint\":1}" ) );
		r.Sample( rs, rh, 50, true, true, true );
		check( rh.Fullness == 100, "a rate change restarts the interval instead of charging the gap at the new rate" );
		r.Sample( rs, rh, 60, true, true, true );
		check( rh.Fullness == 90, "the new rate applies from the restart (1 s per point)" );
	}
}

static class ConsumableChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var expected = new Dictionary<string, (DrnConsumableKind, int, int, int)>
		{
			["drn.apple"] = (DrnConsumableKind.Food, 15, 5, 0), ["drn.bread"] = (DrnConsumableKind.Food, 25, 0, 0),
			["drn.sandwich"] = (DrnConsumableKind.Food, 40, 0, 0), ["drn.burger"] = (DrnConsumableKind.Food, 60, 0, 0),
			["drn.water"] = (DrnConsumableKind.Drink, 0, 40, 0), ["drn.soda"] = (DrnConsumableKind.Drink, 0, 25, 15),
			["drn.coffee"] = (DrnConsumableKind.Drink, 0, 15, 40),
		};
		foreach ( var (id, want) in expected )
			check( DrnConsumables.TryGet( id, out var c ) && c.Valid && (c.Kind, c.Food, c.Water, c.Stamina) == want, $"built-in {id} matches NeedsPolicy.md" );
		check( DrnConsumables.BuiltIn.All( c => c.Valid && AddonMetadata.ValidId( c.Id ) ), "every built-in consumable is valid with a two-part ID" );
		check( !DrnConsumables.TryGet( "drn.rock", out _ ) && !DrnConsumables.TryGet( null, out _ ), "unknown or null IDs are not consumables" );

		var parsed = ConsumableValues.Parse( "{\"shop.tea\":{\"Kind\":\"drink\",\"Water\":20,\"Stamina\":10,\"Name\":\"Tea\"},\"drn.apple\":{\"Food\":50}}" );
		check( parsed["shop.tea"] is { Kind: DrnConsumableKind.Drink, Water: 20, Stamina: 10, Name: "Tea" }
			&& parsed["drn.apple"] is { Food: 50, Water: 0, Kind: DrnConsumableKind.Food }, "consumables.json parses kind, values and name" );
		foreach ( var bad in new[] { "{\"shop.tea\":{\"Food\":0}}", "{\"shop.tea\":{\"Food\":101}}", "{\"shop.tea\":{\"Kind\":\"snack\",\"Food\":5}}",
			"{\"shop.tea\":{\"Food\":5,\"Fat\":1}}", "{\"tea\":{\"Food\":5}}", "{\"shop.tea\":5}", "{\"shop.tea\":{\"Food\":5,\"Name\":\"\"}}", "[]" } )
			check( Throws( () => ConsumableValues.Parse( bad ) ), $"consumables.json rejects {bad}" );
		var many = "{" + string.Join( ",", Enumerable.Range( 0, ConsumableValues.MaxEntries + 1 ).Select( i => $"\"shop.item{i}\":{{\"Food\":1}}" ) ) + "}";
		check( Throws( () => ConsumableValues.Parse( many ) ), "at most 256 consumables" );

		// Lookup order: operator file, then built-in, then an older food approval (Food only).
		var data = FileSystem.Data;
		data.Files.Clear();
		data.Files[ConsumableValues.Path] = "{\"drn.apple\":{\"Food\":50}}";
		data.Files[FoodApprovals.Path] = "{\"shop.pie\":30}";
		var values = new ConsumableValues();
		var approvals = new FoodApprovals();
		check( values.TryReload( out _ ) && approvals.TryReload( out _ ), "operator files load" );
		check( values.TryResolve( "drn.apple", approvals, out var apple ) && apple.Food == 50, "the operator file overrides the built-in value" );
		check( values.TryResolve( "drn.water", approvals, out var water ) && water.Water == 40, "built-ins still resolve" );
		check( values.TryResolve( "shop.pie", approvals, out var pie ) && pie is { Food: 30, Water: 0, Stamina: 0 }, "an older food approval counts as Food only" );
		check( !values.TryResolve( "shop.rock", approvals, out _ ), "anything else is not food or drink" );

		// Eating: the cap, the switch per need, and one debit per receipt.
		var life = new NeedsLifecycle();
		life.ApplyPolicy( Policies.Parse( "{\"WaterEnabled\":false,\"SecondsPerPoint\":60}" ) );
		var s = Guid.NewGuid();
		life.TryJoin( s, true, out var h );
		check( h.PreviewConsume( apple ) == default, "nothing is restored before the first live sample" );
		life.Sample( s, h, 0, true, true, true );
		life.Sample( s, h, 60 * 70, true, true, true );
		check( h.Fullness == 30, "setup: Food 30" );
		check( h.PreviewConsume( apple ) == (50, 0, 0), "preview: Food +50, Water off restores nothing" );
		var burger = new DrnConsumable( "x.burger", DrnConsumableKind.Food, 90, 0, 0, "Burger" );
		check( h.PreviewConsume( burger ) == (70, 0, 0), "a restore is capped at 100" );
		var receipt = Guid.NewGuid();
		check( h.TryApplyConsumeDebit( 1, receipt, apple, out var gained ) && gained == (50, 0, 0) && h.Fullness == 80, "a committed unit restores its values" );
		check( !h.TryApplyConsumeDebit( 1, receipt, apple, out _ ) && !h.TryApplyConsumeDebit( 2, receipt, apple, out _ )
			&& !h.TryApplyConsumeDebit( 0, Guid.NewGuid(), apple, out _ ) && h.Fullness == 80, "a replayed receipt or an old sequence restores nothing" );
		h.Stamina.Spend( 0, 10, StaminaRules.Default );
		check( h.PreviewConsume( DrnConsumables.BuiltIn.First( c => c.Id == "drn.coffee" ) ) == (0, 0, 40), "coffee restores stamina (Water off here)" );
	}

	private static bool Throws( Action action )
	{
		try { action(); return false; }
		catch ( JsonException ) { return true; }
	}
}

static class RespawnChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var life = new NeedsLifecycle();
		life.ApplyPolicy( Policies.Parse( "{\"RespawnLevel\":40}" ) );
		var s = Guid.NewGuid();
		life.TryJoin( s, true, out var h );
		h.Recall( 10, 70 );
		h.Stamina.Spend( 10, 0, StaminaRules.Default );
		h.ApplyRespawn( 40 );
		check( h.Fullness == 40 && h.Water == 70 && h.Stamina.Value == StaminaMeter.Max && !h.Stamina.Exhausted,
			"respawn raises Food and Water to the floor (never lowers them) and fills stamina" );

		// Reconnect memory by account; a player who left while dead keeps the floor.
		h.Account = 77;
		h.Recall( 5, 60 );
		h.AwaitingRespawn = true;
		check( life.Disconnect( s, h ) && life.TryRecall( 77, out var food, out var water ) && (food, water) == (40, 60),
			"leaving while dead is remembered at least at RespawnLevel" );
		var s2 = Guid.NewGuid();
		life.TryJoin( s2, true, out var h2 );
		h2.Account = 78;
		h2.Recall( 5, 60 );
		check( life.Disconnect( s2, h2 ) && life.TryRecall( 78, out food, out water ) && (food, water) == (5, 60) && !life.TryRecall( 78, out _, out _ ),
			"leaving alive is remembered exactly, and recalled once" );
		var s3 = Guid.NewGuid();
		life.TryJoin( s3, true, out var h3 );
		h3.Recall( 5, 5 );
		check( life.Disconnect( s3, h3 ) && !life.TryRecall( 0, out _, out _ ), "no account, no memory" );
		check( !life.Disconnect( s3, h3 ), "a second leave is refused" );

		var none = new NeedsLifecycle();
		none.ApplyPolicy( Policies.Parse( "{\"RememberMinutes\":0}" ) );
		var s4 = Guid.NewGuid();
		none.TryJoin( s4, true, out var h4 );
		h4.Account = 79;
		check( none.Disconnect( s4, h4 ) && !none.TryRecall( 79, out _, out _ ), "RememberMinutes 0 remembers nothing" );

		var mem = new NeedsLifecycle();
		mem.ApplyPolicy( Policies.Parse( "{\"RememberMinutes\":1}" ) );
		mem.Remember( 90, 20, 30, 100 );
		check( !mem.TryRecall( 90, 160.5, out _, out _ ), "memory expires after RememberMinutes" );
		mem.Remember( 91, 20, 30, 100 );
		check( mem.TryRecall( 91, 160, out food, out water ) && (food, water) == (20, 30), "and holds until then" );
	}
}

static class StaminaChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var rules = StaminaRules.Default with { SprintDrainPerSecond = 12, JumpCost = 10 }; // drain 12/s, jump 10, regen 15/s after 1 s, recover at 25
		var m = new StaminaMeter();
		check( m.CanSprint( rules ) && m.CanJump( rules ) && m.Value == 100, "a fresh meter is full" );
		m.Spend( 5, 0, rules );
		check( m.Value == 40 && m.CanSprint( rules ), "5 s of sprint costs 60" );
		m.Spend( 0, 4, rules );
		check( m.Value == 0 && m.Exhausted && !m.CanSprint( rules ) && !m.CanJump( rules ), "jumps cost 10 each; at 0 the meter is exhausted" );
		check( MathF.Abs( m.SecondsToReach( rules.RecoverAt, 100, rules ) - (1 + 25f / 15) ) < 0.001f, "recovery time counts the regen delay, then 25/15 s" );
		check( MathF.Abs( m.SecondsToReach( rules.RecoverAt, 50, rules ) - (1 + 25f / 7.5f) ) < 0.001f, "low food or water halves regen (50 %)" );
		m.Rest( 1, 100, rules );
		check( m.Value == 0 && m.Exhausted, "nothing regenerates during the 1 s delay" );
		check( MathF.Abs( m.SecondsToReach( rules.RecoverAt, 100, rules ) - 25f / 15 ) < 0.001f, "after the delay only the climb is left" );
		m.Rest( 1, 100, rules );
		check( m.Value == 15 && m.Exhausted && !m.CanSprint( rules ), "still exhausted below RecoverAt" );
		m.Rest( 1, 100, rules );
		check( m.Value == 30 && !m.Exhausted && m.CanSprint( rules ) && m.CanJump( rules ), "sprint and jump return at RecoverAt" );
		check( m.SecondsToReach( 20, 100, rules ) == 0 && m.SecondsToReach( 100, 0, rules ) == float.PositiveInfinity
			&& m.SecondsToReach( 500, 100, rules ) == m.SecondsToReach( 100, 100, rules ), "SecondsToReach: 0 when there, ∞ with no regen, capped at 100" );
		m.Spend( 0, 0, rules );
		check( m.Value == 30, "spending nothing costs nothing" );
		m.Spend( float.NaN, -3, rules );
		check( m.Value == 30, "non-finite or negative input is ignored" );
		check( m.Restore( 100 ) == 70 && m.Value == 100 && m.Restore( float.NaN ) == 0, "a drink restores up to 100" );
		var low = new StaminaMeter();
		low.Spend( 0, 1, rules with { JumpCost = 95 } );
		check( !low.CanJump( rules with { JumpCost = 95 } ) && low.CanSprint( rules ), "a jump needs its full cost" );
		var offRules = rules with { Enabled = false };
		low.Spend( 100, 100, offRules );
		check( low.Value == 100 && low.CanJump( offRules ) && low.SecondsToReach( 100, 0, offRules ) == 0, "stamina off: always full, never limits" );
		check( StaminaRules.Default.Valid && !(rules with { RegenDelay = 31 }).Valid && !(rules with { JumpCost = float.NaN }).Valid,
			"rules outside their documented range are invalid and dropped by the client" );
	}
}

static class StatusChecks
{
	internal static void Run( Action<bool, string> check )
	{
		RealTime.NowDouble = 1000;
		DrnStatusEffects.Register( "survival", null );
		DrnStatusEffects.ClearAll();
		check( DrnStatusEffects.Active.Count == 0, "the list starts empty" );

		DrnStatusEffects.Register( "a", () => new[]
		{
			new DrnStatusEffect( "a.info", DrnStatusSeverity.Info, 5, "i", "Info", "" ),
			new DrnStatusEffect( "a.warn2", DrnStatusSeverity.Warning, float.NaN, "i", "Warn two", "", 2 ),
			new DrnStatusEffect( "a.warn1", DrnStatusSeverity.Warning, float.NaN, "i", "Warn one", "", 1 ),
			new DrnStatusEffect( "", DrnStatusSeverity.Danger, 1, "i", "No id", "" ),
			new DrnStatusEffect( "a.notitle", DrnStatusSeverity.Danger, 1, "i", " ", "" ),
			new DrnStatusEffect( "a.badsev", (DrnStatusSeverity)7, 1, "i", "Bad", "" ),
			new DrnStatusEffect( "a.long", DrnStatusSeverity.Danger, -4, null, new string( 'T', 60 ), new string( 'D', 200 ) ),
		} );
		var a = DrnStatusEffects.Active;
		check( a.Select( e => e.Id ).SequenceEqual( new[] { "a.long", "a.warn1", "a.warn2", "a.info" } ),
			"sorted Danger, Warning, Info, then Order; entries without Id or Title or with an unknown severity are dropped" );
		check( a[0].Title.Length == 40 && a[0].Title.EndsWith( "…" ) && a[0].Detail.Length == 120 && a[0].Icon == "" && float.IsNaN( a[0].SecondsLeft ),
			"long text is trimmed to 40 / 120 with …, a null icon becomes empty, a negative time becomes NaN" );

		DrnStatusEffects.Register( "boom", () => throw new InvalidOperationException( "broken addon" ) );
		var before = Log.Messages.Count;
		check( DrnStatusEffects.Active.Count == 4 && DrnStatusEffects.Active.Count == 4, "a throwing provider is skipped; the others still show" );
		check( Log.Messages.Count == before + 1 && Log.Messages[^1].Contains( "[drn.status] provider boom" ), "and it is logged once, not on every read" );
		DrnStatusEffects.Register( "boom", null );
		DrnStatusEffects.Register( "a", null );

		var changed = 0;
		Action bump = () => changed++;
		DrnStatusEffects.Changed += bump;
		DrnStatusEffects.Set( new DrnStatusEffect( "medical.bleeding", DrnStatusSeverity.Danger, float.NaN, "b", "Bleeding", "" ), 10 );
		DrnStatusEffects.Set( new DrnStatusEffect( "medical.treated", DrnStatusSeverity.Info, 3, "t", "Treated", "" ) );
		var bleeding = DrnStatusEffects.Active.Single( e => e.Id == "medical.bleeding" );
		check( bleeding.SecondsLeft == 10 && DrnStatusEffects.Active.Single( e => e.Id == "medical.treated" ).SecondsLeft == 3 && changed == 2,
			"a pushed effect with seconds counts down from them; without, it keeps its own time" );
		var hash = DrnStatusEffects.Hash;
		RealTime.NowDouble = 1000.4;
		check( DrnStatusEffects.Hash == hash, "the hash holds within a whole second" );
		RealTime.NowDouble = 1001.5;
		check( DrnStatusEffects.Hash != hash && MathF.Abs( DrnStatusEffects.Active[0].SecondsLeft - 8.5f ) < 0.01f, "it changes when the countdown crosses a second" );
		RealTime.NowDouble = 1010;
		check( DrnStatusEffects.Active.Select( e => e.Id ).SequenceEqual( new[] { "medical.treated" } ), "an expired pushed effect is gone" );
		DrnStatusEffects.Set( new DrnStatusEffect( "medical.treated", DrnStatusSeverity.Warning, float.NaN, "t", "Treated again", "" ) );
		check( DrnStatusEffects.Active.Single().Title == "Treated again", "Set with the same Id replaces" );
		check( DrnStatusEffects.Clear( "medical.treated" ) && !DrnStatusEffects.Clear( "medical.treated" ) && DrnStatusEffects.Active.Count == 0, "Clear removes once" );
		for ( var i = 0; i < 40; i++ ) DrnStatusEffects.Set( new DrnStatusEffect( $"x.{i:00}", DrnStatusSeverity.Warning, float.NaN, "", "X", "" ) );
		DrnStatusEffects.Set( new DrnStatusEffect( "x.00", DrnStatusSeverity.Danger, float.NaN, "", "X0", "" ) );
		check( DrnStatusEffects.Active.Count == 32 && DrnStatusEffects.Active[0].Title == "X0", "at most 32 pushed effects; a replace still works when full" );
		DrnStatusEffects.ClearAll( "x.1" );
		check( DrnStatusEffects.Active.Count == 22, "ClearAll( \"x.1\" ) removes x.10 to x.19 only" );
		DrnStatusEffects.Set( new DrnStatusEffect( "medical.a", DrnStatusSeverity.Warning, float.NaN, "", "M", "" ) );
		DrnStatusEffects.ClearAll( "x." );
		check( DrnStatusEffects.Active.Select( e => e.Id ).SequenceEqual( new[] { "medical.a" } ), "ClearAll clears only its prefix" );
		DrnStatusEffects.Register( "keep", () => new[] { new DrnStatusEffect( "keep.me", DrnStatusSeverity.Info, float.NaN, "", "Kept", "" ) } );
		DrnStatusEffects.ResetSession();
		check( DrnStatusEffects.Active.Select( e => e.Id ).SequenceEqual( new[] { "keep.me" } ), "a new session drops pushed effects and keeps providers" );
		DrnStatusEffects.Register( "keep", null );
		DrnStatusEffects.Changed -= bump;

		// Survival's own provider, driven through the client receive path.
		DrnStatusEffects.Register( "survival", DrnSurvival.StatusEffects );
		DrnSurvival.Reset();
		check( DrnStatusEffects.Active.Count == 0 && DrnSurvival.MoveSpeedPercent == 100, "nothing before the host has sent values" );
		DrnSurvival.ReceiveRules( 25, 50, StaminaRules.Default, 85, 70, 60, 45 );
		const int all = DrnSurvivalFlags.FoodOn | DrnSurvivalFlags.WaterOn | DrnSurvivalFlags.StaminaOn;
		DrnSurvival.Receive( 100, 100, 100, all | DrnSurvivalFlags.Draining );
		check( DrnStatusEffects.Active.Count == 0 && !DrnSurvival.Slowed, "full and rested: no effects" );
		DrnSurvival.Receive( 20, 100, 100, all | DrnSurvivalFlags.Draining );
		var ids = DrnStatusEffects.Active.Select( e => e.Id ).ToArray();
		check( ids.SequenceEqual( new[] { "survival.hungry", "survival.slowed" } ) && DrnSurvival.MoveSpeedPercent == 85,
			"Food 20: hungry and slowed to 85 %" );
		check( DrnStatusEffects.Active[0].SecondsLeft == 20 * 60 && DrnStatusEffects.Active[0].Severity == DrnStatusSeverity.Warning,
			"hungry counts down to empty: 20 points × 60 s" );
		DrnSurvival.Receive( 20, 100, 100, all );
		check( float.IsNaN( DrnStatusEffects.Active[0].SecondsLeft ), "no countdown while drain is paused (dead or loading)" );
		DrnSurvival.Receive( 0, 10, 0, all | DrnSurvivalFlags.Draining | DrnSurvivalFlags.Starving | DrnSurvivalFlags.Exhausted );
		ids = DrnStatusEffects.Active.Select( e => e.Id ).ToArray();
		check( ids.SequenceEqual( new[] { "survival.starving", "survival.exhausted", "survival.slowed", "survival.thirsty" } ),
			"Food 0, Water 10, exhausted: starving, exhausted, slowed (danger) first, then thirsty; no hungry row at 0" );
		check( DrnSurvival.MoveSpeedPercent == 70 && DrnStatusEffects.Active[0].Detail.StartsWith( "Losing health" )
			&& DrnStatusEffects.Active.Single( e => e.Id == "survival.slowed" ).Detail == "Moving at 70% speed.", "empty slows to 70 % and says so" );
		DrnSurvival.Receive( 100, 100, 100, DrnSurvivalFlags.StaminaOn | DrnSurvivalFlags.Draining );
		check( DrnStatusEffects.Active.Count == 0 && DrnSurvival.MoveSpeedPercent == 100 && !DrnSurvival.Enabled( DrnNeed.Food ),
			"needs switched off by the host: no effects, no slowdown, meter hidden" );
		DrnSurvival.Reset();
		DrnStatusEffects.Register( "survival", null );
	}
}

static class ReloadChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var data = FileSystem.Data;
		data.Files.Clear();
		var config = new NeedsConfig();
		check( config.TryReload( out var error ) && error is null && config.Current == NeedsPolicy.Defaults, "no needs.json: defaults" );
		data.Files[NeedsConfig.Path] = "{\"LowMoveSpeedPercent\":90}";
		check( config.TryReload( out _ ) && config.Current.LowMoveSpeedPercent == 90, "a valid file applies" );
		data.Files[NeedsConfig.Path] = "{\"LowMoveSpeedPercent\":60,\"EmptyMoveSpeedPercent\":80}";
		check( !config.TryReload( out error ) && config.Current.LowMoveSpeedPercent == 90 && error.Contains( "EmptyMoveSpeedPercent" ),
			"an invalid file is refused, names the move keys, and keeps the previous policy" );
		data.Files.Remove( NeedsConfig.Path );
		check( !config.TryReload( out error ) && config.Current.LowMoveSpeedPercent == 90 && error.Contains( "{}" ),
			"deleting an accepted file is refused (use {} to restore defaults)" );

		var values = new ConsumableValues();
		data.Files[ConsumableValues.Path] = "{\"shop.tea\":{\"Water\":20}}";
		check( values.TryReload( out _ ) && values.Count == 1, "consumables.json loads" );
		data.Files[ConsumableValues.Path] = "{\"shop.tea\":{\"Water\":0}}";
		check( !values.TryReload( out _ ) && values.Count == 1 && values.TryResolve( "shop.tea", null, out var tea ) && tea.Water == 20,
			"an invalid consumables.json keeps the previous values" );
		var staged = new ConsumableValues();
		data.Files[ConsumableValues.Path] = "{\"shop.tea\":{\"Water\":30},\"shop.cake\":{\"Food\":10}}";
		check( staged.TryReload( out _ ), "a staged reader loads the new file" );
		values.Replace( staged );
		check( values.Count == 2 && values.TryResolve( "shop.tea", null, out tea ) && tea.Water == 30, "Replace takes the staged values" );
		values.Replace( null );
		check( values.Count == 2, "Replace( null ) changes nothing" );

		// The paired setup publishes needs.json and food-approvals.json together or not at all.
		data.Files.Clear();
		var setup = new NeedsSetup();
		data.Files[NeedsConfig.Path] = "{\"Enabled\":false}";
		data.Files[FoodApprovals.Path] = "not json";
		check( !setup.TryReload( out _ ) && setup.Policy == NeedsPolicy.Defaults, "a bad food-approvals.json blocks the needs policy as well" );
		data.Files[FoodApprovals.Path] = "{}";
		check( setup.TryReload( out _ ) && !setup.Policy.Enabled, "a valid pair applies: survival off" );
		data.Files.Clear();
	}
}

static class SourceChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var root = typeof( SourceChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
		// Run from a HEAD export, the checks read the export, not the shared working tree.
		if ( File.Exists( Path.Combine( Environment.CurrentDirectory, "Code/Roleplay/Modules/Needs/Shared/DrnSurvival.cs" ) ) )
			root = Environment.CurrentDirectory;
		string Src( string path ) => File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Needs", path ) ).Replace( "\r\n", "\n" );
		string Span( string text, string from )
		{
			var start = text.IndexOf( from, StringComparison.Ordinal );
			if ( start < 0 ) throw new Exception( $"missing in source: {from}" );
			var next = text.IndexOf( "\n\t}\n", start, StringComparison.Ordinal );
			return next < 0 ? text[start..] : text[start..next];
		}

		var host = Src( "Server/GameManager.Survival.Server.cs" );
		var reload = Span( host, "internal bool ReloadSurvival(" );
		int At( string part ) => reload.IndexOf( part, StringComparison.Ordinal );
		check( At( "staged.TryReload(" ) > 0 && At( "needsSetup.TryReload(" ) > At( "staged.TryReload(" )
			&& At( "consumables.Replace( staged );" ) > At( "needsSetup.TryReload(" ) && At( "needs.ApplyPolicy( needsSetup.Policy );" ) > At( "needsSetup.TryReload(" ),
			"rp_needs_reload stages consumables first, then needs, and applies nothing unless both are valid" );
		check( host.Contains( "[ConCmd( \"rp_needs_reload\", ConVarFlags.Server | ConVarFlags.Admin" )
			&& Span( host, "public static void NeedsReloadCommand(" ).Contains( "!Application.IsDedicatedServer || caller?.IsHost != true" ),
			"rp_needs_reload is a server admin command that only a dedicated host runs" );

		var tick = Span( host, "private void TickSurvival(" );
		check( tick.IndexOf( "handle.ApplyRespawn( policy.RespawnLevel )", StringComparison.Ordinal ) is > 0 and var respawn
			&& tick.IndexOf( "handle.AwaitingRespawn = !alive && state.Pawn != Guid.Empty;", StringComparison.Ordinal ) > respawn,
			"the host applies the respawn floor on a new pawn and marks a dead player as awaiting respawn" );
		check( tick.Contains( "needs.TryRecall( handle.Account, out var food, out var water )" ) && tick.Contains( "handle.Recall( food, water )" ),
			"the host restores remembered values on first sight of the account" );
		check( tick.Contains( "if ( policy.StarveDamage <= 0" ) || host.Contains( "if ( policy.StarveDamage <= 0" ), "starvation damage 0 means none" );

		var consume = Span( host, "internal bool TryConsumeItem(" );
		check( consume.IndexOf( "status = \"Survival is off\"", StringComparison.Ordinal ) is > 0 and var off
			&& consume.IndexOf( "Accounts.Get(", StringComparison.Ordinal ) > off && consume.IndexOf( "profiles.TryDebitItem(", StringComparison.Ordinal ) > off,
			"eating with survival off is refused before any profile is read or debited" );

		var system = Src( "Shared/DrnStaminaMovement.cs" );
		check( system.Contains( "DrnStatusEffects.Register( \"survival\", DrnSurvival.StatusEffects );" )
			&& Span( system, "internal static void Serve(" ).Contains( "DrnStatusEffects.ResetSession();" )
			&& Span( system, "private void Attach()" ).Contains( "Serve( current );" ),
			"the client registers Survival's effects and clears pushed effects on a new session" );
		var rules = Span( Src( "Shared/GameManager.Survival.cs" ), "private void ReceiveSurvivalRules(" );
		check( rules.IndexOf( ") return;", StringComparison.Ordinal ) < rules.IndexOf( "DrnSurvival.ReceiveRules(", StringComparison.Ordinal )
			&& rules.Contains( "foodSecondsPerPoint is < 1 or > 3600" ) && rules.Contains( "lowMovePercent is < 25 or > 100" ),
			"the client drops rules outside their ranges before applying them" );
	}
}

// P-24: switching the whole module off and back on (needs.json Enabled, applied by rp_needs_reload) keeps every
// player's food and water, charges nothing while off, and keeps reconnect memory.
static class ToggleChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var on = Policies.Parse( "{\"SecondsPerPoint\":60,\"WaterSecondsPerPoint\":45}" );
		var off = Policies.Parse( "{\"Enabled\":false}" );
		var life = new NeedsLifecycle();
		life.ApplyPolicy( on );
		var s = Guid.NewGuid();
		life.TryJoin( s, true, out var h );
		h.Account = 501;
		life.Sample( s, h, 0, true, true, true );
		life.Sample( s, h, 1200, true, true, true );
		var (food, water) = (h.Fullness, h.Water);
		check( food == 80 && water < 100, "on: 1200 s of play drains Food to 80 and some Water" );

		check( life.ApplyPolicy( off ) && !h.Enabled && (h.Fullness, h.Water) == (food, water),
			"on → off: the player's Food and Water are kept, not reset or cleared" );
		check( life.TryGetStatus( s, h, out var status ) && status == new NeedsStatus( food, false ),
			"while off the status reads the kept Food with Enabled false" );
		check( !life.Sample( s, h, 5000, true, true, true ) && !life.Sample( s, h, 20000, true, true, true )
			&& (h.Fullness, h.Water) == (food, water), "while off nothing drains, however long" );
		check( h.Restore( 15 ) == 0 && h.Fullness == food, "while off food restores nothing (eating is refused before any debit)" );

		// Reconnect while off: memory still works, so nothing is lost by leaving during the off window.
		var left = life.Disconnect( s, h );
		var recalled = life.TryRecall( 501, out var rf, out var rw );
		check( left && recalled && (rf, rw) == (food, water),
			"leaving while off remembers the kept values" );
		var s2 = Guid.NewGuid();
		check( life.TryJoin( s2, true, out var h2 ), "rejoin while off" );
		h2.Account = 501;
		h2.Recall( rf, rw );

		check( life.ApplyPolicy( on ) && h2.Enabled && (h2.Fullness, h2.Water) == (food, water),
			"off → on: the same Food and Water come back" );
		life.Sample( s2, h2, 30000, true, true, true );
		check( (h2.Fullness, h2.Water) == (food, water), "the off window is never charged when survival comes back on" );
		life.Sample( s2, h2, 30060, true, true, true );
		check( h2.Fullness == food - 1, "and drain resumes at the normal rate from the next sample" );
		check( h2.Restore( 15 ) == 15 && h2.Fullness == food + 14, "eating works again once on" );
	}
}
