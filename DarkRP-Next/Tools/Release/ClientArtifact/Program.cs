// Client artifact check: build the client the way the publisher does and prove it carries no server implementation.
// Usage (from the repo root, normally through Tools/Release/Test-ClientArtifact.ps1):
//   dotnet run --project Tools/Release/ClientArtifact -- --out <folder> [--code Code] [--keep-disabled-text]
//   dotnet run --project Tools/Release/ClientArtifact -- --out <folder> --scan-assembly <client.dll> [--scan-text <file>]
// --keep-disabled-text builds without the publisher's StripDisabledTextTrivia: the archive then keeps the text of
//   #if SERVER blocks, so the check must FAIL. Test-ClientArtifact.ps1 -Mutant uses it to prove the scanner works.
// --scan-assembly / --scan-text skip the build and scan a given assembly or text file (QA's hook for planted leaks).
// --clean-client <file.cll> recompiles a shipped code archive on its own, in a fresh compiler with no source folder,
//   the way a clean client compiles a downloaded package. Exit 0 when it builds.
//   Add --readers "a.csx;b.csx" [--code Code] to compile public addon scripts against that archive alone.
// Exit code: 0 clean, 1 markers found or build failed, 2 setup problems.
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

var managed = AppContext.GetData( "DrnClientArtifact.Managed" ) as string;
if ( string.IsNullOrEmpty( managed ) || !Directory.Exists( managed ) )
{
	Console.Error.WriteLine( $"Engine assemblies not found at '{managed}'. Pass -p:SboxGame=<s&box install folder>." );
	return 2;
}
AssemblyLoadContext.Default.Resolving += ( context, name ) =>
{
	var path = Path.Combine( managed, name.Name + ".dll" );
	return File.Exists( path ) ? context.LoadFromAssemblyPath( path ) : null;
};

var options = new Options();
for ( int i = 0; i < args.Length; i++ )
{
	switch ( args[i] )
	{
		case "--code" when i + 1 < args.Length: options.Code = args[++i]; break;
		case "--out" when i + 1 < args.Length: options.Out = args[++i]; break;
		case "--keep-disabled-text": options.KeepDisabledText = true; break;
		case "--scan-assembly" when i + 1 < args.Length: options.ScanAssembly = args[++i]; break;
		case "--scan-text" when i + 1 < args.Length: options.ScanText = args[++i]; break;
		case "--clean-client" when i + 1 < args.Length: options.CleanClient = args[++i]; break;
		case "--readers" when i + 1 < args.Length: options.Readers = args[++i]; break;
		case "--game-namespaces" when i + 1 < args.Length: options.GameNamespaces = args[++i]; break;
		default:
			Console.Error.WriteLine( $"Unknown argument {args[i]}" );
			return 2;
	}
}
if ( options.Out is null || !Directory.Exists( options.Code ) )
{
	Console.Error.WriteLine( "Expected --out <folder> and an existing --code folder (run from the repo root)." );
	return 2;
}
Directory.CreateDirectory( options.Out );
if ( options.CleanClient is not null ) return await CleanClient.Run( options );
return await Check.Run( options );

sealed class Options
{
	public string Code = "Code";
	public string Out;
	public bool KeepDisabledText;
	public string ScanAssembly;
	public string ScanText;
	public string CleanClient;
	public string Readers;
	// Extra game namespaces a reader may use (an operator adapter compiled into the game, say), separated by ";".
	public string GameNamespaces;
}

static class Check
{
	[MethodImpl( MethodImplOptions.NoInlining )]
	internal static async Task<int> Run( Options o )
	{
		var codePath = Path.GetFullPath( o.Code );
		var markers = Markers.Collect( codePath );
		File.WriteAllLines( Path.Combine( o.Out, "server-markers.txt" ),
			markers.Names.Order( StringComparer.Ordinal ).Select( n => "name  " + n )
			.Concat( markers.Strings.Order( StringComparer.Ordinal ).Select( s => "string  " + s ) ) );
		Console.WriteLine( $"[client-artifact] {markers.ServerFiles} *.Server.cs files and {markers.ServerBlocks} #if SERVER files give {markers.Names.Count} server-only names and {markers.Strings.Count} server-only strings" );
		if ( markers.Names.Count == 0 )
		{
			Console.WriteLine( "[client-artifact] FAILED: no server markers found; the marker scan is broken." );
			return 1;
		}

		byte[] assembly;
		var archiveText = new List<(string Path, string Text)>();
		if ( o.ScanAssembly is not null || o.ScanText is not null )
		{
			assembly = o.ScanAssembly is null ? null : File.ReadAllBytes( o.ScanAssembly );
			if ( o.ScanText is not null ) archiveText.Add( (o.ScanText, File.ReadAllText( o.ScanText )) );
		}
		else
		{
			var built = await Build( codePath, o.KeepDisabledText );
			if ( built is null ) return 1;
			assembly = built.AssemblyData;
			File.WriteAllBytes( Path.Combine( o.Out, "darkrp_next.client.dll" ), assembly );
			// GetArchiveBytes is internal: the same bytes the engine writes as the .cll next to the .dll.
			var bytes = (byte[])typeof( Sandbox.CompilerOutput ).GetMethod( "GetArchiveBytes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, Type.EmptyTypes )?.Invoke( built, null );
			if ( bytes is not null ) File.WriteAllBytes( Path.Combine( o.Out, "darkrp_next.client.cll" ), bytes );
			var trees = built.Archive?.SyntaxTrees ?? new();
			foreach ( var tree in trees ) archiveText.Add( (Relative( codePath, tree.FilePath ), tree.GetText().ToString()) );
			File.WriteAllLines( Path.Combine( o.Out, "client-archive-files.txt" ), archiveText.Select( a => a.Path ).Order( StringComparer.Ordinal ) );
			Console.WriteLine( $"[client-artifact] client build: {assembly.Length:N0} byte assembly, {bytes?.Length ?? 0:N0} byte code archive, {archiveText.Count} archived sources{(o.KeepDisabledText ? " (disabled #if text KEPT: mutant run)" : "")}" );
			if ( archiveText.Count == 0 )
			{
				Console.WriteLine( "[client-artifact] FAILED: the build produced no code archive to inspect." );
				return 1;
			}
		}

		var hits = new List<string>();
		if ( assembly is not null ) hits.AddRange( ScanAssembly( assembly, markers ) );
		var stats = new Stats();
		foreach ( var (path, text) in archiveText ) hits.AddRange( ScanText( path, text, markers, stats ) );
		if ( archiveText.Count > 0 ) Console.WriteLine( $"[client-artifact] archive: {stats.ServerStubs} *.Server.cs entries (must be empty stubs), {stats.DisabledBlocks} disabled #if blocks left in" );

		File.WriteAllLines( Path.Combine( o.Out, "client-artifact-hits.txt" ), hits );
		foreach ( var hit in hits.Take( 40 ) ) Console.WriteLine( "[client-artifact] " + hit );
		if ( hits.Count > 40 ) Console.WriteLine( $"[client-artifact] ... {hits.Count - 40} more in client-artifact-hits.txt" );
		Console.WriteLine( hits.Count == 0
			? "[client-artifact] PASSED: no server files, names or strings in the client assembly or code archive"
			: $"[client-artifact] FAILED: {hits.Count} server markers in the client artifact" );
		return hits.Count == 0 ? 0 : 1;
	}

	[MethodImpl( MethodImplOptions.NoInlining )]
	static async Task<Sandbox.CompilerOutput> Build( string codePath, bool keepDisabledText )
	{
		// Mirrors Editor.ProjectPublisher.Compile for a game: no SERVER, editor/unittest ignored, disabled text stripped,
		// the three global usings. The engine's Configuration leaves *.Server.cs out without SERVER.
		var settings = new Sandbox.Compiler.Configuration();
		settings.Clean();
		settings.IgnoreFolders.Add( "editor" );
		settings.IgnoreFolders.Add( "unittest" );
		// StripDisabledTextTrivia is internal; the publisher sets it, so set it the same way (boxed: Configuration may be a struct).
		object boxed = settings;
		var strip = typeof( Sandbox.Compiler.Configuration ).GetProperty( "StripDisabledTextTrivia", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic )
			?? throw new InvalidOperationException( "This engine has no Configuration.StripDisabledTextTrivia; update the client artifact check." );
		strip.SetValue( boxed, !keepDisabledText );
		settings = (Sandbox.Compiler.Configuration)boxed;

		using var group = new Sandbox.CompileGroup( "DRN client artifact" );
		Sandbox.CompileGroup.SuppressBuildNotifications = true;
		group.PrintErrorsInConsole = false;
		var compiler = group.CreateCompiler( "local.darkrp_next", codePath, settings );
		compiler.GeneratedCode.AppendLine( "global using Microsoft.AspNetCore.Components;" );
		compiler.GeneratedCode.AppendLine( "global using Microsoft.AspNetCore.Components.Rendering;" );
		compiler.GeneratedCode.AppendLine( "global using static Sandbox.Internal.GlobalGameNamespace;" );
		await group.BuildAsync();

		var errors = (group.BuildResult.Diagnostics ?? new()).Where( d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error ).ToList();
		foreach ( var d in errors.Take( 20 ) ) Console.WriteLine( $"[client-artifact] build error {d.Id}: {d.GetMessage()} at {d.Location.GetLineSpan()}" );
		if ( errors.Count > 0 || !compiler.BuildSuccess || compiler.Output?.AssemblyData is null )
		{
			Console.WriteLine( $"[client-artifact] FAILED: client build failed ({errors.Count} errors). Run Tools/PreReport.ps1 first." );
			return null;
		}
		return compiler.Output;
	}

	internal static IEnumerable<string> ScanAssembly( byte[] bytes, Markers markers )
	{
		using var pe = new PEReader( new MemoryStream( bytes ) );
		var md = pe.GetMetadataReader();
		var names = new HashSet<string>( StringComparer.Ordinal );
		void Add( string raw )
		{
			// Compiler-generated names (<Method>b__0, <Field>k__BackingField) keep the source name inside.
			foreach ( Match m in Markers.Identifier.Matches( raw ) ) names.Add( m.Value );
		}
		foreach ( var h in md.TypeDefinitions ) Add( md.GetString( md.GetTypeDefinition( h ).Name ) );
		foreach ( var h in md.MethodDefinitions ) Add( md.GetString( md.GetMethodDefinition( h ).Name ) );
		foreach ( var h in md.FieldDefinitions ) Add( md.GetString( md.GetFieldDefinition( h ).Name ) );
		foreach ( var h in md.PropertyDefinitions ) Add( md.GetString( md.GetPropertyDefinition( h ).Name ) );
		foreach ( var h in md.EventDefinitions ) Add( md.GetString( md.GetEventDefinition( h ).Name ) );
		// A reference to a member of another assembly's type (Monitor.Exit from a lock, say) is not game code:
		// only references whose parent is not an external type reference can carry a server-only name.
		foreach ( var h in md.MemberReferences )
		{
			var mr = md.GetMemberReference( h );
			if ( mr.Parent.Kind == HandleKind.TypeReference
				&& md.GetTypeReference( (TypeReferenceHandle)mr.Parent ).ResolutionScope.Kind == HandleKind.AssemblyReference )
				continue;
			Add( md.GetString( mr.Name ) );
		}
		foreach ( var name in names.Where( markers.Names.Contains ).Order( StringComparer.Ordinal ) )
			yield return $"assembly declares or references server-only name {name} ({markers.Origin[name]})";

		var strings = new List<string>();
		var handle = MetadataTokens.UserStringHandle( 1 );
		while ( !handle.IsNil )
		{
			strings.Add( md.GetUserString( handle ) );
			handle = md.GetNextHandle( handle );
		}
		foreach ( var s in markers.Strings.Where( m => strings.Contains( m ) ).Order( StringComparer.Ordinal ) )
			yield return $"assembly has server-only string \"{s}\" ({markers.Origin[s]})";
		foreach ( var u in strings.Where( u => u.Contains( ".drn-data", StringComparison.OrdinalIgnoreCase ) ) )
			yield return $"assembly string names the private data folder: \"{u}\"";
	}

	// The archive is shipped source, so scan what a reader would get: code tokens (identifiers and string literals)
	// and any disabled #if text left in. Comments are not scanned: they never reach the assembly and word overlap
	// with ordinary prose is noise. A *.Server.cs entry is allowed only as an empty stub (no code tokens).
	static IEnumerable<string> ScanText( string path, string text, Markers markers, Stats stats )
	{
		var root = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText( text,
			new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions( Microsoft.CodeAnalysis.CSharp.LanguageVersion.Preview ).WithPreprocessorSymbols( "SANDBOX" ) ).GetRoot();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		var serverFile = path.EndsWith( ".Server.cs", StringComparison.OrdinalIgnoreCase );
		int codeTokens = 0;
		foreach ( var token in root.DescendantTokens() )
		{
			if ( token.IsKind( Microsoft.CodeAnalysis.CSharp.SyntaxKind.EndOfFileToken ) ) continue;
			codeTokens++;
			var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			if ( token.IsKind( Microsoft.CodeAnalysis.CSharp.SyntaxKind.IdentifierToken ) && markers.Names.Contains( token.ValueText ) && seen.Add( token.ValueText ) )
				yield return $"archive {path}:{line} has server-only name {token.ValueText} ({markers.Origin[token.ValueText]})";
			else if ( token.IsKind( Microsoft.CodeAnalysis.CSharp.SyntaxKind.StringLiteralToken ) )
			{
				if ( markers.Strings.Contains( token.ValueText ) )
					yield return $"archive {path}:{line} has server-only string \"{token.ValueText}\" ({markers.Origin[token.ValueText]})";
				if ( token.ValueText.Contains( ".drn-data", StringComparison.OrdinalIgnoreCase ) )
					yield return $"archive {path}:{line} names the private data folder .drn-data";
			}
		}
		if ( serverFile )
		{
			stats.ServerStubs++;
			if ( codeTokens > 0 ) yield return $"archive carries {codeTokens} code tokens from server file {path}";
		}
		foreach ( var trivia in root.DescendantTrivia().Where( t => t.IsKind( Microsoft.CodeAnalysis.CSharp.SyntaxKind.DisabledTextTrivia ) ) )
		{
			stats.DisabledBlocks++;
			var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
			foreach ( Match m in Markers.Identifier.Matches( trivia.ToString() ) )
				if ( markers.Names.Contains( m.Value ) && seen.Add( m.Value ) )
					yield return $"archive {path}:{line} keeps disabled #if text with server-only name {m.Value} ({markers.Origin[m.Value]})";
		}
	}

	internal sealed class Stats
	{
		public int ServerStubs;
		public int DisabledBlocks;
	}

	static int Line( string text, int index ) => text.AsSpan( 0, index ).Count( '\n' ) + 1;

	internal static string Relative( string root, string path )
	{
		try { return (Path.IsPathRooted( path ) ? Path.GetRelativePath( root, path ) : path).Replace( '\\', '/' ); }
		catch ( ArgumentException ) { return path; }
	}
}
