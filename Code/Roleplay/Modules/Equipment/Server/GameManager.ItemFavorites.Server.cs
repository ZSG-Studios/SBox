#if SERVER
using DarkRPNext;

// Host side of saved item favourites (GameManager.ItemFavorites.cs). Storage is one digest-checked revision file per
// account (drn_item_favorites/<account>/<0|1>.favorites, DRF1): the sorted product IDs, one per line. The host is the
// only writer, so the cached set is authoritative once loaded; a failed read or write leaves favourites unavailable
// and never changes the inventory.
public sealed partial class GameManager
{
	private static readonly DrnRevisionStore itemFavoriteStore = new( "drn_item_favorites", "DRF1", ".favorites" );
	private readonly Dictionary<long, (long Revision, HashSet<string> Products)> itemFavorites = new();
	private readonly Dictionary<Guid, double> itemFavoriteNext = new();

	/// <summary>The account's saved favourites, loading them once; null when storage cannot be read.</summary>
	private HashSet<string> ItemFavoritesFor( long account )
	{
		if ( itemFavorites.TryGetValue( account, out var cached ) ) return cached.Products;
		if ( !itemFavoriteStore.TryRead( account, out var revision, out var payload ) ) return null;
		var products = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var line in payload.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
			if ( AddonMetadata.ValidId( line ) && products.Count < ItemFavoritesMax ) products.Add( line );
		if ( itemFavorites.Count >= 512 )
		{
			var online = Connection.All.Select( c => c.SteamId.Value ).ToHashSet();
			foreach ( var stale in itemFavorites.Keys.Where( a => !online.Contains( a ) ).ToArray() ) itemFavorites.Remove( stale );
		}
		itemFavorites[account] = (revision, products);
		return products;
	}

	private void HandleItemFavorite( Connection owner, Guid request, string product, bool favorite )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) || request == Guid.Empty ) return;
		var session = sessions[owner.Id];
		void Reply( bool now, string status )
		{
			if ( !owner.IsActive || !ProfileReady( owner ) || !ReferenceEquals( sessions[owner.Id], session ) ) return;
			using ( Rpc.FilterInclude( owner ) )
				ReceiveItemFavorite( owner.Id, request, product ?? "", now, status );
		}

		var time = RealTime.NowDouble;
		if ( !double.IsFinite( time ) ) return;
		if ( itemFavoriteNext.TryGetValue( owner.Id, out var next ) && time < next ) { Reply( !favorite, "Busy. Wait a moment and try again." ); return; }
		itemFavoriteNext[owner.Id] = time + 0.10;
		if ( itemFavoriteNext.Count > 512 )
			foreach ( var gone in itemFavoriteNext.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) itemFavoriteNext.Remove( gone );

		var profile = Accounts.Get( owner.Id );
		if ( profile is null || !EquipmentEnabled() ) { Reply( !favorite, "Inventory unavailable" ); return; }
		if ( !AddonMetadata.ValidId( product ) ) { Reply( !favorite, "Unknown item" ); return; }
		var account = profile.Account;
		if ( ItemFavoritesFor( account ) is not { } current ) { Reply( !favorite, "Favourites unavailable. Try again later." ); return; }
		if ( current.Contains( product ) == favorite ) { Reply( favorite, "" ); return; }
		if ( favorite && profile.Inventory.GetValueOrDefault( product ) <= 0 ) { Reply( false, "You don't own this item." ); return; }
		if ( favorite && current.Count >= ItemFavoritesMax ) { Reply( false, $"You can save up to {ItemFavoritesMax} favourites." ); return; }

		var updated = new HashSet<string>( current, StringComparer.Ordinal );
		if ( favorite ) updated.Add( product ); else updated.Remove( product );
		var payload = updated.Count == 0 ? "\n" : string.Join( "\n", updated.OrderBy( p => p, StringComparer.Ordinal ) );
		var revision = itemFavorites[account].Revision;
		bool saved;
		long committed;
		try { saved = itemFavoriteStore.TryCommit( account, revision, payload, out committed ); }
		catch ( Exception ) { saved = false; committed = 0; }
		if ( !saved )
		{
			// The file may have changed under us or the write may have landed: reload on next use.
			itemFavorites.Remove( account );
			Reply( !favorite, "Favourites unavailable. Try again later." );
			return;
		}
		itemFavorites[account] = (committed, updated);
		Reply( favorite, "" );
	}

	/// <summary>Adds <see cref="DrnItemFlags.Favorite"/> to a browse row's flags when the account saved that product.</summary>
	private DrnItemFlags FavoriteFlag( long account, string product ) =>
		ItemFavoritesFor( account )?.Contains( product ) == true ? DrnItemFlags.Favorite : DrnItemFlags.None;
}
#endif
