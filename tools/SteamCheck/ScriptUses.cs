using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sandbox;

// Lines the script engine compiles and then refuses when they run with real values. Three kinds, with every type taken
// from the C# compiler:
//   operator   the engine has no such operator for these types. Each pair of types the scripts use is run in the engine.
//   list       ToList() and its like go by what a sequence holds, not by its declared type: a List<Joint> seen as
//              IEnumerable<Component> gives a List<Joint>, which can't be stored as a List<Component>.
//   callback   a lambda or local function given to AddHook stops working once any script is added or changed. A class's
//              own method keeps working.
static class ScriptUses
{
	// One reading of the program for every check: making a model again costs as much as the first time.
	public sealed class Models( CSharpCompilation compilation )
	{
		readonly System.Collections.Concurrent.ConcurrentDictionary<SyntaxTree, SemanticModel> made = new();
		public CSharpCompilation Compilation => compilation;
		public SemanticModel Of( SyntaxTree tree ) => made.GetOrAdd( tree, x => compilation.GetSemanticModel( x ) );
	}

	public sealed record Hit( string Kind, string Path, int Line, string Text );

	const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

	/// <summary>Prints each such line. True when there is none and planted ones are seen.</summary>
	public static bool Check( Models models, SyntaxTree[] trees, Func<ITypeSymbol, Type> real )
	{
		var asked = new Dictionary<string, string>();
		var all = Find( models, trees, real, asked );
		var hits = all.Where( x => x.Path != PlantedName ).ToList();
		// Allowed in the joint run's commands only, and said. A command can't declare a class, so it has no object whose method
		// it could give, and a static method is refused. Its hook lasts for one test and goes stale only if a script is added
		// or changed during it. Addon code outlives such changes, so there it stays an error.
		var notes = hits.Where( x => x.Kind == "callback" && x.Path.EndsWith( ".ps1" ) ).ToArray();
		hits.RemoveAll( notes.Contains );
		foreach ( var hit in notes.Distinct() ) Console.WriteLine( $"note: {hit.Path}({hit.Line}): a hook made here stops if a script is added or changed while it runs" );
		foreach ( var hit in hits.Distinct() ) Console.WriteLine( $"refused {hit.Kind}: {hit.Path}({hit.Line}): {hit.Text}" );

		// Controls: the lines marked BAD, and no other, must be found.
		var lines = Planted.Replace( "\r", "" ).Split( '\n' );
		var seen = all.Where( x => x.Path == PlantedName ).Select( x => (x.Kind, x.Line) ).ToHashSet();
		var want = lines.Select( ( text, i ) => (text, Line: i + 1) ).Where( x => x.text.Contains( "// BAD " ) )
			.Select( x => (Kind: x.text[(x.text.IndexOf( "// BAD " ) + 7)..].Trim(), x.Line) ).ToHashSet();
		foreach ( var (kind, line) in want.Except( seen ) ) Console.WriteLine( $"blind: a refused {kind} is not seen: {lines[line - 1].Trim()}" );
		foreach ( var (kind, line) in seen.Except( want ) ) Console.WriteLine( $"blind: a good line is refused as {kind}: {lines[line - 1].Trim()}" );

		var good = hits.Count == 0 && seen.SetEquals( want ) && asked.Count > 0;
		Console.WriteLine( $"{(good ? "PASS" : "FAIL")} script uses: {asked.Count} operators run, {hits.Count} lines refused" );
		return good;
	}

	const string PlantedName = "planted";
	public static SyntaxTree PlantedTree( CSharpParseOptions parse ) => CSharpSyntaxTree.ParseText( Planted.Replace( "\r", "" ), parse, PlantedName );

	const string Planted = """
		using System; using System.Collections.Generic; using System.Linq; using Sandbox;
		public class PlantedUses : Component
		{
			List<Component> kept;
			readonly IEnumerable<Component> field = new List<Rigidbody>();
			IDisposable hook;
			Action step;
			void Step() { }
			static int Take( List<Component> all ) => all.Count;
			List<Component> Given( IEnumerable<Component> some ) => some.ToList(); // BAD list
			List<Component> Whole( IEnumerable<Component> some ) => some.ToList();
			public void Lists( List<Rigidbody> bodies, List<Component> parts, GameObject go )
			{
				Given( bodies ); Whole( parts );
				IEnumerable<Component> seen = bodies;
				var a = seen.ToList(); // BAD list
				kept = field.ToList(); // BAD list
				Take( seen.Take( 3 ).ToList() ); // BAD list
				HashSet<Component> b = seen.ToHashSet(); // BAD list
				var c = bodies.Cast<Component>().ToList(); // BAD list
				var d = bodies.Cast<Component>().Concat( go.GetComponentsInChildren<ModelRenderer>() ).ToList(); // BAD list
				var e = new List<Component>( seen );
				var f = seen.ToList<Component>();
				var g = seen.Where( x => x.IsValid() ).ToList();
				var h = bodies.Select( x => (Component)x ).ToList();
				var i = parts.ToList();
				IReadOnlyList<Component> j = seen.ToList();
				foreach ( var k in seen.ToList() ) k.Destroy();
				var l = seen.ToList().Count;
			}
			public void Operators( Connection one, Connection two, TimeSpan time, Vector3 at )
			{
				var a = one.SteamId == two.SteamId; // BAD operator
				var b = time < TimeSpan.Zero; // BAD operator
				var c = one.SteamId.ToString() == two.SteamId.ToString();
				var d = at + Vector3.Up * 2f == at && one != two;
				at += Vector3.Up;
			}
			public void Hooks()
			{
				Action held = () => Step();
				void Local() { }
				hook = Scene.AddHook( GameObjectSystem.Stage.StartUpdate, 0, () => Step(), "a", "b" ); // BAD callback
				hook = Scene.AddHook( GameObjectSystem.Stage.StartUpdate, 0, held, "a", "b" ); // BAD callback
				hook = Scene.AddHook( GameObjectSystem.Stage.StartUpdate, 0, Local, "a", "b" ); // BAD callback
				OnComponentUpdate += () => Step(); // BAD callback
				OnComponentUpdate += Step;
				hook = Scene.AddHook( GameObjectSystem.Stage.StartUpdate, 0, Step, "a", "b" );
			}
		}
		""";

	static List<Hit> Find( Models models, SyntaxTree[] trees, Func<ITypeSymbol, Type> real, Dictionary<string, string> asked )
	{
		var hits = new System.Collections.Concurrent.ConcurrentBag<Hit>();
		var operators = new System.Collections.Concurrent.ConcurrentBag<(Hit At, string Key, string Form, Type[] Types)>();
		var flow = new Flow( models );
		System.Threading.Tasks.Parallel.ForEach( trees, tree =>
		{
			var model = models.Of( tree );
			Hit At( string kind, SyntaxNode at, string text )
			{
				var place = tree.GetMappedLineSpan( at.Span );
				return new( kind, place.Path, place.StartLinePosition.Line + 1, text );
			}
			foreach ( var node in tree.GetRoot().DescendantNodes( x => x is not (AttributeListSyntax or UsingDirectiveSyntax) ) )
			{
				if ( Operator( model, node, real ) is { } used ) operators.Add( (At( "operator", node, "" ), used.Key, used.Form, used.Types) );
				if ( node is AssignmentExpressionSyntax put && Held( model, put ) is { } keeps ) hits.Add( At( "callback", put, keeps ) );
				if ( node is not InvocationExpressionSyntax call ) continue;
				if ( flow.Mixed( model, call ) is { } what ) hits.Add( At( "list", call.Expression is MemberAccessExpressionSyntax member ? member.Name : call, what ) );
				if ( Stale( model, call ) is { } given ) hits.Add( At( "callback", call, given ) );
			}
		} );
		// The engine answers only on the thread that loaded the scripts.
		foreach ( var use in operators )
		{
			if ( !asked.TryGetValue( use.Key, out var answer ) ) asked[use.Key] = answer = Ask( use.Form, use.Types );
			if ( answer is not null ) hits.Add( use.At with { Text = $"{use.Key}: {answer}" } );
		}
		return hits.OrderBy( x => x.Path, StringComparer.Ordinal ).ThenBy( x => x.Line ).ToList();
	}

	static bool Ours( ISymbol symbol ) => symbol is not null && symbol.Locations.Any( x => x.IsInSource );

	// ---- operators

	static (string Key, string Form, Type[] Types)? Operator( SemanticModel model, SyntaxNode node, Func<ITypeSymbol, Type> real )
	{
		ExpressionSyntax left, right;
		string form;
		switch ( node )
		{
			case BinaryExpressionSyntax two when two.Kind() is not (SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression or SyntaxKind.IsExpression or SyntaxKind.AsExpression):
				(left, right, form) = (two.Left, two.Right, two.OperatorToken.Text);
				break;
			case AssignmentExpressionSyntax set when set.Kind() is not (SyntaxKind.SimpleAssignmentExpression or SyntaxKind.CoalesceAssignmentExpression):
				(left, right, form) = (set.Left, set.Right, set.OperatorToken.Text[..^1]);
				break;
			case PrefixUnaryExpressionSyntax one when one.OperatorToken.Text is "-" or "!" or "~" or "+":
				(left, right, form) = (one.Operand, null, one.OperatorToken.Text);
				break;
			default: return null;
		}
		var types = new[] { left, right }.Where( x => x is not null ).Select( x => model.GetTypeInfo( x ).Type ).ToArray();
		// A null has no type. Plain values are the engine's daily bread, and our own classes only compare by reference.
		if ( types.Any( x => x is null or IErrorTypeSymbol or ITypeParameterSymbol || x.TypeKind is TypeKind.Delegate or TypeKind.Dynamic or TypeKind.Pointer || Ours( x ) ) || types.All( Plain ) ) return null;
		var kinds = types.Select( real ).ToArray();
		if ( kinds.Any( x => x is null || x == typeof( void ) || x.ContainsGenericParameters || x.IsByRefLike ) ) return null;
		var key = string.Join( $" {form} ", types.Select( x => x.ToDisplayString() ) );
		return (right is null ? form + key : key, form, kinds);
	}

	static bool Plain( ITypeSymbol type )
	{
		if ( type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } maybe ) type = maybe.TypeArguments[0];
		return type.SpecialType is >= SpecialType.System_Object and <= SpecialType.System_String || type.TypeKind == TypeKind.Enum;
	}

	static readonly MethodInfo Setter = typeof( Sandbox.Script ).GetMethod( "SetArgument" );

	// Runs the operator in the engine on two values of these types. Null when it gives an answer.
	static string Ask( string form, Type[] types )
	{
		var script = Game.Scripting.CreateScript( types.Length == 1 ? $"var answer = {form}a; return 1;" : $"var answer = a {form} b; return 1;" );
		try
		{
			for ( var i = 0; i < types.Length; i++ ) Setter.MakeGenericMethod( types[i] ).Invoke( script, new[] { i == 0 ? "a" : "b", Value( types[i] ) } );
			if ( script.Run() ) return null;
			var said = script.LastError?.Message ?? "no answer";
			// Dividing by a zero value and the like is the value's fault, not the operator's.
			return said.Contains( "unavailable" ) || said.Contains( "not supported" ) || said.Contains( "Cannot" ) ? said : null;
		}
		catch ( TargetInvocationException e ) { return e.InnerException.Message; }
		catch ( Exception e ) { return e.Message; }
	}

	static object Value( Type type )
	{
		var plain = Nullable.GetUnderlyingType( type ) ?? type;
		if ( !plain.IsValueType ) return plain == typeof( string ) ? "1" : null;
		return plain.IsPrimitive && plain != typeof( bool ) && plain != typeof( IntPtr ) && plain != typeof( UIntPtr ) ? Convert.ChangeType( 1, plain ) : Activator.CreateInstance( plain );
	}

	// ---- callbacks

	static string Stale( SemanticModel model, InvocationExpressionSyntax call )
	{
		if ( model.GetSymbolInfo( call ).Symbol is not IMethodSymbol { Name: "AddHook" } method || Ours( method ) ) return null;
		foreach ( var argument in call.ArgumentList.Arguments )
			if ( model.GetTypeInfo( argument.Expression ).ConvertedType?.TypeKind == TypeKind.Delegate && Closure( model, argument.Expression ) is { } what )
				return $"AddHook gets {what}, which stops working when any script is added or changed (give it a method of an object, not a static one)";
		return null;
	}

	// One put in an engine event or an engine object's delegate is kept just the same.
	static string Held( SemanticModel model, AssignmentExpressionSyntax put )
	{
		if ( model.GetSymbolInfo( put.Left ).Symbol is not (IPropertySymbol or IFieldSymbol or IEventSymbol) || model.GetTypeInfo( put.Left ).Type?.TypeKind != TypeKind.Delegate ) return null;
		var to = model.GetSymbolInfo( put.Left ).Symbol;
		return !Ours( to ) && Closure( model, put.Right ) is { } what ? $"{to.Name} gets {what}, which stops working when any script is added or changed (give it a method of an object, not a static one)" : null;
	}

	static string Closure( SemanticModel model, ExpressionSyntax given )
	{
		if ( given is AnonymousFunctionExpressionSyntax ) return "a lambda";
		return model.GetSymbolInfo( given ).Symbol switch
		{
			IMethodSymbol { MethodKind: MethodKind.LocalFunction } => "a local function",
			ILocalSymbol held when held.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } first } => Closure( model, first ),
			_ => null
		};
	}

	// ---- lists

	// Follows what a sequence can really hold: from where a value of another type goes in, to where the engine reads it.
	sealed class Flow
	{
		readonly Models models;
		readonly Dictionary<ISymbol, List<ExpressionSyntax>> given = new( SymbolEqualityComparer.Default );

		public Flow( Models models )
		{
			this.models = models;
			System.Threading.Tasks.Parallel.ForEach( models.Compilation.SyntaxTrees, tree =>
			{
				var model = models.Of( tree );
				void Give( ISymbol to, ExpressionSyntax value )
				{
					if ( to is null || value is null || Held( Kind( to ) ) is not { IsReferenceType: true } ) return;
					lock ( given )
					{
						if ( !given.TryGetValue( to.OriginalDefinition, out var all ) ) given[to.OriginalDefinition] = all = new();
						all.Add( value );
					}
				}
				foreach ( var node in tree.GetRoot().DescendantNodes( x => x is not (AttributeListSyntax or UsingDirectiveSyntax) ) )
					switch ( node )
					{
						case VariableDeclaratorSyntax { Initializer: { } first } one: Give( model.GetDeclaredSymbol( one ), first.Value ); break;
						case AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } set: Give( model.GetSymbolInfo( set.Left ).Symbol, set.Right ); break;
						case PropertyDeclarationSyntax { ExpressionBody: { } body } property: Give( model.GetDeclaredSymbol( property ), body.Expression ); break;
						case PropertyDeclarationSyntax { Initializer: { } start } property: Give( model.GetDeclaredSymbol( property ), start.Value ); break;
						case MethodDeclarationSyntax { ExpressionBody: { } body } method: Give( model.GetDeclaredSymbol( method ), body.Expression ); break;
						case LocalFunctionStatementSyntax { ExpressionBody: { } body } method: Give( model.GetDeclaredSymbol( method ), body.Expression ); break;
						case ReturnStatementSyntax { Expression: { } value }: Give( model.GetEnclosingSymbol( node.SpanStart ), value ); break;
						case ArgumentSyntax { Parent.Parent: ExpressionSyntax } argument when argument.RefKindKeyword.IsKind( SyntaxKind.None ):
							if ( Parameter( model, argument ) is { } parameter && Ours( parameter ) ) Give( parameter, argument.Expression );
							break;
					}
			} );
		}

		static ITypeSymbol Kind( ISymbol symbol ) => symbol switch
		{
			ILocalSymbol x => x.Type, IParameterSymbol x => x.Type, IFieldSymbol x => x.Type, IPropertySymbol x => x.Type, IMethodSymbol x => x.ReturnType, _ => null
		};

		static IParameterSymbol Parameter( SemanticModel model, ArgumentSyntax argument )
		{
			if ( argument.Parent is not BaseArgumentListSyntax ) return null;
			var made = model.GetSymbolInfo( argument.Parent.Parent ).Symbol;
			var parameters = made switch { IMethodSymbol x => x.Parameters, IPropertySymbol x => x.Parameters, _ => default };
			if ( parameters.IsDefaultOrEmpty ) return null;
			if ( argument.NameColon is { } name ) return parameters.FirstOrDefault( x => x.Name == name.Name.Identifier.Text );
			var at = ((BaseArgumentListSyntax)argument.Parent).Arguments.IndexOf( argument );
			return at < parameters.Length ? parameters[at] : null;
		}

		// What a sequence of this type holds, or nothing when it is none.
		static ITypeSymbol Held( ITypeSymbol type )
		{
			if ( type is null || type.SpecialType == SpecialType.System_String ) return null;
			if ( type is IArrayTypeSymbol array ) return array.ElementType;
			static bool Sequence( INamedTypeSymbol x ) => x.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T;
			return type is INamedTypeSymbol named && Sequence( named ) ? named.TypeArguments[0] : type.AllInterfaces.FirstOrDefault( Sequence )?.TypeArguments[0];
		}

		static bool Same( ITypeSymbol one, ITypeSymbol two ) => SymbolEqualityComparer.Default.Equals( one, two );

		// Everything the value can really be a sequence of.
		HashSet<ITypeSymbol> Holds( ExpressionSyntax value, HashSet<ISymbol> seen = null )
		{
			seen ??= new( SymbolEqualityComparer.Default );
			var found = new HashSet<ITypeSymbol>( SymbolEqualityComparer.Default );
			var model = models.Of( value.SyntaxTree );
			while ( value is ParenthesizedExpressionSyntax inner ) value = inner.Expression;
			if ( value is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } sure ) value = sure.Operand;
			var type = model.GetTypeInfo( value ).Type;
			var own = Held( type );
			if ( own is null ) return found;
			// A class such as List<T> holds exactly what it says, and what has no subclass can't be anything else.
			var open = type.TypeKind is TypeKind.Interface or TypeKind.Array && own is { IsReferenceType: true, IsSealed: false };
			if ( !open ) { found.Add( own ); return found; }

			void Also( ExpressionSyntax from ) => found.UnionWith( Holds( from, seen ) );
			switch ( value )
			{
				case CastExpressionSyntax cast: Also( cast.Expression ); break;
				case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression or (int)SyntaxKind.AsExpression } either:
					Also( either.Left );
					if ( either.IsKind( SyntaxKind.CoalesceExpression ) ) Also( either.Right );
					break;
				case ConditionalExpressionSyntax either: Also( either.WhenTrue ); Also( either.WhenFalse ); break;
				case InvocationExpressionSyntax call when model.GetSymbolInfo( call ).Symbol is IMethodSymbol { IsExtensionMethod: true, ContainingType.Name: "Enumerable" } link && Receiver( model, call ) is { } from:
					// Cast gives the sequence itself back when it already fits. With a lambda the engine goes by declared types.
					if ( link.Name == "Cast" ) found.UnionWith( Holds( from, seen ).Select( x => Fits( x, own ) ? x : own ) );
					else if ( link.Name is not ("OfType" or "Select" or "SelectMany") && !HasLambda( call ) ) Also( from );
					break;
				default:
					if ( model.GetSymbolInfo( value ).Symbol?.OriginalDefinition is { } symbol && seen.Add( symbol ) && given.TryGetValue( symbol, out var all ) )
						foreach ( var one in all ) Also( one );
					break;
			}
			if ( found.Count == 0 ) found.Add( own );
			return found;
		}

		bool Fits( ITypeSymbol from, ITypeSymbol to ) => models.Compilation.ClassifyConversion( from, to ) is { IsImplicit: true, IsReference: true } or { IsIdentity: true };

		static bool HasLambda( InvocationExpressionSyntax call ) => call.ArgumentList.Arguments.Any( x => x.Expression is AnonymousFunctionExpressionSyntax );

		static ExpressionSyntax Receiver( SemanticModel model, InvocationExpressionSyntax call )
		{
			if ( model.GetSymbolInfo( call ).Symbol is not IMethodSymbol method ) return null;
			if ( method.MethodKind != MethodKind.ReducedExtension ) return call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
			return call.Expression switch
			{
				MemberAccessExpressionSyntax access => access.Expression,
				MemberBindingExpressionSyntax => call.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression,
				_ => null
			};
		}

		/// <summary>Why the engine can refuse this call, or null.</summary>
		public string Mixed( SemanticModel model, InvocationExpressionSyntax call )
		{
			if ( model.GetSymbolInfo( call ).Symbol is not IMethodSymbol { IsGenericMethod: true, IsExtensionMethod: true } method || HasLambda( call ) || Receiver( model, call ) is not { } from ) return null;
			if ( call.DescendantNodes().OfType<GenericNameSyntax>().Any( x => x == (call.Expression as MemberAccessExpressionSyntax)?.Name ) ) return null;
			var said = Held( model.GetTypeInfo( from ).Type );
			if ( said is null ) return null;
			var other = Holds( from ).FirstOrDefault( x => !Same( x, said ) );
			if ( other is null ) return null;
			var name = method.Name;

			// Two sequences with nothing in common have no type the engine could choose.
			if ( name is "Concat" or "Union" or "Except" or "Intersect" && call.ArgumentList.Arguments.FirstOrDefault()?.Expression is { } next )
				foreach ( var second in Holds( next ) )
					if ( !Fits( second, other ) && !Fits( other, second ) )
						return $"{name} can get {other.Name} and {second.Name} here, not {said.Name}, and the engine finds no common type (use Select( x => ({said.Name})x ))";

			if ( model.GetTypeInfo( call ) is not { Type: INamedTypeSymbol { TypeKind: TypeKind.Class, IsGenericType: true } made } || !made.TypeArguments.Any( x => Same( x, said ) ) ) return null;
			SyntaxNode at = call;
			while ( at.Parent is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } ) at = at.Parent;
			var kept = at.Parent is EqualsValueClauseSyntax or AssignmentExpressionSyntax or ReturnStatementSyntax or ArgumentSyntax or ArrowExpressionClauseSyntax;
			if ( !kept || !Same( model.GetTypeInfo( at as ExpressionSyntax ?? call ).ConvertedType, made ) ) return null;
			return $"{name} can give a {made.Name}<{other.Name}> here, not a {made.Name}<{said.Name}> (use new {made.Name}<{said.Name}>( ... ))";
		}
	}

	// ---- scripts inside PowerShell files

	static readonly System.Text.RegularExpressions.Regex Unknown = new( "__[A-Z][A-Z0-9_]*?__" );
	static readonly System.Text.RegularExpressions.Regex Condition = new( @"(?<=\bif \( !?)__[A-Z][A-Z0-9_]*?__(?= \)| &&| \|\|)|(?<=(?:&&|\|\|) !?)__[A-Z][A-Z0-9_]*?__(?= \)| &&| \|\||;)" );

	static readonly System.Text.RegularExpressions.Regex Kept = new( @"(\b(?:var|bool) (\w+) = )__[A-Z][A-Z0-9_]*?__;" );

	public sealed record Snippet( string Name, string Text, Func<int, int> Place, SyntaxTree Tree );

	/// <summary>The scripts PowerShell files send, for the checks above. The first line of each file says where it is from.</summary>
	public static List<Snippet> Snippets( string folder, CSharpParseOptions parse )
	{
		var found = new List<Snippet>();
		if ( !Directory.Exists( folder ) ) return found;
		var places = new Dictionary<string, Dictionary<string, int>>();
		foreach ( var file in Directory.GetFiles( folder ).OrderBy( x => x, StringComparer.Ordinal ) )
		{
			var whole = File.ReadAllText( file ).Replace( "\r", "" );
			var end = whole.IndexOf( '\n' );
			var head = whole[..end].Split( '|' );
			var text = whole[(end + 1)..];
			if ( !places.TryGetValue( head[1], out var source ) )
			{
				places[head[1]] = source = new();
				var row = 0;
				foreach ( var written in File.ReadLines( head[1] ) ) source.TryAdd( written.Trim(), ++row );
			}
			var scripts = new List<string>();
			if ( head[0] == "Invoke-Script" ) scripts.Add( text );
			else
				foreach ( var call in CSharpSyntaxTree.ParseText( text, new( LanguageVersion.Preview, kind: SourceCodeKind.Script ) ).GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>() )
					if ( call.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Run" or "CreateScript" } access && access.Expression.ToString().EndsWith( "Scripting" )
						&& call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal ) scripts.Add( literal.Token.ValueText.Replace( "\r", "" ) );

			foreach ( var sent in scripts )
			{
				// What stands where only a yes or no can is one. The rest is tried as each kind of value it could be.
				var script = Condition.Replace( sent, "true" );
				// So is one kept in a local that is asked as a yes or no further on.
				script = Kept.Replace( script, x => System.Text.RegularExpressions.Regex.IsMatch( script, $@"(?:\bif \( !?|&& !?|\|\| !?|!){x.Groups[2].Value}(?= \)| &&| \|\||;)|\b{x.Groups[2].Value} \? " ) ? x.Groups[1].Value + "true;" : x.Value );
				var lines = script.Split( '\n' );
				// Where the line stands in the PowerShell file; the call itself when it was put together from pieces.
				int Place( int line )
				{
					var wanted = line >= 1 && line <= lines.Length ? lines[line - 1].Trim() : "";
					return wanted.Length > 3 && source.TryGetValue( wanted, out var at ) ? at : int.Parse( head[2] );
				}
				var name = head[3];
				var plain = Unknown.Replace( script, "1" );
				var root = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText( plain, parse ).GetRoot();
				var body = new StringBuilder();
				foreach ( var use in root.Usings ) body.Append( use.ToFullString().Replace( '\n', ' ' ) );
				body.Append( $"\nstatic class Snippet{found.Count} {{ static async System.Threading.Tasks.Task<object> Run() {{\n" );
				var from = root.Usings.Count > 0 ? root.Usings.FullSpan.End : 0;
				var line = plain[..from].Count( x => x == '\n' ) + 1;
				foreach ( var one in plain[from..].Split( '\n' ) ) body.Append( $"#line {Place( line++ )} \"{name}\"\n{one}\n" );
				body.Append( "\nreturn null; } }" );
				found.Add( new( name, script, Place, CSharpSyntaxTree.ParseText( body.ToString(), parse, name ) ) );
			}
		}
		return found;
	}

	// Each placeholder as a number or a yes in every mix, likeliest first, then all as nothing. A real refusal fails with any of them.
	static IEnumerable<Dictionary<string, string>> Values( string script )
	{
		var names = Unknown.Matches( script ).Select( x => x.Value ).Distinct().ToArray();
		for ( var mix = 0; mix < 1 << Math.Min( names.Length, 6 ); mix++ )
			yield return names.Select( ( name, i ) => (name, i) ).ToDictionary( x => x.name, x => x.i < 6 && (mix >> x.i & 1) == 1 ? "true" : "1" );
		if ( names.Length == 0 ) yield break;
		foreach ( var value in new[] { "null", "" } ) yield return names.ToDictionary( x => x, _ => value );
	}

	/// <summary>Has the engine compile each of them, without running it.</summary>
	public static bool Compile( List<Snippet> snippets )
	{
		var bad = 0;
		foreach ( var (name, script, place, _) in snippets )
		{
			var lines = script.Split( '\n' );
			Sandbox.Script asked = null;
			var first = script;
			foreach ( var values in Values( script ) )
			{
				var tried = Unknown.Replace( script, x => values[x.Value] );
				var one = Game.Scripting.CreateScript( tried );
				if ( one.Compile() ) { asked = null; break; }
				// The first try is the likeliest, so its error is the one to tell.
				if ( asked is null ) (asked, first) = (one, tried);
			}
			if ( asked is null ) continue;

			// A command's own error names no line, only how far into the text it is.
			var at = asked.LastError is { Start: > 0 } error && error.Start <= first.Length ? first[..error.Start].Count( x => x == '\n' ) + 1 : 0;
			var shown = at >= 1 && at <= lines.Length ? lines[at - 1].Trim() : "";
			var said = $"{name}({place( at )}): {asked.LastError?.Message ?? "no answer"}{(shown.Length > 0 ? " in: " + shown : "")}";
			// Left open here, or in the piece just before it.
			var before = at > 1 && at <= lines.Length ? lines[at - 2] : "";
			if ( Unknown.IsMatch( shown ) || Unknown.IsMatch( before ) ) Console.WriteLine( $"note: not read, it needs a value known only when it runs: {said}" );
			else { bad++; Console.WriteLine( $"refused snippet: {said}" ); }
		}
		if ( snippets.Count > 0 ) Console.WriteLine( $"{(bad == 0 ? "PASS" : "FAIL")} snippets: {snippets.Count} compiled, {bad} refused" );
		return bad == 0;
	}
}
