#if !SERVER
namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Request sellers for one exact product ID. True means the ID and page passed local checks.</summary>
	public static bool TryFindSellers( string productId, int page, bool french )
	{
		if ( page is < 1 or > 9999 || !AddonMetadata.ValidId( productId ) ) return false;
		GameManager.FindSellers( productId, page, french );
		return true;
	}
}
#endif
