#if !SERVER
using System.Text.Json;

namespace DarkRPNext;

// Editor dev session stand-in (see DrnDevSession). Inert unless DrnDevSession.Active. The editor host is the only
// player and always ready; mail and boards live in memory only and are never written. rp_dev_comms seeds screen
// checks: sample mail, letters waiting, a channel, a board and a mailbox in front of the player.
public sealed partial class DrnCommsHost
{
	private static readonly Dictionary<string, string> devFiles = new( StringComparer.Ordinal );
	private static bool devParty = true;
	internal const long DevMate = 1000000000000021, DevNeighbour = 1000000000000022;

	private static void DevCommsAction( byte action, long player, int value, string text, string subject, string body, Guid target, Guid request )
	{
		if ( !DrnDevSession.Active ) return;
		HandleAction( action, player, value, text, subject, body, target, request );
	}

	static partial void BackendStart( DrnCommsHost host )
	{
		if ( DrnDevSession.Active ) Log.Info( "[drn.comms] dev session: mail in memory only. rp_dev_comms help" );
	}

	static partial void BackendReady( Connection owner, ref bool ready ) =>
		ready = DrnDevSession.Active && owner is not null && ReferenceEquals( owner, Connection.Local );

	static partial void StandInAccount( Connection owner, ref long account )
	{
		if ( account <= 0 && DrnDevSession.Active ) account = 1000000000000009;
	}

	static partial void BackendStore( ref Func<string, string> read, ref Action<string, string> write )
	{
		if ( !DrnDevSession.Active ) return;
		read = path => devFiles.GetValueOrDefault( path );
		write = ( path, json ) => devFiles[path] = json;
	}

	static partial void BackendMap( ref string map ) => map = "dev";
	private static bool devStaffMuted;
	static partial void BackendStaffMuted( Connection owner, ref bool muted ) => muted = DrnDevSession.Active && devStaffMuted;

	static partial void BackendChannels( Connection owner, long account, List<DrnChannelChoice> choices )
	{
		if ( !DrnDevSession.Active ) return;
		if ( devParty ) choices.Add( new DrnChannelChoice( DrnChannel.Party, "dev-crew", "Dev Crew" ) );
		choices.Add( new DrnChannelChoice( DrnChannel.Business, "dev-diner", "Harbour Diner" ) );
		choices.Add( new DrnChannelChoice( DrnChannel.Job, "drn.citizen", "Job" ) );
	}

	static partial void BackendMembers( Connection owner, long account, DrnChannel channel, string id, List<long> members )
	{
		if ( DrnDevSession.Active ) members.AddRange( new[] { account, DevMate } );
	}

	[ConCmd( "rp_dev_comms", Help = "Dev session: seed | letters | event | channel | board | mailbox | party on|off | empty | status" )]
	internal static void DevCommand( string action = "help", string a = "" )
	{
		if ( !DrnDevSession.Active || Current is not { } host || Connection.Local is not { } local || !host.visitors.TryGetValue( local.Id, out var me ) || host.Book is not { } b )
		{
			Log.Info( "rp_dev_comms works only in the editor dev session (rp_dev_session 1), after spawning." );
			return;
		}
		var unix = Unix;
		switch ( action )
		{
			case "seed":
				// Incoming mail from stand-ins: written straight into the store, as a real sender's would be.
				DevIncoming( b, me, DevMate, "Test Mate", DrnMailKind.Message, "", "Meet at the diner at nine?", unix - 600, true );
				DevIncoming( b, me, DevNeighbour, "Night Neighbour", DrnMailKind.Message, "", "Your car alarm keeps going off. Could you check it?", unix - 120, false );
				b.SendMessage( me.Account, me.Name, DevMate, "Test Mate", "On my way.", rules, unix, host.NewId );
				DevIncoming( b, me, DevNeighbour, "Night Neighbour", DrnMailKind.Letter, "Welcome to the street", "Glad to have you here. Knock any time.\n\n— Number 12", unix - 3600, true );
				b.PostEvent( me.Account, "campaign", "Harbour festival tonight", "Food stalls and music on the quay from 8 pm.", rules, unix, host.NewId );
				Log.Info( "[drn.comms] seeded: 3 messages, 1 letter, 1 event" );
				break;
			case "letters":
				DevIncoming( b, me, DevNeighbour, "Night Neighbour", DrnMailKind.Letter, "Spare key", "I left your spare key with the diner.", unix, false );
				Log.Info( "[drn.comms] a letter is waiting at a mailbox" );
				break;
			case "event":
				PostEvent( "campaign", string.IsNullOrEmpty( a ) ? "Election results at City Hall" : a, "The Mayor speaks at 6 pm." );
				break;
			case "channel":
				foreach ( var (channel, id, who, text) in new[] { (DrnChannel.Party, "dev-crew", "Test Mate", "Anyone near the bank?"), (DrnChannel.Business, "dev-diner", "Test Cook", "Out of buns, restocking."), (DrnChannel.Job, "drn.citizen", "Test Mate", "Bus is late again.") } )
					DrnComms.ReceiveLine( new DrnChannelLine( channel, id, DevMate, who, text, unix ), false );
				break;
			case "board":
				DevObject( host, me, false );
				b.Pin( "dev-board", DevMate, "Test Mate", "Lost cat", "Grey, answers to Pixel. Last seen by the docks.", rules, unix, host.NewId );
				b.Pin( "dev-board", DevNeighbour, "Night Neighbour", "Room to rent", "Quiet flat above the diner. Ask inside.", rules, unix, host.NewId );
				break;
			case "mailbox":
				DevObject( host, me, true );
				break;
			case "off" or "on":
				Apply( action == "on" ? DrnCommsRules.Defaults : new DrnCommsRules { Enabled = false }, $"dev: {action}", out _ );
				break;
			case "voice":
				if ( int.TryParse( a, out var range ) && (range == 0 || range is >= 200 and <= 20_000) ) rules.VoiceRange = range;
				Log.Info( $"[drn.comms] dev: voice range {(rules.VoiceRange == 0 ? "map-wide (Sandbox)" : rules.VoiceRange.ToString())}; hearing {DrnCommsVoice.Range}" );
				break;
			case "staffmute":
				devStaffMuted = a != "off";
				Log.Info( $"[drn.comms] dev: staff mute {(devStaffMuted ? "on" : "off")}" );
				break;
			case "party":
				devParty = a != "off";
				host.Push( me );
				break;
			case "empty":
				devFiles.Clear();
				host.book = null;
				me.LastState = null;
				host.Push( me );
				break;
			case "status":
				Log.Info( $"[drn.comms] dev: {b.Visible( me.Account ).Count()} entries, {b.LettersWaiting( me.Account, unix )} letters waiting, party {(devParty ? "on" : "off")}" );
				break;
			default:
				Log.Info( "rp_dev_comms seed | letters | event [title] | channel | board | mailbox | party on|off | staffmute on|off | voice [0 or 200-20000] | empty | status" );
				break;
		}
		me.LastState = null;
		host.Push( me );
	}

	private static void DevIncoming( CommsBook b, Visitor me, long from, string name, DrnMailKind kind, string subject, string body, long unix, bool read )
	{
		var record = b.Account( me.Account ).Copy();
		record.Mail.Add( new DrnMailEntry
		{
			Id = Current.NewId(), Kind = kind, Other = from, OtherName = name, Subject = subject, Body = body, Unix = unix, Read = read,
			DeliverAt = unix, Collected = kind != DrnMailKind.Letter || read,
		} );
		devFiles[CommsStore.AccountPath( me.Account )] = JsonSerializer.Serialize( record );
		b.Release( me.Account );
	}

	// A mailbox or board two metres in front of the player, like a configured site.
	private static void DevObject( DrnCommsHost host, Visitor me, bool mailbox )
	{
		if ( host.Pawn( me.Owner ) is not { } pawn ) return;
		var at = pawn.WorldPosition + pawn.WorldRotation.Forward.WithZ( 0 ).Normal * 100;
		host.Spawn( new DrnCommsSite
		{
			Id = "dev-board", Label = mailbox ? "Harbour Street mailbox" : "Harbour Street board",
			Position = new double[] { at.x, at.y, at.z }, Yaw = pawn.WorldRotation.Yaw() + 180,
		}, mailbox );
		Log.Info( $"[drn.comms] dev {(mailbox ? "mailbox" : "board")} placed in front of you" );
	}
}
#endif
