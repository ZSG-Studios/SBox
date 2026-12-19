public sealed partial class GameManager
{
	/// <summary>Review a session (0), two-minute or ten-minute grant. An empty token means unavailable.</summary>
	public static void ReviewGuestGrant( string id, string account, int minutes, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGuestGrantReview( id, account, minutes, request );
	}

	[Rpc.Host]
	private void RequestGuestGrantReview( string id, string account, int minutes, Guid request )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( HandleGuestGrantReview( caller, id, account, minutes, request ) is not { } reply ) return;
		using ( Rpc.FilterInclude( caller ) )
			if ( ReferenceEquals( GarageSession( caller ), reply.Session ) )
				ReceiveGuestGrantReview( reply.Recipient, request, reply.Token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGuestGrantReview( Guid recipient, Guid request, Guid token )
	{
#if !SERVER
		if ( request != Guid.Empty && Connection.Local?.Id == recipient && HasLocalRecipient( recipient ) )
			GuestGrantReviewReply?.Invoke( request, token );
#endif
	}

	/// <summary>Confirm the same recipient, vehicle and duration within ten seconds using a fresh request.</summary>
	public static void ConfirmGuestGrant( string id, string account, int minutes, Guid token, Guid request )
	{
		if ( request != Guid.Empty ) Current?.ConfirmPersonalGuestGrant( id, account, minutes, token, request );
	}

	[Rpc.Host]
	private void ConfirmPersonalGuestGrant( string id, string account, int minutes, Guid token, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, account, false, request, grantToken: token, grantMinutes: minutes );
#endif
	}

	/// <summary>Share one assigned driver seat. Revoke with an empty account and use a fresh request ID.</summary>
	public static void RequestGarageGuest( string id, string account, bool revoke, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPersonalGarageGuest( id, account, revoke, request );
	}

	/// <summary>Review one active vehicle pass privately. A nonempty token is valid for at most 30 seconds.</summary>
	public static void ReviewActiveGuest( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestActiveGuestReview( id, request );
	}

	[Rpc.Host]
	private void RequestActiveGuestReview( string id, Guid request )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( HandleActiveGuestReview( caller, id, request ) is { } reply )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveActiveGuestReview( reply.Recipient, request, reply.Id, reply.Token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveActiveGuestReview( Guid recipient, Guid request, string id, Guid token )
	{
#if !SERVER
		if ( request != Guid.Empty && HasLocalRecipient( recipient ) )
			ActiveGuestReviewReply?.Invoke( request, id, token );
#endif
	}

	/// <summary>Confirm only the reviewed pass with a fresh request ID. Listen for GarageGuestReply.</summary>
	public static void ConfirmActiveGuestRevoke( string id, Guid token, Guid request )
	{
		if ( request != Guid.Empty ) Current?.ConfirmPersonalActiveGuestRevoke( id, token, request );
	}

	[Rpc.Host]
	private void ConfirmPersonalActiveGuestRevoke( string id, Guid token, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, true, request, activeOnly: true, reviewToken: token );
#endif
	}

	/// <summary>Review one parked pass privately. A nonempty token is valid for at most 30 seconds.</summary>
	public static void ReviewParkedGuest( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestParkedGuestReview( id, request );
	}

	[Rpc.Host]
	private void RequestParkedGuestReview( string id, Guid request )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( HandleParkedGuestReview( caller, id, request ) is { } reply )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveParkedGuestReview( reply.Recipient, request, reply.Id, reply.Token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveParkedGuestReview( Guid recipient, Guid request, string id, Guid token )
	{
#if !SERVER
		if ( request != Guid.Empty && HasLocalRecipient( recipient ) )
			ParkedGuestReviewReply?.Invoke( request, id, token );
#endif
	}

	/// <summary>Confirm only the reviewed pass with a fresh request ID. Listen for GarageGuestReply.</summary>
	public static void ConfirmParkedGuestRevoke( string id, Guid token, Guid request )
	{
		if ( request != Guid.Empty ) Current?.ConfirmPersonalParkedGuestRevoke( id, token, request );
	}

	[Rpc.Host]
	private void ConfirmPersonalParkedGuestRevoke( string id, Guid token, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, true, request, parkedOnly: true, reviewToken: token );
#endif
	}

	/// <summary>Withdraw this session's driver pass for one parked car without changing its lock.</summary>
	public static void RevokeParkedGuest( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RevokePersonalParkedGuest( id, request );
	}

	[Rpc.Host]
	private void RevokePersonalParkedGuest( string id, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, true, request, parkedOnly: true );
#endif
	}

	/// <summary>Share one assigned driver seat for ten minutes at most, within the current sessions.</summary>
	public static void RequestTimedGarageGuest( string id, string account, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPersonalTimedGarageGuest( id, account, request );
	}

	[Rpc.Host]
	private void RequestPersonalTimedGarageGuest( string id, string account, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, account, false, request, timed: true );
#endif
	}

	/// <summary>Share one assigned driver seat for at most two minutes. Success replies with short_granted.</summary>
	public static void RequestShortGarageGuest( string id, string account, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPersonalShortGarageGuest( id, account, request );
	}

	[Rpc.Host]
	private void RequestPersonalShortGarageGuest( string id, string account, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, account, false, request, timed: true, shortPass: true );
#endif
	}

	/// <summary>Review one lock change without applying it. A nonempty token lasts at most ten seconds.</summary>
	public static void ReviewGuestLock( string id, bool locked, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGuestLockReview( id, locked, request );
	}

	[Rpc.Host]
	private void RequestGuestLockReview( string id, bool locked, Guid request )
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( HandleGuestLockReview( caller, id, locked, request ) is not { } reply ) return;
		using ( Rpc.FilterInclude( caller ) )
			if ( ReferenceEquals( GarageSession( caller ), reply.Session ) )
				ReceiveGuestLockReview( reply.Recipient, request, reply.Id, locked, reply.Token );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGuestLockReview( Guid recipient, Guid request, string id, bool locked, Guid token )
	{
#if !SERVER
		if ( request != Guid.Empty && Connection.Local?.Id == recipient && HasLocalRecipient( recipient ) )
			GuestLockReviewReply?.Invoke( request, id, locked, token );
#endif
	}

	/// <summary>Consume the matching review with a fresh request ID. Listen for GarageGuestReply.</summary>
	public static void ConfirmGuestLock( string id, bool locked, Guid token, Guid request )
	{
		if ( request != Guid.Empty ) Current?.ConfirmPersonalGuestLock( id, locked, token, request );
	}

	[Rpc.Host]
	private void ConfirmPersonalGuestLock( string id, bool locked, Guid token, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, false, request, guestLock: locked, lockToken: token );
#endif
	}

	/// <summary>Pause or resume guest entry on one assigned driver seat without issuing a pass.</summary>
	public static void SetGarageGuestLock( string id, bool locked, Guid request )
	{
		if ( request != Guid.Empty ) Current?.SetPersonalGarageGuestLock( id, locked, request );
	}

	[Rpc.Host]
	private void SetPersonalGarageGuestLock( string id, bool locked, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, false, request, guestLock: locked );
#endif
	}

	/// <summary>Withdraw this session's passes for one exact guest account across active and parked cars.</summary>
	public static void RevokeGarageDriver( string account, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RevokePersonalGarageDriver( account, request );
	}

	[Rpc.Host]
	private void RevokePersonalGarageDriver( string account, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, null, account, true, request, revokeDriver: true );
#endif
	}

	/// <summary>Revoke all guest passes issued by this session, including parked vehicles. Occupants stay seated.</summary>
	public static void RevokeGarageGuests( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RevokePersonalGarageGuests( request );
	}

	[Rpc.Host]
	private void RevokePersonalGarageGuests( Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, null, null, true, request, revokeAll: true );
#endif
	}

	/// <summary>Return only the borrowed pass identified by the private list's lowercase N grant reference.</summary>
	public static void ReturnGaragePass( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.ReturnPersonalGaragePass( id, request );
	}

	[Rpc.Host]
	private void ReturnPersonalGaragePass( string id, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, false, request, returnOne: true );
#endif
	}

	/// <summary>Review only live timed borrowed passes using the existing return confirmation.</summary>
	public static void ReadTimedPassReturn( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestTimedPassReturnReview( request );
	}

	[Rpc.Host]
	private void RequestTimedPassReturnReview( Guid request )
	{
#if SERVER
		HandleTimedPassReturnReview( Rpc.Caller, request );
#endif
	}

	/// <summary>Review only session-length borrowed passes. Use BorrowedReturnReply and ConfirmBorrowedReturn.</summary>
	public static void ReadSessionPassReturn( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestSessionPassReturnReview( request );
	}

	[Rpc.Host]
	private void RequestSessionPassReturnReview( Guid request )
	{
#if SERVER
		HandleSessionPassReturnReview( Rpc.Caller, request );
#endif
	}

	/// <summary>Review borrowed passes privately for ten seconds. An empty token and zero count mean none.</summary>
	public static void ReadBorrowedReturn( Guid request )
	{
#if !SERVER
		if ( TryAnswerDevPassReview( request, issued: false ) ) return;
#endif
		if ( request != Guid.Empty ) Current?.RequestBorrowedReturnReview( request );
	}

	[Rpc.Host]
	private void RequestBorrowedReturnReview( Guid request )
	{
#if SERVER
		HandleBorrowedReturnReview( Rpc.Caller, request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, Guid, int> BorrowedReturnReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBorrowedReturn( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| count < 0 || (count == 0) != (token == Guid.Empty) ) return;
		BorrowedReturnReply?.Invoke( request, token, count );
#endif
	}

	/// <summary>Return only still-current reviewed passes. Use a fresh request ID and listen for GarageGuestReply.</summary>
	public static void ConfirmBorrowedReturn( Guid token, Guid request )
	{
		if ( token != Guid.Empty && request != Guid.Empty ) Current?.ConfirmPersonalBorrowedReturn( token, request );
	}

	[Rpc.Host]
	private void ConfirmPersonalBorrowedReturn( Guid token, Guid request )
	{
#if SERVER
		if ( token != Guid.Empty ) HandleGarageGuest( Rpc.Caller, null, null, false, request, returnAll: true, borrowedToken: token );
#endif
	}

	/// <summary>Forget only this review. All passes stay in place.</summary>
	public static void AbandonBorrowedReturn( Guid token )
	{
		if ( token != Guid.Empty ) Current?.AbandonPersonalBorrowedReturn( token );
	}

	[Rpc.Host]
	private void AbandonPersonalBorrowedReturn( Guid token )
	{
#if SERVER
		HandleAbandonBorrowedReturn( Rpc.Caller, token );
#endif
	}

	/// <summary>Review issued passes for one exact driver using the same issued review slot and reply.</summary>
	public static void ReadDriverRevocation( string account, Guid request )
	{
		if ( request != Guid.Empty && account?.Length == 17 ) Current?.RequestDriverRevocationReview( account, request );
	}

	[Rpc.Host]
	private void RequestDriverRevocationReview( string account, Guid request )
	{
#if SERVER
		HandleDriverRevocationReview( Rpc.Caller, account, request );
#endif
	}

	/// <summary>Review only live timed issued passes using the existing revocation confirmation.</summary>
	public static void ReadTimedPassRevocation( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestTimedPassRevocationReview( request );
	}

	[Rpc.Host]
	private void RequestTimedPassRevocationReview( Guid request )
	{
#if SERVER
		HandleTimedPassRevocationReview( Rpc.Caller, request );
#endif
	}

	/// <summary>Review only session-length issued passes. Use IssuedRevocationReply and ConfirmIssuedRevocation.</summary>
	public static void ReadSessionPassRevocation( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestSessionPassRevocationReview( request );
	}

	[Rpc.Host]
	private void RequestSessionPassRevocationReview( Guid request )
	{
#if SERVER
		HandleSessionPassRevocationReview( Rpc.Caller, request );
#endif
	}

	/// <summary>Review issued passes privately for ten seconds. An empty token and zero count mean none.</summary>
	public static void ReadIssuedRevocation( Guid request )
	{
#if !SERVER
		if ( TryAnswerDevPassReview( request, issued: true ) ) return;
#endif
		if ( request != Guid.Empty ) Current?.RequestIssuedRevocationReview( request );
	}

	[Rpc.Host]
	private void RequestIssuedRevocationReview( Guid request )
	{
#if SERVER
		HandleIssuedRevocationReview( Rpc.Caller, request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, Guid, int> IssuedRevocationReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveIssuedRevocation( Guid recipient, Guid request, Guid token, int count )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| count < 0 || (count == 0) != (token == Guid.Empty) ) return;
		IssuedRevocationReply?.Invoke( request, token, count );
#endif
	}

	/// <summary>Revoke only still-current reviewed passes. Use a fresh request ID and listen for GarageGuestReply.</summary>
	public static void ConfirmIssuedRevocation( Guid token, Guid request )
	{
		if ( token != Guid.Empty && request != Guid.Empty ) Current?.ConfirmPersonalIssuedRevocation( token, request );
	}

	[Rpc.Host]
	private void ConfirmPersonalIssuedRevocation( Guid token, Guid request )
	{
#if SERVER
		if ( token != Guid.Empty ) HandleGarageGuest( Rpc.Caller, null, null, true, request, revokeAll: true, issuedToken: token );
#endif
	}

	/// <summary>Forget only this review. All passes stay in place.</summary>
	public static void AbandonIssuedRevocation( Guid token )
	{
		if ( token != Guid.Empty ) Current?.AbandonPersonalIssuedRevocation( token );
	}

	[Rpc.Host]
	private void AbandonPersonalIssuedRevocation( Guid token )
	{
#if SERVER
		HandleAbandonIssuedRevocation( Rpc.Caller, token );
#endif
	}

	/// <summary>Return this session's borrowed driver passes without leaving a seat or withdrawing issued passes.</summary>
	public static void ReturnGaragePasses( Guid request )
	{
		if ( request != Guid.Empty ) Current?.ReturnPersonalGaragePasses( request );
	}

	[Rpc.Host]
	private void ReturnPersonalGaragePasses( Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, null, null, false, request, returnAll: true );
#endif
	}

	/// <summary>Ask privately whether this assignment has a current guest pass. No guest identity is returned.</summary>
	public static void RequestGarageGuestStatus( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPersonalGarageGuestStatus( id, request );
	}

	[Rpc.Host]
	private void RequestPersonalGarageGuestStatus( string id, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, null, false, request, statusOnly: true );
#endif
	}

	[Rpc.Host]
	private void RequestPersonalGarageGuest( string id, string account, bool revoke, Guid request )
	{
#if SERVER
		HandleGarageGuest( Rpc.Caller, id, account, revoke, request );
#endif
	}

#if !SERVER
	/// <summary>Compare by reference to invalidate local garage views after a private change notice.</summary>
	internal static object LocalGarageRevision { get; private set; } = new();

	private bool AcceptGarageChange( Guid recipient )
	{
		if ( recipient == Guid.Empty || !HasLocalRecipient( recipient ) ) return false;
		LocalGarageRevision = new object();
		return true;
	}

	internal static event Action<Guid, Guid> GuestGrantReviewReply;
	internal static event Action<Guid, string, bool, Guid> GuestLockReviewReply;
	internal static event Action<Guid, string, Guid> ActiveGuestReviewReply;
	internal static event Action<Guid, string, Guid> ParkedGuestReviewReply;
	internal static event Action<Guid, string> GarageGuestReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageAssignment( Guid recipient, bool received )
	{
#if !SERVER
		if ( !AcceptGarageChange( recipient ) ) return;
		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		var message = received
			? french ? "Un véhicule vous a été attribué dans le garage." : "A garage vehicle was assigned to you."
			: french ? "Un véhicule du garage ne vous est plus attribué." : "A garage vehicle is no longer assigned to you.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageGuestGrant( Guid recipient, int minutes, Guid returnReference )
	{
#if !SERVER
		if ( minutes is not (0 or 2 or 10) || !AcceptGarageChange( recipient ) ) return;
		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		var message = minutes == 0
			? french ? "Vous avez reçu un pass de conduite pour cette session." : "You received a driver pass for this session."
			: french ? $"Vous avez reçu un pass de conduite de {minutes} minutes." : $"You received a {minutes}-minute driver pass.";
		if ( returnReference != Guid.Empty )
			message += french
				? " Pour le rendre, ouvrez le Garage et choisissez « Return all »."
				: " To give it back, open the Garage and choose Return all.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageGuestRevoked( Guid recipient )
	{
#if !SERVER
		if ( !AcceptGarageChange( recipient ) ) return;
		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		var message = french ? "Un de vos pass de conduite a été révoqué." : "One of your driver passes was revoked.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGaragePassEnded( Guid recipient )
	{
#if !SERVER
		if ( !AcceptGarageChange( recipient ) ) return;
		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		var message = french ? "Un pass de conduite que vous avez accordé a pris fin." : "A driver pass you issued has ended.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageGuestReturned( Guid recipient )
	{
#if !SERVER
		if ( !AcceptGarageChange( recipient ) ) return;
		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		var message = french ? "Un invité a rendu un pass de conduite que vous lui aviez accordé."
			: "A guest returned a driver pass you issued.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageGuest( Guid recipient, Guid request, string status )
	{
#if !SERVER
		if ( request != Guid.Empty && HasLocalRecipient( recipient ) ) GarageGuestReply?.Invoke( request, status );
#endif
	}

#if !SERVER
	/// <summary>
	/// Editor dev session only (<see cref="DarkRPNext.DrnDevSession.Active"/>): a pass review (issued or borrowed) answers
	/// "none held" (empty token, zero count), so the Garage's pass cards show their empty state in editor play.
	/// Confirming still goes to the host. Never active on a dedicated server, in a SERVER build or outside the editor.
	/// </summary>
	private static bool TryAnswerDevPassReview( Guid request, bool issued )
	{
		if ( !DarkRPNext.DrnDevSession.Active || request == Guid.Empty ) return false;
		_ = AnswerDevPassReview( request, issued );
		return true;
	}

	private static async System.Threading.Tasks.Task AnswerDevPassReview( Guid request, bool issued )
	{
		await System.Threading.Tasks.Task.Delay( 150 );
		if ( !DarkRPNext.DrnDevSession.Active ) return;
		if ( issued ) IssuedRevocationReply?.Invoke( request, Guid.Empty, 0 );
		else BorrowedReturnReply?.Invoke( request, Guid.Empty, 0 );
	}
#endif
}
