using System.Reflection;
using System.Runtime.CompilerServices;

/// <summary>
/// Clean-client compile: load a shipped code archive (.cll) into a fresh compile group whose source folder is empty,
/// so nothing from Code/ can fill a gap, and build it with the configuration the archive carries. This is what a
/// client that only downloaded the package does with it. Several engine members used here are internal, so they are
/// reached by reflection; a missing member fails the check with a clear message instead of passing silently.
/// </summary>
static class CleanClient
{
	const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	[MethodImpl( MethodImplOptions.NoInlining )]
	internal static async Task<int> Run( Options o )
	{
		var bytes = File.ReadAllBytes( o.CleanClient );
		var archive = (Sandbox.CodeArchive)Activator.CreateInstance( typeof( Sandbox.CodeArchive ), Any, null, new object[] { bytes }, null );
		var sources = archive.SyntaxTrees?.Count ?? 0;
		var config = typeof( Sandbox.CodeArchive ).GetProperty( "Configuration", Any )?.GetValue( archive );
		var whitelist = config?.GetType().GetProperty( "Whitelist", Any )?.GetValue( config );
		var defines = config?.GetType().GetProperty( "DefineConstants", Any )?.GetValue( config ) as string ?? "";
		Console.WriteLine( $"[clean-client] archive {Path.GetFileName( o.CleanClient )}: {bytes.Length:N0} bytes, {sources} sources, compiler '{archive.CompilerName}', whitelist {whitelist}, defines '{defines}'" );
		if ( defines.Split( ';' ).Any( d => d.Trim() == "SERVER" ) )
		{
			Console.WriteLine( "[clean-client] FAILED: the archive was built with SERVER defined" );
			return 1;
		}

		var empty = Path.Combine( Path.GetFullPath( o.Out ), "clean-client-empty-source" );
		if ( Directory.Exists( empty ) ) Directory.Delete( empty, true );
		Directory.CreateDirectory( empty );

		using var group = new Sandbox.CompileGroup( "DRN clean client" );
		Sandbox.CompileGroup.SuppressBuildNotifications = true;
		group.PrintErrorsInConsole = false;
		var settings = new Sandbox.Compiler.Configuration();
		settings.Clean();
		var compiler = group.CreateCompiler( archive.CompilerName ?? "local.darkrp_next", empty, settings );
		var update = typeof( Sandbox.Compiler ).GetMethod( "UpdateFromArchive", Any, new[] { typeof( Sandbox.CodeArchive ) } );
		if ( update is null )
		{
			Console.WriteLine( "[clean-client] FAILED: this engine has no Compiler.UpdateFromArchive(CodeArchive); update the check." );
			return 1;
		}
		update.Invoke( compiler, new object[] { archive } );
		await group.BuildAsync();

		var errors = (group.BuildResult.Diagnostics ?? new()).Where( d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error ).ToList();
		foreach ( var d in errors.Take( 20 ) ) Console.WriteLine( $"[clean-client] error {d.Id}: {d.GetMessage()} at {d.Location.GetLineSpan()}" );
		var data = compiler.Output?.AssemblyData;
		if ( errors.Count > 0 || !compiler.BuildSuccess || data is null )
		{
			Console.WriteLine( $"[clean-client] FAILED: the archive does not build on its own ({errors.Count} errors)" );
			return 1;
		}
		File.WriteAllBytes( Path.Combine( o.Out, "clean-client.dll" ), data );
		Console.WriteLine( $"[clean-client] PASSED: the archive builds on its own into a {data.Length:N0} byte assembly" );
		if ( o.Readers is null ) return 0;
		return await Readers( o, group, compiler ) ? 0 : 1;
	}

	/// <summary>
	/// Public addon scripts (.csx readers) compiled the way a clean client would: each in its own compiler whose only
	/// game reference is the assembly just rebuilt from the shipped archive. Asserts: zero errors; each is a .csx (not
	/// .server.csx) inside its pack's Assets; every type it references comes from the game (DarkRPNext or the Sandbox
	/// gamemode), the engine (Sandbox.*) or the BCL; and no server-only name (from --code's *.Server.cs and #if SERVER).
	/// </summary>
	static async Task<bool> Readers( Options o, Sandbox.CompileGroup group, Sandbox.Compiler game )
	{
		var markers = Markers.Collect( Path.GetFullPath( o.Code ) );
		var paths = o.Readers.Split( ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );
		var extraNamespaces = new HashSet<string>( (o.GameNamespaces ?? "").Split( ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ), StringComparer.Ordinal );
		var ok = true;
		var compilers = new List<(string Path, string Name, Sandbox.Compiler Compiler)>();
		foreach ( var path in paths )
		{
			var portable = path.Replace( '\\', '/' );
			var name = Path.GetFileNameWithoutExtension( portable );
			if ( !portable.EndsWith( ".csx", StringComparison.Ordinal ) || portable.EndsWith( ".server.csx", StringComparison.OrdinalIgnoreCase )
				|| !portable.Contains( "/Assets/", StringComparison.Ordinal ) )
			{
				Console.WriteLine( $"[reader] FAILED {portable}: a public reader must be a .csx (not .server.csx) inside its pack's Assets" );
				ok = false;
			}
			if ( !File.Exists( path ) ) { Console.WriteLine( $"[reader] FAILED {portable}: file not found" ); ok = false; continue; }
			var folder = Path.Combine( Path.GetFullPath( o.Out ), "readers", name );
			if ( Directory.Exists( folder ) ) Directory.Delete( folder, true );
			Directory.CreateDirectory( folder );
			File.Copy( path, Path.Combine( folder, name + ".cs" ) );
			var settings = new Sandbox.Compiler.Configuration();
			settings.Clean();
			var compiler = group.CreateCompiler( "local.reader_" + name.ToLowerInvariant(), folder, settings );
			compiler.GeneratedCode.AppendLine( "global using static Sandbox.Internal.GlobalGameNamespace;" );
			compiler.AddReference( game.AssemblyName );
			compilers.Add( (portable, name, compiler) );
		}
		await group.BuildAsync();

		foreach ( var (path, name, compiler) in compilers )
		{
			var errors = (compiler.Diagnostics ?? Array.Empty<Microsoft.CodeAnalysis.Diagnostic>())
				.Where( d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error ).ToList();
			foreach ( var d in errors.Take( 10 ) ) Console.WriteLine( $"[reader] {name} error {d.Id}: {d.GetMessage()} at line {d.Location.GetLineSpan().StartLinePosition.Line + 1}" );
			var data = compiler.Output?.AssemblyData;
			if ( errors.Count > 0 || !compiler.BuildSuccess || data is null )
			{
				Console.WriteLine( $"[reader] FAILED {path}: {errors.Count} errors against the clean-client archive" );
				ok = false;
				continue;
			}
			var problems = new List<string>( Check.ScanAssembly( data, markers ) );
			var used = new SortedSet<string>( StringComparer.Ordinal );
			using ( var pe = new System.Reflection.PortableExecutable.PEReader( new MemoryStream( data ) ) )
			{
				var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader( pe );
				foreach ( var h in md.TypeReferences )
				{
					var t = md.GetTypeReference( h );
					if ( t.ResolutionScope.Kind != System.Reflection.Metadata.HandleKind.AssemblyReference ) continue;
					var assembly = md.GetString( md.GetAssemblyReference( (System.Reflection.Metadata.AssemblyReferenceHandle)t.ResolutionScope ).Name );
					var ns = md.GetString( t.Namespace );
					var full = (ns.Length > 0 ? ns + "." : "") + md.GetString( t.Name );
					var fromGame = assembly == game.AssemblyName;
					var allowed = fromGame ? ns.Length == 0 || ns == "DarkRPNext" || ns.StartsWith( "DarkRPNext.", StringComparison.Ordinal ) || ns.StartsWith( "Sandbox", StringComparison.Ordinal ) || extraNamespaces.Contains( ns )
						: assembly.StartsWith( "Sandbox", StringComparison.Ordinal ) || assembly.StartsWith( "System", StringComparison.Ordinal )
							|| assembly is "netstandard" or "mscorlib" or "Microsoft.AspNetCore.Components";
					if ( fromGame ) used.Add( full );
					if ( !allowed ) problems.Add( $"references {full} from {assembly}" );
				}
			}
			foreach ( var p in problems ) Console.WriteLine( $"[reader] {name}: {p}" );
			if ( problems.Count > 0 ) { Console.WriteLine( $"[reader] FAILED {path}" ); ok = false; continue; }
			Console.WriteLine( $"[reader] PASSED {path}: 0 errors; game types used: {(used.Count == 0 ? "none" : string.Join( ", ", used ))}" );
		}
		return ok;
	}
}
