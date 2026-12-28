using DarkRPNext.Client;
using K = DarkRPNext.Client.DrnNotifyKind;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var q = new DrnNotifyQueue();
	Check( !q.Add( K.Info, "  ", null, null, null, 0, 0 ) && q.Cards.Count == 0, "nothing to say adds nothing" );
	Check( q.Add( K.Success, "Saved", null, null, null, 0, 0 ) && q.Cards[0].Icon == "check_circle" && q.Cards[0].Until == 4, "kind gives icon and time" );
	q.Add( K.Success, "Saved", null, null, null, 0, 1 );
	Check( q.Cards.Count == 1 && q.Cards[0].Count == 2 && q.Cards[0].Until == 5, "a repeat merges, counts and restarts" );
	var id = q.Cards[0].Id;
	q.Add( K.Info, "Waiting", null, "job", null, 0, 1 );
	q.Add( K.Success, "Hired", "as a cook", "job", null, 0, 2 );
	Check( q.Cards.Count == 2 && q.Cards[1].Title == "Hired" && q.Cards[1].Count == 1, "a key replaces what it said before" );
	Check( q.Cards[0].Id == id && q.Cards[1].Id != id, "ids stay with their card" );

	q.Expire( 5 );
	Check( q.Cards.Count == 1, "an old card leaves" );
	q.Dismiss( "job" );
	Check( q.Cards.Count == 0, "dismiss by key" );

	q = new DrnNotifyQueue();
	for ( var i = 0; i < DrnNotifyQueue.Burst; i++ ) q.Add( K.Info, "n" + i, null, null, null, 0, 0 );
	Check( q.Cards.Count == DrnNotifyQueue.Visible && q.Cards[^1].Title == "n4", "only the newest few show" );
	Check( !q.Add( K.Info, "flood", null, null, null, 0, 1 ), "a burst of chatter is held back" );
	Check( q.Add( K.Error, "bad", null, null, null, 0, 1 ) && q.Add( K.Money, "+$5", null, null, null, 0, 1 ), "errors and money never are" );
	Check( q.Add( K.Info, "later", null, null, null, 0, DrnNotifyQueue.BurstSeconds ), "and chatter returns" );

	q = new DrnNotifyQueue();
	q.Add( K.Info, "Downloading", null, "dl", "downloading", -1, 0 );
	q.Expire( 1e9 );
	Check( q.Cards.Count == 1 && q.Cards[0].Seconds == 0, "a held card stays until dismissed" );
	var before = q.Revision;
	q.Dismiss( "none" );
	Check( q.Revision == before, "nothing changed, no rebuild" );
	q.Add( K.Warning, new string( 'x', 500 ), null, null, null, 99, 0 );
	Check( q.Cards[^1].Title.Length == DrnNotifyQueue.TitleChars && q.Cards[^1].Seconds == 15, "length and time are capped" );
	q.Add( K.Warning, $"Poll closed (3/4). {new string( 'w', 70 )} {new string( 'v', 80 )} — Yes", null, "poll", null, 0, 40 );
	Check( q.Cards[^1].Title.Length <= DrnNotifyQueue.TitleChars && q.Cards[^1].Detail.EndsWith( "— Yes" ), "a long line keeps its outcome in the detail" );

	Check( DrnNotifyQueue.Wanted( null, false, "important", "on" ) && !DrnNotifyQueue.Wanted( null, true, "important", "on" )
		&& DrnNotifyQueue.Wanted( null, true, "all", "off" ), "important only leaves chatter out" );
	Check( !DrnNotifyQueue.Wanted( DrnNotifyQueue.ReplyKey, false, "all", "off" ) && DrnNotifyQueue.Wanted( DrnNotifyQueue.ReplyKey, false, "important", "on" ),
		"the reply alert follows its own switch" );

	// Over an open menu: the free spot nearest the bottom right corner, at every window shape and interface scale.
	foreach ( var (w, h) in new[] { (1440f, 1080f), (1728f, 1080f), (1920f, 1080f), (2560f, 1080f), (3840f, 1080f), (1108f, 831f), (1477f, 831f), (1600f, 1200f), (4267f, 1200f) } )
	{
		var at = $" at {w:0}x{h:0}";
		var spot = new DrnNotifySpot();
		bool Hits( DrnNotifySpot.Place p, float cw, float ch, (float L, float T, float R, float B) box ) =>
			w - p.Right - cw < box.R && w - p.Right > box.L && h - p.Bottom - ch < box.B && h - p.Bottom > box.T;
		spot.Begin( w, h );
		var free = spot.Find( 312, 120 );
		Check( free is { Right: DrnNotifySpot.Edge, Bottom: DrnNotifySpot.Edge, Clear: true }, "an empty corner is used" + at );

		// A button in the corner: the cards go round it, still on the window.
		var buy = (L: w - 316f, T: h - 61f, R: w - 16f, B: h - 16f);
		spot.Begin( w, h );
		spot.Add( DrnNotifySpot.Mark.Fixed, buy.L, buy.T, buy.R, buy.B );
		var over = spot.Find( 312, 120 );
		Check( over.Clear && !Hits( over, 312, 120, buy ) && over.Right >= 16 && over.Bottom >= 16 && w - over.Right - 312 >= 16 && h - over.Bottom - 120 >= 16, "a bottom button stays free" + at );

		// The Q menu: tiles in the middle, tool settings on the right, and a free lower left column only a narrow card fits.
		spot.Begin( w, h );
		spot.Add( DrnNotifySpot.Mark.Scrolling, 268, 60, w * 0.75f, h );
		spot.Add( DrnNotifySpot.Mark.Fixed, w * 0.75f, 0, w, h );
		spot.Add( DrnNotifySpot.Mark.Fixed, 20, 8, 248, 546 );
		var wide = spot.Find( 312, 120 );
		var slim = spot.Find( 220, 170 );
		Check( !wide.Clear && wide.Fixed == 0 && slim.Clear && slim.Beats( wide ) && w - slim.Right <= 268, "a narrow card takes the free column" + at );
		Check( !wide.Beats( wide ), "an equal place is no reason to move" + at );

		// Nothing free: scrolling tiles are covered before a fixed button, and the card stays on the window.
		spot.Begin( w, h );
		spot.Add( DrnNotifySpot.Mark.Scrolling, 0, 0, w, h );
		spot.Add( DrnNotifySpot.Mark.Fixed, w / 2, 0, w, h );
		Check( spot.Find( 312, 120 ) is { Fixed: 0 } full && w - full.Right - 312 >= 0, "a fixed button is the last thing covered" + at );
		Check( free.Beats( spot.At( w, 16, 312, 120 ) ), "a place left outside a smaller window is given up" + at );

		// Pushed to the left by a page still filling in: free there, but the corner is free again and wins. A few cells do not.
		spot.Begin( w, h );
		var astray = spot.At( w - 312 - 16, 16, 312, 120 );
		Check( astray.Clear && free.Nearer( astray ) && !astray.Nearer( free ) && !free.Nearer( spot.At( 40, 16, 312, 120 ) ), "a stranded card goes back to the corner" + at );
	}

	Console.WriteLine( $"Notify passed {checks} checks." );
} );
