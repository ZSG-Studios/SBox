using System.Text;
using System.Text.RegularExpressions;
using DarkRPNext;

// D-62 and R-58: "/p" and "/party" typed in chat reach the sender's party, using DrnParties.MembersOf, and nobody else.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	var files = new Dictionary<string, byte[]>();
	IEnumerable<string> Children( string root, bool directories ) => files.Keys.Where( k => k.StartsWith( root + "/", StringComparison.Ordinal ) )
		.Select( k => k[(root.Length + 1)..] ).Where( rest => directories == rest.Contains( '/' ) )
		.Select( rest => directories ? rest[..rest.IndexOf( '/' )] : rest ).Distinct().ToArray();
	var book = new PartyBook( new PartyStore( r => Children( r, true ).Select( d => $"{r}/{d}" ), d => Children( d, false ),
		p => files.TryGetValue( p, out var b ) ? Encoding.UTF8.GetString( b ) : null,
		( p, b ) => { if ( !files.TryAdd( p, b ) ) throw new IOException( "exists" ); }, p => files.Remove( p ) ) );
	book.Load();
	var policy = PartyPolicy.Parse( "{}" );
	GameManager.Current.PartySettings = policy;
	GameManager.Current.LoadedPartyBook = book;

	const long T = 1_800_000_000;
	Connection Player( int n ) => new() { SteamId = new SteamId { Value = 76561198000000000 + n } };
	Connection a = Player( 1 ), b = Player( 2 ), c = Player( 3 ), d = Player( 4 );
	var host = new DrnCommsHost( Game.ActiveScene );
	DrnCommsHost.Current = host;
	foreach ( var p in new[] { a, b, c, d } ) host.Join( p );
	void Party( Connection leader, Connection member, string name )
	{
		var id = leader.SteamId.Value;
		if ( book.PartyOf( id ) is null ) Check( book.Create( id, "L", name, policy, T ) == DrnPartyRefusal.None, "party created" );
		Check( book.Invite( id, "L", member.SteamId.Value, policy, T ) == DrnPartyRefusal.None
			&& book.Accept( member.SteamId.Value, "M", book.PartyOf( id ).Id, policy, T ) == DrnPartyRefusal.None, "member joined" );
	}
	Party( a, b, "Crew" );
	Party( c, d, "Others" );
	DrnCommsHost.Register();

	// Types a line as the chat host does once its own checks passed, then reports who got what.
	long[] Say( Connection from, string text, bool canRelay = true )
	{
		RealTime.NowDouble += 10;
		DrnCommsHost.Lines.Clear();
		DrnCommsHost.Notices.Clear();
		ChatHost.Proximity.Clear();
		ChatHost.Route( from, text, () => canRelay );
		return DrnCommsHost.Lines.Select( l => l.To ).OrderBy( x => x ).ToArray();
	}
	long[] To( params Connection[] players ) => players.Select( p => p.SteamId.Value ).OrderBy( x => x ).ToArray();
	bool Told( Connection p, string text ) => DrnCommsHost.Notices.SequenceEqual( new[] { (p.SteamId.Value, text) } );

	Check( Say( a, "/p ping one" ).SequenceEqual( To( a, b ) ), "/p reaches the sender and the party member, nobody else" );
	Check( DrnCommsHost.Lines.All( l => l.Json.Contains( "ping one" ) && !l.Json.Contains( "/p" ) && !l.Quiet ), "the line carries the text without the command" );
	Check( ChatHost.Proximity.Count == 0 && DrnCommsHost.Notices.Count == 0, "a party line is never also spoken nearby" );
	Check( Say( b, "/party ping two" ).SequenceEqual( To( a, b ) ), "/party does the same, from a member" );
	Check( Say( c, "/p ping three" ).SequenceEqual( To( c, d ) ), "another party gets only its own line" );
	Check( DrnParties.MembersOf( a.SteamId.Value ).OrderBy( x => x ).SequenceEqual( To( a, b ) ), "recipients are DrnParties.MembersOf" );

	Check( host.ChoicesFor( a ).SequenceEqual( new[] { new DrnChannelChoice( DrnChannel.Party, book.PartyOf( a.SteamId.Value ).Id, "Crew" ) } ), "party chat is a Communication channel, named after the party" );

	Check( Say( a, "/p" ).Length == 0 && Told( a, "Type a message after /p." ) && ChatHost.Proximity.Count == 0, "a bare /p asks for a message" );
	Check( Say( a, "hello all" ).Length == 0 && ChatHost.Proximity.Count == 1, "ordinary chat is left to the chat host" );
	Check( Say( a, "/p muted", canRelay: false ).Length == 0 && ChatHost.Proximity.Count == 0, "a timed-out sender reaches nobody" );
	DrnCommsHost.Muted.Add( a.Id );
	Check( Say( a, "/p muted" ).Length == 0 && DrnCommsHost.Notices.Count == 1 && ChatHost.Proximity.Count == 0, "a staff-muted sender is refused and told" );
	DrnCommsHost.Muted.Clear();

	Check( Say( a, "/p first" ).Length == 2, "sends again" );
	RealTime.NowDouble -= 9;    // 1 s after the last line: inside the default send interval
	Check( Say( a, "/p too soon" ).Length == 0 && DrnCommsHost.Notices.Count == 1, "the Messages page send limit applies to /p" );

	Check( host.Mail.SetBlocked( b.SteamId.Value, a.SteamId.Value, "A", true, DrnCommsRules.Defaults ) == DrnCommsRefusal.None
		&& Say( a, "/p blocked" ).SequenceEqual( To( a ) ), "a member who blocked the sender gets nothing" );
	host.Mail.SetBlocked( b.SteamId.Value, a.SteamId.Value, "A", false, DrnCommsRules.Defaults );
	host.Quit( b );
	Check( Say( a, "/p offline" ).SequenceEqual( To( a ) ), "an offline member is skipped" );
	host.Join( b );

	Check( book.Leave( b.SteamId.Value ) == DrnPartyRefusal.None && Say( a, "/p after" ).SequenceEqual( To( a ) ), "a player who left gets nothing" );
	Check( Say( b, "/p still here" ).Length == 0 && Told( b, "You're not in a party." ) && ChatHost.Proximity.Count == 0, "no party: told so, nothing is said" );
	GameManager.Current.PartySettings = PartyPolicy.Parse( "{\"Enabled\":false}" );
	Check( Say( c, "/p off" ).Length == 0 && Told( c, "You're not in a party." ), "Parties off: nothing is relayed" );

	// R-62, business chat: only the business's own staff. a and b are on the payroll; c and d are outsiders.
	var shop = new Business { Id = "biz1", Name = "Shop", Members = { new( a.SteamId.Value ), new( b.SteamId.Value ) } };
	Businesses.All.Add( shop );
	Check( Say( a, "/biz stock is in" ).SequenceEqual( To( a, b ) ) && ChatHost.Proximity.Count == 0, "/biz reaches the staff, nobody else" );
	Check( Say( b, "/b on my way" ).SequenceEqual( To( a, b ) ), "/b does the same" );
	Check( Say( c, "/biz let me in" ).Length == 0 && Told( c, "You don't work for a business." ) && ChatHost.Proximity.Count == 0, "an outsider's /biz reaches nobody, not even nearby chat" );
	shop.Members.RemoveAt( 1 );
	Check( Say( a, "/biz after" ).SequenceEqual( To( a ) ), "someone taken off the payroll gets nothing" );
	Check( Say( b, "/biz still here" ).Length == 0, "and can no longer send" );
	Businesses.All.Clear();

	// R-58, the stopgap is gone: nothing but Communication delivers party chat. Read over all the game's code.
	var rp = System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttributes( typeof( System.Reflection.AssemblyMetadataAttribute ), false )
		.Cast<System.Reflection.AssemblyMetadataAttribute>().Single( x => x.Key == "Rp" ).Value;
	var sources = Directory.EnumerateFiles( rp, "*.*", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
		.ToDictionary( f => Path.GetRelativePath( rp, f ).Replace( '\\', '/' ), File.ReadAllText );
	Check( sources.Count > 300, "the game's sources were read" );
	string[] Having( string pattern ) => sources.Where( s => Regex.IsMatch( s.Value, pattern ) ).Select( s => Path.GetFileName( s.Key ) ).OrderBy( x => x, StringComparer.Ordinal ).ToArray();
	void Only( string pattern, string what, params string[] expected ) =>
		Check( Having( pattern ).SequenceEqual( expected ), $"{what}: {string.Join( ", ", Having( pattern ) )}" );
	Only( @"DrnChatChannels\s*\.\s*TryRegister", "only Communication registers chat commands", "DrnCommsHost.Server.cs" );
	Only( @"DrnParties\s*\.\s*MembersOf", "only Communication asks who is in a party to talk to them", "DrnCommsHost.Server.cs" );
	Only( @"class\s+\w+[^{;]*\bIChatEvent\b", "chat events go to the chat host, the chat box and the log only", "DrnAdminLog.Server.cs", "DrnChatFeed.cs", "GameManager.Chat.Server.cs" );
	Check( !Regex.IsMatch( sources["Client/Interface/HUD/DrnChatFeed.cs"], @"Rpc|\b(Send|Say|AddText)\s*\(|message\.(Suppress|Message|RecipientFilter)\s*=(?!=)" ), "the chat box only listens" );
	var log = sources["Modules/Logging/Server/DrnAdminLog.Server.cs"];
	var heard = log[log.IndexOf( "void IChatEvent.OnChatMessage", StringComparison.Ordinal )..];
	heard = heard[..heard.IndexOf( "\n\t}", StringComparison.Ordinal )];
	Check( heard.Contains( "Write(" ) && !Regex.IsMatch( heard, @"Rpc|Receive|AddText|\b(Send|Say)\s*\(" ), "the log only writes chat down" );
	var parties = sources.Where( s => s.Key.StartsWith( "Modules/Parties/" ) || s.Key.Contains( "/Pages/Party/" ) ).ToArray();
	Check( parties.Length > 3 && parties.All( s => !Regex.IsMatch( s.Value, "DrnChatChannels|IChatEvent|ChatSay|ReceiveLine|Chat\\.(Say|AddText)" ) ),
		"Parties itself has no chat path" );
	Check( Log.Warnings.Count == 0, "no warnings: " + string.Join( "; ", Log.Warnings ) );
	Console.WriteLine( $"PartyChat: {passed} checks passed" );
} );
