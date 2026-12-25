var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

// ---- P-40: quote, walk away (or put a wall in between), confirm: no debit ----
(GameManager, Connection, Guid) Quoted()
{
	var m = new GameManager();
	var buyer = new Connection();
	return (m, buyer, m.Quote( buyer ));
}
var (m, buyer, code) = Quoted();
m.Confirm( buyer, code );
Check( m.Accounts.Debits == 1 && m.Answer == (true, DarkRPNext.DrnStoreRefusal.None), "confirming at the counter buys once" );
(m, buyer, code) = Quoted();
m.Pawn.WorldPosition = new Vector3( 2000, 0, 0 );
m.Confirm( buyer, code );
Check( m.Accounts.Debits == 0 && m.Answer == (false, DarkRPNext.DrnStoreRefusal.TooFar), "confirming after walking away is refused as too far, with no debit" );
m.Pawn.WorldPosition = default;
m.Confirm( buyer, code );
Check( m.Accounts.Debits == 0 && m.Answer.Item1 == false, "walking back does not revive that code" );
(m, buyer, code) = Quoted();
m.Scene.Trace.Wall = true;
m.Confirm( buyer, code );
Check( m.Accounts.Debits == 0 && m.Answer == (false, DarkRPNext.DrnStoreRefusal.TooFar), "a wall between buyer and counter refuses, with no debit" );

// ---- R-40: the staff mute stands in front of every chat route ----
var chat = new GameManager();
var talker = new Connection();
chat.Join( talker );
void Say( string text ) => chat.OnChat( new ChatMessageEvent { Sender = talker, Message = text } );
Say( "hello" ); Say( "/p plan" );
Check( chat.Relayed == 1 && DrnChatChannels.Calls == 1 && DrnCommsHost.Notices.Count == 0, "unmuted: chat goes on and the party channel is called" );
DrnStaffAdmin.Muted.Add( talker );
var lines = new[] { "hello", "/p plan", "/team go", "/yell hey", "/whisper psst", "/aside psst", "/me waves", "/do door", "/emote wave" };
foreach ( var line in lines )
{
	var message = new ChatMessageEvent { Sender = talker, Message = line };
	chat.OnChat( message );
	if ( !message.Suppress ) Check( false, $"muted {line} is not suppressed" );
}
Check( chat.Relayed == 1 && DrnChatChannels.Calls == 1 && DrnCommsHost.Notices.Count == lines.Length, "muted: nothing is relayed and each line is answered" );
DrnStaffAdmin.Muted.Clear();
Say( "back" );
Check( chat.Relayed == 2, "after the mute is lifted chat goes on" );

// ---- R-40: the Scoreboard's buttons call the staff sanction service ----
var board = new DrnScoreboard();
var target = new Connection();
var row = board.Show( target, "Tess" );
DrnStaffAdminAccess.Capabilities.Clear();
foreach ( var kind in Enum.GetValues<DrnSanctionKind>() ) board.Press( row, kind );
Check( DrnStaffSanctionDialog.Opened.Count == 0, "without the capability no button opens anything" );
foreach ( var kind in Enum.GetValues<DrnSanctionKind>() )
{
	DrnStaffAdminAccess.Capabilities.Clear();
	DrnStaffAdminAccess.Capabilities.Add( DrnStaffCapability.ForSanction( kind ) );
	DrnStaffSanctionDialog.Opened.Clear();
	foreach ( var other in Enum.GetValues<DrnSanctionKind>() ) board.Press( row, other );
	Check( DrnStaffSanctionDialog.Opened.Count == 1 && DrnStaffSanctionDialog.Opened[0] == (target.Id.ToString(), "Tess", kind), $"{kind}: opens the sanction for that player, and only that kind" );
}
DrnStaffSanctionDialog.Opened.Clear();
board.Press( row with { Self = true }, DrnSanctionKind.Ban );
target.Live = false;
board.Press( row, DrnSanctionKind.Ban );
Check( DrnStaffSanctionDialog.Opened.Count == 0, "never on yourself or on a player who has left" );

var sources = Path.Combine( AppContext.BaseDirectory, "sources" );
var razor = File.ReadAllText( Path.Combine( sources, "DrnScoreboard.razor" ) );
var menu = File.ReadAllText( Path.Combine( sources, "DrnScoreboard.razor.cs" ) );
foreach ( var (label, kind) in new[] { ("Warn", "Warn"), ("Staff mute", "Mute"), ("Kick", "Kick"), ("Ban", "Ban") } )
{
	Check( razor.Split( '\n' ).Any( l => l.Contains( $"Text=\"{label}\"" ) && l.Contains( $"Sanction( pick, DrnSanctionKind.{kind} )" ) ), $"card button {label} calls it" );
	Check( menu.Split( '\n' ).Any( l => l.Contains( $"menu.AddItem( \"{label}\"" ) && l.Contains( $"Sanction( row, DrnSanctionKind.{kind} )" ) ), $"row menu {label} calls it" );
}

Console.WriteLine( failures == 0 ? "LeftoverGates passed" : $"LeftoverGates: {failures} failed" );
return failures;
