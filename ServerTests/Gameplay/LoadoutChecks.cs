using DarkRPNext;

// Regression coverage for the three-hotbar layout codec and the shortcut stock
// projection (Modules/Loadouts/Shared). Pure value code: no engine doubles needed.
internal static class LoadoutChecks
{
	static readonly Func<string, bool> Any = static _ => true;

	internal static void Run( Action<bool, string> check )
	{
		Codec( check );
		Edits( check );
		Stock( check );
	}

	static string Raw( int active, params (int Slot, string Id)[] filled )
	{
		var slots = Enumerable.Repeat( "", DrnLayout.Size ).ToArray();
		foreach ( var (slot, id) in filled ) slots[slot] = id;
		return $"1|{active}|" + string.Join( "|", slots );
	}

	static void Codec( Action<bool, string> check )
	{
		check( DrnLayout.Bars == 3 && DrnLayout.Width == 10 && DrnLayout.Size == 30, "layout is three bars of ten" );
		check( DrnLayout.Key( 0 ) == "Slot1" && DrnLayout.Key( 8 ) == "Slot9" && DrnLayout.Key( 9 ) == "Slot0"
			&& DrnLayout.Key( -1 ) == "" && DrnLayout.Key( 10 ) == "", "column keys map 1..9 then 0" );

		var empty = new DrnLayout();
		check( empty.Active == 0 && empty.Start == 0 && empty.Encode() == Raw( 0 ), "fresh layout encodes as empty bar 0" );
		check( empty[-1] == "" && empty[30] == "", "out-of-range index reads empty" );

		var raw = Raw( 2, (0, "w:pistol"), (9, "i:food.apple"), (10, "w:pistol"), (29, "t:tool/rope") );
		var decoded = DrnLayout.Decode( raw );
		check( decoded is not null && decoded.Active == 2 && decoded.Start == 20 && decoded.Encode() == raw,
			"encode/decode round trip keeps active bar and slots" );
		check( decoded[0] == "w:pistol" && decoded[9] == "i:food.apple" && decoded[10] == "w:pistol" && decoded[29] == "t:tool/rope",
			"same item may be bound on different bars" );

		foreach ( var (bad, why) in new[]
		{
			((string)null, "null"),
			("", "empty"),
			(Raw( 0 ).Replace( "1|", "2|" ), "unknown version"),
			(Raw( 3 ), "active bar 3"),
			(Raw( -1 ), "negative active bar"),
			(Raw( 0 ) + "|", "31 slots"),
			(Raw( 0 )[..^1], "29 slots"),
			(Raw( 0, (0, "w:a"), (5, "w:a") ), "duplicate inside one bar"),
			(Raw( 0, (0, "x:a") ), "unknown reference kind"),
			(Raw( 0, (0, "w:") ), "too-short reference"),
			(Raw( 0, (0, "w:a b") ), "space in reference"),
			(Raw( 0, (0, "i:../x") ), "path traversal"),
			(Raw( 0, (0, "w:" + new string( 'a', 127 )) ), "reference over 128"),
			("1|0|" + new string( '|', 4100 ), "oversized payload"),
		} )
			check( DrnLayout.Decode( bad ) is null, "decode rejects " + why );

		check( DrnLayout.ReferenceValid( "g:" + new string( 'a', 126 ) ) && DrnLayout.ReferenceValid( "i:food.apple" ),
			"reference bounds accept 128 and dotted ids" );
	}

	static void Edits( Action<bool, string> check )
	{
		var layout = new DrnLayout();

		var selected = layout.Edit( "select", 1, 0, "", Any );
		check( selected?.Active == 1 && layout.Active == 0, "select returns a new snapshot without mutating the old one" );
		check( layout.Edit( "select", 3, 0, "", Any ) is null && layout.Edit( "select", 1, 1, "", Any ) is null,
			"select rejects bar 3 and stray argument" );

		var assigned = layout.Edit( "assign", 3, 0, "w:pistol", Any );
		check( assigned?[3] == "w:pistol", "assign places a shortcut" );
		check( layout.Edit( "assign", 3, 0, "w:pistol", _ => false ) is null, "assign honours eligibility" );
		check( layout.Edit( "assign", 30, 0, "w:pistol", Any ) is null && layout.Edit( "assign", 3, 0, "bad", Any ) is null,
			"assign rejects bad slot and bad reference" );
		check( layout.Edit( "clear", 3, 0, "w:pistol", Any ) is null && layout.Edit( "assign", 3, 0, null, Any ) is null
			&& layout.Edit( "assign", 3, 0, "w:pistol", null ) is null, "only assign carries an id; nulls rejected" );

		var moved = assigned.Edit( "assign", 7, 0, "w:pistol", Any );
		check( moved?[3] == "" && moved[7] == "w:pistol", "reassign on same bar relocates instead of duplicating" );
		var otherBar = assigned.Edit( "assign", 13, 0, "w:pistol", Any );
		check( otherBar?[3] == "w:pistol" && otherBar[13] == "w:pistol", "assign on another bar keeps the first binding" );

		var two = DrnLayout.Decode( Raw( 0, (0, "w:a"), (1, "w:b"), (12, "w:c") ) );
		var swapped = two.Edit( "swap", 0, 1, "", Any );
		check( swapped?[0] == "w:b" && swapped[1] == "w:a", "swap inside one bar exchanges both keys" );
		var across = two.Edit( "swap", 0, 12, "", Any );
		check( across?[0] == "w:c" && across[12] == "w:a", "swap across bars exchanges both keys" );
		var intoEmpty = two.Edit( "swap", 1, 5, "", Any );
		check( intoEmpty?[1] == "" && intoEmpty[5] == "w:b", "swap into empty slot moves" );
		check( two.Edit( "swap", 5, 0, "", Any ) is null, "swap from an empty source is rejected" );
		check( two.Edit( "swap", 0, 1, "", id => id != "w:b" ) is null, "swap requires both occupied keys eligible" );
		var dupe = DrnLayout.Decode( Raw( 0, (0, "w:a"), (10, "w:a"), (11, "w:b") ) );
		var collapse = dupe.Edit( "swap", 11, 0, "", Any );
		check( collapse?[0] == "w:b" && collapse[10] == "" && collapse[11] == "w:a", "cross-bar swap never duplicates inside the receiving bar" );

		check( two.Edit( "clear", 0, 0, "", Any )?[0] == "", "clear empties one slot" );
		var reset = DrnLayout.Decode( Raw( 2, (0, "w:a"), (12, "w:c"), (25, "w:d") ) ).Edit( "reset", 1, 0, "", Any );
		check( reset?[0] == "w:a" && reset[12] == "" && reset[25] == "w:d" && reset.Active == 2, "reset clears only the named bar" );
		var all = DrnLayout.Decode( Raw( 2, (0, "w:a"), (25, "w:d") ) ).Edit( "reset-all", 0, 0, "", Any );
		check( all?.Encode() == Raw( 0 ), "reset-all clears every bar and returns to bar 0" );
		check( two.Edit( "reset-all", 1, 0, "", Any ) is null && two.Edit( "unknown", 0, 0, "", Any ) is null,
			"unknown op and malformed reset-all rejected" );

		var persisted = DrnLayout.Decode( Raw( 0, (0, "i:old.item"), (1, "w:a") ) );
		var survived = persisted.Edit( "assign", 2, 0, "w:b", id => id == "w:b" );
		check( survived?[0] == "i:old.item" && survived[2] == "w:b", "unrelated edit keeps saved-but-ineligible definitions" );
	}

	static void Stock( Action<bool, string> check )
	{
		var layout = DrnLayout.Decode( Raw( 0, (0, "i:food.apple"), (1, "w:pistol"), (2, "i:food.bread"), (12, "i:food.apple"), (5, "i:bad") ) );
		var owned = new Dictionary<string, int> { ["food.apple"] = 120, ["food.bread"] = 0, ["bad"] = 4 };
		var encoded = DrnShortcutStock.Project( layout, owned, id => id == "food.apple" );
		var fields = encoded.Split( '|' );
		check( fields.Length == DrnLayout.Size && fields[0] == "+120" && fields[12] == "+120" && fields[2] == "-0"
			&& fields[1] == "" && fields[5] == "", "projection covers item slots on every bar, skips weapons and invalid ids" );
		check( DrnShortcutStock.Project( DrnLayout.Decode( Raw( 0, (0, "i:food.cake") ) ), owned, Any ) == "-0" + new string( '|', DrnLayout.Size - 1 ),
			"unowned item projects as zero stock, never omitted" );
		check( DrnShortcutStock.Project( DrnLayout.Decode( Raw( 0, (1, "w:pistol") ) ), owned, Any ) == ""
			&& DrnShortcutStock.Project( null, owned, Any ) == "" && DrnShortcutStock.Project( layout, null, Any ) == ""
			&& DrnShortcutStock.Project( layout, owned, null ) == "", "no item shortcuts or null input projects nothing" );
		var negative = DrnShortcutStock.Project( DrnLayout.Decode( Raw( 0, (0, "i:food.apple") ) ), new Dictionary<string, int> { ["food.apple"] = -1 }, Any );
		check( negative == "", "negative count is never projected" );

		var view = DrnShortcutStock.Decode( layout, encoded );
		check( view.Length == DrnLayout.Size && view[0] == new DrnShortcutStock.View( 120, true ) && view[2] == new DrnShortcutStock.View( 0, false )
			&& view[1] is null, "decode round-trips projection" );
		check( view[0].Value.Badge == "99+" && view[0].Value.Hint == "Quantity 120" && view[2].Value.Badge == "0" && view[2].Value.Hint == "Out of stock",
			"badges and hints for plenty and empty" );
		var blocked = new DrnShortcutStock.View( 3, false );
		check( blocked.Badge == "!" && blocked.Hint == "Quantity 3 · Unavailable" && new DrnShortcutStock.View( 7, true ).Badge == "7",
			"badges for unavailable and small counts" );

		string Field( int slot, string value )
		{
			var f = new string[DrnLayout.Size];
			Array.Fill( f, "" );
			f[slot] = value;
			return string.Join( "|", f );
		}
		check( DrnShortcutStock.Decode( layout, "" ).Length == 0 && DrnShortcutStock.Decode( null, encoded ).Length == 0
			&& DrnShortcutStock.Decode( layout, encoded + "|" ).Length == 0, "decode rejects empty, null layout and wrong field count" );
		foreach ( var (value, slot, why) in new[]
		{
			("+0", 0, "usable zero"), ("+5", 1, "stock on a weapon slot"), ("5", 0, "missing sign"),
			("+05", 0, "non-canonical number"), ("--1", 0, "negative number"), ("+x", 0, "non-numeric"),
		} )
			check( DrnShortcutStock.Decode( layout, Field( slot, value ) ).Length == 0, "decode rejects " + why );
		check( DrnShortcutStock.Decode( layout, new string( '|', 400 ) ).Length == 0, "decode rejects oversized snapshot" );
		check( DrnShortcutStock.Decode( layout, Field( 0, "-3" ) )[0] == new DrnShortcutStock.View( 3, false ), "decode accepts unavailable count" );
	}
}
