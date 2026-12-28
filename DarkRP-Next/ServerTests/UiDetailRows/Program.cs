using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.RegularExpressions;
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox.UI;

var passed = 0;
var failed = new List<string>();
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }
var rp = Path.Combine( AppContext.BaseDirectory, "rp" );
string Source( string path ) => File.ReadAllText( Path.Combine( rp, path ) );
var off = DrnChord.Off;
var every = DrnControlCatalog.Every;

return GuardedRunner.Run( () =>
{
	Controls();
	SavedBindings();
	Inventory();
	Selection();
	Art();
	Components();
	Menus();
	Protect();
	Small();
	Console.WriteLine( failed.Count == 0 ? $"UiDetailRows passed {passed} checks" : $"{failed.Count} FAILED" );
	if ( failed.Count > 0 ) throw new Exception( string.Join( " | ", failed ) );
} );

void Controls()
{
	var draft = new DrnSettingsDraft( DrnSettingsState.Empty );
	var defaults = draft.Bindings();
	Check( defaults[DrnControl.City] == new DrnChord( "M", false ) && defaults[DrnControl.CityAlternate].IsOff
		&& every.All( d => d.Default.IsOff || !DrnControlCatalog.IsFunctionKey( d.Default.Key ) ), "D-01 the menu key is M and no default is an F-key" );
	draft.SetChord( DrnControl.City, new DrnChord( "F4", false ) );
	var f4 = draft.Conflicts( null ).Where( c => c.Control == DrnControl.City ).ToList();
	Check( f4 is [{ Kind: DrnConflictKind.ConsoleOnly, Blocking: false }] && f4[0].Message.Contains( "bind f4 rp_help" )
		&& Source( "Client/Interface/Help/DrnHelpPage.razor" ).Contains( "bind f4 rp_help" ), "D-01 F4 is offered only as the console bind, and Help says so" );

	draft = new DrnSettingsDraft( DrnSettingsState.Empty );
	Check( defaults[DrnControl.PartyMenu].IsOff, "D-64 the Party key is off by default" );
	Check( draft.SetChord( DrnControl.PartyMenu, new DrnChord( "K", false ) ) && !draft.Conflicts( null ).Any( c => c.Blocking )
		&& draft.Bindings()[DrnControl.PartyMenu] == new DrnChord( "K", false ), "D-64 the Party key can be bound to a free key" );
	Check( draft.SetChord( DrnControl.PartyMenu, defaults[DrnControl.City] )
		&& draft.Conflicts( null ).Any( c => c is { Control: DrnControl.PartyMenu, Kind: DrnConflictKind.Duplicate, Blocking: true } ),
		"D-64 binding it to the menu key is reported and blocks Apply" );
	draft.Reset( id: "controls.party" );
	Check( draft.Bindings()[DrnControl.PartyMenu].IsOff, "D-64 reset turns it off again" );

	var noOff = new List<string>();
	var noClash = new List<string>();
	var noReset = new List<string>();
	foreach ( var d in every )
	{
		var one = new DrnSettingsDraft( DrnSettingsState.Empty );
		if ( d.Choices is null && !(one.SetChord( d.Id, off ) && one.Bindings()[d.Id].IsOff) ) noOff.Add( d.SettingId );
		var other = every.FirstOrDefault( o => o.Id != d.Id && !o.Default.IsOff && o.Default != d.Default
			&& DrnControlCatalog.Accepts( d, o.Default ) && (d.Shares is null || d.Shares != o.Shares) );
		// A key no screen offers (Spray) has no row to clash on.
		if ( !d.Offered ) { one.Reset( id: d.SettingId ); continue; }
		if ( other is null || !one.SetChord( d.Id, other.Default )
			|| !one.Conflicts( null ).Any( c => c.Control == d.Id && c.Blocking ) ) noClash.Add( d.SettingId );
		one.Reset( id: d.SettingId );
		if ( one.Bindings()[d.Id] != d.Default ) noReset.Add( d.SettingId );
	}
	Check( noOff.Count == 0, "D-30 every key can be set Off: " + string.Join( ", ", noOff ) );
	Check( noClash.Count == 0, "D-30 every key reports a clash: " + string.Join( ", ", noClash ) );
	Check( noReset.Count == 0, "D-30 every key resets alone: " + string.Join( ", ", noReset ) );

	var all = new DrnSettingsDraft( DrnSettingsState.Empty );
	all.SetChord( DrnControl.Use, off );
	all.SetChord( DrnControl.City, new DrnChord( "K", false ) );
	all.Reset();
	Check( all.Bindings().All( b => b.Value == defaults[b.Key] ), "D-30 reset all returns every key to its default" );
	Check( Enumerable.Range( 0, DrnLayout.Width ).All( column => every.Any( d => d.EngineAction == DrnLayout.Key( column ) ) ),
		"D-30 the ten hotbar columns use rebindable slot actions" );
}

void SavedBindings()
{
	var draft = new DrnSettingsDraft( DrnSettingsState.Empty );
	draft.SetChord( DrnControl.City, new DrnChord( "K", false ) );
	draft.SetChord( DrnControl.Use, off );
	draft.SetChord( DrnControl.HotbarSelect1, new DrnChord( "7", true ) );
	var stored = DrnSettingsState.Empty.Encode( 2, draft.Proposed() );
	Check( DrnSettingsState.TryParse( stored, out var restored ) && restored.Revision == 2
		&& new DrnSettingsDraft( restored ).Bindings().SequenceEqual( draft.Bindings() ),
		"D-31 saved bindings read back the same, including Off and Alt+digit" );
}

void Inventory()
{
	Func<string, bool> owned = id => id != "i:not.owned";
	var layout = new DrnLayout();
	var a = layout.Edit( "assign", 0, 0, "i:goods.apple", owned );
	var moved = a?.Edit( "swap", 0, 3, "", owned );
	Check( a?[0] == "i:goods.apple" && moved?[0] == "" && moved[3] == "i:goods.apple", "D-33 drag onto a cell assigns, cell onto cell moves" );
	var two = moved?.Edit( "assign", 0, 0, "i:goods.bread", owned )?.Edit( "swap", 0, 3, "", owned );
	Check( two?[0] == "i:goods.apple" && two[3] == "i:goods.bread", "D-33 cell onto a full cell swaps" );
	Check( two?.Edit( "clear", 0, 0, "", owned ) is { } cleared && cleared[0] == "" && cleared[3] == "i:goods.bread", "D-33 off the bars clears only that cell" );
	Check( a?.Edit( "assign", 5, 0, "i:goods.apple", owned ) is { } again && again[0] == "" && again[5] == "i:goods.apple"
		&& a.Edit( "assign", 10, 0, "i:goods.apple", owned ) is { } second && second[0] == "i:goods.apple" && second[10] == "i:goods.apple",
		"D-33 an item sits once per bar and may be on another bar" );
	Check( layout.Edit( "assign", 0, 0, "i:not.owned", owned ) is null && layout.Edit( "assign", 30, 0, "i:goods.apple", owned ) is null
		&& a?.Edit( "swap", 0, 40, "", owned ) is null && DrnLayout.Bars == 3, "D-33 three bars; an item not owned or a cell out of range is refused" );
	var shell = Source( "Client/DrnMenuShell.Shell.cs" );
	var rail = Regex.Match( shell, @"\[""inventory"",[^\]]*\]" ).Value;
	Check( rail.Length > 0 && !rail.Contains( "\"equipment\"" ) && Regex.Matches( rail, "\"inventory\"" ).Count == 1
		&& shell.Contains( "id == \"equipment\" ? \"inventory\" : id" ), "D-33 one Inventory rail entry; the old Equipment id opens it" );
}

// Box-size declarations in a rule whose selector, or an enclosing one, names a selected state.
IEnumerable<string> Resizes( string css )
{
	css = Regex.Replace( css, @"/\*.*?\*/|//[^\n]*", "", RegexOptions.Singleline );
	css = Regex.Replace( css, @"#\{[^}]*\}", "x" );
	var selectors = new List<string>();
	var start = 0;
	for ( var i = 0; i < css.Length; i++ )
	{
		if ( css[i] == '{' ) { selectors.Add( css[start..i].Trim() ); start = i + 1; }
		else if ( css[i] is ';' or '}' )
		{
			var line = css[start..i].Trim();
			var selected = selectors.FindIndex( s => Regex.IsMatch( s, @"(\.|&\.)(selected|active|chosen|checked)(?![\w-])|:checked\b" ) );
			// Children of a selected element (its check mark) may have their own size; the element itself may not change.
			if ( selected >= 0 && selected == selectors.Count - 1
				&& Regex.IsMatch( line, @"^(width|height|min-width|min-height|max-width|max-height|padding|margin|flex|flex-basis|flex-grow|font-size|border|border-width)(-(top|right|bottom|left))?\s*:" )
				&& !line.StartsWith( "border-color" ) )
				yield return $"{selectors[selected]} {{ {line} }}";
			start = i + 1;
			if ( css[i] == '}' && selectors.Count > 0 ) selectors.RemoveAt( selectors.Count - 1 );
		}
	}
}

void Selection()
{
	Check( Resizes( ".row { &.selected { padding: 4px; } }" ).Any() && !Resizes( ".row { &.selected { border-color: red; .tick { width: 2px; } } }" ).Any(),
		"D-32 the rule reader finds a resize and ignores a child mark" );
	var found = Directory.GetFiles( rp, "*.scss", SearchOption.AllDirectories )
		.SelectMany( f => Resizes( File.ReadAllText( f ) ).Select( r => $"{Path.GetRelativePath( rp, f )}: {r}" ) ).ToList();
	foreach ( var f in found ) Console.WriteLine( "     D-32 " + f );
	Check( found.Count == 0, $"D-32 no stylesheet resizes a selected element ({found.Count} found)" );
}

(int Width, int Height, int BoxWidth, int BoxHeight) Measure( string file )
{
	var d = File.ReadAllBytes( file );
	int w = 0, h = 0, type = 0;
	var idat = new MemoryStream();
	for ( var p = 8; p < d.Length; )
	{
		var n = BinaryPrimitives.ReadInt32BigEndian( d.AsSpan( p ) );
		var chunk = System.Text.Encoding.ASCII.GetString( d, p + 4, 4 );
		if ( chunk == "IHDR" ) { w = BinaryPrimitives.ReadInt32BigEndian( d.AsSpan( p + 8 ) ); h = BinaryPrimitives.ReadInt32BigEndian( d.AsSpan( p + 12 ) ); type = d[p + 17]; }
		if ( chunk == "IDAT" ) idat.Write( d, p + 8, n );
		p += 12 + n;
	}
	if ( type != 6 ) throw new Exception( $"{file} is not 8-bit RGBA" );
	idat.Position = 0;
	var raw = new byte[h * (w * 4 + 1)];
	new ZLibStream( idat, CompressionMode.Decompress ).ReadExactly( raw );
	byte[] prev = new byte[w * 4], row = new byte[w * 4];
	int left = w, right = -1, top = h, bottom = -1;
	for ( var y = 0; y < h; y++ )
	{
		var o = y * (w * 4 + 1);
		for ( var i = 0; i < w * 4; i++ )
		{
			int a = i >= 4 ? row[i - 4] : 0, b = prev[i], c = i >= 4 ? prev[i - 4] : 0;
			int pa = Math.Abs( b - c ), pb = Math.Abs( a - c ), pc = Math.Abs( a + b - 2 * c );
			var predicted = raw[o] switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c, _ => 0 };
			row[i] = (byte)(raw[o + 1 + i] + predicted);
		}
		for ( var x = 0; x < w; x++ )
			if ( row[x * 4 + 3] > 16 ) { left = Math.Min( left, x ); right = Math.Max( right, x ); top = Math.Min( top, y ); bottom = Math.Max( bottom, y ); }
		(prev, row) = (row, prev);
	}
	return (w, h, right - left + 1, bottom - top + 1);
}

void Art()
{
	var look = Source( "Client/Interface/Loadouts/DrnItemLook.cs" );
	var art = Path.Combine( AppContext.BaseDirectory, "art" );
	var files = Directory.GetFiles( art, "*.png" );
	var loose = files.Where( f => { var m = Measure( f ); return Math.Max( m.BoxWidth / (double)m.Width, m.BoxHeight / (double)m.Height ) < 0.9
		|| Math.Min( m.BoxWidth / (double)m.Width, m.BoxHeight / (double)m.Height ) < 0.85; } ).Select( Path.GetFileName ).ToList();
	Check( files.Length >= 10 && loose.Count == 0, $"D-08 all {files.Length} weapon renders are cropped tight (90% of the long side, 85% of the short): " + string.Join( ", ", loose ) );
	var named = Regex.Matches( look, @"""ui/(?:drn/)?weapons/([a-z0-9_]+\.png)""" ).Select( m => m.Groups[1].Value ).Distinct().ToList();
	var missing = named.Where( n => !File.Exists( Path.Combine( art, n ) ) ).ToList();
	Check( named.Count >= 10 && missing.Count == 0, $"D-08 every one of the {named.Count} weapon images the tiles name has a solid render: " + string.Join( ", ", missing ) );
	// Items with a model: the picture is rendered from the same model the table names, and is as tight as the weapons.
	var items = Path.Combine( AppContext.BaseDirectory, "items" );
	var render = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "render.txt" ) );
	var entries = DarkRPNext.DrnItemModels.ByWord.Values.Distinct().ToList();
	// The apple is our own model with its own render script (build-apple.py).
	var unrendered = entries.Where( e => !e.Worn && !(e.Model == "models/drn/food/apple.vmdl" && e.Icon.EndsWith( "items/apple.png" )) && !render.Contains( $"\"items__{Path.GetFileNameWithoutExtension( e.Icon )}\", \"{e.Model}\"" ) ).Select( e => e.Icon ).ToList();
	Check( unrendered.Count == 0, "every item picture is rendered from the model it stands for: " + string.Join( ", ", unrendered ) );
	var absent = entries.Where( e => !File.Exists( Path.Combine( items, Path.GetFileName( e.Icon ) ) ) ).Select( e => e.Icon ).ToList();
	var slack = Directory.Exists( items ) ? Directory.GetFiles( items, "*.png" ).Where( f => { var m = Measure( f ); return Math.Max( m.BoxWidth / (double)m.Width, m.BoxHeight / (double)m.Height ) < 0.9; } ).Select( Path.GetFileName ).ToList() : new();
	Check( absent.Count == 0 && slack.Count == 0, $"all {entries.Count} item pictures exist and are cropped tight: " + string.Join( ", ", absent.Concat( slack ) ) );
	Check( DarkRPNext.DrnItemModels.For( "goods.armor_heavy" )?.Icon.EndsWith( "vest.png" ) == true && DarkRPNext.DrnItemModels.For( "goods.apple" )?.Icon.EndsWith( "apple.png" ) == true && DarkRPNext.DrnItemModels.For( "goods.medkit" ) is null,
		"a product finds its model by its most specific word, and an item without a model finds none" );
	var tiers = new[] { "hg1", "hg2", "rf1", "rf2", "rf3" };
	Check( tiers.Select( ( t, i ) => DarkRPNext.DrnItemModels.For( "drn.vest_" + t ) is { Worn: true } e && e.Icon.EndsWith( "vest_" + t + ".png" ) && e.Model.EndsWith( $"armor_{i + 1}.vmdl" ) ).All( ok => ok ),
		"each built-in vest has the picture of its own model" );
	// Round 3/Downtown.md: Keys are carried, so hotbars and tiles draw them through Weapon().
	var weapon = look[look.IndexOf( "public static DrnItemVisual Weapon(", StringComparison.Ordinal )..look.IndexOf( "public static DrnItemVisual Category(", StringComparison.Ordinal )];
	Check( weapon.Contains( "if ( name == \"keys\" ) return new( null, \"key\", DrnItemTile.Category.Tool );" ), "Keys has its own key glyph, not the generic weapon one" );
}

// U3-18 and U3-28: what Q can open, what it remembers, and how C reuses Sandbox's menu host. Source checks only.
void Menus()
{
	var sandbox = Path.Combine( AppContext.BaseDirectory, "sb" );
	string Sandbox( string path ) => File.ReadAllText( Path.Combine( sandbox, path ) );
	var tabs = Sandbox( "SpawnMenuTabs.cs" );
	// The tabs Q keeps: Props on the spawn half, and the mount's own list on the tool half.
	var mount = File.ReadAllText( Path.Combine( rp, "Client", "Interface", "Spawn", "DrnToolPanelMount.cs" ) );
	var order = Regex.Match( mount, @"string\[\] Order = \[([^\]]*)\]" ).Groups[1].Value;
	var admitted = Regex.Matches( order, @"""(\w+)""|nameof\( (?:Sandbox\.)?(\w+) \)" )
		.Select( m => m.Groups[1].Value + m.Groups[2].Value )
		.Concat( mount.Contains( "Keep( spawnTabs.TabBar, name => name == nameof( PropsPage ) );" ) ? ["PropsPage"] : Array.Empty<string>() )
		.OrderBy( n => n, StringComparer.Ordinal ).ToArray();
	Check( admitted.SequenceEqual( ["CircuitTab", "DrnCleanupPanel", "PropsPage", "ToolsTab", "UtilityTab"] ), "U3-18 Q admits no Dupes or Entities page: " + string.Join( ",", admitted ) );
	var pages = Directory.GetFiles( sandbox, "*.cs", SearchOption.AllDirectories )
		.SelectMany( f => Regex.Matches( File.ReadAllText( f ), @"class (\w+) : (?:BaseSpawnMenu|SpawnlistsPage)\b" ).Select( m => m.Groups[1].Value ) ).ToList();
	Check( pages.Contains( "DupesPage" ) && pages.Intersect( admitted ).SequenceEqual( ["PropsPage"] ), "U3-18 Props is the only Sandbox page in the Q tab bar: " + string.Join( ",", pages ) + " / " + string.Join( ",", admitted ) );
	var menu = tabs + Sandbox( "SpawnMenu.razor" );
	Check( !menu.Contains( "Cookies" ) && !menu.Contains( "FileSystem" ), "U3-18 no chosen tab is saved, so an old Dupes choice cannot reopen: Q opens its first page" );
	var roleplay = Directory.GetFiles( rp, "*.cs", SearchOption.AllDirectories ).Concat( Directory.GetFiles( rp, "*.razor", SearchOption.AllDirectories ) ).ToList();
	var touching = roleplay.Where( f => Regex.IsMatch( File.ReadAllText( f ), @"(?<![\w.])Storage\.(GetAll|CreateEntry)\b" ) ).Select( Path.GetFileName ).ToList();
	Check( roleplay.Count > 100 && touching.Count == 0, "U3-18 no DarkRP Next client file opens saved creations, so they stay as they were: " + string.Join( ",", touching ) );

	var router = Source( "Client/Interface/Spawn/DrnSpawnRouter.cs" );
	var card = Source( "Client/Interface/Spawn/DrnObjectCard.razor.cs" );
	var pick = Source( "Client/Interface/Spawn/DrnPickLayer.cs" );
	Check( router.Contains( "Hide( context.ToolsParent )" ) && router.Contains( "settings-bar" ) && router.Contains( "pip-overlay" )
		&& !Regex.IsMatch( router, @"context\.(Delete|Remove)" ), "U3-28 the inherited panels are hidden and the host itself is kept" );
	var calls = Regex.Matches( card + pick, @"\b[Hh]ost\??\.(\w+)" ).Select( m => m.Groups[1].Value ).Distinct().OrderBy( n => n, StringComparer.Ordinal ).ToArray();
	Check( calls.SequenceEqual( ["SelectObject", "SelectedObjects"] ), "U3-28 our card and pick layer use only the host's selection: " + string.Join( ",", calls ) );
	Check( !Regex.IsMatch( card + pick, @"\bclass \w+[^\r\n{]*:\s*(ContextMenuHost|SpawnMenuHost)\b" ), "U3-28 neither is built on top of the inherited inspector" );
}

// U4-46: when the menu counts as a small screen.
void Small()
{
	Check( DrnSmallScreen.Is( 1382, 720 ) && !DrnSmallScreen.Is( 1382, 1024 ) && !DrnSmallScreen.Is( 1843, 1920 ), "U4-46 a 720 wide window is small; 1024 and 1920 are not" );
	Check( DrnSmallScreen.Is( 768, 1000 ) && !DrnSmallScreen.Is( 0, 0 ), "U4-46 a narrow menu is small; an unmeasured one is not" );
	Check( Source( "Client/DrnMenuShell.razor" ).Contains( "<DrnRailDrawer" ) && Source( "Client/Interface/Loadouts/DrnInventoryPage.razor" ).Contains( "Back to inventory" ), "U4-46 the drawer button and the detail view's Back are mounted" );
}

// U2-07 and U2-10: the editor dev session answers Protect and Unprotect.
void Protect()
{
	var game = new GameManager();
	game.Dev.Inventory["goods.notebook"] = 2;
	var first = Guid.NewGuid();
	game.Ask( first, "goods.notebook", 2, false, true );
	Check( game.Replies is [var on] && on == (first, "goods.notebook", 2, true, false) && game.Dev.InventoryRevision == 2, "U2-10 dev session: Protect answers and marks the stack" );
	game.Ask( Guid.NewGuid(), "goods.notebook", 1, true, false );
	game.Ask( Guid.NewGuid(), "goods.notebook", 2, false, false );
	Check( game.Replies.Skip( 1 ).All( r => r.Personal ) && game.Replies.Count == 3 && game.Dev.InventoryRevision == 2, "U2-10 dev session: a stale count or lock changes nothing and says so" );
	game.Ask( Guid.NewGuid(), "goods.notebook", 2, true, false );
	Check( !game.Replies[^1].Personal && game.Dev.ProtectedItems.Count == 0 && game.Dev.InventoryRevision == 3, "U2-10 dev session: Unprotect answers and clears the mark" );
	game.Ask( Guid.Empty, "goods.notebook", 2, false, true );
	game.Ask( Guid.NewGuid(), "goods.notebook", 0, false, true );
	Check( game.Replies.Count == 4 && game.Dev.ProtectedItems.Count == 0, "U2-10 dev session: a request without an id or a count is ignored" );
	Check( Source( "Modules/Commerce/Shared/GameManager.InventoryDiscard.cs" ).Contains( "DevProtectStack( Rpc.Caller, request, id, expectedCount, expectedPersonal, enabled );" )
		&& Source( "Core/Shared/GameManager.DevSession.cs" ).Contains( "dev.ProtectedItems.Contains( pair.Key ) ? DrnItemFlags.Protected" ), "U2-07 dev session: the request reaches the stand-in and the row shows the locked mark" );
	Check( Source( "Client/Interface/Loadouts/DrnInventoryPage.razor.cs" ).Contains( "(row.Flags & (DrnItemFlags.Protected | DrnItemFlags.ServerProtected)) != 0 ? DrnItemTile.State.Locked" ), "U2-07 a protected stack's tile shows the locked mark" );
	var page = Source( "Client/Interface/Loadouts/DrnInventoryPage.razor.cs" );
	Check( page.Contains( "public override void OnButtonTyped( ButtonEvent e )" ) && page.Contains( "if ( selected?.Zone == Zone.Hotbar && !e.HasCtrl" )
		&& page.Contains( "e.StopPropagation = true;" )
		&& page.Contains( "\"LEFT\" => \"LEFTARROW\"" ) && page.Contains( "\"DELETE\" => \"DEL\"" ), "U5-45 a focused cell still gets the hotbar keys, ahead of the menu's focus moves" );
}

void Components()
{
	var panel = new Panel();
	DrnTooltip.Set( panel, "Locked", "Unlocks at level 5." );
	var tip = new Panel();
	panel.OnTooltip?.Invoke( tip );
	Check( panel.Tooltip == "Locked" && panel.TooltipClass == DrnTooltip.Class && tip.Classes.Contains( DrnTooltip.Class )
		&& tip.Texts is [("Unlocks at level 5.", "drn-caption drn-tooltip-detail")], "R-22 a tooltip has our class, title and detail line" );
	DrnTooltip.Set( panel, " " );
	Check( panel.Tooltip is null && panel.TooltipClass is null && panel.OnTooltip is null, "R-22 a blank title clears the tooltip" );
	var plain = new Panel { Tooltip = "Next page" };
	DrnTooltip.Adopt( plain );
	Action<Panel> custom = _ => { };
	var own = new Panel { Tooltip = "Mine", OnTooltip = custom };
	DrnTooltip.Adopt( own );
	Check( plain.TooltipClass == DrnTooltip.Class && plain.OnTooltip is not null && own.OnTooltip == custom && own.TooltipClass is null,
		"R-22 a plain title is themed; a panel's own tooltip is left alone" );

	var picked = new List<string>();
	var picker = new DrnColorPicker { Value = "#FFFFFF", AllowCustom = true, Changed = picked.Add };
	picker.Tick();
	picker.Type( "1a2b" );
	Check( picker.Draft == "1a2b" && picker.Error is null && picked.Count == 0, "R-22 colour picker: half-typed hex waits" );
	picker.Type( "zzzzzz" );
	Check( picker.Error is not null && picked.Count == 0, "R-22 colour picker: a bad hex shows an error and picks nothing" );
	picker.Type( "1a2b3c" );
	picker.Click( "#e53935" );
	picker.Click( "#ffffff" );
	Check( picker.Error is null && picked.SequenceEqual( new[] { "#1A2B3C", "#E53935" } ), "R-22 colour picker: hex and swatch send #RRGGBB; the current value sends nothing" );
	picker.Disabled = true;
	picker.Click( "#000000" );
	Check( picked.Count == 2 && DrnColorPicker.Defaults.Count == DrnColorPicker.DefaultNames.Count && DrnColorPicker.Defaults.All( DrnTheme.IsHex ),
		"R-22 colour picker: disabled picks nothing; every default swatch is a named colour" );
}
