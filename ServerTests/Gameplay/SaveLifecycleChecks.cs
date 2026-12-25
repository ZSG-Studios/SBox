using System.Text.RegularExpressions;

// H1-10 pins (2) and (3) (Docs/Team/SandboxUpdate.md, "Sandbox world saves and player profiles"). Pin (1), that
// nothing reaches Sandbox's SaveSystem, runs in the SandboxCore suite (SaveRoutes.cs).
internal static class SaveLifecycleChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var roleplay = Path.Combine( RepoRuleChecks.FindRoot(), "Code", "Roleplay" );
		var files = Directory.EnumerateFiles( roleplay, "*.cs", SearchOption.AllDirectories )
			.ToDictionary( f => Path.GetRelativePath( roleplay, f ).Replace( '\\', '/' ),
				f => Regex.Replace( File.ReadAllText( f ), @"/\*.*?\*/|//[^\n]*", "", RegexOptions.Singleline ) );

		// (2) The profile stores are files under the server data folder (P-38 pins FileSystem.Data) and never scene state.
		var stores = files.Where( f => f.Key.StartsWith( "Core/Server/Accounts/" ) || f.Key is "Core/Server/DrnRevisionStore.Server.cs"
			or "Modules/Loadouts/Server/DrnLayoutStore.Server.cs" ).ToList();
		var scene = new Regex( @"\b(GameObject|Component|Scene|PlayerData|SaveSystem)\b|\[(Sync|Property)\b" );
		var touching = stores.Where( f => scene.IsMatch( f.Value ) ).Select( f => $"{f.Key}: {scene.Match( f.Value ).Value}" ).ToList();
		check( stores.Count >= 10 && touching.Count == 0,
			$"H1-10 (2): the {stores.Count} profile store files name no scene object, component, PlayerData or synced property: " + string.Join( "; ", touching ) );

		// (2) The public copies on PlayerData (saved with the scene) flow one way, profile to scene: host-set only, written
		// only by their own setters, and no host file reads them back as authority.
		string[] copies = ["PublicJobId", "PublicJobTitle", "PublicJobTitleFrench", "PublicBusinessName", "PublicBusinessRole"];
		var owners = new[] { "Modules/Jobs/Shared/PlayerData.PublicJob.cs", "Modules/Jobs/Shared/PlayerData.PublicBusiness.cs" };
		foreach ( var copy in copies )
		{
			check( owners.Any( o => files[o].Contains( $"[Sync( SyncFlags.FromHost )] public string {copy} {{ get; internal set; }}" ) ),
				$"H1-10 (2): {copy} is a host-synced copy with an internal setter" );
			var writers = files.Where( f => !owners.Contains( f.Key ) && Regex.IsMatch( f.Value, $@"\b{copy}\s*=[^=]" ) ).Select( f => f.Key ).ToList();
			check( writers.Count == 0, $"H1-10 (2): only SetPublicJob/SetPublicBusiness write {copy}: " + string.Join( ", ", writers ) );
		}
		var readers = files.Where( f => f.Key.EndsWith( ".Server.cs" ) && Regex.IsMatch( f.Value, @"\.Public(Job|Business)\w*\b(?!\s*\()" ) ).Select( f => f.Key ).ToList();
		check( readers.Count == 0, "H1-10 (2): no host file reads a PlayerData public copy back (the profile files are the authority): " + string.Join( ", ", readers ) );
		var activities = files["Modules/Activities/Server/DrnActivitiesHost.Server.cs"];
		check( activities.Contains( "if ( Rp.Jobs.TryGetCurrent( owner, out var current ) && !string.IsNullOrEmpty( current ) ) job = current;" ),
			"H1-10 (2): the one shared reader of PublicJobId (DrnActivitiesHost.JobOf) is overridden on the host by the live job" );

		// (3) No load handler exists yet, so a load can't restore anything into the game's own state. The day one is
		// added (Server's AfterLoad republish), this fails so pin (3) is written against it: a load must republish
		// every public copy from the profile files and never restore a profile from the save.
		// ISceneLoadingEvents has its own BeforeLoad and AfterLoad for scene loads. Only that explicit form is not a save handler.
		var handlers = files.Where( f => Regex.IsMatch( Regex.Replace( f.Value, @"\bISceneLoadingEvents\.(BeforeLoad|AfterLoad)\s*\(", "" ),
			@"\bISaveEvents\b|\b(BeforeLoad|AfterLoad|BeforeSave|AfterSave)\s*\(" ) ).Select( f => f.Key ).ToList();
		check( handlers.Count == 0, "H1-10 (3): Code/Roleplay has no world-save handler yet; a new one needs QA's AfterLoad pin first (republish from profiles, never restore a profile): " + string.Join( ", ", handlers ) );
	}
}
