using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( "FAIL " + what );
		checks++;
	}

	string file = null;
	var writes = 0;
	var warnings = new List<string>();
	DowntownGlassBook Open() => new( () => file, text => { file = text; writes++; }, warnings.Add );

	var book = Open();
	Check( book.Get( "downtown.dxglass001" ) == WindowUpgrade.None && writes == 0, "no file: nothing fitted, nothing written" );
	Check( book.Set( "downtown.dxglass001", WindowUpgrade.Mesh ) && book.Set( "downtown.dxglass002", WindowUpgrade.Bulletproof ), "saves" );
	var restarted = Open();
	Check( restarted.Get( "downtown.dxglass001" ) == WindowUpgrade.Mesh, "mesh survives a restart" );
	Check( restarted.Get( "downtown.dxglass002" ) == WindowUpgrade.Bulletproof, "bulletproof survives a restart" );
	Check( restarted.Get( "downtown.dxglass003" ) == WindowUpgrade.None && restarted.Get( null ) == WindowUpgrade.None, "other panes stay plain" );
	restarted.Set( "downtown.dxglass001", WindowUpgrade.Bulletproof );
	Check( Open().Get( "downtown.dxglass001" ) == WindowUpgrade.Bulletproof && Open().Get( "downtown.dxglass002" ) == WindowUpgrade.Bulletproof, "upgrade replaces one row only" );
	var before = writes;
	Check( !restarted.Set( "downtown.dxglass004", WindowUpgrade.None ) && !restarted.Set( "", WindowUpgrade.Mesh ) && writes == before, "nothing to keep" );

	// A save from before the panes were renamed: each upgrade lands on the pane now at that spot, the better one counts.
	file = "{\"KeepUpgrades\":true,\"Windows\":{\"downtown.dxglass170\":\"Mesh\",\"downtown.dxglass171\":\"Bulletproof\",\"downtown.dxglass085\":\"Mesh\"}}";
	var renamed = Open();
	before = writes;
	Check( renamed.Get( "downtown.window020" ) == WindowUpgrade.Bulletproof && renamed.Get( "downtown.window020" ) == WindowUpgrade.Bulletproof, "two old panes on one new: the better one, however often read" );
	Check( renamed.Get( "downtown.window042" ) == WindowUpgrade.Mesh && renamed.Get( "downtown.window043" ) == WindowUpgrade.Mesh && renamed.Get( "downtown.window044" ) == WindowUpgrade.Mesh, "one old pane now split in three" );
	Check( renamed.Get( "downtown.window010" ) == WindowUpgrade.None && writes == before, "other panes stay plain and reading writes nothing" );
	Check( renamed.Set( "downtown.window042", WindowUpgrade.Bulletproof ) && file.Contains( "downtown.dxglass085" ), "saving keeps the old entries" );
	var again = Open();
	Check( again.Get( "downtown.window042" ) == WindowUpgrade.Bulletproof && again.Get( "downtown.window043" ) == WindowUpgrade.Mesh && again.Get( "downtown.window020" ) == WindowUpgrade.Bulletproof, "read back after saving" );

	foreach ( var bad in new[] { "", "{", "[1]", "{\"Windows\":[]}" } )
	{
		file = bad;
		before = writes;
		var broken = Open();
		var warned = warnings.Count;
		Check( broken.Get( "a" ) == WindowUpgrade.None && !broken.Set( "a", WindowUpgrade.Mesh ) && file == bad && writes == before, "unreadable file left alone: " + bad );
		Check( warnings.Count == warned + 1, "unreadable file warns once" );
	}

	file = "{\"KeepUpgrades\":false,\"Windows\":{\"a\":\"Mesh\"}}";
	var off = Open();
	Check( off.Get( "a" ) == WindowUpgrade.None && !off.Set( "b", WindowUpgrade.Mesh ) && file.Contains( "false" ), "switch off" );

	file = "{\"Windows\":{\"a\":7,\"b\":\"Titanium\",\"c\":\"Mesh\"},\"Note\":\"mine\"}";
	var odd = Open();
	Check( odd.Get( "a" ) == WindowUpgrade.None && odd.Get( "b" ) == WindowUpgrade.None && odd.Get( "c" ) == WindowUpgrade.Mesh, "bad rows ignored" );
	odd.Set( "d", WindowUpgrade.Mesh );
	Check( file.Contains( "Titanium" ) && file.Contains( "mine" ), "unknown content preserved" );

	file = null;
	var full = new DowntownGlassBook( () => file, _ => throw new IOException( "disk full" ), warnings.Add );
	var count = warnings.Count;
	Check( !full.Set( "a", WindowUpgrade.Mesh ) && warnings.Count == count + 1, "failed write reported" );

	WindowRefusal Fit( WindowUpgrade a, WindowUpgrade b ) => DowntownGlassRules.Fitted( a, b );
	Check( Fit( WindowUpgrade.None, WindowUpgrade.Mesh ) == WindowRefusal.None && Fit( WindowUpgrade.None, WindowUpgrade.Bulletproof ) == WindowRefusal.None &&
		Fit( WindowUpgrade.Mesh, WindowUpgrade.Bulletproof ) == WindowRefusal.None, "allowed upgrades" );
	Check( Fit( WindowUpgrade.Mesh, WindowUpgrade.Mesh ) == WindowRefusal.HasMesh, "mesh twice" );
	Check( Fit( WindowUpgrade.Bulletproof, WindowUpgrade.Mesh ) == WindowRefusal.HasBulletproof &&
		Fit( WindowUpgrade.Bulletproof, WindowUpgrade.Bulletproof ) == WindowRefusal.HasBulletproof, "nothing over bulletproof" );
	Check( Fit( WindowUpgrade.None, WindowUpgrade.None ) != WindowRefusal.None && Fit( WindowUpgrade.None, (WindowUpgrade)9 ) != WindowRefusal.None, "bad kind refused" );
	foreach ( var reason in Enum.GetValues<WindowRefusal>() )
		Check( (DowntownGlassRules.Text( reason ) is { Length: > 0 and <= 96 }) == (reason != WindowRefusal.None), "text for " + reason );
	Check( DowntownGlassRules.Text( (WindowRefusal)200 ) is null, "unknown code says nothing" );

	string Source( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).Replace( "\r\n", "\n" );
	var upgrade = Source( "DowntownGlass.Upgrade.cs" );
	Check( upgrade.Contains( "if ( refusal == WindowRefusal.None ) KeepSaved();" ), "host saves only an applied upgrade" );
	Check( upgrade.Contains( "[Rpc.Broadcast( NetFlags.HostOnly )]\n\t\tprivate void ReceiveUpgradeRefusal" ) && upgrade.Contains( "using ( Rpc.FilterInclude( caller ) )" ), "reason is host-only and private" );
	Check( Source( "DowntownGlass.cs" ).Contains( "RestoreSaved();" ), "restored on start" );
	Check( Source( "DowntownGlass.Saved.Server.cs" ).StartsWith( "#if SERVER" ) && Source( "DowntownGlass.Saved.Server.cs" ).Contains( "!Application.IsDedicatedServer" ), "only a dedicated server restores" );
	Check( Source( "DowntownWindows.cs" ).Contains( "root.Name = $\"Downtown window {opening.Id}\";" ), "pane name still carries the opening id" );

	// Names the run_csharp proof blocks reach by reflection (Docs/Team/Round 2/Windows.md).
	var pane = Source( "DowntownGlass.cs" ) + upgrade;
	foreach ( var member in new[] { "void Restore()", "bool IsBroken", "WindowUpgrade Upgrade", "static DowntownGlass AimedPane( Scene scene, Player pawn )",
		"WindowRefusal ApplyWindowRequest( Connection caller, Player pawn, Guid pawnId, WindowUpgrade expected, bool broken, WindowUpgrade kind )",
		"static void ShowRefusal( WindowRefusal reason )" } )
		Check( pane.Contains( member ), "proof blocks need " + member );

	var sweep = Source( "DowntownWindows.cs" );
	Check( sweep.Contains( "repairCycle < 600f" ) && sweep.Contains( "glass.RepairOnCycle();" ), "ten-minute sweep reaches every pane" );
	Repair.Run( Check );

	Console.WriteLine( $"Windows: {checks} checks passed." );
} );
