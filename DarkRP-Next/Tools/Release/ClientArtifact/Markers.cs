using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Server implementation markers taken from the sources themselves: every name declared only in server code
/// (*.Server.cs files and #if SERVER blocks) and every data-path or drn.* string literal used only there. A name or
/// string also present in client-compiled code (C# without SERVER, or any .razor file) is not a marker: the client
/// legitimately carries it. Names that come from a base type or interface (override, explicit implementation) are
/// skipped too: they belong to whoever declared them.
/// </summary>
sealed class Markers
{
	internal static readonly Regex Identifier = new( @"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled );
	static readonly Regex RazorString = new( "\"([^\"\\\\\\r\\n]{3,200})\"", RegexOptions.Compiled );

	public HashSet<string> Names { get; } = new( StringComparer.Ordinal );
	public HashSet<string> Strings { get; } = new( StringComparer.Ordinal );
	public Dictionary<string, string> Origin { get; } = new( StringComparer.Ordinal );
	public int ServerFiles { get; private set; }
	public int ServerBlocks { get; private set; }

	/// <summary>A string literal worth guarding: a drn.* key or a saved-data path the client has no business knowing.</summary>
	static bool PrivateString( string s ) =>
		s.Length >= 6 && !s.Contains( ' ' ) && (
			s.StartsWith( "drn.", StringComparison.Ordinal )
			|| s.Contains( ".drn-data", StringComparison.OrdinalIgnoreCase )
			|| (s.Contains( '/' ) && (s.EndsWith( ".json", StringComparison.OrdinalIgnoreCase ) || s.EndsWith( ".jsonl", StringComparison.OrdinalIgnoreCase )))
			|| s.StartsWith( "darkrp/", StringComparison.OrdinalIgnoreCase ));

	public static Markers Collect( string codePath )
	{
		var markers = new Markers();
		var clientNames = new HashSet<string>( StringComparer.Ordinal );
		var clientStrings = new HashSet<string>( StringComparer.Ordinal );
		var serverNames = new Dictionary<string, string>( StringComparer.Ordinal );
		var serverStrings = new Dictionary<string, string>( StringComparer.Ordinal );
		// The engine defines SANDBOX in every build. Without it, client-only "#if SANDBOX" code reads as disabled text.
		var client = new CSharpParseOptions( LanguageVersion.Preview ).WithPreprocessorSymbols( "SANDBOX" );
		var server = client.WithPreprocessorSymbols( "SANDBOX", "SERVER" );

		foreach ( var file in Directory.EnumerateFiles( codePath, "*.*", SearchOption.AllDirectories ) )
		{
			var relative = Check.Relative( codePath, file );
			var parts = relative.Split( '/' );
			if ( parts.Any( p => p.Equals( "editor", StringComparison.OrdinalIgnoreCase ) || p.Equals( "unittest", StringComparison.OrdinalIgnoreCase )
				|| p is "obj" or "bin" ) ) continue;

			if ( file.EndsWith( ".razor", StringComparison.OrdinalIgnoreCase ) )
			{
				// Razor is client code here: any word or quoted text in it may reach the client legitimately.
				var text = File.ReadAllText( file );
				foreach ( Match m in Identifier.Matches( text ) ) clientNames.Add( m.Value );
				foreach ( Match m in RazorString.Matches( text ) ) clientStrings.Add( m.Groups[1].Value );
				continue;
			}
			if ( !file.EndsWith( ".cs", StringComparison.OrdinalIgnoreCase ) ) continue;

			var source = File.ReadAllText( file );
			var serverFile = file.EndsWith( ".Server.cs", StringComparison.OrdinalIgnoreCase );
			var serverTree = CSharpSyntaxTree.ParseText( source, server, file ).GetRoot();
			var clientTree = serverFile ? null : CSharpSyntaxTree.ParseText( source, client, file ).GetRoot();
			if ( serverFile ) markers.ServerFiles++;
			else if ( source.Contains( "SERVER", StringComparison.Ordinal ) && serverTree.DescendantTrivia().Any( t => t.IsKind( SyntaxKind.IfDirectiveTrivia ) ) )
				markers.ServerBlocks++;

			if ( clientTree is not null )
			{
				foreach ( var token in clientTree.DescendantTokens() )
				{
					if ( token.IsKind( SyntaxKind.IdentifierToken ) ) clientNames.Add( token.ValueText );
					else if ( token.IsKind( SyntaxKind.StringLiteralToken ) ) clientStrings.Add( token.ValueText );
				}
			}

			var inClient = clientTree is null ? new HashSet<string>() : Declared( clientTree ).ToHashSet( StringComparer.Ordinal );
			var clientLiterals = clientTree is null ? new HashSet<string>() : clientTree.DescendantTokens()
				.Where( t => t.IsKind( SyntaxKind.StringLiteralToken ) ).Select( t => t.ValueText ).ToHashSet( StringComparer.Ordinal );
			foreach ( var name in Declared( serverTree ) )
				if ( !inClient.Contains( name ) ) serverNames.TryAdd( name, relative );
			foreach ( var token in serverTree.DescendantTokens().Where( t => t.IsKind( SyntaxKind.StringLiteralToken ) ) )
				if ( PrivateString( token.ValueText ) && !clientLiterals.Contains( token.ValueText ) ) serverStrings.TryAdd( token.ValueText, relative );
		}

		foreach ( var (name, origin) in serverNames )
			if ( !clientNames.Contains( name ) ) { markers.Names.Add( name ); markers.Origin[name] = origin; }
		foreach ( var (text, origin) in serverStrings )
			if ( !clientStrings.Contains( text ) ) { markers.Strings.Add( text ); markers.Origin[text] = origin; }
		return markers;
	}

	static IEnumerable<string> Declared( SyntaxNode root )
	{
		foreach ( var node in root.DescendantNodes() )
		{
			switch ( node )
			{
				case BaseTypeDeclarationSyntax t: yield return t.Identifier.ValueText; break;
				case DelegateDeclarationSyntax d: yield return d.Identifier.ValueText; break;
				case MethodDeclarationSyntax m when m.ExplicitInterfaceSpecifier is null && !Inherited( m.Modifiers ):
					yield return m.Identifier.ValueText; break;
				case PropertyDeclarationSyntax p when p.ExplicitInterfaceSpecifier is null && !Inherited( p.Modifiers ):
					yield return p.Identifier.ValueText; break;
				case EventDeclarationSyntax e when e.ExplicitInterfaceSpecifier is null && !Inherited( e.Modifiers ):
					yield return e.Identifier.ValueText; break;
				case BaseFieldDeclarationSyntax f when !Inherited( f.Modifiers ):
					foreach ( var v in f.Declaration.Variables ) yield return v.Identifier.ValueText;
					break;
				case EnumMemberDeclarationSyntax em: yield return em.Identifier.ValueText; break;
				case LocalFunctionStatementSyntax lf: yield return lf.Identifier.ValueText; break;
			}
		}
	}

	static bool Inherited( SyntaxTokenList modifiers ) => modifiers.Any( SyntaxKind.OverrideKeyword ) || modifiers.Any( SyntaxKind.NewKeyword );
}
