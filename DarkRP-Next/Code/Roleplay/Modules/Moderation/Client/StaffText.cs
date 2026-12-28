using System.Globalization;

namespace DarkRPNext.Client;

// Mirror the presentation bounds only. The host still checks capability and configured limits.
internal static class StaffText
{
	internal static bool Plain( string value )
	{
		if ( string.IsNullOrEmpty( value ) || value.Length > 512 || value != value.Trim() ) return false;
		for ( var i = 0; i < value.Length; i++ )
		{
			var c = value[i];
			if ( c is '<' or '>' || (char.IsWhiteSpace( c ) && c != ' ') ) return false;
			if ( char.GetUnicodeCategory( value, i ) is UnicodeCategory.Control or UnicodeCategory.Format
				or UnicodeCategory.Surrogate ) return false;
			if ( char.IsHighSurrogate( c ) ) i++;
		}
		return value.IsNormalized();
	}

	// Status replies have no header. An attributed delivery may contain one server separator.
	internal static bool Delivery( string text )
	{
		const string prefix = "Staff · ";
		if ( string.IsNullOrEmpty( text ) || text.Length > prefix.Length + 19 + 1 + 512 ) return false;
		var split = text.IndexOf( '\n' );
		if ( split < 0 ) return Plain( text );
		if ( !text.StartsWith( prefix, StringComparison.Ordinal ) || split <= prefix.Length ||
			split > prefix.Length + 19 ) return false;
		var id = text[prefix.Length..split];
		return id[0] != '0' && id.All( c => c is >= '0' and <= '9' ) && long.TryParse( id, out _ )
			&& Plain( text[(split + 1)..] );
	}
}
