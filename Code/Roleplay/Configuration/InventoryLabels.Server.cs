using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Display labels for saved product IDs. Independent of mounted products, ownership and approvals.</summary>
internal sealed class InventoryLabelsConfig
{
	internal const string Path = "darkrp/inventory-labels.json";
	private sealed record Label( string English, string French, IReadOnlyList<string> Tags,
		string CountNote, string FrenchCountNote, IReadOnlyList<string> Aliases, IReadOnlyList<string> FrenchAliases )
	{
		internal string FoldedEnglish { get; } = LabelSearch.FoldFrench( English );
		internal string FoldedFrench { get; } = French is null ? null : LabelSearch.FoldFrench( French );
	}

	private sealed record Snapshot( string Source, IReadOnlyDictionary<string, Label> Labels );
	private Snapshot active;
	internal object ActiveSnapshot => active;
	private bool loading;

	internal string Get( string id, bool french )
	{
		if ( id is null || active is null || !active.Labels.TryGetValue( id, out var label ) ) return null;
		return french ? label.French ?? label.English : label.English;
	}

	internal string GetCountNote( string id, bool french )
	{
		if ( id is null || active is null || !active.Labels.TryGetValue( id, out var label ) ) return null;
		return french ? label.FrenchCountNote ?? label.CountNote : label.CountNote;
	}

	/// <summary>Search the localized inventory label and aliases. IDs and tags retain their literal spelling.</summary>
	internal bool MatchesLabel( string id, string term, bool french ) =>
		Matches( id, term, french, false );

	/// <summary>Public shop searches use the display label and literal tags only.</summary>
	internal bool MatchesMetadata( string id, string term, bool french ) =>
		Matches( id, term, french, true );

	private bool Matches( string id, string term, bool french, bool includeTags )
	{
		if ( string.IsNullOrEmpty( term ) || id is null || active is null
			|| !active.Labels.TryGetValue( id, out var label ) ) return false;
		var text = french ? label.FoldedFrench ?? label.FoldedEnglish : label.FoldedEnglish;
		if ( includeTags ) return LabelSearch.Matches( text, term, label.Tags );
		var aliases = french ? label.FrenchAliases ?? label.Aliases : label.Aliases;
		return LabelSearch.Matches( text, term, null, aliases );
	}

	internal IReadOnlyList<string> GetTags( string id ) =>
		id is not null && active is not null && active.Labels.TryGetValue( id, out var label )
			? label.Tags : Array.Empty<string>();

	internal bool TryReload( out string error ) => TryLoad( false, out error );

	/// <summary>Always read current data. Only use labels for this request on success.</summary>
	internal bool TryRefresh( out string error ) => TryLoad( true, out error );

	private bool TryLoad( bool reuse, out string error )
	{
		// Data callbacks can reenter either entry point on the game thread.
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
				if ( active is not null )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to clear labels.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;
			if ( reuse && string.Equals( json, active?.Source, StringComparison.Ordinal ) )
			{
				error = null;
				return true;
			}

			error = $"Invalid {Path}. Use unique pack.product IDs with English and optional French labels, each one plain line of 1 to 32 characters. Optional CountNote and FrenchCountNote take 1 to 64 plain characters. FrenchCountNote requires CountNote. Optional Tags accepts up to 8 unique strings of 1 to 24 lowercase ASCII letters, digits, hyphens or underscores.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			var candidate = new Dictionary<string, Label>( StringComparer.Ordinal );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				if ( !Purchase.ValidProduct( entry.Name ) || entry.Value.ValueKind != JsonValueKind.Object ) return false;
				string english = null, french = null;
				string note = null, frenchNote = null;
				IReadOnlyList<string> tags = null, aliases = null, frenchAliases = null;
				foreach ( var field in entry.Value.EnumerateObject() )
				{
					if ( field.Name is nameof( Label.Aliases ) or nameof( Label.FrenchAliases ) )
					{
						var valid = field.Name == nameof( Label.Aliases )
							? LabelSearch.TryReadAliases( field.Value, ref aliases )
							: LabelSearch.TryReadAliases( field.Value, ref frenchAliases );
						if ( !valid )
						{
							error = $"Invalid {Path}. Supply each alias list once with 1 to 4 plain names of 1 to 32 characters. Names must be distinct after folding case and French accents.";
							return false;
						}
						continue;
					}
					if ( field.Name == nameof( Label.Tags ) )
					{
						if ( tags is not null ) return false;
						tags = LabelSearch.ReadTags( field.Value );
						if ( tags is null ) return false;
						continue;
					}
					if ( field.Value.ValueKind != JsonValueKind.String ) return false;
					var text = field.Value.GetString();
					var limit = field.Name is nameof( Label.CountNote ) or nameof( Label.FrenchCountNote ) ? 64 : 32;
					if ( !PolicyValidation.Plain( text, 1, limit ) ) return false;
					switch ( field.Name )
					{
						case nameof( Label.English ) when english is null: english = text; break;
						case nameof( Label.French ) when french is null: french = text; break;
						case nameof( Label.CountNote ) when note is null: note = text; break;
						case nameof( Label.FrenchCountNote ) when frenchNote is null: frenchNote = text; break;
						default: return false;
					}
				}
				if ( english is null || (frenchNote is not null && note is null) ) return false;
				var label = new Label( english, french, tags ?? Array.Empty<string>(), note, frenchNote, aliases, frenchAliases );
				if ( !candidate.TryAdd( entry.Name, label ) ) return false;
			}

			active = new Snapshot( json, candidate );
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
}
