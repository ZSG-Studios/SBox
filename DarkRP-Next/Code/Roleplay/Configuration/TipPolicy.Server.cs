using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional tip suggestion only. Payment authorization and confirmation stay with the payment flow.</summary>
internal sealed class TipConfig
{
	internal const string Path = "darkrp/tips.json";

	private sealed record Snapshot( bool Enabled, int SuggestedAmount, int Range );
	private static readonly Snapshot defaults = new( false, 5, 160 );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal int SuggestedAmount => (current ?? defaults).SuggestedAmount;
	internal int Range => (current ?? defaults).Range;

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

			error = $"Invalid {Path}. Use Enabled (boolean), SuggestedAmount (integer 1 to 100) and Range (integer 1 to 320) at most once each.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			int? amount = null;
			int? range = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( SuggestedAmount ) when !amount.HasValue:
						amount = PolicyValidation.Integer( field, 1, 100 );
						break;
					case nameof( Range ) when !range.HasValue:
						range = PolicyValidation.Integer( field, 1, 320 );
						break;
					default:
						return false;
				}
			}

			current = new Snapshot( enabled ?? defaults.Enabled, amount ?? defaults.SuggestedAmount,
				range ?? defaults.Range );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
