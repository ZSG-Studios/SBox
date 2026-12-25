using DarkRPNext;
using Sandbox;
using System.Text.Json.Nodes;

internal static class NeedsChecks
{
	internal static void Compare( JsonArray cases, Action<bool,string> check )
	{
		check( cases.Count == 14, "both needs comparison directions" );
		foreach ( var sample in cases )
		{
			var rows = sample["Rows"].AsArray();
			var failed = (bool)sample["Failed"];
			NeedsPolicy before, after;
			try
			{
				before = NeedsPolicy.Parse( (string)sample["Left"] );
				after = NeedsPolicy.Parse( (string)sample["Right"] );
			}
			catch ( System.Text.Json.JsonException )
			{
				check( failed && rows.Count == 0, "invalid needs input rejected before output" );
				continue;
			}
			bool Matches<T>( int index, string key, T baseline, T left, T right )
			{
				var row = rows[index];
				return (string)row["Key"] == key && Equals( row["Default"].GetValue<T>(), baseline )
					&& Equals( row["Before"].GetValue<T>(), left ) && Equals( row["Candidate"].GetValue<T>(), right )
					&& (bool)row["Changed"] == !Equals( left, right );
			}
			var defaults = NeedsPolicy.Defaults;
			check( !failed && rows.Count == 2 && Matches( 0, "Enabled", defaults.Enabled, before.Enabled, after.Enabled )
				&& Matches( 1, "SecondsPerPoint", defaults.SecondsPerPoint, before.SecondsPerPoint, after.SecondsPerPoint ),
				"needs comparison agrees with parsed defaults, boundaries and changes" );
		}
	}

	internal static void Run( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		var first = new NeedsController();
		var second = new NeedsController();
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":60}""";
		foreach ( var player in new[] { first, second } )
			check( player.TryReload( out _ ) && player.Advance( 0, true ) && player.Advance( 119.75, true )
				&& player.Fullness == 99, "independent active clocks" );

		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":15}""";
		check( first.TryReload( out _ ) && first.PreviewRestore( 1 ) == 0 && first.Advance( 8192, true )
			&& first.Advance( 8192.03125, true ) && first.Fullness == 99, "sample required after local rate change" );
		var io = (data.Reads, data.Writes);
		check( first.PreviewRestore( int.MinValue ) == 0 && first.PreviewRestore( int.MaxValue ) == 1
			&& first.PreviewRestore( int.MaxValue ) == 1 && first.Fullness == 99
			&& first.Advance( 8192.0625, true ) && first.Fullness == 98, "preview preserves fractional deadline" );
		check( second.Advance( 120, true ) && second.Fullness == 98 && first.PreviewRestore( 10 ) == 2
			&& first.Restore( 10 ) == 2 && first.Fullness == 100 && first.PreviewRestore( 1 ) == 0,
			"preview matches capped gain without touching peer" );
		first.Reset();
		check( second.Advance( 179.75, true ) && second.Fullness == 98 && second.Advance( 180, true )
			&& second.Fullness == 97 && second.PreviewRestore( 1 ) == 1 && !second.Advance( 181, false )
			&& second.PreviewRestore( 1 ) == 0 && (data.Reads, data.Writes) == io,
			"peer retains own rate and eligibility through other reset without storage access" );
		data.Files.Remove( NeedsConfig.Path );
		var hints = new NeedsConfig();
		check( hints.TryReload( out _ ) && hints.Current.LowFullnessHint == null
			&& hints.Current == NeedsPolicy.Defaults && hints.Current.Enabled && !hints.Current.AllowV4FoodDebits,
			"missing Needs policy runs survival by default with no hint or debit" );
		data.Files[NeedsConfig.Path] = """{"LowFullnessHint":1}""";
		check( hints.TryReload( out _ ) && hints.Current.LowFullnessHint == 1
			&& hints.Current.Enabled == NeedsPolicy.Defaults.Enabled && !hints.Current.AllowV4FoodDebits && !hints.Current.AllowLowFullnessReminder,
			"minimum hint changes neither gameplay, debits nor reminders" );
		data.Files[NeedsConfig.Path] = """{"Enabled":false,"AllowLowFullnessReminder":true,"LowFullnessHint":25}""";
		check( hints.TryReload( out _ ) && hints.Current.AllowLowFullnessReminder && !hints.Current.Enabled
			&& !hints.Current.AllowV4FoodDebits, "reminder permission neither overrides Enabled false nor enables food debits" );
		var reminderPolicy = hints.Current;
		foreach ( var invalid in new[] { """{"AllowLowFullnessReminder":true}""",
			"""{"LowFullnessHint":25,"AllowLowFullnessReminder":1}""",
			"""{"LowFullnessHint":25,"AllowLowFullnessReminder":true,"AllowLowFullnessReminder":false}""" } )
		{
			data.Files[NeedsConfig.Path] = invalid;
			check( !hints.TryReload( out _ ) && ReferenceEquals( reminderPolicy, hints.Current ),
				"invalid reminder permission or missing threshold retains accepted policy" );
		}
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10,"LowFullnessHint":99}""";
		check( hints.TryReload( out _ ) && hints.Current.LowFullnessHint == 99 && !hints.Current.AllowLowFullnessReminder, "maximum hint without reminders" );
		var reminder = new NeedsController();
		const string allowed = """{"Enabled":true,"SecondsPerPoint":10,"LowFullnessHint":98,"AllowLowFullnessReminder":true}""";
		check( reminder.ApplyPolicy( reminderPolicy ) && !reminder.TrySetReminder( true )
			&& reminder.ApplyPolicy( hints.Current ) && !reminder.TrySetReminder( true ), "disabled Needs or missing permission rejects reminder" );
		check( reminder.ApplyPolicy( NeedsPolicy.Parse( allowed ) ) && reminder.Advance( 0, true )
			&& reminder.Advance( 20, true ) && reminder.Fullness == 98 && !reminder.TakeLowFullnessReminder()
			&& reminder.TrySetReminder( true ) && reminder.TakeLowFullnessReminder() && !reminder.TakeLowFullnessReminder(),
			"low fullness reminder requires opt-in and fires once at threshold" );
		check( reminder.TrySetReminder( false ) && reminder.TrySetReminder( true )
			&& reminder.ApplyPolicy( NeedsPolicy.Parse( allowed ) ) && reminder.Advance( 30, true )
			&& reminder.Restore( 1 ) == 1 && reminder.Fullness == 98 && !reminder.TakeLowFullnessReminder(),
			"preference toggle, equivalent reload and partial recovery never repeat a reminder" );
		check( reminder.TryApplyFoodDebit( 1, Guid.NewGuid(), 2, out var gained ) && gained == 2
			&& reminder.Fullness == 100 && !reminder.TakeLowFullnessReminder() && reminder.Advance( 50, true )
			&& reminder.TakeLowFullnessReminder() && !reminder.TakeLowFullnessReminder(),
			"food recovery above threshold rearms one reminder" );
		check( reminder.ApplyPolicy( hints.Current ) && !reminder.ReminderEnabled && !reminder.TakeLowFullnessReminder(),
			"permission revocation clears preference" );
		var active = hints.Current;
		foreach ( var value in new[] { "0", "100", "null", "1.5", "\"5\"", "5,\"LowFullnessHint\":6" } )
		{
			data.Files[NeedsConfig.Path] = "{\"Enabled\":false,\"AllowV4FoodDebits\":true,\"LowFullnessHint\":" + value + "}";
			check( !hints.TryReload( out _ ) && ReferenceEquals( active, hints.Current ),
				"bad fullness hint retains complete prior policy " + value );
		}
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":60}""";
		check( hints.TryReload( out _ ) && hints.Current.LowFullnessHint == null && !hints.Current.AllowV4FoodDebits,
			"omitting threshold turns hint off" );
		data.Files.Remove( NeedsConfig.Path );
		Approvals( check );
		Survival( check );
		Food( check );
		SharedPolicy( check );
		Roster( check );
		SharedReload( check );
		PairedSetup( check );
	}

	// Survival (f41cc45): new policy keys, stamina, water, consume debits, respawn, reconnect memory, consumables.
	private static void Survival( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		NeedsPolicy Parse( string json ) => NeedsPolicy.Parse( json );
		bool Rejects( string json )
		{
			try { NeedsPolicy.Parse( json ); return false; }
			catch ( System.Text.Json.JsonException ) { return true; }
		}

		// Policy: on by default, per-need switches, master switch, stamina rules handed to the owner.
		var defaults = NeedsPolicy.Defaults;
		check( defaults is { Enabled: true, FoodOn: true, WaterOn: true, StaminaOn: true, WaterSecondsPerPoint: 90, LowLevel: 25,
			LowStaminaRegenPercent: 50, StarveDamage: 1, StarveIntervalSeconds: 5, StarveMinHealth: 0, RespawnLevel: 50, RememberMinutes: 30 }
			&& defaults.Stamina == StaminaRules.Default && StaminaRules.Default.Valid,
			"survival defaults are on and stamina rules match the built-in table" );
		check( Parse( """{"Enabled":false}""" ) is { FoodOn: false, WaterOn: false, StaminaOn: false, Stamina.Enabled: false }
			&& Parse( """{"WaterEnabled":false}""" ) is { Enabled: true, FoodOn: true, WaterOn: false, StaminaOn: true }
			&& Parse( """{"StaminaEnabled":false}""" ) is { FoodOn: true, WaterOn: true, StaminaOn: false, Stamina.Enabled: false }
			&& Parse( """{"FoodEnabled":false}""" ) is { FoodOn: false, WaterOn: true, StaminaOn: true },
			"Enabled false turns every need off; each need has its own switch" );
		check( Parse( """{"SprintDrainPerSecond":30,"JumpCost":0,"StaminaRegenPerSecond":5,"StaminaRegenDelayMs":2500,"StaminaRecoverAt":40}""" ).Stamina
			== new StaminaRules( true, 30, 0, 5, 2.5f, 40 ), "stamina keys reach the owner's rules, delay in seconds" );
		check( Rejects( """{"Stamina":true}""" ) && Rejects( """{"waterEnabled":false}""" ) && Rejects( """{"LowLevel":25,"LowLevel":25}""" )
			&& Rejects( """{"StaminaRegenDelayMs":30001}""" ) && Rejects( """{"StarveIntervalSeconds":0}""" ) && Rejects( """{"RememberMinutes":1441}""" )
			&& Rejects( """{"LowLevel":100}""" ) && Rejects( """{"StarveMinHealth":100}""" ) && Rejects( """{"WaterEnabled":"false"}""" ),
			"unknown, miscased, duplicate, out-of-range and mistyped survival keys are rejected" );

		// Survival v2 (123813a): low and empty food or water slow movement; 25-100, Empty at most Low, defaults shared.
		check( defaults is { LowMoveSpeedPercent: NeedsDefaults.LowMoveSpeedPercent, EmptyMoveSpeedPercent: NeedsDefaults.EmptyMoveSpeedPercent }
			&& NeedsDefaults.LowMoveSpeedPercent == 85 && NeedsDefaults.EmptyMoveSpeedPercent == 70
			&& defaults is { WaterSecondsPerPoint: NeedsDefaults.WaterSecondsPerPoint, LowLevel: NeedsDefaults.LowLevel,
				LowStaminaRegenPercent: NeedsDefaults.LowRegenPercent, RespawnLevel: NeedsDefaults.RespawnLevel, SecondsPerPoint: NeedsDefaults.FoodSecondsPerPoint },
			"movement defaults are 85% low and 70% empty, and every policy default equals the shared NeedsDefaults" );
		check( Parse( """{"LowMoveSpeedPercent":25,"EmptyMoveSpeedPercent":25}""" ) is { LowMoveSpeedPercent: 25, EmptyMoveSpeedPercent: 25 }
			&& Parse( """{"LowMoveSpeedPercent":100,"EmptyMoveSpeedPercent":100}""" ) is { LowMoveSpeedPercent: 100, EmptyMoveSpeedPercent: 100 }
			&& Rejects( """{"LowMoveSpeedPercent":24}""" ) && Rejects( """{"EmptyMoveSpeedPercent":101}""" ) && Rejects( """{"LowMoveSpeedPercent":80.5}""" )
			&& Rejects( """{"LowMoveSpeedPercent":80,"EmptyMoveSpeedPercent":81}""" ) && Rejects( """{"EmptyMoveSpeedPercent":90}""" )
			&& !Rejects( """{"LowMoveSpeedPercent":80,"EmptyMoveSpeedPercent":80}""" ),
			"move percents are integers 25 to 100 and Empty may not be above Low (also against the default Low of 85)" );
		var move = Parse( """{"LowLevel":30,"LowMoveSpeedPercent":90,"EmptyMoveSpeedPercent":60}""" );
		check( move.MoveSpeedPercent( 100, 100 ) == 100 && move.MoveSpeedPercent( 31, 31 ) == 100
			&& move.MoveSpeedPercent( 30, 100 ) == 90 && move.MoveSpeedPercent( 100, 30 ) == 90 && move.MoveSpeedPercent( 1, 1 ) == 90
			&& move.MoveSpeedPercent( 0, 100 ) == 60 && move.MoveSpeedPercent( 100, 0 ) == 60 && move.MoveSpeedPercent( 0, 30 ) == 60,
			"move speed is 100 above LowLevel, Low at or below it, and Empty when food or water is 0" );
		var noFood = Parse( """{"FoodEnabled":false,"LowMoveSpeedPercent":90,"EmptyMoveSpeedPercent":60}""" );
		var noWater = Parse( """{"WaterEnabled":false,"LowMoveSpeedPercent":90,"EmptyMoveSpeedPercent":60}""" );
		var allOff = Parse( """{"Enabled":false,"LowMoveSpeedPercent":90,"EmptyMoveSpeedPercent":60}""" );
		check( noFood.MoveSpeedPercent( 0, 100 ) == 100 && noFood.MoveSpeedPercent( 0, 0 ) == 60 && noWater.MoveSpeedPercent( 100, 0 ) == 100
			&& noWater.MoveSpeedPercent( 10, 0 ) == 90 && allOff.MoveSpeedPercent( 0, 0 ) == 100,
			"a switched-off need never slows movement, and with survival off nothing does" );

		// Survival v2 source pins (host reload, client rules, movement). Read from the repo like the docs checks above.
		string Src( string path ) => File.ReadAllText( "Code/Roleplay/Modules/Needs/" + path ).ReplaceLineEndings( "\n" );
		string Span( string text, string start ) => text.Split( start ) is { Length: 2 } parts ? parts[1].Split( "\n\t}" )[0] : "";
		var host = Src( "Server/GameManager.Survival.Server.cs" );
		check( host.Contains( "[ConCmd( \"rp_needs_reload\", ConVarFlags.Server | ConVarFlags.Admin," )
			&& Span( host, "public static void NeedsReloadCommand( Connection caller )" ).Contains( "if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager ) return;" ),
			"rp_needs_reload is a server admin command that runs only for the host of a dedicated server" );
		var reload = Span( host, "internal bool ReloadSurvival( out string report )" );
		int At( string part ) => reload.IndexOf( part, StringComparison.Ordinal );
		check( At( "if ( !staged.TryReload( out var error ) ) { report = error; return false; }" ) is > 0 and var staged
			&& At( "if ( !needsSetup.TryReload( out error ) ) { report = error; return false; }" ) is var policy && policy > staged
			&& At( "consumables.Replace( staged );" ) > policy && At( "needs.ApplyPolicy( needsSetup.Policy );" ) > policy,
			"a reload stages consumables.json first, then needs.json, and changes nothing unless both are valid" );
		check( reload.Contains( "if ( session.Needs is null && session.Owner is { } owner ) JoinNeeds( owner, session );" )
			&& reload.Contains( "if ( session.Survival is { } state ) state.RulesSent = false;" ),
			"a reload gives players without survival a handle and pushes the new rules to everyone" );
		var rulesRpc = Span( Src( "Shared/GameManager.Survival.cs" ), "private void ReceiveSurvivalRules(" );
		check( rulesRpc.Contains( "int lowMovePercent, int emptyMovePercent" ) && rulesRpc.Contains( "#if !SERVER" )
			&& rulesRpc.Contains( "|| lowMovePercent is < 25 or > 100 || emptyMovePercent is < 25 or > 100" )
			&& rulesRpc.Contains( "int foodSecondsPerPoint, int waterSecondsPerPoint" )
			&& rulesRpc.Contains( "|| foodSecondsPerPoint is < 1 or > 3600 || waterSecondsPerPoint is < 1 or > 3600 ) return;" )
			&& rulesRpc.IndexOf( ") return;", StringComparison.Ordinal ) < rulesRpc.IndexOf( "DrnSurvival.ReceiveRules(", StringComparison.Ordinal ),
			"the owner drops survival rules whose move percents are outside 25-100 or seconds per point outside 1-3600 (e7eaa05), before applying them" );
		var movement = Src( "Shared/DrnStaminaMovement.cs" );
		var apply = Span( movement, "private void ApplySpeeds( PlayerController controller, int percent, bool clampRun )" );
		var release = Span( movement, "private void ReleaseSpeeds( PlayerController controller )" );
		check( apply.Contains( "percent = Math.Clamp( percent, 25, 100 );" ) && apply.Contains( "if ( float.IsNaN( appliedWalk ) || controller.WalkSpeed != appliedWalk ) baseWalk = controller.WalkSpeed;" )
			&& apply.Contains( "appliedRun = clampRun ? MathF.Min( baseRun * scale, appliedWalk ) : baseRun * scale;" ) && apply.Contains( "appliedDucked = baseDucked * scale;" ),
			"walk, run and crouch scale by the percent, run is held to walk while exhausted, and a speed someone else set becomes the new base" );
		check( release.Contains( "if ( !float.IsNaN( appliedWalk ) && controller.WalkSpeed == appliedWalk ) controller.WalkSpeed = baseWalk;" )
			&& release.Contains( "controller.RunSpeed == appliedRun ) controller.RunSpeed = baseRun;" ) && release.Contains( "controller.DuckedSpeed == appliedDucked ) controller.DuckedSpeed = baseDucked;" )
			&& movement.Contains( "ApplySpeeds( controller, DrnSurvival.MoveSpeedPercent, false );" ),
			"releasing restores only speeds still at our own value; the slowdown applies with stamina off too" );

		// StaminaMeter: pure arithmetic shared by host, owner prediction and the dev session.
		var rules = StaminaRules.Default with { SprintDrainPerSecond = 12, JumpCost = 10 };
		var meter = new StaminaMeter();
		check( meter.Value == 100 && !meter.Exhausted && meter.CanSprint( rules ) && meter.CanJump( rules ), "stamina starts full" );
		meter.Spend( 1, 0, rules );
		meter.Spend( 0, 2, rules );
		var spent = meter.Value;
		meter.Spend( -1, -3, rules );
		meter.Spend( float.NaN, 0, rules );
		meter.Spend( float.PositiveInfinity, 0, rules );
		check( spent == 68 && meter.Value == 68, "sprint and jumps cost their rates; negative and non-finite input is ignored" );
		meter.Rest( 0.5f, 100, rules );
		var waited = meter.Value;
		meter.Rest( 1, 100, rules );
		var regained = meter.Value;
		meter.Rest( 1, 50, rules );
		check( waited == 68 && regained == 75.5f && meter.Value == 83,
			"regen waits for the delay, counts only time after it and scales by the low-needs percent" );
		meter.Spend( 10, 0, rules );
		check( meter.Value == 0 && meter.Exhausted && !meter.CanSprint( rules ) && !meter.CanJump( rules ), "empty meter exhausts" );
		meter.Rest( 2, 100, rules );
		var tired = (meter.Value, meter.Exhausted, meter.CanSprint( rules ), meter.CanJump( rules ));
		meter.Rest( 1, 100, rules );
		check( tired == (15, true, false, false) && meter.Value == 30 && !meter.Exhausted && meter.CanSprint( rules ) && meter.CanJump( rules ),
			"exhaustion lasts until RecoverAt, even with enough for a jump" );
		meter.Set( 5, false );
		check( meter.CanSprint( rules ) && !meter.CanJump( rules ) && meter.Restore( float.NaN ) == 0 && meter.Restore( -1 ) == 0
			&& meter.Restore( 200 ) == 95 && meter.Value == 100, "jump needs its full cost; restore is capped and ignores bad input" );
		var off = rules with { Enabled = false };
		meter.Set( 0, true );
		var allowed = meter.CanSprint( off ) && meter.CanJump( off );
		meter.Spend( 10, 5, off );
		check( allowed && meter.Value == 100 && !meter.Exhausted, "stamina off allows everything and keeps the meter full" );
		check( !(rules with { RegenDelay = 31 }).Valid && !(rules with { JumpCost = float.NaN }).Valid
			&& !(rules with { SprintDrainPerSecond = -1 }).Valid, "out-of-range stamina rules are invalid" );

		// NeedsController: water drains on its own rate; consume preview and debit are capped and replay-safe.
		var player = new NeedsController();
		check( player.ApplyPolicy( Parse( """{"SecondsPerPoint":3600,"WaterSecondsPerPoint":10}""" ) ) && player.Advance( 0, true )
			&& player.Advance( 25, true ) && player.Water == 98 && player.Fullness == 100, "water drains at its own rate" );
		check( player.ApplyPolicy( Parse( """{"SecondsPerPoint":3600,"WaterSecondsPerPoint":10,"WaterEnabled":false}""" ) )
			&& player.Advance( 100, true ) && player.Advance( 1000, true ) && player.Water == 98
			&& player.ApplyPolicy( Parse( """{"SecondsPerPoint":3600,"WaterSecondsPerPoint":10}""" ) )
			&& player.Advance( 2000, true ) && player.Advance( 2010, true ) && player.Water == 97,
			"water switch pauses only water and resumes without charging the gap" );
		var soda = new DrnConsumable( "pack.soda", DrnConsumableKind.Drink, 15, 40, 80, "Soda" );
		player.Stamina.Spend( 5, 0, rules );
		check( player.PreviewConsume( soda ) == (0, 3, 60) && player.Water == 97 && player.Stamina.Value == 40,
			"consume preview is capped at 100 per need and changes nothing" );
		var receipt = Guid.NewGuid();
		check( player.TryApplyConsumeDebit( 1, receipt, soda, out var gained ) && gained == (0, 3, 60)
			&& player.Water == 100 && player.Stamina.Value == 100, "consume debit applies the capped values" );
		check( !player.TryApplyConsumeDebit( 1, receipt, soda, out var replay ) && replay == default
			&& !player.TryApplyConsumeDebit( 1, Guid.NewGuid(), soda, out _ ) && !player.TryApplyConsumeDebit( 2, receipt, soda, out _ )
			&& !player.TryApplyConsumeDebit( 3, Guid.Empty, soda, out _ ) && player.TryApplyConsumeDebit( 2, Guid.NewGuid(), soda, out _ )
			&& !player.TryApplyFoodDebit( 2, Guid.NewGuid(), 5, out _ ), "consume debit refuses replayed sequences and receipts, shared with food" );
		check( !player.Advance( 2011, false ) && player.PreviewConsume( soda ) == default
			&& player.TryApplyConsumeDebit( 4, Guid.NewGuid(), soda, out var paused ) && paused == default,
			"paused player previews nothing and a committed debit retires without effect" );
		player.Recall( 30, 70 );
		player.Stamina.Spend( 2, 0, rules );
		player.ApplyRespawn( 50 );
		var respawned = (player.Fullness, player.Water, player.Stamina.Value);
		player.ApplyRespawn( 20 );
		check( respawned == (50, 70, 100) && player.Fullness == 50 && player.Water == 70, "respawn raises food and water to the floor only and fills stamina" );
		player.Recall( 150, -5 );
		check( player.Fullness == 100 && player.Water == 0, "recall clamps remembered values" );

		// NeedsLifecycle: food and water remembered by account for RememberMinutes, taken once.
		var life = new NeedsLifecycle();
		check( life.ApplyPolicy( Parse( """{"RememberMinutes":1}""" ) ), "one-minute memory policy" );
		life.Remember( 42, 30, 60, 1000 );
		var recalled = life.TryRecall( 42, 1060, out var food, out var water ) && (food, water) == (30, 60);
		check( recalled && !life.TryRecall( 42, 1060, out _, out _ ), "remembered values return once within RememberMinutes" );
		life.Remember( 42, 30, 60, 1000 );
		check( !life.TryRecall( 42, 1060.5, out food, out water ) && (food, water) == (0, 0), "remembered values expire" );
		life.Remember( 0, 30, 60, 1000 );
		life.Remember( 7, 30, 60, double.NaN );
		life.Remember( 8, 150, -5, 1000 );
		check( !life.TryRecall( 0, 1000, out _, out _ ) && !life.TryRecall( 7, 1000, out _, out _ )
			&& life.TryRecall( 8, 1000, out food, out water ) && (food, water) == (100, 0), "memory ignores bad accounts and clocks and clamps values" );
		for ( var account = 1; account <= 4096; account++ ) life.Remember( account, 1, 1, 2000 );
		life.Remember( 5000, 1, 1, 2000 );
		check( !life.TryRecall( 5000, 2000, out _, out _ ) && life.TryRecall( 4096, 2000, out _, out _ ), "memory holds at most 4096 accounts" );
		life = new NeedsLifecycle();
		var session = Guid.NewGuid();
		var joined = life.ApplyPolicy( Parse( """{"RememberMinutes":5}""" ) );
		check( life.TryJoin( session, true, out var handle ) && joined, "memory join" );
		handle.Account = 77;
		handle.Recall( 40, 55 );
		check( life.Disconnect( session, handle ) && life.TryRecall( 77, out food, out water ) && (food, water) == (40, 55),
			"disconnect remembers the account's food and water" );
		joined = life.ApplyPolicy( Parse( """{"RememberMinutes":0}""" ) );
		check( life.TryJoin( session, true, out handle ) && joined, "no-memory join" );
		handle.Account = 78;
		check( life.Disconnect( session, handle ) && !life.TryRecall( 78, out _, out _ ), "RememberMinutes 0 remembers nothing" );

		// Consumables: operator file, then built-in table, then older food approvals.
		bool Invalid( string json )
		{
			try { ConsumableValues.Parse( json ); return false; }
			catch ( System.Text.Json.JsonException ) { return true; }
		}
		var parsed = ConsumableValues.Parse( """{"pack.soda":{"Kind":"drink","Water":20,"Stamina":10,"Name":"Cola"},"pack.bun":{"Food":5}}""" );
		check( parsed.Count == 2 && parsed["pack.soda"] == new DrnConsumable( "pack.soda", DrnConsumableKind.Drink, 0, 20, 10, "Cola" )
			&& parsed["pack.bun"] == new DrnConsumable( "pack.bun", DrnConsumableKind.Food, 5, 0, 0, "pack.bun" ),
			"consumables parse Kind, values and Name, defaulting to food named by ID" );
		foreach ( var bad in new[] { "[]", "null", "{", """{"Pack.soda":{"Food":1}}""", """{"soda":{"Food":1}}""",
			"""{"a.b":{"Food":1},"a.b":{"Food":2}}""", """{"a.b":{}}""", """{"a.b":{"Food":0,"Water":0,"Stamina":0}}""",
			"""{"a.b":{"Food":101}}""", """{"a.b":{"Water":-1}}""", """{"a.b":{"Stamina":1.5}}""", """{"a.b":{"Food":"5"}}""",
			"""{"a.b":{"Food":1,"Kind":"snack"}}""", """{"a.b":{"Food":1,"Kind":1}}""", """{"a.b":{"Food":1,"Kind":"Drink"}}""",
			"""{"a.b":{"Food":1,"Name":""}}""", """{"a.b":{"Food":1,"Name":"a\nb"}}""", """{"a.b":{"Food":1,"Name":"<b>"}}""",
			"""{"a.b":{"Food":1,"Name":"123456789012345678901234567890123"}}""", """{"a.b":{"Food":1,"Name":5}}""",
			"""{"a.b":{"Food":1,"Food":2}}""", """{"a.b":{"Food":1,"Colour":"red"}}""", """{"a.b":5}""" } )
			check( Invalid( bad ), "invalid consumables rejected " + bad );
		string Entries( int count ) => "{" + string.Join( ",", Enumerable.Range( 0, count ).Select( i => $"\"pack.item{i}\":{{\"Food\":1}}" ) ) + "}";
		check( ConsumableValues.Parse( Entries( 256 ) ).Count == 256 && Invalid( Entries( 257 ) ), "consumables hold at most 256 products" );

		var values = new ConsumableValues();
		var approvals = new FoodApprovals();
		data.Files[FoodApprovals.Path] = """{"orchardtray.apple":15,"orchardtray.pear":20}""";
		// Built-in IDs are pack.product (251bad5); the operator file overrides drn.apple.
		data.Files[ConsumableValues.Path] = """{"drn.apple":{"Food":1},"orchardtray.apple":{"Kind":"drink","Water":7}}""";
		DrnConsumable Resolve( string id ) => values.TryResolve( id, approvals, out var item ) ? item : default;
		check( approvals.TryReload( out _ ) && values.TryReload( out var consumableError ) && consumableError == null && values.Count == 2
			&& Resolve( "drn.apple" ) == new DrnConsumable( "drn.apple", DrnConsumableKind.Food, 1, 0, 0, "drn.apple" )
			&& Resolve( "drn.water" ) is { Kind: DrnConsumableKind.Drink, Food: 0, Water: 40, Stamina: 0 }
			&& Resolve( "orchardtray.apple" ) is { Kind: DrnConsumableKind.Drink, Food: 0, Water: 7 }
			&& Resolve( "orchardtray.pear" ) == new DrnConsumable( "orchardtray.pear", DrnConsumableKind.Food, 20, 0, 0, "orchardtray.pear" )
			&& Resolve( "orchardtray.plum" ) == default && !values.TryResolve( null, approvals, out _ )
			&& Resolve( "drn.soda" ) is { Water: 25, Stamina: 15 } && !values.TryResolve( "orchardtray.pear", null, out _ ),
			"consumable lookup: operator file, then built-in table, then food approvals" );
		data.Files[ConsumableValues.Path] = "{";
		check( !values.TryReload( out consumableError ) && consumableError?.Contains( ConsumableValues.Path ) == true
			&& Resolve( "drn.apple" ).Food == 1, "invalid consumables file keeps accepted values" );
		data.Files.Remove( ConsumableValues.Path );
		check( values.TryReload( out _ ) && values.Count == 0 && Resolve( "drn.apple" ) is { Food: 15, Water: 5 },
			"missing consumables file returns to the built-in table" );
		data.Files.Remove( FoodApprovals.Path );
	}

	private static void PairedSetup( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		var setup = new NeedsSetup();
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"AllowV4FoodDebits":true,"ShowFoodPicker":1}""";
		check( !setup.TryReload( out _ ) && setup.Policy == NeedsPolicy.Defaults && setup.Policy.ShowFoodPicker
			&& setup.ShowFoodPicker && setup.ShowFoodInfo && !setup.DebitsEnabled, "invalid picker opt-in retains on-by-default setup without debits" );
		data.Files.Remove( NeedsConfig.Path );
		var reads = data.Reads;
		var writes = data.Writes;
		const string apple = "orchardtray.apple";
		check( setup.TryReload( out _ ) && setup.Policy == NeedsPolicy.Defaults && setup.Policy.SecondsPerPoint == 120 && !setup.DebitsEnabled
			&& !setup.Food.TryGetPoints( apple, out _ ) && data.Reads == reads, "missing pair starts with default survival and no food approvals" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":30,"AllowV4FoodDebits":true}""";
		data.Files[FoodApprovals.Path] = """{"orchardtray.apple":15}""";
		check( setup.TryReload( out _ ) && setup.ShowFoodInfo && setup.DebitsEnabled && setup.Policy is { Enabled: true, SecondsPerPoint: 30 }
			&& setup.Food.TryGetPoints( apple, out var points ) && points == 15 && data.Reads == reads + 2,
			"one read per policy publishes the pair" );
		var policy = setup.Policy;
		var food = setup.Food;
		check( !policy.AvoidFoodWaste && !setup.AvoidFoodWaste, "food suggestions allow clipped gains by default" );
		foreach ( var invalid in new[] { """{"AvoidFoodWaste":true}""", """{"ShowFoodSuggestion":false,"AvoidFoodWaste":true}""",
			"""{"ShowFoodSuggestion":true,"AvoidFoodWaste":1}""" } )
		{
			data.Files[NeedsConfig.Path] = invalid;
			check( !setup.TryReload( out _ ) && setup.Policy == policy && setup.Food == food,
				"avoiding waste requires suggestions and an explicit boolean" );
		}
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"ShowFoodSuggestion":true,"AvoidFoodWaste":true}""";
		var selective = new NeedsSetup();
		check( selective.TryReload( out _ ) && selective.AvoidFoodWaste && !selective.DebitsEnabled,
			"avoiding waste does not enable food debits" );
		check( !selective.ShowFoodCapacity, "capacity defaults off" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"ShowFoodCapacity":true,"ShowFoodPicker":false}""";
		check( selective.TryReload( out _ ) && selective.ShowFoodCapacity && !selective.DebitsEnabled,
			"capacity needs neither picker nor debits" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"ShowFoodCapacity":true,"ShowFoodInfo":false}""";
		check( !selective.TryReload( out _ ) && selective.ShowFoodCapacity, "capacity requires food info and retains prior setup" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"LowFullnessHint":70}""";
		check( selective.TryReload( out _ ) && selective.LowFullnessTarget == null, "threshold alone does not show distance" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"LowFullnessHint":70,"ShowLowFullnessDistance":true}""";
		check( selective.TryReload( out _ ) && selective.LowFullnessTarget == 70, "explicit distance uses exact threshold" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"ShowLowFullnessDistance":true}""";
		check( !selective.TryReload( out _ ) && selective.LowFullnessTarget == 70, "distance requires a threshold and retains last valid pair" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"ShowFoodSuggestion":true,"ShowFoodPicker":false}""";
		check( !setup.ShowFoodSuggestion && !setup.TryReload( out _ ) && setup.Policy == policy && setup.Food == food,
			"suggestions default off and cannot override a hidden picker" );
		data.Files[NeedsConfig.Path] = """{"ShowFoodInfo":"false"}""";
		check( !setup.TryReload( out _ ) && setup.ShowFoodInfo && setup.Policy == policy && setup.Food == food,
			"invalid food information preference preserves accepted pair" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"AllowV4FoodDebits":"false"}""";
		check( !setup.TryReload( out _ ) && setup.DebitsEnabled && setup.Policy == policy && setup.Food == food,
			"invalid opt-out retains the exact authorized pair" );
		data.Files[NeedsConfig.Path] = "{}";
		data.Files[FoodApprovals.Path] = "{";
		bool Retained() => !setup.TryReload( out var error ) && error?.Contains( FoodApprovals.Path ) == true
			&& setup.DebitsEnabled && setup.Policy == policy && setup.Food == food && food.TryGetPoints( apple, out var old ) && old == 15;
		check( Retained(), "invalid food cannot publish disabled candidate" );
		data.Files[FoodApprovals.Path] = "{}";
		data.FailPath = FoodApprovals.Path;
		check( Retained(), "food read failure preserves both snapshots" );
		data.FailPath = null;
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":60}""";
		data.Files[FoodApprovals.Path] = """{"orchardtray.apple":15}""";
		check( setup.TryReload( out _ ) && setup.Policy.Enabled && !setup.DebitsEnabled && setup.Food.TryGetPoints( apple, out _ ),
			"valid omission revokes debit opt-in while keeping hunger enabled" );
		data.Files[NeedsConfig.Path] = "{}";
		data.Files[FoodApprovals.Path] = "{}";
		check( !food.TryReload( out _ ) && setup.TryReload( out _ ) && setup.Policy is { Enabled: true, AllowV4FoodDebits: false }
			&& !setup.DebitsEnabled && !setup.Food.TryGetPoints( apple, out _ ) && food.TryGetPoints( apple, out _ ),
			"only paired reset restores defaults and clears published food" );
		var reset = setup.Policy;
		data.Files.Remove( FoodApprovals.Path );
		check( !setup.TryReload( out _ ) && setup.Policy == reset && data.Writes == writes,
			"missing food after explicit reset fails without writes" );
		data.Files.Remove( NeedsConfig.Path );
	}

	private static void SharedReload( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		const string path = NeedsConfig.Path;
		const string normal = """{"Enabled":true,"SecondsPerPoint":60}""";
		var reads = data.Reads;
		var writes = data.Writes;
		var life = new NeedsLifecycle();
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		check( life.TryReload( out _ ) && life.ApplyPolicy( NeedsPolicy.Parse( normal ) )
			&& !life.TryReload( out var missing ) && missing?.Contains( path ) == true && data.Reads == reads,
			"missing initial file cannot replace an explicit snapshot" );
		check( life.TryJoin( a, true, out var first ) && first.Enabled, "first inherits supplied policy" );
		check( life.TryJoin( b, true, out var second ) && second.Enabled, "second inherits supplied policy" );
		bool Play( double now, int left, int right ) =>
			life.Sample( a, first, now, true, true, true ) && life.Sample( b, second, now, true, true, true )
			&& first.Fullness == left && second.Fullness == right;
		data.Files[path] = normal;
		check( life.TryReload( out _ ) && life.Sample( a, first, 0, true, true, true )
			&& Play( 30, 100, 100 ) && Play( 90, 99, 99 ) && data.Reads == reads + 1,
			"one shared read with staggered starts" );
		data.Files[path] = "{";
		check( !life.TryReload( out _ ), "reject invalid shared edit" );
		data.Files.Remove( path );
		check( !life.TryReload( out _ ), "reject missing shared edit" );
		data.Files[path] = """{"Enabled":true,"SecondsPerPoint":15}""";
		data.FailPath = path;
		check( !life.TryReload( out _ ) && Play( 120, 98, 99 ) && data.Reads == reads + 3,
			"failed replacements preserve both original deadlines" );
		data.FailPath = null;
		check( life.TryReload( out _ ) && Play( 500, 98, 99 ) && Play( 507.5, 98, 98 ),
			"shorter interval preserves only peer half-point" );
		data.Files[path] = normal;
		check( life.TryReload( out _ ) && Play( 700, 98, 98 ) && Play( 730, 97, 98 ),
			"restored interval preserves only first half-point" );
		life.Clear();
		check( life.TryJoin( a, true, out var replacement ) && !life.TryGetStatus( b, second, out _ )
			&& life.Sample( a, replacement, 900, true, true, true )
			&& life.Sample( a, replacement, 960, true, true, true ) && replacement.Fullness == 99,
			"clear retains policy for fresh joins" );
		data.Files[path] = "{}";
		check( life.TryReload( out _ ) && replacement.Enabled && life.Policy.SecondsPerPoint == NeedsPolicy.Defaults.SecondsPerPoint
			&& replacement.Fullness == 99 && data.Reads == reads + 6 && data.Writes == writes,
			"explicit reset restores defaults without per-player reads or writes" );
		data.Files.Remove( path );
	}

	private static void Lifecycle( Action<bool,string> check, FoodApprovals approvals, ProductCatalog catalog, string food )
	{
		var data = FileSystem.Data;
		var io = (data.Probes, data.Reads, data.Writes);
		var life = new NeedsLifecycle();
		var enabled = NeedsPolicy.Parse( """{"Enabled":true,"SecondsPerPoint":60,"LowFullnessHint":99,"AllowLowFullnessReminder":true}""" );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		check( life.ApplyPolicy( enabled ) && !life.TryJoin( a, false, out var absent ) && absent == null,
			"readiness required before joining needs lifecycle" );
		check( life.TryJoin( a, true, out var first ), "first needs handle" );
		check( life.TryJoin( b, true, out var second ), "second needs handle" );
		bool Play( Guid id, NeedsController handle, double now ) => life.Sample( id, handle, now, true, true, true );
		check( Play( a, first, 0 ) && Play( b, second, 0 ) && Play( a, first, 30 )
			&& !life.Sample( a, first, 31, false, true, true ) && Play( a, first, 130 )
			&& Play( b, second, 130 ) && second.Fullness == 98 && first.Fullness == 100
			&& Play( a, first, 160 ) && first.Fullness == 99, "readiness gap retains fraction without pausing peer" );
		check( !life.Sample( a, first, 161, true, false, true ) && Play( a, first, 300 )
			&& Play( a, first, 330 ) && !life.Sample( a, first, 331, true, true, false )
			&& Play( a, first, 600 ) && first.Fullness == 99 && Play( a, first, 630 ) && first.Fullness == 98,
			"death and inactivity each pause only the inactive gap" );
		int Gain( NeedsController handle ) => life.PreviewFood( a, handle, approvals, catalog, food, 1 );
		bool Retired( NeedsController handle ) => !life.TryGetStatus( a, handle, out var status )
			&& status == default && Gain( handle ) == 0;
		check( life.TryGetStatus( a, first, out var saved ) && saved == new NeedsStatus( 98, true )
			&& Gain( first ) == 2 && Retired( second ) && Retired( null ), "exact active preview and crossed handles" );
		check( !life.Sample( a, first, 631, true, false, true ) && Gain( first ) == 0
			&& life.TryGetStatus( a, first, out var paused ) && paused == saved, "paused status without preview" );
		var disabled = NeedsPolicy.Parse( """{"Enabled":false,"LowFullnessHint":99,"AllowLowFullnessReminder":true}""" );
		check( life.ApplyPolicy( disabled ) && !Play( a, first, 650 ) && Gain( first ) == 0
			&& life.TryGetStatus( a, first, out var off ) && off == new NeedsStatus( 98, false )
			&& life.ApplyPolicy( enabled ) && Gain( first ) == 0 && Play( a, first, 660 ) && Gain( first ) == 2
			&& Play( a, first, 720 ) && first.Fullness == 97 && saved.Fullness == 98,
			"disabled interval preserves fullness and preview waits for a new active sample" );
		check( first.TrySetReminder( true ) && first.ShouldHintLowFullness && !second.ReminderEnabled
			&& life.Disconnect( a, first ) && Retired( first ) && !first.ReminderEnabled
			&& !first.TakeLowFullnessReminder() && !first.TrySetReminder( true ), "disconnect retires exact needs handle and due reminder" );
		check( life.TryJoin( a, true, out var fresh ) && fresh != first && fresh.Fullness == 100,
			"same-ID reconnect starts with fresh needs" );
		check( Play( a, fresh, 700 ) && !Play( a, first, 900 ) && !Play( a, second, 900 )
			&& !life.Sample( a, first, 901, false, false, false ) && !life.Disconnect( a, first )
			&& Play( a, fresh, 760 ) && fresh.Fullness == 99 && second.Fullness == 98
			&& !fresh.ReminderEnabled && !fresh.TakeLowFullnessReminder(),
			"stale and crossed handles cannot interrupt fresh active clock" );
		check( Retired( first ) && Gain( fresh ) == 1 && life.TryGetStatus( a, fresh, out var current )
			&& current == new NeedsStatus( 99, true ), "only replacement status and preview survive" );
		life.Clear();
		life.Clear();
		check( Retired( fresh ), "clear invalidates status and preview" );
		check( !Play( a, fresh, 800 ) && !Play( b, second, 800 )
			&& !life.Disconnect( b, second ) && io == (data.Probes, data.Reads, data.Writes),
			"lifecycle clear retires both players without storage access" );
	}

	private static void Roster( Action<bool,string> check )
	{
		var roster = new NeedsRoster();
		var config = new NeedsConfig();
		var data = FileSystem.Data;
		var io = (data.Probes, data.Reads, data.Writes);
		var reloadProbes = 0;
		bool Apply( string json )
		{
			data.Files[NeedsConfig.Path] = json;
			var before = data.Probes;
			var loaded = config.TryReload( out _ );
			reloadProbes += data.Probes - before;
			return loaded && roster.ApplyPolicy( config.Current );
		}

		check( !roster.TryJoin( Guid.Empty, out var empty ) && empty == null && roster.Count == 0,
			"empty session cannot join" );
		var ids = Enumerable.Range( 0, 64 ).Select( _ => Guid.NewGuid() ).ToArray();
		var players = new NeedsController[ids.Length];
		check( ids.Select( (id,i) => roster.TryJoin( id, out players[i] ) ).All( joined => joined )
			&& roster.Count == ids.Length && players.Distinct().Count() == ids.Length
			&& players.All( p => p.Enabled && p.Policy == NeedsPolicy.Defaults ), "roster starts with distinct default sessions" );
		var id = ids[0];
		var old = players[0];
		check( !roster.TryJoin( id, out var duplicate ) && duplicate == null && !roster.Leave( id, players[1] )
			&& !roster.Leave( id, null ) && roster.TryGet( id, out var actual ) && actual == old,
			"duplicate join and foreign leave retain exact member" );
		check( Apply( """{"Enabled":true,"SecondsPerPoint":60}""" ) && players.All( p => p.Advance( 0, true )
			&& p.Advance( 90, true ) && p.Fullness == 99 ), "single shared activation across roster" );
		check( Apply( """{"Enabled":false}""" ) && players.All( p => !p.Enabled && p.Restore( 1 ) == 0 )
			&& Apply( """{"Enabled":true,"SecondsPerPoint":12}""" ) && !roster.ApplyPolicy( null )
			&& players.All( p => p.Advance( 1000, true ) && p.Fullness == 99
				&& p.Advance( 1006, true ) && p.Fullness == 98 ), "roster preserves half point across disabled gap" );
		foreach ( var (key, expected) in new[] { (Guid.Empty, old), (Guid.NewGuid(), old), (id, players[1]), (id, null) } )
			check( !roster.Advance( key, expected, 5000, true ) && roster.Preview( key, expected, 10 ) == 0
				&& old.Fullness == 98 && players[1].Fullness == 98, "foreign or absent roster operation is inert" );
		check( roster.Preview( id, old, 10 ) == 2 && roster.Preview( id, old, 10 ) == 2
			&& old.Fullness == 98 && roster.Advance( id, old, 1012, true )
			&& !roster.Advance( id, old, 1013, false ) && roster.Preview( id, old, 1 ) == 0
			&& roster.Advance( id, old, 2000, true ) && roster.Advance( id, old, 2006, true )
			&& roster.Preview( id, old, 10 ) == 3, "current preview is pure and paused progress resumes" );
		check( roster.Leave( id, old ) && !roster.TryGet( id, out _ ) && roster.Preview( id, old, 1 ) == 0
			&& !roster.Advance( id, old, 2007, true ) && roster.Count == 63, "leave detaches controller from roster operations" );
		var lateSoda = new DrnConsumable( "pack.soda", DrnConsumableKind.Drink, 15, 40, 80, "Soda" );
		var (lateFood, lateWater) = (old.Fullness, old.Water);
		// A debit on a paused handle retires its sequence without effect, so only the gain and the needs are pinned.
		check( !old.Enabled && old.Restore( 10 ) == 0 && old.PreviewConsume( lateSoda ) == (0, 0, 0)
			&& (old.TryApplyConsumeDebit( 1, Guid.NewGuid(), lateSoda, out var lateGain ) | true) && lateGain == default
			&& (old.Fullness, old.Water) == (lateFood, lateWater),
			"a left handle is retired: disabled, no restore, no consume preview or debit (251bad5)" );
		check( roster.TryJoin( id, out var fresh ) && fresh != old && fresh.Fullness == 100
			&& !roster.Leave( id, old ) && roster.TryGet( id, out actual ) && actual == fresh
			&& roster.Advance( id, fresh, 8000, true ) && roster.Advance( id, fresh, 8012, true ) && fresh.Fullness == 99
			&& players.Skip( 1 ).All( p => p.Fullness == 98 ), "delayed leave cannot remove fresh same-ID session" );
		check( !roster.Advance( id, old, 9000, true ) && !roster.Advance( id, old, 9001, false )
			&& roster.Preview( id, old, 10 ) == 0 && roster.Preview( id, fresh, 10 ) == 1
			&& roster.Advance( id, fresh, 8024, true ) && fresh.Fullness == 98,
			"stale operations cannot read, advance or pause the same-ID replacement" );
		roster.Clear();
		roster.Clear();
		check( !roster.Advance( id, fresh, 8025, true ) && roster.Preview( id, fresh, 1 ) == 0
			&& roster.Count == 0
			&& ids.All( key => !roster.TryGet( key, out _ ) ), "clear retires active and replacement controllers" );
		check( roster.TryJoin( id, out var later ) && !roster.Leave( id, fresh )
			&& later.Advance( 0, true ) && later.Advance( 12, true ) && later.Fullness == 99
			&& data.Probes == io.Probes + reloadProbes && data.Reads == io.Reads + 3 && data.Writes == io.Writes,
			"post-clear join inherits policy with only three operator reads" );
		roster.Clear();
		data.Files.Remove( NeedsConfig.Path );
	}

	private static void SharedPolicy( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		var source = new NeedsConfig();
		var first = new NeedsController();
		var second = new NeedsController();
		var reads = data.Reads;
		var writes = data.Writes;
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":60}""";
		check( source.TryReload( out _ ), "one operator read for both sessions" );
		var shared = source.Current;
		var probes = data.Probes;
		check( first.ApplyPolicy( shared ) && second.ApplyPolicy( shared ) && first.Advance( 0, true )
			&& second.Advance( 30, true ) && first.Advance( 90, true ) && second.Advance( 90, true )
			&& first.Fullness == 99 && second.Fullness == 99 && data.Probes == probes && data.Reads == reads + 1,
			"shared policy applies without per-session checks or reads" );
		data.Files.Remove( NeedsConfig.Path );
		check( !first.ApplyPolicy( null ) && !first.TryReload( out var error ) && error?.Contains( NeedsConfig.Path ) == true
			&& first.PreviewRestore( 1 ) == 1 && first.Advance( 120, true ) && first.Fullness == 98,
			"null and missing first standalone read preserve shared policy and active clock" );
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10}""";
		check( source.TryReload( out _ ) && shared.SecondsPerPoint == 60 && second.Advance( 120, true )
			&& second.Fullness == 99, "publishing a replacement cannot mutate captured snapshot" );
		var faster = source.Current;
		check( first.ApplyPolicy( faster ) && second.ApplyPolicy( faster ) && first.PreviewRestore( 1 ) == 0
			&& second.PreviewRestore( 1 ) == 0 && first.Advance( 500, true ) && second.Advance( 500, true )
			&& first.Advance( 505, true ) && second.Advance( 505, true )
			&& first.Fullness == 98 && second.Fullness == 98, "rate change preserves each session fraction separately" );
		check( first.Restore( 1 ) == 1 && first.ApplyPolicy( NeedsPolicy.Parse( """{"Enabled":false}""" ) ) && !first.Enabled
			&& second.ApplyPolicy( faster ) && second.Advance( 515, true ) && second.Fullness == 97
			&& first.Fullness == 99 && data.Writes == writes && data.Reads == reads + 2,
			"local disable and restore leave peer clock running with two total reads" );
		data.Files.Remove( NeedsConfig.Path );
	}

	private static void Food( Action<bool,string> check )
	{
		const string apple = "orchardtray.apple";
		const string pear = "orchardtray.pear";
		var data = FileSystem.Data;
		var player = new NeedsController();
		var approvals = new FoodApprovals();
		data.Files[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":60}""";
		data.Files[FoodApprovals.Path] = """{"orchardtray.apple":15}""";
		check( player.TryReload( out _ ) && player.Advance( 0, true ) && player.Advance( 1200, true )
			&& player.Fullness == 80 && approvals.TryReload( out _ ), "food preview active fixture" );
		ProductDefinition[] products = [new( 1, apple, "Apple", "Red apple" ), new( 1, pear, "Pear", "Green pear" )];
		check( ProductCatalog.TryBuild( products, [apple, pear], out var current, out _ ), "both products resolved" );
		check( ProductCatalog.TryBuild( products, [pear], out var removed, out _ ), "catalog without apple" );
		Lifecycle( check, approvals, current, apple );
		int Gain( string id, int count ) => FoodPreview.Gain( player, approvals, current, id, count );
		var io = (data.Probes, data.Reads, data.Writes);
		check( Gain( apple, 1 ) == 15 && Gain( apple, int.MaxValue ) == 15 && player.Fullness == 80,
			"held stack previews one unit without applying it" );
		check( Gain( apple, 0 ) == 0 && Gain( apple, -1 ) == 0 && Gain( apple, int.MinValue ) == 0,
			"positive held count required" );
		foreach ( var id in new[] { null, "", "Orchardtray.apple", apple + " ", pear } )
			check( Gain( id, 1 ) == 0, "exact approved food ID required " + id );
		check( FoodPreview.Gain( null, approvals, current, apple, 1 ) == 0
			&& FoodPreview.Gain( player, null, current, apple, 1 ) == 0
			&& FoodPreview.Gain( player, approvals, null, apple, 1 ) == 0
			&& FoodPreview.Gain( player, approvals, removed, apple, 1 ) == 0
			&& Gain( apple, 1 ) == 15 && (data.Probes, data.Reads, data.Writes) == io,
			"preview requires current definition and uses supplied snapshots only" );
		data.Files[FoodApprovals.Path] = "{";
		check( !approvals.TryReload( out _ ) && player.Restore( 12 ) == 12 && Gain( apple, 1 ) == 8
			&& player.Fullness == 92, "retained approval respects remaining capacity" );
		check( !player.Advance( 1201, false ) && Gain( apple, 1 ) == 0 && player.Advance( 2000, true )
			&& Gain( apple, 1 ) == 8, "paused preview requires new active sample" );
		data.Files[FoodApprovals.Path] = "{}";
		check( approvals.TryReload( out _ ) && Gain( apple, 1 ) == 0 && player.Fullness == 92,
			"withdrawal immediately invalidates preview" );
		data.Files.Remove( FoodApprovals.Path );
		data.Files.Remove( NeedsConfig.Path );
	}

	private static void Approvals( Action<bool,string> check )
	{
		var data = FileSystem.Data;
		var store = new FoodApprovals();
		const string path = "darkrp/food-approvals.json";
		const string apple = "orchardtray.apple";
		var writes = data.Writes;
		bool Points( string id, int expected ) =>
			store.TryGetPoints( id, out var value ) == (expected > 0) && value == expected;
		string Read( string suffix ) => File.ReadAllText( $"Docs/Configuration/food-approvals.{suffix}.json" );

		check( FoodApprovals.Path == path && store.TryReload( out var error ) && error == null
			&& Points( apple, 0 ), "missing approvals start empty" );
		var schema = JsonNode.Parse( Read( "schema" ) ).AsObject();
		schema.Remove( "title" );
		check( JsonNode.DeepEquals( schema, JsonNode.Parse( """
			{
				"$schema":"https://json-schema.org/draft/2020-12/schema","type":"object",
				"propertyNames":{"pattern":"^[a-z][a-z0-9_]{0,31}\\.[a-z][a-z0-9_]{0,31}(?![\\s\\S])"},
				"additionalProperties":{"type":"integer","minimum":1,"maximum":100}
			}
			""" ) ), "food schema limits IDs and points" );
		data.Files[path] = Read( "example" );
		check( store.TryReload( out _ ) && Points( apple, 15 ) && Points( "orchardtray.pear", 0 )
			&& Points( null, 0 ) && Points( "Orchardtray.apple", 0 ), "operator sample and exact lookup" );
		data.Files[path] = """{"a.b":1,"pack.test_2":100}""";
		check( store.TryReload( out _ ) && Points( "a.b", 1 ) && Points( "pack.test_2", 100 )
			&& Points( apple, 0 ), "replacement accepts endpoints and removes old IDs" );
		foreach ( var candidate in new[] {
			"null", "[]", "{", """{"a.b":10,"a.\u0062":20}""", """{"a.b":1,"a.b":1}""",
			"""{"a.b":50,"qa_private_field":1}""", """{"A.b":1}""", """{"a.b\n":1}""",
			"""{"a.b":0}""", """{"a.b":101}""", """{"a.b":true}""", """{"a.b":null}""",
			"""{"a.b":"15"}""", """{"a.b":1.0}""", """{"a.b":1e1}""", """{"a.b":1.5}""" } )
		{
			data.Files[path] = candidate;
			check( !store.TryReload( out error ) && error?.Contains( path ) == true && !error.Contains( "qa_private_field" )
				&& Points( "a.b", 1 ) && Points( "pack.test_2", 100 ), "food candidate rejected atomically " + candidate );
		}
		data.Files[path] = Read( "empty" );
		data.FailPath = path;
		check( !store.TryReload( out _ ) && Points( "pack.test_2", 100 ), "failed read keeps food approvals" );
		data.FailPath = null;
		data.Files.Remove( path );
		check( !store.TryReload( out _ ) && Points( "a.b", 1 ), "missing previously loaded approvals retained" );
		data.Files[path] = Read( "empty" );
		check( store.TryReload( out _ ) && Points( "a.b", 0 ) && Points( "pack.test_2", 0 )
			&& data.Writes == writes, "empty operator example clears food approvals without writes" );
		data.Files.Remove( path );
	}
}
