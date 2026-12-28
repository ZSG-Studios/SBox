// A setting nobody reads does nothing for the player who changes it.
using System.Text.RegularExpressions;

return GuardedRunner.Run( () =>
{
	var root = Path.Combine( AppContext.BaseDirectory, "rp" );
	var files = Directory.GetFiles( root, "*", SearchOption.AllDirectories );
	var model = File.ReadAllText( files.Single( f => f.EndsWith( "DrnPlayerSettings.Model.cs" ) ) );
	var owned = Regex.Matches( model, "Owned\\( \"((?:hud|notify|crosshair)\\.[A-Za-z]+)\"" ).Select( m => m.Groups[1].Value ).ToArray();
	if ( owned.Length < 7 ) throw new Exception( "found only " + owned.Length + " settings to check" );
	var code = string.Join( "\n", files.Where( f => !f.EndsWith( "DrnPlayerSettings.Model.cs" ) ).Select( File.ReadAllText ) );
	var dead = owned.Where( id => !code.Contains( $"Effective( \"{id}\" )" ) && !code.Contains( $"Percent( \"{id}\" )" ) ).ToArray();
	if ( dead.Length > 0 ) throw new Exception( "offered but never read: " + string.Join( ", ", dead ) );
	Console.WriteLine( $"SettingsUsed passed {owned.Length} checks." );
} );
