// R-34: clothing-colour favourites are saved per account and come back after joining again. Runs the real
// DrnPlayerSettings over SavedChecks' cookie and connection stand-ins.
using Sandbox;
using DarkRPNext.Client;

static class FavoriteChecks
{
	internal static void Run( Action<bool, string> check )
	{
		void Join( long id ) => Connection.Local = id == 0 ? null : new Connection { SteamId = new SteamIdValue { Value = id } };
		const long first = 76561198000000101, second = 76561198000000102;

		Join( first );
		check( DrnPlayerSettings.AppearanceFavorite( 1 ) == 0 && DrnPlayerSettings.SetAppearanceFavorite( 1, 3 ) && DrnPlayerSettings.SetAppearanceFavorite( 2, 4 ), "favourites: two slots saved" );
		check( DrnPlayerSettings.AppearanceFavorite( 1 ) == 3 && DrnPlayerSettings.AppearanceFavorite( 2 ) == 4, "favourites: they read back" );
		Join( second );
		check( DrnPlayerSettings.AppearanceFavorite( 1 ) == 0 && DrnPlayerSettings.SetAppearanceFavorite( 1, 5 ), "favourites: each account has its own" );
		Join( first );
		check( DrnPlayerSettings.AppearanceFavorite( 1 ) == 3, "favourites: joining again restores them" );
		check( !DrnPlayerSettings.SetAppearanceFavorite( 3, 3 ) && !DrnPlayerSettings.SetAppearanceFavorite( 1, 1 ) && !DrnPlayerSettings.SetAppearanceFavorite( 1, 99 )
			&& DrnPlayerSettings.AppearanceFavorite( 1 ) == 3, "favourites: a bad slot, the original look and unknown colours are refused" );
		check( DrnPlayerSettings.SetAppearanceFavorite( 1, 0 ) && DrnPlayerSettings.AppearanceFavorite( 1 ) == 0, "favourites: a slot can be emptied" );
		Join( 0 );
		check( !DrnPlayerSettings.SetAppearanceFavorite( 1, 3 ), "favourites: nothing is saved before joining" );
	}
}
