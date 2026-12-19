using System.Text.RegularExpressions;

// H1-10: Sandbox's world save is unreachable in DarkRP Next, so a load can never bring back stale player copies
// (Docs/Team/SandboxUpdate.md, "Sandbox world saves and player profiles"). Pins:
// - outside Code/Save, only the files below name SaveSystem: Sandbox's own save UI (reached only from its SpawnMenu,
//   which DrnSpawnRouter replaces) and metadata-only readers. A new caller after an upstream update fails here so
//   it is reviewed before it can load a world.
// - Code/Roleplay names neither SaveSystem nor Sandbox's save UI, so DarkRP Next never offers a save or load.
static class SaveRoutes
{
	internal static readonly Dictionary<string, string> Known = new()
	{
		["Code/Player/PlayerLoadout.cs"] = "loadouts in the save's metadata",
		["Code/UI/Components/WorkshopBrowser.razor"] = "Sandbox workshop browser (unmounted)",
		["Code/UI/SpawnMenu/SaveMenu.razor"] = "Sandbox save menu (unmounted)",
		["Code/UI/SpawnMenu/Saves/SavesPage.cs"] = "Sandbox saves page (unmounted)",
		["Code/Utility/SandboxWorkshop.cs"] = "workshop filter by save version",
	};

	static readonly Regex Comments = new( @"//[^\n]*|/\*.*?\*/|@\*.*?\*@", RegexOptions.Singleline );
	static readonly Regex SaveName = new( @"\bSaveSystem\b" );
	static readonly Regex SaveUi = new( @"\b(SaveSystem|SaveMenu|SavesPage|WorkshopBrowser)\b" );

	internal static Dictionary<string, string> Load( string root )
	{
		var code = Path.Combine( root, "Code" );
		return Directory.EnumerateFiles( code, "*.*", SearchOption.AllDirectories )
			.Where( p => p.EndsWith( ".cs" ) || p.EndsWith( ".razor" ) )
			.ToDictionary( p => Path.GetRelativePath( root, p ).Replace( '\\', '/' ), p => File.ReadAllText( p ) );
	}

	internal static List<string> Problems( Dictionary<string, string> sources )
	{
		var problems = new List<string>();
		foreach ( var (path, raw) in sources )
		{
			var text = Comments.Replace( raw, "" );
			if ( path.StartsWith( "Code/Roleplay/" ) )
			{
				if ( SaveUi.Match( text ) is { Success: true } m )
					problems.Add( $"{path} names {m.Value}: DarkRP Next must not offer a Sandbox world save or load (H1-10)" );
			}
			else if ( !path.StartsWith( "Code/Save/" ) && SaveName.IsMatch( text ) && !Known.ContainsKey( path ) )
				problems.Add( $"{path} names SaveSystem and is not a known save route: review it (H1-10) and add it to SaveRoutes.Known" );
		}
		foreach ( var path in Known.Keys )
		{
			if ( !sources.TryGetValue( path, out var text ) || !SaveName.IsMatch( Comments.Replace( text, "" ) ) )
				problems.Add( $"{path} no longer names SaveSystem: remove it from SaveRoutes.Known" );
		}
		return problems;
	}
}
