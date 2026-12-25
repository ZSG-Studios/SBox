// U6-19: the Inventory key opens Inventory once per press and only from play; the page tells empty from unavailable.
using DarkRPNext.Client;
using Sandbox.UI;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var scene = new Scene();
	Connection.Local = new Connection();
	GameManager.Current = new GameManager();
	Player.Local = new Player { Scene = scene };
	Player.Local.Network.Owner = Connection.Local;
	var shortcut = new DrnMenuKeys { Scene = scene };

	bool Frame( bool press, bool hold )
	{
		Application.FrameCount++;
		Input.Suppressed = false;
		(DrnControls.Press, DrnControls.Hold) = (press, hold);
		return shortcut.TryInventoryShortcut();
	}
	bool Tap()
	{
		Frame( false, false );
		var opened = Frame( true, true );
		Frame( false, false );
		return opened;
	}

	Check( Tap() && DrnMenu.Opened == 1, "the Inventory key opens Inventory" );
	Frame( false, false );
	Check( Frame( true, true ) && Input.Suppressed, "and takes the press from everything else" );
	Check( !Frame( false, true ) && !Frame( false, true ) && DrnMenu.Opened == 2, "holding it opens nothing more" );
	Frame( false, false );
	Check( !Frame( false, false ) && DrnMenu.Opened == 2, "no key, nothing opens" );

	foreach ( var (name, on, off) in new (string, Action, Action)[]
	{
		("Off in Settings", () => DrnControls.Status = DrnControlState.Off, () => DrnControls.Status = DrnControlState.Ready),
		("a clashing key", () => DrnControls.Status = DrnControlState.Conflict, () => DrnControls.Status = DrnControlState.Ready),
		("a key being captured", () => DrnKeyCapture.HoldsKeys = true, () => DrnKeyCapture.HoldsKeys = false),
		("a controller", () => Input.UsingController = true, () => Input.UsingController = false),
		("a lost window focus", () => DrnFocus.Has = false, () => DrnFocus.Has = true),
		("a loading scene", () => scene.IsLoading = true, () => scene.IsLoading = false),
		("a visible mouse", () => Mouse.Active = true, () => Mouse.Active = false),
		("a pointer still held from a menu", () => shortcut.waitForUiPointerRelease = true, () => shortcut.waitForUiPointerRelease = false),
		("a focused text field", () => InputFocus.Current = new TextEntry(), () => InputFocus.Current = null),
		("chat", () => Input.Held.Add( "Chat" ), () => Input.Held.Clear()),
		("the held scoreboard", () => Input.Held.Add( "Score" ), () => Input.Held.Clear()),
		("the build menu", () => Input.Held.Add( "SpawnMenu" ), () => Input.Held.Clear()),
		("another DarkRP key held", () => DrnControls.OtherHeld = true, () => DrnControls.OtherHeld = false),
		("an open DarkRP screen", () => DrnGuideKeys.Free = false, () => DrnGuideKeys.Free = true),
		("a reply reader", () => scene.Components.Add( new PrivateReplies { CoversEditor = true } ), () => scene.Components.Clear()),
		("a language without the page", () => Game.Language.SelectedCode = "fr", () => Game.Language.SelectedCode = "en"),
		("no character in the world", () => Player.Local.Active = false, () => Player.Local.Active = true),
	} )
	{
		var before = DrnMenu.Opened;
		on();
		Check( !Tap() && DrnMenu.Opened == before, $"with {name} the key opens nothing" );
		off();
		Check( Tap() && DrnMenu.Opened == before + 1, $"after {name} it opens again" );
	}

	// A press that started while blocked does not open the page when the block ends.
	var count = DrnMenu.Opened;
	Frame( false, false );
	InputFocus.Current = new TextEntry();
	Frame( true, true );
	InputFocus.Current = null;
	Check( !Frame( false, true ) && DrnMenu.Opened == count, "a key held out of a text field opens nothing" );

	// The First steps introduction yields to the key even though it holds the mouse.
	Frame( false, false );
	CityOverlay.Open = new DrnIntro();
	Mouse.Active = true;
	Check( Frame( true, true ) && DrnMenu.Pages.SequenceEqual( new[] { "inventory" } ), "over the introduction the key opens Inventory" );
	CityOverlay.Open = null;
	Mouse.Active = false;

	// ---- Empty, filtered and unavailable reads on the page ----
	var page = new Page();
	object[] none = Array.Empty<object>(), one = { new object() };
	void Browser( bool available, bool busy, string status = "", string search = "", string category = "" )
	{
		(DrnInventoryBrowser.Available, DrnInventoryBrowser.Busy, DrnInventoryBrowser.Status) = (available, busy, status);
		(DrnInventoryBrowser.Query, DrnInventoryBrowser.Category) = (search, category);
		(page.query, page.category) = (search, category);
	}
	Browser( false, true );
	Check( page.PageState == DrnPage.Status.Loading && page.StateTitle == "Loading your items…" && page.StateDetail == null, "a pending read says it is loading" );
	Browser( false, false, "Inventory unavailable" );
	Check( page.PageState == DrnPage.Status.Error && page.StateTitle == "Items unavailable" && page.StateDetail == "Inventory unavailable",
		"a refused read is unavailable and gives the host's reason" );
	Browser( false, false );
	Check( page.PageState == DrnPage.Status.Error && page.StateDetail == "The server didn't answer.", "with no reason it says the server did not answer" );
	Browser( true, false );
	Check( page.PageState == DrnPage.Status.Ready && page.Empty( none, none ) == "Your inventory is empty", "an empty read is a ready page that says it is empty" );
	Check( page.Empty( one, none ) == null && page.Empty( none, one ) == null, "items or carried weapons show no empty message" );
	Browser( true, false, search: "xyz" );
	Check( page.Empty( none, none ) == "No matching items", "a search with no result is not called an empty inventory" );
	Browser( true, false, category: "Armor" );
	Check( page.Empty( none, none ) == "No matching items", "nor is an empty category" );
	Browser( true, false, category: DrnInventoryFilters.Favorites );
	Check( page.Empty( none, none ) == "No favorites yet", "the empty Favorites tab says so" );

	Console.WriteLine( $"InventoryAccess passed {checks} checks" );
} );
