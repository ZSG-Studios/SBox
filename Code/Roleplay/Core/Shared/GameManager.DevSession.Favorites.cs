#if !SERVER
using DarkRPNext;

// Editor dev session stand-in for saved item favourites (GameManager.ItemFavorites.cs): the same rules as the host,
// kept in memory for the editor session only.
public sealed partial class GameManager
{
	private static readonly HashSet<string> DevFavorites = new( StringComparer.Ordinal );

	private void DevItemFavorite( Connection caller, Guid request, string product, bool favorite )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		string status;
		bool now;
		if ( !AddonMetadata.ValidId( product ) ) (status, now) = ("Unknown item", !favorite);
		else if ( DevFavorites.Contains( product ) == favorite ) (status, now) = ("", favorite);
		else if ( favorite && dev.Inventory.GetValueOrDefault( product ) <= 0 ) (status, now) = ("You don't own this item.", false);
		else if ( favorite && DevFavorites.Count >= ItemFavoritesMax ) (status, now) = ($"You can save up to {ItemFavoritesMax} favourites.", false);
		else
		{
			if ( favorite ) DevFavorites.Add( product ); else DevFavorites.Remove( product );
			(status, now) = ("", favorite);
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveItemFavorite( Connection.Local.Id, request, product ?? "", now, status );
	}
}
#endif
