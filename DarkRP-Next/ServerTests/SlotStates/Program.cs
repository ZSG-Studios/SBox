using System.Reflection;
using DarkRPNext;

// U2-31: empty, assigned, selected, equipped, unavailable, restricted, out of stock, pending, valid and invalid destination.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	Page.Run( Check );
	Sources.Run( Check );
	Console.WriteLine( $"SlotStates: {passed} checks passed" );
} );

internal static class Sources
{
	internal static void Run( Action<bool, string> check )
	{
		var rp = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single( x => x.Key == "Rp" ).Value;
		string Read( string file ) => File.ReadAllText( Path.Combine( rp, file ) ).Replace( "\r\n", "\n" );
		var page = Read( "Client/Interface/Loadouts/DrnInventoryPage.razor" );
		// The hotbar cell hands the tile exactly what Cell() below hands it.
		foreach ( var bound in new[] { @"Empty=@(key == """")", "Amount=@(stock?.Count ?? 0)", "Disabled=@pending", "Status=@HotbarStatus( index, key, gear )",
			"Equipped=@(gear == 'e')", "Selected=@IsSelected( cell )", "DropState=@HotbarDrop( cell )", "Tooltip=@HotbarTooltip( index, key, gear )", "var pending = IsPending( index );" } )
			check( page.Contains( bound ), $"the hotbar cell no longer passes: {bound}" );
		var sheet = Read( "Client/Interface/Theme/DrnThemeSheet.cs" ) + Read( "Client/Interface/Theme/DrnComponents.scss" );
		foreach ( var style in new[] { "&.empty .drn-item-box { border-style: dashed", ".drn-item.selected .drn-item-box { border-color", ".drn-item-status.equipped { background-color",
			".drn-item-status.warning { background-color", ".drn-item-status.blocked { background-color", "&.disabled { opacity", ".drn-item.drop-valid .drn-item-box { border-color",
			"&.drop-invalid { opacity" } )
			check( sheet.Contains( style ), $"a state has no look: {style}" );
	}
}

internal sealed partial class DrnItemTile
{
	internal State Status;
	internal bool Equipped, Selected, Empty, Disabled, Dragging, Ghost, Compact, Mini, Quiet;
	internal Drop DropState;
	internal Action Pressed = () => { };
	private readonly List<string> set = new();
	private void SetClass( string name, bool on ) { if ( on ) set.Add( name ); }

	/// <summary>Everything about the tile that shows a state: its classes, its top-right mark and the amount.</summary>
	internal string Look( int amount )
	{
		set.Clear();
		Classes();
		var mark = !Empty && Mark != State.None ? $"{Mark.ToString().ToLowerInvariant()}:{MarkIcon}" : "-";
		return $"{string.Join( ",", set.Where( c => c != "clickable" ).OrderBy( c => c, StringComparer.Ordinal ) )}|{mark}|{(!Empty && amount > 1 ? amount : 0)}";
	}
}

internal enum Zone { Item, Equip, Hotbar, Ground }
internal sealed record Cell( Zone Zone, string Id, int Index );
internal static class AddonMetadata { internal static bool ValidId( string id ) => id.Length > 0; }
internal static class DrnInventoryBrowser
{
	internal static readonly Dictionary<string, DrnInventoryRow> Rows = new();
	internal static DrnInventoryRow Find( string id ) => Rows.GetValueOrDefault( id );
}
internal static class DrnLoadout
{
	internal static bool Busy;
	internal static DrnShortcutStock.View?[] Views = [];
	internal static DrnShortcutStock.View? Stock( int slot ) => slot < Views.Length ? Views[slot] : null;
}

internal sealed partial class Page
{
	private Cell selected, dragging;
	private int carry = -1;
	private int pendingFirst = -1, pendingLast = -1;
	private bool IsSelected( Cell cell ) => selected == cell;
	private static string ForcedSlot( int index ) => null;
	private static string SlotTooltip( int index, string key ) => key == "" ? "Empty" : "Thing";
	private static DrnEquipmentSlotView SlotView( string id ) => null;
	private static string KeyOf( Cell source ) => source.Zone == Zone.Item && source.Id != "nokey" ? "i:" + source.Id : null;
	private static bool CanDropToGround( Cell source ) => false;
	private static bool WeaponSlot( string slot ) => false;

	/// <summary>Bar 1, cell <paramref name="index"/>, bound as the hotbar row binds it (checked in Sources).</summary>
	private (string Look, string Says) Draw( int index, string key, char gear = ' ' )
	{
		var cell = new Cell( Zone.Hotbar, null, index );
		var pending = IsPending( index );
		var tile = new DrnItemTile
		{
			Empty = key == "", Disabled = pending, Status = HotbarStatus( index, key, gear ), Equipped = gear == 'e',
			Selected = IsSelected( cell ), DropState = HotbarDrop( cell ),
		};
		return (tile.Look( DrnLoadout.Stock( index )?.Count ?? 0 ), HotbarTooltip( index, key, gear ));
	}

	internal static void Run( Action<bool, string> check )
	{
		var page = new Page();
		DrnInventoryRow Row( string id, DrnItemFlags flags = DrnItemFlags.None, int equipped = 0 ) =>
			new( id, 2, equipped, "Thing", "tool", DrnItemActions.Hotbar, "", flags, 10, "", "", "" );
		foreach ( var row in new[] { Row( "thing" ), Row( "banned", DrnItemFlags.Restricted ) } ) DrnInventoryBrowser.Rows[row.Id] = row;

		// The host's stock view of the layout, through the real projection and decoding.
		var cells = new string[DrnLayout.Size];
		Array.Fill( cells, "" );
		cells[1] = "i:thing"; cells[2] = "i:gone"; cells[3] = "i:unusable";
		var layout = DrnLayout.Decode( "1|0|" + string.Join( "|", cells ) );
		check( layout != null, "the test layout decodes" );
		var owned = new Dictionary<string, int> { ["thing"] = 3, ["unusable"] = 3 };
		DrnLoadout.Views = DrnShortcutStock.Decode( layout, DrnShortcutStock.Project( layout, owned, id => id != "unusable" ) );

		var empty = page.Draw( 0, "" );
		var assigned = page.Draw( 1, "i:thing" );
		check( empty == ("empty|-|0", "Empty"), $"empty: {empty}" );
		check( assigned == ("|-|3", "Thing"), $"assigned: {assigned}" );
		var outOfStock = page.Draw( 2, "i:gone" );
		check( outOfStock == ("|warning:priority_high|0", "Thing · Out of stock"), $"out of stock: {outOfStock}" );
		var unavailable = page.Draw( 3, "i:unusable" );
		check( unavailable == ("|warning:priority_high|3", "Thing · Quantity 3 · Unavailable"), $"unavailable: {unavailable}" );
		var gearGone = page.Draw( 4, "g:vest", '-' );
		check( gearGone == ("|warning:priority_high|0", "Thing · Shortcut unavailable"), $"unavailable gear: {gearGone}" );
		var restricted = page.Draw( 1, "i:banned" );
		check( restricted.Look.Contains( "blocked:block" ) && restricted.Says == "Thing · Restricted here", $"restricted item: {restricted}" );
		var restrictedGear = page.Draw( 4, "g:vest", 'r' );
		check( restrictedGear == ("|blocked:block|0", "Thing · Restricted here"), $"restricted gear: {restrictedGear}" );
		var equipped = page.Draw( 4, "g:vest", 'e' );
		check( equipped == ("equipped|equipped:check|0", "Thing · Equipped"), $"equipped: {equipped}" );

		page.selected = new Cell( Zone.Hotbar, null, 1 );
		var chosen = page.Draw( 1, "i:thing" );
		check( chosen.Look == "selected|-|3", $"selected: {chosen}" );
		page.selected = null;

		DrnLoadout.Busy = true;
		page.MarkPending( "assign", 1, 0 );
		var pending = page.Draw( 1, "i:thing" );
		check( pending == ("disabled|-|3", "Thing · Saving…"), $"pending: {pending}" );
		check( page.Draw( 2, "i:gone" ) == outOfStock, "only the touched cell is pending" );
		page.MarkPending( "swap", 3, 1 );
		check( page.IsPending( 1 ) && !page.IsPending( 2 ) && page.IsPending( 3 ), "a swap is pending on its two ends" );
		page.MarkPending( "reset", 0, 0 );
		check( page.IsPending( 0 ) && page.IsPending( 9 ) && !page.IsPending( 10 ), "clearing a bar is pending on that bar" );
		DrnLoadout.Busy = false;
		check( page.Draw( 1, "i:thing" ) == assigned, "the reply ends pending" );

		// Destinations while dragging.
		page.dragging = new Cell( Zone.Item, "thing", 0 );
		check( page.Draw( 0, "" ).Look == "drop-valid,empty|-|0", "a cell that would take the item is a valid destination" );
		page.dragging = new Cell( Zone.Item, "nokey", 0 );
		check( page.Draw( 0, "" ).Look == "drop-invalid,empty|-|0", "a cell that would refuse it is an invalid destination" );
		page.dragging = null;
		check( page.Draw( 0, "" ) == empty, "no drag, no destination look" );
		page.carry = 1;
		page.selected = new Cell( Zone.Hotbar, null, 5 );
		check( page.Draw( 5, "" ).Look == "drop-valid,empty,selected|-|0", "moving by keys marks the landing cell valid" );
		check( page.Draw( 1, "i:thing" ).Says == "Thing · Moving: pick a cell", "the carried cell says so" );
		page.carry = -1;
		page.selected = null;

		// Inventory grid and equipment slots use the same marks.
		check( RowStatus( Row( "x", DrnItemFlags.Restricted ) ) == DrnItemTile.State.Blocked, "a restricted item is blocked in the grid" );
		check( RowStatus( Row( "x", equipped: 1 ) ) == DrnItemTile.State.Equipped, "an equipped item is marked in the grid" );
		DrnEquipmentSlotView Slot( bool filled, bool banned ) => new( "armor", DrnSlotKind.Armor, true, filled ? Guid.NewGuid() : Guid.Empty, "vest", 100, 100, "Vest", banned );
		check( SlotStatus( Slot( false, true ) ) == DrnItemTile.State.None && SlotStatus( Slot( true, true ) ) == DrnItemTile.State.Blocked, "equipment: empty is quiet, restricted gear is blocked" );

		// No two states look and read the same.
		var all = new[] { empty, assigned, outOfStock, unavailable, restrictedGear, equipped, chosen, pending };
		check( all.Distinct().Count() == all.Length, "every state is told apart" );
	}
}
