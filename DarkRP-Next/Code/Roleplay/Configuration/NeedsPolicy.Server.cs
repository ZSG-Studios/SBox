using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Survival settings: food (the old fullness), water and stamina. On by default; each need has its own switch.</summary>
internal sealed class NeedsPolicy
{
	internal static NeedsPolicy Defaults { get; } = new();

	/// <summary>Applied to a controller that left the roster, so a detached handle can never drain, restore or take a debit.</summary>
	internal static NeedsPolicy Retired { get; } = new() { Enabled = false };

	private NeedsPolicy() { }

	internal bool Enabled { get; private set; } = true;
	internal bool FoodEnabled { get; private set; } = true;
	internal bool WaterEnabled { get; private set; } = true;
	internal bool StaminaEnabled { get; private set; } = true;
	internal int WaterSecondsPerPoint { get; private set; } = NeedsDefaults.WaterSecondsPerPoint;
	internal int LowLevel { get; private set; } = NeedsDefaults.LowLevel;
	internal int LowStaminaRegenPercent { get; private set; } = NeedsDefaults.LowRegenPercent;
	internal int LowMoveSpeedPercent { get; private set; } = NeedsDefaults.LowMoveSpeedPercent;
	internal int EmptyMoveSpeedPercent { get; private set; } = NeedsDefaults.EmptyMoveSpeedPercent;
	internal int StarveDamage { get; private set; } = 1;
	internal int StarveIntervalSeconds { get; private set; } = 5;
	internal int StarveMinHealth { get; private set; } = 0;
	internal int SprintDrainPerSecond { get; private set; } = 6;
	internal int JumpCost { get; private set; } = 5;
	internal int StaminaRegenPerSecond { get; private set; } = 15;
	internal int StaminaRegenDelayMs { get; private set; } = 1000;
	internal int StaminaRecoverAt { get; private set; } = 25;
	internal int RespawnLevel { get; private set; } = NeedsDefaults.RespawnLevel;
	internal int RememberMinutes { get; private set; } = 30;
	internal int ExertionFoodPercent { get; private set; } = NeedsDefaults.ExertionFoodPercent;
	internal int ExertionWaterPercent { get; private set; } = NeedsDefaults.ExertionWaterPercent;

	internal bool FoodOn => Enabled && FoodEnabled;
	internal bool WaterOn => Enabled && WaterEnabled;
	internal bool StaminaOn => Enabled && StaminaEnabled;

	/// <summary>Movement speed percentage for these values: Empty when an enabled need is 0, Low at or below LowLevel.</summary>
	internal int MoveSpeedPercent( int food, int water )
	{
		if ( FoodOn && food <= 0 || WaterOn && water <= 0 ) return EmptyMoveSpeedPercent;
		if ( FoodOn && food <= LowLevel || WaterOn && water <= LowLevel ) return LowMoveSpeedPercent;
		return 100;
	}

	/// <summary>The stamina rules sent to the owner, so its prediction matches the host.</summary>
	internal StaminaRules Stamina => new( StaminaOn, SprintDrainPerSecond, JumpCost, StaminaRegenPerSecond,
		StaminaRegenDelayMs / 1000f, StaminaRecoverAt ) { ExertionFoodPercent = ExertionFoodPercent, ExertionWaterPercent = ExertionWaterPercent };
	internal bool AllowV4FoodDebits { get; private set; } = false;
	internal bool ShowFoodPicker { get; private set; } = true;
	internal bool ShowFoodSuggestion { get; private set; } = false;
	internal bool AvoidFoodWaste { get; private set; } = false;
	internal bool ShowFoodInfo { get; private set; } = true;
	internal bool ShowFoodCapacity { get; private set; } = false;
	internal int SecondsPerPoint { get; private set; } = NeedsDefaults.FoodSecondsPerPoint;

	internal bool ShowLowFullnessDistance { get; private set; } = false;
	internal bool AllowLowFullnessReminder { get; private set; } = false;

	/// <summary>Optional private status threshold, also used by reminders when separately enabled.</summary>
	internal int? LowFullnessHint { get; private set; }

	private static bool ReadBoolean( JsonProperty field )
	{
		if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
			throw new JsonException( $"{field.Name} must be a boolean." );
		return field.Value.GetBoolean();
	}

	internal static NeedsPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a needs policy object." );

		var candidate = new NeedsPolicy();
		var seen = new System.Collections.Generic.HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate needs policy field." );
			switch ( field.Name )
			{
				case nameof( Enabled ): candidate.Enabled = ReadBoolean( field ); break;
				case nameof( AllowV4FoodDebits ): candidate.AllowV4FoodDebits = ReadBoolean( field ); break;
				case nameof( ShowFoodPicker ): candidate.ShowFoodPicker = ReadBoolean( field ); break;
				case nameof( ShowFoodSuggestion ): candidate.ShowFoodSuggestion = ReadBoolean( field ); break;
				case nameof( AvoidFoodWaste ): candidate.AvoidFoodWaste = ReadBoolean( field ); break;
				case nameof( ShowFoodInfo ): candidate.ShowFoodInfo = ReadBoolean( field ); break;
				case nameof( ShowFoodCapacity ): candidate.ShowFoodCapacity = ReadBoolean( field ); break;
				case nameof( ShowLowFullnessDistance ): candidate.ShowLowFullnessDistance = ReadBoolean( field ); break;
				case nameof( AllowLowFullnessReminder ): candidate.AllowLowFullnessReminder = ReadBoolean( field ); break;
				case nameof( LowFullnessHint ):
					candidate.LowFullnessHint = PolicyValidation.Integer( field, 1, 99 );
					break;
				case nameof( SecondsPerPoint ):
					candidate.SecondsPerPoint = PolicyValidation.Integer( field, 1, 3600 );
					break;
				case nameof( FoodEnabled ): candidate.FoodEnabled = ReadBoolean( field ); break;
				case nameof( WaterEnabled ): candidate.WaterEnabled = ReadBoolean( field ); break;
				case nameof( StaminaEnabled ): candidate.StaminaEnabled = ReadBoolean( field ); break;
				case nameof( WaterSecondsPerPoint ): candidate.WaterSecondsPerPoint = PolicyValidation.Integer( field, 1, 3600 ); break;
				case nameof( LowLevel ): candidate.LowLevel = PolicyValidation.Integer( field, 0, 99 ); break;
				case nameof( LowStaminaRegenPercent ): candidate.LowStaminaRegenPercent = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( LowMoveSpeedPercent ): candidate.LowMoveSpeedPercent = PolicyValidation.Integer( field, 25, 100 ); break;
				case nameof( EmptyMoveSpeedPercent ): candidate.EmptyMoveSpeedPercent = PolicyValidation.Integer( field, 25, 100 ); break;
				case nameof( StarveDamage ): candidate.StarveDamage = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( StarveIntervalSeconds ): candidate.StarveIntervalSeconds = PolicyValidation.Integer( field, 1, 600 ); break;
				case nameof( StarveMinHealth ): candidate.StarveMinHealth = PolicyValidation.Integer( field, 0, 99 ); break;
				case nameof( SprintDrainPerSecond ): candidate.SprintDrainPerSecond = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( JumpCost ): candidate.JumpCost = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( StaminaRegenPerSecond ): candidate.StaminaRegenPerSecond = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( StaminaRegenDelayMs ): candidate.StaminaRegenDelayMs = PolicyValidation.Integer( field, 0, 30000 ); break;
				case nameof( StaminaRecoverAt ): candidate.StaminaRecoverAt = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( RespawnLevel ): candidate.RespawnLevel = PolicyValidation.Integer( field, 0, 100 ); break;
				case nameof( RememberMinutes ): candidate.RememberMinutes = PolicyValidation.Integer( field, 0, 1440 ); break;
				case nameof( ExertionFoodPercent ): candidate.ExertionFoodPercent = PolicyValidation.Integer( field, 100, 500 ); break;
				case nameof( ExertionWaterPercent ): candidate.ExertionWaterPercent = PolicyValidation.Integer( field, 100, 500 ); break;
				default: throw new JsonException( "Unknown needs policy field." );
			}
		}
		if ( candidate.EmptyMoveSpeedPercent > candidate.LowMoveSpeedPercent )
			throw new JsonException( "EmptyMoveSpeedPercent cannot be above LowMoveSpeedPercent." );
		if ( candidate.ShowFoodSuggestion && !candidate.ShowFoodPicker )
			throw new JsonException( "ShowFoodSuggestion requires ShowFoodPicker." );
		if ( candidate.AvoidFoodWaste && !candidate.ShowFoodSuggestion )
			throw new JsonException( "AvoidFoodWaste requires ShowFoodSuggestion." );
		if ( candidate.ShowFoodCapacity && !candidate.ShowFoodInfo )
			throw new JsonException( "ShowFoodCapacity requires ShowFoodInfo." );
		if ( candidate.ShowLowFullnessDistance && !candidate.LowFullnessHint.HasValue )
			throw new JsonException( "ShowLowFullnessDistance requires LowFullnessHint." );
		if ( candidate.AllowLowFullnessReminder && !candidate.LowFullnessHint.HasValue )
			throw new JsonException( "AllowLowFullnessReminder requires LowFullnessHint." );
		return candidate;
	}
}

/// <summary>Scene-local policy reader. Publish only complete, valid replacements.</summary>
internal sealed class NeedsConfig
{
	internal const string Path = "darkrp/needs.json";
	internal NeedsPolicy Current { get; private set; } = NeedsPolicy.Defaults;

	// Seed only from the last published pair, never from an abandoned candidate.
	internal static bool TryReadPolicy( NeedsPolicy previous, out NeedsPolicy policy, out string error )
	{
		var reader = new NeedsConfig { Current = previous };
		var accepted = reader.TryReload( out error );
		policy = reader.Current;
		return accepted;
	}

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != NeedsPolicy.Defaults )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. See Docs/Configuration/NeedsPolicy.md for the survival keys (FoodEnabled, WaterEnabled, StaminaEnabled, WaterSecondsPerPoint, LowLevel, LowStaminaRegenPercent, LowMoveSpeedPercent and EmptyMoveSpeedPercent (25 to 100, Empty at most Low), Starve*, SprintDrainPerSecond, JumpCost, StaminaRegen*, StaminaRecoverAt, RespawnLevel, RememberMinutes, ExertionFoodPercent and ExertionWaterPercent (100 to 500)). Use optional Enabled, AllowV4FoodDebits, ShowFoodPicker, ShowFoodSuggestion and ShowFoodInfo booleans, SecondsPerPoint (integer 0 to 3600, 0 for no drain) and LowFullnessHint (integer 1 to 99). ShowFoodSuggestion requires ShowFoodPicker. ShowFoodCapacity is boolean and requires ShowFoodInfo when true. AvoidFoodWaste is boolean and requires ShowFoodSuggestion when true. AllowLowFullnessReminder and ShowLowFullnessDistance are booleans and each requires LowFullnessHint when true.";
			Current = NeedsPolicy.Parse( json );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
