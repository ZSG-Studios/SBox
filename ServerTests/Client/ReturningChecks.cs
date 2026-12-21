using DarkRPNext.Client;
using Sandbox.UI;

internal static class ReturningChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var savedScene = Game.ActiveScene;
		var savedAccount = Connection.Local;
		var savedPlayer = Player.Local;
		var savedCookies = Game.Cookies;
		var savedClock = RealTime.NowDouble;
		var savedSeen = DrnIntro.Seen;
		var savedCount = GameManager.ChangesRequests;
		var savedAttempts = GameManager.ChangesAttempts;
		var savedTransport = GameManager.ChangesTransportReady;
		var savedEnvironment = (Application.IsFocused, Application.IsEditor, Application.IsDedicatedServer,
			Game.IsOnMenu, Game.IsMainMenuVisible, LoadingScreen.IsVisible, SpawnMenuHost.IsOpen);
		var savedInput = (InputFocus.Current, InputFocus.Next, Input.EscapePressed, Input.Suppressed, Input.ControllerAction);

		DrnIntroLauncher Join( long account, bool introSeen )
		{
			Game.ActiveScene = new Scene();
			Connection.Local = new Connection( account );
			Player.Local = new Player { Owner = Connection.Local };
			DrnIntro.Seen = introSeen;
			return new DrnIntroLauncher( Game.ActiveScene );
		}

		void AskAfterSettling( DrnIntroLauncher launcher )
		{
			var requests = GameManager.ChangesRequests;
			launcher.StepFinishUpdate();
			RealTime.NowDouble += 2;
			launcher.StepFinishUpdate();
			check( GameManager.ChangesRequests == requests && CityOverlay.ActiveOverlay( Game.ActiveScene ) is null,
				"introduction and changes wait for the quiet spawn delay" );
			RealTime.NowDouble += 0.5;
			launcher.StepFinishUpdate();
			check( GameManager.ChangesRequests == requests + 1, "startup requests the notice exactly once after settling" );
		}

		void Reply( string id ) => DrnWhatsNew.Receive( id, "", "A city change.", "help" );

		try
		{
			Application.IsFocused = true;
			Application.IsEditor = Application.IsDedicatedServer = Game.IsOnMenu = Game.IsMainMenuVisible
				= LoadingScreen.IsVisible = SpawnMenuHost.IsOpen = false;
			InputFocus.Current = InputFocus.Next = null;
			Input.ControllerAction = null;
			Input.EscapePressed = Input.Suppressed = false;
			Game.Cookies = new PaletteStore();
			GameManager.ChangesTransportReady = true;

			using ( var fresh = Join( 76561198000000081, false ) )
			{
				DrnWhatsNew.BeginJoin( false );
				Reply( "stale" );
				check( DrnWhatsNew.Pending?.Id == "stale", "fixture stages a stale notice before the fresh request" );
				AskAfterSettling( fresh );
				check( Game.ActiveScene.Intro is not null && DrnWhatsNew.Pending is null,
					"fresh player opens the intro and clears stale pending changes" );
				Reply( "spring" );
				DrnIntro.YieldToMenu( Game.ActiveScene );
				fresh.StepFinishUpdate();
				Reply( "spring" );
				check( DrnWhatsNew.SeenId == "spring" && DrnWhatsNew.Pending is null && Game.ActiveScene.WhatsNew is null,
					"fresh player records the current notice without showing it, including replayed replies" );
			}

			using ( var returning = Join( 76561198000000082, true ) )
			{
				AskAfterSettling( returning );
				var requests = GameManager.ChangesRequests;
				Reply( "spring" );
				returning.StepFinishUpdate();
				var notice = Game.ActiveScene.WhatsNew;
				check( notice is not null && Game.ActiveScene.Intro is null && DrnWhatsNew.Pending is null
					&& DrnWhatsNew.SeenId == "", "returning player sees the notice independently of the fresh account" );
				Input.EscapePressed = true;
				((Component.ISceneStage)notice).Start();
				Input.Suppressed = false;
				Reply( "spring" );
				returning.StepFinishUpdate();
				check( DrnWhatsNew.SeenId == "spring" && DrnWhatsNew.Pending is null && Game.ActiveScene.WhatsNew is null
					&& GameManager.ChangesRequests == requests, "dismissing acknowledges the notice and replay neither reopens nor re-requests it" );
			}

			using ( var waitingForRoute = Join( 76561198000000084, true ) )
			{
				var requests = GameManager.ChangesRequests;
				var attempts = GameManager.ChangesAttempts;
				GameManager.ChangesTransportReady = false;
				waitingForRoute.StepFinishUpdate();
				RealTime.NowDouble += 2.5;
				waitingForRoute.StepFinishUpdate();
				check( GameManager.ChangesAttempts == attempts + 1 && GameManager.ChangesRequests == requests
					&& Game.ActiveScene.WhatsNew is null,
					"an unavailable notice route leaves the settled startup request unsent" );

				GameManager.ChangesTransportReady = true;
				waitingForRoute.StepFinishUpdate();
				check( GameManager.ChangesAttempts == attempts + 2 && GameManager.ChangesRequests == requests + 1,
					"startup dispatches once on the first quiet frame after the notice route becomes ready" );

				waitingForRoute.StepFinishUpdate();
				RealTime.NowDouble += 1;
				waitingForRoute.StepFinishUpdate();
				check( GameManager.ChangesAttempts == attempts + 2 && GameManager.ChangesRequests == requests + 1,
					"while awaiting a reply, further quiet frames do not dispatch again" );
			}

			const long noNoticeAccount = 76561198000000083;
			using ( var noNotice = Join( noNoticeAccount, false ) )
			{
				AskAfterSettling( noNotice );
				DrnWhatsNew.Receive( "", "", "", "" );
				check( Game.ActiveScene.Intro is not null && !DrnWhatsNew.SkipNext && DrnWhatsNew.Pending is null
					&& DrnWhatsNew.SeenId == "", "an empty fresh reply consumes suppression without marking a notice seen" );
				DrnIntro.YieldToMenu( Game.ActiveScene );
			}

			using ( var nextJoin = Join( noNoticeAccount, true ) )
			{
				DrnWhatsNew.BeginJoin( true );
				AskAfterSettling( nextJoin );
				Reply( "summer" );
				nextJoin.StepFinishUpdate();
				check( !DrnWhatsNew.SkipNext && Game.ActiveScene.WhatsNew is not null && Game.ActiveScene.Intro is null,
					"returning join clears stale suppression and shows a different notice after an empty fresh reply" );
				Game.ActiveScene.WhatsNew.CloseForCheck();
			}
		}
		finally
		{
			DrnIntro.YieldToMenu( Game.ActiveScene );
			Game.ActiveScene.WhatsNew?.CloseForCheck();
			DrnWhatsNew.BeginJoin( false );
			Game.ActiveScene = savedScene;
			Connection.Local = savedAccount;
			Player.Local = savedPlayer;
			Game.Cookies = savedCookies;
			RealTime.NowDouble = savedClock;
			DrnIntro.Seen = savedSeen;
			GameManager.ChangesRequests = savedCount;
			GameManager.ChangesAttempts = savedAttempts;
			GameManager.ChangesTransportReady = savedTransport;
			(Application.IsFocused, Application.IsEditor, Application.IsDedicatedServer,
				Game.IsOnMenu, Game.IsMainMenuVisible, LoadingScreen.IsVisible, SpawnMenuHost.IsOpen) = savedEnvironment;
			(InputFocus.Current, InputFocus.Next, Input.EscapePressed, Input.Suppressed, Input.ControllerAction) = savedInput;
		}
	}
}

internal static class LoadingScreen
{
	internal static bool IsVisible { get; set; }
}

public sealed partial class GameManager
{
	internal static int ChangesRequests { get; set; }
	internal static int ChangesAttempts { get; set; }
	internal static bool ChangesTransportReady { get; set; } = true;
	internal static bool RequestChangesNotice()
	{
		ChangesAttempts++;
		if ( !ChangesTransportReady ) return false;
		ChangesRequests++;
		return true;
	}
}

namespace DarkRPNext.Client
{
	public sealed partial class DrnWhatsNew : CityOverlay { internal void CloseForCheck() => Close(); }
}
