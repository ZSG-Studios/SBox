using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = typeof( Program ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
var code = Environment.GetEnvironmentVariable( "DRN_CODE" ) ?? Path.Combine( root, "Code", "Roleplay" );
// Methods the server runs by itself: their messages reach players who did nothing.
string[] unprompted = [ "OnStart", "OnUpdate", "OnFixedUpdate", "OnActive", "OnDisconnected", "AdvancePoll", "AdvanceElection", "AdvanceReminders" ];
var command = new Regex( @"\brp(_[a-z]| [a-z])" );

return GuardedRunner.Run( () =>
{
	// Every GameManager method, as the server and as a player's client compile it (the editor's dev files left out).
	var methods = new Dictionary<string, List<MethodDeclarationSyntax>>();
	foreach ( var file in Directory.EnumerateFiles( code, "*.cs", SearchOption.AllDirectories ).Where( f => !Path.GetFileName( f ).Contains( ".Dev" ) ) )
	{
		var text = File.ReadAllText( file );
		if ( !text.Contains( "class GameManager" ) ) continue;
		foreach ( var symbols in new[] { new[] { "SERVER" }, Array.Empty<string>() } )
		{
			var tree = CSharpSyntaxTree.ParseText( text, new CSharpParseOptions( LanguageVersion.Preview, preprocessorSymbols: symbols ) );
			foreach ( var type in tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Where( c => c.Identifier.Text == "GameManager" ) )
				foreach ( var m in type.Members.OfType<MethodDeclarationSyntax>().Where( m => !m.Identifier.Text.StartsWith( "Dev" ) ) )
				{
					if ( !methods.TryGetValue( m.Identifier.Text, out var list ) ) methods[m.Identifier.Text] = list = [];
					list.Add( m );
				}
		}
	}

	// What screens call: GameManager.X or manager.X in any client or interface file.
	var screenFiles = Directory.EnumerateFiles( code, "*.*", SearchOption.AllDirectories )
		.Where( f => (f.EndsWith( ".cs" ) || f.EndsWith( ".razor" )) && Regex.IsMatch( f.Replace( '\\', '/' ), "/(Client|Interface)/" ) ).ToList();
	var entries = new SortedSet<string>( screenFiles.SelectMany( f => Regex.Matches( File.ReadAllText( f ), @"\b(?:GameManager(?:\.Current)?|[Mm]anager|[Gg]ame)\??\.(\w+)\s*\(" )
		.Select( m => m.Groups[1].Value ) ).Where( methods.ContainsKey ) );

	static bool Scopes( MethodDeclarationSyntax m ) => m.ToString().Contains( "ScreenReplies()" );
	var leaks = new SortedDictionary<string, string>();
	var reached = new HashSet<string>();
	foreach ( var entry in entries.Concat( unprompted.Where( methods.ContainsKey ) ) )
	{
		var seen = new HashSet<string> { entry };
		var queue = new Queue<(string Name, string Path)>( [ (entry, entry) ] );
		while ( queue.Count > 0 )
		{
			var (name, path) = queue.Dequeue();
			reached.Add( name );
			foreach ( var m in methods[name] )
			{
				if ( Scopes( m ) ) continue; // everything this request sends is stripped
				foreach ( var node in m.DescendantNodes() )
				{
					var said = node switch
					{
						LiteralExpressionSyntax l when l.IsKind( SyntaxKind.StringLiteralExpression ) => l.Token.ValueText,
						InterpolatedStringTextSyntax t => t.TextToken.ValueText,
						_ => null
					};
					if ( said is not null && said.Contains( ' ' ) && command.IsMatch( said ) && !node.Ancestors().OfType<InvocationExpressionSyntax>().Any( i => i.Expression.ToString().StartsWith( "Log." ) )
						&& !node.Ancestors().OfType<AttributeSyntax>().Any() )
						leaks.TryAdd( said.Trim(), path );
					if ( node is InvocationExpressionSyntax call )
					{
						var called = call.Expression switch
						{
							IdentifierNameSyntax i => i.Identifier.Text,
							MemberAccessExpressionSyntax a when a.Expression is ThisExpressionSyntax => a.Name.Identifier.Text,
							MemberBindingExpressionSyntax b => b.Name.Identifier.Text,
							_ => null
						};
						if ( called is not null && methods.ContainsKey( called ) && seen.Add( called ) ) queue.Enqueue( (called, path + " > " + called) );
					}
				}
			}
		}
	}

	// A broadcast reaches players who typed nothing, whoever caused it.
	foreach ( var (name, list) in methods )
		foreach ( var call in list.SelectMany( m => m.DescendantNodes().OfType<InvocationExpressionSyntax>() ).Where( i => i.Expression.ToString() == "Notify" ) )
			foreach ( var text in call.DescendantNodes().OfType<InterpolatedStringTextSyntax>().Select( t => t.TextToken.ValueText )
				.Concat( call.DescendantNodes().OfType<LiteralExpressionSyntax>().Select( l => l.Token.ValueText ) ).Where( t => command.IsMatch( t ) ) )
				leaks.TryAdd( text.Trim(), "broadcast in " + name );

	Console.WriteLine( $"{methods.Count} GameManager methods, {entries.Count} called by screens, {reached.Count} reachable without a screen scope" );
	Console.WriteLine( "entries: " + string.Join( " ", entries ) );
	foreach ( var (said, path) in leaks ) Console.WriteLine( $"LEAK {path} :: {said}" );
	if ( entries.Count < 20 ) throw new Exception( "the screens' calls were not found" );
	if ( leaks.Count > 0 ) throw new Exception( $"{leaks.Count} replies or notices a player did not type a command for name one" );
	Console.WriteLine( "ScreenReach passed" );
} );
