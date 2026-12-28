using System.Text.Json;
using System.Text.RegularExpressions;
using DarkRPNext;

// Communication suite (C-10). CommsBook runs on an in-memory CommsStore (read returns null for a missing file, write
// replaces it or throws while `failWrite` is on); "reload" means a new book on the same files. DrnCommsRules.Parse and
// Validate run on JSON text, including the example in Docs/Configuration/Communication.md. The host (rate limits,
// range, staff mute, recipients only) is engine-bound and pinned as source. Not seen here: anything needing two real
// clients (a second player receiving a line, a real mailbox distance).
return GuardedRunner.Run( () =>
{
	var passed = 0;
	var failed = new List<string>();
	void Check( bool ok, string what )
	{
		if ( ok ) passed++;
		else { failed.Add( what ); Console.Error.WriteLine( "FAIL " + what ); }
	}
	bool Throws( Action a )
	{
		try { a(); return false; }
		catch ( JsonException ) { return true; }
	}

	var files = new Dictionary<string, string>( StringComparer.Ordinal );
	var failWrite = false;
	var writes = 0;
	CommsStore Store() => new( p => files.TryGetValue( p, out var v ) ? v : null, ( p, v ) =>
	{
		if ( failWrite ) throw new IOException( "disk full" );
		writes++;
		files[p] = v;
	} );
	var next = 0;
	string NewId() => $"e{++next}";
	var rules = DrnCommsRules.Defaults;
	const long A = 76561198000000001, B = 76561198000000002, C = 76561198000000003, D = 76561198000000004;
	const long T = 1_800_000_000;

	// ------------------------------------------------------------------ 1. private messages
	{
		files.Clear();
		var book = new CommsBook( Store() );
		var changed = new List<long[]>();
		book.Changed += ids => changed.Add( ids.ToArray() );
		Check( book.SendMessage( A, "Ann", A, "Ann", "hi", rules, T, NewId ) == DrnCommsRefusal.Self, "send: to yourself is Self" );
		Check( book.SendMessage( A, "Ann", B, "Bob", " \u200B\u202E \r\n ", rules, T, NewId ) == DrnCommsRefusal.Empty, "send: only blanks and bidi marks is Empty" );
		Check( book.SendMessage( A, "Ann", B, "Bob", new string( 'x', 501 ), rules, T, NewId ) == DrnCommsRefusal.TooLong, "send: 501 characters is TooLong" );
		Check( files.Count == 0 && changed.Count == 0, "send: refusals write nothing and raise nothing" );
		Check( book.SendMessage( A, "Ann", B, "Bob", new string( 'x', 500 ), rules, T, NewId ) == DrnCommsRefusal.None, "send: 500 characters is allowed" );
		Check( book.SendMessage( A, "Ann", B, "Bob", "  hello\u200B Bob  ", rules, T + 1, NewId ) == DrnCommsRefusal.None, "send: a message is delivered" );
		var incoming = book.Visible( B ).First();
		Check( incoming.Body == "hello Bob" && incoming.Kind == DrnMailKind.Message && incoming.Other == A && incoming.OtherName == "Ann"
			&& !incoming.Outgoing && !incoming.Read && incoming.Unix == T + 1, "send: the recipient gets the cleaned body, from the sender, unread" );
		var copy = book.Visible( A ).First();
		Check( copy.Outgoing && copy.Read && copy.Other == B && copy.OtherName == "Bob" && copy.Body == "hello Bob" && copy.Id != incoming.Id,
			"send: the sender keeps an outgoing copy, read, with its own id" );
		Check( changed.Count == 2 && changed[1].OrderBy( x => x ).SequenceEqual( new[] { A, B } ), "send: Changed names both accounts" );
		Check( !book.Visible( C ).Any(), "send: a third account sees none of it (R-62)" );
		Check( files.ContainsKey( CommsStore.AccountPath( A ) ) && files.ContainsKey( CommsStore.AccountPath( B ) ), "send: both files written" );
		var reloaded = new CommsBook( Store() );
		Check( reloaded.Visible( B ).Count() == 2 && reloaded.Visible( A ).Count() == 2, "send: a new book reads the same mail back" );
		Check( book.Visible( B ).Select( m => m.Unix ).SequenceEqual( new[] { T + 1, T } ), "visible: newest first" );

		// Block either way refuses and writes nothing.
		Check( book.SetBlocked( B, A, "Ann", true, rules ) == DrnCommsRefusal.None, "block: Bob blocks Ann" );
		var before = files[CommsStore.AccountPath( B )];
		var beforeA = files[CommsStore.AccountPath( A )];
		Check( book.SendMessage( A, "Ann", B, "Bob", "again", rules, T + 2, NewId ) == DrnCommsRefusal.Blocked, "send: the recipient blocked the sender is Blocked" );
		Check( book.SendMessage( B, "Bob", A, "Ann", "hey", rules, T + 2, NewId ) == DrnCommsRefusal.Blocked, "send: the sender blocked the recipient is Blocked too" );
		Check( book.PostLetter( A, "Ann", B, "Bob", "s", "letter", true, rules, T + 2, NewId ) == DrnCommsRefusal.Blocked, "letter: blocked the same way" );
		Check( files[CommsStore.AccountPath( B )] == before && files[CommsStore.AccountPath( A )] == beforeA && book.Visible( B ).Count() == 2,
			"send: a blocked message is never saved on either side" );
		Check( book.SetBlocked( B, A, "Ann", false, rules ) == DrnCommsRefusal.None
			&& book.SendMessage( A, "Ann", B, "Bob", "again", rules, T + 3, NewId ) == DrnCommsRefusal.None, "block: unblocking lets messages through again" );

		// Muting hides notices (host) but the message is still saved.
		Check( book.SetMuted( B, A, "Ann", true, rules ) == DrnCommsRefusal.None && book.Mutes( B, A ) && !book.Mutes( A, B ), "mute: one way" );
		Check( book.SendMessage( A, "Ann", B, "Bob", "muted", rules, T + 4, NewId ) == DrnCommsRefusal.None && book.Visible( B ).First().Body == "muted",
			"mute: a muted sender's message is still delivered" );
	}

	// ------------------------------------------------------------------ 2. text cleaning
	{
		Check( DrnCommsText.Clean( null, true ) is null && DrnCommsText.Clean( "", true ) is null && DrnCommsText.Clean( " \t\n ", true ) is null, "clean: nothing left is null" );
		Check( DrnCommsText.Clean( "a\u0007b\u0000c", false ) == "abc", "clean: control characters dropped" );
		Check( DrnCommsText.Clean( "\u202Eevil\u202C\u2066x\u2069\u200E\u200F\u200B", false ) == "evilx", "clean: bidi and zero-width marks dropped" );
		Check( DrnCommsText.Clean( "one\r\ntwo", true ) == "one\ntwo", "clean: CRLF becomes LF" );
		Check( DrnCommsText.Clean( "one\ntwo", false ) == "one two", "clean: single-line turns new lines into spaces" );
		Check( DrnCommsText.Clean( "a\n\n\n\n\nb", true ) == "a\n\nb", "clean: runs of blank lines collapse to one" );
		Check( DrnCommsText.Clean( "  padded  ", true ) == "padded", "clean: trimmed" );
		Check( DrnCommsText.ValidBoardId( "city-hall_2" ) && !DrnCommsText.ValidBoardId( "City" ) && !DrnCommsText.ValidBoardId( "a b" )
			&& !DrnCommsText.ValidBoardId( "" ) && !DrnCommsText.ValidBoardId( null ) && DrnCommsText.ValidBoardId( new string( 'a', 32 ) )
			&& !DrnCommsText.ValidBoardId( new string( 'a', 33 ) ) && !DrnCommsText.ValidBoardId( "../x" ), "board ids: a-z 0-9 - _, 1-32" );
		Check( Enum.GetValues<DrnCommsRefusal>().All( r => DrnCommsText.Reason( r ).Length > 0 ), "reasons: every refusal has English text" );
	}

	// ------------------------------------------------------------------ 3. letters
	{
		files.Clear();
		var book = new CommsBook( Store() );
		Check( book.PostLetter( A, "Ann", B, "Bob", "", "  dear Bob  ", false, rules, T, NewId ) == DrnCommsRefusal.None, "letter: posted" );
		Check( book.Visible( B ).Count() == 0 && book.LettersWaiting( B, T ) == 0, "letter: a posted letter is hidden from the recipient while in transit" );
		var sent = book.Visible( A ).Single();
		Check( sent.Outgoing && sent.Kind == DrnMailKind.Letter && sent.Subject == "Letter" && sent.Body == "dear Bob" && sent.DeliverAt == T + 120,
			"letter: the sender sees it at once; no subject means Letter; it arrives after LetterMinutes" );
		Check( book.LettersInTransit( A, T ) == 1 && book.LettersInTransit( A, T + 120 ) == 0, "letter: in transit until it arrives" );
		Check( book.Collect( B, T + 119 ) == 0 && book.Visible( B ).Count() == 0, "letter: nothing to collect before it arrives" );
		Check( book.LettersWaiting( B, T + 120 ) == 1, "letter: waiting at the mailbox once it arrives" );
		Check( book.Visible( B ).Count() == 0, "letter: still hidden until collected" );
		var id = files[CommsStore.AccountPath( B )];
		Check( book.Delete( B, book.Account( B ).Mail.Single().Id ) == DrnCommsRefusal.NotFound
			&& book.MarkRead( B, book.Account( B ).Mail.Single().Id ) == DrnCommsRefusal.NotFound && files[CommsStore.AccountPath( B )] == id,
			"letter: an uncollected letter cannot be read or deleted unseen" );
		Check( book.Collect( B, T + 130 ) == 1, "letter: collected" );
		var got = book.Visible( B ).Single();
		Check( got.Collected && got.Unix == T + 130 && !got.Outgoing && got.Other == A, "letter: collected letters show, stamped when collected" );
		Check( book.Collect( B, T + 131 ) == 0, "letter: collecting twice gives nothing" );

		for ( var i = 0; i < 5; i++ ) Check( book.PostLetter( C, "Cat", D, "Dan", "s", $"n{i}", false, rules, T, NewId ) == DrnCommsRefusal.None, $"letter: {i + 1} of 5 in transit" );
		Check( book.PostLetter( C, "Cat", D, "Dan", "s", "six", false, rules, T, NewId ) == DrnCommsRefusal.PostLimit, "letter: a sixth in transit is PostLimit" );
		Check( book.PostLetter( C, "Cat", D, "Dan", "s", "handed", true, rules, T, NewId ) == DrnCommsRefusal.None, "letter: handing one over ignores the transit limit" );
		Check( book.Visible( D ).Count() == 1 && book.Visible( D ).Single().Body == "handed", "letter: a handed letter is visible at once" );
		Check( book.PostLetter( C, "Cat", D, "Dan", "s", "later", false, rules, T + 120, NewId ) == DrnCommsRefusal.None, "letter: room again once letters arrive" );
		Check( book.PostLetter( C, "Cat", D, "Dan", new string( 's', 61 ), "x", true, rules, T, NewId ) == DrnCommsRefusal.TooLong, "letter: subject over MaxSubject is TooLong" );
		Check( book.PostLetter( C, "Cat", D, "Dan", "s", "\u200B", true, rules, T, NewId ) == DrnCommsRefusal.Empty, "letter: empty body" );
		Check( book.PostLetter( C, "Cat", C, "Cat", "s", "x", true, rules, T, NewId ) == DrnCommsRefusal.Self, "letter: to yourself is Self" );
		Check( book.Collect( D, T + 120 ) == 5 && book.LettersWaiting( D, T + 120 ) == 0, "letter: collect takes every delivered letter at once" );
	}

	// ------------------------------------------------------------------ 4. read, delete, clear
	{
		files.Clear();
		var book = new CommsBook( Store() );
		book.SendMessage( A, "Ann", B, "Bob", "one", rules, T, NewId );
		book.SendMessage( A, "Ann", B, "Bob", "two", rules, T + 1, NewId );
		book.SendMessage( A, "Ann", B, "Bob", "three", rules, T + 2, NewId );
		book.PostLetter( A, "Ann", B, "Bob", "s", "in transit", false, rules, T + 3, NewId );
		var mail = book.Visible( B ).ToList();
		Check( mail.Count == 3, "read: three messages visible, the letter hidden" );
		Check( book.MarkRead( B, "nope" ) == DrnCommsRefusal.NotFound, "read: unknown id is NotFound" );
		Check( book.MarkRead( B, mail[0].Id ) == DrnCommsRefusal.None && book.Visible( B ).Count( m => m.Read ) == 1, "read: one entry" );
		var w = writes;
		Check( book.MarkRead( B, mail[0].Id ) == DrnCommsRefusal.None && writes == w, "read: already read writes nothing" );
		Check( book.MarkRead( B, "" ) == DrnCommsRefusal.None && book.Visible( B ).All( m => m.Read ), "read: empty id marks every visible entry" );
		Check( book.Account( B ).Mail.Any( m => m.Kind == DrnMailKind.Letter && !m.Read ), "read: mark all leaves the uncollected letter unread" );
		Check( book.Delete( B, "" ) == DrnCommsRefusal.NotFound && book.Delete( B, "nope" ) == DrnCommsRefusal.NotFound, "delete: empty or unknown id is NotFound" );
		Check( book.Delete( B, mail[1].Id ) == DrnCommsRefusal.None && book.Visible( B ).Count() == 2, "delete: one entry" );
		Check( book.Visible( A ).Count() == 4, "delete: the sender's copies are untouched" );
		Check( book.ClearRead( B ) == DrnCommsRefusal.None && book.Visible( B ).Count() == 0, "clear: every read entry goes" );
		Check( book.Account( B ).Mail.Count == 1 && book.Account( B ).Mail[0].Kind == DrnMailKind.Letter, "clear: the uncollected letter stays" );
		w = writes;
		Check( book.ClearRead( B ) == DrnCommsRefusal.None && writes == w, "clear: nothing read writes nothing" );
		var sentLetter = book.Visible( A ).First( m => m.Kind == DrnMailKind.Letter );
		Check( book.Delete( A, sentLetter.Id ) == DrnCommsRefusal.None && book.LettersWaiting( B, T + 200 ) == 1, "delete: the sender may delete a sent letter's copy; it still arrives" );
	}

	// ------------------------------------------------------------------ 5. block and mute lists
	{
		files.Clear();
		var book = new CommsBook( Store() );
		Check( book.SetBlocked( A, 0, "x", true, rules ) == DrnCommsRefusal.Unknown && book.SetMuted( A, -5, "x", true, rules ) == DrnCommsRefusal.Unknown, "block: no account is Unknown" );
		Check( book.SetBlocked( A, A, "Ann", true, rules ) == DrnCommsRefusal.Self && book.SetMuted( A, A, "Ann", true, rules ) == DrnCommsRefusal.Self, "block: yourself is Self" );
		Check( book.SetBlocked( A, B, "  ", true, rules ) == DrnCommsRefusal.Unknown, "block: no name is Unknown" );
		Check( files.Count == 0, "block: refusals write nothing" );
		Check( book.SetBlocked( A, B, "Bob", true, rules ) == DrnCommsRefusal.None && book.Blocks( A, B ) && !book.Blocks( B, A ), "block: one way" );
		var w = writes;
		Check( book.SetBlocked( A, B, "Bob", true, rules ) == DrnCommsRefusal.None && writes == w && book.Account( A ).Blocked.Count == 1, "block: twice is a quiet no-op" );
		Check( book.SetBlocked( A, C, "", false, rules ) == DrnCommsRefusal.None && writes == w, "block: unblocking someone not listed is a no-op" );
		var tight = new DrnCommsRules { MaxBlocked = 1 };
		Check( book.SetBlocked( A, C, "Cat", true, tight ) == DrnCommsRefusal.ListFull && !book.Blocks( A, C ), "block: a full list is ListFull" );
		Check( book.SetMuted( A, C, "Cat", true, tight ) == DrnCommsRefusal.None, "mute: its own list, own limit" );
		Check( book.SetMuted( A, D, "Dan", true, tight ) == DrnCommsRefusal.ListFull, "mute: full list is ListFull" );
		Check( book.SetBlocked( A, C, new string( 'n', 100 ), true, rules ) == DrnCommsRefusal.None && book.Account( A ).Blocked.Last().Name.Length == 64, "block: names cut to 64" );
		Check( book.KnownName( A, B ) == "Bob" && book.KnownName( A, C ).Length == 64 && book.KnownName( A, D ) is null, "known name: from the block list" );
		book.SetBlocked( A, B, "", false, rules );
		Check( !book.Blocks( A, B ) && book.KnownName( A, B ) is null, "unblock: removed" );
		book.SendMessage( D, "Dan", A, "Ann", "hi", rules, T, NewId );
		Check( book.KnownName( A, D ) == "Dan", "known name: from mail" );
		Check( book.KnownName( A, C ).Length == 64 && book.SetMuted( A, C, "", false, rules ) == DrnCommsRefusal.None && book.KnownName( A, C ).Length == 64, "known name: blocked name kept after unmute" );
		var again = new CommsBook( Store() );
		Check( again.Blocks( A, C ) && again.Account( A ).Muted.Count == 0 && again.Account( A ).Blocked.Count == 1, "block: lists persist" );
	}

	// ------------------------------------------------------------------ 6. trim
	{
		files.Clear();
		var book = new CommsBook( Store() );
		var small = new DrnCommsRules { MaxMail = 3 };
		book.SendMessage( A, "Ann", B, "Bob", "a", small, T + 1, NewId );
		book.SendMessage( A, "Ann", B, "Bob", "b", small, T + 2, NewId );
		book.MarkRead( B, book.Visible( B ).First( m => m.Body == "b" ).Id );
		book.SendMessage( A, "Ann", B, "Bob", "c", small, T + 3, NewId );
		book.SendMessage( A, "Ann", B, "Bob", "d", small, T + 4, NewId );
		Check( string.Join( "", book.Visible( B ).Select( m => m.Body ).OrderBy( x => x ) ) == "acd", "trim: over MaxMail drops the oldest read entry first" );
		book.SendMessage( A, "Ann", B, "Bob", "e", small, T + 5, NewId );
		Check( string.Join( "", book.Visible( B ).Select( m => m.Body ).OrderBy( x => x ) ) == "cde", "trim: then the oldest" );
		Check( book.Account( A ).Mail.Count == 3, "trim: the sender's copies are capped too" );

		files.Clear();
		book = new CommsBook( Store() );
		var keep = new DrnCommsRules { KeepDays = 1, LetterMinutes = 60 * 24 * 5 };
		book.SendMessage( A, "Ann", B, "Bob", "old", keep, T, NewId );
		book.PostLetter( C, "Cat", B, "Bob", "s", "slow letter", false, keep, T, NewId );
		book.SendMessage( A, "Ann", B, "Bob", "new", keep, T + 86400 + 10, NewId );
		Check( book.Visible( B ).Select( m => m.Body ).SequenceEqual( new[] { "new" } ), "trim: entries older than KeepDays go at the next write" );
		Check( book.Account( B ).Mail.Any( m => m.Body == "slow letter" ), "trim: an uncollected incoming letter is never aged out" );
		var forever = new DrnCommsRules { KeepDays = 0 };
		book.SendMessage( A, "Ann", D, "Dan", "ancient", forever, T, NewId );
		book.SendMessage( A, "Ann", D, "Dan", "much later", forever, T + 86400L * 4000, NewId );
		Check( book.Visible( D ).Count() == 2, "trim: KeepDays 0 keeps everything" );
	}

	// ------------------------------------------------------------------ 7. a failed write changes nothing
	{
		files.Clear();
		var book = new CommsBook( Store() );
		book.SendMessage( A, "Ann", B, "Bob", "first", rules, T, NewId );
		book.Pin( "square", A, "Ann", "Bike", "for sale", rules, T, NewId );
		var raised = 0;
		book.Changed += _ => raised++;
		book.BoardChanged += _ => raised++;
		var snapshot = new Dictionary<string, string>( files );
		failWrite = true;
		Check( book.SendMessage( A, "Ann", B, "Bob", "second", rules, T + 1, NewId ) == DrnCommsRefusal.Unavailable, "write fails: send is Unavailable" );
		Check( book.Visible( B ).Count() == 1 && book.Visible( A ).Count() == 1, "write fails: no message appears on either side" );
		Check( book.PostLetter( A, "Ann", B, "Bob", "s", "x", false, rules, T + 1, NewId ) == DrnCommsRefusal.Unavailable && book.LettersInTransit( A, T + 1 ) == 0, "write fails: letter" );
		var id = book.Visible( B ).Single().Id;
		Check( book.MarkRead( B, id ) == DrnCommsRefusal.Unavailable && !book.Visible( B ).Single().Read, "write fails: mark read" );
		Check( book.Delete( B, id ) == DrnCommsRefusal.Unavailable && book.Visible( B ).Count() == 1, "write fails: delete" );
		Check( book.SetBlocked( B, A, "Ann", true, rules ) == DrnCommsRefusal.Unavailable && !book.Blocks( B, A ), "write fails: block" );
		Check( book.SetMuted( B, A, "Ann", true, rules ) == DrnCommsRefusal.Unavailable && !book.Mutes( B, A ), "write fails: mute" );
		Check( book.Pin( "square", B, "Bob", "Car", "cheap", rules, T, NewId ) == DrnCommsRefusal.Unavailable && book.Posts( "square", T ).Count == 1, "write fails: pin" );
		var post = book.Posts( "square", T ).Single().Id;
		Check( book.Unpin( "square", post, A, false, T ) == DrnCommsRefusal.Unavailable && book.Posts( "square", T ).Count == 1, "write fails: unpin" );
		Check( !book.PostEvent( B, "x", "Election", "vote", rules, T, NewId ) && book.Visible( B ).Count() == 1, "write fails: event" );
		Check( book.ExpireBoards( T + 48 * 3600 ).Count == 0, "write fails: expiry reports no change" );
		Check( raised == 0, "write fails: no Changed or BoardChanged" );
		Check( files.Count == snapshot.Count && files.All( kv => snapshot[kv.Key] == kv.Value ), "write fails: every file is as it was" );
		failWrite = false;
		book.MarkRead( B, "" );
		failWrite = true;
		Check( book.ClearRead( B ) == DrnCommsRefusal.Unavailable && book.Visible( B ).Count() == 1, "write fails: clear read" );
		failWrite = false;
		book.PostLetter( A, "Ann", C, "Cat", "s", "x", false, rules, T, NewId );
		failWrite = true;
		Check( book.Collect( C, T + 200 ) == 0 && book.LettersWaiting( C, T + 200 ) == 1, "write fails: collect keeps the letter waiting" );
		failWrite = false;
	}

	// ------------------------------------------------------------------ 8. a broken file is never overwritten
	{
		files.Clear();
		var good = new CommsBook( Store() );
		good.SendMessage( C, "Cat", D, "Dan", "hi", rules, T, NewId );
		files[CommsStore.AccountPath( B )] = "{ not json";
		files[CommsStore.AccountPath( A )] = files[CommsStore.AccountPath( C )]; // another account's record under A's name
		files[CommsStore.BoardPath( "square" )] = "[]";
		var snapshot = new Dictionary<string, string>( files );
		var book = new CommsBook( Store() );
		Check( book.Account( B ) is null && book.Account( A ) is null, "broken: unreadable or mismatched account files load as null" );
		Check( book.Broken.Contains( CommsStore.AccountPath( B ) ) && book.Broken.Contains( CommsStore.AccountPath( A ) ), "broken: listed in Broken" );
		Check( book.SendMessage( C, "Cat", B, "Bob", "hi", rules, T, NewId ) == DrnCommsRefusal.Unavailable, "broken: sending to a broken account is Unavailable" );
		Check( book.SendMessage( B, "Bob", C, "Cat", "hi", rules, T, NewId ) == DrnCommsRefusal.Unavailable, "broken: a broken sender is Unavailable" );
		Check( book.SetBlocked( A, C, "Cat", true, rules ) == DrnCommsRefusal.Unavailable && book.MarkRead( A, "" ) == DrnCommsRefusal.Unavailable
			&& book.ClearRead( B ) == DrnCommsRefusal.Unavailable && book.Delete( B, "x" ) == DrnCommsRefusal.Unavailable, "broken: every change refused" );
		Check( !book.PostEvent( B, "", "News", "x", rules, T, NewId ), "broken: no event either" );
		Check( book.Board( "square" ) is null && book.Broken.Contains( CommsStore.BoardPath( "square" ) ), "broken: a bad board file" );
		Check( book.Pin( "square", C, "Cat", "t", "b", rules, T, NewId ) == DrnCommsRefusal.Unavailable && book.Unpin( "square", "x", C, true, T ) == DrnCommsRefusal.Unavailable, "broken: board refuses pins" );
		Check( files.Count == snapshot.Count && files.All( kv => snapshot[kv.Key] == kv.Value ), "broken: no file was overwritten" );
		Check( book.Visible( B ).Count() == 0 && book.LettersWaiting( B, T ) == 0 && !book.Blocks( B, C ), "broken: reads are empty, not errors" );
		Check( book.Account( C ) is not null && book.Visible( C ).Count() == 1, "broken: other accounts still work" );
		var tampered = new CommsBook( new CommsStore( _ => JsonSerializer.Serialize( new { Version = 2, Account = D, Mail = Array.Empty<object>(), Blocked = Array.Empty<object>(), Muted = Array.Empty<object>() } ), ( _, _ ) => throw new IOException() ) );
		Check( tampered.Account( D ) is null, "broken: an unknown version is treated as broken" );
	}

	// ------------------------------------------------------------------ 9. boards
	{
		files.Clear();
		var book = new CommsBook( Store() );
		var boards = new List<string>();
		book.BoardChanged += boards.Add;
		var r = new DrnCommsRules { BoardPosts = 3, BoardPostsPerPlayer = 2, BoardHours = 1 };
		Check( book.Pin( "Bad Id", A, "Ann", "t", "b", r, T, NewId ) == DrnCommsRefusal.Unavailable && book.Board( "Bad Id" ) is null, "board: a bad id never loads" );
		Check( book.Pin( "square", A, "Ann", " ", "b", r, T, NewId ) == DrnCommsRefusal.Empty && book.Pin( "square", A, "Ann", "t", "\u200B", r, T, NewId ) == DrnCommsRefusal.Empty, "board: empty title or body" );
		Check( book.Pin( "square", A, "Ann", new string( 't', 61 ), "b", r, T, NewId ) == DrnCommsRefusal.TooLong, "board: long title" );
		Check( book.Pin( "square", A, "Ann", "t", new string( 'b', 501 ), r, T, NewId ) == DrnCommsRefusal.TooLong, "board: long body" );
		Check( boards.Count == 0 && files.Count == 0, "board: refusals write nothing" );
		Check( book.Pin( "square", A, "Ann", "Bike", "for sale\nask", r, T, NewId ) == DrnCommsRefusal.None, "board: pinned" );
		var p = book.Posts( "square", T ).Single();
		Check( p.Author == A && p.AuthorName == "Ann" && p.Title == "Bike" && p.Body == "for sale\nask" && p.Posted == T && p.Expires == T + 3600, "board: author, text, expiry after BoardHours" );
		Check( boards.SequenceEqual( new[] { "square" } ), "board: BoardChanged raised" );
		Check( book.Pin( "square", A, "Ann", "Car", "x", r, T + 1, NewId ) == DrnCommsRefusal.None, "board: second notice" );
		Check( book.Pin( "square", A, "Ann", "Boat", "x", r, T + 2, NewId ) == DrnCommsRefusal.PostLimit, "board: a third from one player is PostLimit" );
		Check( book.Pin( "market", A, "Ann", "Boat", "x", r, T + 2, NewId ) == DrnCommsRefusal.None, "board: the limit is per board" );
		Check( book.Pin( "square", B, "Bob", "Job", "x", r, T + 3, NewId ) == DrnCommsRefusal.None, "board: another player" );
		Check( book.Pin( "square", C, "Cat", "Flat", "x", r, T + 4, NewId ) == DrnCommsRefusal.BoardFull, "board: full board is BoardFull" );
		Check( book.Posts( "square", T + 4 ).Select( x => x.Title ).SequenceEqual( new[] { "Job", "Car", "Bike" } ), "board: newest first" );
		var bike = book.Posts( "square", T + 4 ).Single( x => x.Title == "Bike" ).Id;
		Check( book.Unpin( "square", "nope", A, true, T + 4 ) == DrnCommsRefusal.NotFound, "unpin: unknown id" );
		Check( book.Unpin( "square", bike, B, false, T + 4 ) == DrnCommsRefusal.NotAllowed && book.Posts( "square", T + 4 ).Count == 3, "unpin: another player may not" );
		Check( book.Unpin( "square", bike, B, true, T + 4 ) == DrnCommsRefusal.None && book.Posts( "square", T + 4 ).Count == 2, "unpin: staff may" );
		var car = book.Posts( "square", T + 4 ).Single( x => x.Title == "Car" ).Id;
		Check( book.Unpin( "square", car, A, false, T + 4 ) == DrnCommsRefusal.None, "unpin: the author may" );
		Check( book.Pin( "square", C, "Cat", "Flat", "x", r, T + 5, NewId ) == DrnCommsRefusal.None, "board: room again after removal" );
		Check( book.Posts( "square", T + 3600 + 3 ).Select( x => x.Title ).SequenceEqual( new[] { "Flat" } ), "board: expired notices are not listed" );
		var job = book.Board( "square" ).Posts.Single( x => x.Title == "Job" ).Id;
		Check( book.Unpin( "square", job, B, false, T + 3600 + 3 ) == DrnCommsRefusal.NotFound, "unpin: an expired notice is NotFound" );
		Check( book.Pin( "square", B, "Bob", "Job2", "x", r, T + 3600 + 3, NewId ) == DrnCommsRefusal.None && book.Pin( "square", B, "Bob", "Job3", "x", r, T + 3600 + 3, NewId ) == DrnCommsRefusal.None,
			"board: expired notices free the author's and the board's places" );
		boards.Clear();
		var changed = book.ExpireBoards( T + 3600 * 2 + 10 );
		Check( changed.OrderBy( x => x ).SequenceEqual( new[] { "market", "square" } ) && boards.Count == 2, "expire: both boards changed and announced" );
		Check( book.Board( "square" ).Posts.Count == 0 && new CommsBook( Store() ).Board( "square" ).Posts.Count == 0, "expire: removed from the file" );
		Check( book.ExpireBoards( T + 3600 * 3 ).Count == 0, "expire: nothing left to drop" );
		Check( book.Pin( "square", A, "Ann", "Name", "x", r, T, NewId ) == DrnCommsRefusal.None, "board: pinned again" );
		Check( book.Pin( "other", A, new string( 'n', 90 ), "t", "b", r, T, NewId ) == DrnCommsRefusal.None && book.Posts( "other", T ).Single().AuthorName.Length == 64, "board: author name cut to 64" );

		// Event messages.
		Check( book.PostEvent( D, "", "  Election  ", "Vote today", rules, T, NewId ), "event: posted" );
		var e = book.Visible( D ).Single();
		Check( e.Kind == DrnMailKind.Event && e.Subject == "Election" && e.Icon == "campaign" && e.OtherName == "City" && e.Other == 0 && !e.Read, "event: City, default icon" );
		Check( !book.PostEvent( D, "x", "\u200B", "b", rules, T, NewId ), "event: no title is refused" );
		Check( book.PostEvent( D, new string( 'i', 50 ), new string( 't', 99 ), new string( 'b', 900 ), rules, T, NewId ), "event: long parts" );
		var big = book.Visible( D ).First( m => m.Icon.Length > 8 );
		Check( big.Icon.Length == 32 && big.Subject.Length == 60 && big.Body.Length == 500, "event: icon, title and body cut" );
	}

	// ------------------------------------------------------------------ 10. rules
	{
		var d = DrnCommsRules.Defaults;
		Check( d.Validate() is null, "rules: defaults are valid" );
		Check( d.Enabled && d.Messages && d.Letters && d.Channels && d.Boards && d.Events && d.RequestIntervalMs == 250 && d.SendIntervalMs == 1500
			&& d.SendsPerMinute == 20 && d.MaxBody == 500 && d.MaxSubject == 60 && d.MaxMail == 200 && d.KeepDays == 30 && d.MaxBlocked == 100
			&& d.LetterMinutes == 2 && d.LettersInTransit == 5 && d.UseRange == 160 && d.BoardPosts == 24 && d.BoardPostsPerPlayer == 2
			&& d.BoardHours == 48 && d.SpeechPulseSeconds == 4 && d.ChannelHistory == 40 && d.VoiceRange == 1000 && d.Sites.Count == 0, "rules: documented defaults" );
		var docs = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "docs", "Communication.md" ) );
		var example = Regex.Match( docs, "```json\\s*\\n(.*?)```", RegexOptions.Singleline ).Groups[1].Value;
		var parsed = DrnCommsRules.Parse( example );
		Check( parsed.Validate() is null && parsed.LetterMinutes == 3 && parsed.Sites.Single().Boards.Single().Id == "city-hall"
			&& parsed.Sites[0].Mailboxes.Single().Position.SequenceEqual( new double[] { 120, -340, 8 } ), "rules: the documented example parses and is valid" );
		Check( DrnCommsRules.Parse( "{}" ).Validate() is null && DrnCommsRules.Parse( "{ /* c */ \"Boards\": false, }" ).Boards == false, "rules: empty object, comments and trailing commas" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"MaxBodyy\": 3}" ) ), "rules: unknown root field" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"maxBody\": 300}" ) ), "rules: wrongly cased field" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"MaxBody\": 300, \"MaxBody\": 400}" ) ), "rules: repeated root field" );
		Check( Throws( () => DrnCommsRules.Parse( "[]" ) ) && Throws( () => DrnCommsRules.Parse( "3" ) ), "rules: not an object" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": {}}" ) ), "rules: Sites not a list" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": [ { \"Mapp\": \"x\" } ]}" ) ), "rules: unknown site-list field" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": [ { \"Map\": \"x\", \"Map\": \"y\" } ]}" ) ), "rules: repeated site-list field" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": [ { \"Boards\": [ { \"Id\": \"a\", \"Colour\": 1 } ] } ]}" ) ), "rules: unknown board field" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": [ { \"Mailboxes\": [ { \"Yaw\": 1, \"Yaw\": 2 } ] } ]}" ) ), "rules: repeated mailbox field" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": [ { \"Mailboxes\": {} } ]}" ) ), "rules: Mailboxes not a list" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"Sites\": [ 3 ]}" ) ), "rules: a site list that is not an object" );
		Check( Throws( () => DrnCommsRules.Parse( "{\"MaxBody\": \"big\"}" ) ), "rules: wrong value type" );

		string With( Action<DrnCommsRules> change ) { var x = DrnCommsRules.Defaults; change( x ); return x.Validate(); }
		void Range( string name, Action<DrnCommsRules, int> set, int lo, int hi )
		{
			Check( With( x => set( x, lo ) ) is null && With( x => set( x, hi ) ) is null, $"rules: {name} {lo} and {hi} allowed" );
			Check( With( x => set( x, lo - 1 ) )?.StartsWith( name ) == true && With( x => set( x, hi + 1 ) )?.StartsWith( name ) == true, $"rules: {name} outside {lo}–{hi} refused" );
		}
		Range( "RequestIntervalMs", ( x, v ) => x.RequestIntervalMs = v, 0, 10_000 );
		Range( "SendIntervalMs", ( x, v ) => x.SendIntervalMs = v, 0, 60_000 );
		Range( "SendsPerMinute", ( x, v ) => x.SendsPerMinute = v, 1, 600 );
		Range( "MaxBody", ( x, v ) => x.MaxBody = v, 20, 2000 );
		Range( "MaxSubject", ( x, v ) => x.MaxSubject = v, 10, 120 );
		Range( "MaxMail", ( x, v ) => x.MaxMail = v, 10, 2000 );
		Range( "KeepDays", ( x, v ) => x.KeepDays = v, 0, 3650 );
		Range( "MaxBlocked", ( x, v ) => x.MaxBlocked = v, 1, 1000 );
		Range( "LetterMinutes", ( x, v ) => x.LetterMinutes = v, 0, 1440 );
		Range( "LettersInTransit", ( x, v ) => x.LettersInTransit = v, 1, 100 );
		Range( "UseRange", ( x, v ) => x.UseRange = v, 50, 1000 );
		Range( "BoardPosts", ( x, v ) => x.BoardPosts = v, 1, 200 );
		Range( "BoardPostsPerPlayer", ( x, v ) => x.BoardPostsPerPlayer = v, 1, 50 );
		Range( "BoardHours", ( x, v ) => x.BoardHours = v, 1, 2160 );
		Range( "SpeechPulseSeconds", ( x, v ) => x.SpeechPulseSeconds = v, 0, 30 );
		Range( "ChannelHistory", ( x, v ) => x.ChannelHistory = v, 0, 200 );
		Range( "VoiceRange", ( x, v ) => x.VoiceRange = v, 200, 20_000 );
		Check( With( x => x.VoiceRange = 0 ) is null, "rules: VoiceRange 0 keeps map-wide voice" );
		Check( With( x => x.Sites = null ) is not null, "rules: Sites null refused" );
		DrnCommsSite Site( string id = "", double[] pos = null ) => new() { Id = id, Position = pos ?? new double[] { 1, 2, 3 } };
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Map = " " } } )?.Contains( "Map is required" ) == true, "rules: a site list needs a map" );
		Check( With( x => x.Sites = new() { null } ) is not null, "rules: a null site list" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = new() { Site( pos: new double[] { 1, 2 } ) } } } ) is not null, "rules: Position needs three numbers" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = new() { Site( pos: new double[] { 1, 2, double.NaN } ) } } } ) is not null, "rules: Position must be finite" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = new() { Site( pos: new double[] { 1, 2, 2e6 } ) } } } ) is not null, "rules: Position within a million units" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = new() { new DrnCommsSite { Position = new double[] { 0, 0, 0 }, Yaw = double.PositiveInfinity } } } } ) is not null, "rules: Yaw must be finite" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = new() { null } } } ) is not null, "rules: a null object" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Boards = new() { Site( "Bad" ) } } } ) is not null, "rules: a board id must be valid" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Boards = new() { Site( "a" ), Site( "a" ) } } } ) is not null, "rules: board ids unique on a map" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Map = "m1", Boards = new() { Site( "a" ) } }, new DrnCommsSiteList { Map = "m2", Boards = new() { Site( "a" ) } } } ) is null, "rules: the same board id on two maps is fine" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = Enumerable.Range( 0, 64 ).Select( _ => Site() ).ToList() } } ) is null, "rules: 64 objects in a list" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = Enumerable.Range( 0, 40 ).Select( _ => Site() ).ToList(), Boards = Enumerable.Range( 0, 25 ).Select( i => Site( $"b{i}" ) ).ToList() } } ) is not null, "rules: 65 objects refused" );
		Check( With( x => x.Sites = new() { new DrnCommsSiteList { Mailboxes = null, Boards = null } } ) is null, "rules: missing lists are empty" );

		// Wire.
		var state = new DrnCommsState { Enabled = true, Mail = { new DrnMailEntry { Id = "x", Body = "b" } }, LettersWaiting = 2 };
		var round = DrnCommsState.Decode( state.Encode() );
		Check( round is not null && round.Enabled && round.Mail.Single().Body == "b" && round.LettersWaiting == 2 && round.Unread == 1, "wire: state round trip" );
		Check( DrnCommsState.Decode( "nope" ) is null && DrnCommsState.Decode( null ) is null && DrnCommsState.Decode( "\"" + new string( 'a', 400_001 ) + "\"" ) is null, "wire: bad or oversized state is null" );
		Check( DrnBoardView.Decode( "{" ) is null && DrnBoardView.Decode( new DrnBoardView { PostsLeft = 2 }.Encode() ).PostsLeft == 2, "wire: board view" );
		Check( Enum.GetValues<DrnCommsAction>().Select( a => (int)a ).SequenceEqual( Enumerable.Range( 0, 16 ) ) && (int)DrnCommsAction.ClearRead == 15, "wire: action bytes unchanged" );
		Check( (int)DrnCommsRefusal.StaffMuted == 17 && (int)DrnCommsRefusal.Blocked == 6, "wire: refusal bytes unchanged" );
	}

	// ------------------------------------------------------------------ host source pins
	HostChecks.Run( Check );
	VoiceChecks.Run( Check );

	Console.WriteLine( failed.Count == 0 ? $"Communication: {passed} checks passed." : $"Communication: {failed.Count} FAILED, {passed} passed." );
	if ( failed.Count > 0 ) throw new Exception( string.Join( "; ", failed ) );
} );
