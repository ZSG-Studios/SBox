using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DarkRPNext;

internal static class PolicyValidation
{
	internal static bool Plain( string text, int minimum, int maximum )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length < minimum || text.Length > maximum
			|| text[0] == ' ' || text[^1] == ' ' ) return false;

		// Reject malformed UTF-16 before normalization, including lone low surrogates.
		for ( int i = 0; i < text.Length; i++ )
		{
			char c = text[i];
			if ( c is '<' or '>' || (char.IsWhiteSpace( c ) && c != ' ') ) return false;
			if ( char.GetUnicodeCategory( text, i ) is UnicodeCategory.Control or UnicodeCategory.Format
				or UnicodeCategory.Surrogate ) return false;
			if ( char.IsHighSurrogate( c ) ) i++;
		}
		try { return text.IsNormalized(); }
		catch ( ArgumentException ) { return false; }
	}

	internal static int Integer( JsonProperty field, int min, int max )
	{
		if ( field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetInt32( out var value )
			|| value < min || value > max )
			throw new JsonException( $"{field.Name} must be an integer from {min} to {max}." );
		return value;
	}
}

internal static class LabelSearch
{
	internal static bool Matches( string text, string term, IReadOnlyList<string> tags,
		IReadOnlyList<string> aliases = null )
	{
		var folded = FoldFrench( term );
		if ( text.Contains( folded, StringComparison.OrdinalIgnoreCase ) ) return true;
		if ( aliases is not null )
			for ( int i = 0; i < aliases.Count; i++ )
				if ( aliases[i].Contains( folded, StringComparison.OrdinalIgnoreCase ) ) return true;
		if ( tags is null ) return false;
		for ( int i = 0; i < tags.Count; i++ )
			if ( tags[i].Contains( term, StringComparison.OrdinalIgnoreCase ) ) return true;
		return false;
	}

	// Aliases are search-only. Keep the folded strings and reject equivalent spellings in the same language.
	internal static bool TryReadAliases( JsonElement value, ref IReadOnlyList<string> destination )
	{
		if ( destination is not null || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is < 1 or > 4 )
			return false;
		var aliases = new List<string>();
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var item in value.EnumerateArray() )
		{
			if ( item.ValueKind != JsonValueKind.String ) return false;
			var alias = item.GetString();
			if ( !PolicyValidation.Plain( alias, 1, 32 ) || alias.Contains( "  " ) ) return false;
			var folded = FoldFrench( alias );
			if ( !seen.Add( folded ) ) return false;
			aliases.Add( folded );
		}
		destination = aliases.AsReadOnly();
		return true;
	}

	// Labels are NFC and the shared search grammar excludes combining marks.
	internal static string FoldFrench( string text )
	{
		StringBuilder result = null;
		for ( int i = 0; i < text.Length; i++ )
		{
			var replacement = text[i] switch
			{
				'à' or 'À' or 'â' or 'Â' or 'ä' or 'Ä' => "a",
				'æ' or 'Æ' => "ae",
				'ç' or 'Ç' => "c",
				'é' or 'É' or 'è' or 'È' or 'ê' or 'Ê' or 'ë' or 'Ë' => "e",
				'î' or 'Î' or 'ï' or 'Ï' => "i",
				'ô' or 'Ô' or 'ö' or 'Ö' => "o",
				'œ' or 'Œ' => "oe",
				'ù' or 'Ù' or 'û' or 'Û' or 'ü' or 'Ü' => "u",
				'ÿ' or 'Ÿ' => "y",
				_ => null
			};
			if ( replacement is null )
			{
				result?.Append( text[i] );
				continue;
			}

			result ??= new StringBuilder( text.Length ).Append( text, 0, i );
			result.Append( replacement );
		}
		return result?.ToString() ?? text;
	}

	internal static IReadOnlyList<string> ReadTags( JsonElement value )
	{
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 8 ) return null;
		var tags = new List<string>();
		foreach ( var item in value.EnumerateArray() )
		{
			if ( item.ValueKind != JsonValueKind.String ) return null;
			var tag = item.GetString();
			if ( tag.Length is < 1 or > 24 || tags.Contains( tag ) ) return null;
			foreach ( char c in tag )
				if ( c is not ( (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' ) ) return null;
			tags.Add( tag );
		}
		return tags.AsReadOnly();
	}
}
