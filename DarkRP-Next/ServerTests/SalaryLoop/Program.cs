// The salary tick once had no caller at all, so an owner who switched automatic pay on never got any.
using System.Text.RegularExpressions;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var manager = GameManager.Current = new GameManager();
	_ = new DarkRPNext.DrnSalarySystem( manager.Scene );
	GameObjectSystem.Listened();
	GameObjectSystem.Listened();
	Check( manager.Ticks == 2, "every frame gives the salary tick a turn" );
	_ = new DarkRPNext.DrnSalarySystem( new Scene() );
	GameObjectSystem.Listened();
	Check( manager.Ticks == 2, "another scene's system pays nobody" );
	GameManager.Current = null;
	GameObjectSystem.Listened();
	Check( manager.Ticks == 2, "no manager, no tick" );

	var folder = new DirectoryInfo( AppContext.BaseDirectory );
	while ( folder is not null && !Directory.Exists( Path.Combine( folder.FullName, "Code", "Roleplay" ) ) ) folder = folder.Parent;
	var code = Directory.EnumerateFiles( Path.Combine( folder!.FullName, "Code", "Roleplay" ), "*.cs", SearchOption.AllDirectories )
		.Select( File.ReadAllText ).ToArray();
	var ticks = code.SelectMany( text => Regex.Matches( text, @"(?:private|partial) void (Advance\w+)\(\s*\)" ) )
		.Select( m => m.Groups[1].Value ).Distinct().ToArray();
	var uncalled = ticks.Where( name => !code.Any( text => Regex.IsMatch( text, @"(?<!void )\b" + name + @"\(\s*\)" ) ) ).ToArray();
	Check( ticks.Contains( "AdvanceSalaries" ) && uncalled.Length == 0, "host ticks nothing calls: " + string.Join( ", ", uncalled ) );

	Console.WriteLine( $"PASS salary loop ({checks} checks)" );
} );
