// Source checks: the editor's stand-in Places directory lists the same service companies as its stand-in Services page,
// and a failed ATM activity load says so beside its Retry. Nothing is drawn or run.
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	static string Root( [CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );
	string Read( string path ) => File.ReadAllText( Path.Combine( Root(), "Code/Roleplay", path ) );

	var directory = Read( "Modules/Business/Shared/GameManager.Business.Dev.cs" );
	foreach ( var id in new[] { "drn.taxi", "drn.mechanic", "drn.courier" } )
		Check( Regex.IsMatch( directory, "new DrnBusinessDirectoryRow\\( \"" + Regex.Escape( id ) + "\",[^\\n]*DrnBusinessGroup\\.Service" ), "stand-in directory lists " + id );

	Check( Regex.IsMatch( Read( "Client/Interface/Pages/Payments/DrnAtmScreen.razor" ),
		"Activity didn't load</div>\\s*<button[^\\n]*Retry activity" ), "the ATM activity error has a message above Retry" );

	Console.WriteLine( $"StandInRows: {passed} checks passed" );
} );
