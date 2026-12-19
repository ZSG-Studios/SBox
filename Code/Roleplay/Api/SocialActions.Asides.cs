#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class SocialActions
{
	/// <summary>Ask to enable or disable receiving nearby asides for this session.</summary>
	public static void SetAsideReception( bool enabled, bool french ) =>
		GameManager.SetAsideReception( enabled, french );

	/// <summary>Read the caller's reception preference without changing it or sending chat.</summary>
	public static void RequestAsideReception( bool french ) => GameManager.ReadAsideReception( french );

	/// <summary>Check aside reception without changing it. True means local dispatch only.</summary>
	public static bool TryRequestAsideReception( bool french )
	{
		if ( !CanReadChatInfo() ) return false;
		RequestAsideReception( french );
		return true;
	}

	/// <summary>Explicitly request reception for up to one minute, subject to the host's shorter limit.</summary>
	public static void AcceptAsidesForMinute( bool french ) => GameManager.AcceptAsidesForMinute( french );

	/// <summary>Read once without renewing. The reply is -2 for unavailable, -1 for no deadline,
	/// zero for off or positive seconds remaining. Dispose when leaving the view.</summary>
	public static bool TryRequestAsideWindow( Action<int> receive, out IDisposable request )
	{
		request = null;
		return receive is not null && new AsideWindowRequest( GameManager.ReadAsideWindow, receive ).TrySend( out request );
	}

	/// <summary>Explicitly change reception and observe the resulting window using TryRequestAsideWindow
	/// values. A missing reply does not imply refusal. Dispose on leaving the view.</summary>
	public static bool TrySetAsideReception( bool enabled, bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		return receive is not null && new AsideWindowRequest(
			token => GameManager.SetAsideReception( enabled, french, token ), receive ).TrySend( out request );
	}

	/// <summary>Opt in once for up to one minute and observe the actual host window.
	/// Dispose on leaving the view. Disposal does not change reception.</summary>
	public static bool TryAcceptAsidesForMinute( bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		return receive is not null && new AsideWindowRequest(
			token => GameManager.AcceptAsidesForMinute( french, token ), receive ).TrySend( out request );
	}

	private sealed class AsideWindowRequest( Action<Guid> send, Action<int> callback ) : InventoryActions.InventoryLookup<int>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.AsideWindowReply += Reply;
			send( token );
		}

		protected override void Unsubscribe() => GameManager.AsideWindowReply -= Reply;

		private void Reply( Guid token, int seconds )
		{
			if ( !Matches( token ) ) return;
			if ( seconds is < -2 or > 3600 || Connection.Local?.SteamId.Value != account ) Dispose();
			else Complete( seconds );
		}
	}
}
#endif
