#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class SocialActions
{
	/// <summary>Request the caller's private RP chat timeout status and any active UTC expiry.</summary>
	public static void RequestMyChatTimeout( bool french ) => GameManager.ReadMyChatTimeout( french );

	/// <summary>Check your chat timeout privately. True means local dispatch only.</summary>
	public static bool TryRequestMyChatTimeout( bool french )
	{
		if ( !CanReadChatInfo() ) return false;
		RequestMyChatTimeout( french );
		return true;
	}

	/// <summary>Read remaining chat timeout seconds once for this visit. Zero means no active timeout.
	/// Dispose when the requesting view closes.</summary>
	public static bool TryRequestChatTimeRemaining( Action<long> receive, out IDisposable request )
	{
		request = null;
		return receive is not null && new ChatTimeRequest( receive ).TrySend( out request );
	}

	private sealed class ChatTimeRequest( Action<long> callback ) : InventoryActions.InventoryLookup<long>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.ChatTimeRemainingReply += Reply;
			GameManager.ReadChatTimeRemaining( token );
		}

		protected override void Unsubscribe() => GameManager.ChatTimeRemainingReply -= Reply;

		private void Reply( Guid token, long seconds )
		{
			if ( !Matches( token ) ) return;
			if ( seconds < 0 || Connection.Local?.SteamId.Value != account ) Dispose();
			else Complete( seconds );
		}
	}
}
#endif
