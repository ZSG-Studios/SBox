using DarkRPNext;
using System;

// Saved per-item favourites. The host keeps one small set of product IDs per account and marks owned rows with
// DrnItemFlags.Favorite, so the "favorites" browse filter (DrnInventoryFilters.Favorites) lists them.
public sealed partial class GameManager
{
	/// <summary>Most favourites one account can save.</summary>
	public const int ItemFavoritesMax = 48;

#if !SERVER
	/// <summary>
	/// Request, product, whether it is now a favourite, and status ("" on success, else a short English reason). On
	/// success refresh the inventory read; the row's <see cref="DrnItemFlags.Favorite"/> follows.
	/// </summary>
	public static event Action<Guid, string, bool, string> ItemFavoriteReply;
#endif

	/// <summary>
	/// Mark or unmark an owned product as a favourite. Marking needs the product in the inventory and room under
	/// <see cref="ItemFavoritesMax"/>; unmarking always works. Saved with the account across sessions.
	/// </summary>
	public static bool RequestItemFavorite( Guid request, string product, bool favorite )
	{
		if ( request == Guid.Empty || product is not { Length: > 0 and <= 65 } || Current is not { } manager ) return false;
		manager.ItemFavoriteRequest( request, product, favorite );
		return true;
	}

	[Rpc.Host]
	private void ItemFavoriteRequest( Guid request, string product, bool favorite )
	{
#if SERVER
		HandleItemFavorite( Rpc.Caller, request, product, favorite );
#else
		DevItemFavorite( Rpc.Caller, request, product, favorite );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveItemFavorite( Guid recipient, Guid request, string product, bool favorite, string status )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) ) return;
		ItemFavoriteReply?.Invoke( request, product ?? "", favorite, status is { Length: <= 120 } ? status : "Favourite unavailable" );
#endif
	}
}
