using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional public names and operator directions. A hint does not establish vendor availability or location.</summary>
internal sealed class VendorHintsConfig
{
	internal const string Path = "darkrp/vendor-hints.json";
	private sealed record Hint( string English, string French, string Name, string FrenchName );
	private IReadOnlyDictionary<string, Hint> active;
	private bool loading;

	internal string Get( string id, bool french )
	{
		if ( id is null || active is null || !active.TryGetValue( id, out var hint ) ) return null;
		return french ? hint.French ?? hint.English : hint.English;
	}

	/// <summary>Null keeps the mounted vendor display name.</summary>
	internal string GetName( string id, bool french )
	{
		if ( id is null || active is null || !active.TryGetValue( id, out var hint ) ) return null;
		return french ? hint.FrenchName ?? hint.Name : hint.Name;
	}

	internal bool TryReload( out string error )
	{
		if ( loading )
		{
			error = "Vendor hints reload already in progress.";
			return false;
		}

		error = $"Cannot check {Path}.";
		loading = true;
		try
		{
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

			error = $"Invalid {Path}. Use unique vendor IDs with English and optional French directions, each one plain line of 1 to 64 characters. Optional Name and FrenchName take 1 to 32 plain characters. FrenchName requires Name.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			var candidate = new Dictionary<string, Hint>( StringComparer.Ordinal );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				if ( !AddonMetadata.ValidId( entry.Name ) || entry.Value.ValueKind != JsonValueKind.Object ) return false;
				string english = null, french = null;
				string name = null, frenchName = null;
				foreach ( var field in entry.Value.EnumerateObject() )
				{
					if ( field.Value.ValueKind != JsonValueKind.String ) return false;
					var text = field.Value.GetString();
					var limit = field.Name is nameof( Hint.Name ) or nameof( Hint.FrenchName ) ? 32 : 64;
					if ( !PolicyValidation.Plain( text, 1, limit ) ) return false;
					switch ( field.Name )
					{
						case nameof( Hint.Name ) when name is null: name = text; break;
						case nameof( Hint.FrenchName ) when frenchName is null: frenchName = text; break;
						case nameof( Hint.English ) when english is null: english = text; break;
						case nameof( Hint.French ) when french is null: french = text; break;
						default: return false;
					}
				}
				if ( english is null || (frenchName is not null && name is null) ) return false;
				if ( !candidate.TryAdd( entry.Name, new Hint( english, french, name, frenchName ) ) ) return false;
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
			loading = false;
		}
	}
}
