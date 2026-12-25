// U2-08: real server capacity only, no invented storage limit (UI-Plan section 10).
using System.Text.RegularExpressions;
using DarkRPNext;
using DarkRPNext.Client;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}

var me = new Connection();
Connection.All.Add( me );
GameManager.Local = Rpc.Caller = me;
var page = new DrnInventoryPage();

Profile Carrying( int kinds, int each = 3 ) => new( 1001 )
{
	Inventory = Enumerable.Range( 0, kinds ).ToDictionary( i => $"qa.item{i}", _ => each ),
};
string Shown( int kinds, int each, int maxStacks, int maxUnits )
{
	RpConfig.Current = new() { MaxInventoryStacks = maxStacks, MaxInventoryUnits = maxUnits };
	Accounts.All[me.Id] = Carrying( kinds, each );
	page.Refresh();
	return page.Subtitle;
}

Check( page.Subtitle == "2 items", "no capacity is shown before the host answers" );
page.Refresh();
Check( page.Subtitle == "2 items", "nor when the host has no profile for the player" );

// No configured limit, the shipped default: no limit is shown.
Check( Shown( 2, 500, 0, 0 ) == "2 items", "a host with no limit shows none" );
Check( Shown( 4096, 1, 0, 0 ) == "2 items", "and never calls a large inventory full" );
Check( ReferenceEquals( GameManager.Current.SentTo, me ), "the answer is addressed to the asking player" );

// The owner's limits: the line stays a plain count until either is three quarters full.
Check( Shown( 2, 500, 10, 0 ) == "2 items" && Shown( 2, 500, 0, 5000 ) == "2 items", "plenty of room is not spelled out" );
Check( Shown( 7, 1, 10, 0 ) == "2 items", "just under three quarters of the kinds" );
Check( Shown( 8, 1, 10, 0 ) == "2 items · 8 of 10 kinds", "kinds carried against the kind limit" );
Check( Shown( 2, 3750, 0, 10000 ) == "2 items · 7,500 of 10,000 units", "units carried against the unit limit" );
Check( Shown( 2, 8, 4, 20 ) == "2 items · 2 of 4 kinds · 16 of 20 units", "both are shown once either is close" );
Check( Shown( 9, 1, 10, 0 ) == "2 items · 9 of 10 kinds · nearly full", "nearly full from nine tenths of the kinds" );
Check( Shown( 2, 9, 10, 20 ) == "2 items · 2 of 10 kinds · 18 of 20 units · nearly full", "or of the units" );
Check( Shown( 10, 1, 10, 100 ) == "2 items · 10 of 10 kinds · 10 of 100 units · full", "full at the kind limit" );
Check( Shown( 2, 10, 10, 20 ) == "2 items · 2 of 10 kinds · 20 of 20 units · full", "or at the unit limit, with kinds to spare" );
Check( Shown( 12, 1, 10, 0 ) == "2 items · 12 of 10 kinds · full", "a lowered limit shows what is still held" );

// Off the dedicated server nothing answers, and the old figure is dropped rather than guessed.
Application.IsDedicatedServer = false;
page.Refresh();
RealTime.NowDouble += 7;
page.Tick();
Check( page.Subtitle == "2 items", "with no answer the figure goes away" );
Application.IsDedicatedServer = true;

// The editor's test figure counts only inside the dev session.
DrnInventoryBrowser.DevCapacityUsed = 4000;
Check( Shown( 2, 3, 0, 0 ) == "2 items", "a test figure is ignored outside the dev session" );
DrnDevSession.Active = true;
Check( Shown( 2, 3, 0, 0 ) == "2 items · 4,000 of 4,096 kinds · nearly full", "and shows against the sample limit inside it" );

// The page draws what is carried and nothing else: no padded empty cells, no bar or second figure.
var razor = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "page.razor" ) );
var grid = Regex.Match( razor, @"(?s)<div class=""drn-item-grid"">.*?\n\t*</div>\r?\n" ).Value;
var loops = Regex.Matches( grid, @"@(for|foreach|while)\s*\(([^)]*)\)" ).Select( m => m.Groups[2].Value.Trim() ).ToList();
Check( loops.SequenceEqual( new[] { "var held in weapons", "var item in rows" } ), "the item grid draws the carried weapons and the host's rows only" );
Check( Regex.Matches( grid, "<DrnItemTile" ).Count == 2 && !grid.Contains( "Empty=@" ), "no empty slots are drawn" );
Check( razor.Contains( "Subtitle=@ItemsLine( rows.Count, weapons.Length )" ) && !Regex.IsMatch( razor, @"DrnProgress|DrnBar\b|DrnMeter|capacity[A-Za-z]*\s*/" ),
	"the items line is the only capacity on the page" );

Console.WriteLine( failed == 0 ? $"InventoryCapacity passed {passed} checks" : $"InventoryCapacity: {failed} failed, {passed} passed" );
return failed == 0 ? 0 : 1;
