using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional host policy for session display names. No name or player storage.</summary>
internal sealed class CharacterNameConfig
{
	internal const string Path = "darkrp/character-names.json";

	private sealed record Snapshot( bool Enabled, bool AllowClear, int CooldownSeconds, int IdentifyRange,
		bool HideFromIdentifyByDefault, bool RequireMultipleWords, HashSet<string> ReservedNames, bool AllowOperatorReset,
		HashSet<string> ReservedTitles )
	{
		internal bool CanClear => Enabled && AllowClear;
		internal bool CanOperatorReset => Enabled && AllowOperatorReset;
		internal bool NeedsWords => Enabled && RequireMultipleWords;

		private string IdentifyState => !Enabled || IdentifyRange <= 0 ? "disabled"
			: HideFromIdentifyByDefault ? "hidden default" : "visible default";

		internal string Describe( Snapshot prior )
		{
			var state = prior.IdentifyState == IdentifyState ? $"{IdentifyState} (unchanged)"
				: $"{prior.IdentifyState} -> {IdentifyState}";
			var change = prior.HideFromIdentifyByDefault == HideFromIdentifyByDefault ? "unchanged" : "would switch";
			return $"Enabled = {Enabled}, RequireMultipleWords = {NeedsWords}, "
				+ $"IdentifyRange = {IdentifyRange} ({(Enabled && IdentifyRange > 0 ? "enabled" : "disabled")}), AllowClear = {CanClear}, "
				+ $"Identify = {state}, HideFromIdentifyByDefault = {HideFromIdentifyByDefault} ({change}). "
				+ "Session overrides survive reload. When Identify is enabled, sessions without an override follow the policy default. "
				+ $"ReservedNames = {ReservedNames.Count}, AllowOperatorReset = {CanOperatorReset}, ReservedTitles = {ReservedTitles.Count}";
		}
	}
	private static readonly Snapshot defaults = new( false, true, 60, 160, false, false,
		new( StringComparer.OrdinalIgnoreCase ), AllowOperatorReset: false, ReservedTitles: new( StringComparer.OrdinalIgnoreCase ) );
	// Compare against the accepted policy for this scene without retaining a previous scene.
	private static readonly WeakReference<Scene> loadedScene = new( null );
	private static readonly WeakReference<CharacterNameConfig> loadedPolicy = new( null );
	private Snapshot current;

	internal bool Enabled => (current ?? defaults).Enabled;
	internal bool AllowClear => (current ?? defaults).CanClear;
	internal bool AllowOperatorReset => (current ?? defaults).CanOperatorReset;
	internal bool RequireMultipleWords => (current ?? defaults).NeedsWords;
	internal int CooldownSeconds => (current ?? defaults).CooldownSeconds;

	internal bool IsReserved( string label ) => IsReserved( current ?? defaults, label );

	private static bool IsReserved( Snapshot policy, string label )
	{
		if ( label is null ) return false;
		if ( policy.ReservedNames.Contains( label ) ) return true;
		if ( policy.ReservedTitles.Count == 0 ) return false;
		var space = label.IndexOf( ' ' );
		return policy.ReservedTitles.Contains( space < 0 ? label : label.Substring( 0, space ) );
	}

	internal static bool ValidLabel( string name ) => ValidText( name, title: false );

	private static bool ValidText( string name, bool title )
	{
		if ( name is null || name.Length < (title ? 1 : 3) || name.Length > 32 ) return false;

		var afterLetter = false;
		foreach ( var c in name )
		{
			if ( c is ' ' or '-' or '\'' )
			{
				if ( !afterLetter || (title && c == ' ') ) return false;
				afterLetter = false;
				continue;
			}

			// Basic Latin, Latin-1 letters, Extended A/B and Latin Extended Additional.
			if ( c is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z'
				or >= '\u00C0' and <= '\u024F' or >= '\u1E00' and <= '\u1EFF') || !char.IsLetter( c ) )
				return false;
			afterLetter = true;
		}

		return afterLetter && name.IsNormalized();
	}

	/// <summary>For a host-validated label, only a space between letters separates words.</summary>
	internal static bool HasMultipleWords( string label )
	{
		if ( label is null ) return false;
		var space = label.IndexOf( ' ' );
		return space > 0 && space < label.Length - 1
			&& char.IsLetter( label[space - 1] ) && char.IsLetter( label[space + 1] );
	}

	// Zero disables nearby identification only. Private naming still follows Enabled.
	internal int IdentifyRange => (current ?? defaults).IdentifyRange;

	// Only a fallback for sessions without a personal choice. Enabled and range still gate identification.
	internal bool HideFromIdentifyByDefault => (current ?? defaults).HideFromIdentifyByDefault;

	internal bool TryReload( out string error )
	{
		var scene = Game.ActiveScene;
		var valid = TryRead( out var candidate, out error );
		if ( ReferenceEquals( scene, Game.ActiveScene ) )
		{
			loadedScene.SetTarget( scene );
			loadedPolicy.SetTarget( this );
		}
		if ( !valid ) return false;
		if ( candidate is null && current is not null )
		{
			error = $"Missing {Path}. Use {{}} to restore defaults.";
			return false;
		}
		current = candidate;
		return true;
	}

	private static string ExampleResult( Snapshot policy, string example )
	{
		if ( !ValidLabel( example ) ) return "invalid label";
		if ( !policy.Enabled ) return "naming disabled";
		if ( IsReserved( policy, example ) ) return "reserved";
		if ( policy.NeedsWords && !HasMultipleWords( example ) ) return "needs multiple words";
		return "allowed by file only";
	}

	internal static string Preview( string example = null )
	{
		if ( !TryRead( out var candidate, out var error ) ) return $"{error} No changes applied.";
		if ( example is not null && candidate is not null )
			return $"Character name dry run — {ExampleResult( candidate, example )}. No player lookup or reservation.";
		var retained = loadedScene.TryGetTarget( out var scene ) && ReferenceEquals( scene, Game.ActiveScene )
			&& loadedPolicy.TryGetTarget( out var policy ) ? policy.current : null;
		if ( candidate is not null ) return $"Character name dry run valid, not applied — {candidate.Describe( retained ?? defaults )}";
		if ( retained is not null )
			return $"Missing {Path}. Reload would retain the previous policy — {retained.Describe( retained )}. Use {{}} to restore defaults.";
		if ( example is not null ) return $"Missing {Path}. First-load defaults — {ExampleResult( defaults, example )}.";
		return $"Missing {Path}. First-load defaults — {defaults.Describe( defaults )}";
	}

	private static bool TryReadReservations( JsonElement value, bool title, out HashSet<string> entries )
	{
		entries = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 128 ) return false;
		foreach ( var item in value.EnumerateArray() )
		{
			if ( item.ValueKind != JsonValueKind.String ) return false;
			var label = item.GetString();
			if ( !ValidText( label, title ) || !entries.Add( label ) ) return false;
		}
		return true;
	}

	private static bool TryRead( out Snapshot candidate, out string error )
	{
		candidate = null;
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use Enabled, AllowClear, AllowOperatorReset, HideFromIdentifyByDefault and RequireMultipleWords (booleans), CooldownSeconds (integer 0 to 3600), IdentifyRange (integer 0 to 320), ReservedNames and ReservedTitles (up to 128 unique entries each, single words for titles) at most once each.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			bool? allowClear = null;
			bool? allowOperatorReset = null;
			bool? hideByDefault = null;
			bool? requireMultipleWords = null;
			HashSet<string> reserved = null;
			HashSet<string> titles = null;
			int? seconds = null;
			int? range = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( AllowClear ) when !allowClear.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						allowClear = field.Value.GetBoolean();
						break;
					case nameof( AllowOperatorReset ) when !allowOperatorReset.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						allowOperatorReset = field.Value.GetBoolean();
						break;
					case nameof( HideFromIdentifyByDefault ) when !hideByDefault.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						hideByDefault = field.Value.GetBoolean();
						break;
					case nameof( RequireMultipleWords ) when !requireMultipleWords.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						requireMultipleWords = field.Value.GetBoolean();
						break;
					case nameof( Snapshot.ReservedNames ) when reserved is null:
						if ( !TryReadReservations( field.Value, false, out reserved ) ) return false;
						break;
					case nameof( Snapshot.ReservedTitles ) when titles is null:
						if ( !TryReadReservations( field.Value, true, out titles ) ) return false;
						break;
					case nameof( CooldownSeconds ) when !seconds.HasValue:
						seconds = PolicyValidation.Integer( field, 0, 3600 );
						break;
					case nameof( IdentifyRange ) when !range.HasValue:
						range = PolicyValidation.Integer( field, 0, 320 );
						break;
					default:
						return false;
				}
			}

			candidate = new Snapshot( enabled ?? defaults.Enabled, allowClear ?? defaults.AllowClear,
				seconds ?? defaults.CooldownSeconds, range ?? defaults.IdentifyRange,
				hideByDefault ?? defaults.HideFromIdentifyByDefault, requireMultipleWords ?? defaults.RequireMultipleWords,
				reserved ?? defaults.ReservedNames, allowOperatorReset ?? defaults.AllowOperatorReset,
				titles ?? defaults.ReservedTitles );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}

public static partial class RpConfig
{
	static partial void DiagnoseNames( string example )
	{
		var scene = Game.ActiveScene;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !scene.IsValid() || scene.IsDestroyed ) return;
		var result = CharacterNameConfig.Preview( example );
		if ( ReferenceEquals( scene, Game.ActiveScene ) && scene.IsValid() && !scene.IsDestroyed )
			Log.Info( result );
	}
}
