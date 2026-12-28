// U2-07: tiles show selection and focus, filled or empty, and empty slots stay quiet (UI-Plan section 10).
using System.Text.RegularExpressions;

var passed = 0;
var failed = 0;
void Check( bool ok, string what )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( "FAIL " + what ); }
}
string Source( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).Replace( "\r\n", "\n" );

// Every theme rule that paints an item's box.
var rules = Regex.Matches( Source( "DrnThemeSheet.cs" ), @"(?m)^\s*(\.drn-item(?:[.:][a-z-]+)*) \.drn-item-box \{ (.*) \}\s*$" )
	.Select( ( m, order ) => (States: Regex.Matches( m.Groups[1].Value, @"[.:]([a-z-]+)" ).Select( s => s.Groups[1].Value ).Skip( 1 ).ToArray(), Body: m.Groups[2].Value, Order: order) )
	.ToList();
Check( rules.Count >= 5, "the tile's theme rules are found" );

string Paint( string property, params string[] states ) => rules
	.Where( r => r.States.All( states.Contains ) && Regex.IsMatch( r.Body, $@"(?<![a-z-]){property}: " ) )
	.OrderBy( r => r.States.Length ).ThenBy( r => r.Order )
	.Select( r => Regex.Match( r.Body, $@"(?<![a-z-]){property}: \{{\{{([^}}]+)\}}\}}" ).Groups[1].Value )
	.LastOrDefault();

foreach ( var (kind, tile) in new[] { ("filled", new string[0]), ("empty", new[] { "empty" }), ("quiet empty", new[] { "empty", "quiet" }) } )
{
	string Border( params string[] states ) => Paint( "border-color", [.. tile, "clickable", .. states] );
	Check( Border() == "line", $"{kind}: a resting tile has the plain line border" );
	Check( Border( "focus" ) == "p.Text", $"{kind}: a focused tile is outlined in the text colour (got {Border( "focus" )})" );
	Check( Border( "selected" ) == "p.Accent", $"{kind}: a selected tile has the accent border (got {Border( "selected" )})" );
	Check( Border( "selected", "focus" ) == "p.Accent", $"{kind}: selected and focused stays accent (got {Border( "selected", "focus" )})" );
	// Right after a click the pointer is still on the tile.
	Check( Border( "selected", "focus", "hover" ) == "p.Accent", $"{kind}: the accent stays under the pointer (got {Border( "selected", "focus", "hover" )})" );
	Check( Paint( "background-color", [.. tile, "clickable", "selected"] ) == "p.Selected", $"{kind}: a selected tile is filled as selected" );
}
Check( Paint( "background-color", "empty", "clickable" ) == "p.Background", "a resting empty slot sinks into the page" );
Check( Paint( "border-color", "empty", "clickable", "drop-valid" ) == "p.Accent", "an empty slot still lights up as a drop target" );

// Focus and selection change colour only, never size.
Check( rules.All( r => !Regex.IsMatch( r.Body, @"(?<![a-z-])(width|height|padding|margin|border-width)\s*:" ) ), "no tile state resizes the box" );

var styles = Source( "DrnComponents.scss" );
var tileCode = Source( "DrnItemTile.razor" );
var page = Source( "DrnInventoryPage.razor" );
// Quiet empty slots: dashed with a muted glyph, or solid with the key number; never an item mark or tint.
Check( styles.Contains( "&.empty .drn-item-box { border-style: dashed; }" ) && styles.Contains( "&.empty.quiet .drn-item-box { border-style: solid; }" )
	&& Source( "DrnThemeSheet.cs" ).Contains( ".drn-item.empty .drn-item-glyph { color: {{muted}}; }" ), "an empty slot is muted, a key cell plain" );
Check( tileCode.Contains( "@if ( !Empty && Mark != State.None )" ) && tileCode.Contains( "@if ( !Empty && Amount > 1 )" )
	&& tileCode.Contains( "SetClass( TintClasses[i], !Empty && Categories[i] == Tint );" ), "an empty slot has no mark, amount or tint" );
// Availability: a disabled tile fades and takes no focus; empty slots are clickable, so arrows reach them.
Check( styles.Contains( "&.disabled { opacity: 0.45; }" ) && tileCode.Contains( "AcceptsFocus = !Disabled && Pressed != null;" ), "a pending tile fades and is skipped by focus" );
Check( Regex.Matches( page, @"Pressed=@\(\(\) => \{ Select\( cell \); \}\)" ).Count >= 4, "slots, hotbar cells and items can all be focused and picked" );

Console.WriteLine( failed == 0 ? $"TileFocus passed {passed} checks" : $"TileFocus: {failed} failed, {passed} passed" );
return failed == 0 ? 0 : 1;
