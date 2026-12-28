// Offline compile for the editor check scripts (Tools/Checks/Run.sh --dry), with the engine's own compiler.
//   SnipCheck build <out folder>                 compile Code/ (client) from the repo root and keep the assemblies
//   SnipCheck check <assembly folder> <snippets> compile every *.cs run_csharp body in <snippets> against them
// Exit code: 0 clean, 1 compile errors, 2 setup problems.
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

var managed = AppContext.GetData( "DrnEditorCompile.Managed" ) as string;
if ( string.IsNullOrEmpty( managed ) || !Directory.Exists( managed ) )
{
	Console.Error.WriteLine( $"Engine assemblies not found at '{managed}'. Pass -p:SboxGame=<s&box install folder> to dotnet build." );
	return 2;
}
AssemblyLoadContext.Default.Resolving += ( context, name ) =>
{
	var path = Path.Combine( managed, name.Name + ".dll" );
	return File.Exists( path ) ? context.LoadFromAssemblyPath( path ) : null;
};

if ( args.Length == 2 && args[0] == "build" ) return await Entry.Build( args[1] );
if ( args.Length == 3 && args[0] == "check" ) return Entry.Check( args[2], args[1] );
Console.Error.WriteLine( "Usage: SnipCheck build <out folder> | check <assembly folder> <snippet folder>" );
return 2;

// Kept out of top-level code so no engine type is touched before the resolver is installed.
static class Entry
{
	[MethodImpl( MethodImplOptions.NoInlining )]
	public static async Task<int> Build( string save )
	{
		var settings = new Sandbox.Compiler.Configuration();
		settings.Clean();
		settings.IgnoreFolders.Add( "editor" );
		settings.IgnoreFolders.Add( "unittest" );
		using var group = new Sandbox.CompileGroup( "DRN checks" );
		Sandbox.CompileGroup.SuppressBuildNotifications = true;
		group.PrintErrorsInConsole = false;
		var compiler = group.CreateCompiler( "local.darkrp_next", Path.GetFullPath( "Code" ), settings );
		compiler.GeneratedCode.AppendLine( "global using Microsoft.AspNetCore.Components;" );
		compiler.GeneratedCode.AppendLine( "global using Microsoft.AspNetCore.Components.Rendering;" );
		compiler.GeneratedCode.AppendLine( "global using static Sandbox.Internal.GlobalGameNamespace;" );
		await group.BuildAsync();
		var errors = (group.BuildResult.Diagnostics ?? new()).Where( d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error ).ToList();
		foreach ( var d in errors.Take( 20 ) ) Console.WriteLine( d );
		if ( errors.Count > 0 || !compiler.BuildSuccess ) { Console.WriteLine( $"Code/ did not compile: {errors.Count} errors" ); return 1; }
		Directory.CreateDirectory( save );
		var n = 0;
		foreach ( var o in group.BuildResult.Output ) File.WriteAllBytes( Path.Combine( save, $"game{n++}.gamedll" ), o.AssemblyData );
		Console.WriteLine( $"Code/ compiled: {n} assemblies in {save}" );
		return 0;
	}

	[MethodImpl( MethodImplOptions.NoInlining )]
	public static int Check( string snippets, string dlls ) => Snips.Check( snippets, Directory.GetFiles( dlls, "*.gamedll" ).Select( File.ReadAllBytes ).ToArray() ) ? 0 : 1;
}
