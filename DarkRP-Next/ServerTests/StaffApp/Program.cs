// U4-32, UI-Plan §31: the staff app's client half. What each page asks the host for, what it shows from the answer,
// which late or foreign answers it drops, and what it retires when access shrinks. Not covered: layout and clicks
// (editor shots), the host (StaffRows, StaffGaps, StaffAdmin, ReportQueue, Contracts/Civic) and a real staff account.
using DarkRPNext;
using DarkRPNext.Client;
using Api = DarkRPNext.Api.ReportActions;
using Row = DarkRPNext.Client.DrnRosterModel.Row;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	var part = "";
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( $"FAIL {part}: {what}" );
		passed++;
		Console.WriteLine( $"ok   {part}: {what}" );
	}

	Connection.Local = Connection.Join( 76561198000000001, "Mo" );
	var eve = Connection.Join( 76561198000000002, "Eve" );
	DrnRosterModel.ViewerIsStaff = true;
	DrnRosterModel.Rows.Add( new Row { Id = Connection.Local.Id, Name = "Mo", Account = 76561198000000001, Staff = true, Self = true } );
	DrnRosterModel.Rows.Add( new Row { Id = eve.Id, Name = "Eve", Account = 76561198000000002 } );

	// Let queued report requests leave: the link sends one per Gap.
	void Drain( Sandbox.UI.Panel page ) { for ( var i = 0; i < 12; i++ ) { RealTime.NowDouble += 0.5; page.Tick(); } }
	int Count( List<string> log, string line ) => log.Count( l => l == line );
	Guid Last( string start ) => GameManager.Requests[GameManager.Sent.FindLastIndex( l => l.StartsWith( start ) )];
	void Forget() { GameManager.Sent.Clear(); GameManager.Requests.Clear(); Api.Sent.Clear(); DarkRPNext.DrnStaffAdmin.Sent.Clear(); }

	// ---------------------------------------------------------------- reports queue and claims
	part = "queue";
	var first = Guid.NewGuid().ToString( "N" );
	var second = Guid.NewGuid().ToString( "N" );
	var other = Guid.NewGuid();
	string Case( string id, bool mine ) => $"Report · {(mine ? "Claimed by you" : "Unclaimed")}\nID {id}\nFrom 76561198000000005  •  About 76561198000000002\nReason: prop blocking"
		+ (mine ? "\nClaim remaining: 600s | Renewal available" : "");

	var queue = new DrnStaffQueuePage();
	queue.Open();
	Drain( queue );
	Check( Api.Sent.SequenceEqual( new[] { "access" } ) && queue.State == DrnPage.Status.Loading, "only the access question before the host has answered" );
	Api.Access( false, false, false, false );
	Drain( queue );
	Check( queue.State == DrnPage.Status.Empty && queue.StateTitle == "Staff only" && GameManager.Sent.Count == 0 && Api.Sent.Count == 1, "a player gets Staff only and nothing else is asked" );
	queue.Close();

	Forget();
	queue = new DrnStaffQueuePage();
	queue.Open();
	Drain( queue );
	Api.Access( true, true, true, true );
	Drain( queue );
	Check( Count( GameManager.Sent, "snapshot" ) == 1 && Count( Api.Sent, "unclaimed|1" ) == 1 && Count( Api.Sent, "room" ) == 1, "staff read the totals, claim room and the unclaimed list" );
	GameManager.Snapshot( Guid.NewGuid(), 99, 99, 99, 99 );
	Check( queue.Totals.Open == 0, "totals for another request are dropped" );
	GameManager.Snapshot( Last( "snapshot" ), 4, 2, 1, 90 );
	Api.Room( 0, 3, 600, -1 );
	Check( queue.Totals == (4, 2, 1, 0, 3), "the tiles show open, unclaimed, help and the claim limit" );
	Api.Choices( new[] { first, second, "" } );
	Drain( queue );
	Check( queue.Ids.SequenceEqual( new[] { first, second } ), "the list holds the host's ids, blanks left out" );
	Check( Count( Api.Sent, $"review|{first}" ) == 1 && Count( Api.Sent, $"review|{second}" ) == 1, "each row is read once for its name and reason" );

	queue.PressClaim();
	Drain( queue );
	Check( !GameManager.Sent.Any( l => l.StartsWith( "claim|" ) ), "no claim with nothing chosen" );
	queue.Choose( first );
	Drain( queue );
	DrnStaffReplies.Take( other, Case( other.ToString( "N" ), true ) );
	Check( queue.View is null, "case text about a report nobody asked for is not shown" );
	DrnStaffReplies.Take( Guid.Parse( second ), Case( second, true ) );
	Check( queue.View is null, "another row's text does not become the chosen case" );
	DrnStaffReplies.Take( Guid.Parse( first ), Case( first, false ) );
	Check( queue.View is { Id: var shown, Target: 76561198000000002, Reason: "prop blocking", Mine: false } && shown == first, "the chosen case shows its people and reason" );

	queue.PressClaim();
	queue.PressClaim();
	Drain( queue );
	Check( GameManager.Sent.Count( l => l == $"claim|{first}|False" ) == 1 && queue.Busy, "one claim for the chosen case, and a second press waits" );
	GameManager.Claimed( Guid.NewGuid(), true );
	Check( queue.Busy && queue.Said == "Claiming…", "another request's result changes nothing" );
	var listsBefore = Api.Sent.Count( l => l == "unclaimed|1" );
	GameManager.Claimed( Last( "claim|" ), false );
	Drain( queue );
	Check( !queue.Busy && queue.Said == "Not done. The case may have changed.", "a refused claim says so" );
	Check( Api.Sent.Count( l => l == "unclaimed|1" ) == listsBefore + 1, "and the list is read again" );
	queue.PressClaim();
	Drain( queue );
	GameManager.Claimed( Last( "claim|" ), true );
	Drain( queue );
	DrnStaffReplies.Take( Guid.Parse( first ), Case( first, true ) );
	Check( queue.View is { Mine: true, CanRenew: true } && queue.Said == "Done.", "an accepted claim rereads the case as yours" );

	queue.PressAsk();
	Drain( queue );
	GameManager.Claimed( Last( "details|" ), true );
	queue.PressRenew();
	Drain( queue );
	GameManager.Claimed( Last( "renew|" ), true );
	queue.PressClaim( release: true );
	Drain( queue );
	GameManager.Claimed( Last( "claim|" ), true );
	Check( new[] { $"details|{first}", $"renew|{first}", $"claim|{first}|True" }.All( l => Count( GameManager.Sent, l ) == 1 ), "ask, renew and release act on the chosen case" );

	queue.PressHistory();
	Drain( queue );
	DrnStaffReplies.Take( Guid.Empty, $"Report trail 1/1\nClaimed | {first} | 5s ago\nFiled | {first} | 90s ago" );
	Check( Count( Api.Sent, $"trail|{first}" ) == 1 && queue.History is { Length: 2 }, "the case history is asked for and listed" );
	queue.PressResolve( "duplicate" );
	Drain( queue );
	Check( Count( GameManager.Sent, $"resolve|{first}|duplicate" ) == 1, "resolve sends the outcome" );
	GameManager.Resolved( Last( "resolve|" ), true );
	Drain( queue );
	Check( queue.Selected is null && queue.View is null && queue.History is null && queue.Said == "Resolved.", "a resolved case leaves the screen" );

	// On a server the one-line answer arrives before the result (GameManager.Reports.Server replies, then sends the result).
	queue.Choose( first );
	Drain( queue );
	DrnStaffReplies.Take( Guid.Parse( first ), Case( first, true ) );
	queue.PressClaim();
	Drain( queue );
	DrnStaffReplies.Take( Guid.Empty, "Claim limit reached." );
	GameManager.Claimed( Last( "claim|" ), false );
	Drain( queue );
	DrnStaffReplies.Take( Guid.Parse( first ), Case( first, true ) );
	Check( queue.Said == "Claim limit reached.", "live order: the host's reason for a refusal stays on screen" );
	queue.PressResolve( "handled" );
	Drain( queue );
	DrnStaffReplies.Take( Guid.Empty, "Report resolved." );
	GameManager.Resolved( Last( "resolve|" ), true );
	Drain( queue );
	Check( queue.Selected is null && queue.View is null && queue.Said == "Report resolved.", "live order: a resolved case leaves the screen" );

	queue.Choose( second );
	Drain( queue );
	queue.Show( "Mine" );
	Drain( queue );
	Check( queue.Selected is null && Count( Api.Sent, "mine|1" ) == 1, "Mine clears the case and lists your claims" );
	queue.Turn( 1 );
	Drain( queue );
	Api.Choices( new[] { "", "", "" } );
	Drain( queue );
	Check( queue.PageNumber == 1, "an empty next page goes back" );
	queue.Show( "Help" );
	Drain( queue );
	queue.Show( "Invited" );
	Drain( queue );
	Check( Count( Api.Sent, "help|1" ) == 1 && Count( Api.Sent, "invited|1" ) == 1, "Needs help and Invited ask their own lists" );
	Api.Choices( new[] { second } );
	queue.Choose( second );
	Drain( queue );
	queue.PressInvitation( true );
	Drain( queue );
	Check( Count( GameManager.Sent, $"accept|{second}" ) == 1, "an invitation is accepted for the chosen case" );
	queue.PressInvitation( false );
	Drain( queue );
	Check( Count( Api.Sent, $"decline|{second}" ) == 1 && queue.Selected is null, "declining drops the case" );
	Api.Choices( Array.Empty<string>() );
	queue.Show( "Unclaimed" );
	Drain( queue );
	RealTime.NowDouble += 11;
	queue.Tick();
	Check( queue.ListError == "The server didn't answer.", "a list that never comes says so" );

	Api.Choices( new[] { first } );
	queue.Choose( first );
	Drain( queue );
	DrnStaffReplies.Take( Guid.Parse( first ), Case( first, true ) );
	var accessAsked = Api.Sent.Count( l => l == "access" );
	GameManager.Invalidate();
	Check( queue.Selected is null && queue.View is null && queue.State == DrnPage.Status.Loading, "changed access retires the case on screen" );
	Drain( queue );
	Check( Api.Sent.Count( l => l == "access" ) == accessAsked + 1, "and asks again what you may do" );
	Api.Access( true, false, false, false );
	Drain( queue );
	queue.Choose( first );
	Drain( queue );
	var claimsBefore = GameManager.Sent.Count( l => l.StartsWith( "claim|" ) );
	var resolvesBefore = GameManager.Sent.Count( l => l.StartsWith( "resolve|" ) );
	queue.PressClaim();
	queue.PressResolve( "handled" );
	Drain( queue );
	Check( GameManager.Sent.Count( l => l.StartsWith( "claim|" ) ) == claimsBefore && GameManager.Sent.Count( l => l.StartsWith( "resolve|" ) ) == resolvesBefore,
		"a read-only reviewer cannot claim or resolve" );
	queue.Close();
	Check( !DrnStaffReplies.Take( Guid.Parse( first ), Case( first, true ) ), "a closed page takes no more reply text" );

	// ---------------------------------------------------------------- the same journey against the editor's sample data
	part = "dev queue";
	Forget();
	DrnDevSession.Active = true;
	DrnReportsDev.Reset();
	var sample = new DrnStaffQueuePage();
	sample.Open();
	Drain( sample );
	Check( sample.State == DrnPage.Status.Ready && sample.Totals.Open == 4 && sample.Totals.Unclaimed == 3 && sample.Totals.Help == 1, "rp_dev_reports_reset seeds four open reports, three unclaimed, one needing help" );
	Check( sample.Ids.Count == 3, "three unclaimed rows for the queue shot" );
	var mineId = sample.Ids[0];
	sample.Choose( mineId );
	Drain( sample );
	Check( sample.View is { Mine: false, Reason.Length: > 0 }, "a sample case opens" );
	sample.PressClaim();
	Drain( sample );
	Check( sample.View is { Mine: true } && sample.Totals.Claims == 1 && sample.Totals.Unclaimed == 2, "claiming it moves it to you" );
	sample.PressHistory();
	Drain( sample );
	Check( sample.History is { Length: > 0 }, "its history lists the claim" );
	sample.PressResolve( "handled" );
	Drain( sample );
	Check( sample.Selected is null && sample.Totals.Open == 3, "resolving closes it" );
	Check( GameManager.Sent.Count == 0 && Api.Sent.Count == 0, "the editor stand-in sends nothing to a server" );
	sample.Close();
	DrnDevSession.Active = false;

	// ---------------------------------------------------------------- player actions: lookup by name, report history, sanctions
	part = "player actions";
	Forget();
	var people = new DrnStaffPlayersPage();
	string openedCase = null;
	(long Account, string Name) reported = default;
	people.CaseRequested = id => openedCase = id;
	people.ReportRequested = ( a, n ) => reported = (a, n);
	people.Tick();
	Drain( people );
	Api.Access( true, true, true, true );
	Drain( people );
	Check( people.State == DrnPage.Status.Ready && Count( Api.Sent, "history|all|1" ) == 1, "recent report activity is read" );
	Api.Choices( new[] { first, "", second, "" } );
	Check( people.HistoryIds.SequenceEqual( new[] { first, second } ), "and listed" );
	people.Filter( "resolved" );
	Drain( people );
	Check( Count( Api.Sent, "history|resolved|1" ) == 1 && people.HistoryIds.Count == 0, "a filter asks again and drops the old rows" );
	Api.Choices( new[] { first } );
	people.Turn( 1 );
	Drain( people );
	Api.Choices( new[] { "", "", "", "" } );
	Drain( people );
	Check( people.HistoryAt == 1 && Count( Api.Sent, "history|resolved|2" ) == 1, "an empty older page goes back" );
	Check( people.Names( "ev" ).SequenceEqual( new[] { "Eve" } ) && people.Names( "000001" ).SequenceEqual( new[] { "Mo" } ), "search by name or the end of the SteamID" );
	var mo = DrnRosterModel.Rows[0];
	var eveRow = DrnRosterModel.Rows[1];
	people.PressReport( mo );
	Check( reported == default, "you cannot report yourself" );
	people.PressReport( eveRow );
	Check( reported == (76561198000000002, "Eve"), "Report hands the chosen player to the form" );
	people.Close();

	// ---------------------------------------------------------------- private updates and staff messaging
	part = "messaging";
	Forget();
	var inbox = new StaffInbox();
	Game.ActiveScene.Components.Add( inbox );
	var updates = new DrnStaffUpdatesPage();
	updates.Tick();
	Drain( updates );
	Api.Access( true, true, true, true );
	Drain( updates );
	Api.Alerts( new( 2, 1 ) );
	Check( updates.Switches == (2, 1), "the alert switches show what the host holds" );
	updates.PressQueueAlerts();
	Drain( updates );
	Check( Count( Api.Sent, "queue-alerts|False" ) == 1 && updates.Switches.Queue == 1, "turning new-report alerts off is sent" );
	inbox.Entries.Add( new( 1, "Staff · 76561198000000002\ncheck the bank", RealTime.NowDouble + 60 ) );
	inbox.Entries.Add( new( 2, "Report claimed.", RealTime.NowDouble + 60 ) );
	inbox.Entries.Add( new( 3, "old line", RealTime.NowDouble - 1 ) );
	Check( updates.List() is [("Offline player" or "Eve", "check the bank"), ("Server", "Report claimed.")], "updates show sender and text, expired ones left out" );

	updates.Type( "   " );
	updates.PressSend();
	updates.Type( "<b>hi" );
	updates.PressSend();
	Drain( updates );
	Check( !GameManager.Sent.Any( l => l.StartsWith( "message|" ) ) && updates.Said == "Use plain text, without < or >." && updates.Draft == "<b>hi", "blank or marked-up text is not sent and stays typed" );
	updates.Type( "  meet at city hall  " );
	updates.PressSend();
	updates.PressSend();
	Drain( updates );
	Check( Count( GameManager.Sent, "message|meet at city hall" ) == 1 && updates.Said == "Sending…", "one trimmed message while waiting" );
	GameManager.Draft( Guid.NewGuid(), true );
	Check( updates.Said == "Sending…" && updates.Draft.Length > 0, "another send's answer is ignored" );
	GameManager.Draft( Last( "message|" ), false );
	Check( updates.Said.StartsWith( "Not sent." ) && updates.Draft.Trim() == "meet at city hall", "refused: the draft is kept" );
	updates.PressSend();
	Drain( updates );
	GameManager.Draft( Last( "message|" ), true );
	Check( updates.Said == "Sent to staff." && updates.Draft == "", "accepted: the draft clears" );
	updates.Type( "second" );
	updates.PressSend();
	Drain( updates );
	var late = Last( "message|" );
	RealTime.NowDouble += 11;
	updates.Tick();
	GameManager.Draft( late, true );
	Check( updates.Said == "The server didn't answer. Try again." && updates.Draft == "second", "no answer in 10 s: said, draft kept, a late answer ignored" );
	updates.Close();
	Forget();
	var muted = new DrnStaffUpdatesPage();
	muted.Tick();
	Drain( muted );
	Api.Access( true, true, false, true );
	muted.Type( "hello" );
	muted.PressSend();
	Drain( muted );
	Check( !GameManager.Sent.Any( l => l.StartsWith( "message|" ) ), "without the message capability nothing is sent" );
	muted.Close();

	// ---------------------------------------------------------------- staff admin: overview, lookup, history, sanctions
	part = "overview";
	Forget();
	var sent = DarkRPNext.DrnStaffAdmin.Sent;
	DrnStaffAccess Holds( params string[] caps ) => new( true, 50, "Moderator", caps );
	var mod = Holds( DrnStaffCapability.View, DrnStaffCapability.Lookup, DrnStaffCapability.Logs, DrnStaffCapability.Warn, DrnStaffCapability.Mute, DrnStaffCapability.Ban );
	// Answer every access question still open (the page and the shared cache each ask).
	var answered = 0;
	void Grant( DrnStaffAccess access ) { for ( ; answered < sent.Count; answered++ ) if ( sent[answered].Op == DrnStaffOp.Access ) DarkRPNext.DrnStaffAdmin.Reply( sent[answered].Id, access ); }
	(Guid Id, string Op, string First, string Second, int Value) Asked( string op ) => sent.Last( r => r.Op == op );

	var admin = new DrnStaffAdminPage();
	admin.Tick();
	Grant( mod );
	admin.Tick();
	Grant( mod );
	Check( admin.TabIds.SequenceEqual( new[] { "overview", "players", "lookup", "logs", "addons" } ), "only the tabs the access holds: " + string.Join( ",", admin.TabIds ) );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.Overview ).Id, new DrnStaffOverview( "drn.map", 7, 2, 3600, 3, 12, 40, [] ) );
	Check( admin.State == DrnPage.Status.Ready && admin.OverviewData is { Players: 7, StaffOnline: 2, Props: 40 }, "the overview shows the host's counts" );
	admin.ShowTab( "audit" );
	Check( admin.Tab == "overview", "a tab not held cannot be opened" );

	part = "lookup";
	admin.ShowTab( "lookup" );
	Check( admin.State == DrnPage.Status.Ready && admin.Matches is null && !sent.Any( r => r.Op == DrnStaffOp.Lookup ), "Lookup opens without asking" );
	admin.Type( "p" );
	admin.LookUp();
	Check( admin.LookupSays.StartsWith( "Type at least 2" ) && !sent.Any( r => r.Op == DrnStaffOp.Lookup ), "one letter is not sent" );
	admin.Type( " pat " );
	admin.LookUp();
	var asked = Asked( DrnStaffOp.Lookup );
	Check( asked.First == "pat", "the trimmed name is sent" );
	DrnStaffLookup Person( string account, string name ) => new( account, name, false, 1, 2, 3, "", 0, [], [], true );
	DarkRPNext.DrnStaffAdmin.Reply( asked.Id, new DrnStaffLookupMatches( [Person( "76561198000000007", "Pat" ), Person( "76561198000000008", "Patty" )] ) );
	Check( admin.Matches.Length == 2 && admin.Match.Name == "Pat", "matches are listed and the first chosen" );
	admin.LookUp();
	var stale = Asked( DrnStaffOp.Lookup );
	admin.ShowTab( "overview" );
	DarkRPNext.DrnStaffAdmin.Reply( stale.Id, new DrnStaffLookupMatches( [Person( "76561198000000009", "Late" )] ) );
	Check( admin.Matches.All( m => m.Name != "Late" ), "an answer for a tab you left is dropped" );

	part = "history";
	admin.ShowTab( "lookup" );
	admin.History( "76561198000000007" );
	Check( admin.Tab == "logs" && admin.LogAccount == "76561198000000007", "History opens the log on that account" );

	part = "sanctions";
	var source = new Sandbox.UI.Panel();
	admin.ShowTab( "lookup" );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.Lookup ).Id, new DrnStaffLookupMatches( [Person( "76561198000000007", "Pat" )] ) );
	admin.Lift( source, new DrnStaffSanction( "abc", "76561198000000007", "Pat", DrnSanctionKind.Ban, "x", "Sam", 1, 0, true, "", true ) );
	Check( DrnConfirm.Opened[^1].Title == "Lift Pat's ban?" && !sent.Any( r => r.Op == DrnStaffOp.RevokeSanction ), "lifting a ban asks first" );
	DrnConfirm.Opened[^1].Yes();
	Check( Asked( DrnStaffOp.RevokeSanction ).First == "abc", "and then sends that sanction's id" );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.RevokeSanction ).Id, null, "Ban lifted." );
	Check( admin.Said == "Ban lifted.", "the host's answer is shown" );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.Lookup ).Id, new DrnStaffLookupMatches( [Person( "76561198000000007", "Pat" )] ) );

	// The real dialog, opened the way the page opens it.
	DrnStaffSanctionDialog Dialog( string target, DrnSanctionKind kind, Action<bool, string> done = null )
	{
		var d = DrnStaffSanctionDialog.Open( source, target, "Pat", kind, done );
		return d;
	}
	T Inside<T>( DrnStaffSanctionDialog d, Func<T, bool> where = null ) where T : Sandbox.UI.Panel => d.Tree().OfType<T>().First( p => where?.Invoke( p ) ?? true );
	DrnStaffAdminAccess.Refresh( force: true );
	Grant( mod );
	Check( DrnStaffSanctions.Can( DrnSanctionKind.Ban ) && !DrnStaffSanctions.Can( DrnSanctionKind.Kick ) && Dialog( "76561198000000007", DrnSanctionKind.Kick ) is null,
		"no dialog for a sanction you do not hold" );
	var result = (Ok: false, Message: "");
	var ban = Dialog( "76561198000000007", DrnSanctionKind.Ban, ( ok, m ) => result = (ok, m) );
	var send = Inside<DrnButton>( ban, b => b.Text == "Ban" );
	var reason = Inside<DrnField>( ban );
	Check( send.Disabled && Inside<DrnTabs>( ban ).Items.Count == 5, "Ban starts disabled, with five lengths" );
	reason.Changed( " x " );
	send.Pressed();
	Check( send.Disabled && !sent.Any( r => r.Op == DrnStaffOp.Sanction ), "no reason under three characters" );
	reason.Changed( "  grief  " );
	send.Pressed();
	send.Pressed();
	var request = System.Text.Json.JsonSerializer.Deserialize<DrnSanctionRequest>( Asked( DrnStaffOp.Sanction ).Second );
	Check( sent.Count( r => r.Op == DrnStaffOp.Sanction ) == 1 && Asked( DrnStaffOp.Sanction ).First == "76561198000000007"
		&& request is { Kind: DrnSanctionKind.Ban, Minutes: 1440, Reason: "grief" }, "one request: offline account, default 1 day, trimmed reason" );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.Sanction ).Id, null, "They rank at or above you.", ok: false );
	Check( !ban.Closed && Inside<Sandbox.UI.Label>( ban, l => l.Text == "They rank at or above you." ) is not null && !send.Disabled, "a refusal stays in the dialog" );
	Inside<DrnTabs>( ban ).Changed( "0" );
	send.Pressed();
	Check( System.Text.Json.JsonSerializer.Deserialize<DrnSanctionRequest>( Asked( DrnStaffOp.Sanction ).Second ).Minutes == 0, "Permanent is sent as 0" );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.Sanction ).Id, null, "Banned Pat." );
	Check( ban.Closed && result == (true, "Banned Pat."), "accepted: it closes and reports once" );
	var gone = Dialog( eve.Id.ToString(), DrnSanctionKind.Warn );
	eve.IsActive = false;
	gone.Tick();
	Check( gone.Closed, "the dialog closes when the player leaves" );
	eve.IsActive = true;

	part = "access";
	var open = Dialog( "76561198000000007", DrnSanctionKind.Mute );
	admin.ShowTab( "lookup" );
	DarkRPNext.DrnStaffAdmin.Reply( Asked( DrnStaffOp.Lookup ).Id, new DrnStaffLookupMatches( [Person( "76561198000000007", "Pat" )] ) );
	DarkRPNext.DrnStaffAdmin.Change();
	Grant( Holds( DrnStaffCapability.View ) );
	admin.Tick();
	Grant( Holds( DrnStaffCapability.View ) );
	open.Tick();
	Check( open.Closed, "an open sanction dialog closes when access changes" );
	Check( admin.Matches is null && admin.Query == "" && !admin.TabIds.Contains( "lookup" ) && admin.Tab == "overview", "lost lookup: results, typed name and tab are gone" );
	DarkRPNext.DrnStaffAdmin.Change();
	Grant( DrnStaffAccess.None );
	admin.Tick();
	Grant( DrnStaffAccess.None );
	Check( admin.State == DrnPage.Status.Empty && admin.StateTitle == "Staff only" && admin.OverviewData is null, "no access left: Staff only and no data" );

	Console.WriteLine( $"StaffApp: {passed} checks passed" );
} );
