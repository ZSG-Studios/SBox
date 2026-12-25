// U1-30: the objective indicator and notification choices, at the four places that read them.
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Client
{
	internal sealed record DrnChannelLine( long From, string Text, string Channel = "Party", string FromName = "Test Mate" );
	internal static class DrnCommsText { public static string ChannelName( string channel ) => channel; }
	internal static class DrnChat { public static readonly List<string> Lines = new(); public static void Add( string tag, string name, string text, bool system, double now ) => Lines.Add( text ); }
	internal static partial class DrnNotify { internal static readonly DrnNotifyQueue Queue = new(); }
	internal sealed record ReplyEntry( string Text, string Confirmation = null );
	internal static class Shortcuts { public static string Preferred => "F6"; }
	internal static class GamePreferences { public static bool DrawHud = true; }

	// The members around the copied ones.
	internal static partial class Alerts
	{
		internal static string text = "Resume the run";
	}
}

static class AlertChecks
{
	internal static void Run( Action<bool, string> check, Action later )
	{
		Game.Cookies.Store.Clear();
		Connection.Local = new Connection { SteamId = new SteamIdValue { Value = 76561198000000013 } };
		var screen = new SettingsScreen();
		screen.Open();

		(bool Objective, bool Line, bool News, bool Reply) Seen()
		{
			later();
			// Past the queue's burst window, with nothing left on screen.
			RealTime.NowDouble += 30;
			DrnNotify.Queue.Clear();
			var lines = DrnChat.Lines.Count;
			Alerts.ShowChannelLine( new DrnChannelLine( 5, "team: on my way" ) );
			Alerts.ReceiveAnnouncement( "campaign", "An election has started", 6 );
			var news = DrnNotify.Queue.Cards.Any( c => c.Title == "An election has started" );
			Alerts.Announce( new ReplyEntry( "Payment sent." ) );
			var reply = DrnNotify.Queue.Cards.Any( c => c.Title == "Payment sent." );
			return (Alerts.Showing, DrnChat.Lines.Count > lines, news, reply);
		}
		void Choose( string id, string value )
		{
			check( screen.Editable( id ), $"{id} can be edited" );
			screen.Choose( id, value );
		}

		check( Seen() == (true, true, true, true), "by default the objective, chat lines, city news and reply alert all show" );
		Choose( "hud.objectives", "off" );
		check( Seen() == (false, true, true, true), "Objective indicators off hides the objective only" );
		Choose( "hud.objectives", "on" );
		Choose( "notify.level", "important" );
		check( Seen() == (true, true, false, true), "Important drops city news; chat lines stay in the chat box, objective and reply alert stay" );
		Choose( "notify.level", "all" );
		Choose( "notify.replyToast", "off" );
		check( Seen() == (true, true, true, false), "Private reply alert off drops that pop-up only" );
		screen.PressDiscard();
		check( Seen() == (true, true, true, true), "Discard restores it" );
		screen = new SettingsScreen();
		screen.Open();
		Choose( "hud.objectives", "off" );
		Choose( "notify.level", "important" );
		Choose( "notify.replyToast", "off" );
		screen.PressApply();
		check( Seen() == (false, true, false, false), "Apply keeps all three" );
		var me = Connection.Local;
		Connection.Local = new Connection { SteamId = new SteamIdValue { Value = 76561198000000014 } };
		check( Seen() == (true, true, true, true), "another account keeps its own" );
		Connection.Local = me;
		check( Seen() == (false, true, false, false), "rejoining restores them" );
		GamePreferences.DrawHud = false;
		screen = new SettingsScreen();
		screen.Open();
		screen.PressReset();
		screen.PressApply();
		check( !Seen().Objective, "with the whole HUD off the objective stays hidden" );
		GamePreferences.DrawHud = true;
		check( Seen().Objective, "and shows with it on" );
	}
}
