namespace DarkRPNext
{
	using System.Globalization;
	using System.Linq;

	internal static class AddonMetadata
	{
		internal static bool ValidId( string id )
		{
			if ( id is null || id.Length > 65 ) return false;
			var parts = id.Split( '.' );
			return parts.Length == 2 && parts.All( part => part.Length is >= 1 and <= 32
				&& part[0] is >= 'a' and <= 'z'
				&& part.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ) );
		}

		internal static bool Plain( string text, int limit )
		{
			if ( string.IsNullOrWhiteSpace( text ) || text.Length > limit || text != text.Trim() || text.Contains( "  " ) )
				return false;

			for ( int i = 0; i < text.Length; i++ )
			{
				var c = text[i];
				if ( c is '<' or '>' || (char.IsWhiteSpace( c ) && c != ' ') ) return false;
				if ( char.GetUnicodeCategory( text, i ) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate )
					return false;
				if ( char.IsHighSurrogate( c ) ) i++;
			}
			return text.IsNormalized();
		}
	}
}
