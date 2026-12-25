var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var folder = Path.Combine( Path.GetTempPath(), "drn-city-budget-" + Guid.NewGuid().ToString( "N" ) );
FileSystem.Data = new DataFiles( folder );
const long First = 76561198000000001, Second = 76561198000000002;
// A new GameManager on the same folder is what a restarted server does.
GameManager Start() { var m = new GameManager(); m.Load(); return m; }
(string, int)[] Lines( int police ) => new[] { ("drn.police", police), ("drn.hospital", 40) };
var files = Path.Combine( folder, "drn_city_budget" );

try
{
	var server = Start();
	Check( server.Budget is null && server.Changes == 0, "nothing saved: the default budget" );
	Check( server.Save( First, 7, Lines( 100 ) ) == DrnBusinessRefusal.None && server.Save( First, 9, Lines( 200 ) ) == DrnBusinessRefusal.None, "the Mayor saves two budgets" );

	var restarted = Start();
	Check( restarted.Budget is { Mayor: First, SalesTaxPercent: 9, Revision: 2 } r && r.Lines.Select( l => (l.Target, l.PerTick) ).SequenceEqual( Lines( 200 ) ),
		"the newest budget is in force after a restart, with its Mayor, tax and lines" );
	Check( restarted.Changes == 2, "the change history is rebuilt from both records" );
	Check( restarted.Save( Second, 5, Lines( 50 ) ) == DrnBusinessRefusal.None && Start().Budget is { Revision: 3, Mayor: Second }, "the next save continues the numbering" );

	// The newest file is cut short, as a kill in the middle of its write would leave it.
	File.WriteAllText( Path.Combine( files, "3.json" ), "{\"Version\":1,\"May" );
	var torn = Start();
	Check( torn.Budget is null && Log.Warnings == 1, "a torn newest record: warned, and the default budget applies" );
	var next = torn.Save( First, 6, Lines( 60 ) );
	Check( next == DrnBusinessRefusal.None && Start().Budget is { Revision: 4, SalesTaxPercent: 6 }, $"the next save numbers past the torn file and survives a restart ({next})" );

	// A torn first record, with nothing else saved.
	foreach ( var file in Directory.GetFiles( files, "*.json" ) ) File.Delete( file );
	File.WriteAllText( Path.Combine( files, "1.json" ), "{" );
	Check( Start().Save( First, 7, Lines( 70 ) ) == DrnBusinessRefusal.None && Start().Budget is { Revision: 2, SalesTaxPercent: 7 }, "a torn only record does not block saving" );
}
finally { if ( Directory.Exists( folder ) ) Directory.Delete( folder, true ); }

Console.WriteLine( failures == 0 ? "CityBudgetRestart passed" : $"CityBudgetRestart: {failures} failed" );
return failures;
