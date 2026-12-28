using System.Reflection;
using System.Text.RegularExpressions;

// U1-08: a player's client build ships the rp_dev_* commands, so each must refuse outside the editor dev session.
// A presence check over source: the command, or every method of a name it calls, asks DrnDevSession.Active or
// DevSessionFor. The look-only preview needs the editor instead.
static class ConCmdChecks
{
	static readonly Regex Command = new( @"\[ConCmd\(\s*""(rp_dev\w*)""[^\]]*\]" );
	static readonly Regex Gate = new( @"\bDrnDevSession\.Active\b|\bDevSessionFor\(" );
	static readonly HashSet<string> EditorOnly = new() { "rp_dev_look" };

	internal static void Run( Action<bool, string> check )
	{
		var code = typeof( ConCmdChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnCode" ).Value;
		var sources = Directory.EnumerateFiles( Path.Combine( code, "Roleplay" ), "*.*", SearchOption.AllDirectories )
			.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
			.ToDictionary( f => f, f => Blank( string.Join( "\n", File.ReadLines( f ).Where( l => !l.TrimStart().StartsWith( "//" ) ) ) ) );

		bool Gated( string body, string name, int depth )
		{
			if ( Gate.IsMatch( body ) ) return true;
			if ( depth == 0 ) return false;
			foreach ( var call in Regex.Matches( body, @"\b(Dev\w+)\(" ).Select( m => m.Groups[1].Value ).Distinct().Where( c => c != name ) )
			{
				var definitions = sources.Values.SelectMany( text => Regex.Matches( text, $@"(?m)^\s*(?:\w+\s+)*(?:void|bool|string)\s+{call}\s*\(" )
					.Select( m => Body( text, m.Index ) ) ).ToList();
				if ( definitions.Count > 0 && definitions.All( d => Gated( d, call, depth - 1 ) ) ) return true;
			}
			return false;
		}

		var commands = 0;
		var open = new List<string>();
		foreach ( var text in sources.Values )
			foreach ( Match match in Command.Matches( text ) )
			{
				commands++;
				var name = match.Groups[1].Value;
				var body = Body( text, match.Index + match.Length );
				if ( EditorOnly.Contains( name ) ? !body.Contains( "!Application.IsEditor" ) : !Gated( body, "", 1 ) ) open.Add( name );
			}
		check( commands >= 40 && open.Count == 0, $"each of the {commands} rp_dev commands refuses outside the dev session: " + string.Join( ", ", open ) );

		// The reader itself: a gate is found past brackets in help text, and its absence is noticed.
		bool Sample( string source ) { var text = Blank( source ); return Gated( Body( text, Command.Match( text ).Index + Command.Match( text ).Length ), "", 0 ); }
		check( Sample( "[ConCmd( \"rp_dev_a\", Help = \"x [poll 0|1]; y\" )]\nvoid A() { if ( !DrnDevSession.Active ) return; Log.Info( $\"a {F( \"b\" )} c\" ); }" )
			&& !Sample( "[ConCmd( \"rp_dev_b\", Help = \"DrnDevSession.Active\" )]\nvoid B() { Give(); }\nbool C => DrnDevSession.Active;" ), "the command reader finds a gate and notices a missing one" );
	}

	// String and char contents other than command names are emptied, so brackets and words in them read as nothing.
	// Every literal is matched, command names too: skipping one would pair its closing quote with the next string.
	static string Blank( string source ) => Regex.Replace( source, @"\$""(?:\\.|\{\{|\{(?:[^{}""\n]|""(?:\\.|[^""\\\n])*"")*\}|[^""\\{\n])*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])'",
		m => m.Value.StartsWith( "\"rp_dev", StringComparison.Ordinal ) ? m.Value : m.Value[0] == '\'' ? "' '" : "\"\"" );

	// From a declaration to the end of its block, or of its expression body.
	static string Body( string text, int start )
	{
		var depth = 0;
		var parens = 0;
		for ( var i = start; i < text.Length; i++ )
		{
			var c = text[i];
			if ( c == '(' ) parens++;
			else if ( c == ')' ) parens--;
			else if ( c == '{' ) depth++;
			else if ( c == '}' && --depth == 0 && parens == 0 ) return text[start..(i + 1)];
			else if ( c == ';' && depth == 0 && parens == 0 ) return text[start..(i + 1)];
		}
		return "";
	}
}
