// U4-46: under 900 wide the workspace rail becomes a drawer; its routes stay reachable and focus is kept.
namespace DarkRPNext.Client;

public partial class DrnWorkspaceNav
{
	internal static void CheckDrawer( Action<bool, string> check )
	{
		var words = new Labels( "City", "Build", "Show", "Hide", "Back", "Close" );
		var rows = new[] { new Row( Area.City, "home", "Home", true ), new Row( Area.Build, "props", "Props", true ) };
		var sent = new List<Request>();
		var owner = new Panel();
		var current = true;
		DrnWorkspaceNav Mount( out Visit visit, float width, float scale = 1 )
		{
			InputFocus.Current = InputFocus.Next = null;
			var nav = owner.Add( new DrnWorkspaceNav() );
			visit = new Visit( owner, Area.City, rows, words, true, true, _ => current, ( _, r ) => sent.Add( r ) );
			nav.Model = visit;
			nav.Box.Rect = new( width, 100 );
			nav.ScaleFromScreen = scale;
			nav.Tick();
			return nav;
		}
		// The markup's refs: a toggle button and, once open, the route list.
		void Draw( DrnWorkspaceNav nav )
		{
			if ( nav.trigger == null ) nav.trigger = nav.Add( new Button() );
			nav.list = nav.expanded ? nav.Add( new Panel() ) : null;
		}

		var nav = Mount( out var visit, 899 );
		check( nav.compact, "899 wide is compact" );
		check( !Mount( out _, 900 ).compact, "900 wide is not" );
		check( Mount( out _, 1600, 0.5f ).compact, "the width is measured in interface units, so scale counts" );

		Draw( nav );
		check( !nav.CoversPage, "a closed drawer leaves the page reachable" );
		nav.Send( visit, nav.epoch, Intent.Open, visit.Rows[1] );
		check( sent.Count == 0, "a route can't be taken while the drawer is closed" );
		nav.Toggle( visit, nav.epoch ); Draw( nav );
		check( nav.expanded && nav.CoversPage, "the toggle opens the drawer over the page" );

		var route = nav.list.Add( new Button() );
		route.Box.Rect = new( 100, 40, 300 );
		nav.list.Box.Rect = new( 200, 200, 0 );
		route.Focus();
		nav.Tick();
		check( nav.list.ScrolledTo is { Top: 300 }, "a focused route below the fold is scrolled into view" );

		Application.FrameCount = 10;
		var opener = nav.trigger;
		check( nav.DismissDrawer( visit ), "Escape closes the drawer" );
		check( !nav.expanded && opener.Focused == 1, "and focus returns to the toggle" );
		check( nav.DismissDrawer( visit ), "the same Escape arriving twice in one frame is consumed, not passed on" );
		Application.FrameCount = 11;
		check( !nav.DismissDrawer( visit ), "with the drawer closed Escape is left for the menu" );

		nav.Toggle( visit, nav.epoch ); Draw( nav );
		var typed = new ButtonEvent { Button = "escape" };
		InputFocus.Current = new Panel();
		Application.FrameCount = 12;
		nav.OnButtonTyped( typed );
		check( nav.expanded && !typed.StopPropagation, "Escape typed outside the drawer is not taken" );
		nav.trigger.Focus();
		nav.OnButtonTyped( typed );
		check( !nav.expanded && typed.StopPropagation, "Escape typed on the toggle closes it" );

		nav.Toggle( visit, nav.epoch ); Draw( nav );
		nav.Send( visit, nav.epoch, Intent.Open, visit.Rows[1] );
		check( sent.Count == 1 && sent[0].Operation == Intent.Open && sent[0].Target.Id == "props", "an open drawer's route goes to the other area" );
		nav.Send( visit, nav.epoch, Intent.Open, visit.Rows[1] );
		check( sent.Count == 1, "a visit is spent after one request" );

		nav = Mount( out visit, 1200 );
		nav.Send( visit, nav.epoch, Intent.Open, visit.Rows[1] );
		check( sent.Count == 2, "on a wide screen the routes need no drawer" );

		nav = Mount( out visit, 1200 );
		nav.Send( visit, nav.epoch, Intent.Back, null );
		check( sent[^1].Operation == Intent.Back, "Back is reachable" );
		nav = Mount( out visit, 800 ); Draw( nav );
		nav.Send( visit, nav.epoch, Intent.Close, null );
		check( sent[^1].Operation == Intent.Close, "Close is reachable while compact" );

		nav = Mount( out visit, 800 ); Draw( nav );
		nav.Toggle( visit, nav.epoch ); Draw( nav );
		nav.trigger.Focus();
		var first = nav.list.Add( new Button() );
		nav.Box.Rect = new( 1200, 100 );
		nav.Tick();
		check( !nav.compact && !nav.expanded, "widening leaves drawer mode" );
		nav.Tick();
		check( first.Focused == 1, "and focus moves from the hidden toggle to the first route" );

		var before = sent.Count;
		current = false;
		nav.Send( visit, nav.epoch, Intent.Close, null );
		check( sent.Count == before && visit.Retired, "a visit its owner no longer allows sends nothing" );
		current = true;
	}
}
