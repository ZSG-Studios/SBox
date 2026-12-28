using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional inactivity reminder only. No player state changes or penalties.</summary>
internal sealed class ActivityConfig
{
	internal const string Path = "darkrp/activity.json";

	private sealed record Snapshot( bool Enabled, int ReminderSeconds, int MovementTolerance, int FollowUpSeconds );
	private static readonly Snapshot defaults = new( false, 300, 8, 0 );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal int ReminderSeconds => (current ?? defaults).ReminderSeconds;
	internal int FollowUpSeconds => (current ?? defaults).FollowUpSeconds;
	internal int MovementTolerance => (current ?? defaults).MovementTolerance;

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

			error = $"Invalid {Path}. Use Enabled (boolean), ReminderSeconds (integer 60 to 3600) and MovementTolerance (integer 0 to 64) at most once each. FollowUpSeconds must be 0 or an integer from 60 to 3600 with Enabled true.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			int? seconds = null;
			int? tolerance = null;
			int? followUp = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( ReminderSeconds ) when !seconds.HasValue:
						seconds = PolicyValidation.Integer( field, 60, 3600 );
						break;
					case nameof( FollowUpSeconds ) when !followUp.HasValue:
						followUp = PolicyValidation.Integer( field, 0, 3600 );
						break;
					case nameof( MovementTolerance ) when !tolerance.HasValue:
						tolerance = PolicyValidation.Integer( field, 0, 64 );
						break;
					default:
						return false;
				}
			}

			if ( followUp is > 0 && (followUp < 60 || enabled != true) ) return false;

			current = new Snapshot( enabled ?? defaults.Enabled, seconds ?? defaults.ReminderSeconds,
				tolerance ?? defaults.MovementTolerance, followUp ?? defaults.FollowUpSeconds );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
