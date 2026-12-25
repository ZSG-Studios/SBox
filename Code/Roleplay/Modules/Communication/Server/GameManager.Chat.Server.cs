using DarkRPNext;
using DarkRPNext.Api;

/// <summary>Keep native chat identity, platform filtering and blocking. Limit recipients before relay.</summary>
public sealed partial class GameManager : IChatEvent
{
	private readonly RoleplayChatConfig chatConfig = new();
	private readonly ChatTimeoutConfig chatTimeouts = new();
	// Index only successful operator pauses. Inspect remains the sole source of deadlines.
	private readonly Dictionary<long, long> chatPauseNumbers = new();
	private const int ChatPauseHistoryLimit = 32;
	private enum PauseAction { Pause, Shorten, Extend, Resume }
	private readonly List<(DateTimeOffset At, PauseAction Action, long Number, DateTimeOffset Deadline, long FirstNumber)> chatPauseHistory = new( ChatPauseHistoryLimit );

	private void RecordPauseAction( DateTimeOffset at, PauseAction action, long number, DateTimeOffset deadline, long previousNumber )
	{
		// Link only consecutive edits of the same pause, never separate pauses for the same player.
		var first = chatPauseHistory.LastOrDefault( row => row.Number == previousNumber ).FirstNumber;
		if ( chatPauseHistory.Count == ChatPauseHistoryLimit ) chatPauseHistory.RemoveAt( 0 );
		chatPauseHistory.Add( (at, action, number, deadline, first == 0 ? number : first) );
	}

	// Keep numbers unique across scene manager replacements within this host.
	private static long lastChatPauseNumber;
	private bool loadingChat;
	private bool chatLoaded;

	private sealed class ChatFeedback
	{
		internal Session Admission { get; init; }
		internal bool French;
		internal int AsideDuration;
		internal double? LastTimeoutNotice;
	}
	private readonly Dictionary<Guid, ChatFeedback> chatFeedback = new();

	private ChatFeedback FeedbackFor( Connection owner, Session session )
	{
		if ( chatFeedback.TryGetValue( owner.Id, out var feedback ) && ReferenceEquals( feedback.Admission, session ) )
			return feedback;
		// Keep only current admissions when allocating a new entry, even across connection ID reuse.
		foreach ( var pair in chatFeedback.ToArray() )
			if ( !ReferenceEquals( sessions.GetValueOrDefault( pair.Key ), pair.Value.Admission ) )
				chatFeedback.Remove( pair.Key );
		return chatFeedback[owner.Id] = new ChatFeedback { Admission = session };
	}

	private readonly EmoteMenuConfig emoteMenu = new();
	private bool emoteMenuLoadAttempted;

	private bool RoleplayChatHost() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& OwnsActiveScene() && !Scene.IsEditor && RpConfig.Current is { } settings
		&& settings.Enabled( "Characters" ) && settings.Enabled( "Communication" );

	private bool EmotesAvailable()
	{
		if ( !RoleplayChatHost() ) return false;
		if ( !emoteMenuLoadAttempted )
		{
			emoteMenuLoadAttempted = true;
			if ( !emoteMenu.TryReload( out var error ) ) { Log.Warning( error ); return false; }
		}
		return emoteMenu.Enabled && RoleplayChatHost();
	}

	internal bool TryReadEmote( string id, bool french, out string label, out string action )
	{
		label = action = null;
		if ( !EmotesAvailable() || emoteMenu.Get( id ) is not { } choice ) return false;
		label = choice.GetLabel( french );
		action = choice.GetAction( french );
		return true;
	}

	internal bool TryReadEmoteAt( int index, bool french, out string id, out string label, out string action )
	{
		id = label = action = null;
		if ( !EmotesAvailable() || emoteMenu.GetAt( index ) is not { } choice ) return false;
		id = choice.Id;
		label = choice.GetLabel( french );
		action = choice.GetAction( french );
		return true;
	}

	private bool CanReadEmotes( Connection owner )
	{
		if ( !ProfileReady( owner ) ) return false;
		var session = sessions[owner.Id];
		return EmotesAvailable() && ProfileReady( owner ) && sessions[owner.Id] == session
			&& owner.IsActive && Connection.All.Contains( owner );
	}

	private static string EmoteLine( EmoteMenuConfig.Choice choice, int index, bool french )
	{
		var command = french ? "/emotefr" : "/emote";
		return $"{index}. {command} {choice.Id} — {choice.GetLabel( french )} — {choice.GetAction( french )}";
	}

	partial void ReadEmoteMenu( Connection owner, bool french, ref string message ) =>
		ReadEmotePage( owner, french, 1, ref message );

	partial void ReadEmotePage( Connection owner, bool french, int page, ref string message )
	{
		message = null;
		if ( !CanReadEmotes( owner ) ) return;
		var choices = emoteMenu.GetPage( page );
		if ( choices.Count == 0 ) return;

		// Two complete entries and the optional introduction fit CityReader's 512-character line.
		var intro = emoteMenu.GetIntroduction( french );
		var menu = string.IsNullOrEmpty( intro ) ? "" : $"{intro} | ";
		menu += $"Page {page}/{emoteMenu.PageCount}";
		var index = (page - 1) * 2 + 1;
		foreach ( var choice in choices )
			menu += $" | {EmoteLine( choice, index++, french )}";
		message = menu;
	}

	partial void ReadEmotePreview( Connection owner, bool french, int index, ref string message )
	{
		message = CanReadEmotes( owner ) && emoteMenu.GetAt( index ) is { } choice
			? EmoteLine( choice, index, french ) : null;
	}

	[ConCmd( "rp_chat_pause", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Pause public chat for one active account. Usage: rp_chat_pause <SteamID64> <minutes from 1 through MaxChatPauseMinutes>." )]
	public static void PauseChat( Connection caller, string account, int minutes ) =>
		ChangeChatPause( caller, account, minutes );

	[ConCmd( "rp_chat_resume", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Remove only the temporary pause. File timeouts remain in effect. Usage: rp_chat_resume <SteamID64>." )]
	public static void ResumeChat( Connection caller, string account ) =>
		ChangeChatPause( caller, account, null );

	[ConCmd( "rp_chat_timeout_preview", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Compare active file timeouts with the accepted list without applying changes." )]
	public static void PreviewChatTimeouts( Connection caller )
	{
		if ( !TryChatOperator( caller, out var manager ) ) return;
		var summary = manager.chatTimeouts.Preview( DateTimeOffset.UtcNow );
		if ( TryChatOperator( caller, out var current ) && ReferenceEquals( current, manager ) ) Log.Info( summary );
	}

	[ConCmd( "rp_chat_timeout_status", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Inspect one account's loaded public chat deadlines without reloading. Usage: rp_chat_timeout_status <SteamID64>." )]
	public static void ChatTimeoutStatus( Connection caller, string account )
	{
		if ( TryChatOperator( caller, account, out var manager, out var key ) )
			manager.LogChatTimeoutStatus( key, DateTimeOffset.UtcNow );
	}

	[ConCmd( "rp_chat_status_number", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Inspect current chat deadlines and options. Usage: rp_chat_status_number <number without #>." )]
	public static void ChatStatusNumber( Connection caller, string number )
	{
		if ( TryCurrentChatPause( caller, number, out var manager, out var key, out var now ) )
			manager.LogChatTimeoutStatus( key, now );
	}

	private void LogChatTimeoutStatus( long key, DateTimeOffset now )
	{
		var deadlines = chatTimeouts.Inspect( key, now );
		static string Describe( DateTimeOffset? end ) => end.HasValue ? ChatDeadline( end.Value ) : "inactive";
		var file = ChatFileDeadline( chatTimeouts, deadlines.File );
		var actions = deadlines.Temporary is { } end ? ChatPauseOptions( key, end - now ) : "";
		Log.Info( $"Public chat UTC · Temporary {Describe( deadlines.Temporary )} · File {file} · Effective now {Describe( deadlines.Effective )}{actions}" );
	}

	private string ChatPauseOptions( long key, TimeSpan remaining )
	{
		// Compare exact deadlines. Display rounding and file timeouts do not constrain temporary edits.
		var maximum = chatConfig.Current.MaxChatPauseMinutes;
		var shorten = remaining > TimeSpan.FromMinutes( 1 ) && chatPauseNumbers.ContainsKey( key );
		var extend = remaining < TimeSpan.FromMinutes( maximum ) && ActivePauseTarget( key ) != null;
		return $" · Temporary pause: shorten {(shorten ? "yes" : "no")}, extend {(extend ? "yes" : "no")} (maximum {maximum} min)";
	}

	private static string ChatFileDeadline( ChatTimeoutConfig timeouts, DateTimeOffset? expiry )
	{
		var deadline = expiry.HasValue ? ChatDeadline( expiry.Value ) : "inactive";
		return timeouts.SnapshotState switch
		{
			ChatTimeoutConfig.FileState.Loaded => deadline,
			ChatTimeoutConfig.FileState.Absent => "inactive (optional file absent at load)",
			ChatTimeoutConfig.FileState.Retained => $"{deadline} (reload failed, last valid list retained)",
			ChatTimeoutConfig.FileState.Failed => "unavailable (load failed, no accepted list)",
			_ => "unavailable (not loaded)"
		};
	}

	// Preserve the original two-argument page callback for existing callers.
	public static void ListChatPauseHistory( Connection caller, int page ) =>
		ListChatPauseHistory( caller, page, null );

	[ConCmd( "rp_chat_pause_history", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Review the last 32 temporary public chat pause changes. Usage: rp_chat_pause_history [page] [pause number without #]." )]
	public static void ListChatPauseHistory( Connection caller, int page = 1, string number = null )
	{
		if ( !TryChatOperator( caller, out var manager ) ) return;
		const int pageSize = 8;
		var rows = manager.chatPauseHistory.ToArray();
		var scope = "";
		if ( number is not null )
		{
			if ( !TryParsePauseNumber( number, out var requested ) )
			{
				Log.Warning( "Enter an exact pause history number without # or leading zeros." );
				return;
			}
			var first = rows.FirstOrDefault( row => row.Number == requested ).FirstNumber;
			if ( first == 0 )
			{
				Log.Info( "No retained history for that pause number." );
				return;
			}
			rows = rows.Where( row => row.FirstNumber == first ).ToArray();
			var latest = rows[^1];
			scope = latest.Action == PauseAction.Resume ? " · Resumed"
				: latest.Deadline <= DateTimeOffset.UtcNow ? " · Expired" : " · Temporary pause active";
		}
		var pages = Math.Max( 1, (rows.Length + pageSize - 1) / pageSize );
		if ( page < 1 || page > pages )
		{
			Log.Warning( $"Choose a pause history page from 1 to {pages}." );
			return;
		}
		if ( rows.Length == 0 )
		{
			Log.Info( "No temporary public chat pause changes this session." );
			return;
		}

		Log.Info( $"Temporary public chat pause history · {rows.Length} changes · Page {page}/{pages} · Newest first (UTC){scope}" );
		foreach ( var row in rows.Reverse().Skip( (page - 1) * pageSize ).Take( pageSize ) )
		{
			var label = row.Action == PauseAction.Resume ? "Removed deadline" : "Deadline";
			Log.Info( $"{ChatDeadline( row.At )} · {row.Action} #{row.Number} · {label} {ChatDeadline( row.Deadline )}" );
		}
	}

	[ConCmd( "rp_chat_pause_list", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List active temporary public chat pauses by host-local pause number. Usage: rp_chat_pause_list [page]." )]
	public static void ListChatPauses( Connection caller, int page = 1 ) =>
		ShowChatPauses( caller, page, expiringFirst: false );

	[ConCmd( "rp_chat_pause_expiring", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List temporary public chat pauses by earliest expiry, then pause number. Usage: rp_chat_pause_expiring [page]." )]
	public static void ListExpiringChatPauses( Connection caller, int page = 1 ) =>
		ShowChatPauses( caller, page, expiringFirst: true );

	[ConCmd( "rp_chat_pause_overlaps", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List temporary pauses whose file timeout would remain after manual resume. Usage: rp_chat_pause_overlaps [page]." )]
	public static void ListOverlappingChatPauses( Connection caller, int page = 1 ) =>
		ShowChatPauses( caller, page, expiringFirst: false, overlapsOnly: true );

	private static void ShowChatPauses( Connection caller, int page, bool expiringFirst, bool overlapsOnly = false )
	{
		if ( !TryChatOperator( caller, out var manager ) ) return;
		const int pageSize = 8;
		var now = DateTimeOffset.UtcNow;
		var timeouts = manager.chatTimeouts;
		var active = manager.chatPauseNumbers
			.Select( pair => (Number: pair.Value, Deadlines: timeouts.Inspect( pair.Key, now )) )
			.Where( row => row.Deadlines.Temporary.HasValue && (!overlapsOnly || row.Deadlines.File.HasValue) );
		var rows = (expiringFirst
			? active.OrderBy( row => row.Deadlines.Temporary.Value ).ThenBy( row => row.Number )
			: active.OrderBy( row => row.Number )).ToArray();
		var pages = Math.Max( 1, (rows.Length + pageSize - 1) / pageSize );
		var maximum = manager.chatConfig.Current.MaxChatPauseMinutes;
		var limit = $"New pause maximum {maximum} min";
		if ( page < 1 || page > pages )
		{
			Log.Warning( $"Choose a pause list page from 1 to {pages}." );
			return;
		}
		if ( rows.Length == 0 )
		{
			if ( !overlapsOnly ) Log.Info( $"No active temporary public chat pauses. {limit}." );
			else if ( timeouts.SnapshotState is ChatTimeoutConfig.FileState.NotLoaded or ChatTimeoutConfig.FileState.Failed )
				Log.Info( $"Cannot check overlaps. File {ChatFileDeadline( timeouts, null )}." );
			else
			{
				var source = timeouts.SnapshotState switch
				{
					ChatTimeoutConfig.FileState.Retained => " Reload failed, last valid list retained.",
					ChatTimeoutConfig.FileState.Absent => " Optional file absent at load.",
					_ => ""
				};
				Log.Info( $"No active temporary pauses overlap a file timeout.{source}" );
			}
			return;
		}

		var title = overlapsOnly ? "Temporary public chat pauses with file timeouts" : "Temporary public chat pauses";
		Log.Info( $"{title} · {rows.Length} active · Page {page}/{pages} · {limit}" );
		foreach ( var (number, deadlines) in rows.Skip( (page - 1) * pageSize ).Take( pageSize ) )
		{
			var remaining = deadlines.Temporary.Value - now;
			var minutes = (int)Math.Ceiling( remaining.TotalMinutes );
			var retained = remaining > TimeSpan.FromMinutes( maximum ) ? " · Retained above current maximum" : "";
			var overlap = deadlines.File.HasValue ? "timeout would remain after manual resume until " : "";
			var comparison = "";
			if ( overlapsOnly && deadlines.File is { } file )
				comparison = file.CompareTo( deadlines.Temporary.Value ) switch
				{
					< 0 => " · File expires earlier than the temporary pause",
					> 0 => " · File expires later than the temporary pause",
					_ => " · Both expire together"
				};
			Log.Info( $"Pause #{number} · {minutes} min remaining{retained} · File {overlap}{ChatFileDeadline( timeouts, deadlines.File )}{comparison}" );
		}
	}

	[ConCmd( "rp_chat_check_resume", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Preview removal of a temporary public chat pause. Usage: rp_chat_check_resume <number without #>." )]
	public static void CheckChatResume( Connection caller, string number )
	{
		if ( !TryCurrentChatPause( caller, number, out var manager, out var key, out var now ) ) return;
		// Removing the temporary pause leaves only the accepted file deadline, even if it ends sooner.
		var timeouts = manager.chatTimeouts;
		var file = timeouts.Inspect( key, now ).File;
		var result = file is { } end
			? $"Public chat timeout would remain for {(long)Math.Ceiling( (end - now).TotalSeconds )} s."
			: timeouts.SnapshotState is ChatTimeoutConfig.FileState.NotLoaded or ChatTimeoutConfig.FileState.Failed
				? "The temporary pause would end. No file policy is loaded."
				: "No active public chat timeout would remain.";
		Log.Info( $"Resume preview · {result} · File UTC {ChatFileDeadline( timeouts, file )}" );
	}

	[ConCmd( "rp_chat_resume_number", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Remove one current temporary pause from rp_chat_pause_list. Enter the digits without #. File timeouts remain active." )]
	public static void ResumeChatNumber( Connection caller, string number )
	{
		if ( TryCurrentChatPause( caller, number, out var manager, out var key, out var now ) )
			manager.RemoveChatPause( key, now );
	}

	[ConCmd( "rp_chat_check_duration", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Preview a temporary pause deadline without editing it. Usage: rp_chat_check_duration <number without #> <minutes from now>." )]
	public static void CheckChatDuration( Connection caller, string number, int minutes )
	{
		if ( !TryCurrentChatPause( caller, number, out var manager, out var key, out var now ) ) return;
		if ( minutes is < 1 or > 60 )
		{
			Log.Warning( "Preview unavailable. Choose 1 to 60 whole minutes from now." );
			return;
		}

		var deadlines = manager.chatTimeouts.Inspect( key, now );
		if ( deadlines.Temporary is not { } current )
		{
			Log.Warning( "Pause no longer current. Check rp_chat_pause_list." );
			return;
		}
		var proposed = now.AddMinutes( minutes );
		var maximum = manager.chatConfig.Current.MaxChatPauseMinutes;
		// Even an offline pause retained above a reduced maximum can still be shortened.
		if ( proposed > current && minutes > maximum )
		{
			Log.Warning( $"Extension unavailable. MaxChatPauseMinutes = {maximum}." );
			return;
		}
		if ( proposed > current && (!manager.chatLoaded || manager.ActivePauseTarget( key ) is null) )
		{
			Log.Warning( "Extension unavailable. Requires loaded chat settings and one active player with a current profile." );
			return;
		}

		var change = proposed < current ? "would shorten" : proposed > current ? "would extend" : "unchanged";
		var effective = deadlines.File is { } file && file > proposed ? file : proposed;
		Log.Info( $"Preview UTC · Temporary pause {change} · Proposed {ChatDeadline( proposed )}"
			+ $" · File {ChatFileDeadline( manager.chatTimeouts, deadlines.File )} · Effective if applied {ChatDeadline( effective )}" );
	}

	[ConCmd( "rp_chat_shorten_number", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Set a shorter remaining pause from now. Usage: rp_chat_shorten_number <number without #> <minutes 1-60>." )]
	public static void ShortenChatNumber( Connection caller, string number, int minutes )
	{
		if ( !TryCurrentChatPause( caller, number, out var manager, out var key, out var now ) ) return;
		var recipient = manager.ChatPauseRecipient( key );
		if ( !manager.chatTimeouts.TryShorten( key, minutes, now ) )
		{
			Log.Warning( "Choose 1 to 60 minutes strictly below the remaining temporary pause." );
			return;
		}
		var replacement = ++lastChatPauseNumber;
		var previousNumber = manager.chatPauseNumbers[key];
		manager.chatPauseNumbers[key] = replacement;
		manager.RecordPauseAction( now, PauseAction.Shorten, replacement, now.AddMinutes( minutes ), previousNumber );
		manager.NotifyChatPauseChange( key, recipient, ChatPauseChange.Shortened );
		Log.Info( $"Temporary pause shortened to {minutes} min. Pause #{replacement}. File timeouts still apply." );
	}

	[ConCmd( "rp_chat_extend_number", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Extend an active player's temporary pause. Usage: rp_chat_extend_number <number without #> <minutes from now, 1 through MaxChatPauseMinutes>." )]
	public static void ExtendChatNumber( Connection caller, string number, int minutes )
	{
		if ( TryCurrentChatPause( caller, number, out var manager, out var key, out _ ) )
			SetChatPause( caller, manager, key, minutes, number );
	}

	private static bool TryParsePauseNumber( string number, out long requested )
	{
		var culture = System.Globalization.CultureInfo.InvariantCulture;
		return long.TryParse( number, System.Globalization.NumberStyles.None, culture, out requested )
			&& requested > 0 && requested.ToString( culture ) == number;
	}

	private static bool TryCurrentChatPause( Connection caller, string number, out GameManager manager,
		out long key, out DateTimeOffset now )
	{
		key = 0;
		now = default;
		if ( !TryChatOperator( caller, out manager ) ) return false;
		if ( !TryParsePauseNumber( number, out var requested ) )
		{
			Log.Warning( "Enter the exact pause number without # from rp_chat_pause_list." );
			return false;
		}
		key = manager.chatPauseNumbers.FirstOrDefault( pair => pair.Value == requested ).Key;
		now = DateTimeOffset.UtcNow;
		if ( key == 0 || !manager.chatTimeouts.Inspect( key, now ).Temporary.HasValue )
		{
			Log.Warning( "Pause no longer current. Check rp_chat_pause_list." );
			return false;
		}
		return true;
	}

	private void RemoveChatPause( long key, DateTimeOffset now )
	{
		var recipient = ChatPauseRecipient( key );
		var previous = chatTimeouts.Inspect( key, now ).Temporary;
		var removed = chatTimeouts.Resume( key, now );
		if ( chatPauseNumbers.Remove( key, out var number ) && removed && previous is { } deadline )
			RecordPauseAction( now, PauseAction.Resume, number, deadline, number );
		if ( removed ) NotifyChatPauseChange( key, recipient, ChatPauseChange.Removed );
		Log.Info( removed
			? "Temporary chat pause removed. File timeouts still apply." : "No active temporary chat pause." );
	}

	// Pin a single admission before the edit. Offline changes never queue a notification.
	private Session ChatPauseRecipient( long account ) => RoleplayChatHost() ? ActivePauseTarget( account ) : null;

	private Session ActivePauseTarget( long account )
	{
		var matches = Connection.All.Where( peer => peer.IsActive && peer.SteamId.Value == account ).Take( 2 ).ToArray();
		return matches.Length == 1 && CurrentChatOwner( matches[0] ) && matches[0].SteamId.Value == account
			? sessions[matches[0].Id] : null;
	}

	private enum ChatPauseChange { Started, Extended, Shortened, Removed, FileReloaded }

	private void NotifyChatPauseChange( long account, Session recipient, ChatPauseChange action, DateTimeOffset? previousUntil = null )
	{
		// Compare both policies at the same instant. Natural expiry alone is silent.
		var now = DateTimeOffset.UtcNow;
		var effective = chatTimeouts.ActiveUntil( account, now );
		if ( action == ChatPauseChange.FileReloaded && (previousUntil > now ? previousUntil : null) == effective ) return;
		if ( recipient is null || !ReferenceEquals( ChatPauseRecipient( account ), recipient ) ) return;
		var owner = recipient.Owner;
		var french = AsideFeedback( recipient )?.French == true;
		var change = action switch
		{
			ChatPauseChange.Started => french ? "Pause temporaire activée." : "Temporary pause started.",
			ChatPauseChange.Extended => french ? "Pause temporaire prolongée." : "Temporary pause extended.",
			ChatPauseChange.Shortened => french ? "Pause temporaire raccourcie." : "Temporary pause shortened.",
			ChatPauseChange.Removed => french ? "Pause temporaire levée." : "Temporary pause removed.",
			ChatPauseChange.FileReloaded => french ? "Restriction de discussion mise à jour." : "Chat restriction updated.",
			_ => null
		};
		if ( change is null ) return;
		ReplyIfCurrent( owner, $"{change} {ChatTimeoutStatusText( effective, french )}", () =>
			ReferenceEquals( ChatPauseRecipient( account ), recipient ) && ReferenceEquals( recipient.Owner, owner )
			&& (AsideFeedback( recipient )?.French == true) == french
			&& chatTimeouts.ActiveUntil( account, DateTimeOffset.UtcNow ) == effective );
	}

	private static bool TryChatOperator( Connection caller, out GameManager manager )
	{
		manager = null;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true || Game.IsOnMenu ) return false;
		manager = Current;
		return manager is not null && manager.OwnsActiveScene() && !manager.Scene.IsEditor && !manager.loadingChat;
	}

	private static bool TryChatOperator( Connection caller, string account, out GameManager manager, out long key )
	{
		key = 0;
		if ( !TryChatOperator( caller, out manager ) ) return false;
		try { key = ModerationRoles.ReadIndividualAccount( account ); }
		catch ( System.Text.Json.JsonException )
		{
			Log.Warning( "Expected one canonical individual SteamID64." );
			return false;
		}
		return true;
	}

	private static void ChangeChatPause( Connection caller, string account, int? minutes )
	{
		if ( !TryChatOperator( caller, account, out var manager, out var key ) ) return;

		// An operator may lift a pause while the affected player is offline.
		if ( minutes is null )
		{
			manager.RemoveChatPause( key, DateTimeOffset.UtcNow );
			return;
		}
		SetChatPause( caller, manager, key, minutes.Value );
	}

	private static void SetChatPause( Connection caller, GameManager manager, long key, int minutes, string reviewedNumber = null )
	{
		var recipient = manager.ActivePauseTarget( key );
		if ( recipient is null )
		{
			Log.Warning( "Expected one active player with a current profile." );
			return;
		}
		// An operator can issue the first pause before anyone has sent a message.
		if ( !manager.chatLoaded )
		{
			manager.LoadChatPolicy();
			if ( !TryChatOperator( caller, out var current ) || !ReferenceEquals( current, manager )
				|| !ReferenceEquals( manager.ActivePauseTarget( key ), recipient ) ) return;
		}
		var maximum = manager.chatConfig.Current.MaxChatPauseMinutes;
		if ( minutes < 1 || minutes > maximum )
		{
			var duration = maximum == 1 ? "1 minute" : $"1 to {maximum} minutes";
			Log.Warning( $"Choose a public chat pause of {duration} (MaxChatPauseMinutes = {maximum}). No pause changed." );
			return;
		}
		var now = DateTimeOffset.UtcNow;
		// Recheck the reviewed pause after any policy load. An expired number must never start a new pause.
		if ( reviewedNumber is not null && (!TryCurrentChatPause( caller, reviewedNumber, out var currentManager,
			out var currentKey, out now ) || !ReferenceEquals( currentManager, manager ) || currentKey != key) ) return;
		var previous = manager.chatTimeouts.Inspect( key, now ).Temporary;
		if ( reviewedNumber is not null && (!previous.HasValue || now.AddMinutes( minutes ) <= previous.Value) )
		{
			Log.Warning( "Choose a deadline strictly later than the current temporary pause. No pause changed." );
			return;
		}
		foreach ( var prior in manager.chatPauseNumbers.Keys.ToArray() )
			if ( !manager.chatTimeouts.Inspect( prior, now ).Temporary.HasValue ) manager.chatPauseNumbers.Remove( prior );
		if ( manager.chatTimeouts.TryPause( key, minutes, now ) )
		{
			// An extension supersedes the reviewed deadline. A no-op keeps its existing number.
			var deadline = manager.chatTimeouts.Inspect( key, now ).Temporary;
			var changed = deadline.HasValue && (!previous.HasValue || deadline.Value > previous.Value);
			var previousNumber = manager.chatPauseNumbers.GetValueOrDefault( key );
			var number = previousNumber;
			if ( number == 0 || changed )
				manager.chatPauseNumbers[key] = number = ++lastChatPauseNumber;
			if ( changed )
			{
				manager.RecordPauseAction( now, previous.HasValue ? PauseAction.Extend : PauseAction.Pause,
					number, deadline.Value, previous.HasValue ? previousNumber : 0 );
				manager.NotifyChatPauseChange( key, recipient, previous.HasValue ? ChatPauseChange.Extended : ChatPauseChange.Started );
			}
			Log.Info( $"Temporary public chat pause active. Pause #{number}. A longer existing timeout still applies." );
		}
		else Log.Warning( "Temporary chat pause list full. Resume an existing pause or wait for expiry." );
	}

	[ConCmd( "rp_chat_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload the dedicated roleplay chat policy and chat timeouts." )]
	public static void ReloadChatPolicy( Connection caller )
	{
		if ( TryChatOperator( caller, out var manager ) ) manager.LoadChatPolicy( notifyChanges: true );
	}

	private List<(long Account, Session Recipient, DateTimeOffset? Until)> CaptureChatTimeouts()
	{
		var before = new List<(long, Session, DateTimeOffset?)>();
		var now = DateTimeOffset.UtcNow;
		foreach ( var group in Connection.All.Where( peer => peer.IsActive ).GroupBy( peer => peer.SteamId.Value ) )
		{
			if ( group.Count() != 1 ) continue;
			var peer = group.First();
			if ( CurrentChatOwner( peer ) )
				before.Add( (group.Key, sessions[peer.Id], chatTimeouts.ActiveUntil( group.Key, now )) );
		}
		return before;
	}

	private void LoadChatPolicy( bool notifyChanges = false )
	{
		if ( loadingChat ) return;
		loadingChat = true;
		try
		{
			var before = notifyChanges && RoleplayChatHost() ? CaptureChatTimeouts() : null;
			var accepted = chatTimeouts.TryReload( out var error );
			if ( !accepted ) Log.Warning( error );
			else Log.Info( "Chat timeouts loaded." );
			LoadChatRules();
			if ( !accepted || before is null ) return;

			foreach ( var (account, recipient, until) in before )
			{
				try { NotifyChatPauseChange( account, recipient, ChatPauseChange.FileReloaded, until ); }
				catch ( Exception ) { Log.Warning( "Private chat timeout notice unavailable." ); }
			}
		}
		finally { loadingChat = false; }
	}

	private void LoadChatRules()
	{
		chatLoaded = true;
		// Observe clock rollback even when a reload retains the current reception policy.
		if ( lastAsideTime.HasValue && sessions.Values.Any( peer => peer.AsidesStartedAt.HasValue ) )
			SampleAsideTime( out _ );
		var previous = chatConfig.Current;
		if ( !chatConfig.TryReload( out var error ) ) { Log.Warning( error ); return; }
		if ( !chatConfig.Current.AllowAsides || chatConfig.Current.AsideReceptionSeconds != previous.AsideReceptionSeconds )
		{
			foreach ( var session in sessions.Values ) ClearAsideReception( session );
			lastAsideTime = null;
		}
		Log.Info( "Roleplay chat policy loaded." );
	}

	void IChatEvent.OnChatMessage( ChatMessageEvent message )
	{
		if ( message.Suppress || message.Sender is not { } sender ) return;
		var text = message.Message;
		// Reserve malformed variants so disabled or mistyped commands cannot fall through to proximity chat.
		var team = text?.StartsWith( "/team", StringComparison.OrdinalIgnoreCase ) == true;
		var emote = text?.StartsWith( "/emote", StringComparison.OrdinalIgnoreCase ) == true;
		var whisper = text?.StartsWith( "/whisper", StringComparison.OrdinalIgnoreCase ) == true;
		var localAction = text?.StartsWith( "/me", StringComparison.OrdinalIgnoreCase ) == true;
		var yell = text?.StartsWith( "/yell", StringComparison.OrdinalIgnoreCase ) == true;
		var aside = text?.StartsWith( "/aside", StringComparison.OrdinalIgnoreCase ) == true;
		var description = text?.StartsWith( "/do", StringComparison.OrdinalIgnoreCase ) == true;
		if ( !Application.IsDedicatedServer && !team && !emote && !whisper && !localAction && !yell && !aside && !description ) return;

		// Suppress first. Errors or missing state must never widen delivery to the entire server.
		message.Suppress = true;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || loadingChat || !ProfileReady( sender ) ) return;
		var account = sender.SteamId.Value;
		var session = sessions[sender.Id];
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" )
			|| !RpConfig.Current.Enabled( "Communication" ) ) return;
		if ( !chatLoaded ) LoadChatPolicy();
		if ( !ProfileReady( sender ) || sender.SteamId.Value != account || sessions[sender.Id] != session ) return;
		// /aside has a separate one-to-one consent check. All group broadcasts share this gate.
		bool CanRelay() => !loadingChat && sender.SteamId.Value == account
			&& (aside || !chatTimeouts.IsTimedOut( account, DateTimeOffset.UtcNow ));
		var policy = chatConfig.Current;
		if ( !policy.IsValidMessage( text ) ) return;
		// Staff mute (Staff Admin): no chat of any kind, /aside and registered channels included, until it ends.
		if ( DrnStaffAdmin.IsStaffMuted( sender ) )
		{
			DrnCommsHost.Notice( sender, "voice_over_off", "You're muted by staff.", 3 );
			return;
		}
		// Registered channels (DrnChatChannels: /p party, /b business, …) decide their own recipients.
		if ( DrnChatChannels.TryMatch( text, out var channel, out var channelBody ) )
		{
			if ( !CanRelay() ) return;
			try { channel( sender, channelBody ); }
			catch ( Exception e ) { Log.Warning( $"Chat channel failed: {e.Message}" ); }
			return;
		}
		if ( team || whisper || yell )
		{
			if ( DrnChatRanges.Off( whisper, policy.WhisperRange, yell, policy.YellRange ) is { } off )
			{
				DrnCommsHost.Notice( sender, "voice_over_off", off, 3 );
				return;
			}
			var prefix = team ? "/team " : whisper ? "/whisper " : "/yell ";
			if ( !text.StartsWith( prefix, StringComparison.Ordinal ) ) return;
			var body = text[prefix.Length..];
			if ( !policy.IsValidMessage( body ) || body.StartsWith( "/yell", StringComparison.OrdinalIgnoreCase )
				|| body.StartsWith( "/aside", StringComparison.OrdinalIgnoreCase )
				|| body.StartsWith( "/me", StringComparison.OrdinalIgnoreCase ) || body.StartsWith( "/do", StringComparison.OrdinalIgnoreCase )
				|| (team && body.StartsWith( "/whisper", StringComparison.OrdinalIgnoreCase ))
				|| (yell && body.StartsWith( "/", StringComparison.Ordinal )) ) return;
		}

		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || session.LastChatAt is double last && !policy.CooldownElapsed( (now - last) * 1000 ) )
			return;

		if ( yell && session.LastYellAt is double lastYell )
		{
			var elapsed = now - lastYell;
			if ( !double.IsFinite( elapsed ) || elapsed < policy.YellCooldownSeconds ) return;
		}

		if ( localAction || description )
		{
			var actionPrefix = description ? "/do " : "/me ";
			var allowed = description ? policy.AllowSceneDescriptions : policy.AllowLocalActions;
			if ( !allowed || !text.StartsWith( actionPrefix, StringComparison.Ordinal ) ) return;
			var body = text[actionPrefix.Length..];
			if ( !policy.IsValidMessage( body ) || body.StartsWith( "/", StringComparison.Ordinal ) ) return;
			// Keep /do and native sender attribution visible for player-authored scene descriptions.
			var rendered = description ? text : $"* {body} *";
			if ( !policy.IsValidMessage( rendered ) ) return;
			message.Message = rendered;
		}
		else if ( emote )
		{
			const string english = "/emote ";
			const string french = "/emotefr ";
			var translated = text.StartsWith( french, StringComparison.Ordinal );
			if ( !translated && !text.StartsWith( english, StringComparison.Ordinal ) ) return;
			var id = text[(translated ? french.Length : english.Length)..];
			if ( !TryReadEmote( id, translated, out _, out var action ) || !ProfileReady( sender )
				|| sessions[sender.Id] != session || !sender.IsActive || !Connection.All.Contains( sender )
				|| chatConfig.Current != policy || session.LastChatAt is double previous
					&& !policy.CooldownElapsed( (now - previous) * 1000 ) ) return;

			var rendered = $"* {action} *";
			if ( !policy.IsValidMessage( rendered ) ) return;
			message.Message = rendered;
		}

		var source = FindLivePlayer( sender );
		if ( !source.IsValid() || !(source.Health > 0) || !IsCurrentPlayerData( source.PlayerData, sender ) ) return;
		Func<Connection, bool> filter;
		if ( aside )
		{
			filter = AsideFilter( sender, source, policy, text, message.RecipientFilter, out var rendered );
			if ( filter == null ) return;
			message.Message = rendered;
		}
		else if ( team )
		{
			if ( !Rp.Jobs.TryGetCurrent( sender, out var job ) || string.IsNullOrEmpty( job ) ) return;
			filter = ScopedChatFilter( sender, source, policy, policy.TeamRange, message.RecipientFilter, job );
		}
		else
		{
			var range = yell ? policy.YellRange : whisper ? policy.WhisperRange : policy.ProximityRange;
			filter = ScopedChatFilter( sender, source, policy, range, message.RecipientFilter );
		}

		if ( filter == null || loadingChat || sender.SteamId.Value != account || sessions.GetValueOrDefault( sender.Id ) != session ) return;
		// Only the initial send can notify. Recipient callbacks below must remain silent.
		if ( !aside && chatTimeouts.ActiveUntil( account, DateTimeOffset.UtcNow ) is { } expiry )
		{
			NotifyChatTimeout( sender, session, expiry );
			return;
		}
		// A prior filter can reload settings while the engine is resolving recipients.
		message.RecipientFilter = recipient => filter( recipient ) && RpConfig.Current is { } live
			&& live.Enabled( "Characters" ) && live.Enabled( "Communication" ) && CanRelay()
			// Communication's block list: a player who blocked the sender doesn't receive their lines.
			&& (ReferenceEquals( recipient, sender ) || !DrnCommsHost.Blocks( (long)recipient.SteamId.Value, (long)account ));
		session.LastChatAt = now;
		if ( yell ) session.LastYellAt = now;
		message.Suppress = false;
		// Speech pulse for HUD and Scoreboard: spoken lines only (nearby, whisper, yell), not /team, /aside or actions.
		if ( !team && !aside && !emote && !localAction && !description )
			DrnCommsHost.Spoke( sender, yell ? policy.YellRange : whisper ? policy.WhisperRange : policy.ProximityRange );
	}

	private bool CurrentChatOwner( Connection owner ) =>
		ProfileReady( owner ) && owner.IsActive && ReferenceEquals( Connection.Find( owner.Id ), owner )
		&& Connection.All.Contains( owner );

	private bool LiveChatPlayer( Player player, Connection owner ) =>
		player.IsValid() && !player.GameObject.IsDestroyed && float.IsFinite( player.Health ) && player.Health > 0
		&& ReferenceEquals( player.Network.Owner, owner ) && CurrentChatOwner( owner )
		&& IsCurrentPlayerData( player.PlayerData, owner );

	private Func<Connection, bool> ScopedChatFilter( Connection sender, Player source,
		RoleplayChatPolicy policy, int range, Func<Connection, bool> prior, string teamJob = null )
	{
		if ( !RoleplayChatHost() || !LiveChatPlayer( source, sender ) ) return null;
		var settings = RpConfig.Current;
		var candidates = new Dictionary<Connection, (Player Player, Session Session)>();
		bool MatchesJob( Connection owner ) => teamJob is null
			|| (Rp.Jobs.TryGetCurrent( owner, out var current ) && current == teamJob);

		bool Nearby( Player player )
		{
			if ( teamJob is not null && range == 0 ) return true;
			var distance = source.WorldPosition.Distance( player.WorldPosition );
			return distance >= 0 && distance <= range;
		}

		foreach ( var player in Scene.GetAll<Player>() )
		{
			if ( !player.IsValid() || player.GameObject.IsDestroyed || player.Network.Owner is not { } owner
				|| !Nearby( player ) || !LiveChatPlayer( player, owner ) || !MatchesJob( owner ) ) continue;
			candidates.TryAdd( owner, (player, sessions[owner.Id]) );
		}
		if ( !candidates.TryGetValue( sender, out var origin ) || origin.Player != source ) return null;

		bool CurrentMember( Connection owner, (Player Player, Session Session) member ) =>
			sessions.GetValueOrDefault( owner.Id ) == member.Session && LiveChatPlayer( member.Player, owner )
			&& FindLivePlayer( owner ) == member.Player && MatchesJob( owner );

		// Earlier filters may move either player or replace a session. They can only narrow this snapshot.
		return recipient => recipient is not null && candidates.TryGetValue( recipient, out var listener )
			&& (prior?.Invoke( recipient ) ?? true) && RoleplayChatHost()
			&& ReferenceEquals( RpConfig.Current, settings ) && ReferenceEquals( chatConfig.Current, policy )
			&& CurrentMember( sender, origin ) && CurrentMember( recipient, listener ) && Nearby( listener.Player );
	}

	private Func<Connection, bool> AsideFilter( Connection sender, Player source, RoleplayChatPolicy policy,
		string text, Func<Connection, bool> prior, out string rendered )
	{
		rendered = null;
		const string prefix = "/aside ";
		var separator = prefix.Length + 17;
		if ( !policy.AllowAsides || !RoleplayChatHost() || !LiveChatPlayer( source, sender )
			|| !text.StartsWith( prefix, StringComparison.Ordinal ) || text.Length <= separator + 1
			|| text[separator] != ' ' || text[prefix.Length] == '0' ) return null;
		var id = text[prefix.Length..separator];
		if ( id.Any( c => c is < '0' or > '9' ) || !long.TryParse( id, out var account ) || account == sender.SteamId.Value )
			return null;
		var body = text[(separator + 1)..];
		if ( !policy.IsValidMessage( body ) || body.StartsWith( "/", StringComparison.Ordinal ) ) return null;

		Connection target = null;
		foreach ( var candidate in Connection.All )
		{
			if ( candidate.SteamId.Value != account ) continue;
			if ( target is not null && !ReferenceEquals( target, candidate ) ) return null;
			target = candidate;
		}
		if ( target is null || !CurrentChatOwner( target ) ) return null;
		var origin = sessions[sender.Id];
		var listener = sessions[target.Id];
		var consentStart = listener.AsidesStartedAt;
		var consentDuration = AsideDuration( listener );
		var player = FindLivePlayer( target );
		var settings = RpConfig.Current;
		bool Eligible() => RoleplayChatHost() && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( policy, chatConfig.Current ) && listener.AsidesStartedAt == consentStart
			&& AsideDuration( listener ) == consentDuration
			&& sessions.GetValueOrDefault( sender.Id ) == origin && sessions.GetValueOrDefault( target.Id ) == listener
			&& AsideReceptionActive( listener, policy, out _ ) && LiveChatPlayer( source, sender ) && LiveChatPlayer( player, target )
			&& FindLivePlayer( sender ) == source && FindLivePlayer( target ) == player
			&& policy.InRange( source.WorldPosition.Distance( player.WorldPosition ) );

		if ( !Eligible() ) return null;
		rendered = prefix + body;
		return recipient => (ReferenceEquals( recipient, sender ) || ReferenceEquals( recipient, target ))
			&& (prior?.Invoke( recipient ) ?? true) && Eligible();
	}

	private void NotifyChatTimeout( Connection sender, Session session, DateTimeOffset expiry )
	{
		if ( !RoleplayChatHost() || !CurrentChatOwner( sender ) || sessions[sender.Id] != session ) return;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) ) return;
		var feedback = FeedbackFor( sender, session );
		if ( feedback.LastTimeoutNotice is double last && now - last < 10 ) return;
		feedback.LastTimeoutNotice = now;
		var account = sender.SteamId.Value;
		var french = feedback.French;
		var hint = french
			? " rp_help → Communication → Vérifier ma suspension de discussion."
			: " rp_help → Communication → Check my chat timeout.";
		ReplyIfCurrent( sender, ChatTimeoutText( expiry, french ) + hint, () =>
			RoleplayChatHost() && sender.SteamId.Value == account && ReferenceEquals( session.Owner, sender )
			&& ReferenceEquals( sessions.GetValueOrDefault( sender.Id ), session )
			&& ReferenceEquals( AsideFeedback( session ), feedback ) && feedback.French == french
			&& feedback.LastTimeoutNotice == now && chatTimeouts.ActiveUntil( account, DateTimeOffset.UtcNow ) == expiry );
	}

	private bool BeginChatPreference( Connection caller, bool? french, out Session session )
	{
		session = null;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !CurrentChatOwner( caller ) ) return false;
		session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !RoleplayChatHost() ) return false;
		var settings = RpConfig.Current;
		if ( !chatLoaded ) LoadChatPolicy();
		if ( !RoleplayChatHost() || !ReferenceEquals( settings, RpConfig.Current ) || !CurrentChatOwner( caller )
			|| sessions[caller.Id] != session ) return false;
		if ( french.HasValue ) FeedbackFor( caller, session ).French = french.Value;
		return true;
	}

	private ChatFeedback AsideFeedback( Session session ) =>
		session.Owner is { } owner && chatFeedback.TryGetValue( owner.Id, out var feedback )
			&& ReferenceEquals( feedback.Admission, session ) ? feedback : null;

	private int AsideDuration( Session session ) => AsideFeedback( session )?.AsideDuration ?? 0;

	private void ClearAsideReception( Session session )
	{
		session.AcceptAsides = false;
		session.AsidesStartedAt = null;
		if ( AsideFeedback( session ) is { } feedback ) feedback.AsideDuration = 0;
	}

	private double? lastAsideTime;

	private bool SampleAsideTime( out double now )
	{
		now = RealTime.NowDouble;
		if ( double.IsFinite( now ) && now >= 0 && (lastAsideTime is null || now >= lastAsideTime.Value) )
		{
			lastAsideTime = now;
			return true;
		}

		// All timed windows share the same host clock. Never revive one after rollback.
		foreach ( var peer in sessions.Values )
			if ( peer.AsidesStartedAt.HasValue ) ClearAsideReception( peer );
		lastAsideTime = null;
		return false;
	}

	private bool AsideReceptionActive( Session session, RoleplayChatPolicy policy, out int remaining )
	{
		remaining = 0;
		if ( !session.AcceptAsides || !policy.AllowAsides ) return false;
		if ( session.AsidesStartedAt is null && policy.AsideReceptionSeconds == 0 ) return true;
		var duration = AsideDuration( session );
		if ( duration > 0 && session.AsidesStartedAt is double start && SampleAsideTime( out var now ) )
		{
			var elapsed = now - start;
			if ( elapsed >= 0 && elapsed < duration )
			{
				remaining = (int)Math.Ceiling( duration - elapsed );
				return true;
			}
		}
		ClearAsideReception( session );
		return false;
	}

	private void ShowAsideWindow( Connection caller, Guid request ) =>
		ShowAsideReception( caller, null, false, request: request );

	private void ShowAsideReception( Connection caller, bool? enabled, bool french, bool minuteOnly = false, Guid? request = null )
	{
		if ( caller is null || request == Guid.Empty ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		// Withdrawal is immediate even if the reply is throttled or chat was disabled.
		if ( enabled == false && Application.IsDedicatedServer && Networking.IsHost && CurrentChatOwner( caller ) )
			ClearAsideReception( sessions[recipient] );
		if ( request.HasValue && (loadingChat || RpConfig.Current is null) ) return;
		// A typed read leaves the feedback language alone. A change uses one throttle slot for both operations.
		bool? language = request.HasValue && !enabled.HasValue ? null : french;
		if ( !BeginChatPreference( caller, language, out var session ) || caller.Id != recipient || caller.SteamId.Value != account ) return;
		var policy = chatConfig.Current;
		var settings = RpConfig.Current;
		bool CurrentRecipient() => !loadingChat && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( policy, chatConfig.Current ) && caller.Id == recipient && caller.SteamId.Value == account
			&& RoleplayChatHost() && CurrentChatOwner( caller ) && ReferenceEquals( sessions[recipient], session );

		if ( !policy.AllowAsides )
		{
			if ( enabled.HasValue || !request.HasValue ) ClearAsideReception( session );
		}
		else if ( enabled == true )
		{
			ClearAsideReception( session );
			var duration = policy.AsideReceptionSeconds;
			if ( minuteOnly && (duration == 0 || duration > 60) ) duration = 60;
			if ( duration == 0 ) session.AcceptAsides = true;
			else if ( SampleAsideTime( out var now ) )
			{
				if ( !CurrentRecipient() ) return;
				FeedbackFor( caller, session ).AsideDuration = duration;
				session.AsidesStartedAt = now;
				session.AcceptAsides = true;
			}
		}
		if ( request is Guid nonce )
		{
			if ( !CurrentRecipient() ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				// Observe consent at delivery, including an expiry or withdrawal since the change.
				if ( !CurrentRecipient() ) return;
				var seconds = policy.AllowAsides ? 0 : -2;
				if ( AsideReceptionActive( session, policy, out var left ) )
					seconds = left > 0 ? left : -1;
				if ( CurrentRecipient() ) ReceiveAsideWindow( recipient, nonce, seconds );
			}
			return;
		}
		void ReplyAsideStatus( string message, int seconds )
		{
			var allowed = policy.AllowAsides;
			var accepted = session.AcceptAsides;
			var started = session.AsidesStartedAt;
			var duration = AsideDuration( session );
			bool CurrentWindow()
			{
				if ( Scene != scene || !CurrentRecipient() || allowed != policy.AllowAsides || accepted != session.AcceptAsides
					|| started != session.AsidesStartedAt || duration != AsideDuration( session ) ) return false;
				if ( seconds == 0 ) return true;
				// Validation must not sample the shared clock through its cleanup path.
				var now = RealTime.NowDouble;
				if ( started is not double start || !double.IsFinite( now ) || now < start || now < lastAsideTime ) return false;
				return Math.Ceiling( duration - (now - start) ) == seconds;
			}
			ReplyIfCurrent( caller, message, CurrentWindow );
		}
		if ( !policy.AllowAsides )
		{
			ReplyAsideStatus( french ? "Apartés indisponibles." : "Asides unavailable.", 0 );
			return;
		}
		var active = AsideReceptionActive( session, policy, out var remaining );
		var status = active
			? (french ? "Réception des apartés activée." : "Aside reception on.")
			: (french ? "Réception des apartés désactivée." : "Aside reception off.");
		if ( remaining > 0 ) status += french ? $" Temps restant : {remaining} s." : $" {remaining}s remaining.";
		ReplyAsideStatus( status, remaining );
	}

	private void ShowChatTimeRemaining( Connection caller, Guid request )
	{
		// A typed read must not bootstrap settings or change the caller's feedback language.
		if ( request == Guid.Empty || RpConfig.Current is null ) return;
		ReadOwnChatTimeout( caller, null, request );
	}

	private void ShowMyChatTimeout( Connection caller, bool french ) =>
		ReadOwnChatTimeout( caller, french, Guid.Empty );

	private void ReadOwnChatTimeout( Connection caller, bool? french, Guid request )
	{
		if ( loadingChat || caller is null ) return;
		var scene = Scene;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var settings = RpConfig.Current;
		if ( !BeginChatPreference( caller, french, out var session ) ) return;
		settings ??= RpConfig.Current;
		bool CurrentViewer() => !loadingChat && Scene == scene && RoleplayChatHost()
			&& ReferenceEquals( settings, RpConfig.Current ) && caller.Id == recipient && caller.SteamId.Value == account
			&& CurrentChatOwner( caller ) && ReferenceEquals( sessions[recipient], session );
		if ( !CurrentViewer() ) return;

		var sampledAt = DateTimeOffset.UtcNow;
		var until = chatTimeouts.ActiveUntil( account, sampledAt );
		bool CurrentTimeout( DateTimeOffset now ) => CurrentViewer() && now >= sampledAt
			&& chatTimeouts.ActiveUntil( account, now ) == until;
		if ( french is bool language )
		{
			ReplyIfCurrent( caller, ChatTimeoutStatusText( until, language ), () => CurrentTimeout( DateTimeOffset.UtcNow ) );
			return;
		}
		using ( Rpc.FilterInclude( caller ) )
		{
			var now = DateTimeOffset.UtcNow;
			if ( !CurrentTimeout( now ) ) return;
			var seconds = until is { } end ? 1L + ((end - now).Ticks - 1L) / TimeSpan.TicksPerSecond : 0L;
			ReceiveChatTimeRemaining( recipient, request, seconds );
		}
	}

	private static string ChatTimeoutStatusText( DateTimeOffset? effective, bool french ) =>
		effective is { } expiry
			? ChatTimeoutText( expiry, french )
			: french ? "Aucune restriction temporaire de discussion publique." : "No active public chat timeout.";

	private static string ChatDeadline( DateTimeOffset expiry ) =>
		expiry.ToString( "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", System.Globalization.CultureInfo.InvariantCulture );

	private static string ChatTimeoutText( DateTimeOffset expiry, bool french )
	{
		var deadline = ChatDeadline( expiry );
		return french ? $"Discussion publique suspendue jusqu’au {deadline} (UTC)."
			: $"Public chat paused until {deadline} (UTC).";
	}

	private int YellRemainingMilliseconds( Connection caller, Session session, RoleplayChatPolicy policy )
	{
		if ( policy.YellRange == 0 || !LiveChatPlayer( FindLivePlayer( caller ), caller ) ) return -1;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now < 0 || chatTimeouts.IsTimedOut( caller.SteamId.Value, DateTimeOffset.UtcNow ) )
			return -1;

		// Both send gates must have elapsed. Compare in the same units as the send path before rounding.
		var remaining = 0;
		if ( session.LastChatAt is double last )
		{
			var elapsedMs = (now - last) * 1000;
			if ( !double.IsFinite( elapsedMs ) || elapsedMs < 0 ) return -1;
			if ( !policy.CooldownElapsed( elapsedMs ) )
				remaining = (int)Math.Ceiling( policy.MessageCooldownMilliseconds - elapsedMs );
		}
		if ( session.LastYellAt is double lastYell )
		{
			var elapsed = now - lastYell;
			if ( !double.IsFinite( elapsed ) || elapsed < 0 ) return -1;
			if ( elapsed < policy.YellCooldownSeconds )
			{
				var yellMs = (int)Math.Ceiling( policy.YellCooldownSeconds * 1000 - elapsed * 1000 );
				remaining = Math.Max( remaining, Math.Max( 1, yellMs ) );
			}
		}
		return remaining;
	}

	private void ShowChatReach( Connection caller, Guid request, bool yellOnly = false )
	{
		if ( request == Guid.Empty || loadingChat || caller is null || !RoleplayChatHost() ) return;
		SendChatReach( caller, request, yellOnly, null );
	}

	private void ShowChatRanges( Connection caller, bool french )
	{
		if ( loadingChat || caller is null ) return;
		SendChatReach( caller, Guid.Empty, false, french );
	}

	private void SendChatReach( Connection caller, Guid request, bool yellOnly, bool? language )
	{
		var scene = Scene;
		var settings = RpConfig.Current;
		var recipient = caller.Id;
		var account = caller.SteamId.Value;
		var prior = chatLoaded ? chatConfig.Current : null;
		if ( !BeginChatPreference( caller, language, out var session ) ) return;
		settings ??= RpConfig.Current;
		var policy = chatConfig.Current;
		if ( prior != null && !ReferenceEquals( prior, policy ) ) return;

		bool CanReply() => !loadingChat && Scene == scene && RoleplayChatHost()
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( policy, chatConfig.Current )
			&& caller.Id == recipient && caller.SteamId.Value == account && CurrentChatOwner( caller )
			&& ReferenceEquals( sessions[recipient], session );
		if ( !CanReply() ) return;
		if ( language is bool french )
		{
			var ranges = DescribeChatRanges( policy, french );
			ReplyIfCurrent( caller, ranges, CanReply );
			return;
		}
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CanReply() ) return;
			if ( yellOnly )
			{
				var remaining = YellRemainingMilliseconds( caller, session, policy );
				if ( CanReply() ) ReceiveYellAvailability( recipient, request, policy.YellRange, remaining );
			}
			else
				ReceiveChatReach( recipient, request, policy.ProximityRange, policy.WhisperRange, policy.YellRange, policy.TeamRange );
		}
	}

	private static string DescribeChatRanges( RoleplayChatPolicy policy, bool french )
	{
		var whisper = policy.WhisperRange > 0
			? (french ? $"{policy.WhisperRange} unités" : $"{policy.WhisperRange} units")
			: (french ? "désactivé" : "off");
		var ranges = french ? $"Discussion de proximité : {policy.ProximityRange} unités | /whisper : {whisper}"
			: $"Nearby chat: {policy.ProximityRange} units | /whisper: {whisper}";
		if ( policy.AllowLocalActions ) ranges += french ? " | /me : activé" : " | /me: on";
		if ( policy.AllowSceneDescriptions ) ranges += french ? " | /do : activé" : " | /do: on";
		if ( policy.YellRange > 0 )
			ranges += french ? $" | /yell : {policy.YellRange} unités, délai de {policy.YellCooldownSeconds} s"
				: $" | /yell: {policy.YellRange} units, {policy.YellCooldownSeconds}s cooldown";
		var team = policy.TeamRange > 0
			? (french ? $"{policy.TeamRange} unités" : $"{policy.TeamRange} units")
			: (french ? "tout le métier" : "job-wide");
		ranges += french ? $" | /team : {team}" : $" | /team: {team}";
		return ranges;
	}
}
