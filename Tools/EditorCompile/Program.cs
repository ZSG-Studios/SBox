// Editor-equivalent compile of Code/ with the Steam s&box engine's own compiler (read-only use of bin/managed).
// Usage (from the repo root):
//   dotnet run --project Tools/EditorCompile -- [--side client|server|both] [--code Code] [--warnings]
// Exit code: 0 when every requested side has no errors, 1 otherwise, 2 on setup problems.
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

var managed = AppContext.GetData( "DrnEditorCompile.Managed" ) as string;
if ( string.IsNullOrEmpty( managed ) || !Directory.Exists( managed ) )
{
	Console.Error.WriteLine( $"Engine assemblies not found at '{managed}'. Pass -p:SboxGame=<s&box install folder> to dotnet run." );
	return 2;
}

// Resolve every engine assembly (Sandbox.*, Roslyn, Razor, generator) from the engine folder, so the
// compile uses exactly the versions the editor loads.
AssemblyLoadContext.Default.Resolving += ( context, name ) =>
{
	var path = Path.Combine( managed, name.Name + ".dll" );
	return File.Exists( path ) ? context.LoadFromAssemblyPath( path ) : null;
};

string side = "both", code = "Code";
bool warnings = false;
for ( int i = 0; i < args.Length; i++ )
{
	switch ( args[i] )
	{
		case "--side" when i + 1 < args.Length: side = args[++i]; break;
		case "--code" when i + 1 < args.Length: code = args[++i]; break;
		case "--warnings": warnings = true; break;
		default:
			Console.Error.WriteLine( $"Unknown argument {args[i]}" );
			return 2;
	}
}
if ( side is not ("client" or "server" or "both") || !Directory.Exists( code ) )
{
	Console.Error.WriteLine( "Expected --side client|server|both and an existing --code folder (run from the repo root)." );
	return 2;
}

int failed = 0;
foreach ( var s in side == "both" ? new[] { "client", "server" } : new[] { side } )
	failed += await EditorBuild.Run( Path.GetFullPath( code ), s == "server", warnings ) ? 0 : 1;
return failed == 0 ? 0 : 1;

static class EditorBuild
{
	// Kept out of top-level code so no engine type is touched before the resolver is installed.
	[MethodImpl( MethodImplOptions.NoInlining )]
	internal static async Task<bool> Run( string codePath, bool server, bool showWarnings )
	{
		var label = server ? "server" : "client";
		// Mirrors Project.Compiling.cs for a "game" project: default settings, editor/unittest ignored,
		// SERVER added for the dedicated server, and the three global usings.
		var settings = new Sandbox.Compiler.Configuration();
		settings.Clean();
		settings.IgnoreFolders.Add( "editor" );
		settings.IgnoreFolders.Add( "unittest" );
		if ( server ) settings.DefineConstants += ";SERVER";

		using var group = new Sandbox.CompileGroup( "DRN offline " + label );
		Sandbox.CompileGroup.SuppressBuildNotifications = true;
		group.PrintErrorsInConsole = false;
		var compiler = group.CreateCompiler( "local.darkrp_next", codePath, settings );
		compiler.GeneratedCode.AppendLine( "global using Microsoft.AspNetCore.Components;" );
		compiler.GeneratedCode.AppendLine( "global using Microsoft.AspNetCore.Components.Rendering;" );
		compiler.GeneratedCode.AppendLine( "global using static Sandbox.Internal.GlobalGameNamespace;" );

		await group.BuildAsync();

		var diagnostics = group.BuildResult.Diagnostics ?? new();
		var errors = diagnostics.Where( d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error ).ToList();
		// Inherited Sandbox code (Code/ outside Code/Roleplay) stays unedited, so its warnings are listed apart and not counted.
		bool Inherited( Microsoft.CodeAnalysis.Diagnostic d ) => d.Location.GetLineSpan().Path is { Length: > 0 } p
			&& !Relative( codePath, p ).Replace( '\\', '/' ).StartsWith( "Roleplay/", StringComparison.OrdinalIgnoreCase );
		var allWarnings = diagnostics.Where( d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Warning ).ToList();
		var warnings = allWarnings.Where( d => !Inherited( d ) ).ToList();
		var inherited = allWarnings.Count - warnings.Count;
		foreach ( var d in errors.Concat( showWarnings ? allWarnings : Enumerable.Empty<Microsoft.CodeAnalysis.Diagnostic>() )
			.OrderBy( d => d.Location.GetLineSpan().Path ).ThenBy( d => d.Location.GetLineSpan().StartLinePosition.Line ) )
		{
			var span = d.Location.GetLineSpan();
			var path = string.IsNullOrEmpty( span.Path ) ? "" : $"{Relative( codePath, span.Path )}({span.StartLinePosition.Line + 1},{span.StartLinePosition.Character + 1}): ";
			Console.WriteLine( $"[{label}] {path}{(d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Warning && Inherited( d ) ? "inherited " : "")}{d.Severity.ToString().ToLowerInvariant()} {d.Id}: {d.GetMessage()}" );
		}
		var ok = errors.Count == 0 && compiler.BuildSuccess;
		// Razor coverage: every .razor outside the ignored folders goes through Sandbox.Razor in this compile.
		var razor = Directory.EnumerateFiles( codePath, "*.razor", SearchOption.AllDirectories )
			.Count( f => !Path.GetRelativePath( codePath, f ).Split( Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar )
				.Any( part => settings.IgnoreFolders.Contains( part, StringComparer.OrdinalIgnoreCase ) ) );
		Console.WriteLine( $"[{label}] editor compile {(ok ? "succeeded" : "FAILED")}: {errors.Count} errors, {warnings.Count} warnings{(inherited > 0 ? $" (+{inherited} inherited, not counted)" : "")}, {razor} .razor files through Sandbox.Razor" );
		return ok;
	}

	static string Relative( string root, string path )
	{
		try { return Path.IsPathRooted( path ) ? Path.GetRelativePath( root, path ) : path; }
		catch ( ArgumentException ) { return path; }
	}
}
