using DarkRPNext;

// Dedicated host execution for food, water and stamina. See Docs/Architecture.md, "Survival".
// Food and water are sampled through the existing NeedsLifecycle (GameManager.Needs.Server.cs joins and leaves);
// this file adds stamina, starvation, respawn, reconnect memory, the owner-only push and eat/drink requests.
public sealed partial class GameManager
{
	private static bool IsShopConsumable( string productId ) => DrnConsumables.TryGet( productId, out _ );

	private sealed class SurvivalSession
	{
		internal double NextTick, NextPush, NextStarve, LastStamina = double.NaN, LastReport = double.NaN, NextRequest;
		// Running totals since the pawn spawned: host-observed, owner-reported and charged.
		internal double ObservedSprint, ReportedSprint, ChargedSprint;
		internal int ObservedJumps, ReportedJumps, ChargedJumps;
		internal Vector3 LastPosition;
		internal bool HasPosition;
		internal double LastObserved = double.NaN, NextObservedJump, NextFlag;
		internal float LastRise;
		internal int LastFood = -1, LastWater = -1, LastStaminaShown = -1, LastFlags = -1;
		internal Guid Pawn, LastRequest;
		internal bool RulesSent;
		internal NeedsPolicy RulesPolicy;
	}

	private sealed partial class Session
	{
		internal SurvivalSession Survival;
	}

	private readonly ConsumableValues consumables = new();
	private bool consumablesLoaded;

	private const double SurvivalTickSeconds = 0.25, SurvivalPushSeconds = 0.25, SurvivalRequestSeconds = 0.25;

	/// <summary>Called every frame on the dedicated host by <see cref="DrnSurvivalHost"/>.</summary>
	internal void AdvanceSurvival()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || sessions.Count == 0 ) return;
		if ( !consumablesLoaded )
		{
			consumablesLoaded = true;
			if ( !consumables.TryReload( out var error ) ) Log.Warning( error );
		}
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return;

		// Copy first: a damage event can end a session during the walk.
		foreach ( var session in sessions.Values.ToArray() )
		{
			if ( session.Needs is not { } handle ) continue;
			var state = session.Survival ??= new SurvivalSession();
			if ( now < state.NextTick ) continue;
			state.NextTick = now + SurvivalTickSeconds;
			TickSurvival( session, handle, state, now );
		}
	}

	private void TickSurvival( Session session, NeedsController handle, SurvivalSession state, double now )
	{
		var owner = session.Owner;
		if ( !CurrentNeedsSession( owner, session ) ) return;
		var policy = handle.Policy;
		var player = Player.FindForConnection( owner );
		var alive = player.IsValid() && player.Health > 0 && player.Controller.IsValid() && player.Network.Owner == owner;

		// First sight: remember the account and continue a recent session's values.
		if ( handle.Account == 0 && owner.SteamId.Value > 0 )
		{
			handle.Account = owner.SteamId.Value;
			if ( needs.TryRecall( handle.Account, out var food, out var water ) ) handle.Recall( food, water );
		}

		// A new pawn after a previous one: respawn floor and full stamina.
		if ( alive && player.GameObject.Id != state.Pawn )
		{
			if ( state.Pawn != Guid.Empty ) handle.ApplyRespawn( policy.RespawnLevel );
			state.Pawn = player.GameObject.Id;
			state.LastFlags = -1;
			ResetMovement( state );
		}
		handle.AwaitingRespawn = !alive && state.Pawn != Guid.Empty;

		// Food and water: the same sample the reminders use. Pauses while dead or not ready.
		needs.Sample( owner.Id, handle, now, ProfileReady( owner ), alive, true );

		// Stamina: the host's own observation is authoritative; an owner report can only add drain.
		var rules = policy.Stamina;
		var elapsed = double.IsFinite( state.LastStamina ) && now > state.LastStamina ? (float)Math.Min( 1, now - state.LastStamina ) : 0f;
		state.LastStamina = now;
		if ( alive )
		{
			ObserveMovement( player, state, now );
			CheckStaminaReports( owner, state, now );
			var (sprint, jumps) = TakeStaminaCharge( state );
			sprint = Math.Min( sprint, Math.Max( elapsed, 0.5f ) );
			handle.Stamina.Spend( sprint, jumps, rules );
			var low = policy.FoodOn && handle.Fullness <= policy.LowLevel || policy.WaterOn && handle.Water <= policy.LowLevel;
			handle.Stamina.Rest( Math.Max( 0, elapsed - sprint ), low ? policy.LowStaminaRegenPercent : 100, rules );
		}
		else ResetMovement( state );

		// Starvation: empty food or water costs health, once per interval for both.
		var starving = alive && (policy.FoodOn && handle.Fullness == 0 || policy.WaterOn && handle.Water == 0);
		if ( !starving ) state.NextStarve = now + policy.StarveIntervalSeconds;
		else if ( now >= state.NextStarve )
		{
			state.NextStarve = now + policy.StarveIntervalSeconds;
			Starve( player, policy );
		}

		PushSurvivalState( owner, handle, state, now, starving, alive, false );
	}

	private static void Starve( Player player, NeedsPolicy policy )
	{
		if ( policy.StarveDamage <= 0 || !player.IsValid() || player.Health <= 0 ) return;
		var floor = Math.Max( 0, policy.StarveMinHealth );
		var next = player.Health - policy.StarveDamage;
		if ( next >= Math.Max( 1, floor ) ) player.Health = next;
		else if ( floor > 0 ) player.Health = Math.Min( player.Health, floor );
		// Through the normal damage path, so god mode, spawn protection and death events still apply.
		else player.OnDamage( new DamageInfo( player.Health + player.Armour + 1, player.GameObject, null ) );
	}

	private void PushSurvivalState( Connection owner, NeedsController handle, SurvivalSession state, double now,
		bool starving, bool alive, bool force )
	{
		var policy = handle.Policy;
		if ( !state.RulesSent || !ReferenceEquals( state.RulesPolicy, policy ) )
		{
			state.RulesSent = true;
			state.RulesPolicy = policy;
			PushSurvivalRules( owner, policy.LowLevel, policy.LowStaminaRegenPercent, policy.Stamina,
				policy.LowMoveSpeedPercent, policy.EmptyMoveSpeedPercent, policy.SecondsPerPoint, policy.WaterSecondsPerPoint );
			force = true;
		}
		var food = handle.Fullness;
		var water = handle.Water;
		var stamina = (int)MathF.Round( handle.Stamina.Value );
		var flags = (policy.FoodOn ? SurvivalFoodOn : 0) | (policy.WaterOn ? SurvivalWaterOn : 0)
			| (policy.StaminaOn ? SurvivalStaminaOn : 0) | (handle.Stamina.Exhausted ? SurvivalExhausted : 0)
			| (starving ? SurvivalStarving : 0) | (alive ? SurvivalDraining : 0);
		if ( !force && (now < state.NextPush || (flags == state.LastFlags && food == state.LastFood
			&& water == state.LastWater && stamina == state.LastStaminaShown)) ) return;
		state.NextPush = now + SurvivalPushSeconds;
		(state.LastFlags, state.LastFood, state.LastWater, state.LastStaminaShown) = (flags, food, water, stamina);
		PushSurvival( owner, food, water, stamina, flags );
	}

	private void SurvivalStaminaReport( Connection caller, int sprintMilliseconds, int jumps )
	{
		if ( caller is null || sprintMilliseconds is < 0 or > 5000 || jumps is < 0 or > 20
			|| !sessions.TryGetValue( caller.Id, out var session ) || session.Needs is null
			|| !ReferenceEquals( session.Owner, caller ) ) return;
		var state = session.Survival ??= new SurvivalSession();
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return;

		// At most 8 reports a second; extra reports are dropped, not queued.
		if ( double.IsFinite( state.LastReport ) && now - state.LastReport < 0.125 ) return;

		// Clamp to wall-clock time since the previous report (plus jitter) and a sane jump rate.
		var since = double.IsFinite( state.LastReport ) ? Math.Clamp( now - state.LastReport, 0, 2 ) + 0.1 : 0.5;
		state.LastReport = now;
		var sprint = sprintMilliseconds / 1000.0;
		var maxJumps = (int)Math.Ceiling( since / 0.3 ) + 1;
		if ( sprint > since + 0.25 || jumps > maxJumps )
			FlagStamina( session.Owner, state, now, $"report above wall clock ({sprint:0.00}s sprint, {jumps} jumps in {since:0.00}s)" );
		state.ReportedSprint += Math.Min( sprint, since );
		state.ReportedJumps += Math.Min( jumps, maxJumps );
	}

	// Observe the pawn on the host: horizontal speed above walking pace counts as sprint time, and the start
	// of a quick rise counts as a jump. Vehicles, seats, noclip and teleports are not movement.
	private static void ObserveMovement( Player player, SurvivalSession state, double now )
	{
		var position = player.WorldPosition;
		var dt = double.IsFinite( state.LastObserved ) ? now - state.LastObserved : 0;
		var had = state.HasPosition;
		var delta = position - state.LastPosition;
		state.LastPosition = position;
		state.HasPosition = true;
		state.LastObserved = now;
		if ( !had || dt <= 0.05 || dt > 1 ) { state.LastRise = 0; return; }

		var controller = player.Controller;
		var horizontal = delta.WithZ( 0 ).Length / dt;
		var excluded = player.IsDriving || player.IsSeated || controller.Mode is Sandbox.Movement.SitMoveMode or NoclipMoveMode
			|| controller.IsSwimming || controller.IsClimbing || horizontal > 2000;
		var rise = delta.z;
		if ( !excluded )
		{
			if ( horizontal > controller.WalkSpeed + 40 ) state.ObservedSprint += dt;
			if ( rise > 30 && state.LastRise <= 5 && now >= state.NextObservedJump )
			{
				state.ObservedJumps++;
				state.NextObservedJump = now + 0.6;
			}
		}
		state.LastRise = excluded ? 0 : rise;
	}

	// Charge so the total spent equals the larger of what the host observed and what the owner reported.
	// Running totals make a late report never charge the same movement twice, and an under-report never
	// charges less than observed.
	private static (float Sprint, int Jumps) TakeStaminaCharge( SurvivalSession state )
	{
		var sprintTotal = Math.Max( state.ObservedSprint, state.ReportedSprint );
		var jumpTotal = Math.Max( state.ObservedJumps, state.ReportedJumps );
		var charge = ((float)Math.Max( 0, sprintTotal - state.ChargedSprint ), Math.Max( 0, jumpTotal - state.ChargedJumps ));
		state.ChargedSprint = Math.Max( state.ChargedSprint, sprintTotal );
		state.ChargedJumps = Math.Max( state.ChargedJumps, jumpTotal );
		return charge;
	}

	private void CheckStaminaReports( Connection owner, SurvivalSession state, double now )
	{
		// Sustained under-reporting: the host saw clearly more movement than the owner admitted.
		var sprintGap = state.ObservedSprint - state.ReportedSprint;
		var jumpGap = state.ObservedJumps - state.ReportedJumps;
		if ( sprintGap > 5 || jumpGap > 5 )
		{
			var shortfall = sprintGap > 5 && jumpGap > 5
				? $"{sprintGap:0.0}s sprint and {jumpGap} jumps"
				: sprintGap > 5 ? $"{sprintGap:0.0}s sprint" : $"{jumpGap} jumps";
			FlagStamina( owner, state, now, $"under-report ({shortfall} below host observation)" );
			// Re-baseline so one episode is flagged once. Charges are already at the observed total.
			state.ReportedSprint = Math.Max( state.ReportedSprint, state.ObservedSprint );
			state.ReportedJumps = Math.Max( state.ReportedJumps, state.ObservedJumps );
		}
	}

	// Implausible values go to the host log with a fixed tag, at most once a minute per player.
	private static void FlagStamina( Connection owner, SurvivalSession state, double now, string detail )
	{
		if ( now < state.NextFlag ) return;
		state.NextFlag = now + 60;
		Log.Warning( $"[drn.survival.stamina] {owner?.DisplayName} ({owner?.SteamId.Value}): {detail}" );
	}

	private static void ResetMovement( SurvivalSession state )
	{
		state.HasPosition = false;
		state.LastObserved = double.NaN;
		state.LastRise = 0;
		state.ObservedSprint = state.ReportedSprint = state.ChargedSprint = 0;
		state.ObservedJumps = state.ReportedJumps = state.ChargedJumps = 0;
	}

	private void SurvivalConsume( Connection caller, Guid request, string productId )
	{
		if ( caller is null || request == Guid.Empty || !sessions.TryGetValue( caller.Id, out var session )
			|| !ReferenceEquals( session.Owner, caller ) ) return;
		var state = session.Survival ??= new SurvivalSession();
		if ( state.LastRequest == request ) return;
		state.LastRequest = request;
		var now = Time.NowDouble;
		string status;
		if ( !double.IsFinite( now ) || now < state.NextRequest ) status = "Too fast";
		else
		{
			state.NextRequest = now + SurvivalRequestSeconds;
			TryConsumeItem( caller, productId, out status );
		}
		if ( sessions.TryGetValue( caller.Id, out var current ) && ReferenceEquals( current, session ) )
			ReplyConsume( caller, request, productId, status );
	}

	/// <summary>
	/// Operator command: read darkrp/needs.json, darkrp/food-approvals.json and darkrp/consumables.json again and
	/// apply them to every player now. An invalid file is rejected and the previous values stay.
	/// </summary>
	[ConCmd( "rp_needs_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload survival settings (darkrp/needs.json, food-approvals.json, consumables.json) and apply them to everyone now." )]
	public static void NeedsReloadCommand( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager ) return;
		Log.Info( manager.ReloadSurvival( out var report ) ? $"[drn.survival] {report}" : $"[drn.survival] Reload rejected, previous settings kept. {report}" );
	}

	internal bool ReloadSurvival( out string report )
	{
		if ( !Networking.IsHost || !OwnsActiveScene() ) { report = "Not the active host scene."; return false; }
		// Check the consumables file first, so a bad one leaves the needs policy untouched as well.
		var staged = new ConsumableValues();
		if ( !staged.TryReload( out var error ) ) { report = error; return false; }
		if ( !needsSetup.TryReload( out error ) ) { report = error; return false; }
		needsLoaded = true;
		consumablesLoaded = true;
		consumables.Replace( staged );
		needs.ApplyPolicy( needsSetup.Policy );

		// Players who joined while survival was off get a handle now; everyone gets the new rules pushed.
		foreach ( var session in sessions.Values.ToArray() )
		{
			if ( session.Needs is null && session.Owner is { } owner ) JoinNeeds( owner, session );
			if ( session.Survival is { } state ) state.RulesSent = false;
		}
		var policy = needsSetup.Policy;
		report = !policy.Enabled ? "Survival is off." : $"Survival applied: food {(policy.FoodOn ? "on" : "off")}, water {(policy.WaterOn ? "on" : "off")}, "
			+ $"stamina {(policy.StaminaOn ? "on" : "off")}; {staged.Count} consumable override(s).";
		return true;
	}

	/// <summary>
	/// True when survival is on and the product has food, water or stamina values (operator file, built-in
	/// table or an older food approval). For item actions and hotbar eligibility; ownership is checked separately.
	/// </summary>
	internal bool IsConsumable( string productId )
	{
		if ( !needsSetup.Policy.Enabled ) return false;
		if ( !consumablesLoaded )
		{
			consumablesLoaded = true;
			if ( !consumables.TryReload( out var error ) ) Log.Warning( error );
		}
		return consumables.TryResolve( productId, needsSetup.Food, out _ );
	}

	/// <summary>
	/// Eat or drink one held unit for this connection. Every check runs here on the host. Used by
	/// <c>RequestConsume</c> and by the hotbar <c>use</c> of an <c>i:</c> shortcut (Server role).
	/// </summary>
	internal bool TryConsumeItem( Connection owner, string productId, out string status )
	{
		status = "Not available right now";
		if ( !Application.IsDedicatedServer || !Networking.IsHost || owner is null
			|| !sessions.TryGetValue( owner.Id, out var session ) ) return false;
		if ( session.Needs is not { } handle || !handle.Enabled ) { status = "Survival is off"; return false; }
		if ( !CurrentNeedsSession( owner, session ) || !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Inventory" ) ) return false;

		var player = Player.FindForConnection( owner );
		if ( !player.IsValid() || player.Health <= 0 || player.Network.Owner != owner ) return false;
		if ( !AddonMetadata.ValidId( productId ) ) { status = "Not food or drink"; return false; }

		var before = Accounts.Get( owner.Id );
		if ( before is null ) return false;
		if ( before.Inventory.GetValueOrDefault( productId ) <= 0 ) { status = "Item not owned"; return false; }
		if ( !consumables.TryResolve( productId, needsSetup.Food, out var item ) ) { status = "Not food or drink"; return false; }
		if ( ShopStartup.Get( Scene ) is not { } shop || shop.ApprovalIdentity( productId ) is null )
		{ status = "Not food or drink"; return false; }

		// Bring the clock up to now before the cap is computed.
		needs.Sample( owner.Id, handle, Time.NowDouble, ProfileReady( owner ), true, true );
		var preview = handle.PreviewConsume( item );
		if ( preview.Food + preview.Water + preview.Stamina <= 0 ) { status = "Already full"; return false; }

		var receipt = Guid.NewGuid();
		int sequence;
		try { sequence = profiles.TryDebitItem( owner.Id, before, productId, receipt ); }
		catch ( Exception error )
		{
			Log.Warning( $"Survival debit for {productId} needs recovery: {error.Message}" );
			status = "Storage unavailable";
			return false;
		}
		if ( sequence <= 0 ) { status = "Storage unavailable"; return false; }

		// The unit is gone. Apply its values to the current handle if the player is still here.
		if ( !sessions.TryGetValue( owner.Id, out var current ) || !ReferenceEquals( current, session )
			|| current.Needs != handle || !needs.TryGetStatus( owner.Id, handle, out _ )
			|| !handle.TryApplyConsumeDebit( sequence, receipt, item, out _ ) )
		{
			status = "Not available right now";
			return true;
		}
		status = (item.Kind == DrnConsumableKind.Drink ? "Drank " : "Ate ") + item.Name;
		if ( session.Survival is { } state )
			PushSurvivalState( owner, handle, state, Time.NowDouble, false, true, true );
		return true;
	}
}

namespace DarkRPNext
{
	/// <summary>Drives survival on the dedicated host. Our own system, so no Sandbox file needs a hook.</summary>
	internal sealed class DrnSurvivalHost : GameObjectSystem
	{
		private static bool productsRegistered;

		public DrnSurvivalHost( Scene scene ) : base( scene )
		{
			if ( !Application.IsDedicatedServer ) return;
			RegisterProducts();
			Listen( Stage.StartUpdate, 1, Advance, "Survival" );
		}

		// The built-in food and drink exist as products for the whole process. Operators still list and
		// price them in darkrp/shop-prices.json like any other product.
		private static void RegisterProducts()
		{
			if ( productsRegistered ) return;
			productsRegistered = true;
			foreach ( var item in DrnConsumables.BuiltIn )
			{
				if ( !item.Id.StartsWith( "drn.", StringComparison.Ordinal ) ) continue;
				var restores = string.Join( ", ", new[] { item.Food > 0 ? $"food +{item.Food}" : null,
					item.Water > 0 ? $"water +{item.Water}" : null, item.Stamina > 0 ? $"stamina +{item.Stamina}" : null }
					.Where( x => x is not null ) );
				var description = (item.Kind == DrnConsumableKind.Drink ? "Drink. Restores " : "Food. Restores ") + restores + ".";
				if ( !CompiledProducts.TryRegister( new ProductDefinition( 1, item.Id, item.Name, description ), out _, out var error ) )
					Log.Warning( $"Survival product {item.Id}: {error}" );
			}
		}

		private void Advance()
		{
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceSurvival();
		}
	}
}
