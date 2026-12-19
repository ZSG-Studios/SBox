namespace DarkRPNext.Api;

/// <summary>Literal inventory terms and catalog search phrases.</summary>
public static class InventorySearch
{
	/// <summary>Accept 1–48 UTF-16 code units without trimming or normalizing the input.</summary>
	public static bool IsValidTerm( string term )
	{
		if ( term is not { Length: >= 1 and <= 48 } ) return false;
		foreach ( var c in term )
		{
			if ( !(char.IsLetterOrDigit( c ) || c is '.' or '_' or '-') ) return false;
		}

		return true;
	}

	/// <summary>Shop and vehicle searches accept up to 48 UTF-16 code units including
	/// one ordinary space between terms. Empty words reject leading, trailing or repeated spaces.</summary>
	public static bool IsValidPhrase( string term )
	{
		if ( term is not { Length: >= 1 and <= 48 } ) return false;
		foreach ( var word in term.Split( ' ' ) )
		{
			if ( !IsValidTerm( word ) ) return false;
		}

		return true;
	}
}
