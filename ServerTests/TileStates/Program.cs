using DarkRPNext;

var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }
	Page.Run( Check );
	Console.WriteLine( $"Tile state checks passed: {checks} checks." );
} );

internal static partial class Page
{
	internal static void Run( Action<bool, string> check )
	{
		DrnInventoryRow Row( DrnItemFlags flags = DrnItemFlags.None, int equipped = 0, DrnItemActions actions = DrnItemActions.None, string weapon = "" ) =>
			new( "drn.thing", 2, equipped, "Thing", "tool", actions, "", flags, 10, "", "", weapon );

		check( RowStatus( Row() ) == DrnItemTile.State.None, "a plain item has no mark" );
		check( RowStatus( Row( equipped: 1 ) ) == DrnItemTile.State.Equipped, "an equipped item is marked" );
		check( RowStatus( Row( DrnItemFlags.Protected, 1 ) ) == DrnItemTile.State.Locked, "player protection outranks equipped" );
		check( RowStatus( Row( DrnItemFlags.ServerProtected ) ) == DrnItemTile.State.Locked, "server protection is a lock" );
		check( RowStatus( Row( DrnItemFlags.Restricted | DrnItemFlags.Protected, 1 ) ) == DrnItemTile.State.Blocked, "can't use it here outranks everything" );
		check( RowStatus( Row( DrnItemFlags.Favorite | DrnItemFlags.Usable | DrnItemFlags.Delisted ) ) == DrnItemTile.State.None, "other flags add no mark" );

		DrnEquipmentSlotView Slot( int condition, int max, bool restricted = false, bool filled = true ) =>
			new( "armor", DrnSlotKind.Armor, true, filled ? Guid.NewGuid() : Guid.Empty, "drn.vest", condition, max, "Vest", restricted );

		check( SlotStatus( Slot( 0, 100, true, false ) ) == DrnItemTile.State.None, "an empty slot stays quiet" );
		check( SlotStatus( Slot( 100, 100 ) ) == DrnItemTile.State.None, "sound gear has no mark" );
		check( SlotStatus( Slot( 25, 100 ) ) == DrnItemTile.State.None, "a quarter is not yet a warning" );
		check( SlotStatus( Slot( 24, 100 ) ) == DrnItemTile.State.Warning, "under a quarter warns" );
		check( SlotStatus( Slot( 0, 0 ) ) == DrnItemTile.State.None, "gear without condition never warns" );
		check( SlotStatus( Slot( 1, 100, true ) ) == DrnItemTile.State.Blocked, "not for this job outranks wear" );

		check( ShortcutKey( null ) == null, "nothing selected has no hotbar key" );
		check( ShortcutKey( Row() ) == null, "an item that can't go on a hotbar has none" );
		check( ShortcutKey( Row( actions: DrnItemActions.Hotbar ) ) == "i:drn.thing", "a usable item" );
		check( ShortcutKey( Row( actions: DrnItemActions.Hotbar | DrnItemActions.Equip ) ) == "g:drn.thing", "equippable gear" );
		check( ShortcutKey( Row( weapon: "weapons/colt1911/colt1911.prefab" ) ) == "w:weapons/colt1911/colt1911.prefab", "a weapon item gives its weapon" );
		check( ShortcutKey( Row( weapon: "../x" ) ) == null, "a bad weapon path gives no key" );

		var cells = new string[DrnLayout.Size];
		Array.Fill( cells, "" );
		cells[0] = "i:a"; cells[9] = "i:b"; cells[2] = "i:c"; cells[DrnLayout.Width + 4] = "i:c";
		DrnLoadout.Layout = DrnLayout.Decode( "1|1|" + string.Join( "|", cells ) );
		check( DrnLoadout.Layout != null, "the test layout decodes" );
		check( HotbarMark( null ) == null && HotbarMark( "i:none" ) == null, "not on a bar: no digit" );
		check( HotbarMark( "i:a" ) == "1" && HotbarMark( "i:b" ) == "0", "the first and tenth keys" );
		check( HotbarMark( "i:c" ) == "5", "the active bar's key wins over an earlier bar's" );
	}
}

internal static class DrnItemTile { internal enum State { None, Equipped, Warning, Locked, Blocked } }
internal static class DrnLoadout { internal static DrnLayout Layout; }

