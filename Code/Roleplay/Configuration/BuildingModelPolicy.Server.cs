using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Additional server veto for resolved prop models. Never overrides existing restrictions.</summary>
internal sealed class BuildingModelPolicy
{
	internal static BuildingModelPolicy Defaults { get; } = new();
	private readonly HashSet<string> allowed;
	private readonly HashSet<string> blocked;

	private BuildingModelPolicy( HashSet<string> allowed = null, HashSet<string> blocked = null )
	{
		this.allowed = allowed;
		this.blocked = blocked;
	}

	internal bool HasRestrictions => allowed is not null || blocked?.Count > 0;

	/// <summary>Check the canonical server resource path. Omitted Allowed differs from an empty list.</summary>
	internal bool IsAllowed( string path ) =>
		IsCanonical( path ) && blocked?.Contains( path ) != true && (allowed is null || allowed.Contains( path ));

	private static bool IsCanonical( string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > 256 || !path.EndsWith( ".vmdl", StringComparison.Ordinal ) )
			return false;

		bool separator = true;
		foreach ( var c in path )
		{
			if ( c is '/' or '.' )
			{
				if ( separator ) return false;
				separator = true;
				continue;
			}
			if ( c is not ( >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' ) ) return false;
			separator = false;
		}
		return true;
	}

	internal static BuildingModelPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a building model policy object." );

		HashSet<string> allowed = null, blocked = null;
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			switch ( field.Name )
			{
				case "Allowed" when allowed is null: allowed = ReadPaths( field ); break;
				case "Blocked" when blocked is null: blocked = ReadPaths( field ); break;
				default: throw new JsonException( "Unknown or duplicate building model policy field." );
			}
		}
		return new BuildingModelPolicy( allowed, blocked );
	}

	private static HashSet<string> ReadPaths( JsonProperty field )
	{
		if ( field.Value.ValueKind != JsonValueKind.Array || field.Value.GetArrayLength() > 512 )
			throw new JsonException( $"{field.Name} must be an array of at most 512 paths." );

		var paths = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var entry in field.Value.EnumerateArray() )
		{
			var path = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
			if ( !IsCanonical( path ) )
				throw new JsonException( $"Expected a canonical .vmdl path in {field.Name}." );
			if ( !paths.Add( path ) )
				throw new JsonException( $"Duplicate path in {field.Name}." );
		}
		return paths;
	}
}

/// <summary>Game-thread server policy store. A missing initial file leaves existing building rules unchanged.</summary>
internal sealed class BuildingModelConfig
{
	internal const string Path = "darkrp/building-models.json";

	internal BuildingModelPolicy Current { get; private set; } = BuildingModelPolicy.Defaults;

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		error = $"Cannot read {Path}. Check server read access.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != BuildingModelPolicy.Defaults )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to reset.";
					return false;
				}
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Check Allowed and Blocked arrays for unique canonical .vmdl paths (up to 512 per list).";
			Current = BuildingModelPolicy.Parse( json );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
