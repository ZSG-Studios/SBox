using DarkRPNext;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// Communication host pins (C-10). DrnCommsHost is engine-bound (Rpc, Connection, Scene), so its request path is read
// as source and checked for order: the actor comes from Rpc.Caller, every request passes Gate (owner, ready, request
// interval; staff mute, send interval and per-minute cap for sends), a send is counted only once it went through,
// range is checked before any write, channel lines reach members only (and never someone who blocked the sender), and
// every reply goes to its own recipient. What these cannot show (a second client receiving it) is left not seen.
internal static class HostChecks
{
	private static string host, server;

	private static string Body( string src, string start, string end )
	{
		var a = src.IndexOf( start, StringComparison.Ordinal );
		if ( a < 0 ) return "";
		var b = src.IndexOf( end, a + start.Length, StringComparison.Ordinal );
		return b < 0 ? src[a..] : src[a..b];
	}

	private static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	private static int Count( string text, string part ) => Regex.Matches( text, Regex.Escape( part ) ).Count;

	// Party, business and job chat commands go through this registry (D-62, R-58, C-03).
	private static void ChannelChecks( Action<bool, string> check )
	{
		var got = new List<string>();
		void Party( Sandbox.Connection sender, string body ) => got.Add( body );
		check( DrnChatChannels.TryRegister( "/p", Party, out var p ) && !DrnChatChannels.TryRegister( "/P", Party, out _ ), "channels: a command registers once, lower case only" );
		foreach ( var bad in new[] { "p", "/", "/abcdefghijklm", "/p2", "/a b", null, "/team", "/whisper", "/yell", "/me", "/do", "/aside", "/emote" } )
			check( !DrnChatChannels.TryRegister( bad, Party, out _ ), $"channels: {bad ?? "null"} is refused" );
		if ( DrnChatChannels.TryMatch( "/p  hi all ", out var handler, out var text ) ) handler( null, text );
		check( got.SequenceEqual( new[] { "hi all" } ), "channels: the handler gets the trimmed body" );
		check( DrnChatChannels.TryMatch( "/P hi", out _, out _ ) && DrnChatChannels.TryMatch( "/p", out _, out var bare ) && bare == "", "channels: matching ignores case; a bare command is matched, not spoken aloud" );
		check( !DrnChatChannels.TryMatch( "/party hi", out _, out _ ) && !DrnChatChannels.TryMatch( "p hi", out _, out _ ) && !DrnChatChannels.TryMatch( "", out _, out _ ), "channels: nothing else matches" );
		p.Dispose();
		check( !DrnChatChannels.TryMatch( "/p hi", out _, out _ ) && DrnChatChannels.TryRegister( "/p", Party, out var again ), "channels: unregistering frees the command" );
		p.Dispose();
		check( DrnChatChannels.TryMatch( "/p hi", out _, out _ ), "channels: an old registration cannot remove its replacement" );
	}

	internal static void Run( Action<bool, string> check )
	{
		var dir = Path.Combine( AppContext.BaseDirectory, "sources" );
		host = File.ReadAllText( Path.Combine( dir, "DrnCommsHost.cs" ) ).Replace( "\r\n", "\n" );
		server = File.ReadAllText( Path.Combine( dir, "DrnCommsHost.Server.cs" ) ).Replace( "\r\n", "\n" );

		check( host.Contains( "public static bool Active => Networking.IsHost && (Application.IsDedicatedServer || DrnDevSession.Active);" ),
			"host: runs only on a dedicated host or the editor dev session" );

		// Downtown's built-in places: valid under the same rules as a config file, and replaced by a list naming the map.
		check( DrnChatRanges.Off( true, 0, false, 0 ) == "Whispers are off on this server." && DrnChatRanges.Off( false, 0, true, 0 ) == "Yelling is off on this server."
			&& DrnChatRanges.Off( true, 120, false, 0 ) is null && DrnChatRanges.Off( false, 0, true, 900 ) is null && DrnChatRanges.Off( false, 0, false, 0 ) is null,
			"chat: a whisper or yell the server left off gets a reason; others don't" );
		ChannelChecks( check );
		_ = new DowntownCommsSites( null );
		var builtIn = DrnCommsBuiltInSites.For( "Thieves.RPDowntown3T" );
		var rules = DrnCommsRules.Parse( "{}" );
		rules.Sites = new() { builtIn };
		check( builtIn is { Mailboxes.Count: 4, Boards.Count: 3 } && rules.Validate() is null && DrnCommsBuiltInSites.For( "facepunch.flatgrass" ) is null,
			"sites: Downtown registers itself; the downtown map has valid built-in mailboxes and boards, other maps none" );
		check( InOrder( host, "var lists = rules.Sites.Where(", "if ( !rules.Sites.Any( l => string.Equals( l.Map, map, StringComparison.OrdinalIgnoreCase ) ) && DrnCommsBuiltInSites.For( map )", "foreach ( var list in lists )" ),
			"sites: built-ins are placed only when the file names no list for the map" );

		// Act: the one client entry point.
		var act = Body( host, "internal static void Act(", "private DrnCommsRefusal Gate(" );
		check( Regex.IsMatch( host, @"\[Rpc\.Host\]\s*\n\s*internal static void Act\(" ), "act: a host RPC" );
		check( InOrder( act, "!Active || !host.LiveScene ) return;", "var caller = Rpc.Caller;", "caller is null || !Enum.IsDefined( typeof( DrnCommsAction ), action ) ) return;",
			"host.Gate( caller, kind, out var visitor );", "if ( refusal == DrnCommsRefusal.None )", "host.Apply( visitor, kind," ),
			"act: actor from Rpc.Caller, unknown actions dropped, Apply only after Gate passes" );
		check( !Regex.IsMatch( act, @"Connection\.Find|player\s*\)\s*;\s*//\s*actor" ) && Count( act, "Rpc.Caller" ) == 1, "act: the actor is never taken from the request" );
		check( InOrder( act, "catch ( Exception e )", "refusal = DrnCommsRefusal.Unavailable;" ), "act: an exception answers Unavailable" );
		check( InOrder( act, "Connection.All.Contains( caller )", "using ( Rpc.FilterInclude( caller ) )", "ReceiveResult( caller.Id, request, action, (byte)refusal );" ),
			"act: the answer goes only to the caller" );

		// Gate: owner and readiness, then rate limits.
		var gate = Body( host, "private DrnCommsRefusal Gate(", "private static void Spent(" );
		check( InOrder( gate, "!visitors.TryGetValue( caller.Id, out var v ) || !ReferenceEquals( v.Owner, caller ) || !Ready( caller ) ) return DrnCommsRefusal.Unavailable;",
			"if ( now < v.NextRequest ) return DrnCommsRefusal.Busy;", "v.NextRequest = now + rules.RequestIntervalMs / 1000.0;",
			"if ( action == DrnCommsAction.State ) return DrnCommsRefusal.None;", "if ( !On ) return DrnCommsRefusal.Disabled;",
			"if ( Book is null ) return DrnCommsRefusal.Unavailable;" ), "gate: own visitor, ready, request interval, then off switch" );
		check( gate.Contains( "action is DrnCommsAction.Send or DrnCommsAction.Channel or DrnCommsAction.LetterPost or DrnCommsAction.LetterHand or DrnCommsAction.BoardPost" ),
			"gate: every kind of send is rate limited (message, channel, letter posted or handed, notice)" );
		check( InOrder( gate, "if ( StaffMuted( caller ) ) return DrnCommsRefusal.StaffMuted;", "if ( now < v.NextSend ) return DrnCommsRefusal.Busy;",
			"now - v.Sends.Peek() > 60 ) v.Sends.Dequeue();", "if ( v.Sends.Count >= rules.SendsPerMinute ) return DrnCommsRefusal.Busy;" ),
			"gate: staff mute, then send interval, then sends per minute" );
		check( !gate.Contains( "Spent(" ) && !gate.Contains( "v.Sends.Enqueue" ) && !gate.Contains( "v.NextSend =" ), "gate: checking never uses up the allowance" );
		var spent = Body( host, "private static void Spent(", "private DrnCommsRefusal Apply(" );
		check( InOrder( spent, "v.NextSend = now + rules.SendIntervalMs / 1000.0;", "v.Sends.Enqueue( now );" ), "spent: sets the send interval and counts one send" );

		// Apply: each send is counted only after it went through.
		var apply = Body( host, "private DrnCommsRefusal Apply(", "internal static DrnCommsRefusal DeliverLetter(" );
		string Case( string name ) => Body( apply, $"case DrnCommsAction.{name}:", "\n\t\t\tcase DrnCommsAction." );
		var send = Case( "Send" );
		check( InOrder( send, "if ( !rules.Messages ) return DrnCommsRefusal.Disabled;", "if ( player == v.Account ) return DrnCommsRefusal.Self;",
			"if ( VisitorOf( player ) is not { } to ) return DrnCommsRefusal.PlayerOffline;", "b.SendMessage( v.Account, v.Name, to.Account, to.Name, body,",
			"if ( result != DrnCommsRefusal.None ) return result;", "Spent( v );", "if ( !b.Mutes( to.Account, v.Account ) ) Notice( to.Owner," ),
			"send: off switch, self, recipient online, saved, then counted; a muted sender raises no notice" );
		var post = Case( "LetterPost" );
		check( InOrder( post, "if ( !rules.Letters ) return DrnCommsRefusal.Disabled;", "if ( !NearMailbox( v, target ) ) return DrnCommsRefusal.NotNear;",
			"if ( player <= 0 || name is null ) return DrnCommsRefusal.Unknown;", "b.PostLetter( v.Account, v.Name, player, name, subject, body, false,",
			"if ( result == DrnCommsRefusal.None ) Spent( v );" ), "letter post: at a mailbox in range, known recipient, posted (not handed), counted on success" );
		var hand = Case( "LetterHand" );
		check( InOrder( hand, "if ( !rules.Letters ) return DrnCommsRefusal.Disabled;", "if ( VisitorOf( player ) is not { } to ) return DrnCommsRefusal.PlayerOffline;",
			"if ( to == v ) return DrnCommsRefusal.Self;", "if ( !Near( v.Owner, to.Owner ) ) return DrnCommsRefusal.NotNear;",
			"b.PostLetter( v.Account, v.Name, to.Account, to.Name, subject, body, true,", "if ( result != DrnCommsRefusal.None ) return result;", "Spent( v );" ),
			"letter hand: recipient online and standing near, handed, counted on success" );
		check( InOrder( Case( "LetterCollect" ), "if ( !NearMailbox( v, target ) ) return DrnCommsRefusal.NotNear;", "b.Collect( v.Account, unix );" ), "letter collect: only at a mailbox in range" );
		var channel = Case( "Channel" );
		check( InOrder( channel, "if ( !rules.Channels ) return DrnCommsRefusal.Disabled;", "Enum.IsDefined( typeof( DrnChannel ),", "return DrnCommsRefusal.NoChannel;",
			"result = Say( v, (DrnChannel)value, text, body );", "if ( result == DrnCommsRefusal.None ) Spent( v );" ), "channel: known channel, said, counted on success" );
		var boardPost = Case( "BoardPost" );
		check( InOrder( boardPost, "if ( !rules.Boards ) return DrnCommsRefusal.Disabled;", "if ( BoardNear( v, target ) is not { } board ) return DrnCommsRefusal.NotNear;",
			"b.Pin( board.BoardId, v.Account, v.Name,", "if ( result == DrnCommsRefusal.None ) Spent( v );" ), "board post: near the board, counted on success" );
		check( InOrder( Case( "BoardOpen" ), "BoardNear( v, target ) is not { } board ) return DrnCommsRefusal.NotNear;", "SendBoard( v, board );" ), "board open: only near the board" );
		check( InOrder( Case( "BoardRemove" ), "BoardNear( v, target ) is not { } board ) return DrnCommsRefusal.NotNear;", "b.Unpin( board.BoardId, text, v.Account, Staff( v.Owner ), unix );" ),
			"board remove: near the board; staff decided by the host's permission check" );
		check( Count( apply, "Spent( v );" ) == 5, "apply: exactly the five kinds of send are counted" );
		check( apply.Contains( "case DrnCommsAction.Read: return b.MarkRead( v.Account, text );" ) && apply.Contains( "case DrnCommsAction.Delete: return b.Delete( v.Account, text );" )
			&& apply.Contains( "case DrnCommsAction.ClearRead: return b.ClearRead( v.Account );" ), "apply: read, delete and clear act on the caller's own mail" );
		check( InOrder( Case( "Block or DrnCommsAction.Unblock or DrnCommsAction.Mute or DrnCommsAction.Unmute" ), "b.SetBlocked( v.Account, player, name, on, rules )", "b.SetMuted( v.Account, player, name, on, rules )" ),
			"apply: block and mute change the caller's own lists" );
		check( InOrder( apply, "case DrnCommsAction.BoardRemove:", "\t\t}\n\t\treturn DrnCommsRefusal.Unavailable;\n\t}" ), "apply: an unhandled action is Unavailable" );

		// Other entry points keep the same rules.
		var deliver = Body( host, "internal static DrnCommsRefusal DeliverLetter(", "// ------------------------------------------------------------------ channels" );
		check( InOrder( deliver, "if ( !On || !rules.Letters ) return DrnCommsRefusal.Disabled;", "if ( StaffMuted( sender ) ) return DrnCommsRefusal.StaffMuted;", "b.PostLetter(" ),
			"deliver letter (postcards): off switch and staff mute before saving" );
		var sayFor = Body( host, "internal static DrnCommsRefusal SayFor(", "private DrnCommsRefusal Say(" );
		check( InOrder( sayFor, "host.Gate( sender, DrnCommsAction.Channel, out _ );", "if ( refusal != DrnCommsRefusal.None ) return refusal;", "if ( !rules.Channels ) return DrnCommsRefusal.Disabled;",
			"refusal = host.Say( v, channel, id, body );", "if ( refusal == DrnCommsRefusal.None ) Spent( v );" ), "chat /p and /b: same gate and counting as the menu" );

		// Say: members only, blocked senders hidden.
		var say = Body( host, "private DrnCommsRefusal Say(", "private List<DrnChannelChoice> Choices(" );
		check( InOrder( say, "DrnCommsText.Clean( body, false );", "return DrnCommsRefusal.Empty;", "if ( text.Length > rules.MaxBody ) return DrnCommsRefusal.TooLong;",
			"Choices( v ).FirstOrDefault(", "if ( choice is null ) return DrnCommsRefusal.NoChannel;", "BackendMembers( v.Owner, v.Account, channel, choice.Id, members );",
			"if ( !members.Contains( v.Account ) ) return DrnCommsRefusal.NoChannel;", "foreach ( var member in members.Distinct() )" ),
			"channel: cleaned, length checked, a channel the sender has, the sender a member, then sent to members only" );
		check( InOrder( say, "foreach ( var member in members.Distinct() )", "if ( to != v && book.Blocks( to.Account, v.Account ) ) continue;", "using ( Rpc.FilterInclude( to.Owner ) )",
			"ReceiveLine( to.Owner.Id, json, to != v && book.Mutes( to.Account, v.Account ) );" ), "channel: a member who blocked the sender never gets the line; muted ones get it quietly" );
		check( Body( host, "private void SendHistory(", "// ------------------------------------------------------------------ boards" ).Contains( ".Where( l => !book.Blocks( v.Account, l.From ) )" ),
			"channel history: blocked senders' lines are left out" );
		var sendBoard = Body( host, "private void SendBoard(", "// ------------------------------------------------------------------ range" );
		check( sendBoard.Contains( "Posts = posts.Where( p => p.Author == v.Account || !book.Blocks( v.Account, p.Author ) ).ToList()," )
			&& InOrder( sendBoard, "using ( Rpc.FilterInclude( v.Owner ) )", "ReceiveBoard( v.Owner.Id," ), "board view: blocked authors hidden, sent to the viewer only" );

		// Range.
		check( host.Contains( "DrnMailbox.Find( Scene, id ) is { } box && Within( v.Owner, box.WorldPosition, rules.UseRange );" ), "range: mailbox within UseRange" );
		check( host.Contains( "DrnCommsText.ValidBoardId( board.BoardId )\n\t\t\t&& Within( v.Owner, board.WorldPosition, rules.UseRange ) ? board : null;" ), "range: board within UseRange and with a valid id" );
		check( host.Contains( "Pawn( b ) is { } other && Within( a, other.WorldPosition, rules.UseRange );" ), "range: hand-over within UseRange of a living recipient" );
		check( host.Contains( "Pawn( owner ) is { } pawn && pawn.WorldPosition.Distance( point ) <= range + 48;" ), "range: the sender's own living pawn, small fixed allowance" );
		check( host.Contains( "p.IsValid() && p.Network.Owner == owner && p.Health > 0" ), "range: a dead player has no pawn" );

		// Owner-only pushes.
		check( InOrder( Body( host, "private void Push(", "private DrnCommsState Build(" ), "using ( Rpc.FilterInclude( v.Owner ) )", "ReceiveState( v.Owner.Id, json );" ), "state: sent only to its owner" );
		check( Body( host, "private DrnCommsState Build(", "public static bool Blocks(" ).Contains( "Where( x => x != v && x.Account != v.Account )" ), "state: never lists the owner as someone to write to" );
		check( Count( host, "[Rpc.Broadcast( NetFlags.HostOnly )]" ) == Count( host, "[Rpc.Broadcast" ), "rpcs: every broadcast is host-only" );
		foreach ( var receiver in new[] { "ReceiveState", "ReceiveResult", "ReceiveLine", "ReceiveBoard", "ReceiveNotice" } )
		{
			var body = Body( host, $"private static void {receiver}(", "\n\t}" );
			check( body.Contains( "ForMe( recipient )" ), $"rpcs: {receiver} ignores lines meant for someone else" );
		}
		check( host.Contains( "!Application.IsDedicatedServer && recipient != Guid.Empty && Connection.Local is { } local && local.Id == recipient;" ), "rpcs: ForMe is the local connection only" );
		check( Body( host, "public static bool Blocks(", "internal static void Refresh(" ).Contains( "b.LoadedAccounts.Contains( recipient )" ), "chat blocks: only loaded accounts, never disk" );

		// Backend: staff mute and readiness come from their owners.
		// R-40: proximity, team, whisper, yell, /me, /aside and registered channels all start in one handler.
		var chat = Body( File.ReadAllText( Path.Combine( dir, "GameManager.Chat.Server.cs" ) ).Replace( "\r\n", "\n" ), "void IChatEvent.OnChatMessage(", "\n\t}" );
		const string gateLine = "if ( DrnStaffAdmin.IsStaffMuted( sender ) )";
		check( InOrder( chat, "message.Suppress = true;", gateLine, "return;", "DrnChatChannels.TryMatch(", "if ( team || whisper || yell )" )
			&& chat.Split( gateLine )[0] is var before && !before.Contains( "Rpc." ) && !before.Contains( "Receive" ) && !before.Contains( "Notice(" ),
			"R-40: a staff mute ends the message before any channel or range relays it" );

		var notice = Body( host, "public static int PostEvent(", "// ------------------------------------------------------------------ toasts" );
		check( InOrder( notice, "!On || !rules.Events", "count++;", "if ( count > 0 ) LogEvent( title, body );", "return count;" ) && Count( notice, "LogEvent(" ) == 1,
			"admin log: a city notice is logged once, and only when somebody received it" );

		check( server.Contains( "muted = owner is not null && DrnStaffAdmin.IsStaffMuted( owner );" ), "backend: staff mute from Staff Admin" );
		check( server.Contains( "ready = GameManager.CommsReady( owner ) && RpConfig.Current?.Enabled( \"Communication\" ) != false;" ), "backend: ready needs a loaded player and the module on" );
		var members = Body( server, "static partial void BackendMembers(", "\n\t}" );
		check( members.Contains( "DrnParties.PartyOf( account ) == id" ) && members.Contains( "business.Member( account ) is not null" ), "backend: party and business lines only for their own members" );
	}
}
