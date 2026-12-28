using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional display names for trusted vehicle models. Never approves a listing.</summary>
internal sealed class VehicleLabelsConfig
{
	internal const string Path = "darkrp/vehicle-labels.json";
	private sealed record Label( string English, string French, IReadOnlyList<string> Tags,
		IReadOnlyList<string> Aliases, IReadOnlyList<string> FrenchAliases )
	{
		internal string FoldedEnglish { get; } = LabelSearch.FoldFrench( English );
		internal string FoldedFrench { get; } = French is null ? null : LabelSearch.FoldFrench( French );
	}
	private IReadOnlyDictionary<string, Label> active;
	private bool loading;

	internal string Get( string id, bool french )
	{
		if ( id is null || active is null || !active.TryGetValue( id, out var label ) ) return null;
		return french ? label.French ?? label.English : label.English;
	}

	internal bool MatchesMetadata( string id, string term, bool french, bool includeAliases = true )
	{
		if ( string.IsNullOrEmpty( term ) || id is null || active is null
			|| !active.TryGetValue( id, out var label ) ) return false;
		var text = french ? label.FoldedFrench ?? label.FoldedEnglish : label.FoldedEnglish;
		var aliases = french ? label.FrenchAliases ?? label.Aliases : label.Aliases;
		return LabelSearch.Matches( text, term, label.Tags, includeAliases ? aliases : null );
	}

	/// <summary>Only use overrides after a successful reload against the current model catalog.</summary>
	internal bool TryReload( IEnumerable<string> trustedIds, out string error )
	{
		error = "Vehicle label reload already in progress.";
		if ( loading ) return false;

		loading = true;
		var catalogValid = false;
		try
		{
			error = "Check the vehicle catalog for missing, invalid or duplicate model IDs.";
			if ( trustedIds is null ) return false;
			var catalog = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var id in trustedIds )
				if ( !AddonMetadata.ValidId( id ) || !catalog.Add( id ) ) return false;

			// A rejected edit must never bring a removed model's label into a new catalog.
			if ( active is not null && !catalog.IsSupersetOf( active.Keys ) ) active = null;
			catalogValid = true;

			error = $"Cannot check {Path}.";
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				active = null;
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;
			error = $"Invalid {Path}. Use unique trusted model IDs with English and optional French names, each one plain line of 1 to 48 characters. Optional Tags accepts up to 8 unique strings of 1 to 24 lowercase ASCII letters, digits, hyphens or underscores.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			var candidate = new Dictionary<string, Label>( StringComparer.Ordinal );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				if ( !catalog.Contains( entry.Name ) || entry.Value.ValueKind != JsonValueKind.Object ) return false;
				string english = null, french = null;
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
					if ( !AddonMetadata.Plain( text, 48 ) ) return false;
					switch ( field.Name )
					{
						case nameof( Label.English ) when english is null: english = text; break;
						case nameof( Label.French ) when french is null: french = text; break;
						default: return false;
					}
				}
				if ( english is null || !candidate.TryAdd( entry.Name,
					new Label( english, french, tags ?? Array.Empty<string>(), aliases, frenchAliases ) ) ) return false;
			}

			active = candidate;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			if ( !catalogValid ) active = null;
			loading = false;
		}
	}
}
