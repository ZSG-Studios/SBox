#if !SERVER
using System;

namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Request up to two product IDs in the exact vendor's order. Empty slots
	/// never trigger a broader search. Dispose when changing vendor, page or visit.</summary>
	public static bool TryRequestVendorChoices( string vendorId, int page, bool french,
		Action<bool, string, string> receive, out IDisposable request )
	{
		request = null;
		if ( !AddonMetadata.ValidId( vendorId ) ) return false;
		return RequestPage( page, 8, token => GameManager.ReadVendorChoices( vendorId, page, french, token ),
			receive, out request );
	}
}
#endif
