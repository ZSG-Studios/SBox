// U5-20: a second machine, or one holding an old copy, cannot overwrite a newer saved layout.
using DarkRPNext;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}
const long Account = 1001;
string Cells( string raw ) => DrnLayout.Decode( raw ) is { } layout ? $"{layout[0]},{layout[1]}" : "unreadable";

var game = new GameManager();
var desk = game.Join( Account );
var opened = game.Send( desk, 0, "read" );
Check( opened is { Version: 0 }, "a new account opens at version 0" );
var first = game.Send( desk, 0, "assign", 0, "i:food.apple" );
Check( first is { Version: 1, Status: "Saved" }, "the first machine saves" );

var laptop = game.Join( Account );
var seen = game.Send( laptop, 0, "read" );
Check( seen.Version == 1 && seen.Layout == first.Layout, "the second machine reads the first one's layout" );
var newer = game.Send( laptop, 1, "assign", 1, "i:food.bread" );
Check( newer is { Version: 2, Status: "Saved" } && Cells( newer.Layout ) == "i:food.apple,i:food.bread", "the second machine saves on top" );

foreach ( var operation in new[] { "assign", "clear", "swap", "reset", "reset-all" } )
{
	var refused = game.Send( desk, 1, operation, 0, "i:food.bread" );
	Check( refused.Status == "Layout changed on another device" && refused.Version == 2 && refused.Layout == newer.Layout,
		$"a stale {operation} is refused and answered with the newer layout" );
	Check( DrnLayoutStore.TryRead( Account, out var version, out var raw ) && version == 2 && raw == newer.Layout,
		$"and the stale {operation} wrote nothing" );
}
Check( game.Send( desk, 3, "clear", 0 ).Status == "Layout changed on another device", "a version from the future is refused too" );

var caughtUp = game.Send( desk, 2, "clear", 0 );
Check( caughtUp is { Version: 3, Status: "Saved" } && Cells( caughtUp.Layout ) == ",i:food.bread", "with the newer version the edit goes through" );

var restarted = new GameManager();
var after = restarted.Send( restarted.Join( Account ), 0, "read" );
Check( after.Version == 3 && after.Layout == caughtUp.Layout, "a restarted host serves the last saved layout" );
Check( restarted.Send( restarted.Join( Account ), 2, "clear", 1 ).Status == "Layout changed on another device", "and still refuses the old version" );

Console.WriteLine( $"LayoutDevices: {passed} passed, {failed} failed" );
return failed == 0 ? 0 : 1;
