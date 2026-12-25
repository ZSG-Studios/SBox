#if !SERVER
using DarkRPNext;

// Editor dev session stand-in for survival (see DrnDevSession). Inert unless DrnDevSession.Active. Runs the
// built-in default rules (NeedsDefaults, StaminaRules.Default) on the editor host for its own player, from the dev
// test profile, and answers through the same pushes and replies as the dedicated host. Starvation never kills here.
// rp_dev_needs sets values and per-need switches for screen checks.
public sealed partial class GameManager
{
	private sealed class DevSurvivalState
	{
		internal double Food = 100, Water = 100, LastTick = double.NaN, NextPush, NextStarve, NextRequest;
		internal int LastFlags = -1, LastFood = -1, LastWater = -1, LastStamina = -1;
		internal Guid Pawn, LastRequest;
		internal bool RulesSent, FoodOn = true, WaterOn = true, StaminaOn = true, Frozen;
	}

	private const int DevStarveFloor = 10;
	private DevSurvivalState devSurvival;

	/// <summary>Called every frame by DrnStaminaSystem. Does nothing unless the dev session is active.</summary>
	internal void DevSurvivalTick()
	{
		if ( !DrnDevSession.Active || DevSessionFor( Connection.Local ) is null ) return;
		var state = devSurvival ??= new DevSurvivalState();
		var owner = Connection.Local;
		var now = RealTime.NowDouble;
		var player = Player.FindLocalPlayer();
		var alive = player.IsValid() && player.Health > 0;

		if ( !state.RulesSent )
		{
			state.RulesSent = true;
			PushSurvivalRules( owner, NeedsDefaults.LowLevel, NeedsDefaults.LowRegenPercent,
				StaminaRules.Default with { Enabled = state.StaminaOn },
				NeedsDefaults.LowMoveSpeedPercent, NeedsDefaults.EmptyMoveSpeedPercent,
				NeedsDefaults.FoodSecondsPerPoint, NeedsDefaults.WaterSecondsPerPoint );
			state.LastFlags = -1;
		}

		// A new pawn after death: the same respawn floor as the host.
		var pawn = alive ? player.GameObject.Id : Guid.Empty;
		if ( alive && pawn != state.Pawn )
		{
			if ( state.Pawn != Guid.Empty )
			{
				state.Food = Math.Max( state.Food, NeedsDefaults.RespawnLevel );
				state.Water = Math.Max( state.Water, NeedsDefaults.RespawnLevel );
				DrnSurvival.Meter.Fill();
			}
			state.Pawn = pawn;
			state.LastFlags = -1;
		}

		var draining = alive && !state.Frozen;
		if ( draining && double.IsFinite( state.LastTick ) && now > state.LastTick )
		{
			var dt = Math.Min( 1, now - state.LastTick );
			var rules = StaminaRules.Default with { Enabled = state.StaminaOn };
			if ( state.FoodOn ) state.Food = Math.Max( 0, state.Food - dt * rules.FoodFactor( DrnSurvival.Meter.Value ) / NeedsDefaults.FoodSecondsPerPoint );
			if ( state.WaterOn ) state.Water = Math.Max( 0, state.Water - dt * rules.WaterFactor( DrnSurvival.Meter.Value ) / NeedsDefaults.WaterSecondsPerPoint );
		}
		state.LastTick = draining ? now : double.NaN;

		var starving = alive && (state.FoodOn && state.Food <= 0 || state.WaterOn && state.Water <= 0);
		if ( starving && now >= state.NextStarve )
		{
			state.NextStarve = now + 5;
			if ( player.Health > DevStarveFloor ) player.Health = Math.Max( DevStarveFloor, player.Health - 1 );
		}

		var food = (int)Math.Ceiling( state.Food );
		var water = (int)Math.Ceiling( state.Water );
		var stamina = (int)MathF.Round( DrnSurvival.Meter.Value );
		var flags = (state.FoodOn ? SurvivalFoodOn : 0) | (state.WaterOn ? SurvivalWaterOn : 0) | (state.StaminaOn ? SurvivalStaminaOn : 0)
			| (DrnSurvival.Meter.Exhausted ? SurvivalExhausted : 0) | (starving ? SurvivalStarving : 0) | (draining ? SurvivalDraining : 0);
		if ( now < state.NextPush || (flags == state.LastFlags && food == state.LastFood && water == state.LastWater
			&& stamina == state.LastStamina) ) return;
		state.NextPush = now + 0.25;
		(state.LastFlags, state.LastFood, state.LastWater, state.LastStamina) = (flags, food, water, stamina);
		PushSurvival( owner, food, water, stamina, flags );
	}

	/// <summary>Editor dev session only: set survival values and switches for screen checks.</summary>
	[ConCmd( "rp_dev_needs", Help = "Editor dev session only: rp_dev_needs food|water|stamina|all <0-100>, rp_dev_needs on|off food|water|stamina, rp_dev_needs freeze|thaw|reset, or no arguments to show." )]
	public static void DevNeedsCommand( string what = "", string value = "" ) => Current?.DevNeeds( what, value );

	private void DevNeeds( string what, string value )
	{
		if ( !DrnDevSession.Active || DevSessionFor( Connection.Local ) is null )
		{
			Log.Info( "rp_dev_needs works only in the editor with rp_dev_session 1." );
			return;
		}
		var state = devSurvival ??= new DevSurvivalState();
		var verb = what?.Trim().ToLowerInvariant() ?? "";
		var arg = value?.Trim().ToLowerInvariant() ?? "";
		var hasLevel = int.TryParse( arg, out var level ) && level is >= 0 and <= 100;
		switch ( verb )
		{
			case "":
				break;
			case "food" when hasLevel: state.Food = level; break;
			case "water" when hasLevel: state.Water = level; break;
			case "stamina" when hasLevel: DrnSurvival.Meter.Set( level, level <= 0 ); break;
			case "all" when hasLevel:
				state.Food = state.Water = level;
				DrnSurvival.Meter.Set( level, level <= 0 );
				break;
			case "on" or "off" when arg is "food" or "water" or "stamina":
				var on = verb == "on";
				if ( arg == "food" ) state.FoodOn = on;
				else if ( arg == "water" ) state.WaterOn = on;
				else state.StaminaOn = on;
				state.RulesSent = false;
				break;
			case "freeze": state.Frozen = true; break;
			case "thaw": state.Frozen = false; break;
			case "reset":
				devSurvival = state = new DevSurvivalState();
				DrnSurvival.Meter.Fill();
				break;
			default:
				Log.Info( "Usage: rp_dev_needs food|water|stamina|all <0-100> | on|off food|water|stamina | freeze | thaw | reset" );
				return;
		}
		state.NextPush = 0;
		state.LastFlags = -1;
		Log.Info( $"[drn.survival dev] food {(state.FoodOn ? $"{Math.Ceiling( state.Food )}" : "off")}, water {(state.WaterOn ? $"{Math.Ceiling( state.Water )}" : "off")}, "
			+ $"stamina {(state.StaminaOn ? $"{MathF.Round( DrnSurvival.Meter.Value )}" : "off")}{(DrnSurvival.Meter.Exhausted ? " (exhausted)" : "")}, "
			+ $"move {DrnSurvival.MoveSpeedPercent}%{(state.Frozen ? ", frozen" : "")}" );
		// What the movement component has applied (it updates next frame, so run rp_dev_needs again to read a change).
		var movement = Scene.GetAllComponents<DrnStaminaMovement>().FirstOrDefault( m => !m.IsProxy );
		Log.Info( $"[drn.survival dev] {movement?.DevReadout() ?? "no DrnStaminaMovement on the local player"}" );
	}

	private void DevSurvivalConsume( Connection caller, Guid request, string productId )
	{
		var dev = DevSessionFor( caller );
		if ( dev is null || request == Guid.Empty ) return;
		var state = devSurvival ??= new DevSurvivalState();
		var owner = Connection.Local;
		var now = RealTime.NowDouble;
		if ( request == state.LastRequest ) return;
		state.LastRequest = request;
		if ( now < state.NextRequest ) { ReplyConsume( owner, request, productId, "Too fast" ); return; }
		state.NextRequest = now + 0.25;

		var player = Player.FindLocalPlayer();
		string status;
		if ( !player.IsValid() || player.Health <= 0 ) status = "Not available right now";
		else if ( DevOwned( dev, productId ) <= 0 ) status = "Item not owned";
		else if ( !DrnConsumables.TryGet( productId, out var item ) ) status = "Not food or drink";
		else
		{
			var food = state.FoodOn ? Math.Min( item.Food, 100 - (int)Math.Ceiling( state.Food ) ) : 0;
			var water = state.WaterOn ? Math.Min( item.Water, 100 - (int)Math.Ceiling( state.Water ) ) : 0;
			var stamina = state.StaminaOn ? Math.Min( item.Stamina, 100 - (int)DrnSurvival.Meter.Value ) : 0;
			if ( food <= 0 && water <= 0 && stamina <= 0 ) status = "Already full";
			else
			{
				if ( state.FoodOn ) state.Food = Math.Min( 100, state.Food + item.Food );
				if ( state.WaterOn ) state.Water = Math.Min( 100, state.Water + item.Water );
				if ( state.StaminaOn ) DrnSurvival.Meter.Restore( item.Stamina );
				dev.Inventory[productId] = DevOwned( dev, productId ) - 1;
				if ( dev.Inventory[productId] <= 0 ) dev.Inventory.Remove( productId );
				dev.InventoryRevision++;
				status = (item.Kind == DrnConsumableKind.Drink ? "Drank " : "Ate ") + item.Name;
				state.NextPush = 0;
			}
		}
		ReplyConsume( owner, request, productId, status );
	}

	// The dev host predicts and owns the same meter, so there is nothing to charge here.
	private void DevSurvivalStaminaReport( Connection caller, int sprintMilliseconds, int jumps ) { }
}
#endif
