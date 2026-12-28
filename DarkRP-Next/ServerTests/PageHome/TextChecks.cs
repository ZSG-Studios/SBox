using System.Text.RegularExpressions;

// U6-18: no console command or F-key in text a player reads, apart from the F4 bind hint the user asked for.
static class TextChecks
{
	public static void Run( Action<bool, string> check )
	{
		var root = Path.GetFullPath( Source.Code );
		var files = Directory.EnumerateFiles( root, "*.*", SearchOption.AllDirectories )
			.Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
			.Select( f => (Full: f, Name: f[(root.Length + 1)..].Replace( '\\', '/' )) )
			.Where( f => (f.Name.StartsWith( "Client/" ) || (f.Name.StartsWith( "Modules/" ) && f.Name.Contains( "/Client/" )))
				&& !f.Name.Contains( "Dev" ) && !f.Name.EndsWith( ".Server.cs" ) )
			.ToArray();
		check( files.Length > 100, $"the player UI files were found ({files.Length})" );

		var found = new List<string>();
		foreach ( var file in files )
		{
			var text = File.ReadAllText( file.Full );
			// Comments, console command declarations and log lines are not shown to players.
			text = Regex.Replace( text, "@\\*.*?\\*@|/\\*.*?\\*/", "", RegexOptions.Singleline );
			text = Regex.Replace( text, "(?m)(^|\\s)//.*$", "" );
			text = Regex.Replace( text, "(?m)^.*(ConCmd|ConVar|Log\\.(Info|Warning|Error)).*$", "" );
			foreach ( Match literal in Regex.Matches( text, "\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"" ) )
			{
				var value = literal.Value.Trim( '"' );
				// Only sentences: ids, paths and key names are not instructions.
				if ( !value.Contains( ' ' ) || value.Contains( "bind f4 rp_help" ) ) continue;
				// PrivateReplies.WithReplyKeys searches for these old phrases to replace them, and the payment command is
				// compared with what the host sent; neither is drawn.
				if ( file.Name == "Client/PrivateReplies.razor.cs" && value is "rp_pay_confirm {code:N}" or "Press F6 or Esc" or "press F6" or "Press F6" ) continue;
				if ( Regex.IsMatch( value, "\\brp_[a-z]|\\bconsole\\b|\\b[Pp]ress F\\d" ) ) found.Add( $"{file.Name}: {value}" );
			}
		}
		check( found.Count == 0, "technical instructions in player text:\n" + string.Join( "\n", found ) );
	}
}
