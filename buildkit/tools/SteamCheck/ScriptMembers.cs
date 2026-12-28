using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sandbox;

// Scripts may use only some types and members of the engine and of .NET, and the script engine refuses one when its line
// first runs ("Task.Result is unavailable to scripts"). This finds every one the scripts name and asks the engine's own
// script runtime, so there is no list to keep here. It reads names, not overloads, operators or indexers, but a member
// that is not public must itself be one the engine offers, and a property is asked for what the line does with it.
static class ScriptMembers
{
	const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

	public sealed record Program( ScriptUses.Models Models, SyntaxTree[] Trees, List<ScriptUses.Snippet> Sent, SyntaxTree Planted );

	const string PlantedName = "planted members";

	// Controls: each line marked BAD is refused by the engine when it runs, and no other is.
	static string Planted()
	{
		// Sandbox's own, when the game code checked has it.
		var player = AppDomain.CurrentDomain.GetAssemblies().Where( x => x.GetName().Name.StartsWith( "package." ) ).Select( x => x.GetType( "Player" ) ).FirstOrDefault( x => x is not null );
		var sandbox = player?.GetMethod( "ToggleNoclip", Hidden ) is { IsPublic: false } && player.GetProperty( "PlayerData" ) is not null;
		if ( !sandbox ) Console.WriteLine( "note: this game code has no hidden Player.ToggleNoclip, so the controls are the engine's own members only" );
		return """
			using System; using Sandbox;
			public class PlantedOther : Component
			{
				public int Open; internal int Inner; int shut; protected int Guarded;
				public int Half { get; private set; }
				public void Take( int one, int two = 0 ) { shut = one; Half = two; }
			}
			public class PlantedMore : PlantedOther { public int Extra; }
			public class PlantedMembers : Component
			{
				void Scripts( PlantedOther one, GameObject go )
				{
					one.Open = one.Inner + one.Half;
					one.Extra = 1;
					one.Enabled = true;
					one.Take( 1 );
					one.Missing = 1; // BAD
					one?.Missing(); // BAD
					one.shut = 1; // BAD
					one.Guarded = 1; // BAD
					one.Half = 1; // BAD
					one.Take(); // BAD
					one.Take( 1, 2, 3 ); // BAD
					(go.GetComponent<Component>() as PlantedOther).Missing = 1; // BAD
				}
				protected override void OnUpdate() { base.OnUpdate(); var a = GameObject.WorldPosition; }
				void Engine( Achievement one, AnimationGraph graph, GameObject go )
				{
					var a = one.Name;
					var b = one.CanUnlock; // BAD
					var c = one?.CanUnlock; // BAD
					var d = graph.Name;
					graph.Name = "x"; // BAD
					go.Name = "x";
					go.Name += "x";
					var e = go.NoSuchMemberHere; // BAD
					var f = new Sandbox.Audio.AudioMeter(); // BAD
					var g = new GameObject();
				}

			""".Replace( "\r", "" ) + (sandbox ? """
				void Game( Player player, GameObject go )
				{
					var a = player.PlayerData;
					player.ToggleNoclip(); // BAD
					player?.ToggleNoclip(); // BAD
					go.GetComponent<Player>().ToggleNoclip(); // BAD
					foreach ( var one in go.GetComponentsInChildren<Player>() ) one.ToggleNoclip(); // BAD
				}

			""".Replace( "\r", "" ) : "") + "}\n";
	}

	/// <summary>Reads every script with the C# compiler. Needs nothing of the engine, so it can run beside it.</summary>
	public static Program Read( Dictionary<string, string> files, byte[] gameCode, string managed, string usings, string snippets )
	{
		var parse = CSharpParseOptions.Default.WithLanguageVersion( LanguageVersion.Preview ).WithPreprocessorSymbols( "SANDBOX", "SERVER" );
		var trees = files.Select( x => CSharpSyntaxTree.ParseText( x.Value, parse, x.Key ) ).Append( CSharpSyntaxTree.ParseText( usings, parse, "usings" ) ).ToArray();
		var framework = ((string)AppContext.GetData( "TRUSTED_PLATFORM_ASSEMBLIES" )).Split( Path.PathSeparator )
			.Where( x => Path.GetFileName( x ).StartsWith( "System." ) || Path.GetFileName( x ) is "mscorlib.dll" or "netstandard.dll" );
		var engine = Directory.GetFiles( managed, "*.dll" ).Where( x => Path.GetFileName( x ).StartsWith( "Sandbox." ) || Path.GetFileName( x ).StartsWith( "Microsoft.AspNetCore." ) );
		var references = framework.Concat( engine ).GroupBy( Path.GetFileName ).Select( x => (MetadataReference)MetadataReference.CreateFromFile( x.First() ) )
			.Append( MetadataReference.CreateFromImage( gameCode ) );
		var sent = ScriptUses.Snippets( snippets, parse );
		var planted = CSharpSyntaxTree.ParseText( Planted(), parse, PlantedName );
		// Without All the compiler leaves out what is internal or private, and a use of it looks like no member at all.
		var compilation = CSharpCompilation.Create( "typed", trees.Concat( sent.Select( x => x.Tree ) ).Append( ScriptUses.PlantedTree( parse ) ).Append( planted ), references,
			new CSharpCompilationOptions( OutputKind.ConsoleApplication, metadataImportOptions: MetadataImportOptions.All ) );
		var models = new ScriptUses.Models( compilation );

		// Reading every script is the slow part, and each can be read on its own. A model keeps what it has read.
		System.Threading.Tasks.Parallel.ForEach( compilation.SyntaxTrees, x =>
		{
			foreach ( var name in x.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>() ) models.Of( x ).GetSymbolInfo( name );
		} );
		return new( models, trees, sent, planted );
	}

	/// <summary>Prints each type or member scripts can't use, by file and line. True when there is none.</summary>
	public static bool Check( System.Threading.Tasks.Task<Program> reading )
	{
		var resolver = typeof( ScriptSystem ).GetField( "_resolver", Hidden )?.GetValue( Game.Scripting );
		var runtime = typeof( ScriptSystem ).GetField( "_runtime", Hidden )?.GetValue( Game.Scripting );
		var asks = new[] { typeof( Type ), typeof( List<MemberInfo> ) };
		var open = resolver?.GetType().GetMethod( "GetMembers", asks );
		var inherited = resolver?.GetType().GetMethod( "GetBaseMembers", asks );
		var extensions = runtime?.GetType().GetMethod( "GetExtensionMethods", Hidden, new[] { typeof( string ) } );
		var globals = runtime?.GetType().GetMethod( "GetGlobalStaticMembers", Hidden, Type.EmptyTypes );
		var resolves = runtime?.GetType().GetMethods( Hidden ).Where( x => x.Name is "ResolveType" or "ResolveTypeFallback" && x.GetParameters().Length == 2 ).ToArray();
		if ( open is null || inherited is null || extensions is null || globals is null || resolves.Length != 2 )
		{
			Console.WriteLine( "FAIL script members: this engine's script runtime can't be asked" );
			return false;
		}

		var known = new Dictionary<(MethodInfo, Type), ILookup<string, int>>();
		// With a token, that very member and not another of its name.
		bool Has( MethodInfo ask, Type type, string member, int token = 0 )
		{
			if ( type is null ) return false;
			if ( !known.TryGetValue( (ask, type), out var names ) )
			{
				var members = new List<MemberInfo>();
				ask.Invoke( resolver, new object[] { type, members } );
				known[(ask, type)] = names = members.ToLookup( x => x.Name, x => x.HasMetadataToken() ? x.MetadataToken : 0 );
			}
			return token == 0 ? names.Contains( member ) : names[member].Contains( token );
		}
		bool Allows( Type type, string member, int token = 0 ) => Has( open, type, member, token );
		// C# may pick another class's extension of the same name than the script engine does.
		bool Extends( string member ) => ((MethodInfo[])extensions.Invoke( runtime, new object[] { member } )).Length > 0;
		// A script binds to the object it gets, which can offer what its declared type does not.
		var derived = new Dictionary<(Type, string), bool>();
		var engineKinds = AppDomain.CurrentDomain.GetAssemblies().Where( x => x.GetName().Name.StartsWith( "Sandbox." ) ).SelectMany( Kinds ).ToArray();
		bool Offers( Type type, string member )
		{
			if ( derived.TryGetValue( (type, member), out var found ) ) return found;
			return derived[(type, member)] = !type.IsGenericType && !type.IsSealed && engineKinds.Any( x => x != type && type.IsAssignableFrom( x ) && !x.ContainsGenericParameters && Allows( x, member ) );
		}
		static Type[] Kinds( Assembly assembly )
		{
			try { return assembly.GetTypes(); }
			catch ( ReflectionTypeLoadException e ) { return e.Types.Where( x => x is not null ).ToArray(); }
		}
		var global = ((MemberInfo[])globals.Invoke( runtime, null )).Select( x => x.Name ).ToHashSet();
		var types = new Dictionary<string, bool>();
		bool Names( Type type )
		{
			if ( type.IsGenericType ) type = type.GetGenericTypeDefinition();
			var name = type.FullName.Replace( '+', '.' );
			if ( types.TryGetValue( name, out var found ) ) return found;
			return types[name] = resolves.Any( x =>
			{
				try { return x.Invoke( runtime, new object[] { name, Enum.ToObject( x.GetParameters()[1].ParameterType, 0 ) } ) is not null; }
				catch ( TargetInvocationException ) { return false; }
			} );
		}

		// Controls: a check that can't tell these apart proves nothing.
		if ( !Allows( typeof( List<int> ), "Add" ) || !Allows( typeof( GameObject ), "WorldPosition" ) || Allows( typeof( System.Threading.Tasks.Task<bool> ), "Result" )
			|| !Offers( typeof( ITagSet ), "Has" ) || !Extends( "Where" ) || Extends( "AsParallel" )
			|| !Has( inherited, typeof( Component ), "OnUpdate" ) || !Names( typeof( GameObject ) ) || Names( typeof( File ) ) )
		{
			Console.WriteLine( "FAIL script members: blind" );
			return false;
		}

		var (models, trees, sent, planted) = reading.Result;
		var assemblies = AppDomain.CurrentDomain.GetAssemblies().GroupBy( x => x.GetName().Name ).ToDictionary( x => x.Key, x => x.Last() );
		Type Real( ITypeSymbol type )
		{
			// One of our own classes offers what its engine base does.
			while ( type is INamedTypeSymbol own && own.Locations.Any( x => x.IsInSource ) ) type = own.TypeKind == TypeKind.Interface ? null : own.BaseType;
			if ( type is null or ITypeParameterSymbol ) return typeof( object );
			if ( type is IArrayTypeSymbol array ) return array.Rank == 1 ? Real( array.ElementType )?.MakeArrayType() : null;
			if ( type is not INamedTypeSymbol named || named.TypeKind == TypeKind.Error ) return null;

			var arguments = new List<ITypeSymbol>();
			var name = named.MetadataName;
			for ( var at = named; at is not null; at = at.ContainingType )
			{
				arguments.InsertRange( 0, at.TypeArguments );
				if ( at.ContainingType is { } outer ) name = outer.MetadataName + "+" + name;
				else if ( !at.ContainingNamespace.IsGlobalNamespace ) name = at.ContainingNamespace.ToDisplayString() + "." + name;
			}
			var real = assemblies.TryGetValue( named.ContainingAssembly.Name, out var assembly ) ? assembly.GetType( name ) : null;
			real ??= Type.GetType( name ) ?? Type.GetType( name + ", " + named.ContainingAssembly.Name );
			if ( real is null || !real.IsGenericTypeDefinition ) return real;
			try { return real.MakeGenericType( arguments.Select( x => Real( x ) ?? typeof( object ) ).ToArray() ); }
			catch ( ArgumentException ) { return null; }
		}

		static bool Ours( ISymbol symbol ) => symbol.Locations.Any( x => x.IsInSource );

		// Every class the scripts make, to ask what an object of a class below the declared one offers.
		static IEnumerable<INamedTypeSymbol> All( INamespaceOrTypeSymbol from ) => from.GetMembers().OfType<INamespaceOrTypeSymbol>().SelectMany( x => x is INamedTypeSymbol type ? All( type ).Prepend( type ) : All( x ) );
		var kinds = All( models.Compilation.Assembly.GlobalNamespace ).ToArray();
		var below = new Dictionary<(ITypeSymbol, string), bool>();
		bool Below( ITypeSymbol type, string member )
		{
			if ( below.TryGetValue( (type, member), out var found ) ) return found;
			return below[(type, member)] = kinds.Any( x => x.GetMembers( member ).Any( m => m.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal ) && models.Compilation.ClassifyConversion( x, type ) is { IsImplicit: true, IsReference: true } );
		}

		var asked = 0;
		var unread = 0;
		var refused = new SortedSet<string>( StringComparer.Ordinal );
		var seen = new HashSet<int>();
		foreach ( var tree in trees.SkipLast( 1 ).Concat( sent.Select( x => x.Tree ) ).Append( planted ) )
		{
			var model = models.Of( tree );
			void Refuse( SyntaxNode at, string what )
			{
				// A joint script's lines are given as they stand in its PowerShell file.
				var place = tree.GetMappedLineSpan( at.Span );
				var line = place.StartLinePosition.Line + 1;
				if ( tree == planted ) seen.Add( line );
				else refused.Add( $"{place.Path}({line}): {what}" );
			}

			foreach ( var node in tree.GetRoot().DescendantNodes( x => x is not (AttributeListSyntax or UsingDirectiveSyntax) ) )
			{
				if ( Form( model, node ) is { } form ) Refuse( node, form );
				if ( node is BaseObjectCreationExpressionSyntax create )
				{
					var made = model.GetTypeInfo( create ).Type;
					// A struct's empty constructor and a type parameter's have no member to ask for.
					if ( made is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } || Ours( made ) || made.IsTupleType ) continue;
					if ( made.IsValueType && create.ArgumentList is null or { Arguments.Count: 0 } ) continue;
					var makes = Real( made );
					if ( makes is null ) { unread++; continue; }
					asked++;
					var which = model.GetSymbolInfo( create );
					if ( !Allows( makes, ".ctor" ) || Closed( which.Symbol ?? which.CandidateSymbols.FirstOrDefault() ) ) Refuse( create, "new " + made.ToDisplayString() );
					continue;
				}

				if ( node is not SimpleNameSyntax name ) continue;
				if ( name.Ancestors().OfType<InvocationExpressionSyntax>().Any( x => x.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" } ) ) continue;
				var info = model.GetSymbolInfo( name );
				var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
				var declared = On( model, name );
				if ( symbol is null && declared is not null && Ours( declared ) )
				{
					// A class of ours, or an object of one below it. Nothing of it is called this.
					if ( model.GetMemberGroup( name ).IsEmpty && !Below( declared, name.Identifier.Text ) && !Allows( Real( declared ), name.Identifier.Text ) && !Extends( name.Identifier.Text ) )
						Refuse( name, $"{declared.ToDisplayString()}.{name.Identifier.Text}" );
					asked++;
					continue;
				}
				if ( symbol is null )
				{
					// Not even hidden. The object may still offer what its declared type does not. A plain number stands
					// in a joint script for what is known only when it runs.
					if ( Receiver( name ) is not LiteralExpressionSyntax && declared is not null && model.GetMemberGroup( name ).IsEmpty && Real( declared ) is { } given && given != typeof( object ) )
					{
						asked++;
						var called = name.Identifier.Text;
						if ( !Allows( given, called ) && !Offers( given, called ) && !Extends( called ) ) Refuse( name, $"{declared.ToDisplayString()}.{called}" );
					}
					continue;
				}
				if ( symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsExtensionMethod: false } && info.CandidateReason == CandidateReason.OverloadResolutionFailure && Counted( name ) is { } count
					&& info.CandidateSymbols.OfType<IMethodSymbol>().All( x => count < x.Parameters.Count( p => !p.IsOptional && !p.IsParams ) || count > x.Parameters.Length && !x.Parameters.Any( p => p.IsParams ) ) )
				{
					Refuse( name, $"{symbol.ContainingType.ToDisplayString()}.{symbol.Name} with {count} arguments" );
					continue;
				}
				if ( Ours( symbol ) )
				{
					// A script's own classes are open to each other as C# says: what is private or protected is not offered.
					if ( symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol) || declared is null ) continue;
					asked++;
					var set = (symbol as IPropertySymbol)?.SetMethod;
					if ( info.CandidateReason == CandidateReason.Inaccessible ) Refuse( name, $"{symbol.ToDisplayString()}, which is not public," );
					else if ( symbol is IPropertySymbol && Uses( name ).Writes && !(set is null ? Within( model, name, symbol ) : model.IsAccessible( name.SpanStart, set )) ) Refuse( name, $"setting {symbol.ToDisplayString()}" );
					continue;
				}

				if ( symbol is INamedTypeSymbol { TypeKind: not (TypeKind.Error or TypeKind.Dynamic) } type )
				{
					if ( name.IsVar || type.IsTupleType || type.IsAnonymousType ) continue;
					var real = Real( type );
					if ( real is null ) { unread++; continue; }
					asked++;
					if ( !Names( real ) ) Refuse( name, "type " + type.ToDisplayString() );
					continue;
				}

				if ( symbol is IMethodSymbol { MethodKind: not (MethodKind.Ordinary or MethodKind.ReducedExtension) } or not (IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol) ) continue;
				if ( symbol.ContainingType is not { } owner || owner.TypeKind == TypeKind.Enum || owner.IsTupleType || owner.IsAnonymousType ) continue;

				var home = Real( owner );
				if ( home is null ) { unread++; continue; }
				asked++;
				if ( symbol is IMethodSymbol { IsExtensionMethod: true } or IMethodSymbol { MethodKind: MethodKind.ReducedExtension } && !Closed( symbol ) && Extends( symbol.Name ) ) continue;
				// C# takes a hidden member only when no open one fits.
				if ( Closed( symbol ) && symbol.OriginalDefinition.MetadataToken is var token && !Allows( home, symbol.Name, token ) && !Has( inherited, home, symbol.Name, token ) )
				{
					Refuse( name, $"{owner.ToDisplayString()}.{symbol.Name}, which is not public," );
					continue;
				}
				if ( symbol is IEventSymbol ) continue;
				if ( symbol is IPropertySymbol { ReturnsByRef: false } property )
				{
					var (reads, writes) = Uses( name );
					if ( writes && Closed( property.SetMethod ) ) { Refuse( name, $"setting {owner.ToDisplayString()}.{symbol.Name}" ); continue; }
					if ( reads && Closed( property.GetMethod ) ) { Refuse( name, $"reading {owner.ToDisplayString()}.{symbol.Name}" ); continue; }
				}
				if ( Allows( home, symbol.Name ) ) continue;

				var on = Receiver( name );
				if ( on is null or BaseExpressionSyntax or ThisExpressionSyntax )
				{
					// Our own class uses what it inherits, or one of the functions every script has.
					if ( on is null && symbol.IsStatic && global.Contains( symbol.Name ) ) continue;
					var self = name.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } inside ? Real( model.GetDeclaredSymbol( inside ) ) : null;
					if ( Allows( self, symbol.Name ) || Has( inherited, self, symbol.Name ) || Has( inherited, home, symbol.Name ) ) continue;
				}
				else if ( !symbol.IsStatic && (Allows( Real( model.GetTypeInfo( on ).Type ), symbol.Name ) || ((symbol.IsAbstract || symbol.IsVirtual || symbol.IsOverride) && Offers( home, symbol.Name ))) ) continue;
				Refuse( name, $"{owner.ToDisplayString()}.{symbol.Name}" );
			}
		}
		foreach ( var line in refused ) Console.WriteLine( $"refused member: {line} is unavailable to scripts" );
		var lines = planted.ToString().Split( '\n' );
		var want = lines.Select( ( text, i ) => (text, Line: i + 1) ).Where( x => x.text.Contains( "// BAD" ) ).Select( x => x.Line ).ToHashSet();
		foreach ( var line in want.Except( seen ) ) Console.WriteLine( $"blind: a refused member is not seen: {lines[line - 1].Trim()}" );
		foreach ( var line in seen.Except( want ) ) Console.WriteLine( $"blind: a good member is refused: {lines[line - 1].Trim()}" );
		var good = refused.Count == 0 && asked > 0 && want.Count > 0 && seen.SetEquals( want );
		Console.WriteLine( $"{(good ? "PASS" : "FAIL")} script members: {asked} uses checked, {refused.Count} refused, {unread} not read, {want.Count} planted ones" );
		var uses = ScriptUses.Check( models, models.Compilation.SyntaxTrees.Where( x => x.FilePath is not ("usings" or PlantedName) ).ToArray(), Real );
		return good && uses;
	}

	static bool Closed( ISymbol symbol ) => symbol is { DeclaredAccessibility: Accessibility.Internal or Accessibility.Private or Accessibility.ProtectedAndInternal };

	// What stands before the dot.
	static ExpressionSyntax Receiver( SimpleNameSyntax name ) => name.Parent switch
	{
		MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
		MemberBindingExpressionSyntax binding => binding.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression,
		_ => null
	};

	// The type the member is asked of: what stands before the dot, or the object made when it stands in an initializer.
	static ITypeSymbol On( SemanticModel model, SimpleNameSyntax name )
	{
		var type = Receiver( name ) is { } from ? model.GetTypeInfo( from ).Type
			: name.Parent is AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ObjectInitializerExpression, Parent: BaseObjectCreationExpressionSyntax made } } put && put.Left == name ? model.GetTypeInfo( made ).Type
			: null;
		if ( Receiver( name ) is ThisExpressionSyntax or BaseExpressionSyntax ) return null;
		// A type itself stands before a static member.
		if ( type is null && Receiver( name ) is { } named ) type = model.GetSymbolInfo( named ).Symbol as ITypeSymbol;
		return type is { TypeKind: not (TypeKind.Error or TypeKind.Dynamic or TypeKind.TypeParameter) } ? type : null;
	}

	static bool Within( SemanticModel model, SyntaxNode at, ISymbol member ) => at.Ancestors().OfType<TypeDeclarationSyntax>().Any( x => SymbolEqualityComparer.Default.Equals( model.GetDeclaredSymbol( x ), member.ContainingType ) );

	// How many arguments the call of this name gives.
	static int? Counted( SimpleNameSyntax name )
	{
		SyntaxNode whole = Receiver( name ) is null ? name : name.Parent;
		return whole.Parent is InvocationExpressionSyntax call && call.Expression == whole ? call.ArgumentList.Arguments.Count : null;
	}

	static (bool Reads, bool Writes) Uses( SimpleNameSyntax name )
	{
		var whole = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name.Parent is MemberBindingExpressionSyntax binding ? binding : (ExpressionSyntax)name;
		return whole.Parent switch
		{
			AssignmentExpressionSyntax set when set.Left == whole => (!set.IsKind( SyntaxKind.SimpleAssignmentExpression ), true),
			PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression } => (true, true),
			PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } => (true, true),
			_ => (true, false)
		};
	}

	// Forms C# takes and the script engine refuses when the line first runs. Each was tried in the engine itself.
	static string Form( SemanticModel model, SyntaxNode node )
	{
		static bool Optional( ITypeSymbol type ) => type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
		// A null written in the call has no type there. One held in a variable, a member or a method's answer does.
		static bool Untyped( ExpressionSyntax value ) => value switch
		{
			LiteralExpressionSyntax literal => literal.Token.Text is "null" or "default",
			ParenthesizedExpressionSyntax inner => Untyped( inner.Expression ),
			ConditionalAccessExpressionSyntax => true,
			ConditionalExpressionSyntax either => Untyped( either.WhenTrue ) || Untyped( either.WhenFalse ),
			BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } fallback => Untyped( fallback.Right ),
			_ => false
		};

		if ( node is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } compare
			&& !compare.Left.IsKind( SyntaxKind.NullLiteralExpression ) && !compare.Right.IsKind( SyntaxKind.NullLiteralExpression ) )
			foreach ( var side in new[] { compare.Left, compare.Right } )
				if ( model.GetTypeInfo( side ).Type is INamedTypeSymbol type && Optional( type ) && (type.TypeArguments[0].Name is "Color" or "Angles") )
					return $"{compare.OperatorToken.Text} on {type.ToDisplayString()} (use Equals)";

		// Mounts, and throws "This syntax is not supported" when the method is first called.
		if ( node is YieldStatementSyntax ) return "yield (return a list)";

		if ( node is not InvocationExpressionSyntax call ) return null;
		if ( call.Expression is IdentifierNameSyntax { Identifier.Text: "ReferenceEquals" } ) return "ReferenceEquals without object. in front";
		var info = model.GetSymbolInfo( call );
		if ( (info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is not IMethodSymbol method ) return null;
		var given = call.ArgumentList.Arguments;
		var fits = method.ContainingType.GetMembers( method.Name ).OfType<IMethodSymbol>()
			.Where( x => x.Parameters.Length >= given.Count && x.Parameters.Skip( given.Count ).All( p => p.IsOptional || p.IsParams ) ).ToArray();
		for ( var i = 0; i < given.Count; i++ )
			if ( Untyped( given[i].Expression ) && fits.Count( x => !x.Parameters[i].Type.IsValueType || Optional( x.Parameters[i].Type ) ) > 1 )
				return $"{method.Name} with a null of no type, which fits several of its forms";
		return null;
	}
}
