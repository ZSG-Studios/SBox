// H2-18, the result types half of "standard verbs, typed results". ApiNaming covers the verbs and events.
using System.Text.RegularExpressions;

var passed = 0;
var failed = 0;
void Check( bool ok, string what )
{
	if ( ok ) { passed++; return; }
	failed++;
	Console.WriteLine( "FAIL " + what );
}

var sources = Directory.GetFiles( args.Length > 0 ? args[0] : Path.Combine( AppContext.BaseDirectory, "sources" ), "*.cs" )
	.Select( path => (File: Path.GetFileName( path ), Text: File.ReadAllText( path )) ).ToArray();
var method = new Regex( @"^[ \t]*public static (?:(?:async|new|partial|unsafe) )*(?!class\b|record\b|readonly\b|event\b)(?<type>[^=;(){}\r\n]*?(?:\([^()\r\n]*\)[^=;(){}\r\n]*?)?)[ \t]+(?<name>[A-Z]\w*)(?:<[\w, ]+>)?\(", RegexOptions.Multiline );
var methods = sources.SelectMany( s => method.Matches( s.Text ).Select( m => (s.File, Type: m.Groups["type"].Value.Trim(), Name: m.Groups["name"].Value) ) ).ToArray();
Check( methods.Length > 400, $"the method pattern still finds the API ({methods.Length})" );

// A bare number or string says nothing about why an action failed, so only reads may return one.
// The named ones are older reads (Api.md "Naming") and the count of rows an unregister removed.
var reads = new HashSet<string>( StringComparer.Ordinal ) { "MayorAccount", "CustodySecondsLeft", "UnregisterAddon" };
var primitive = new Regex( @"^(?:string|int|uint|long|ulong|short|byte|float|double|decimal|char)\??$" );
var mutable = new Regex( @"(?:^|\.)(?:List|Dictionary|HashSet|Queue|Stack)<|\[\]\??$" );
var values = 0;
foreach ( var m in methods )
{
	if ( primitive.IsMatch( m.Type ) )
	{
		values++;
		Check( m.Name.StartsWith( "Get" ) || reads.Contains( m.Name ), $"{m.File}: {m.Name} is an action returning a bare {m.Type}" );
	}
	Check( !mutable.IsMatch( m.Type ), $"{m.File}: {m.Name} hands out a mutable {m.Type}" );
	// A request is answered later by a reply event; what it returns only says whether it was sent.
	if ( m.Name.StartsWith( "Request" ) )
		Check( m.Type is "bool" or "void", $"{m.File}: {m.Name} returns {m.Type}, not bool or void" );
}
Check( values > 0, "value-returning reads found" );
foreach ( var name in reads )
	Check( methods.Any( m => m.Name == name ), $"{name} is listed as a read but no longer exists" );

Console.WriteLine( $"{passed} passed, {failed} failed ({methods.Length} methods, {values} bare values)" );
return failed == 0 ? 0 : 1;
