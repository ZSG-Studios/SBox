using System.Text.RegularExpressions;

var root = args.Length > 0 ? args[0] : Path.Combine( AppContext.BaseDirectory, "sources" );
var attribute = new Regex( @"^\s*\[(?:Rpc\.|ConCmd\b)" );
var passed = 0;
var failed = 0;
foreach ( var file in Directory.EnumerateFiles( root, "*", SearchOption.AllDirectories )
	.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) ) )
{
	var lines = File.ReadAllLines( file );
	for ( var i = 0; i < lines.Length; i++ )
	{
		if ( !attribute.IsMatch( lines[i] ) ) continue;
		// The declaration: the first later line (or the rest of this one) that isn't blank, a comment, a directive or another attribute.
		var declaration = lines[i][(lines[i].LastIndexOf( ']' ) + 1)..].Trim();
		for ( var j = i + 1; declaration.Length == 0 && j < lines.Length; j++ )
		{
			var next = lines[j].Trim();
			if ( next.Length == 0 || next.StartsWith( "//" ) || next.StartsWith( '#' ) || next.StartsWith( '[' ) ) continue;
			declaration = next;
		}
		var bare = declaration.EndsWith( ';' ) && !declaration.Contains( "=>" );
		if ( declaration.Length > 0 && !bare ) { passed++; continue; }
		failed++;
		Console.WriteLine( $"FAIL {Path.GetRelativePath( root, file )}:{i + 1}: {lines[i].Trim()} is on '{declaration}'" );
	}
}
if ( passed < 50 ) { failed++; Console.WriteLine( $"FAIL only {passed} RPCs and commands found" ); }
Console.WriteLine( $"{passed} passed, {failed} failed" );
return failed == 0 ? 0 : 1;
