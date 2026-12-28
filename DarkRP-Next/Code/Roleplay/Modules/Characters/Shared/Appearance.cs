// PlayerData survives pawn replacement and is retired with the connection.
public sealed partial class PlayerData
{
	[Sync( SyncFlags.FromHost )]
	public int ClothingPreset { get; internal set; }

#if !SERVER
	// Both local favorites survive editor visits and pawn replacements on this PlayerData only.
	private DarkRPNext.Client.CityOverlay.Audience favoriteOwner;
	private long favoriteAccount;
	private int favoriteTint;
	private int secondFavoriteTint;
	internal int FavoriteRevision { get; private set; }

	internal int FavoriteTint() => FavoriteTint( false );

	internal int FavoriteTint( bool second )
	{
		if ( favoriteOwner is null ) return DarkRPNext.Appearance.Original;
		if ( !Networking.IsActive || !favoriteOwner.IsBound || !ReferenceEquals( Network.Owner, favoriteOwner.Local )
			|| favoriteOwner.Local.SteamId.Value != favoriteAccount || !Active || Scene != Game.ActiveScene )
			ClearFavoriteTints();
		return second ? secondFavoriteTint : favoriteTint;
	}

	internal void KeepFavoriteTint( DarkRPNext.Client.CityOverlay.Audience owner, int preset ) =>
		KeepFavoriteTint( owner, preset, false );

	internal void KeepFavoriteTint( DarkRPNext.Client.CityOverlay.Audience owner, int preset, bool second )
	{
		if ( !Networking.IsActive || owner?.IsCurrent != true || !ReferenceEquals( Network.Owner, owner.Local )
			|| !Active || Scene != Game.ActiveScene || owner.Local.SteamId.Value <= 0
			|| !DarkRPNext.Appearance.Valid( preset ) || preset == DarkRPNext.Appearance.Original ) return;
		// Retire the other slot before a replacement owner can inherit it between updates.
		FavoriteTint();
		favoriteOwner = owner;
		favoriteAccount = owner.Local.SteamId.Value;
		if ( second ) secondFavoriteTint = preset;
		else favoriteTint = preset;
		FavoriteRevision++;
	}

	internal bool TrySwapFavoriteTints( int first, int second, int revision )
	{
		// Reading the first slot also retires favorites from a previous owner.
		if ( FavoriteTint() != first || secondFavoriteTint != second || FavoriteRevision != revision
			|| favoriteOwner?.IsCurrent != true || first == second
			|| first == DarkRPNext.Appearance.Original || second == DarkRPNext.Appearance.Original
			|| !DarkRPNext.Appearance.Valid( first ) || !DarkRPNext.Appearance.Valid( second ) ) return false;
		(favoriteTint, secondFavoriteTint) = (second, first);
		FavoriteRevision++;
		return true;
	}

	internal void ClearFavoriteTint() => ClearFavoriteTint( false );

	internal void ClearFavoriteTint( bool second )
	{
		if ( second ) secondFavoriteTint = DarkRPNext.Appearance.Original;
		else favoriteTint = DarkRPNext.Appearance.Original;
		if ( favoriteTint == DarkRPNext.Appearance.Original && secondFavoriteTint == DarkRPNext.Appearance.Original )
			ClearFavoriteTints();
		else FavoriteRevision++;
	}

	private void ClearFavoriteTints()
	{
		FavoriteRevision++;
		favoriteOwner = null;
		favoriteAccount = 0;
		favoriteTint = secondFavoriteTint = DarkRPNext.Appearance.Original;
	}
#endif
}

namespace DarkRPNext
{
	internal static class Appearance
	{
		internal const int Original = 0;
		// Legacy first palette width including original. New hues skip the strength bit.
		internal const int Count = 4;
		private const int LightFlag = 4;
		internal static System.Collections.Generic.IReadOnlyList<int> Hues { get; } =
			System.Array.AsReadOnly( new[] { 1, 2, 3, 8, 9, 10 } );
		internal static bool Valid( int preset ) => preset == Original || Hue( preset ) is 1 or 2 or 3 or 8 or 9 or 10;
		internal static int Hue( int preset ) => preset & ~LightFlag;
		internal static bool Light( int preset ) => (preset & LightFlag) != 0;
		internal static int WithStrength( int hue, bool light ) =>
			light && hue != Original ? hue | LightFlag : hue;

		internal static Color Swatch( int preset ) => preset switch
		{
			1 => new Color( 0.38f, 0.76f, 1f ),
			2 => new Color( 0.48f, 0.94f, 0.63f ),
			3 => new Color( 1f, 0.56f, 0.38f ),
			8 => new Color( 0.72f, 0.44f, 0.86f ),
			9 => new Color( 1f, 0.74f, 0.22f ),
			10 => new Color( 1f, 0.46f, 0.64f ),
			// Halfway from neutral white to the full multiplier, preserving source alpha.
			5 => new Color( 0.69f, 0.88f, 1f ),
			6 => new Color( 0.74f, 0.97f, 0.815f ),
			7 => new Color( 1f, 0.78f, 0.69f ),
			12 => new Color( 0.86f, 0.72f, 0.93f ),
			13 => new Color( 1f, 0.87f, 0.61f ),
			14 => new Color( 1f, 0.73f, 0.82f ),
			_ => Color.White
		};
	}
}
