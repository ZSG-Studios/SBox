using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Read-only checklist definitions. No profile, product discovery or reward operations.</summary>
internal sealed class CollectionGoalsConfig
{
	internal const string Path = "darkrp/collection-goals.json";
	private const int MaxGoals = 12;
	private const int MaxTargets = 4;

	internal sealed record Goal( string Id, string Title, string FrenchTitle, IReadOnlyDictionary<string, int> Targets )
	{
		internal IReadOnlyDictionary<string, string> Sources { get; init; }
		internal IReadOnlyDictionary<string, string> FrenchSources { get; init; }

		internal string GetSource( string product, bool french )
		{
			if ( product is null || Sources is null || !Sources.TryGetValue( product, out var source ) ) return null;
			return french && FrenchSources is not null && FrenchSources.TryGetValue( product, out var translated )
				? translated : source;
		}

		internal string Hint { get; init; }
		internal string FrenchHint { get; init; }
		internal string CompletionNote { get; init; }
		internal string FrenchCompletionNote { get; init; }
		internal string GetCompletionNote( bool french ) => french ? FrenchCompletionNote ?? CompletionNote : CompletionNote;
		internal string GetHint( bool french ) => french ? FrenchHint ?? Hint : Hint;
		internal string GetTitle( bool french ) => french ? FrenchTitle ?? Title : Title;
	}

	// Distinguish a missing initial file from removal after an accepted load.
	private sealed record Snapshot( string Source, IReadOnlyList<Goal> Goals );
	private Snapshot current;
	private bool loading;

	internal IReadOnlyList<Goal> Goals => current?.Goals ?? Array.Empty<Goal>();
	internal bool Enabled => Goals.Count > 0;

	internal bool TryReload( out string error ) => TryLoad( false, out error );

	/// <summary>Read current data on every request. Use the goals only on success.</summary>
	internal bool TryRefresh( out string error ) => TryLoad( true, out error );

	private bool TryLoad( bool reuse, out string error )
	{
		// Storage callbacks may reenter either entry point on this manager.
		if ( loading )
		{
			error = $"Already loading {Path}.";
			return false;
		}

		error = $"Cannot check {Path}.";
		loading = true;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current is not null )
				{
					error = $"Missing {Path}. Restore it or use {{}} to disable collection goals.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;
			if ( reuse && string.Equals( json, current?.Source, StringComparison.Ordinal ) )
			{
				error = null;
				return true;
			}

			error = $"Invalid {Path}. Use boolean Enabled and Goals keyed by unique pack.item IDs. An enabled policy needs 1 to {MaxGoals} goals.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			JsonElement goals = default;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						enabled = field.Value.GetBoolean();
						break;
					case nameof( Goals ) when goals.ValueKind == JsonValueKind.Undefined:
						if ( field.Value.ValueKind != JsonValueKind.Object ) return false;
						goals = field.Value;
						break;
					default: return false;
				}
			}

			var candidate = new List<Goal>();
			if ( goals.ValueKind == JsonValueKind.Object )
			{
				error = $"Invalid {Path}. Check unique goal IDs, Title and optional FrenchTitle (1–32 plain characters), and 1 to {MaxTargets} distinct product Targets with integer counts from 1 to 999. Optional Hint and FrenchHint take 1–80 plain characters. FrenchHint requires Hint. Optional CompletionNote and FrenchCompletionNote take 1–60 plain characters. FrenchCompletionNote requires CompletionNote. Sources require unique target IDs and 1–48 plain characters. FrenchSources require matching English entries.";
				var ids = new HashSet<string>( StringComparer.Ordinal );
				foreach ( var entry in goals.EnumerateObject() )
				{
					if ( candidate.Count >= MaxGoals || !AddonMetadata.ValidId( entry.Name ) || !ids.Add( entry.Name ) ) return false;
					var goal = ReadGoal( entry );
					if ( goal is null ) return false;
					candidate.Add( goal );
				}
			}

			if ( enabled == true && candidate.Count == 0 ) return false;
			candidate.Sort( (a, b) => string.CompareOrdinal( a.Id, b.Id ) );
			current = new Snapshot( json, enabled == true ? candidate.AsReadOnly() : Array.Empty<Goal>() );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			loading = false;
		}
	}

	private static IReadOnlyDictionary<string, string> ReadSources<T>( JsonElement element, IReadOnlyDictionary<string, T> allowed )
	{
		if ( element.ValueKind == JsonValueKind.Undefined ) return null;
		if ( allowed is null || element.ValueKind != JsonValueKind.Object ) throw new JsonException();

		var sources = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var field in element.EnumerateObject() )
		{
			var text = field.Value.GetString();
			if ( !allowed.ContainsKey( field.Name ) || !PolicyValidation.Plain( text, 1, 48 )
				|| !sources.TryAdd( field.Name, text ) ) throw new JsonException();
		}
		return new ReadOnlyDictionary<string, string>( sources );
	}

	private static Goal ReadGoal( JsonProperty entry )
	{
		if ( entry.Value.ValueKind != JsonValueKind.Object ) return null;
		string title = null, french = null;
		string hint = null, frenchHint = null;
		string note = null, frenchNote = null;
		Dictionary<string, int> targets = null;
		JsonElement sources = default, frenchSources = default;
		foreach ( var field in entry.Value.EnumerateObject() )
		{
			switch ( field.Name )
			{
				case nameof( Goal.Title ) when title is null:
					title = field.Value.GetString();
					if ( !PolicyValidation.Plain( title, 1, 32 ) ) return null;
					break;
				case nameof( Goal.FrenchTitle ) when french is null:
					french = field.Value.GetString();
					if ( !PolicyValidation.Plain( french, 1, 32 ) ) return null;
					break;
				case nameof( Goal.Hint ) when hint is null:
					hint = field.Value.GetString();
					if ( !PolicyValidation.Plain( hint, 1, 80 ) ) return null;
					break;
				case nameof( Goal.FrenchHint ) when frenchHint is null:
					frenchHint = field.Value.GetString();
					if ( !PolicyValidation.Plain( frenchHint, 1, 80 ) ) return null;
					break;
				case nameof( Goal.CompletionNote ) when note is null:
					note = field.Value.GetString();
					if ( !PolicyValidation.Plain( note, 1, 60 ) ) return null;
					break;
				case nameof( Goal.FrenchCompletionNote ) when frenchNote is null:
					frenchNote = field.Value.GetString();
					if ( !PolicyValidation.Plain( frenchNote, 1, 60 ) ) return null;
					break;
				case nameof( Goal.Sources ) when sources.ValueKind == JsonValueKind.Undefined:
					sources = field.Value;
					break;
				case nameof( Goal.FrenchSources ) when frenchSources.ValueKind == JsonValueKind.Undefined:
					frenchSources = field.Value;
					break;
				case nameof( Goal.Targets ) when targets is null:
					if ( field.Value.ValueKind != JsonValueKind.Object ) return null;
					targets = new Dictionary<string, int>( StringComparer.Ordinal );
					foreach ( var target in field.Value.EnumerateObject() )
					{
						if ( targets.Count >= MaxTargets || !Purchase.ValidProduct( target.Name )
							|| !targets.TryAdd( target.Name, PolicyValidation.Integer( target, 1, 999 ) ) ) return null;
					}
					break;
				default: return null;
			}
		}
		if ( title is null || targets is null || targets.Count == 0 ) return null;
		if ( frenchHint is not null && hint is null ) return null;
		if ( frenchNote is not null && note is null ) return null;
		var english = ReadSources( sources, targets );
		return new Goal( entry.Name, title, french, new ReadOnlyDictionary<string, int>( targets ) )
		{
			Sources = english,
			FrenchSources = ReadSources( frenchSources, english ),
			Hint = hint,
			FrenchHint = frenchHint,
			CompletionNote = note,
			FrenchCompletionNote = frenchNote
		};
	}
}
