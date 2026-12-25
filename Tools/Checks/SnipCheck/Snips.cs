using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// The same wrapper the engine's run_csharp tool puts around a method body (ScriptTools.cs).
static class Snips
{
	public static bool Check( string folder, byte[][] game )
	{
		var managed = (string)AppContext.GetData( "DrnEditorCompile.Managed" );
		var refs = new Dictionary<string, MetadataReference>( StringComparer.OrdinalIgnoreCase );
		foreach ( var dir in new[] { managed, System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory() } )
			foreach ( var file in Directory.GetFiles( dir, "*.dll" ) )
			{
				try { System.Reflection.AssemblyName.GetAssemblyName( file ); } catch { continue; }
				refs.TryAdd( Path.GetFileName( file ), MetadataReference.CreateFromFile( file ) );
			}
		var all = refs.Values.Concat( game.Select( bytes => (MetadataReference)MetadataReference.CreateFromImage( bytes ) ) ).ToArray();
		// The scene view belongs to the editor tools add-on, which has no dll to reference: stand in for what lib.sh calls.
		var editor = CSharpSyntaxTree.ParseText( "namespace Editor { public class SceneViewWidget { public static SceneViewWidget Current => null; public void SetFreeSize() {} public void SetForceAspect( float aspect ) {} public void SetForceResolution( Vector2 size ) {} } }" );
		int bad = 0, count = 0;
		foreach ( var file in Directory.GetFiles( folder, "*.cs" ) )
		{
			count++;
			var code = File.ReadAllText( file );
			var source = "using System;\nusing System.Collections.Generic;\nusing System.Linq;\nusing System.Threading;\nusing System.Threading.Tasks;\nusing Sandbox;\nusing static Sandbox.Internal.GlobalGameNamespace;\n"
				+ "public static class McpScript\n{\npublic static async Task<object> Run(string exchangeDirectory, CancellationToken cancellationToken)\n{\n#line 1 \"snippet\"\n" + code + "\n#line default\nreturn null;\n}\n}";
			var compilation = CSharpCompilation.Create( "snip", [CSharpSyntaxTree.ParseText( source ), editor], all, new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary ) );
			using var output = new MemoryStream();
			var result = compilation.Emit( output );
			if ( result.Success ) continue;
			bad++;
			Console.WriteLine( $"SNIPPET {Path.GetFileName( file )}: {code.TrimEnd().Split( '\n' ).Last()}" );
			foreach ( var d in result.Diagnostics.Where( d => d.Severity == DiagnosticSeverity.Error ).Take( 4 ) ) Console.WriteLine( "  " + d );
		}
		Console.WriteLine( $"snippets: {count} checked, {bad} failed (references: {all.Length})" );
		return bad == 0 && count > 0;
	}
}
