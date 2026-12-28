using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Private reminders, aggregate turnout and recent result limits for advisory polls.</summary>
internal sealed class BallotReminderConfig
{
	internal const string Path = "darkrp/ballot-reminder.json";
	private (int Seconds, bool Turnout, int Limit) current = (0, false, 1);
	internal int SecondsBeforeClose => current.Seconds;
	internal bool ShowTurnout => current.Turnout;
	internal int RecentResultsLimit => current.Limit;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				current = (0, false, 1);
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use optional SecondsBeforeClose (0 or 5 to 60), ShowTurnout (boolean) and RecentResultsLimit (1 to 5).";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			int? candidate = null;
			bool? turnout = null;
			int? limit = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				if ( field.NameEquals( nameof( ShowTurnout ) ) )
				{
					if ( turnout.HasValue || field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
						return false;
					turnout = field.Value.GetBoolean();
					continue;
				}

				if ( field.NameEquals( nameof( RecentResultsLimit ) ) )
				{
					if ( limit.HasValue || field.Value.ValueKind != JsonValueKind.Number
						|| !field.Value.TryGetInt32( out var count ) || count is < 1 or > 5 )
						return false;
					limit = count;
					continue;
				}

				if ( candidate.HasValue || !field.NameEquals( nameof( SecondsBeforeClose ) )
					|| field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetInt32( out var seconds )
					|| (seconds != 0 && seconds is < 5 or > 60) )
					return false;
				candidate = seconds;
			}

			current = (candidate ?? 0, turnout ?? false, limit ?? 1);
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
