// Stand-in for the one notification service (Client/Interface/HUD/DrnNotify.cs): records what would be shown.
// Compiles with any suite's own Connection double.
namespace DarkRPNext.Client
{
	public enum DrnNotifyKind { Info, Success, Warning, Error, Money }

	internal static class DrnNotifyQueue { internal const string ReplyKey = "private-reply"; }

	public static class DrnNotify
	{
		public sealed record Card( object To, DrnNotifyKind Kind, string Title, string Detail, string Key, string Icon, float Seconds, bool Chatter );
		public static readonly System.Collections.Generic.List<Card> Shown = new();

		public static bool Show( DrnNotifyKind kind, string title, string detail = null, string key = null, string icon = null,
			float seconds = 0, bool chatter = false )
		{
			Shown.Add( new( null, kind, title, detail, key, icon, seconds, chatter ) );
			return true;
		}

		public static void Dismiss( string key ) => Shown.RemoveAll( c => c.Key == key );

		public static void Send<T>( T to, DrnNotifyKind kind, string title, string detail = null, string key = null,
			string icon = null, float seconds = 0, bool chatter = false ) => Shown.Add( new( to, kind, title, detail, key, icon, seconds, chatter ) );

		public static void SendAll( DrnNotifyKind kind, string title, string detail = null, string key = null,
			string icon = null, float seconds = 0, bool chatter = false ) => Shown.Add( new( "all", kind, title, detail, key, icon, seconds, chatter ) );
	}
}
