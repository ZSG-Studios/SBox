using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Additional per-account limits for creation attempts measured in whole roots.</summary>
internal sealed class BuildingBurstPolicy
{
	internal static BuildingBurstPolicy Defaults { get; } = new();

	private BuildingBurstPolicy() { }

	internal int MaxRoots { get; private set; } = 50;
	internal int WindowSeconds { get; private set; } = 5;

	internal bool Fits( long account, int used, int roots ) =>
		account > 0 && used >= 0 && roots > 0 && roots <= MaxRoots - used;

	internal static BuildingBurstPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a building burst policy object." );

		var candidate = new BuildingBurstPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate building burst field." );
			switch ( field.Name )
			{
				case nameof( MaxRoots ): candidate.MaxRoots = PolicyValidation.Integer( field, 1, 1000 ); break;
				case nameof( WindowSeconds ): candidate.WindowSeconds = PolicyValidation.Integer( field, 1, 60 ); break;
				default: throw new JsonException( "Unknown building burst field." );
			}
		}
		return candidate;
	}
}

/// <summary>Game-thread server policy store. A missing initial file uses the default burst limits.</summary>
internal sealed class BuildingBurstConfig
{
	internal const string Path = "darkrp/building-burst.json";

	internal BuildingBurstPolicy Current { get; private set; } = BuildingBurstPolicy.Defaults;

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		error = $"Cannot read {Path}. Check server read access.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != BuildingBurstPolicy.Defaults )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to reset.";
					return false;
				}
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use unique MaxRoots (1-1000) and WindowSeconds (1-60) fields with whole numbers.";
			Current = BuildingBurstPolicy.Parse( json );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
