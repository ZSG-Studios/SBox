using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Duration and allowed movement for an explicit seated or stationary roleplay rest. No player state changes.</summary>
internal sealed class RestConfig
{
	internal const string Path = "darkrp/rest.json";

	private sealed record Snapshot( bool Enabled, int SecondsToRest, int MovementTolerance, int RestBenefitSeconds, int RestBenefitCooldownSeconds );
	private static readonly Snapshot defaults = new( false, 15, 4, 0, 0 );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal int SecondsToRest => (current ?? defaults).SecondsToRest;
	internal int MovementTolerance => (current ?? defaults).MovementTolerance;

	/// <summary>Pause future fullness drain only after a completed rest with Rest and Needs enabled. Zero disables the benefit.</summary>
	internal int RestBenefitSeconds => (current ?? defaults).RestBenefitSeconds;

	/// <summary>Delay after an earned benefit ends. Zero permits another benefit without waiting.</summary>
	internal int RestBenefitCooldownSeconds => (current ?? defaults).RestBenefitCooldownSeconds;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current is not null )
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

			error = $"Invalid {Path}. Use Enabled (boolean), SecondsToRest (integer 5 to 120), MovementTolerance (integer 0 to 16) and RestBenefitSeconds (integer 0 to 300) at most once each. RestBenefitCooldownSeconds must be 0 or 1 to 3600 with Rest enabled and a positive benefit.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			int? seconds = null;
			int? tolerance = null;
			int? benefit = null;
			int? cooldown = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( SecondsToRest ) when !seconds.HasValue:
						seconds = PolicyValidation.Integer( field, 5, 120 );
						break;
					case nameof( RestBenefitSeconds ) when !benefit.HasValue:
						benefit = PolicyValidation.Integer( field, 0, 300 );
						break;
					case nameof( RestBenefitCooldownSeconds ) when !cooldown.HasValue:
						cooldown = PolicyValidation.Integer( field, 0, 3600 );
						break;
					case nameof( MovementTolerance ) when !tolerance.HasValue:
						tolerance = PolicyValidation.Integer( field, 0, 16 );
						break;
					default:
						return false;
				}
			}

			if ( cooldown is > 0 && (enabled != true || benefit is not > 0) ) return false;

			current = new Snapshot( enabled ?? defaults.Enabled, seconds ?? defaults.SecondsToRest,
				tolerance ?? defaults.MovementTolerance, benefit ?? defaults.RestBenefitSeconds, cooldown ?? defaults.RestBenefitCooldownSeconds );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
