public sealed partial class GameManager
{
	/// <summary>Request the caller's remaining public chat timeout in whole seconds, rounded up.</summary>
	public static void ReadChatTimeRemaining( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestChatTimeRemaining( request );
	}

	[Rpc.Host]
	private void RequestChatTimeRemaining( Guid request )
	{
#if SERVER
		ShowChatTimeRemaining( Rpc.Caller, request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, long> ChatTimeRemainingReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveChatTimeRemaining( Guid recipient, Guid request, long seconds )
	{
#if !SERVER
		if ( request != Guid.Empty && seconds >= 0 && HasLocalRecipient( recipient ) )
			ChatTimeRemainingReply?.Invoke( request, seconds );
#endif
	}

	/// <summary>Privately check the caller's public chat timeout and active UTC deadline.</summary>
	public static void ReadMyChatTimeout( bool french ) => Current?.RequestMyChatTimeout( french );

	[Rpc.Host]
	private void RequestMyChatTimeout( bool french )
	{
#if SERVER
		ShowMyChatTimeout( Rpc.Caller, french );
#endif
	}

	/// <summary>Check the caller's current yell range and cooldown without sending chat.</summary>
	public static void ReadYellAvailability( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestYellAvailability( request );
	}

	[Rpc.Host]
	private void RequestYellAvailability( Guid request )
	{
#if SERVER
		ShowChatReach( Rpc.Caller, request, yellOnly: true );
#endif
	}

#if !SERVER
	/// <summary>Request, range in units (0 disabled), remaining ms (-1 unavailable, 0 cooldown elapsed).</summary>
	internal static event Action<Guid, int, int> YellAvailabilityReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveYellAvailability( Guid recipient, Guid request, int range, int remainingMs )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || range is < 0 or > 5000
			|| remainingMs is < -1 or > 120000 || (range == 0 && remainingMs != -1) ) return;
		YellAvailabilityReply?.Invoke( request, range, remainingMs );
#endif
	}

	/// <summary>Read the host's chat ranges in world units without sending a message.</summary>
	public static void ReadChatReach( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestChatReach( request );
	}

	[Rpc.Host]
	private void RequestChatReach( Guid request )
	{
#if SERVER
		ShowChatReach( Rpc.Caller, request );
#endif
	}

#if !SERVER
	/// <summary>Request, nearby, whisper, yell and team. Zero disables whisper or yell. Zero team is job-wide.</summary>
	internal static event Action<Guid, int, int, int, int> ChatReachReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveChatReach( Guid recipient, Guid request, int nearby, int whisper, int yell, int team )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || nearby is < 1 or > 5000
			|| whisper < 0 || whisper > nearby || (yell != 0 && yell <= nearby) || yell > 5000
			|| team is < 0 or > 5000 ) return;
		ChatReachReply?.Invoke( request, nearby, whisper, yell, team );
#endif
	}

	/// <summary>Request the host's current nearby and whisper distances without sending chat.</summary>
	public static void ReadChatRanges( bool french ) => Current?.RequestChatRanges( french );

	[Rpc.Host]
	private void RequestChatRanges( bool french )
	{
#if SERVER
		ShowChatRanges( Rpc.Caller, french );
#endif
	}

	/// <summary>Opt into or out of nearby asides for this session only.</summary>
	public static void SetAsideReception( bool enabled, bool french ) => Current?.RequestAsideReception( enabled, french );

	/// <summary>Change reception and receive the resulting window privately through AsideWindowReply.</summary>
	public static void SetAsideReception( bool enabled, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestAsideChange( enabled, french, false, request );
	}

	/// <summary>Receive nearby private asides for up to one minute, respecting shorter host limits.</summary>
	public static void AcceptAsidesForMinute( bool french ) => Current?.RequestMinuteAsides( french );

	/// <summary>Request up to a minute of reception and receive the actual window through AsideWindowReply.</summary>
	public static void AcceptAsidesForMinute( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestAsideChange( true, french, true, request );
	}

	[Rpc.Host]
	private void RequestAsideChange( bool enabled, bool french, bool minuteOnly, Guid request )
	{
#if SERVER
		if ( request == Guid.Empty || (minuteOnly && !enabled) ) return;
		ShowAsideReception( Rpc.Caller, enabled, french, minuteOnly, request );
#endif
	}

	[Rpc.Host]
	private void RequestMinuteAsides( bool french )
	{
#if SERVER
		ShowAsideReception( Rpc.Caller, true, french, minuteOnly: true );
#endif
	}

	/// <summary>Read personal aside reception without changing consent or renewing a window.</summary>
	public static void ReadAsideWindow( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestAsideWindow( request );
	}

	[Rpc.Host]
	private void RequestAsideWindow( Guid request )
	{
#if SERVER
		ShowAsideWindow( Rpc.Caller, request );
#endif
	}

#if !SERVER
	/// <summary>Seconds remaining rounded up, 0 off, -1 no deadline, -2 unavailable.</summary>
	internal static event Action<Guid, int> AsideWindowReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveAsideWindow( Guid recipient, Guid request, int seconds )
	{
#if !SERVER
		if ( request != Guid.Empty && seconds is >= -2 and <= 3600 && HasLocalRecipient( recipient ) )
			AsideWindowReply?.Invoke( request, seconds );
#endif
	}

	/// <summary>Privately check the caller's own aside preference.</summary>
	public static void ReadAsideReception( bool french ) => Current?.RequestAsideStatus( french );

	[Rpc.Host]
	private void RequestAsideReception( bool enabled, bool french )
	{
#if SERVER
		ShowAsideReception( Rpc.Caller, enabled, french );
#endif
	}

	[Rpc.Host]
	private void RequestAsideStatus( bool french )
	{
#if SERVER
		ShowAsideReception( Rpc.Caller, null, french );
#endif
	}
}
