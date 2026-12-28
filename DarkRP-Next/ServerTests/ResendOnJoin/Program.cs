// After a world load the players are brought back without leaving: the host must tell them again what it only sends on
// a change or a spawn, and their food and water must not be wiped by the first frame after it arrives.
using System.Text.RegularExpressions;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	var manager = new GameManager();
	Connection Join( long account )
	{
		var c = new Connection { SteamId = (account, 0) };
		manager.sessions[c.Id] = new GameManager.Session();
		manager.known.RemoveAll( x => x.SteamId.Value == account );
		manager.known.Add( c );
		manager.medicalPushed[account] = 1;
		foreach ( var record in Records() ) record[c.Id] = 1;
		return c;
	}
	Dictionary<Guid, int>[] Records() =>
		[manager.bankPushed, manager.payClockSent, manager.businessPushed, manager.servicesPushed, manager.partyPushed];

	var back = Join( 76561198000000001 );
	var other = Join( 76561198000000002 );
	manager.pawns[back] = new Player();

	manager.Tick( back );
	Check( manager.Sent.Count == 0, "nothing is sent twice by itself" );

	manager.Rejoin( back );
	manager.Tick( back );
	foreach ( var value in new[] { "cash and bank", "job drn.citizen", "wage", "party", "hotbar", "courier" } )
		Check( manager.Sent.Count( x => x == value ) == 1, value + " is sent again once" );
	Check( !manager.payClockSent.ContainsKey( back.Id ) && !manager.businessPushed.ContainsKey( back.Id )
		&& !manager.servicesPushed.ContainsKey( back.Id ) && !manager.medicalPushed.ContainsKey( back.SteamId.Value ),
		"pay timer, business, service and medical records are forgotten" );
	var session = manager.sessions[back.Id];
	Check( !session.Survival.RulesSent && session.PushedAvailability is null && session.PushedLayoutRevision == -1
		&& session.ShownRoute == Guid.Empty, "the session's records are forgotten" );
	Check( DrnCommsHost.Current.Forgotten.SequenceEqual( [back.Id] ) && DrnActivitiesHost.Current.Introduced.SequenceEqual( [back.Id] ),
		"chat channels and away marks are sent again" );
	Check( Records().All( x => x.ContainsKey( other.Id ) ) && manager.medicalPushed.ContainsKey( other.SteamId.Value )
		&& manager.sessions[other.Id].Survival.RulesSent, "others are left alone" );

	manager.Sent.Clear();
	manager.Rejoin( other );
	Check( !manager.Sent.Contains( "wage" ) && !manager.Sent.Any( x => x.StartsWith( "job" ) ), "with no pawn yet the spawn sends job and wage" );
	Check( !manager.Sent.Contains( "marker" ), "and there is no marker without a body" );
	manager.pawns[other] = new Player();
	Time.NowDouble += 1;
	manager.Ask( other );
	manager.Frame();
	Check( manager.Sent.Contains( "wage" ) && manager.Sent[^1] == "marker", "the ask from a client with a body gets the marker" );

	manager.Sent.Clear();
	manager.Ready = false;
	manager.bankPushed[back.Id] = 1;
	manager.Rejoin( back );
	Check( manager.Sent.Count == 0 && manager.bankPushed.ContainsKey( back.Id ), "nothing without a ready profile" );
	Check( Log.Warnings == 0, "no warnings" );

	// Every way in. The client drops what is sent from the join event itself; after it, everything must arrive.
	string[] hud = ["cash and bank", "job drn.citizen", "wage", "pay timer", "survival", "armour", "party", "hotbar", "business",
		"services", "courier"];
	foreach ( var way in new[] { "first join", "reconnect", "server restart", "world load" } )
	{
		// A restart is a new host; a reconnect is a new session on the same one; a world load keeps everything.
		if ( way == "server restart" ) manager = new GameManager();
		manager.Ready = true;
		var player = Join( 76561198000000001 );
		manager.pawns[player] = new Player();
		if ( way is "first join" or "reconnect" or "server restart" )
		{
			foreach ( var record in Records() ) record.Remove( player.Id );
			manager.medicalPushed.Remove( player.SteamId.Value );
		}
		manager.Sent.Clear();
		manager.JoinEvent( player );
		Check( manager.Sent.Count == 0, way + ": nothing is sent before the client is told it is in" );
		manager.Frame();
		manager.Tick( player );
		var missing = hud.Where( value => !manager.Sent.Contains( value ) ).ToArray();
		Check( missing.Length == 0, way + " lacks: " + string.Join( ", ", missing ) );
		Check( manager.Sent.Count( x => x == "marker" ) == 1 && manager.Sent[^1] == "marker", way + ": the marker is sent once, after everything" );
		manager.Sent.Clear();
		manager.Frame();
		Check( manager.Sent.Count == 0, way + ": sent once" );
	}

	// A push that was lost: the client asks and gets everything again.
	manager = new GameManager();
	manager.Ready = true;
	var asker = Join( 76561198000000001 );
	manager.pawns[asker] = new Player();
	manager.Sent.Clear();
	manager.Ask( asker );
	manager.Ask( asker );
	manager.Frame();
	Check( hud.All( manager.Sent.Contains ) && manager.Sent.Count( x => x == "marker" ) == 1, "an ask sends everything once" );
	manager.Sent.Clear();
	manager.Ask( asker );
	manager.Frame();
	Check( manager.Sent.Count == 0, "asks are limited" );
	Time.NowDouble += 0.25;
	manager.Ask( asker );
	manager.Frame();
	Check( manager.Sent.Contains( "marker" ), "a later ask is answered" );
	manager.Sent.Clear();
	manager.Ready = false;
	Time.NowDouble += 1;
	manager.Ask( asker );
	manager.Frame();
	Check( manager.Sent.Count == 0, "no answer without a ready profile" );

	// Food and water: the push and the first frame may come in either order.
	var connection = Guid.NewGuid();
	Stamina.Serve( connection );
	Check( DrnSurvival.Resets == 1, "a new connection starts clean" );
	Stamina.Serve( connection );
	Check( DrnSurvival.Resets == 1, "the second of push and frame keeps what arrived" );
	Stamina.Serve( Guid.NewGuid() );
	Check( DrnSurvival.Resets == 2, "a reconnect starts clean" );

	var folder = new DirectoryInfo( AppContext.BaseDirectory );
	while ( folder is not null && !Directory.Exists( Path.Combine( folder.FullName, "Code", "Roleplay" ) ) ) folder = folder.Parent;
	var code = Path.Combine( folder!.FullName, "Code", "Roleplay" );
	string Read( params string[] path ) => File.ReadAllText( Path.Combine( [code, .. path] ) );
	Check( Regex.IsMatch( Read( "Core", "Server", "GameManager.SandboxHooks.Server.cs" ),
		@"OnPlayerJoined\( PlayerData playerData \)\r?\n\t\{.*?ResendPrivateState\( owner \);\r?\n\t\}", RegexOptions.Singleline ),
		"the join event resends" );
	Check( Regex.IsMatch( Read( "Core", "Server", "GameManager.SandboxHooks.Server.cs" ), @"AdvanceRoleplay\(\)\r?\n\t\{.*?AdvanceResend\(\);", RegexOptions.Singleline ),
		"the frame tick sends what is queued" );
	Check( manager.medicalNextPush == 0, "medical goes out on its next tick" );
	Check( Read( "Core", "Shared", "GameManager.JoinState.cs" ).Contains( "GameManager.RequestJoinState();" )
		&& Read( "Core", "Shared", "GameManager.JoinState.cs" ).Contains( "JoinStateOnHost( Rpc.Caller );" ), "a client without the marker asks the host" );
	var survival = Read( "Modules", "Needs", "Shared", "GameManager.Survival.cs" );
	Check( Regex.Matches( survival, @"DrnStaminaSystem\.Serve\( recipient \);\s+DrnSurvival\.Receive" ).Count == 2,
		"both survival pushes reset before they apply, not after" );

	// A new record of what a player was told has to be forgotten here too.
	var resend = Read( "Core", "Server", "GameManager.Resend.Server.cs" );
	var records = Directory.EnumerateFiles( code, "GameManager*.cs", SearchOption.AllDirectories )
		.SelectMany( f => Regex.Matches( File.ReadAllText( f ), @"Dictionary<(?:Guid|long), [^;=]+> (\w+(?:Pushed|Sent)) = new" ) )
		.Select( m => m.Groups[1].Value ).ToArray();
	// Not a record of what was told: the custody exit is sent again on every retry, whatever it holds.
	Check( Regex.IsMatch( Read( "Modules", "Custody", "Server", "GameManager.CustodyRecovery.Server.cs" ),
		@"custodyExitSent\[account\] = \(token, stamp, destination\.Position\);\s+move\( target, destination \);" ), "the custody exit is sent on every retry" );
	var missed = records.Where( name => name != "custodyExitSent" && !resend.Contains( name + ".Remove( " ) ).ToArray();
	Check( records.Length >= 6 && missed.Length == 0, "not forgotten on join: " + string.Join( ", ", missed ) );

	Console.WriteLine( $"PASS resend on join ({checks} checks)" );
} );
