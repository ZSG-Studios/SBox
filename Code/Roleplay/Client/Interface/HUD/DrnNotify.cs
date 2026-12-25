using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The one way to tell a player something that has happened: a card in the HUD's notification stack (DrnNotices).
/// Clients call <see cref="Show"/>; the host calls <see cref="Send"/> or <see cref="SendAll"/>. State that lasts
/// (wanted, custody, a care offer) has its own HUD card, and a page's loading and error states stay on the page.
/// </summary>
public partial class DrnNotify
{
	internal static readonly DrnNotifyQueue Queue = new();

	/// <summary>Show a card on this client. <paramref name="key"/> names what it is about, so a newer one replaces it.
	/// <paramref name="chatter"/> marks news the player did not ask for, which "Important only" leaves out.
	/// <paramref name="seconds"/> 0 uses the kind's time; below 0 holds the card until <see cref="Dismiss"/>.</summary>
	public static bool Show( DrnNotifyKind kind, string title, string detail = null, string key = null, string icon = null,
		float seconds = 0, bool chatter = false )
	{
#if !SERVER
		if ( !DrnNotifyQueue.Wanted( key, chatter, DrnPlayerSettings.Effective( "notify.level" ), DrnPlayerSettings.Effective( "notify.replyToast" ) ) )
			return false;
		return Queue.Add( kind, title, detail, key, icon, seconds, RealTime.NowDouble );
#else
		return false;
#endif
	}

	public static void Dismiss( string key ) => Queue.Dismiss( key );

	/// <summary>Host: a card for one player.</summary>
	public static void Send( Connection to, DrnNotifyKind kind, string title, string detail = null, string key = null,
		string icon = null, float seconds = 0, bool chatter = false )
	{
		if ( to is null || string.IsNullOrEmpty( title ) ) return;
		using ( Rpc.FilterInclude( to ) )
			Receive( (int)kind, title, detail ?? "", key ?? "", icon ?? "", seconds, chatter );
	}

	/// <summary>Host: a card for every player.</summary>
	public static void SendAll( DrnNotifyKind kind, string title, string detail = null, string key = null,
		string icon = null, float seconds = 0, bool chatter = false )
	{
		if ( string.IsNullOrEmpty( title ) ) return;
		Receive( (int)kind, title, detail ?? "", key ?? "", icon ?? "", seconds, chatter );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void Receive( int kind, string title, string detail, string key, string icon, float seconds, bool chatter )
	{
		if ( Application.IsDedicatedServer || !Enum.IsDefined( typeof( DrnNotifyKind ), kind ) || !float.IsFinite( seconds ) ) return;
		Show( (DrnNotifyKind)kind, title, detail, key, icon, seconds, chatter );
	}
}
