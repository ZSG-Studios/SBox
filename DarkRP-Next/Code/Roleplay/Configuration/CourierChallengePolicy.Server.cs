using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional personal delivery target and time limit. Loading the policy never starts a challenge or changes pay.</summary>
internal sealed class CourierChallengeConfig
{
	internal const string Path = "darkrp/courier-challenge.json";

	private sealed record Snapshot( bool Enabled, int DurationSeconds, int TargetDeliveries, int MinimumSecondsBetweenStarts,
		bool ShowChallengeProgress );
	private static readonly Snapshot defaults = new( false, 300, 3, 0, true );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal int DurationSeconds => (current ?? defaults).DurationSeconds;
	internal int TargetDeliveries => (current ?? defaults).TargetDeliveries;
	internal int MinimumSecondsBetweenStarts => (current ?? defaults).MinimumSecondsBetweenStarts;

	/// <summary>Receipt text only. Private status and delivery accounting remain independent.</summary>
	internal bool ShowChallengeProgress => current is { Enabled: true, ShowChallengeProgress: true };

	/// <summary>Check the minimum travel time only. A finish at the deadline is too late.</summary>
	internal bool CanFitDeliveries( int deliverySeconds ) =>
		current is { Enabled: true } policy && deliverySeconds is >= 3 and <= 120
		&& policy.TargetDeliveries * deliverySeconds < policy.DurationSeconds;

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

			error = $"Invalid {Path}. Use Enabled and ShowChallengeProgress (booleans), DurationSeconds (integer 30 to 3600), TargetDeliveries (integer 1 to 20) and MinimumSecondsBetweenStarts (integer 0 to 3600) at most once each.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			bool? progress = null;
			int? seconds = null;
			int? target = null;
			int? minimum = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( ShowChallengeProgress ) when !progress.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						progress = field.Value.GetBoolean();
						break;
					case nameof( DurationSeconds ) when !seconds.HasValue:
						seconds = PolicyValidation.Integer( field, 30, 3600 );
						break;
					case nameof( TargetDeliveries ) when !target.HasValue:
						target = PolicyValidation.Integer( field, 1, 20 );
						break;
					case nameof( MinimumSecondsBetweenStarts ) when !minimum.HasValue:
						minimum = PolicyValidation.Integer( field, 0, 3600 );
						break;
					default:
						return false;
				}
			}

			current = new Snapshot( enabled ?? defaults.Enabled, seconds ?? defaults.DurationSeconds,
				target ?? defaults.TargetDeliveries, minimum ?? defaults.MinimumSecondsBetweenStarts,
				progress ?? defaults.ShowChallengeProgress );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
