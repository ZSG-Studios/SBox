// Added to every suite by Directory.Build.props: temporary files a suite writes go to .data_drn/tmp/qa, not %TEMP%.
// A runner that already points TEMP somewhere under .data_drn (Tools/Test-All.ps1) is left alone.
internal static class DrnDataFolder
{
	[global::System.Runtime.CompilerServices.ModuleInitializer]
	internal static void Redirect() => Set( Here() );

	private static string Here( [global::System.Runtime.CompilerServices.CallerFilePath] string file = "" ) => file;

	private static void Set( string source )
	{
		var current = global::System.Environment.GetEnvironmentVariable( "TEMP" ) ?? "";
		if ( current.Replace( '/', '\\' ).Contains( "\\.data_drn\\" ) ) return;
		var repo = global::System.IO.Path.GetDirectoryName( global::System.IO.Path.GetDirectoryName( source )! )!;
		// A copy of the project inside .data_drn uses the real folder, as Tools/DataRoot.ps1 does.
		var inside = repo.Replace( '/', '\\' ).IndexOf( "\\.data_drn\\", global::System.StringComparison.OrdinalIgnoreCase );
		if ( inside >= 0 ) repo = repo[..inside];
		var data = global::System.IO.Path.Combine( repo, ".data_drn" );
		var tmp = global::System.IO.Path.Combine( data, "tmp", "qa" );
		global::System.IO.Directory.CreateDirectory( tmp );
		global::System.Environment.SetEnvironmentVariable( "TMP", tmp );
		global::System.Environment.SetEnvironmentVariable( "TEMP", tmp );
		// A fixture there is not part of the repository around it.
		global::System.Environment.SetEnvironmentVariable( "GIT_CEILING_DIRECTORIES", data );
	}
}
