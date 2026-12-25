public sealed partial class GameManager
{
	/// <summary>Set a session name only while the current character is unnamed.</summary>
	public static void SetFirstCharacterName( string draft, bool french ) =>
		Current?.RequestFirstCharacterName( draft, french );

	[Rpc.Host]
	private void RequestFirstCharacterName( string draft, bool french )
	{
#if SERVER
		SetFirstCharacterName( Rpc.Caller, draft, french );
#endif
	}

	/// <summary>Rename only if the session still has the exact RP name shown on the private card.</summary>
	public static void RenameDisplayedCharacter( string expected, string draft, bool french ) =>
		Current?.RequestDisplayedCharacterRename( expected, draft, french );

	[Rpc.Host]
	private void RequestDisplayedCharacterRename( string expected, string draft, bool french )
	{
#if SERVER
		RenameDisplayedCharacter( Rpc.Caller, expected, draft, french );
#endif
	}

	/// <summary>Submit a literal character name for this session.</summary>
	public static void SubmitCharacterName( string draft, bool french ) => Current?.RequestCharacterNameSubmit( draft, french );

	[Rpc.Host]
	private void RequestCharacterNameSubmit( string draft, bool french )
	{
#if SERVER
		ChangeCharacterName( Rpc.Caller, draft ?? string.Empty, false, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, Guid> NameClearReviewReply;
#endif

	/// <summary>Review clearing the displayed name. Only a matching current name can issue a version.</summary>
	internal static void ReadDisplayedNameClearReview( string expected, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestDisplayedNameClearReview( expected, request );
	}

	[Rpc.Host]
	private void RequestDisplayedNameClearReview( string expected, Guid request )
	{
#if SERVER
		SendNameClearReview( Rpc.Caller, request, expected ?? string.Empty );
#endif
	}

	internal static void ReadNameClearReview( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNameClearReview( request );
	}

	[Rpc.Host]
	private void RequestNameClearReview( Guid request )
	{
#if SERVER
		SendNameClearReview( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNameClearReview( Guid recipient, Guid request, Guid version )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		NameClearReviewReply?.Invoke( request, version );
#endif
	}

	internal static void AbandonNameClear( Guid version )
	{
		if ( version != Guid.Empty ) Current?.RequestNameClearAbandon( version );
	}

	[Rpc.Host]
	private void RequestNameClearAbandon( Guid version )
	{
#if SERVER
		AbandonNameClear( Rpc.Caller, version );
#endif
	}

	internal static void ConfirmNameClear( Guid version, bool french )
	{
		if ( version != Guid.Empty ) Current?.RequestNameClearConfirmation( version, french );
	}

	[Rpc.Host]
	private void RequestNameClearConfirmation( Guid version, bool french )
	{
#if SERVER
		ConfirmNameClear( Rpc.Caller, version, french );
#endif
	}

	/// <summary>Explicitly clear this session's character name if allowed.</summary>
	public static void ClearCharacterName( bool french ) => Current?.RequestCharacterNameClear( french );

	[Rpc.Host]
	private void RequestCharacterNameClear( bool french )
	{
#if SERVER
		ChangeCharacterName( Rpc.Caller, null, true, french );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, int> NameDraftReply;
#endif

	internal static void ReadNameDraft( string draft, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNameDraft( draft ?? string.Empty, request );
	}

	[Rpc.Host]
	private void RequestNameDraft( string draft, Guid request )
	{
#if SERVER
		ReadCharacterNamePolicy( Rpc.Caller, false, draft ?? string.Empty, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNameDraft( Guid recipient, Guid request, string status, int waitSeconds )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		if ( status is "unavailable" or "reserved" )
		{
			if ( waitSeconds != -1 ) return;
		}
		else if ( waitSeconds < 0 || status is not ("words" or "unchanged" or "taken" or "available" or "invalid") ) return;
		NameDraftReply?.Invoke( request, status, waitSeconds );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, bool, int> IdentifyPreferenceReply;
#endif

	internal static void ReadIdentifyPreference( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIdentifyPreference( request );
	}

	[Rpc.Host]
	private void RequestIdentifyPreference( Guid request )
	{
#if SERVER
		SendIdentifyPreference( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveIdentifyPreference( Guid recipient, Guid request, string mode, bool hidden, int range )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) ) return;
		if ( mode == "unavailable" )
		{
			if ( hidden || range != 0 ) return;
		}
		else if ( range is < 1 or > 320 || (mode != "default" && mode != (hidden ? "hide" : "show")) ) return;
		IdentifyPreferenceReply?.Invoke( request, mode, hidden, range );
#endif
	}

	/// <summary>Check one exact draft privately. Availability does not reserve the name.</summary>
	public static void CheckCharacterName( string draft, bool french ) => Current?.RequestCharacterNameCheck( draft, french );

	[Rpc.Host]
	private void RequestCharacterNameCheck( string draft, bool french )
	{
#if SERVER
		ReadCharacterNamePolicy( Rpc.Caller, french, draft ?? string.Empty );
#endif
	}

	/// <summary>Read session naming rules and the remaining rename delay privately.</summary>
	public static void ReadCharacterNameRules( bool french ) => Current?.RequestCharacterNameRules( french );

	[Rpc.Host]
	private void RequestCharacterNameRules( bool french )
	{
#if SERVER
		ShowCharacterNameRules( Rpc.Caller, french );
#endif
	}

#if !SERVER
	/// <summary>
	/// Result of <see cref="RequestCharacterNameChange"/>: request, accepted, reason when refused (None when accepted) and
	/// the remaining wait in milliseconds for <see cref="DarkRPNext.DrnNameRefusal.Cooldown"/>. The same English text still
	/// goes to Private replies.
	/// </summary>
	internal static event Action<Guid, bool, DarkRPNext.DrnNameRefusal, int> CharacterNameResult;
#endif

	/// <summary>
	/// Set the first character name (<paramref name="expected"/> empty) or rename the exact name shown on the card, with a
	/// structured <c>CharacterNameResult</c>. Same host rules as <see cref="SetFirstCharacterName(string, bool)"/> and
	/// <see cref="RenameDisplayedCharacter(string, string, bool)"/>. False when nothing was sent.
	/// </summary>
	internal static bool RequestCharacterNameChange( Guid request, string expected, string draft )
	{
		if ( request == Guid.Empty || draft is not { Length: > 0 and <= 32 } || (expected?.Length ?? 0) > 32
			|| Current is not { } manager ) return false;
		manager.CharacterNameChangeRequest( request, expected ?? string.Empty, draft );
		return true;
	}

	[Rpc.Host]
	private void CharacterNameChangeRequest( Guid request, string expected, string draft )
	{
#if SERVER
		ChangeCharacterNameReviewed( Rpc.Caller, request, expected ?? string.Empty, draft ?? string.Empty );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCharacterNameResult( Guid recipient, Guid request, bool accepted, int code, int waitMs )
	{
#if !SERVER
		if ( request == Guid.Empty || !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) || waitMs < 0
			|| !Enum.IsDefined( (DarkRPNext.DrnNameRefusal)code ) || accepted != (code == 0) ) return;
		CharacterNameResult?.Invoke( request, accepted, (DarkRPNext.DrnNameRefusal)code, waitMs );
#endif
	}
}

namespace DarkRPNext
{
	/// <summary>Why the host refused a character name (GameManager.CharacterNameResult).</summary>
	public enum DrnNameRefusal
	{
		None = 0,
		/// <summary>Another character already uses this name, or it is reserved.</summary>
		Taken = 1,
		/// <summary>The name breaks the naming rules (length, letters, two words).</summary>
		Invalid = 2,
		/// <summary>Too soon after the last rename; the event carries the remaining wait in milliseconds.</summary>
		Cooldown = 3,
		/// <summary>Names are off on this server, or the card is out of date (a name is already set, or it changed).</summary>
		NotAllowed = 4,
		/// <summary>Not applied for another reason (profile not ready, request superseded).</summary>
		Unavailable = 5,
	}
}
