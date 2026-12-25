using System.Text.RegularExpressions;
using DarkRPNext;

return GuardedRunner.Run( Checks );

static void Checks()
{
	var count = 0;
	void Check( bool ok, string what )
	{
		count++;
		if ( !ok ) throw new Exception( "Failed: " + what );
	}

	var now = new DateTimeOffset( 2026, 12, 23, 12, 0, 0, TimeSpan.Zero );
	DateTimeOffset Clock() => now;
	const long Alice = 76561190000000001, Bob = 76561190000000002;

	DrnLogEntry Entry( DrnLogCategory category, string action, long actor = 0, long target = 0, string detail = "" )
	{
		var queue = new DrnLogQueue( Clock );
		queue.Add( category, action, actor, actor == Alice ? "Alice" : actor == Bob ? "Bob" : "", target,
			target == Alice ? "Alice" : target == Bob ? "Bob" : "", "1 2 3", detail );
		return queue.Take().Single();
	}

	// ---- store: write, search, filters ----
	var files = new MemoryLogFiles();
	var store = new DrnLogStore( files, Clock );
	store.Append( [Entry( DrnLogCategory.Chat, "local", Alice, detail: "hello there" )] );
	now = now.AddSeconds( 1 );
	store.Append( [Entry( DrnLogCategory.Combat, "killed", Bob, Alice, "with pistol" )] );
	now = now.AddSeconds( 1 );
	store.Append( [Entry( DrnLogCategory.Message, "private message", Alice, Bob, "the secret" )] );
	Check( files.Files.Count == 1 && DrnLogStore.IsSegment( files.Files.Keys.Single() ), "one segment per run and day" );

	DrnLogPage Search( DrnLogQuery query, bool messages = false ) => store.Search( query, messages ? DrnLogSight.All : DrnLogSight.Staff | DrnLogSight.Reports );
	var all = Search( new(), true );
	Check( all.Rows.Length == 3 && all.Rows[0].Action == "private message" && all.Rows[2].Action == "local", "newest first" );
	Check( all.Rows[0].Position == "1 2 3" && all.Rows[0].Actor == Alice.ToString() && all.Rows[0].TargetName == "Bob", "fields survive the file" );
	Check( all.Rows[2].Time == new DateTimeOffset( 2026, 12, 23, 12, 0, 0, TimeSpan.Zero ).ToUnixTimeMilliseconds(), "UTC time" );
	var hidden = Search( new() );
	Check( hidden.MessagesHidden && hidden.Rows.Length == 2 && hidden.Rows.All( r => r.Category != DrnLogCategory.Message ), "messages need their own permission" );
	Check( Search( new() { Text = "secret" } ).Rows.Length == 0, "a text search can't reveal hidden messages" );
	Check( Search( new() { Categories = 1 << (int)DrnLogCategory.Message } ).Rows.Length == 0, "nor can the category filter" );
	Check( Search( new() { Categories = 1 << (int)DrnLogCategory.Combat } ).Rows.Single().Action == "killed", "category filter" );
	Check( Search( new() { Player = Alice.ToString() } ).Rows.Length == 2, "account matches actor or target" );
	Check( Search( new() { Player = "bo" } ).Rows.Single().Action == "killed", "name part, any case" );
	Check( Search( new() { Text = "HELLO" } ).Rows.Single().Action == "local", "text, any case" );
	var second = new DateTimeOffset( 2026, 12, 23, 12, 0, 1, TimeSpan.Zero ).ToUnixTimeSeconds();
	Check( Search( new() { From = second, To = second }, true ).Rows.Single().Action == "killed", "time range is inclusive" );
	Check( Search( new() { From = long.MaxValue }, true ).Rows.Length == 0, "an absurd time is answered, not thrown" );
	for ( var i = 0; i <= DrnLogStore.ScanLimit; i++ ) files.Files[$"20270101-000000-{i:000}.jsonl"] = "x";
	var old = Search( new() { To = second }, true );
	Check( old.Rows.Length == 2 && !old.Truncated, "files newer than the window do not use up the scan" );
	foreach ( var name in files.Files.Keys.Where( n => n.StartsWith( "2027" ) ).ToArray() ) files.Files.Remove( name );
	// Queued before midnight, written to a file started after it.
	var late = new MemoryLogFiles();
	var midnight = new DateTimeOffset( 2026, 12, 23, 23, 59, 59, TimeSpan.Zero ).ToUnixTimeSeconds();
	late.Files["20261224-000000-000.jsonl"] = $"{{\"t\":{midnight},\"c\":{(int)DrnLogCategory.Chat},\"a\":\"late\"}}\n";
	Check( new DrnLogStore( late, Clock ).Search( new() { To = midnight }, DrnLogSight.All ).Rows.Length == 1, "an entry written just after midnight is found" );

	// ---- between two players ----
	var pair = new DrnLogStore( new MemoryLogFiles(), Clock );
	pair.Append( [Entry( DrnLogCategory.Combat, "killed", Alice, target: 76561190000000002 ), Entry( DrnLogCategory.Money, "transfer", 76561190000000002, target: Alice ),
		Entry( DrnLogCategory.Combat, "damage", Alice, target: 76561190000000009 ), Entry( DrnLogCategory.Chat, "local", Alice )] );
	var two = pair.Search( new() { Player = Alice.ToString(), With = "76561190000000002" }, DrnLogSight.All ).Rows;
	Check( two.Length == 2 && two.All( e => e.Action is "killed" or "transfer" ), "only entries between the two, either way round" );
	Check( pair.Search( new() { With = "76561190000000009" }, DrnLogSight.All ).Rows.Single().Action == "damage", "the second name alone is a plain player search" );

	// ---- ballots are private, chat lines are sorted ----
	var ballots = new DrnLogStore( new MemoryLogFiles(), Clock );
	ballots.Append( [Entry( DrnLogCategory.Police, DrnLogRules.VoteAction, Alice, detail: "Mayor: Bob" ), Entry( DrnLogCategory.Police, "government", Bob )] );
	Check( ballots.Search( new(), DrnLogSight.Staff | DrnLogSight.Reports ).Rows.Single().Action == "government" && ballots.Search( new() { Text = "Mayor" }, DrnLogSight.Staff | DrnLogSight.Reports ).Rows.Length == 0, "how someone voted is private" );
	Check( ballots.Search( new(), DrnLogSight.All ).Rows.Length == 2, "and readable with the permission" );
	Check( new[] { "/aside 7656 hi", "/ASIDE 1 x", "/asidex secret", "/pm bob hi", "/msg bob hi" }.All( t => DrnLogRules.Chat( t ).Category == DrnLogCategory.Message ), "private commands, mistyped too" );
	Check( DrnLogRules.Chat( "hello" ) == (DrnLogCategory.Chat, "local") && DrnLogRules.Chat( "* waves *" ).Action == "action" && DrnLogRules.Chat( "/p hi" ).Action == "party"
		&& DrnLogRules.Chat( "/biz hi" ).Action == "business" && DrnLogRules.Chat( "/team hi" ) == (DrnLogCategory.Chat, "team") && DrnLogRules.Chat( "/whisper hi" ).Action == "whisper", "chat channels" );

	// ---- every category is stored and found by its filter ----
	var each = new DrnLogStore( new MemoryLogFiles(), Clock );
	var categories = Enum.GetValues<DrnLogCategory>();
	each.Append( categories.Select( c => Entry( c, c.ToString(), Alice ) ).ToList() );
	foreach ( var category in categories )
		Check( each.Search( new() { Categories = 1 << (int)category }, DrnLogSight.All ).Rows.Single().Action == category.ToString(), $"{category} is stored and filtered" );

	// ---- staff entries and reports need the permissions their own screens need ----
	var guarded = new DrnLogStore( new MemoryLogFiles(), Clock );
	guarded.Append( [Entry( DrnLogCategory.Staff, "ban", Alice ), Entry( DrnLogCategory.Command, "report filed", Bob ), Entry( DrnLogCategory.Combat, "killed", Bob )] );
	Check( guarded.Search( new(), DrnLogSight.None ).Rows.Single().Action == "killed" && guarded.Search( new() { Text = "ban" }, DrnLogSight.None ).Rows.Length == 0, "the log permission alone shows neither" );
	Check( guarded.Search( new(), DrnLogSight.Staff ).Rows.Length == 2 && guarded.Search( new(), DrnLogSight.Reports ).Rows.Length == 2, "each has its own" );

	// ---- torn lines, a second run, failed writes ----
	var first = files.Files.Keys.Single();
	files.Files[first] += "{\"t\":17,\"c\":1,\"a\":\"tor";
	var restarted = new DrnLogStore( files, Clock );
	restarted.Append( [Entry( DrnLogCategory.Session, "joined", Bob )] );
	Check( files.Files.Count == 2, "a new run starts a new file" );
	Check( restarted.Search( new(), DrnLogSight.All ).Rows.Length == 4, "a torn line is skipped and nothing merges with it" );
	files.FailAppends = 1;
	restarted.Append( [Entry( DrnLogCategory.Session, "left", Bob )] );
	Check( files.Files.Count == 3 && restarted.Search( new(), DrnLogSight.All ).Rows.Length == 5, "a failed append moves to another file" );
	files.FailAppends = 2;
	var threw = false;
	try { restarted.Append( [Entry( DrnLogCategory.Session, "left", Bob )] ); }
	catch ( IOException ) { threw = true; }
	Check( threw, "a write that can't happen reaches the caller" );

	// ---- rotation and paging ----
	var big = new MemoryLogFiles();
	var rotating = new DrnLogStore( big, Clock );
	var batch = Enumerable.Range( 0, 1000 ).Select( i => Entry( DrnLogCategory.Money, "transfer", Alice, Bob, $"row {i:0000} {new string( 'x', 400 )}" ) ).ToList();
	for ( var i = 0; i < 6; i++ ) { rotating.Append( batch ); now = now.AddSeconds( 1 ); }
	Check( big.Files.Count > 1 && big.Files.Keys.All( k => big.Size( k ) < DrnLogStore.SegmentBytes * 2 ), "files rotate by size" );
	var page0 = rotating.Search( new(), DrnLogSight.Staff | DrnLogSight.Reports );
	var page1 = rotating.Search( new() { Page = 1 }, DrnLogSight.Staff | DrnLogSight.Reports );
	Check( page0.Rows.Length == DrnLogQuery.PageSize && page0.More && page0.Rows[0].Detail.StartsWith( "row 0999" ), "first page" );
	Check( page1.Page == 1 && page1.Rows[0].Detail.StartsWith( "row 0959" ), "next page carries on" );
	var last = rotating.Search( new() { Page = 6000 / DrnLogQuery.PageSize - 1 }, DrnLogSight.Staff | DrnLogSight.Reports );
	Check( last.Rows.Length == DrnLogQuery.PageSize && !last.More, "last page has no more" );

	// ---- retention ----
	var aged = new MemoryLogFiles();
	aged.Files["20261001-000000-000.jsonl"] = "old\n";
	aged.Files["20261201-000000-000.jsonl"] = new string( 'a', 1000 );
	aged.Files["20261222-000000-000.jsonl"] = new string( 'b', 1000 );
	aged.Files["notes.txt"] = "not a log";
	var keeper = new DrnLogStore( aged, Clock );
	keeper.Append( [Entry( DrnLogCategory.Staff, "map", Alice )] );
	Check( keeper.Prune( 30, long.MaxValue ) == 1 && !aged.Files.ContainsKey( "20261001-000000-000.jsonl" ), "files past retention go" );
	Check( keeper.Prune( 30, 1500 ) == 1 && !aged.Files.ContainsKey( "20261201-000000-000.jsonl" ), "then the oldest while over the size" );
	keeper.Prune( 30, 0 );
	Check( aged.Files.Count == 2 && aged.Files.ContainsKey( "notes.txt" ), "the file being written and other files stay" );

	// ---- queue ----
	var q = new DrnLogQueue( Clock );
	q.Add( DrnLogCategory.Chat, "local", Alice, "Alice\nFake", 0, "", "", "line one\r\nline two" + new string( 'z', 2000 ) );
	var clipped = q.Take().Single();
	Check( clipped.Detail.Length == DrnLogQueue.DetailLimit && !clipped.Detail.Contains( '\n' ) && !clipped.ActorName.Contains( '\n' ), "long text is clipped and stays one line" );
	for ( var i = 0; i < DrnLogQueue.BurstLimit + 50; i++ ) q.Add( DrnLogCategory.Chat, "local", Alice, "Alice", 0, "", "", "spam" );
	q.Add( DrnLogCategory.Money, "transfer", Alice, "Alice", Bob, "Bob", "", "$1" );
	q.Add( DrnLogCategory.Chat, "local", Bob, "Bob", 0, "", "", "hi" );
	var flood = q.Take();
	Check( flood.Count( e => e.Actor == Alice.ToString() && e.Category == DrnLogCategory.Chat ) < DrnLogQueue.BurstLimit + 1, "one player can't flood the log" );
	Check( flood.Any( e => e.Category == DrnLogCategory.Money ) && flood.Any( e => e.Actor == Bob.ToString() ), "money and other players still get through" );
	now = now.AddSeconds( DrnLogQueue.BurstSeconds );
	Check( q.Take().Single() is { Action: "log flood", Category: DrnLogCategory.Suspicious }, "the flood itself is noted" );

	// Refusals cannot spend the budget that keeps chat and combat.
	var shared = new DrnLogQueue( Clock );
	for ( var i = 0; i < DrnLogQueue.BurstLimit + 50; i++ ) shared.Add( DrnLogCategory.Suspicious, "refused", Alice, "Alice", 0, "", "", "" );
	shared.Add( DrnLogCategory.Combat, "killed", Alice, "Alice", Bob, "Bob", "", "" );
	Check( shared.Take().Any( e => e.Action == "killed" ), "each category has its own flood budget" );

	// Refused staff requests can come from anyone: they are budgeted, real staff actions are not.
	var staff = new DrnLogQueue( Clock );
	for ( var i = 0; i < DrnLogQueue.BurstLimit + 50; i++ ) staff.Add( DrnLogCategory.Staff, "kick", Alice, "Alice", 0, "", "", "(refused) no" );
	for ( var i = 0; i < DrnLogQueue.BurstLimit + 50; i++ ) staff.Add( DrnLogCategory.Staff, "kick", Bob, "Bob", 0, "", "", "done" );
	var staffRows = staff.Take();
	Check( staffRows.Count( e => e.Actor == Alice.ToString() ) == DrnLogQueue.BurstLimit && staffRows.Count( e => e.Actor == Bob.ToString() ) == DrnLogQueue.BurstLimit + 50, "only refusals are budgeted" );

	// The quick line filter never loses a match.
	var quick = new DrnLogStore( new MemoryLogFiles(), Clock );
	quick.Append( [Entry( DrnLogCategory.Chat, "local", Alice, detail: "caf\u00e9 isn't <open> now" )] );
	foreach ( var text in new[] { "open", "OPEN", "caf\u00e9", "isn't", "<open>", "Alice", "t <open> n" } )
		Check( quick.Search( new() { Text = text }, DrnLogSight.All ).Rows.Length == 1, $"finds {text}" );
	Check( quick.Search( new() { Text = "closed" }, DrnLogSight.All ).Rows.Length == 0 && quick.Search( new() { Categories = 1 << (int)DrnLogCategory.Money }, DrnLogSight.All ).Rows.Length == 0, "and finds nothing else" );

	// ---- damage ----
	var tally = new DrnDamageTally( Clock );
	tally.Hit( Alice, "Alice", Bob, "Bob", "pistol", 10, "" );
	tally.Hit( Alice, "Alice", Bob, "Bob", "pistol", 15, "" );
	Check( tally.Take().Count == 0, "a run is held while hits keep coming" );
	Check( tally.Take( victim: Bob ).Single() is { Hits: 2, Damage: 25 }, "death closes the victim's runs" );
	tally.Hit( 0, "", Bob, "Bob", "", 5, "" );
	now = now.AddSeconds( DrnDamageTally.IdleSeconds );
	Check( tally.Take().Count == 1 && tally.Take( all: true ).Count == 0, "a quiet run is finished once" );

	// ---- policy ----
	Check( DrnLogPolicy.Load() is { RetentionDays: 30, MaxMegabytes: 500, JoinNotice: true, LogDamage: true }, "defaults" );
	FileSystem.Data.Files[DrnLogPolicy.Path] = "{ \"retentionDays\": 0, \"maxMegabytes\": 1, \"joinNotice\": false, }";
	Check( DrnLogPolicy.Load() is { RetentionDays: 1, MaxMegabytes: 10, JoinNotice: false }, "owner values, bounded" );
	FileSystem.Data.Files[DrnLogPolicy.Path] = "not json";
	Check( DrnLogPolicy.Load().RetentionDays == 30 && Log.Lines.Count > 0, "a bad file warns and uses the defaults" );

	// ---- source contracts ----
	var root = Path.Combine( AppContext.BaseDirectory, "sources" );
	var sources = Directory.GetFiles( root, "*.cs", SearchOption.AllDirectories )
		.ToDictionary( p => Path.GetRelativePath( root, p ).Replace( '\\', '/' ), File.ReadAllText );
	bool Logs( string path ) => path.StartsWith( "Modules/Logging/" ) || path.StartsWith( "Core/Server/ActivityLog/" ) || path.StartsWith( "Core/Server/DrnAdminLog." );
	var logging = sources.Where( s => Logs( s.Key ) ).ToArray();
	var hooks = string.Concat( logging.Select( s => s.Value ) ) + sources["Core/Server/Accounts/ProfileJournal.Log.Server.cs"];
	Check( hooks.Contains( "ProfileJournal.Moved += MoneyMoved;" ), "the log listens for journal rows" );
	var declared = sources.Where( s => !Logs( s.Key ) )
		.SelectMany( s => Regex.Matches( s.Value, @"partial void (Log\w+|Mirror)\([^;{]*\);" ).Select( m => (File: s.Key, Name: m.Groups[1].Value) ) ).ToArray();
	Check( declared.Length >= 24, $"hooks are declared where the actions happen (found {declared.Length})" );
	foreach ( var (file, name) in declared )
	{
		Check( Regex.IsMatch( hooks, $@"partial void {name}\(" ), $"{name} is implemented" );
		Check( Regex.Matches( sources[file], $@"(?<!void )\b{name}\(" ).Count >= 1, $"{name} is called in {file}" );
	}

	// Each category is written by at least one listener or hook (chat and messages are sorted by DrnLogRules).
	foreach ( var category in Enum.GetValues<DrnLogCategory>().Where( c => c is not (DrnLogCategory.Chat or DrnLogCategory.Message) ) )
		Check( Regex.IsMatch( hooks, $@"(Write|Account|Add)\(\s*[^;]*DrnLogCategory\.{category}\b" ), $"something writes {category}" );
	Check( hooks.Contains( "DrnLogRules.Chat( text )" ) && hooks.Contains( "DrnLogCategory.Message, \"private message\"" ), "chat and private messages are written" );

	var link = sources["Modules/Logging/Server/DrnLogLink.Server.cs"];
	Check( link.Contains( "DrnStaffCapability.Logs" ) && link.Contains( "DrnStaffCapability.LogMessages" ) && link.Contains( "StaffAudit.Write( caller, \"logs.open\"" ) && link.Contains( "DrnLogCategory.Staff, \"logs.search\"" ) && link.Contains( "DrnStaffCapability.Audit" ), "reads are checked and audited on the host" );
	Check( Regex.Matches( sources["Modules/Logging/Shared/DrnLogLink.cs"], @"\[Rpc\.Host\]" ).Count == 1, "one request only: search" );
	Check( logging.All( s => s.Key.EndsWith( "DrnLogStore.Server.cs" ) || s.Key.EndsWith( "DrnAdminLog.Server.cs" ) || !s.Value.Contains( ".Delete(" ) ), "nothing else deletes log files" );
	var roles = sources["Configuration/ModerationRoles.Server.cs"];
	var types = sources["Modules/Moderation/Shared/DrnStaffAdmin.Types.cs"];
	Check( new[] { "drn.logs.read", "drn.logs.messages" }.All( c => roles.Contains( c ) && types.Contains( c ) ), "both permissions can be granted" );

	Console.WriteLine( $"AdminLog: {count} checks passed." );
}
