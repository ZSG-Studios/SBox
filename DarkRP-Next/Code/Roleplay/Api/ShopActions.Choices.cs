#if !SERVER
using System;

namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Read up to two product IDs in shop order. The callback receives hasNext,
	/// first ID and second ID, with empty strings for unused slots. Dispose when leaving
	/// the page or switching language, even if no reply arrives. No quote is requested.</summary>
	public static bool TryRequestChoices( int page, bool french, Action<bool, string, string> receive,
		out IDisposable request ) => RequestPage( page, 9999, token => GameManager.ReadShopChoices( page, french, token ),
			receive, out request );

	/// <summary>Read up to two exact shop IDs matching a literal search phrase. The callback
	/// and lifetime follow TryRequestChoices. Invalid searches never load the full catalog.</summary>
	public static bool TryRequestMatches( string term, int page, bool french, Action<bool, string, string> receive,
		out IDisposable request )
	{
		request = null;
		if ( !InventorySearch.IsValidPhrase( term ) ) return false;
		return RequestPage( page, 9999, token => GameManager.ReadShopMatches( term, page, french, token ),
			receive, out request );
	}

	private static bool RequestPage( int page, int lastPage, Action<Guid> send,
		Action<bool, string, string> receive, out IDisposable request )
	{
		request = null;
		if ( page < 1 || page > lastPage || receive is null ) return false;
		return new ShopPageRequest( page, lastPage, send, receive ).TrySend( out request );
	}

	private sealed class ShopPageRequest( int page, int lastPage, Action<Guid> send,
		Action<bool, string, string> callback ) : ChoiceRequest( page, lastPage, callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.ShopChoicesReply += Reply;
			send( token );
		}

		protected override void Unsubscribe() => GameManager.ShopChoicesReply -= Reply;
	}

	// Product and seller lookups share the row format, but subscribe to separate reply events.
	private abstract class ChoiceRequest( int page, int lastPage, Action<bool, string, string> callback )
		: InventoryActions.InventoryLookup<(bool HasNext, string First, string Second)>(
			result => callback( result.HasNext, result.First, result.Second ) )
	{
		protected void Reply( Guid token, int replyPage, bool hasNext, string first, string second )
		{
			if ( !Matches( token ) || replyPage != page || (hasNext && page == lastPage) ) return;
			if ( first != "" && !AddonMetadata.ValidId( first ) ) return;
			if ( second == "" )
			{
				if ( hasNext ) return;
			}
			else if ( first == "" || first == second || !AddonMetadata.ValidId( second ) ) return;
			Complete( (hasNext, first, second) );
		}
	}
}
#endif
