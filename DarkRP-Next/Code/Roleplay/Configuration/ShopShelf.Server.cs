using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Operator display order only. The shop must filter these IDs against current listings.</summary>
internal sealed class ShopShelfConfig
{
	internal const string Path = "darkrp/shop-shelf.json";
	private const int MaxFeatured = 12;
	private bool loading;

	internal IReadOnlyList<string> Featured { get; private set; } = Array.Empty<string>();
	internal bool Enabled => Featured.Count > 0;

	internal bool TryReload( out string error )
	{
		if ( loading )
		{
			error = "Shop shelf reload already in progress.";
			return false;
		}

		error = $"Cannot check {Path}.";
		loading = true;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				Featured = Array.Empty<string>();
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use a boolean Enabled and a Featured array of up to {MaxFeatured} unique pack.product IDs.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			List<string> ids = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( Featured ) when ids is null:
						if ( field.Value.ValueKind != JsonValueKind.Array || field.Value.GetArrayLength() > MaxFeatured ) return false;
						ids = new List<string>( field.Value.GetArrayLength() );
						foreach ( var item in field.Value.EnumerateArray() )
						{
							if ( item.ValueKind != JsonValueKind.String ) return false;
							var id = item.GetString();
							if ( !Purchase.ValidProduct( id ) || ids.Contains( id ) ) return false;
							ids.Add( id );
						}
						break;
					default: return false;
				}
			}

			Featured = enabled == true && ids is { Count: > 0 } ? ids.AsReadOnly() : Array.Empty<string>();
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
