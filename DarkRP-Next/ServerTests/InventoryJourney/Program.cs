// U5-27: filter to a stack, record its quantity, assign it on bar 1, move it to bar 2, clear it, quantity unchanged.
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var owner = Connection.Local = new Connection();
	var scene = new Scene();
	var player = Player.Local = new Player { Scene = scene };
	var bag = player.Bag = new PlayerInventory { Scene = scene, Player = player };
	player.Network.Owner = bag.Network.Owner = owner;
	var host = GameManager.Current = new GameManager { Scene = scene };
	var owned = new Dictionary<string, int> { ["food.apple"] = 7, ["food.bread"] = 3, ["junk.wire"] = 12 };
	host.Join( owner, new( owned ) );
	bool Same() => host.Owned.Count == owned.Count && owned.All( p => host.Owned.GetValueOrDefault( p.Key ) == p.Value );

	// Each step is a separate moment: both sides pace their requests.
	void Wait() => RealTime.NowDouble += 1;

	DrnLoadout.Tick( bag );
	Check( DrnLoadout.Ready, "the page opens on the host's layout" );

	// ---- Filter to a stack and record what is owned ----
	Wait();
	Check( DrnLoadout.Read( 0, "apple" ) && DrnLoadout.Ready && DrnLoadout.PageAvailable, "the filtered page arrives" );
	Check( DrnLoadout.Items.Length == 1 && DrnLoadout.Items[0].Id == "food.apple" && DrnLoadout.Count == 1, "the filter leaves only the apple stack" );
	var quantity = DrnLoadout.Items[0].Count;
	Check( quantity == 7, "its details give the owned quantity, 7" );
	DrnInventoryBrowser.Rows["food.apple"] = new( "food.apple", quantity, 0, "Apple", "Food",
		DrnItemActions.Use | DrnItemActions.Hotbar, "", DrnItemFlags.None, 0, "" );

	const string apple = "i:food.apple";
	const int from = 2, to = 10 + 4;
	var page = new Page();
	Cell Slot( int index ) => new( Zone.Hotbar, null, index );
	void Bars( int expectedAt, string when )
	{
		page.Refresh();
		for ( var i = 0; i < DrnLayout.Size; i++ )
			Check( DrnLoadout.Layout[i] == (i == expectedAt ? apple : ""), $"{when}: cell {i + 1} is {(i == expectedAt ? "the apple" : "empty")}" );
		Check( DrnLayoutStore.Raw == DrnLoadout.Layout.Encode(), $"{when}: the host saved the same layout" );
		if ( expectedAt >= 0 ) Check( DrnLoadout.Stock( expectedAt ) is { Count: 7, Usable: true }, $"{when}: the cell shows 7" );
		Check( Same() && host.Consumed == 0 && host.Toggled == 0 && bag.Switches == 0, $"{when}: nothing was used, equipped or removed" );
	}

	// ---- Select the item, then a cell on bar 1 ----
	Wait();
	page.Click( new Cell( Zone.Item, "food.apple" ) );
	Check( page.selected is { Zone: Zone.Item, Id: "food.apple" }, "the stack is selected" );
	page.Click( Slot( from ) );
	Check( page.selected == null && page.Notice == "", "the click assigns it" );
	Bars( from, "after assigning on bar 1" );

	// ---- Move it to an empty cell on bar 2: two clicks ----
	Wait();
	page.Click( Slot( from ) );
	page.Click( Slot( to ) );
	Bars( to, "after moving to bar 2 by clicks" );

	// ---- And back and across again with the hotbar keys ----
	Wait();
	page.Click( Slot( to ) );
	Check( page.Keys( swap: true ), "the pick-up key takes the shortcut" );
	for ( var i = 0; i < to - from; i++ ) page.Keys( left: true );
	Check( page.selected.Index == from && page.Keys( pick: true ), "the put-down key drops it on bar 1" );
	Bars( from, "after moving back by keys" );
	Wait();
	page.Click( Slot( from ) );
	if ( page.selected == null ) page.Click( Slot( from ) );
	page.Keys( swap: true );
	for ( var i = 0; i < to - from; i++ ) page.Keys( right: true );
	page.Keys( pick: true );
	Bars( to, "after moving to bar 2 by keys" );

	// ---- A move already cleared the old cell; clearing the new one leaves the item ----
	Wait();
	page.selected = null;
	page.Click( Slot( to ) );
	var requests = host.Requests;
	Check( page.Keys( clear: true ) && host.Requests == requests + 1, "the clear key sends one request" );
	Bars( -1, "after clearing" );

	// ---- A layout changed elsewhere refuses the edit and still costs nothing ----
	Wait();
	DrnLayoutStore.Revision++;
	page.selected = null;
	page.Click( new Cell( Zone.Item, "food.apple" ) );
	page.Click( Slot( from ) );
	Bars( -1, "after a refused assign" );

	Wait();
	Check( DrnLoadout.Read( 0, "apple" ) && DrnLoadout.Items.Single().Count == quantity, "read again, the stack still holds 7" );
	Console.WriteLine( $"InventoryJourney passed {checks} checks" );
} );
