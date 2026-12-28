#if SERVER
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>Decode one in-memory UTF-8 manifest batch. No file, mount or activation side effects.</summary>
internal static class PackManifestReader
{
	internal const int MaxBytes = 128 * 1024;
	private const int MaxDepth = 3; // Batch array, pack object, dependency array.

	internal static bool TryRead( byte[] utf8, out IReadOnlyList<string> order, out string error )
	{
		order = Array.Empty<string>();
		error = $"Expected 1–{MaxBytes} manifest bytes.";
		if ( utf8 is null || utf8.Length is 0 or > MaxBytes ) return false;

		try
		{
			using var document = JsonDocument.Parse( utf8, new JsonDocumentOptions
			{
				MaxDepth = MaxDepth,
				AllowDuplicateProperties = false
			} );

			var batch = document.RootElement;
			error = $"Expected an array of up to {PackDependencyValidator.MaxPacks} pack manifests.";
			if ( batch.ValueKind != JsonValueKind.Array || batch.GetArrayLength() > PackDependencyValidator.MaxPacks )
				return false;

			var records = new List<PackDependencyRecord>( batch.GetArrayLength() );
			int remaining = PackDependencyValidator.MaxEdges;
			foreach ( var item in batch.EnumerateArray() )
			{
				error = "Expected only integer SchemaVersion, string PackId and array Dependencies.";
				if ( item.ValueKind != JsonValueKind.Object || item.GetPropertyCount() != 3
					|| !item.TryGetProperty( "SchemaVersion", out var schema ) || schema.ValueKind != JsonValueKind.Number
					|| !schema.TryGetInt32( out var version )
					|| !item.TryGetProperty( "PackId", out var id ) || id.ValueKind != JsonValueKind.String
					|| !item.TryGetProperty( "Dependencies", out var deps ) || deps.ValueKind != JsonValueKind.Array )
					return false;

				int count = deps.GetArrayLength();
				error = $"Dependency count exceeds {PackDependencyValidator.MaxEdges}.";
				if ( count > remaining ) return false;
				remaining -= count;

				var dependencies = new List<string>( count );
				error = "Expected string dependency IDs.";
				foreach ( var dependency in deps.EnumerateArray() )
				{
					if ( dependency.ValueKind != JsonValueKind.String ) return false;
					dependencies.Add( dependency.GetString() );
				}
				records.Add( new( version, id.GetString(), dependencies ) );
			}

			return PackDependencyValidator.TryOrder( records, out order, out error );
		}
		catch ( Exception exception ) when ( exception is JsonException or InvalidOperationException or ArgumentException )
		{
			error = "Invalid pack manifest JSON or UTF-8 encoding.";
			return false;
		}
	}
}
#endif
