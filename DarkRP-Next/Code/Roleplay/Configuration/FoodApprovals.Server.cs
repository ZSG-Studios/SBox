using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Optional operator values only. No discovery, item consumption or changes to fullness.</summary>
internal sealed class FoodApprovals
{
	internal const string Path = "darkrp/food-approvals.json";

	// Null distinguishes a fresh store from an accepted empty file.
	private Dictionary<string, int> active;

	internal bool TryGetPoints( string productId, out int points )
	{
		points = 0;
		return productId is not null && active is not null && active.TryGetValue( productId, out points );
	}

	// Published approvals must not be reloaded independently of their paired policy.
	private bool frozen;
	internal static FoodApprovals EmptySnapshot { get; } = new() { frozen = true };

	internal bool TryReadSnapshot( out FoodApprovals snapshot, out string error )
	{
		// TryReload builds a replacement dictionary and never mutates the previous one.
		var reader = new FoodApprovals { active = active };
		snapshot = this;
		if ( !reader.TryReload( out error ) ) return false;
		reader.frozen = true;
		snapshot = reader;
		return true;
	}

	internal bool TryReload( out string error )
	{
		if ( frozen )
		{
			error = $"Reload {Path} through the paired needs setup.";
			return false;
		}

		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( active is not null )
				{
					error = $"Missing {Path}. Use {{}} to clear approvals.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use unique pack.product IDs and integer points from 1 to 100.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			var candidate = new Dictionary<string, int>( StringComparer.Ordinal );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				if ( !AddonMetadata.ValidId( entry.Name ) || candidate.ContainsKey( entry.Name ) ) return false;
				candidate.Add( entry.Name, PolicyValidation.Integer( entry, 1, 100 ) );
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
