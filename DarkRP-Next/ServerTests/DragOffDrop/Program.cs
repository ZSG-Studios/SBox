// D-12: only a droppable item tile released off the page reaches the drop request. Real dragging is not covered.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	var page = new Page();
	DrnInventoryRow Row( string id, int quantity = 1, int equipped = 0, DrnItemActions actions = DrnItemActions.Discard, DrnItemFlags flags = 0 )
	{
		var row = new DrnInventoryRow( id, quantity, equipped, actions, flags );
		DrnInventoryBrowser.Rows[id] = row;
		return row;
	}
	Row( "bread", 3 );
	Row( "badge", actions: 0 );
	Row( "locked", flags: DrnItemFlags.Protected );
	Row( "issued", flags: DrnItemFlags.ServerProtected );
	Row( "worn", 1, 1 );

	string Drag( Zone zone, string id, Cell target = null, bool offPage = true, bool overItems = false, bool overHotbar = false )
	{
		page.Did = "";
		page.mouse = offPage ? Page.Off : overItems ? Page.OnItems : overHotbar ? Page.OnHotbar : Page.Elsewhere;
		page.Release( new Cell( zone, id ), target );
		return page.Did;
	}

	Check( Drag( Zone.Item, "bread" ) == "drop:bread", "an item released off the page drops" );
	Check( Drag( Zone.Item, "bread", offPage: false ) == "", "released on the page, on nothing: nothing happens" );
	Check( Drag( Zone.Item, "bread", new Cell( Zone.Item, "badge" ) ) == "", "released on another tile: no drop" );
	Check( Drag( Zone.Item, "badge" ) == "", "no Discard action: no drop" );
	Check( Drag( Zone.Item, "locked" ) == "", "the player's lock holds" );
	Check( Drag( Zone.Item, "issued" ) == "", "a server-locked item holds" );
	Check( Drag( Zone.Item, "worn" ) == "", "every unit equipped: no drop" );
	Check( Drag( Zone.Item, "gone" ) == "", "a row that left the inventory: no drop" );
	Check( Drag( Zone.Hotbar, "bread" ) == "clear", "a hotbar shortcut dragged off is cleared, never dropped" );
	Check( Drag( Zone.Hotbar, "bread", offPage: false, overHotbar: true ) == "", "a shortcut released on the hotbars stays" );
	Check( Drag( Zone.Equip, "bread" ) == "", "an equipment slot released off the page does not drop" );
	Check( Drag( Zone.Equip, "bread", offPage: false, overItems: true ) == "unequip:bread", "an equipment slot onto the grid comes off" );
	Check( DrnItemDrops.Most( Row( "ammo", 500, 2 ) ) == GameManager.ItemDropMaxQuantity, "a big stack drops at most the request limit" );
	Check( DrnItemDrops.Most( Row( "vest", 3, 1 ) ) == 2, "equipped units stay behind" );

	Console.WriteLine( $"DragOffDrop: {passed} checks passed" );
} );

public enum Zone { Item, Equip, Hotbar }
public sealed record Cell( Zone Zone, string Id ) { public int Index => 0; }
[Flags] public enum DrnItemActions { Discard = 1 }
[Flags] public enum DrnItemFlags { Protected = 1, ServerProtected = 2 }
public sealed record DrnInventoryRow( string Id, int Quantity, int Equipped, DrnItemActions Actions, DrnItemFlags Flags );
public static class GameManager { public const int ItemDropMaxQuantity = 100; }
public static class DrnInventoryBrowser
{
	public static Dictionary<string, DrnInventoryRow> Rows = new();
	public static DrnInventoryRow Find( string id ) => Rows.GetValueOrDefault( id );
}

public sealed partial class Page
{
	public const int Off = 0, OnItems = 1, OnHotbar = 2, Elsewhere = 3;
	public int mouse;
	public string Did;
	private const int itemsZone = OnItems, hotbarZone = OnHotbar;
	private Holder Box => new();
	private bool Inside( int zone, int at ) => zone == at;
	private void Unequip( string id ) => Did = "unequip:" + id;
	private void SendLayout( string op, int index ) => Did = op;
	private void DropToGround( Cell cell ) => Did = "drop:" + cell.Id;
	private struct Holder { public Area Rect => new(); }
	private struct Area { public bool IsInside( int at ) => at != Off; }
}
