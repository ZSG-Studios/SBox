#if !SERVER
using System;

namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Read up to two vendor IDs for this exact product. The callback receives
	/// hasNext and the two vendor slots, with empty strings for unused slots. Dispose on
	/// product, page, language or visit change even when the host sends no reply.</summary>
	public static bool TryRequestSellerChoices( string productId, int page, bool french,
		Action<bool, string, string> receive, out IDisposable request )
	{
		request = null;
		if ( !AddonMetadata.ValidId( productId ) || page is < 1 or > 9999 || receive is null ) return false;
		return new SellerPageRequest( page, token => GameManager.ReadSellerChoices( productId, page, french, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Read up to two vendors listing both distinct products on pages 1–9999.
	/// The callback receives hasNext and two vendor IDs, with empty strings for unused slots.
	/// True means local dispatch only. Dispose on product, page, language or visit change.
	/// No stock is reserved.</summary>
	public static bool TryRequestJointSellerChoices( string first, string second, int page, bool french,
		Action<bool, string, string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > 9999 || first == second
			|| !AddonMetadata.ValidId( first ) || !AddonMetadata.ValidId( second ) ) return false;

		return new SellerPageRequest( page, token => GameManager.ReadJointSellerChoices( first, second, page, french, token ),
			receive ).TrySend( out request );
	}

	private sealed class SellerPageRequest( int page, Action<Guid> send, Action<bool, string, string> callback )
		: ChoiceRequest( page, 9999, callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.SellerChoicesReply += Reply;
			send( token );
		}

		protected override void Unsubscribe() => GameManager.SellerChoicesReply -= Reply;
	}
}
#endif
