using System.Text.RegularExpressions;

// U1-28: shared component library (shell, nav, tabs, search, select, toggle, tiles, dialogs, pager).
// PARTIAL evidence only: UI-Plan section 5 also asks for palette, hover, focus, selection, disabled state and controller
// support on every component, which no offline run shows. A source check: each listed component is declared once, in Theme, is used by screens outside Theme, and no screen
// declares a second one under another DRN name. How the components look and behave is not run here.
var repo = Directory.GetCurrentDirectory();
while ( repo != null && !Directory.Exists( Path.Combine( repo, "Code", "Roleplay" ) ) ) repo = Path.GetDirectoryName( repo );
if ( repo == null ) { Console.WriteLine( "FAILED: run from inside the repository" ); return 1; }
var roleplay = Path.Combine( repo, "Code", "Roleplay" );
var theme = Path.Combine( roleplay, "Client", "Interface", "Theme" ) + Path.DirectorySeparatorChar;
var sources = Directory.EnumerateFiles( roleplay, "*.*", SearchOption.AllDirectories )
	.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
	.Where( f => !f.Contains( $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}" ) )
	.ToDictionary( f => f, File.ReadAllText );

var passed = 0; var failed = 0;
void Check( bool ok, string what ) { if ( ok ) passed++; else { failed++; Console.WriteLine( "FAILED: " + what ); } }

// Listed name -> the Theme type that serves it, and how a screen uses it.
(string Listed, string Type, string Use)[] wanted =
{
	("shell", "DrnWorkspace", @"<DrnWorkspace\b|DrnWorkspace;|is (not )?DrnWorkspace\b"),
	("page frame", "DrnPage", @"<DrnPage\b"),
	("nav", "DrnWorkspaceNav", @"<DrnWorkspaceNav\b|new DrnWorkspaceNav\b"),
	("tabs", "DrnTabs", @"<DrnTabs\b"),
	("search", "DrnSearch", @"<DrnSearch\b"),
	("select", "DrnSelect", @"<DrnSelect\b"),
	("toggle", "DrnToggle", @"<DrnToggle\b"),
	("tiles", "DrnItemTile", @"<DrnItemTile\b|new DrnItemTile\b"),
	("dialogs", "DrnConfirm", @"DrnConfirm\.|<DrnConfirmRow\b"),
	("pager", "DrnPager", @"<DrnPager\b"),
};
foreach ( var (listed, type, use) in wanted )
{
	var declared = sources.Where( s => s.Key.EndsWith( Path.DirectorySeparatorChar + type + ".razor" ) ||
		Regex.IsMatch( s.Value, $@"\bclass {type}\b" ) ).Select( s => s.Key ).ToList();
	Check( declared.Count > 0 && declared.All( f => f.StartsWith( theme ) ), $"{listed}: {type} is declared in Theme only" );
	var users = sources.Where( s => !s.Key.StartsWith( theme ) && Regex.IsMatch( s.Value, use ) ).Count();
	// The shell's own parts may only be used by the shell.
	if ( users == 0 && listed == "nav" ) users = sources.Count( s => !s.Key.EndsWith( type + ".razor" ) && Regex.IsMatch( s.Value, use ) );
	Check( users > 0, $"{listed}: {type} is used by a screen" );
	Console.WriteLine( $"{listed}: {type}, used in {users} file(s)" );
}

// A screen that declares its own tabs, search, select, toggle, pager or item tile would be a second library.
var copies = sources.Keys.Where( f => !f.StartsWith( theme ) && f.EndsWith( ".razor" ) &&
	Regex.IsMatch( Path.GetFileNameWithoutExtension( f ), @"^Drn\w*(Tabs|Search|Select|Toggle|Pager|ItemTile)$" ) ).Select( Path.GetFileName ).ToList();
Check( copies.Count == 0, "no screen declares its own copy: " + string.Join( ", ", copies ) );

Console.WriteLine( $"Component library passed {passed} checks" + (failed > 0 ? $", FAILED {failed}" : "") );
return failed > 0 ? 1 : 0;
