// U1-09: the list in Docs/QA/LegacyRetirement-U1-09.md. A retired screen must not come back, and its replacement must
// still be declared and named by another file. Sandbox's own HUD children are covered by ServerTests/HudChildren.
var root = new DirectoryInfo( AppContext.BaseDirectory );
while ( root != null && !File.Exists( Path.Combine( root.FullName, "darkrp_next.sbproj" ) ) ) root = root.Parent;
if ( root == null ) throw new Exception( "repository not found" );
var files = Directory.EnumerateFiles( Path.Combine( root.FullName, "Code" ), "*.*", SearchOption.AllDirectories )
	.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ).ToDictionary( f => f, File.ReadAllText );

// Retired screen, replacement (null = removed with nothing in its place).
var table = new (string Old, string New)[]
{
	("GaragePanel", "DrnGaragePage"), ("PaymentForm", "DrnPaymentsPage"), ("JobPicker", "DrnJobsPage"),
	("CityNotices", "DrnCityPage"), ("CityReader", "PrivateReplies"), ("ReportDesk", "DrnReportsPage"),
	("DrnPlayerDirectory", "DrnReportsPage"), ("DrnShortcutGuide", "DrnControlsSettings"), ("DrnFirstSteps", "DrnHelpPage"),
	("DrnEquipment", "DrnInventoryPage"), ("DrnEquipmentPage", "DrnInventoryPage"), ("DrnItemActions", "DrnInventoryPage"),
	("DrnKit", "DrnInventoryPage"), ("DrnMealReview", "DrnInventoryPage"), ("DrnHudOptions", "DrnSettings"),
	("DrnAim", "DrnCrosshair"), ("DrnTile", "DrnItemTile"), ("DrnStatCard", "DrnStat"),
	("DrnAlerts", null), ("DrnCameraStatus", null), ("DrnActionFooter", null),
};

var failed = 0;
var checks = 0;
void Check( bool pass, string label )
{
	checks++;
	if ( pass ) return;
	failed++;
	Console.WriteLine( "FAIL " + label );
}

string Name( string file ) => Path.GetFileName( file ).Split( '.' )[0];
bool Declared( string type ) => files.Any( f => f.Key.EndsWith( Path.DirectorySeparatorChar + type + ".razor" )
	|| System.Text.RegularExpressions.Regex.IsMatch( f.Value, @"(?m)^\s*(public|internal)[\w\s]*\bclass " + type + @"\b" ) );

foreach ( var (old, replacement) in table )
{
	// The screen is its .razor file; a class of the old name may stay as a command stub (CityNotices).
	Check( !files.Keys.Any( f => f.EndsWith( Path.DirectorySeparatorChar + old + ".razor" ) ), old + ".razor is back" );
	if ( replacement == null ) continue;
	Check( Declared( replacement ), $"{replacement}, which replaced {old}, is missing" );
	// Menu pages are mounted by name (DrnMenuPageHost: id "jobs" is DrnJobsPage), so their id counts as a use.
	var use = $@"\b{replacement}\b" + (replacement.StartsWith( "Drn" ) && replacement.EndsWith( "Page" )
		? "|\"" + replacement[3..^4].ToLowerInvariant() + "\"" : "");
	Check( files.Any( f => Name( f.Key ) != replacement && System.Text.RegularExpressions.Regex.IsMatch( f.Value, use ) ),
		$"{replacement}, which replaced {old}, is not used anywhere" );
}

Console.WriteLine( failed == 0 ? $"RetiredScreens passed {checks} checks" : $"RetiredScreens: {failed} failed of {checks}" );
return failed == 0 ? 0 : 1;
