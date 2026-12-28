using System.Text.RegularExpressions;
using DarkRPNext;

var passed = 0;
var failed = 0;
void Check( bool ok, string what )
{
	if ( ok ) { passed++; return; }
	failed++;
	Console.WriteLine( "FAIL " + what );
}

var sources = Directory.GetFiles( Path.Combine( AppContext.BaseDirectory, "sources" ), "*.cs" )
	.Select( path => (File: Path.GetFileName( path ), Text: File.ReadAllText( path )) ).ToArray();
Check( sources.Length > 50, "API sources were copied beside the suite" );

// A method declaration: "public static <return type> Name(" or "Name<T>(". Types, fields and properties don't match.
var method = new Regex( @"^[ \t]*public static (?:(?:async|new|partial|unsafe) )*(?!class\b|record\b|readonly\b|event\b)(?<type>[^=;(){}\r\n]*?(?:\([^()\r\n]*\)[^=;(){}\r\n]*?)?)[ \t]+(?<name>[A-Z]\w*)(?:<[\w, ]+>)?\(", RegexOptions.Multiline );
var methods = sources.SelectMany( s => method.Matches( s.Text ).Select( m => (s.File, Type: m.Groups["type"].Value.Trim(), Name: m.Groups["name"].Value) ) ).ToArray();
Check( methods.Length > 400, $"the method pattern still finds the API ({methods.Length})" );

// Reads, checks, requests, contributions, observers, then the plain verbs for actions. A new verb is added here on purpose.
var verbs = new HashSet<string>( StringComparer.Ordinal )
{
	"Get", "Try", "Can", "Is", "Has", "Request", "Register", "Unregister", "Observe",
	"Accept", "Appoint", "Cancel", "Capture", "Classify", "Close", "Dismiss", "Draw", "Filter", "Join", "Leave", "Open",
	"Parse", "Pause", "Protect", "Read", "Reset", "Resume", "Search", "Send", "Set", "Start", "Stop", "Use", "Withdraw",
};
// Older reads named for the value they return (Api.md "Naming"), and two command or frame helpers. No new ones.
var older = new HashSet<string>( StringComparer.Ordinal )
{
	"MayorAccount", "Emergency", "CustodySecondsLeft", "LockdownBlocksSpawning", "LockdownLocksCityDoors",
	"AddonsCommand", "OpenedThisFrame",
};
foreach ( var m in methods )
{
	var verb = Regex.Match( m.Name, "^[A-Z][a-z]*" ).Value;
	Check( verbs.Contains( verb ) || older.Contains( m.Name ), $"{m.File}: {m.Name} does not start with a standard verb" );
	Check( m.Type is not ("object" or "dynamic") && !m.Type.Contains( ", object>" ), $"{m.File}: {m.Name} returns an untyped {m.Type}" );
}
foreach ( var name in older )
	Check( methods.Any( m => m.Name == name ), $"{name} is listed as an older name but no longer exists" );

// Events: observers are named for something that already happened. Four older names keep a past-tense twin.
static bool Past( string name ) => name.EndsWith( "ed" ) || name.EndsWith( "Paid" ) || name.EndsWith( "Sent" ) || name.EndsWith( "Sold" );
var twins = new Dictionary<string, string>
{
	["SalaryPayments"] = "SalaryPaid", ["Purchases"] = "ProductPurchased", ["JobChanges"] = "JobChanged",
	["Deliveries"] = "DeliveryCompleted", ["CustodyChanges"] = "CustodyChanged",
};
var observed = methods.Select( m => Regex.Match( m.Name, "^(?:TryObserve|Observe)(.+)$" ) ).Where( m => m.Success )
	.Select( m => m.Groups[1].Value ).Distinct().ToArray();
Check( observed.Length >= 5, "observers found" );
foreach ( var name in observed )
	Check( Past( name ) || (twins.TryGetValue( name, out var twin ) && observed.Contains( twin )) || name.StartsWith( "Mayor" )
		|| name == "ReviewedDiscard", // watches the reply to one request the caller sends, not an event
		$"event {name} is not past tense and has no past-tense twin" );
foreach ( var s in sources )
	foreach ( Match m in Regex.Matches( s.Text, @"(?:public|internal) static event [^;{=\r\n]+[ \t](\w+)" ) )
		Check( Past( m.Groups[1].Value ), $"{s.File}: event {m.Groups[1].Value} is not past tense" );

// IDs: lowercase pack.name, 32 characters a part.
foreach ( var id in new[] { "bindery.bookmark", "a.b", "pack_1.name_2", new string( 'a', 32 ) + "." + new string( 'b', 32 ) } )
	Check( AddonMetadata.ValidId( id ), "accepts " + id );
foreach ( var id in new[] { null, "", "bookmark", "Bindery.bookmark", "bindery.Bookmark", "bindery-x.a", "1a.b", "_a.b", "a.b.c",
	"a.", ".b", "a b.c", new string( 'a', 33 ) + ".b" } )
	Check( !AddonMetadata.ValidId( id ), "refuses " + (id ?? "null") );

Console.WriteLine( $"{passed} passed, {failed} failed ({methods.Length} methods, {observed.Length} observed events)" );
return failed == 0 ? 0 : 1;
