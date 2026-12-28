namespace DarkRPNext;

/// <summary>
/// Communication, host side: private messages, letters, channels, bulletin boards, event messages and the "just spoke"
/// indicator. One system per scene. Its logic runs only on the host of a real game: the dedicated server, or the
/// editor host in the dev session (<see cref="Active"/>). Clients send requests through <see cref="Act"/> and receive
/// an owner-only state (<see cref="DrnComms"/>). The actor is always Rpc.Caller; every request is rate-limited, every
/// send has its own spacing and per-minute cap, and every object request checks range on the host. Storage, profiles,
/// parties, businesses and jobs are reached through backend hooks: DrnCommsHost.Server.cs (dedicated) and
/// DrnCommsHost.Dev.cs (editor dev session). See Docs/Communication.md.
/// </summary>
public sealed partial class DrnCommsHost : GameObjectSystem<DrnCommsHost>
{
	private static DrnCommsRules rules = DrnCommsRules.Defaults;

	public static DrnCommsRules Rules => rules;
	internal static string RulesSource { get; set; } = "defaults";

	public static bool Active => Networking.IsHost && (Application.IsDedicatedServer || DrnDevSession.Active);

	private sealed class Visitor
	{
		internal Connection Owner;
		internal long Account;
		internal string Name = "";
		internal double NextRequest, NextSend;
		internal readonly Queue<double> Sends = new();
		internal string LastState;
		internal int LastWaiting;
		internal bool HistorySent;
		/// <summary>The board this player has open, so its changes reach them.</summary>
		internal Guid OpenBoard;
	}

	private readonly Dictionary<Guid, Visitor> visitors = new();
	private readonly Dictionary<string, List<DrnChannelLine>> history = new( StringComparer.Ordinal );
	private readonly List<GameObject> spawned = new();
	private string spawnedFor;
	private CommsBook book;
	private double nextTick = double.NegativeInfinity, nextMinute;
	private bool started;
	private int idCounter;

	public DrnCommsHost( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 21, Tick, "DarkRP communication" );
	}

	/// <summary>Host: publish validated rules. Invalid rules are refused and the current ones stay.</summary>
	internal static bool Apply( DrnCommsRules next, string source, out string error )
	{
		error = next is null ? "No rules." : next.Validate();
		if ( error is not null ) return false;
		rules = next;
		RulesSource = source;
		if ( Current is { } host )
		{
			foreach ( var v in host.visitors.Values ) v.LastState = null;
			host.spawnedFor = null;
		}
		return true;
	}

	private static bool On => rules.Enabled;
	private bool LiveScene => Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor && ReferenceEquals( Scene, Game.ActiveScene );
	private static long Unix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	internal CommsBook Book
	{
		get
		{
			if ( book is not null ) return book;
			Func<string, string> read = null;
			Action<string, string> write = null;
			BackendStore( ref read, ref write );
			if ( read is null || write is null ) return null;
			book = new CommsBook( new CommsStore( read, write ) );
			book.Changed += accounts => { foreach ( var a in accounts ) if ( VisitorOf( a ) is { } v ) Push( v ); };
			book.BoardChanged += BoardChanged;
			return book;
		}
	}

	private string NewId() => $"{Unix:x}{++idCounter:x}{Random.Shared.Next( 0x10000 ):x4}";

	/// <summary>Host: this player's client started over, so tell it again what it was last told.</summary>
	internal void Forget( Guid connection )
	{
		voiceSent.Remove( connection );
		if ( !visitors.TryGetValue( connection, out var visitor ) ) return;
		visitor.LastState = null;
		Push( visitor );
	}

	// ------------------------------------------------------------------ frame

	private void Tick()
	{
		if ( !Active || !LiveScene ) return;
		var now = RealTime.NowDouble;
		if ( now < nextTick ) return;
		nextTick = now + 0.5;
		if ( !started )
		{
			started = true;
			BackendStart( this );
		}
		try
		{
			SendVoiceRange();
			Roster();
			ReconcileSites();
			var unix = Unix;
			if ( Book is { } b )
			{
				foreach ( var v in visitors.Values )
				{
					var waiting = b.LettersWaiting( v.Account, unix );
					if ( waiting > v.LastWaiting )
						Notice( v.Owner, "markunread_mailbox", waiting == 1 ? "A letter is waiting for you at a mailbox." : $"{waiting} letters are waiting for you at a mailbox.", 0 );
					if ( waiting != v.LastWaiting ) { v.LastWaiting = waiting; Push( v ); }
				}
				if ( now >= nextMinute )
				{
					nextMinute = now + 60;
					b.ExpireBoards( unix );
				}
			}
		}
		catch ( Exception e ) { Log.Warning( $"[drn.comms] update skipped: {e.Message}" ); }
	}

	private void Roster()
	{
		var changed = false;
		foreach ( var connection in Connection.All )
		{
			if ( visitors.ContainsKey( connection.Id ) || !Ready( connection ) ) continue;
			var account = AccountOf( connection );
			if ( account <= 0 ) continue;
			var v = new Visitor { Owner = connection, Account = account, Name = PlayerName( connection ) };
			visitors[connection.Id] = v;
			changed = true;
			v.LastWaiting = Book?.LettersWaiting( account, Unix ) ?? 0;
			Push( v );
			if ( v.LastWaiting > 0 ) Notice( connection, "markunread_mailbox", "You have letters waiting at a mailbox.", 0 );
		}
		foreach ( var gone in visitors.Values.Where( v => !Connection.All.Contains( v.Owner ) || !Ready( v.Owner ) ).ToArray() )
		{
			visitors.Remove( gone.Owner.Id );
			changed = true;
			if ( !visitors.Values.Any( x => x.Account == gone.Account ) ) book?.Release( gone.Account );
		}
		// The online list in every state changed.
		if ( changed ) foreach ( var v in visitors.Values ) Push( v );
	}

	// ------------------------------------------------------------------ proximity voice range (DrnCommsVoice)

	private readonly HashSet<Guid> voiceSent = new();
	private int voiceSentRange = -1;

	// Every connection gets the range once, and again when it changes; 0 keeps Sandbox's own map-wide voice.
	private void SendVoiceRange()
	{
		var range = On ? rules.VoiceRange : 0;
		if ( range != voiceSentRange ) { voiceSent.Clear(); voiceSentRange = range; }
		voiceSent.RemoveWhere( id => Connection.Find( id ) is null );
		var fresh = Connection.All.Where( c => c is not null && voiceSent.Add( c.Id ) ).ToArray();
		if ( fresh.Length == 0 ) return;
		using ( Rpc.FilterInclude( fresh ) )
			ReceiveVoiceRange( range );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveVoiceRange( int range ) => DrnCommsVoice.Receive( range );

	public override void Dispose()
	{
		foreach ( var go in spawned ) if ( go.IsValid() ) go.Destroy();
		spawned.Clear();
		if ( started ) BackendStop( this );
		base.Dispose();
	}

	// ------------------------------------------------------------------ sites (mailboxes and boards from config)

	private void ReconcileSites()
	{
		var map = "";
		BackendMap( ref map );
		var key = $"{RulesSource}|{map}|{rules.Sites.Count}";
		var lost = spawned.RemoveAll( x => !x.IsValid() ) > 0;
		if ( key == spawnedFor && !lost ) return;
		foreach ( var go in spawned ) go.Destroy();
		spawned.Clear();
		spawnedFor = key;
		if ( !On ) return;
		var count = 0;
		var lists = rules.Sites.Where( l => l.Map == "*" || string.Equals( l.Map, map, StringComparison.OrdinalIgnoreCase ) ).ToList();
		// The map's built-in places, unless the file names a list for this map.
		if ( !rules.Sites.Any( l => string.Equals( l.Map, map, StringComparison.OrdinalIgnoreCase ) ) && DrnCommsBuiltInSites.For( map ) is { } builtIn )
			lists.Add( builtIn );
		foreach ( var list in lists )
		{
			if ( rules.Letters )
				foreach ( var site in list.Mailboxes ?? new() ) { Spawn( site, true ); count++; }
			if ( rules.Boards )
				foreach ( var site in list.Boards ?? new() ) { Spawn( site, false ); count++; }
		}
		if ( count > 0 ) Log.Info( $"[drn.comms] {count} mailboxes and bulletin boards placed" );
	}

	private void Spawn( DrnCommsSite site, bool mailbox )
	{
		var go = Scene.CreateObject( false );
		go.Name = mailbox ? "drn_mailbox" : $"drn_board_{site.Id}";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldPosition = new Vector3( (float)site.Position[0], (float)site.Position[1], (float)site.Position[2] );
		go.WorldRotation = Rotation.FromYaw( (float)site.Yaw );
		var path = string.IsNullOrWhiteSpace( site.Model ) ? mailbox ? DrnMailbox.DefaultModel : DrnBulletinBoard.DefaultModel : site.Model;
		var model = Model.Load( path );
		if ( model is null || model.IsError ) model = Model.Load( "models/dev/box.vmdl" );
		go.Components.Create<ModelRenderer>().Model = model;
		go.Components.Create<ModelCollider>().Model = model;
		if ( mailbox )
		{
			var box = go.Components.Create<DrnMailbox>();
			box.Label = site.Label;
			box.Spawned = true;
		}
		else
		{
			var board = go.Components.Create<DrnBulletinBoard>();
			board.BoardId = site.Id;
			board.Label = site.Label;
			board.Spawned = true;
		}
		go.Enabled = true;
		go.NetworkSpawn();
		spawned.Add( go );
		if ( !mailbox ) RefreshBoard( go.Components.Get<DrnBulletinBoard>() );
	}

	// ------------------------------------------------------------------ requests

	/// <summary>Every client request. The host resolves the actor from Rpc.Caller and checks everything itself.</summary>
	[Rpc.Host]
	internal static void Act( byte action, long player, int value, string text, string subject, string body, Guid target, Guid request )
	{
#if SERVER
		HandleAction( action, player, value, text, subject, body, target, request );
#else
		DevCommsAction( action, player, value, text, subject, body, target, request );
#endif
	}

	// Activity log (Docs/Logging.md); compile away outside the server build.
	static partial void LogComms( Connection caller, DrnCommsAction kind, long player, int value, string text, string subject, string body, DrnCommsRefusal refusal );
	static partial void LogLetter( Connection sender, long to, string subject, string body, DrnCommsRefusal refusal );
	static partial void LogEvent( string title, string body );
	private static void HandleAction( byte action, long player, int value, string text, string subject, string body, Guid target, Guid request )
	{
		if ( Current is not { } host || !Active || !host.LiveScene ) return;
		var caller = Rpc.Caller;
		if ( caller is null || !Enum.IsDefined( typeof( DrnCommsAction ), action ) ) return;
		var kind = (DrnCommsAction)action;
		var refusal = host.Gate( caller, kind, out var visitor );
		if ( refusal == DrnCommsRefusal.None )
		{
			try { refusal = host.Apply( visitor, kind, player, value, text ?? "", subject ?? "", body ?? "", target ); }
			catch ( Exception e )
			{
				Log.Warning( $"[drn.comms] {kind} failed: {e.Message}" );
				refusal = DrnCommsRefusal.Unavailable;
			}
		}
		LogComms( caller, kind, player, value, text, subject, body, refusal );
		if ( request != Guid.Empty && Connection.All.Contains( caller ) )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveResult( caller.Id, request, action, (byte)refusal );
	}

	private DrnCommsRefusal Gate( Connection caller, DrnCommsAction action, out Visitor visitor )
	{
		visitor = null;
		if ( !visitors.TryGetValue( caller.Id, out var v ) || !ReferenceEquals( v.Owner, caller ) || !Ready( caller ) ) return DrnCommsRefusal.Unavailable;
		var now = RealTime.NowDouble;
		if ( now < v.NextRequest ) return DrnCommsRefusal.Busy;
		v.NextRequest = now + rules.RequestIntervalMs / 1000.0;
		visitor = v;
		if ( action == DrnCommsAction.State ) return DrnCommsRefusal.None;
		if ( !On ) return DrnCommsRefusal.Disabled;
		if ( Book is null ) return DrnCommsRefusal.Unavailable;
		if ( action is DrnCommsAction.Send or DrnCommsAction.Channel or DrnCommsAction.LetterPost or DrnCommsAction.LetterHand or DrnCommsAction.BoardPost )
		{
			if ( StaffMuted( caller ) ) return DrnCommsRefusal.StaffMuted;
			if ( now < v.NextSend ) return DrnCommsRefusal.Busy;
			while ( v.Sends.Count > 0 && now - v.Sends.Peek() > 60 ) v.Sends.Dequeue();
			if ( v.Sends.Count >= rules.SendsPerMinute ) return DrnCommsRefusal.Busy;
		}
		return DrnCommsRefusal.None;
	}

	// Count a send only once it went through, so refusals never use up the player's allowance.
	private static void Spent( Visitor v )
	{
		var now = RealTime.NowDouble;
		v.NextSend = now + rules.SendIntervalMs / 1000.0;
		v.Sends.Enqueue( now );
	}

	private DrnCommsRefusal Apply( Visitor v, DrnCommsAction action, long player, int value, string text, string subject, string body, Guid target )
	{
		var b = Book;
		var unix = Unix;
		DrnCommsRefusal result;
		switch ( action )
		{
			case DrnCommsAction.State:
				v.LastState = null;
				v.HistorySent = false;
				Push( v );
				return DrnCommsRefusal.None;

			case DrnCommsAction.Send:
			{
				if ( !rules.Messages ) return DrnCommsRefusal.Disabled;
				if ( player == v.Account ) return DrnCommsRefusal.Self;
				if ( VisitorOf( player ) is not { } to ) return DrnCommsRefusal.PlayerOffline;
				result = b.SendMessage( v.Account, v.Name, to.Account, to.Name, body, rules, unix, NewId );
				if ( result != DrnCommsRefusal.None ) return result;
				Spent( v );
				if ( !b.Mutes( to.Account, v.Account ) ) Notice( to.Owner, "mail", $"Message from {v.Name}", 0 );
				return result;
			}

			case DrnCommsAction.LetterPost:
			{
				if ( !rules.Letters ) return DrnCommsRefusal.Disabled;
				if ( !NearMailbox( v, target ) ) return DrnCommsRefusal.NotNear;
				var name = VisitorOf( player )?.Name ?? b.KnownName( v.Account, player );
				if ( player <= 0 || name is null ) return DrnCommsRefusal.Unknown;
				result = b.PostLetter( v.Account, v.Name, player, name, subject, body, false, rules, unix, NewId );
				if ( result == DrnCommsRefusal.None ) Spent( v );
				return result;
			}

			case DrnCommsAction.LetterHand:
			{
				if ( !rules.Letters ) return DrnCommsRefusal.Disabled;
				if ( VisitorOf( player ) is not { } to ) return DrnCommsRefusal.PlayerOffline;
				if ( to == v ) return DrnCommsRefusal.Self;
				if ( !Near( v.Owner, to.Owner ) ) return DrnCommsRefusal.NotNear;
				result = b.PostLetter( v.Account, v.Name, to.Account, to.Name, subject, body, true, rules, unix, NewId );
				if ( result != DrnCommsRefusal.None ) return result;
				Spent( v );
				Notice( to.Owner, "drafts", $"{v.Name} handed you a letter.", 0 );
				return result;
			}

			case DrnCommsAction.LetterCollect:
			{
				if ( !rules.Letters ) return DrnCommsRefusal.Disabled;
				if ( !NearMailbox( v, target ) ) return DrnCommsRefusal.NotNear;
				var collected = b.Collect( v.Account, unix );
				v.LastWaiting = b.LettersWaiting( v.Account, unix );
				if ( collected > 0 ) Notice( v.Owner, "drafts", collected == 1 ? "You collected a letter." : $"You collected {collected} letters.", 2 );
				return DrnCommsRefusal.None;
			}

			case DrnCommsAction.Read: return b.MarkRead( v.Account, text );
			case DrnCommsAction.Delete: return b.Delete( v.Account, text );
			case DrnCommsAction.ClearRead: return b.ClearRead( v.Account );

			case DrnCommsAction.Block or DrnCommsAction.Unblock or DrnCommsAction.Mute or DrnCommsAction.Unmute:
			{
				var on = action is DrnCommsAction.Block or DrnCommsAction.Mute;
				var name = VisitorOf( player )?.Name ?? b.KnownName( v.Account, player );
				return action is DrnCommsAction.Block or DrnCommsAction.Unblock
					? b.SetBlocked( v.Account, player, name, on, rules )
					: b.SetMuted( v.Account, player, name, on, rules );
			}

			case DrnCommsAction.Channel:
			{
				if ( !rules.Channels ) return DrnCommsRefusal.Disabled;
				if ( !Enum.IsDefined( typeof( DrnChannel ), (byte)Math.Clamp( value, 0, 255 ) ) ) return DrnCommsRefusal.NoChannel;
				result = Say( v, (DrnChannel)value, text, body );
				if ( result == DrnCommsRefusal.None ) Spent( v );
				return result;
			}

			case DrnCommsAction.BoardOpen:
			{
				if ( !rules.Boards ) return DrnCommsRefusal.Disabled;
				if ( BoardNear( v, target ) is not { } board ) return DrnCommsRefusal.NotNear;
				v.OpenBoard = board.ObjectId;
				SendBoard( v, board );
				return DrnCommsRefusal.None;
			}

			case DrnCommsAction.BoardPost:
			{
				if ( !rules.Boards ) return DrnCommsRefusal.Disabled;
				if ( BoardNear( v, target ) is not { } board ) return DrnCommsRefusal.NotNear;
				result = b.Pin( board.BoardId, v.Account, v.Name, subject, body, rules, unix, NewId );
				if ( result == DrnCommsRefusal.None ) Spent( v );
				return result;
			}

			case DrnCommsAction.BoardRemove:
			{
				if ( !rules.Boards ) return DrnCommsRefusal.Disabled;
				if ( BoardNear( v, target ) is not { } board ) return DrnCommsRefusal.NotNear;
				return b.Unpin( board.BoardId, text, v.Account, Staff( v.Owner ), unix );
			}
		}
		return DrnCommsRefusal.Unavailable;
	}

	/// <summary>
	/// Host: save a letter from <paramref name="sender"/> straight into <paramref name="to"/>'s Letters (collected, no
	/// mailbox or range), for features that already checked the send themselves (old postcards). Blocks still apply.
	/// </summary>
	internal static DrnCommsRefusal DeliverLetter( Connection sender, long to, string subject, string body )
	{
		if ( Current is not { } host || !Active || sender is null || !host.visitors.TryGetValue( sender.Id, out var v ) ) return DrnCommsRefusal.Unavailable;
		if ( !On || !rules.Letters ) return DrnCommsRefusal.Disabled;
		if ( StaffMuted( sender ) ) return DrnCommsRefusal.StaffMuted;
		if ( host.Book is not { } b ) return DrnCommsRefusal.Unavailable;
		var name = host.VisitorOf( to )?.Name ?? b.KnownName( v.Account, to );
		if ( name is null ) return DrnCommsRefusal.Unknown;
		var result = b.PostLetter( v.Account, v.Name, to, name, subject, body, true, rules, Unix, host.NewId );
		LogLetter( sender, to, subject, body, result );
		if ( result == DrnCommsRefusal.None && host.VisitorOf( to ) is { } recipient )
			Notice( recipient.Owner, "drafts", $"{v.Name} sent you a postcard. It's in Messages › Letters.", 0 );
		return result;
	}

	// ------------------------------------------------------------------ channels

	/// <summary>Host: say <paramref name="body"/> on a channel for <paramref name="sender"/> (chat prefixes /p and /b use this).</summary>
	internal static DrnCommsRefusal SayFor( Connection sender, DrnChannel channel, string id, string body )
	{
		if ( Current is not { } host || !Active || sender is null || !host.visitors.TryGetValue( sender.Id, out var v ) ) return DrnCommsRefusal.Unavailable;
		var refusal = host.Gate( sender, DrnCommsAction.Channel, out _ );
		if ( refusal != DrnCommsRefusal.None ) return refusal;
		if ( !rules.Channels ) return DrnCommsRefusal.Disabled;
		refusal = host.Say( v, channel, id, body );
		if ( refusal == DrnCommsRefusal.None ) Spent( v );
		return refusal;
	}

	private DrnCommsRefusal Say( Visitor v, DrnChannel channel, string id, string body )
	{
		var text = DrnCommsText.Clean( body, false );
		if ( text is null ) return DrnCommsRefusal.Empty;
		if ( text.Length > rules.MaxBody ) return DrnCommsRefusal.TooLong;
		var choice = Choices( v ).FirstOrDefault( c => c.Channel == channel && (channel != DrnChannel.Business || string.IsNullOrEmpty( id ) || c.Id == id) );
		if ( choice is null ) return DrnCommsRefusal.NoChannel;
		var members = new List<long>();
		BackendMembers( v.Owner, v.Account, channel, choice.Id, members );
		if ( !members.Contains( v.Account ) ) return DrnCommsRefusal.NoChannel;
		var line = new DrnChannelLine( channel, choice.Id, v.Account, v.Name, text, Unix );
		var key = $"{(int)channel}:{choice.Id}";
		if ( rules.ChannelHistory > 0 )
		{
			if ( !history.TryGetValue( key, out var list ) ) history[key] = list = new();
			list.Add( line );
			if ( list.Count > rules.ChannelHistory ) list.RemoveRange( 0, list.Count - rules.ChannelHistory );
		}
		var json = System.Text.Json.JsonSerializer.Serialize( line, DrnCommsState.Options );
		foreach ( var member in members.Distinct() )
		{
			if ( VisitorOf( member ) is not { } to ) continue;
			if ( to != v && book.Blocks( to.Account, v.Account ) ) continue;
			using ( Rpc.FilterInclude( to.Owner ) )
				ReceiveLine( to.Owner.Id, json, to != v && book.Mutes( to.Account, v.Account ) );
		}
		return DrnCommsRefusal.None;
	}

	private List<DrnChannelChoice> Choices( Visitor v )
	{
		var list = new List<DrnChannelChoice>();
		if ( rules.Channels ) BackendChannels( v.Owner, v.Account, list );
		return list;
	}

	private void SendHistory( Visitor v, IEnumerable<DrnChannelChoice> choices )
	{
		foreach ( var c in choices )
			if ( history.TryGetValue( $"{(int)c.Channel}:{c.Id}", out var lines ) )
				foreach ( var line in lines.Where( l => !book.Blocks( v.Account, l.From ) ) )
					using ( Rpc.FilterInclude( v.Owner ) )
						ReceiveLine( v.Owner.Id, System.Text.Json.JsonSerializer.Serialize( line, DrnCommsState.Options ), true );
	}

	// ------------------------------------------------------------------ boards

	private void BoardChanged( string id )
	{
		foreach ( var board in DrnBulletinBoard.In( Scene ).Where( x => x.BoardId == id ) )
		{
			RefreshBoard( board );
			foreach ( var v in visitors.Values.Where( v => v.OpenBoard == board.ObjectId ) )
				if ( BoardNear( v, board.ObjectId ) is not null ) SendBoard( v, board );
		}
	}

	private void RefreshBoard( DrnBulletinBoard board )
	{
		if ( !board.IsValid() || Book is not { } b ) return;
		var posts = b.Posts( board.BoardId, Unix );
		board.Count = posts.Count;
		board.Preview = string.Join( "\n", posts.Take( 3 ).Select( p => p.Title ) );
	}

	private void SendBoard( Visitor v, DrnBulletinBoard board )
	{
		var unix = Unix;
		var posts = book.Posts( board.BoardId, unix );
		var view = new DrnBoardView
		{
			Board = board.ObjectId, Label = string.IsNullOrWhiteSpace( board.Label ) ? "Bulletin board" : board.Label,
			Posts = posts.Where( p => p.Author == v.Account || !book.Blocks( v.Account, p.Author ) ).ToList(),
			PostsLeft = Math.Max( 0, Math.Min( rules.BoardPostsPerPlayer - posts.Count( p => p.Author == v.Account ), rules.BoardPosts - posts.Count ) ),
			Staff = Staff( v.Owner ), Viewer = v.Account,
		};
		using ( Rpc.FilterInclude( v.Owner ) )
			ReceiveBoard( v.Owner.Id, view.Encode() );
	}

	// ------------------------------------------------------------------ range

	private bool NearMailbox( Visitor v, Guid id ) =>
		DrnMailbox.Find( Scene, id ) is { } box && Within( v.Owner, box.WorldPosition, rules.UseRange );

	private DrnBulletinBoard BoardNear( Visitor v, Guid id ) =>
		DrnBulletinBoard.Find( Scene, id ) is { } board && DrnCommsText.ValidBoardId( board.BoardId )
			&& Within( v.Owner, board.WorldPosition, rules.UseRange ) ? board : null;

	private bool Near( Connection a, Connection b ) =>
		Pawn( b ) is { } other && Within( a, other.WorldPosition, rules.UseRange );

	private bool Within( Connection owner, Vector3 point, float range ) =>
		Pawn( owner ) is { } pawn && pawn.WorldPosition.Distance( point ) <= range + 48;

	private Player Pawn( Connection owner ) =>
		owner is null ? null : Scene.GetAllComponents<Player>().FirstOrDefault( p => p.IsValid() && p.Network.Owner == owner && p.Health > 0 );

	// ------------------------------------------------------------------ pushes

	private Visitor VisitorOf( long account ) =>
		account <= 0 ? null : visitors.Values.FirstOrDefault( v => v.Account == account && Connection.All.Contains( v.Owner ) );

	private void Push( Visitor v )
	{
		try
		{
			if ( !Connection.All.Contains( v.Owner ) ) return;
			var state = Build( v );
			var json = state.Encode();
			if ( json == v.LastState ) return;
			v.LastState = json;
			using ( Rpc.FilterInclude( v.Owner ) )
				ReceiveState( v.Owner.Id, json );
			if ( !v.HistorySent )
			{
				v.HistorySent = true;
				SendHistory( v, state.Channels );
			}
		}
		catch ( Exception e ) { Log.Warning( $"[drn.comms] push skipped: {e.Message}" ); }
	}

	private DrnCommsState Build( Visitor v )
	{
		var b = Book;
		var unix = Unix;
		var state = new DrnCommsState
		{
			Enabled = On && b is not null,
			MessagesOn = On && rules.Messages,
			LettersOn = On && rules.Letters,
			ChannelsOn = On && rules.Channels,
			BoardsOn = On && rules.Boards,
			MaxBody = rules.MaxBody,
			MaxSubject = rules.MaxSubject,
			LetterMinutes = rules.LetterMinutes,
		};
		if ( !state.Enabled || b.Account( v.Account ) is not { } record ) return state;
		state.Mail = b.Visible( v.Account ).ToList();
		state.LettersWaiting = b.LettersWaiting( v.Account, unix );
		state.Blocked = record.Blocked.ToList();
		state.Muted = record.Muted.ToList();
		state.Players = visitors.Values.Where( x => x != v && x.Account != v.Account ).Select( x => new DrnCommsPerson( x.Account, x.Name ) )
			.DistinctBy( p => p.Account ).OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase ).ToList();
		state.Channels = Choices( v );
		return state;
	}

	/// <summary>
	/// Host: true when <paramref name="recipient"/> has blocked <paramref name="sender"/> (SteamID64s). For chat recipient
	/// filters (/team, nearby). Reads only accounts already loaded (online players), so it never touches disk; false when
	/// Communication is off or not running here.
	/// </summary>
	public static bool Blocks( long recipient, long sender ) =>
		Current is { } host && Active && On && recipient > 0 && sender > 0 && recipient != sender
		&& host.book is { } b && b.LoadedAccounts.Contains( recipient ) && b.Blocks( recipient, sender );

	/// <summary>Host: push fresh state to everyone (party, business or job membership changed).</summary>
	internal static void Refresh()
	{
		if ( Current is not { } host || !Active ) return;
		foreach ( var v in host.visitors.Values ) host.Push( v );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveState( Guid recipient, string json )
	{
		if ( ForMe( recipient ) && DrnCommsState.Decode( json ) is { } state ) DrnComms.Receive( state );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveResult( Guid recipient, Guid request, byte action, byte refusal )
	{
		if ( !ForMe( recipient ) || !Enum.IsDefined( typeof( DrnCommsAction ), action ) || !Enum.IsDefined( typeof( DrnCommsRefusal ), refusal ) ) return;
		DrnComms.ReceiveResult( request, (DrnCommsAction)action, (DrnCommsRefusal)refusal );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveLine( Guid recipient, string json, bool quiet )
	{
		if ( !ForMe( recipient ) || json is null || json.Length > 8000 ) return;
		try
		{
			if ( System.Text.Json.JsonSerializer.Deserialize<DrnChannelLine>( json, DrnCommsState.Options ) is { } line ) DrnComms.ReceiveLine( line, quiet );
		}
		catch ( Exception ) { }
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveBoard( Guid recipient, string json )
	{
		if ( ForMe( recipient ) && DrnBoardView.Decode( json ) is { } view ) DrnComms.ReceiveBoard( view );
	}

	// ------------------------------------------------------------------ speech indicator

	/// <summary>Host: <paramref name="speaker"/> just said something in nearby text chat. Players within <paramref name="range"/> see the indicator.</summary>
	internal static void Spoke( Connection speaker, float range )
	{
		if ( Current is not { } host || !Active || speaker is null || rules.SpeechPulseSeconds <= 0 || host.Pawn( speaker ) is not { } pawn ) return;
		var near = host.Scene.GetAllComponents<Player>()
			.Where( p => p.IsValid() && p.Network.Owner is { } o && Connection.All.Contains( o ) && p.WorldPosition.Distance( pawn.WorldPosition ) <= range + 64 )
			.Select( p => p.Network.Owner ).Distinct().ToArray();
		if ( near.Length == 0 ) return;
		using ( Rpc.FilterInclude( near ) )
			ReceiveSpoke( speaker.Id, rules.SpeechPulseSeconds );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveSpoke( Guid connection, int seconds )
	{
		if ( Application.IsDedicatedServer || seconds is < 1 or > 30 ) return;
		DrnComms.MarkSpoke( connection, seconds );
	}

	// ------------------------------------------------------------------ event messages

	/// <summary>
	/// Host: save an event message to each online account in <paramref name="audience"/> (all ready players when null)
	/// and show it as a toast. For city events, emergencies, elections, draws. Returns how many received it.
	/// </summary>
	public static int PostEvent( string icon, string title, string body, IEnumerable<Connection> audience = null, bool card = true )
	{
		if ( Current is not { } host || !Active || !On || !rules.Events || host.Book is not { } b ) return 0;
		var unix = Unix;
		var count = 0;
		var targets = audience is null ? host.visitors.Values.ToArray()
			: audience.Where( c => c is not null && host.visitors.ContainsKey( c.Id ) ).Select( c => host.visitors[c.Id] ).ToArray();
		foreach ( var v in targets.DistinctBy( v => v.Account ) )
		{
			if ( !b.PostEvent( v.Account, icon, title, body, rules, unix, host.NewId ) ) continue;
			count++;
			if ( card ) DarkRPNext.Client.DrnNotify.Send( v.Owner, DarkRPNext.Client.DrnNotifyKind.Info, DrnCommsText.Clean( title, false ) ?? "",
				DrnCommsText.Clean( body, true ), icon: string.IsNullOrEmpty( icon ) ? "campaign" : icon, seconds: 7, chatter: true );
		}
		if ( count > 0 ) LogEvent( title, body ); // only a notice somebody received
		return count;
	}

	// ------------------------------------------------------------------ toasts

	internal static void Notice( Connection owner, string icon, string text, int tone, float seconds = 5 )
	{
		if ( owner is null || string.IsNullOrEmpty( text ) ) return;
		using ( Rpc.FilterInclude( owner ) )
			ReceiveNotice( owner.Id, icon ?? "", text.Length > 200 ? text[..200] : text, tone, seconds );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveNotice( Guid recipient, string icon, string text, int tone, float seconds )
	{
		if ( !ForMe( recipient ) || text is null || text.Length > 200 ) return;
#if !SERVER
		var kind = tone == 1 ? DarkRPNext.Client.DrnNotifyKind.Warning : tone == 2 ? DarkRPNext.Client.DrnNotifyKind.Success : DarkRPNext.Client.DrnNotifyKind.Info;
		DarkRPNext.Client.DrnNotify.Show( kind, text, icon: string.IsNullOrEmpty( icon ) ? "mail" : icon, seconds: Math.Clamp( seconds, 2, 15 ) );
#endif
	}

	private static bool ForMe( Guid recipient ) =>
		!Application.IsDedicatedServer && recipient != Guid.Empty && Connection.Local is { } local && local.Id == recipient;

	// ------------------------------------------------------------------ backend

	private static bool Ready( Connection owner )
	{
		var ready = false;
		BackendReady( owner, ref ready );
		return ready;
	}

	private static long AccountOf( Connection owner )
	{
		var account = owner?.SteamId.Value ?? 0;
		StandInAccount( owner, ref account );
		return account;
	}

	private static string PlayerName( Connection owner )
	{
		var name = DrnCommsText.Clean( owner?.DisplayName, false ) ?? "Player";
		return name.Length > 64 ? name[..64] : name;
	}

	private static bool Staff( Connection owner ) => owner is not null && Permissions.Has( owner, Permissions.Admin );

	static partial void BackendStart( DrnCommsHost host );
	static partial void BackendStop( DrnCommsHost host );
	static partial void BackendReady( Connection owner, ref bool ready );
	static partial void StandInAccount( Connection owner, ref long account );
	static partial void BackendStore( ref Func<string, string> read, ref Action<string, string> write );
	static partial void BackendMap( ref string map );
	// Staff mute (Staff Admin): a muted player sends no messages, letters, channel lines or notices until it ends.
	static partial void BackendStaffMuted( Connection owner, ref bool muted );
	private static bool StaffMuted( Connection owner ) { var muted = false; BackendStaffMuted( owner, ref muted ); return muted; }
	/// <summary>Channels the player may use: party, each business they belong to, their job.</summary>
	static partial void BackendChannels( Connection owner, long account, List<DrnChannelChoice> choices );
	/// <summary>Accounts on one channel (the sender included when they belong).</summary>
	static partial void BackendMembers( Connection owner, long account, DrnChannel channel, string id, List<long> members );
}
