// U6-42 joining and recovery: DrnJoinPresentation, DrnJoinVisit and the joining view's Cancel.
using DarkRPNext.Client;

internal static class JoinChecks
{
	internal static void Run( Action<bool, string> check )
	{
		Panel Begin( out DrnJoinPresentation join, out Func<bool> owned, Action<bool> setOwned = null )
		{
			Game.IsOnMenu = true; Networking.IsConnecting = true; Networking.IsActive = false; Networking.Disconnects = 0;
			LoadingScreen.IsVisible = false; LoadingScreen.Media = null; LoadingScreen.Package = null;
			var root = new Panel();
			owned = () => true;
			join = DrnJoinPresentation.TryBegin( root, () => true, true );
			return root;
		}
		DrnJoiningView View( Panel root ) => root.Children.OfType<DrnJoiningView>().SingleOrDefault();

		var root = Begin( out var join, out _ );
		var view = View( root );
		check( join != null && view != null && view.Style.PointerEvents == PointerEvents.None, "a join shows our view, click-through" );
		check( view.StageText == "Connecting to server" && view.Progress < 0, "no made-up percentage before the engine reports one" );
		Networking.Disconnects = 0;
		view.Click(); view.Click();
		check( Networking.Disconnects == 1 && DrnJoinPresentation.Cancelled, "Cancel disconnects once, repeated clicks add nothing" );
		check( !join.Refresh( root ) && View( root ) == null, "a cancelled attempt removes its view" );

		root = Begin( out join, out _ );
		var old = View( root );
		var next = DrnJoinPresentation.TryBegin( new Panel(), () => true, true );
		Networking.Disconnects = 0;
		old.Click();
		check( next != null && Networking.Disconnects == 0 && !join.Refresh( root ), "a replaced attempt's Cancel does nothing" );
		next.Dispose();

		root = Begin( out join, out _ );
		view = View( root );
		LoadingScreen.IsVisible = true;
		LoadingScreen.Package = new() { FullIdent = Game.Ident };
		Networking.Disconnects = 0;
		view.Click();
		check( Networking.Disconnects == 0, "Cancel is ignored once the engine's loader has taken over" );
		check( join.Refresh( root ) && View( root ) == null && LoadingScreen.Media == "/ui/drn/downtown-arrival.png", "our view leaves and our skyline is shown on the engine loader" );
		LoadingScreen.IsVisible = false;
		check( !join.Refresh( root ) && View( root ) == null && LoadingScreen.Media == null, "after the loader the view does not come back and the media is restored" );

		root = Begin( out join, out _ );
		LoadingScreen.IsVisible = true;
		LoadingScreen.Package = new() { FullIdent = "other.game" };
		join.Refresh( root );
		check( LoadingScreen.Media == null, "another package's loader media is left alone" );
		join.Dispose();

		root = Begin( out join, out _ );
		var replacement = new Panel();
		check( join.Refresh( replacement ) && View( root ) == null && View( replacement ) != null, "a replaced menu root moves the view" );
		join.Dispose();

		var owns = true;
		root = new Panel();
		LoadingScreen.IsVisible = false; Networking.IsConnecting = true;
		join = DrnJoinPresentation.TryBegin( root, () => owns, true );
		view = View( root );
		owns = false; Networking.Disconnects = 0;
		view.Click();
		check( Networking.Disconnects == 0 && !join.Refresh( root ) && View( root ) == null, "a launcher that no longer owns the attempt cannot be cancelled by it" );
		Networking.IsConnecting = false;
		check( DrnJoinPresentation.TryBegin( new Panel(), () => true, true ) == null, "no view when nothing is connecting" );
	}
}
