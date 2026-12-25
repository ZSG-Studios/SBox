// Client: what the open Q menu shows. @MODE@: tabs | select | tools | circuit | shut; @ARG@ the tab's panel type (select) or tool types, comma separated (tools).
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var game = typeof( Player ).Assembly;
IEnumerable<Sandbox.UI.Panel> All() => Game.ActiveScene.GetAllComponents<ScreenPanel>().Select( s => s.GetPanel() ).Where( p => p is not null ).SelectMany( p => p.Descendants );
bool Seen( Sandbox.UI.Panel p ) => p is not null && p.IsVisible && p.Box.Rect.Width > 1 && p.Box.Rect.Height > 1;
string Words( Sandbox.UI.Panel p ) => string.Join( " ", p.Descendants.OfType<Sandbox.UI.Label>().Where( l => l is not Sandbox.UI.IconPanel ).Select( l => l.Text ) ).Trim();
string Page( Sandbox.UI.Tab tab ) => (tab.UserData as object)?.GetType().Name ?? "none";
var open = (bool)game.GetTypes().First( t => t.Name == "SpawnMenuHost" ).GetProperty( "IsOpen", bf ).GetValue( null );
if ( mode == "shut" ) return $"open={open}";
var menu = All().FirstOrDefault( p => p.GetType().Name == "ToolsMenu" ) as Sandbox.UI.TabPanel;
if ( menu is null ) return $"open={open} no tools half";
if ( mode == "select" )
{
	if ( menu.TabBar.Tabs.FirstOrDefault( t => Page( t ) == "@ARG@" ) is not { } tab ) return "no such tab";
	menu.TabBar.SelectTab( tab ); await Task.Delay( 1200 );
}
if ( mode is "tabs" or "select" )
	return $"open={open} half={Seen( menu )} on={(menu.TabBar.SelectedTab is { } on ? Page( on ) : "none")} tabs={string.Join( ",", menu.TabBar.Tabs.Where( t => t.IsVisible ).Select( Page ) )};";
if ( mode == "tools" )
{
	var panel = All().FirstOrDefault( p => p.GetType().Name == "DrnToolPanel" );
	if ( !Seen( panel ) ) return "our tool page is not shown";
	var listed = game.GetTypes().First( t => t.Name == "DrnSpawnTools" );
	string Title( string tool ) => listed.GetMethod( "Find", bf ).Invoke( null, new object[] { tool } ) is { } type ? (string)listed.GetMethod( "Title", bf ).Invoke( null, new[] { type } ) : null;
	var rows = panel.Descendants.Where( p => p.GetType().Name == "DrnListRow" ).Select( Words ).ToList();
	var missing = "@ARG@".Split( ',' ).Where( tool => Title( tool ) is not { Length: > 0 } title || rows.Count( r => r == title ) != 1 ).ToList();
	var stock = menu.Descendants.Count( p => Seen( p ) && p.GetType().Name is "UIGroupedList" or "UISettingsPane" );
	return $"rows={rows.Count} missing={(missing.Count == 0 ? "none" : string.Join( ",", missing ))} stock={stock} :: {string.Join( ", ", rows )}";
}
if ( mode == "circuit" )
{
	var page = All().FirstOrDefault( p => p.GetType().Name == "CircuitTab" );
	if ( !Seen( page ) ) return "the Circuit page is not shown";
	var rows = page.Descendants.Where( p => p.HasClass( "ct-row" ) ).ToList();
	var blank = rows.Count( r => Words( r ).Length == 0 || Words( r ).StartsWith( "#" ) );
	return $"tools={rows.Count( r => r.HasClass( "ct-tool" ) )} parts={rows.Count( r => r.HasClass( "ct-entry" ) )} blank={blank} heading='{page.Descendants.OfType<Sandbox.UI.Label>().FirstOrDefault( l => l.HasClass( "ct-heading" ) )?.Text}' size={page.Box.Rect.Width:0}x{page.Box.Rect.Height:0}";
}
return "unknown mode";
