// U4-35 startup menu and failure recovery: DrnStartupHost, DrnStartupMenu and the view's actions.
using System.Reflection;
using DarkRPNext;
using DarkRPNext.Client;

internal static class StartupChecks
{
	internal static void Run( Action<bool, string> check )
	{
		Game.IsOnMenu = true; Networking.IsConnecting = false; Networking.IsActive = false; LoadingScreen.IsVisible = false;
		Game.Overlay.Open = false; Game.Overlay.Shown.Clear(); InputFocus.Current = InputFocus.Next = null;

		var host = new DrnStartupHost();
		var menu = new DrnStartupMenu { GameObject = host.GameObject, Panel = new() };
		host.GameObject.All.Add( menu );
		void Frame() { host.Update(); typeof( DrnStartupMenu ).GetMethod( "OnUpdate", BindingFlags.Instance | BindingFlags.NonPublic ).Invoke( menu, null ); }
		DrnStartupView View() => menu.Panel.Children.OfType<DrnStartupView>().SingleOrDefault();
		DrnStartupView Shown() { Frame(); var v = View(); v.Render(); InputFocus.Current = null; return v; }

		var view = Shown();
		check( view != null && view.NoticeText == null, "the menu scene shows the startup view, with no failure notice" );
		view.Tick();
		check( InputFocus.Current == view.Button( 0 ), "Browse servers gets the first focus" );
		view.Click( 0 );
		check( Game.Overlay.Shown.Single() == "servers:" + Game.Ident && view.Retired, "Browse servers opens the list for this game once" );
		view.Click( 0 );
		check( Game.Overlay.Shown.Count == 1, "a retired view cannot browse again" );

		view = Shown(); view.Click( 4 );
		view = Shown(); view.Click( 5 );
		check( string.Join( ",", Game.Overlay.Shown.Skip( 1 ) ) == "settings,controls", "Settings and Controls open the engine's screens" );

		view = Shown(); view.Click( 1 ); view.Render();
		check( view.ShowingGuide && !view.Retired && view.Button( 0 ) == null, "Getting started shows the guide in place" );
		view.Tick();
		check( InputFocus.Current == view.Button( 3 ), "the guide focuses Back" );
		var esc = new ButtonEvent( "escape" ); view.OnButtonTyped( esc ); view.Render();
		check( esc.StopPropagation && !view.ShowingGuide, "Escape returns from the guide" );
		view.Tick();
		check( InputFocus.Current == view.Button( 1 ), "focus returns to Getting started" );
		view.StaleClick( 0 );
		check( !view.Retired, "a click from an earlier render is ignored" );
		InputFocus.Current = view.Button( 0 );
		view.OnButtonTyped( new ButtonEvent( "down" ) );
		check( InputFocus.Current == view.Button( 1 ), "Down moves to the next button" );
		view.OnButtonTyped( new ButtonEvent( "up" ) ); view.OnButtonTyped( new ButtonEvent( "up" ) );
		check( InputFocus.Current == view.Button( 5 ), "Up wraps to the last button" );

		var shownBefore = Game.Overlay.Shown.Count;
		Game.Overlay.Open = true; view.Click( 0 );
		check( Game.Overlay.Shown.Count == shownBefore, "nothing opens while the engine overlay is up" );
		Game.Overlay.Open = false;

		DrnControls.Bound[DrnControl.City] = new( "N", false );
		DrnControls.Bound[DrnControl.SpawnMenu] = new( "Q", true );
		check( DrnStartupView.Guide.Any( g => g == ("N", "City menu") ) && DrnStartupView.Guide.Any( g => g == ("Off", "Build") ), "the guide shows the player's own keys" );
		DrnControls.Bound.Clear();

		view = View(); view.Box.RectInner = default;
		menu.Panel.Box.RectInner = new() { Width = 720, Height = 540 }; view.Render(); view.Tick();
		check( view.Compact && view.Short, "720x540 uses the compact short layout" );
		menu.Panel.Box.RectInner = new() { Width = 1920, Height = 1080 }; view.Tick();
		check( !view.Compact && !view.Short, "1920x1080 uses the wide layout" );

		// A join that ends back on the menu says so; a cancelled one does not.
		void Join( bool cancel, bool succeed )
		{
			Networking.IsConnecting = true; Frame(); Frame();
			if ( cancel ) menu.Panel.Children.OfType<DrnJoiningView>().Single().Click();
			Networking.IsConnecting = false; Networking.IsActive = succeed; Frame();
		}
		Join( cancel: true, succeed: false );
		view = View(); view.Render();
		check( view != null && view.NoticeText == null && !menu.Panel.Children.OfType<DrnJoiningView>().Any(), "after Cancel the menu returns with no failure notice" );
		Join( cancel: false, succeed: false );
		view = View(); view.Render();
		check( view.NoticeText != null && view.NoticeText.StartsWith( "Couldn't join the city" ) && view.Button( 0 ) != null, "a failed join shows the notice and Browse again" );
		Join( cancel: false, succeed: true );
		check( View() == null, "a successful join takes the startup view away" );
		Networking.IsActive = false;
		Game.IsOnMenu = false; Frame();
		check( View() == null, "outside the menu nothing is shown" );
		Game.IsOnMenu = true; Frame(); host.Disable();
		check( View() == null, "disabling the launcher removes the view" );
	}
}
