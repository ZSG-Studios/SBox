using System.Text.RegularExpressions;

var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var root = new DirectoryInfo( AppContext.BaseDirectory );
while ( root is not null && !Directory.Exists( Path.Combine( root.FullName, "Code", "Roleplay" ) ) ) root = root.Parent;
if ( root is null ) { root = new DirectoryInfo( Directory.GetCurrentDirectory() ); while ( root is not null && !Directory.Exists( Path.Combine( root.FullName, "Code", "Roleplay" ) ) ) root = root.Parent; }
var code = Path.Combine( root.FullName, "Code" );
var roleplay = Directory.GetFiles( Path.Combine( code, "Roleplay" ), "*.cs", SearchOption.AllDirectories );
string[] Using( string pattern ) => roleplay.Where( f => Regex.IsMatch( File.ReadAllText( f ), pattern ) ).Select( f => Path.GetFileName( f ) ).ToArray();
void None( string pattern, string what )
{
	var found = Using( pattern );
	Check( found.Length == 0, what + (found.Length == 0 ? "" : ": " + string.Join( ", ", found )) );
}

Check( roleplay.Length > 200, $"{roleplay.Length} DarkRP Next source files read" );
None( @"\bISaveEvents\b", "nothing hooks Sandbox's world save or load" );
None( @"\bSaveSystem\b", "nothing calls Sandbox's save system" );
None( @"\b(Scene|GameObject|go)\??\.Serialize\(", "no scene object is turned into saved data" );
None( @"\.Deserialize\(\s*(json|node|data)?Object\b|\bSceneUtility\.Spawn|\bPrefabScene\.Deserialize", "no saved object is rebuilt" );
var manager = File.ReadAllText( Path.Combine( code, "GameLoop", "GameManager.cs" ) );
Check( manager.Contains( "Global.ISaveEvents.AfterLoad" ), "loading a world is Sandbox's own code, outside DarkRP Next" );

Console.WriteLine( failures == 0 ? "TemporaryWorld passed" : $"TemporaryWorld: {failures} failed" );
return failures;
