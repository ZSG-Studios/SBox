namespace DarkRPNext.Client;

/// <summary>Display hints only. Held rows carry an ID and count, without an approved title or icon.</summary>
public static class DrnItemPresentation
{
	private static string LocalKey( string id ) =>
		AddonMetadata.ValidId( id ) ? id[(id.IndexOf( '.' ) + 1)..] : null;

	public static string Name( string id )
	{
		var key = LocalKey( id );
		if ( key == null ) return "Unknown item";
		if ( key == "water_large" ) return "Large water";

		var words = string.Join( " ", key.Split( '_', System.StringSplitOptions.RemoveEmptyEntries ) );
		return char.ToUpperInvariant( words[0] ) + words[1..];
	}

}
