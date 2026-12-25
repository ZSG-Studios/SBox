// U4-38 introduction: the cards, paging, finishing, Replay and the player's own keys.
using DarkRPNext.Client;

internal static class IntroChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var local = new Connection();
		Connection.Local = local;
		Player.Local = new() { Network = new() { Owner = local } };
		Game.Cookies.Values.Clear();
		DrnIntro Open() { CityOverlay.Active = null; DrnIntro.Show(); return (DrnIntro)CityOverlay.Active; }

		var text = string.Join( " ", DrnIntro.Cards.SelectMany( c => c.Rows.Select( r => $"{c.Title} {c.Lead} {r.Action} {r.Fallback} {r.Text}" ) ) );
		foreach ( var topic in new[] { "Move", "City", "F4", "SpawnMenu", "InspectMenu", "Inventory", "HotbarSlot1", "HotbarSelect1", "Jobs", "Property", "Rules", "Help" } )
			check( text.Contains( topic ), "a card covers " + topic );
		check( DrnIntro.Cards.Length == 5 && !DrnIntro.Seen, "five cards, unseen at first" );

		var intro = Open();
		intro.Step( -1 );
		check( intro.PageIndex == 0, "Back stops at the first card" );
		for ( var i = 1; i < 5; i++ ) { intro.Next(); check( intro.PageIndex == i && !DrnIntro.Seen, "Next reaches card " + (i + 1) ); }
		intro.Step( -1 ); intro.Next();
		intro.Next();
		check( intro.Closed && DrnIntro.Seen, "Start playing closes and marks it seen" );

		Game.Cookies.Values.Clear();
		intro = Open();
		check( intro.Escape() && intro.Closed && DrnIntro.Seen, "Escape counts as finishing" );

		Game.Cookies.Values.Clear();
		intro = Open(); intro.Interactive = false; intro.Next(); intro.Step( 1 ); intro.Escape();
		check( intro.PageIndex == 0 && !intro.Closed && !DrnIntro.Seen, "a covered introduction takes no input" );

		var other = new CityOverlay(); CityOverlay.Active = other;
		check( !DrnIntro.Show() && CityOverlay.Active == other, "the first showing never replaces another panel" );
		check( DrnIntro.Replay() && CityOverlay.Active is DrnIntro && other.Closed, "Replay from Help replaces the open panel" );

		intro = Open(); DrnMenu.Toggles = 0; DrnMenuKeys.CityPressed = false;
		check( !intro.Shortcut() && !intro.Closed, "no key, no change" );
		DrnMenuKeys.CityPressed = true;
		check( intro.Shortcut() && intro.Closed && DrnMenu.Toggles == 1 && DrnIntro.Seen, "the menu key finishes it and opens the menu" );
		DrnMenuKeys.CityPressed = false;

		intro = Open(); DrnIntro.YieldToMenu( Game.ActiveScene );
		check( intro.Closed && CityOverlay.Active == null, "opening a menu page closes it" );

		DrnControls.Bound[DrnControl.City] = new( "n", false );
		DrnControls.Bound[DrnControl.Undo] = new( "z", true );
		check( DrnIntro.KeyText( "drn:City", "M" ) == "N" && DrnIntro.KeyText( "drn:Undo", "Z" ) == "Off", "rows show the player's binding or Off" );
		check( DrnIntro.KeyText( "drn:MoveForward,MoveLeft", "W A" ) == "MOVEFORWARD MOVELEFT" && DrnIntro.KeyText( "drn:HotbarSlot1-HotbarSlot10", "1 – 0" ).Contains( " – " ), "lists and ranges" );
		check( DrnIntro.KeyText( "drn:NotAKey", "?" ) == "?" && DrnIntro.KeyText( null, "Mouse" ) == "Mouse", "unknown actions fall back" );
		DrnControls.Bound.Clear();

		Connection.Local = null; CityOverlay.Active = null;
		check( !DrnIntro.Show(), "no introduction without a joined player" );
	}
}
