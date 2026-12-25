using System.Text.RegularExpressions;
using DarkRPNext;
using DarkRPNext.Client;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	// ---- Theme tokens (U1-26, these screens) ----
	// Token definitions ($name: value;) and DrnHudColors.cs are where a raw value belongs.
	IEnumerable<string> Raw( string text, bool sheet )
	{
		text = Regex.Replace( text, @"/\*.*?\*/", "", RegexOptions.Singleline );
		text = Regex.Replace( text, @"(?<!:)//[^\n]*", "" );
		var pattern = sheet ? @"(?<![\w$-])\d*\.?\d+px\b|#[0-9a-fA-F]{6}\b|rgba?\(\s*\d|:\s*(white|black)\s*;"
			: @"""#[0-9a-fA-F]{6}(?![0-9a-fA-F])""|new Color\(\s*\d|Color\.(White|Black|Red|Yellow)\b|(?<![\w{}-])\d+px\b";
		return text.Split( '\n' ).Select( l => l.Trim() ).Where( l => !(sheet && l.StartsWith( '$' )) && Regex.IsMatch( l, pattern ) );
	}
	Check( Raw( ".a { width: 12px; }", true ).Any() && Raw( ".a { color: white; }", true ).Any()
		&& Raw( "var c = new Color( 1f, 0f, 0f );", false ).Any() && !Raw( "$a: 12px;", true ).Any(), "the raw value rule" );

	var files = Directory.GetFiles( Path.Combine( AppContext.BaseDirectory, "ui" ) );
	Check( files.Count( f => f.EndsWith( ".scss" ) ) >= 30, "the stylesheets were copied" );
	foreach ( var path in files )
	{
		var name = Path.GetFileName( path );
		// Named colour definitions, and the palette's black-or-white ink comparison.
		if ( name is "DrnHudColors.cs" ) continue;
		var sheet = name.EndsWith( ".scss" );
		// The pre-join screen overlaps the window edge by 1.5 real pixels to hide a scaling seam; not a theme size.
		var raw = Raw( File.ReadAllText( path ), sheet ).Where( l => !l.Contains( "DrnTheme.Ink(" ) && !(name == "DrnPreJoinLook.cs" && l.Contains( "+ 1.5px" )) ).ToList();
		Check( raw.Count == 0, $"{name} has no raw px or colour: {string.Join( " | ", raw )}" );
	}

	// ---- Hotbar shortcuts (U1-37, U2-26, U2-27, U6-23): the real block from DrnHudMount.Weapons.cs ----
	var probe = new Probe();
	BaseCombatWeapon Give( int column, BaseCombatWeapon weapon )
	{
		weapon.Inventory = probe.inventory;
		probe.inventory.Weapons.Add( weapon );
		probe.sources[column] = weapon;
		DrnLoadout.Layout.Slots[column] = $"w:{column}";
		return weapon;
	}
	var gun = Give( 0, new BaseCombatWeapon() );
	var rifle = Give( 1, new BaseCombatWeapon() );
	var tool = Give( 2, new Toolgun() );
	BaseCombatWeapon Held() => probe.inventory.ActiveWeapon;
	void Reset( BaseCombatWeapon weapon ) { probe.inventory.ActiveWeapon = weapon; DrnLoadout.Sent.Clear(); probe.Frame(); }

	Reset( gun );
	probe.Frame( ["Slot2"] );
	Check( Held() == rifle, "a digit equips its slot" );
	probe.Frame( ["Slot3"] );
	probe.Frame( ["invprev"] );
	Check( Held() == rifle, "previous weapon returns to the weapon held before" );
	probe.Frame( ["invprev"] );
	Check( Held() == tool, "previous weapon goes back and forth" );
	probe.Frame( ["Slot1"] );
	probe.inventory.Weapons.Remove( tool );
	tool.Inventory = null;
	probe.Frame( ["invprev"] );
	Check( Held() == rifle, "previous weapon skips a dropped weapon" );
	probe.inventory.Weapons.Add( tool );
	tool.Inventory = probe.inventory;

	Reset( gun );
	probe.Frame( ["Slot2"], DrnControl.HotbarSelect2, alt: true );
	Check( Held() == gun && DrnLoadout.Sent.SequenceEqual( ["select 1"] ), "Alt+2 selects bar 2 and never uses slot 2" );
	Reset( gun );
	probe.Frame( ["Slot2"], alt: true );
	Check( Held() == gun && DrnLoadout.Sent.Count == 0, "with Alt held a digit is not a slot" );
	probe.Frame( ["SlotNext"], alt: true );
	Check( Held() == gun, "with Alt held (walking) the wheel does not change weapon" );
	Reset( tool );
	probe.Frame( control: DrnControl.HotbarSelect2, alt: true );
	Check( DrnLoadout.Sent.Count == 0, "the tool gun keeps Alt for snapping" );

	Reset( gun );
	probe.keyboard = true;
	probe.Frame( ["Slot2"] );
	Check( Held() == gun, "text entry ignores slot keys" );
	probe.keyboard = false;
	foreach ( var modifier in new[] { "key:CTRL", "key:SHIFT" } )
	{
		Input.Held.Add( modifier );
		probe.Frame( ["Slot2"] );
		Check( Held() == gun, $"{modifier} chords never use a slot" );
		Input.Held.Remove( modifier );
	}

	Reset( gun );
	probe.Frame( ["SlotNext"] );
	Check( Held() == rifle, "the wheel moves to the next weapon" );
	probe.Frame( ["SlotPrev"] );
	Check( Held() == gun, "the wheel moves back" );
	probe.Frame( ["SlotPrev"] );
	Check( Held() == tool, "the wheel wraps over empty slots" );

	Reset( gun );
	DrnLoadout.Layout.Slots[3] = "i:water";
	probe.Frame( ["Slot4"] );
	Check( DrnLoadout.Sent.SequenceEqual( ["use 3 i:water"] ), "an item slot sends one use request" );
	DrnLoadout.Sent.Clear();
	probe.Frame( ["Slot5"] );
	Check( DrnLoadout.Sent.Count == 0 && Held() == gun, "an empty slot does nothing" );


	// ---- Food, gear and tool shortcuts (U2-28): one host request, which keeps the item's own review ----
	foreach ( var (column, key) in new[] { (3, "i:food.apple"), (4, "g:vest"), (5, "t:remover") } )
	{
		DrnLoadout.Layout.Slots[column] = key;
		Reset( gun );
		probe.Frame( [DrnLayout.Key( column )] );
		Check( Held() == gun && DrnLoadout.Sent.SequenceEqual( [$"use {column} {key}"] ), $"{key} sends one use request and equips nothing" );
	}
	Reset( gun );
	probe.Frame( [DrnLayout.Key( 6 )] );
	Check( DrnLoadout.Sent.Count == 0, "an empty slot does nothing" );

	// ---- U1-34: all ten keys on all three bars, Alt+1/2/3, and the bindings behind them ----
	var keys = System.Text.Json.JsonDocument.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "input", "Input.config" ) ) )
		.RootElement.GetProperty( "Actions" ).EnumerateArray()
		.ToDictionary( a => a.GetProperty( "Name" ).GetString(), a => a.GetProperty( "KeyboardCode" ).GetString() );
	for ( var column = 0; column < 10; column++ )
		Check( keys[DrnLayout.Key( column )] == "1234567890".Substring( column, 1 ), $"slot {column + 1} is on key {"1234567890"[column]}" );
	Check( keys["SlotPrev"] == "MWHEELUP" && keys["SlotNext"] == "MWHEELDOWN", "the wheel cycles" );
	Check( keys["invprev"] == "MOUSE4", "previous weapon is on the fourth mouse button" );

	var before = DrnLoadout.Layout.Slots.ToArray();
	for ( var slot = 0; slot < DrnLayout.Size; slot++ ) DrnLoadout.Layout.Slots[slot] = $"i:item{slot}";
	for ( var bar = 0; bar < DrnLayout.Bars; bar++ )
	{
		DrnLoadout.Layout.Active = bar;
		for ( var column = 0; column < DrnLayout.Width; column++ )
		{
			Reset( gun );
			probe.Frame( [DrnLayout.Key( column )] );
			var slot = bar * DrnLayout.Width + column;
			Check( DrnLoadout.Sent.SequenceEqual( [$"use {slot} i:item{slot}"] ), $"bar {bar + 1} key {"1234567890"[column]} uses its own slot" );
		}
		for ( var other = 0; other < DrnLayout.Bars; other++ )
		{
			Reset( gun );
			probe.Frame( [DrnLayout.Key( other )], DrnControl.HotbarSelect1 + other, alt: true );
			Check( DrnLoadout.Sent.SequenceEqual( other == bar ? [] : [$"select {other}"] ),
				$"on bar {bar + 1}, Alt+{other + 1} selects bar {other + 1} and uses nothing" );
		}
	}
	DrnLoadout.Layout.Active = 0;
	for ( var slot = 0; slot < DrnLayout.Size; slot++ ) DrnLoadout.Layout.Slots[slot] = before[slot];

	ScreenChecks.Run( Check );
	Console.WriteLine( $"UiHud passed {checks} checks" );
}
