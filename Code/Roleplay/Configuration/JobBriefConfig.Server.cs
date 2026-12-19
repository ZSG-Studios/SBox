using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Public descriptions, picker labels and clothing suggestions. Never applies a tint or grants job access.</summary>
internal sealed class JobBriefConfig
{
	internal const string Path = "darkrp/job-briefs.json";
	private sealed record Brief( string English, string French, int? SuggestedTint = null,
		string PickerLabel = null, string FrenchPickerLabel = null, bool UniformRequired = false );
	private IReadOnlyDictionary<string, Brief> active;

	/// <summary>Use only after a successful reload for the same approved catalog.</summary>
	internal string Get( string id ) => Get( id, false );

	internal string Get( string id, bool french )
	{
		if ( id is null || active is null || !active.TryGetValue( id, out var brief ) ) return null;
		return french ? brief.French ?? brief.English : brief.English;
	}

	internal int? GetSuggestedTint( string id ) =>
		id is not null && active is not null && active.TryGetValue( id, out var brief ) ? brief.SuggestedTint : null;

	/// <summary>
	/// True when holders of this job must wear its <see cref="GetSuggestedTint"/> (UI-Plan section 29, Coordinator ruling): the
	/// server applies the tint on job change and spawn and refuses other outfits. Default false; never true without a tint.
	/// </summary>
	internal bool GetUniformRequired( string id ) =>
		id is not null && active is not null && active.TryGetValue( id, out var brief ) && brief.UniformRequired;

	internal string GetPickerLabel( string id, bool french )
	{
		if ( id is null || active is null || !active.TryGetValue( id, out var brief ) ) return null;
		return french ? brief.FrenchPickerLabel ?? brief.PickerLabel : brief.PickerLabel;
	}

	private static Brief ReadBrief( JsonElement value )
	{
		if ( value.ValueKind == JsonValueKind.String )
		{
			var text = value.GetString();
			return PolicyValidation.Plain( text, 1, 160 ) ? new Brief( text, null ) : null;
		}
		if ( value.ValueKind != JsonValueKind.Object ) return null;

		string english = null, french = null, pickerLabel = null, frenchPickerLabel = null;
		int? suggestedTint = null;
		bool? uniformRequired = null;
		foreach ( var field in value.EnumerateObject() )
		{
			if ( field.Name == nameof( Brief.UniformRequired ) )
			{
				if ( uniformRequired is not null || field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return null;
				uniformRequired = field.Value.GetBoolean();
				continue;
			}
			if ( field.Name == nameof( Brief.SuggestedTint ) )
			{
				suggestedTint = JobTint.Read( field, suggestedTint );
				continue;
			}
			if ( field.Value.ValueKind != JsonValueKind.String ) return null;
			var text = field.Value.GetString();
			var isLabel = field.Name is nameof( Brief.PickerLabel ) or nameof( Brief.FrenchPickerLabel );
			if ( !PolicyValidation.Plain( text, 1, isLabel ? 32 : 160 ) ) return null;
			switch ( field.Name )
			{
				case nameof( Brief.English ) when english is null: english = text; break;
				case nameof( Brief.French ) when french is null: french = text; break;
				case nameof( Brief.PickerLabel ) when pickerLabel is null: pickerLabel = text; break;
				case nameof( Brief.FrenchPickerLabel ) when frenchPickerLabel is null: frenchPickerLabel = text; break;
				default: return null;
			}
		}
		if ( english is null || (frenchPickerLabel is not null && pickerLabel is null) ) return null;
		// A required uniform needs a tint to wear.
		if ( uniformRequired == true && suggestedTint is null ) return null;
		return new Brief( english, french, suggestedTint, pickerLabel, frenchPickerLabel, uniformRequired == true );
	}

	internal bool TryReload( IReadOnlySet<string> approvedIds, out string error )
	{
		error = "Check the approved addon job catalog.";
		if ( approvedIds is null ) return false;
		try
		{
			error = $"Cannot read {Path}. Check server read access.";
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( active is not null )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to clear descriptions.";
					return false;
				}
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = "Check the approved addon job catalog.";
			var approved = new HashSet<string>( approvedIds, StringComparer.Ordinal );
			error = $"Invalid {Path}. Use unique approved addon job IDs with a string or an object containing English and optional French (1–160 plain characters). Optional PickerLabel and FrenchPickerLabel take 1–32 plain characters. FrenchPickerLabel requires PickerLabel. Optional SuggestedTint accepts integers 1–3, 5–10 or 12–14. Optional UniformRequired (boolean) needs a SuggestedTint when true.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			var candidate = new Dictionary<string, Brief>( StringComparer.Ordinal );
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				var id = field.Name;
				if ( !NamespacedId.IsValid( id ) || id is "drn.citizen" or "drn.courier"
					|| !approved.Contains( id ) ) return false;

				var brief = ReadBrief( field.Value );
				if ( brief is null || !candidate.TryAdd( id, brief ) ) return false;
			}

			active = candidate;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
