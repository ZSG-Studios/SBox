using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Our hook in Sandbox's HasAccess tells DrnSandboxHooks which method asked, by name. A method that Sandbox renames, adds or
// drops would silently get another rule, so the names are compared here with the fetched Sandbox source.
return GuardedRunner.Run( () =>
{
	var root = typeof( Names ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	string Read( string path ) => File.ReadAllText( Path.Combine( root, path ) ).ReplaceLineEndings( "\n" );
	var checks = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); checks++; }

	var ours = Read( "Code/Roleplay/Modules/BuildAccess/Server/DrnSandboxHooks.Server.cs" );
	var known = Names.Known( ours );
	var sandbox = Directory.EnumerateFiles( Path.Combine( root, "Code" ), "*.cs", SearchOption.AllDirectories )
		.Select( f => Path.GetRelativePath( root, f ).Replace( '\\', '/' ) )
		.Where( f => !f.StartsWith( "Code/Roleplay/" ) && !f.Contains( "/obj/" ) && !f.Contains( "/bin/" ) )
		.ToDictionary( f => f, Read );
	Check( sandbox.Count > 200, "Sandbox is not fetched (Tools/Sandbox/Setup.ps1)" );
	// A panel would ask under the name of its render method, which says nothing.
	var panels = Directory.EnumerateFiles( Path.Combine( root, "Code" ), "*.razor", SearchOption.AllDirectories )
		.Where( f => !f.Replace( '\\', '/' ).Contains( "/Code/Roleplay/" ) && File.ReadAllText( f ).Contains( "HasAccess" ) ).ToArray();
	Check( panels.Length == 0, "a Sandbox panel asks for access now: " + string.Join( ", ", panels ) );

	var asking = Names.Asking( sandbox );
	var problems = Names.Problems( asking, known );
	Check( problems.Count == 0, "methods that ask for access:\n  " + string.Join( "\n  ", problems ) );

	// The test itself: a rename, a new caller and a dropped one are each caught.
	const string menu = "Code/GameLoop/GameManager.ContextMenu.cs";
	Dictionary<string, string> With( string from, string to )
	{
		Check( sandbox[menu].Contains( from ), $"the test's own example '{from}' is gone" );
		return new( sandbox ) { [menu] = sandbox[menu].Replace( from, to ) };
	}
	Check( Names.Problems( Names.Asking( With( "void DeleteInspectedObject(", "void RemoveInspected(" ) ), known ).Count == 2, "a renamed method is caught twice: unknown and missing" );
	Check( Names.Problems( Names.Asking( new Dictionary<string, string>( sandbox ) { ["Code/New.cs"] = "class N { void Fresh( GameObject go ) { go.HasAccess( null ); } }" } ), known ).Count == 1, "a new caller is caught" );
	Check( Names.Problems( asking, known.Append( "Invented" ).ToHashSet() ).Count == 1, "a name nobody uses is caught" );

	// The hooks are in place, and come after the host's own yes and before Sandbox's answer.
	var access = Read( "Code/Components/Ownable.cs" );
	Check( Names.InOrder( access, "[System.Runtime.CompilerServices.CallerMemberName] string asking = null", "if ( caller.IsHost ) return true;",
		"DrnSandboxHooks.Access( go, caller, asking ) is { } answer ) return answer;", "go.FindPlayer()" ), "HasAccess asks us before Sandbox answers" );
	var spawner = Read( "Code/Spawner/ISpawner.Extensions.cs" );
	Check( Names.InOrder( spawner, "public static ISpawner Create(", "DrnSandboxHooks.RefusesSpawner( type, path ) ) return null;", "return type switch" ), "Create asks us before it makes a spawner" );

	// A failure on our side, or a scene without our guards, is a no.
	var shared = Read( "Code/Roleplay/Modules/BuildAccess/Shared/DrnSandboxHooks.cs" );
	Check( Names.InOrder( shared, "try { answer = Decide( target, caller, asking ); }", "catch ( Exception e )", "answer = false;", "return answer;" ), "a failure refuses the change" );
	Check( Names.InOrder( shared, "try { refused = !Spawner( type, path, Rpc.Caller ); }", "catch ( Exception e )", "refused = true;", "return refused;" ), "a failure refuses the spawner" );
	Check( ours.Contains( "DrnPropGrants.Get( target.Scene ) is not { } grants ) return false;" ), "no guards in the scene yet is a no" );

	// Sandbox's remover asks, then raises its event in the same call; the Delete right is checked between the two.
	var remover = Read( "Code/Weapons/ToolGun/Modes/RemoverTool.cs" );
	Check( Names.InOrder( remover, "public void Remove( GameObject go )", "if ( !CanTarget( go ) ) return;", "if ( !FireToolAction( ToolInput.Primary ) ) return;", "go.Destroy();" ), "the remover asks, fires its event, then removes" );
	Console.WriteLine( $"SandboxHooks passed {checks} checks" );
} );

static class Names
{
	/// <summary>Every method (or property) in Sandbox whose body calls HasAccess, without HasAccess itself.</summary>
	internal static Dictionary<string, string> Asking( Dictionary<string, string> files )
	{
		var found = new Dictionary<string, string>();
		foreach ( var (path, text) in files )
		{
			if ( !text.Contains( "HasAccess" ) ) continue;
			foreach ( var name in CSharpSyntaxTree.ParseText( text ).GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Where( n => n.Identifier.Text == "HasAccess" ) )
			{
				var member = name.Ancestors().OfType<MemberDeclarationSyntax>().First();
				var asking = member switch { MethodDeclarationSyntax m => m.Identifier.Text, PropertyDeclarationSyntax p => p.Identifier.Text, _ => member.Kind().ToString() };
				found[asking] = path;
			}
		}
		return found;
	}

	/// <summary>The names ActionOf lists.</summary>
	internal static HashSet<string> Known( string source ) => CSharpSyntaxTree.ParseText( source ).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
		.Single( m => m.Identifier.Text == "ActionOf" ).DescendantNodes().OfType<SwitchExpressionArmSyntax>()
		.SelectMany( arm => arm.Pattern.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>() ).Select( l => l.Token.ValueText ).ToHashSet();

	// CanEdit only draws a wire on the client, where the hook leaves the answer to Sandbox.
	private static readonly HashSet<string> Drawing = ["CanEdit"];

	internal static List<string> Problems( Dictionary<string, string> asking, HashSet<string> known ) =>
	[
		.. asking.Where( a => !known.Contains( a.Key ) && !Drawing.Contains( a.Key ) ).Select( a => $"{a.Value}: {a.Key} asks, but DrnSandboxHooks.ActionOf has no rule for it" ),
		.. known.Where( k => !asking.ContainsKey( k ) ).Select( k => $"{k} is in DrnSandboxHooks.ActionOf, but nothing in Sandbox by that name asks any more" )
	];

	internal static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}
}
