#if !SERVER
using System;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class SocialActions
{
	private static bool CanReadChatInfo() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local && local.Id != Guid.Empty
		&& CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	/// <summary>Ask for the host's chat distances without sending chat or identifying listeners.</summary>
	public static void RequestChatRanges( bool french ) => GameManager.ReadChatRanges( french );

	/// <summary>Check chat distances without sending chat. True means local dispatch only.</summary>
	public static bool TryRequestChatRanges( bool french )
	{
		if ( !CanReadChatInfo() ) return false;
		RequestChatRanges( french );
		return true;
	}

	/// <summary>Read nearby, whisper, yell and team reach in world units without sending chat.
	/// Zero disables whisper or yell. Zero team reach means job-wide. Dispose on leaving the view.</summary>
	public static bool TryRequestChatReach( Action<int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadChatInfo() ) return false;
		return new ChatReachRequest( row => receive( row.Nearby, row.Whisper, row.Yell, row.Team ) ).TrySend( out request );
	}

	private sealed class ChatReachRequest( Action<(int Nearby, int Whisper, int Yell, int Team)> receive )
		: InventoryActions.InventoryLookup<(int, int, int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.ChatReachReply += Reply;
			GameManager.ReadChatReach( token );
		}

		protected override void Unsubscribe() => GameManager.ChatReachReply -= Reply;

		private void Reply( Guid token, int nearby, int whisper, int yell, int team )
		{
			if ( !Matches( token ) ) return;
			if ( !CanReadChatInfo() || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| nearby is < 1 or > 5000 || whisper < 0 || whisper > nearby
				|| (yell != 0 && yell <= nearby) || yell > 5000 || team is < 0 or > 5000 )
			{
				Dispose();
				return;
			}
			Complete( (nearby, whisper, yell, team) );
		}
	}
}
#endif
