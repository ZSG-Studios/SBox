using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Host: the operator's saved prop-safety rules, <c>darkrp/safeguard.json</c>, a flat object of Safeguard rule names and
/// whole numbers (switches are 0 or 1). Applied when the server starts and on each settings reload; rules left out keep
/// Safeguard's own defaults. Safeguard checks every name and range.
/// </summary>
internal static class DrnSafeguardRules
{
	internal const string File = "darkrp/safeguard.json";

	internal static IReadOnlyList<(string Key, int Value)> Load() =>
		FileSystem.Data.FileExists( File ) ? Parse( FileSystem.Data.ReadAllText( File ) ) : [];

	internal static IReadOnlyList<(string Key, int Value)> Parse( string json )
	{
		var rules = new List<(string, int)>();
		try
		{
			using var document = JsonDocument.Parse( json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true } );
			foreach ( var item in document.RootElement.EnumerateObject() )
			{
				if ( item.Value.ValueKind == JsonValueKind.Number && item.Value.TryGetInt32( out var value ) ) rules.Add( (item.Name, value) );
				else Log.Warning( $"{File}: '{item.Name}' must be a whole number; ignored." );
			}
		}
		catch ( Exception e ) when ( e is JsonException or InvalidOperationException )
		{
			Log.Warning( $"{File} is not a JSON object of rule names and numbers; no saved rules applied." );
		}
		return rules;
	}
}
