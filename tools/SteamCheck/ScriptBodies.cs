using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sandbox;

// Loading a script checks its declarations only: the engine compiles a method's body when it is first called, so a line it
// refuses throws in the game ("Cannot infer an unambiguous compatible delegate signature for 'Any'"). This has the engine
// compile every body of every loaded class, its lambdas and local functions with it, without running any.
static class ScriptBodies
{
	const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

	/// <summary>Prints each body the engine refuses, by file and line. True when there is none.</summary>
	public static bool Check()
	{
		var (count, refused, missing) = Compile();
		if ( missing is not null ) { Console.WriteLine( $"FAIL script bodies: this engine's {missing} can't be asked" ); return false; }
		foreach ( var line in refused ) Console.WriteLine( $"refused body: {line}" );
		var good = refused.Count == 0 && count > 0;

		// Controls: one bad line in each place a body can be, and good ones beside them. Loaded last, as they replace the scripts.
		var blind = Controls();
		foreach ( var line in blind ) Console.WriteLine( $"blind: {line}" );
		Console.WriteLine( $"{(good && blind.Count == 0 ? "PASS" : "FAIL")} script bodies: {count} compiled, {refused.Count} refused" );
		return good && blind.Count == 0;
	}

	static (int Count, SortedSet<string> Refused, string Missing) Compile()
	{
		var refused = new SortedSet<string>( StringComparer.Ordinal );
		var module = Get( Game.Scripting, "Module" );
		if ( module is null ) return (0, refused, "ScriptSystem.Module");
		var hosts = new List<object> { Get( module, "host" ) };
		if ( Get( module, "addedHosts" ) is IEnumerable added ) hosts.AddRange( added.Cast<object>() );
		var count = 0;
		foreach ( var host in hosts )
		{
			if ( host is null ) continue;
			var bodies = Get( Get( Get( host, "template" ), "code" ), "DeferredMethods" );
			if ( bodies is null ) return (0, refused, "list of methods");
			var ask = bodies.GetType().GetMethod( "GetBody", Any );
			if ( ask is null || Get( bodies, "methods" ) is not Array methods || Get( bodies, "Definitions" ) is not Array classes ) return (0, refused, "body compiler");
			// A method nobody has asked for yet has an empty place in the list. Naming a class's methods fills them in.
			foreach ( var one in classes )
				if ( Get( one, "DeclaredMethods" ) is IEnumerable declared ) foreach ( var _ in declared ) { }
			foreach ( var method in methods )
			{
				if ( method is null ) return (count, refused, "methods, some of them,");
				count++;
				try { ask.Invoke( bodies, new[] { method } ); }
				catch ( TargetInvocationException e ) { refused.Add( Describe( method, e.InnerException ) ); }
			}
		}
		return (count, refused, null);
	}

	static object Get( object from, string name )
	{
		for ( var type = from?.GetType(); type is not null; type = type.BaseType )
		{
			if ( type.GetField( name, Any | BindingFlags.DeclaredOnly ) is { } field ) return field.GetValue( from );
			if ( type.GetProperty( name, Any | BindingFlags.DeclaredOnly ) is { } property ) return property.GetValue( from );
		}
		return null;
	}

	// The place the engine names, or the method when it names none.
	static string Describe( object method, Exception error )
	{
		var at = Breen.ScriptStackTrace.GetFrames( error )?.FirstOrDefault( x => x.Line > 0 );
		var name = $"{Get( Get( Get( method, "Owner" ), "Type" ), "Name" )}.{Get( method, "Name" )}";
		return at is null ? $"{name}: {error.Message}" : $"{at.FilePath}({at.Line},{at.Column}): {name}: {error.Message}";
	}

	// One line the engine refuses in each place code can be, then the same places without it.
	static List<string> Controls()
	{
		const string Bad = "new List<(string A, string B)>().Count";
		var places = new Dictionary<string, string>
		{
			["method"] = "public int Method() => BAD;",
			["second method"] = "public int Fine() => 1; public int Second() => BAD;",
			["constructor"] = "public Probe() { var a = BAD; }",
			["field"] = "public int Field = BAD;",
			["getter"] = "public int Getter => BAD;",
			["setter"] = "public int Setter { get => 1; set { var a = BAD; } }",
			["lambda"] = "public void Lambda() { Action f = () => { Func<int> g = () => BAD; }; }",
			["Linq"] = "public int Linq( List<int> l ) => l.Where( x => l.Any( y => y > BAD ) ).Count();",
			["local function"] = "public void Local() { int L() { return BAD; } }",
			["async"] = "public async Task Wait() { await Task.CompletedTask; var a = BAD; }",
			["branch never taken"] = "public void Never( bool b ) { if ( b ) if ( !b ) { var a = BAD; } }",
			["override"] = "protected override void OnUpdate() { var a = BAD; }",
			["method group on a value of no type"] = "readonly List<string> known = new(); readonly Dictionary<string, List<string>> all = new(); public bool Group() { var some = all.TryGetValue( \"a\", out var found ) ? found : null; return some.Any( known.Contains ); }",
		};
		const string Good = "public int Method() => 1; public int Field = 1; readonly HashSet<string> known = new(); public bool Group( List<string> some ) => some.Any( known.Contains ) || some.Any( x => x == \"a\" );";

		(bool Loaded, bool Asked, int Refused) Try( string source )
		{
			var loaded = Game.Scripting.LoadFiles( new Dictionary<string, string> { ["shared/probe.csx"] = "using System; using System.Linq; using System.Collections.Generic; using System.Threading.Tasks; using Sandbox;\n" + source.Replace( "BAD", Bad ) } );
			var (count, refused, missing) = Compile();
			return (loaded.Diagnostics.Count == 0, missing is null && count > 0, refused.Count);
		}
		var blind = new List<string>();
		foreach ( var (place, text) in places )
			if ( Try( $"public class Probe : Component {{ {text} }}" ) is not { Loaded: true, Asked: true, Refused: > 0 } ) blind.Add( $"a refused line in a {place} is not seen" );
		// Code outside a class is compiled when the file loads.
		if ( Try( "Action f = () => { var a = BAD; };" ).Loaded ) blind.Add( "a refused line outside a class is not seen" );
		if ( Try( $"public class Probe : Component {{ {Good} }}" ) is not { Loaded: true, Asked: true, Refused: 0 } ) blind.Add( "good lines are refused" );
		return blind;
	}

}
