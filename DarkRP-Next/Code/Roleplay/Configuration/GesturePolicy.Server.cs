using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Host opt-in, cooldown and nearby range for built-in civilian gestures and social dice.</summary>
internal sealed class GestureConfig
{
	internal const string Path = "darkrp/gestures.json";

	private sealed record Snapshot( bool Enabled, bool AllowDice, int CooldownSeconds, int Range, HashSet<string> DisabledGestures, HashSet<int> AllowedDiceSides );
	private static readonly Snapshot defaults = new( false, false, 5, 160, new( StringComparer.Ordinal ), new() { 6 } );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal bool AllowDice => current is { Enabled: true, AllowDice: true };
	internal bool AllowsDie( int sides ) => current is { Enabled: true, AllowDice: true } policy
		&& policy.AllowedDiceSides.Contains( sides );
	internal int CooldownSeconds => (current ?? defaults).CooldownSeconds;
	internal int Range => (current ?? defaults).Range;

	// New SDK gestures require explicit review in the server policy and its schema.
	private static bool IsKnown( string id ) => id is "wave" or "nod" or "cheer" or "bow" or "shrug" or "clap";

	internal bool IsAllowed( string id ) => current is { Enabled: true } policy
		&& IsKnown( id ) && !policy.DisabledGestures.Contains( id );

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

			error = $"Invalid {Path}. Use Enabled and AllowDice (booleans), CooldownSeconds (integer 1 to 60), Range (integer 1 to 480) and DisabledGestures (unique built-in IDs in an array) at most once each. AllowedDiceSides accepts a unique array of 4, 6, 8, 10, 12, 20 or 100.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			bool? allowDice = null;
			int? seconds = null;
			int? range = null;
			HashSet<string> disabled = null;
			HashSet<int> sides = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( AllowDice ) when !allowDice.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						allowDice = field.Value.GetBoolean();
						break;
					case nameof( Snapshot.AllowedDiceSides ) when sides is null:
						if ( field.Value.ValueKind != JsonValueKind.Array ) return false;
						sides = new HashSet<int>();
						foreach ( var item in field.Value.EnumerateArray() )
						{
							if ( item.ValueKind != JsonValueKind.Number || !item.TryGetInt32( out var die )
								|| die is not (4 or 6 or 8 or 10 or 12 or 20 or 100) || !sides.Add( die ) ) return false;
						}
						break;
					case nameof( Snapshot.DisabledGestures ) when disabled is null:
						if ( field.Value.ValueKind != JsonValueKind.Array ) return false;
						disabled = new HashSet<string>( StringComparer.Ordinal );
						foreach ( var item in field.Value.EnumerateArray() )
						{
							if ( item.ValueKind != JsonValueKind.String ) return false;
							var id = item.GetString();
							if ( !IsKnown( id ) || !disabled.Add( id ) ) return false;
						}
						break;
					case nameof( CooldownSeconds ) when !seconds.HasValue:
						seconds = PolicyValidation.Integer( field, 1, 60 );
						break;
					case nameof( Range ) when !range.HasValue:
						range = PolicyValidation.Integer( field, 1, 480 );
						break;
					default:
						return false;
				}
			}

			current = new Snapshot( enabled ?? defaults.Enabled, allowDice ?? defaults.AllowDice,
				seconds ?? defaults.CooldownSeconds, range ?? defaults.Range, disabled ?? defaults.DisabledGestures,
				sides ?? defaults.AllowedDiceSides );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
