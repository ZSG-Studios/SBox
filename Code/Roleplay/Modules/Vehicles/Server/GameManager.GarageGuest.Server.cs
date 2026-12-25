using DarkRPNext;

public sealed partial class GameManager
{
	private bool editingGarageGuest;

	private void ShowIncomingGaragePasses( Connection caller, bool? enabled, bool french, bool timedOnly = false,
		Guid request = default, bool shortOnly = false, bool pause = false, bool resume = false, bool readBreak = false,
		bool reset = false, bool readSource = false )
	{
		if ( (readBreak || readSource) && request == Guid.Empty ) return;
		if ( readBreak && readSource ) return;
		if ( (timedOnly && shortOnly) || (enabled.HasValue && (timedOnly || shortOnly)) ) return;
		GarageBindings.IncomingMode? desired = shortOnly ? GarageBindings.IncomingMode.ShortOnly
			: timedOnly ? GarageBindings.IncomingMode.TimedOnly
			: enabled == false ? GarageBindings.IncomingMode.Decline
			: enabled == true ? GarageBindings.IncomingMode.Allow : null;
		if ( (pause && resume) || ((pause || resume) && desired.HasValue) ) return;
		if ( reset && (desired.HasValue || pause || resume || request != Guid.Empty) ) return;
		if ( request != Guid.Empty && (desired.HasValue || pause || resume) ) return;
		if ( GarageSession( caller ) is not { } admission ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return;
		// A stricter preference applies immediately without sending a reply or moving the deadline.
		var throttled = now < session.NextRequest;
		if ( throttled && !pause && !reset && (!desired.HasValue || desired == GarageBindings.IncomingMode.Allow) ) return;
		var scene = Scene;
		if ( scene != Game.ActiveScene || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
			|| GarageBindings.Get( scene ) is not { } bindings
			|| !ReferenceEquals( GarageSession( caller ), admission ) ) return;
		var sourceSettings = readSource ? RpConfig.Current : null;
		if ( readSource && (sourceSettings is null || !sourceSettings.Enabled( "Vehicles" )
			|| !sourceSettings.Enabled( "Characters" )) ) return;
		int remaining;
		GarageBindings.IncomingMode? savedChoice = null;
		var choice = readBreak || readSource
			? bindings.SavedIncomingPreference( caller, admission, now, out remaining, out savedChoice )
			: bindings.IncomingPassPreference( caller, admission, now, out remaining, desired, throttled, pause, resume, reset );
		if ( throttled || !choice.HasValue || scene != Game.ActiveScene || GarageBindings.Get( scene ) != bindings
			|| !ReferenceEquals( GarageSession( caller ), admission ) ) return;
		session.NextRequest = now + 0.25;
		if ( request != Guid.Empty )
		{
			var mode = choice.Value switch
			{
				GarageBindings.IncomingMode.Allow => "all",
				GarageBindings.IncomingMode.TimedOnly => "timed",
				GarageBindings.IncomingMode.ShortOnly => "short",
				GarageBindings.IncomingMode.Decline => "none",
				_ => null
			};
			if ( mode is null ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( scene != Game.ActiveScene || GarageBindings.Get( scene ) != bindings
					|| !ReferenceEquals( GarageSession( caller ), admission ) ) return;
				if ( readSource )
				{
					if ( Scene != scene || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
						|| !ReferenceEquals( sourceSettings, RpConfig.Current ) ) return;
					ReceiveIncomingPassSource( caller.Id, request, mode, remaining, savedChoice.HasValue );
				}
				else if ( readBreak ) ReceiveIncomingBreak( caller.Id, request, remaining, mode );
				else ReceiveIncomingPassChoice( caller.Id, request, mode );
			}
			return;
		}
		var status = remaining > 0 ? IncomingPauseText( french, remaining ) : IncomingModeText( choice.Value, french );
		if ( !desired.HasValue && !pause && !resume )
		{
			if ( bindings.SavedIncomingPreference( caller, admission, now, out _, out var personal ) is not { } saved ) return;
			var source = personal.HasValue ? (french ? "choix personnel" : "personal choice")
				: (french ? "réglage par défaut du serveur" : "server default");
			status += remaining > 0 ? $" ({source} · {IncomingModeText( saved, french )})" : $" ({source})";
		}
		Reply( caller, french
			? $"Nouveaux pass de conduite pour cette session : {status}. Les pass existants restent inchangés."
			: $"Incoming driver passes this session: {status}. Existing passes are unchanged." );
	}

	private static string IncomingModeText( GarageBindings.IncomingMode mode, bool french ) =>
		mode switch
		{
			GarageBindings.IncomingMode.ShortOnly => ShortIncomingPassText( french ),
			GarageBindings.IncomingMode.TimedOnly => french
				? $"{GarageBindings.ShortGuestMinutes} ou {GarageBindings.TimedGuestMinutes} minutes uniquement"
				: $"{GarageBindings.ShortGuestMinutes} or {GarageBindings.TimedGuestMinutes} minutes only",
			GarageBindings.IncomingMode.Allow => french ? "acceptés" : "allowed",
			_ => french ? "refusés" : "declined"
		};

	private static string IncomingPauseText( bool french, int seconds ) => french
		? $"en pause · {seconds} s restantes"
		: $"paused · {seconds} s remaining";

	private static string ShortIncomingPassText( bool french ) => french
		? $"{GarageBindings.ShortGuestMinutes} minutes uniquement"
		: $"{GarageBindings.ShortGuestMinutes} minutes only";

	// Capture before catalog discovery. A reconnect must never inherit a pending notice.
	internal Action PrepareGarageAssignmentNotice( long account, bool received )
	{
		var matches = Connection.All.Where( c => c.IsActive && (long)c.SteamId == account ).Take( 2 ).ToArray();
		if ( matches.Length != 1 || GarageSession( matches[0] ) is not { } admission ) return null;
		var peer = matches[0];
		var scene = Scene;
		return () =>
		{
			try
			{
				if ( Scene != scene || Game.ActiveScene != scene || (long)peer.SteamId != account
					|| !ReferenceEquals( GarageSession( peer ), admission )
					|| Connection.All.Any( c => c.IsActive && (long)c.SteamId == account && !ReferenceEquals( c, peer ) ) ) return;
				using ( Rpc.FilterInclude( peer ) )
					ReceiveGarageAssignment( peer.Id, received );
			}
			catch ( Exception ) { Log.Warning( "Garage assignment notice unavailable." ); }
		};
	}

	internal void NotifyGarageGuestGrant( Connection guest, object admission, int minutes, Guid returnReference = default )
	{
		if ( admission is null || !ReferenceEquals( GarageSession( guest ), admission ) ) return;
		using ( Rpc.FilterInclude( guest ) )
			ReceiveGarageGuestGrant( guest.Id, minutes, returnReference );
	}

	internal void NotifyGarageGuestRevoked( Connection guest, object admission )
	{
		if ( admission is null || !ReferenceEquals( GarageSession( guest ), admission ) ) return;
		using ( Rpc.FilterInclude( guest ) )
			ReceiveGarageGuestRevoked( guest.Id );
	}

	internal void NotifyGaragePassEnded( Connection owner, object admission )
	{
		if ( admission is null || !ReferenceEquals( GarageSession( owner ), admission ) ) return;
		using ( Rpc.FilterInclude( owner ) )
			ReceiveGaragePassEnded( owner.Id );
	}

	// CloseProfile may already have removed the departing session. Never accept a successor.
	internal bool GarageDepartureMatches( Connection leaving, object admission ) =>
		(!sessions.TryGetValue( leaving.Id, out var current ) || ReferenceEquals( current, admission ))
		&& (Connection.Find( leaving.Id ) is not { } peer || ReferenceEquals( peer, leaving ))
		&& !Connection.All.Any( c => c.IsActive && !ReferenceEquals( c, leaving ) && c.SteamId.Value == leaving.SteamId.Value );

	internal void NotifyGarageGuestReturned( Connection owner, object ownerSession, Connection guest, object guestSession )
	{
		if ( ownerSession is null || guestSession is null || !ReferenceEquals( GarageSession( guest ), guestSession )
			|| !ReferenceEquals( GarageSession( owner ), ownerSession ) ) return;
		using ( Rpc.FilterInclude( owner ) )
			ReceiveGarageGuestReturned( owner.Id );
	}

	internal object GarageSession( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
			|| caller is null || !caller.IsActive || (long)caller.SteamId <= 0
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) || !Connection.All.Contains( caller )
			|| !ProfileReady( caller ) ) return null;
		return sessions[caller.Id];
	}

	private bool SameParkedGuestCar( Scene scene, Connection caller, object session, Guid key, ParkedVehicle saved, FourWheelVehicle car ) =>
		saved is not null && ReferenceEquals( saved.Vehicle, car ) && CurrentGarageInstance( car, key )
		&& !car.Active && !car.GameObject.Enabled && saved.Pose == car.GameObject.WorldTransform
		&& saved.Members.SequenceEqual( car.GameObject.GetAllObjects( false ) )
		&& ReferenceEquals( parkedVehicles.GetValueOrDefault( key ), saved )
		&& Scene == scene && scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed
		&& saved.Account == (long)caller.SteamId && ReferenceEquals( GarageSession( caller ), session );

	private bool SameActiveGuestCar( Scene scene, Connection caller, object session, Guid key, FourWheelVehicle car ) =>
		CurrentGarageInstance( car, key ) && car.Active && car.GameObject.Enabled && !parkedVehicles.ContainsKey( key )
		&& Scene == scene && scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed
		&& ReferenceEquals( GarageSession( caller ), session );

	private (Guid Recipient, string Id, Guid Token)? HandleActiveGuestReview( Connection caller, string id, Guid request ) =>
		HandleGuestReview( caller, id, request, active: true );

	private (Guid Recipient, string Id, Guid Token)? HandleParkedGuestReview( Connection caller, string id, Guid request ) =>
		HandleGuestReview( caller, id, request, active: false );

	private (Guid Recipient, Guid Token, object Session)? HandleGuestGrantReview( Connection caller, string id, string account, int minutes, Guid request )
	{
		if ( request == Guid.Empty || changingGarage || editingGarageGuest || GarageSession( caller ) is null ) return null;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return null;
		session.NextRequest = now + 0.25;
		if ( !TryRememberGarageRequest( session.RecentGarageRequests, request ) ) return null;
		var recipient = caller.Id;
		var scene = Scene;
		var token = Guid.Empty;
		editingGarageGuest = true;
		try
		{
			token = GarageBindings.Get( scene )?.ReviewGrant( this, caller, session, GuestRootId( id ), account, minutes, request ) ?? Guid.Empty;
		}
		catch ( Exception ) { token = Guid.Empty; }
		finally { editingGarageGuest = false; }
		return caller.Id == recipient && Scene == scene && scene == Game.ActiveScene && ReferenceEquals( GarageSession( caller ), session )
			? (recipient, token, session) : null;
	}

	private static Guid GuestRootId( string id ) =>
		id?.Length == 32 && Guid.TryParseExact( id, "N", out var parsed ) && parsed.ToString( "N" ) == id ? parsed : Guid.Empty;

	private (Guid Recipient, string Id, Guid Token, object Session)? HandleGuestLockReview( Connection caller, string id, bool locked, Guid request )
	{
		if ( GarageSession( caller ) is not { } session ) return null;
		var reply = HandleGuestReview( caller, id, request, active: false, lockChange: locked );
		return reply is { } result && ReferenceEquals( GarageSession( caller ), session )
			? (result.Recipient, result.Id, result.Token, session) : null;
	}

	private (Guid Recipient, string Id, Guid Token)? HandleGuestReview( Connection caller, string id, Guid request, bool active, bool? lockChange = null )
	{
		if ( request == Guid.Empty || changingGarage || editingGarageGuest || GarageSession( caller ) is null ) return null;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return null;
		session.NextRequest = now + 0.25;
		if ( !TryRememberGarageRequest( session.RecentGarageRequests, request ) ) return null;
		var recipient = caller.Id;
		var scene = Scene;
		var token = Guid.Empty;
		if ( id?.Length != 32 || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty || key.ToString( "N" ) != id )
		{
			key = Guid.Empty;
			id = string.Empty;
		}
		editingGarageGuest = true;
		try
		{
			var saved = parkedVehicles.GetValueOrDefault( key );
			if ( lockChange.HasValue ) active = saved is null;
			bool CurrentCar( FourWheelVehicle car ) => active
				? saved is null && SameActiveGuestCar( scene, caller, session, key, car )
				: SameParkedGuestCar( scene, caller, session, key, saved, car );
			var bindings = GarageBindings.Get( scene );
			token = lockChange is bool locked
				? bindings?.ReviewLock( this, caller, session, key, locked, saved, CurrentCar ) ?? Guid.Empty
				: bindings?.ReviewGuestPass( this, caller, session, key, saved, CurrentCar ) ?? Guid.Empty;
		}
		catch ( Exception ) { token = Guid.Empty; }
		finally { editingGarageGuest = false; }
		return caller.Id == recipient && Scene == scene && scene == Game.ActiveScene && ReferenceEquals( GarageSession( caller ), session )
			? (recipient, id, token) : null;
	}

	private void HandleBorrowedReturnReview( Connection caller, Guid request ) =>
		HandleBulkGuestReview( caller, request, issued: false );

	private void HandleTimedPassReturnReview( Connection caller, Guid request ) =>
		HandleBulkGuestReview( caller, request, issued: false, timed: true );

	private void HandleSessionPassReturnReview( Connection caller, Guid request ) =>
		HandleBulkGuestReview( caller, request, issued: false, timed: false );

	private void HandleIssuedRevocationReview( Connection caller, Guid request ) =>
		HandleBulkGuestReview( caller, request, issued: true );

	private void HandleTimedPassRevocationReview( Connection caller, Guid request ) =>
		HandleBulkGuestReview( caller, request, issued: true, timed: true );

	private void HandleSessionPassRevocationReview( Connection caller, Guid request ) =>
		HandleBulkGuestReview( caller, request, issued: true, timed: false );

	private void HandleDriverRevocationReview( Connection caller, string account, Guid request )
	{
		if ( caller is null || !GarageBindings.TryGuestAccount( account, (long)caller.SteamId, out var driver ) ) return;
		HandleBulkGuestReview( caller, request, issued: true, driver: driver );
	}

	private void HandleBulkGuestReview( Connection caller, Guid request, bool issued, long? driver = null, bool? timed = null )
	{
		if ( request == Guid.Empty || changingGarage || editingGarageGuest || GarageSession( caller ) is null ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !TryRememberGarageRequest( session.RecentGarageRequests, request ) ) return;
		var scene = Scene;
		var bindings = GarageBindings.Get( scene );
		if ( bindings is null ) return;
		(Guid Token, int Count) review;
		editingGarageGuest = true;
		try { review = bindings.ReviewGuestPasses( this, caller, session, now, issued, driver, timed ); }
		catch ( Exception ) { return; }
		finally { editingGarageGuest = false; }
		if ( Scene != scene || Game.ActiveScene != scene || GarageBindings.Get( scene ) != bindings
			|| !ReferenceEquals( GarageSession( caller ), session ) ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( issued ) ReceiveIssuedRevocation( caller.Id, request, review.Token, review.Count );
			else ReceiveBorrowedReturn( caller.Id, request, review.Token, review.Count );
		}
	}

	private void HandleAbandonBorrowedReturn( Connection caller, Guid token ) =>
		HandleAbandonGuestReview( caller, token, issued: false );

	private void HandleAbandonIssuedRevocation( Connection caller, Guid token ) =>
		HandleAbandonGuestReview( caller, token, issued: true );

	private void HandleAbandonGuestReview( Connection caller, Guid token, bool issued )
	{
		if ( token == Guid.Empty || editingGarageGuest || GarageSession( caller ) is not { } session ) return;
		GarageBindings.Get( Scene )?.AbandonGuestReview( this, caller, session, token, issued );
	}

	// Activity log (Docs/Logging.md): a vehicle share taken back or returned.
	partial void LogVehiclePassEnd( Connection caller, string status );
	private void HandleGarageGuest( Connection caller, string id, string account, bool revoke, Guid request,
		bool statusOnly = false, bool revokeAll = false, bool returnAll = false, bool returnOne = false,
		bool revokeDriver = false, bool timed = false, bool? guestLock = null, bool parkedOnly = false, Guid? reviewToken = null, bool activeOnly = false,
		bool shortPass = false, Guid? borrowedToken = null, Guid? issuedToken = null, Guid? lockToken = null,
		Guid? grantToken = null, int? grantMinutes = null )
	{
		if ( grantToken.HasValue != grantMinutes.HasValue ) return;
		if ( grantToken.HasValue )
		{
			if ( revoke || statusOnly || revokeAll || returnAll || returnOne || revokeDriver || guestLock.HasValue
				|| timed || shortPass || parkedOnly || activeOnly || reviewToken.HasValue ) return;
			timed = grantMinutes != 0;
			shortPass = grantMinutes == GarageBindings.ShortGuestMinutes;
		}
		if ( lockToken.HasValue && !guestLock.HasValue ) return;
		if ( issuedToken.HasValue && (!revokeAll || !revoke || issuedToken == Guid.Empty || id != null || account != null || borrowedToken.HasValue) ) return;
		if ( borrowedToken.HasValue && (!returnAll || borrowedToken == Guid.Empty || id != null || account != null) ) return;
		if ( shortPass && !timed ) return;
		if ( activeOnly && (parkedOnly || !reviewToken.HasValue) ) return;
		var exactRevoke = activeOnly || parkedOnly;
		if ( reviewToken.HasValue && !exactRevoke ) return;
		if ( exactRevoke && (!revoke || account is not null || statusOnly || revokeAll || returnAll || returnOne
			|| revokeDriver || timed || guestLock.HasValue) ) return;
		if ( guestLock.HasValue && (account is not null || revoke || statusOnly || revokeAll || returnAll || returnOne || revokeDriver || timed) ) return;
		if ( timed && (revoke || statusOnly || revokeAll || returnAll || returnOne || revokeDriver) ) return;
		if ( revokeDriver && (!revoke || id is not null || statusOnly || revokeAll || returnAll || returnOne) ) return;
		if ( returnOne && (revoke || statusOnly || revokeAll || returnAll) ) return;
		if ( statusOnly && (revoke || revokeAll || returnAll) ) return;
		if ( returnAll && (revoke || revokeAll) ) return;
		if ( request == Guid.Empty || changingGarage || editingGarageGuest || GarageSession( caller ) is null ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !statusOnly && !TryRememberGarageRequest( session.RecentGarageRequests, request ) ) return;
		var recipient = caller.Id;
		var status = returnOne ? "none" : "blocked";
		editingGarageGuest = true;
		try
		{
			if ( revokeDriver )
				status = GarageBindings.Get( Scene )?.RevokeIssuedTo( this, caller, session, account );
			else if ( (issuedToken ?? borrowedToken) is Guid token )
				status = GarageBindings.Get( Scene )?.ConfirmGuestPasses( this, caller, session, token, issuedToken.HasValue );
			else if ( revokeAll || returnAll )
				status = GarageBindings.Get( Scene )?.ClearGuestPasses( this, caller, session, returnAll );
			else
			{
				var key = GuestRootId( id );
				// Consume a matching confirmation token even when the submitted target is malformed.
				if ( grantToken is Guid grant )
					status = GarageBindings.Get( Scene )?.ConfirmGrant( this, caller, session, key, account, grantMinutes.GetValueOrDefault(), grant, request ) ?? "blocked";
				else if ( lockToken is Guid confirmation )
				{
					var scene = Scene;
					var saved = parkedVehicles.GetValueOrDefault( key );
					bool CurrentCar( FourWheelVehicle car ) => saved is null
						? SameActiveGuestCar( scene, caller, session, key, car )
						: SameParkedGuestCar( scene, caller, session, key, saved, car );
					status = GarageBindings.Get( scene )?.ConfirmLock( this, caller, session, key, guestLock == true, confirmation, saved, CurrentCar );
				}
				else if ( key != Guid.Empty && exactRevoke )
				{
					var scene = Scene;
					var saved = parkedVehicles.GetValueOrDefault( key );
					bool CurrentCar( FourWheelVehicle car ) => activeOnly
						? saved is null && SameActiveGuestCar( scene, caller, session, key, car )
						: SameParkedGuestCar( scene, caller, session, key, saved, car );
					status = GarageBindings.Get( scene )?.EditGuest( this, caller, session, key, null, true, false, request,
						vehicleGuard: CurrentCar, reviewToken: reviewToken, parkingRecord: saved );
				}
				else if ( key != Guid.Empty )
					status = returnOne
						? GarageBindings.Get( Scene )?.ReturnGuestPass( this, caller, session, key )
						: GarageBindings.Get( Scene )?.EditGuest( this, caller, session, key, account, revoke, statusOnly, request, timed, guestLock, shortPass: shortPass ) ?? "unavailable";
			}
		}
		catch ( Exception ) { status = "unavailable"; }
		finally { editingGarageGuest = false; }

		if ( status == "timed_only" && timed ) return;
		if ( status == "ten_disabled" && (!timed || shortPass) ) return;
		if ( shortPass ? status == "granted" : status == "short_granted" ) return;
		if ( (status is "grant_limit" or "timed_only" or "ten_disabled") && (revoke || statusOnly || revokeAll || revokeDriver || returnAll || returnOne || guestLock.HasValue) ) return;
		if ( guestLock.HasValue && status is not ("locked" or "unlocked") ) status = "blocked";
		if ( (revokeDriver || exactRevoke) && status != "revoked" ) status = "blocked";
		if ( (returnOne || returnAll) && status is not ("returned" or "none") ) return;
		if ( revokeAll && status is not ("cleared" or "unchanged") ) return;
		if ( status is "revoked" or "cleared" or "returned" ) LogVehiclePassEnd( caller, status );
		if ( statusOnly && status is not ("locked" or "shared" or "unshared" or "unsupported_seat" or "owner_only") ) return;
		if ( caller.Id == recipient && ReferenceEquals( GarageSession( caller ), session ) )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveGarageGuest( recipient, request, status );
	}
}

namespace DarkRPNext
{
	// Keep the combined Session and Timed value invalid.
	internal enum PassChoiceScope { All, Session, Timed, Suspended = 4 }

	internal sealed partial class GarageBindings
	{
		// Activity log (Docs/Logging.md): a vehicle shared with another player.
		static partial void LogVehiclePass( Connection owner, long guest, int minutes );
		private sealed record GuestLock( Connection Owner, object Session );
		private sealed record GuestPass( Connection Owner, object OwnerSession, Connection Guest, object GuestSession,
			long Account, Guid ReturnReference, (double Start, double End)? Window )
		{
			internal bool ActiveAt( double now ) => Window is not { } window
				|| (double.IsFinite( now ) && now >= window.Start && now < window.End);
		}

		// Removing or replacing the assignment also removes its guest. No account-wide grant exists.
		private sealed partial record Assignment
		{
			private GuestPass guest;
			private GuestLock held;
			// A grant or lock can be added and removed again while a review is open.
			internal long AccessRevision { get; private set; }
			internal GuestLock Lock
			{
				get => held;
				set
				{
					if ( !ReferenceEquals( held, value ) ) AccessRevision++;
					held = value;
				}
			}

			// Lists and returns retire expired passes. A single-pass preview only observes the deadline.
			internal GuestPass Guest
			{
				get => guest?.Window is null ? guest : GuestAt( Time.NowDouble );
				set
				{
					if ( !ReferenceEquals( guest, value ) ) AccessRevision++;
					guest = value;
				}
			}

			internal GuestPass PeekGuestAt( double now ) =>
				guest is { } pass && pass.ActiveAt( now ) ? pass : null;

			internal GuestPass GuestAt( double now )
			{
				Guest = PeekGuestAt( now );
				return guest;
			}
		}

		private static bool GuestLocked( GameManager manager, Assignment entry )
		{
			if ( entry.Lock is not { } held ) return false;
			if ( entry.Account == (long)held.Owner.SteamId && ReferenceEquals( manager.GarageSession( held.Owner ), held.Session ) )
				return true;
			entry.Lock = null;
			return false;
		}

		// Called only for an already approved owner row. The lock belongs to the admission, not to a pass.
		internal IEnumerable<(GarageVehicleMarker Marker, string Key, FourWheelVehicle Car, object Held)> LockedGarageRows(
			MapInstance map, Connection caller, object session, string text = null )
		{
			// Markers supply optional display text. Only the current assignment can supply a lock.
			var labels = map is null ? null : MatchingMarkers( map, text ).ToDictionary( row => row.Car );
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.Account != (long)caller.SteamId || !AssignmentRootCurrent( car, entry )
					|| !HasGuestLock( car, caller, session ) ) continue;
				if ( labels != null && labels.TryGetValue( car, out var label ) )
					yield return (label.Marker, label.Key, car, entry.Lock);
				else if ( text is null )
					yield return (null, null, car, entry.Lock);
			}
		}

		// Grant checks may retire old state. A picker only observes the current assignment.
		internal bool CanOfferGuestSeat( FourWheelVehicle car, Connection caller, object session, double now ) =>
			CanReadGarageRoom && double.IsFinite( now ) && assigned.TryGetValue( car, out var entry )
			&& entry.Account == (long)caller.SteamId && PassRootCurrent( car, entry )
			&& Available( car, entry.RootId ) && ReferenceEquals( car.Seat, entry.DriverSeat )
			&& entry.DriverSeat is GarageDriverSeat { Active: true, OwnerOnly: false } driver && driver.Scene == Scene
			&& ReferenceEquals( driver.GameObject, entry.SeatObject ) && entry.SeatObject.IsValid() && !entry.SeatObject.IsDestroyed
			&& !CurrentAssignmentLock( car, entry, caller, session ) && entry.PeekGuestAt( now ) is null;

		internal bool HasGuestLock( FourWheelVehicle car, Connection caller, object session ) =>
			!bindingBusy && initialized && session is not null && assigned.TryGetValue( car, out var entry )
			&& CurrentAssignmentLock( car, entry, caller, session );

		// Assignment previews already hold the binding guard. Never retire a lock on inspection.
		private bool CurrentAssignmentLock( FourWheelVehicle car, Assignment entry, Connection caller, object session )
		{
			if ( session is null || entry.Account != (long)caller.SteamId || entry.Lock is not { } held
				|| !ReferenceEquals( held.Owner, caller ) || !ReferenceEquals( held.Session, session ) ) return false;
			return entry.DriverSeat is GarageDriverSeat driver && driver.IsValid() && driver.Scene == Scene
				&& ReferenceEquals( car.Seat, driver ) && ReferenceEquals( driver.GameObject, entry.SeatObject )
				&& entry.SeatObject.IsValid() && !entry.SeatObject.IsDestroyed && ReferenceEquals( entry.SeatObject.Root, car.GameObject );
		}

		private static bool BorrowedBy( Assignment entry, Connection caller, object session ) =>
			entry.Guest is { } pass && entry.Account != (long)caller.SteamId && pass.Account == (long)caller.SteamId
			&& ReferenceEquals( pass.Guest, caller ) && ReferenceEquals( pass.GuestSession, session );

		internal string ReturnGuestPass( GameManager manager, Connection caller, object session, Guid reference )
		{
			if ( bindingBusy || !initialized || Scene != Game.ActiveScene || Get( Scene ) != this || manager.Scene != Scene
				|| session is null || !ReferenceEquals( manager.GarageSession( caller ), session ) ) return null;

			// The displayed reference belongs to one grant, never the reusable vehicle ID.
			var now = Time.NowDouble;
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.PeekGuestAt( now ) is not { } pass || pass.ReturnReference != reference
					|| !BorrowedBy( entry, caller, session ) ) continue;
				var id = entry.RootId;
				if ( !ReferenceEquals( authored.GetValueOrDefault( id ), car ) || !car.IsValid() || car.Scene != Scene
					|| !car.GameObject.IsValid() || car.GameObject.IsDestroyed || car.GameObject.Id != id
					|| !ReferenceEquals( entry.Members[0], car.GameObject ) || !ReferenceEquals( car.GameObject.Root, car.GameObject )
					|| !ReferenceEquals( Scene.Directory.FindByGuid( id ), car.GameObject )
					|| !ReferenceEquals( car.GameObject.GetComponent<FourWheelVehicle>( true ), car )
					|| !ReferenceEquals( CurrentGuest( manager, car, entry ), caller )
					|| !ReferenceEquals( entry.Guest, pass ) ) return "none";

				// Parked and occupied vehicles can be returned without moving anyone.
				entry.Guest = null;
				try { manager.NotifyGarageGuestReturned( pass.Owner, pass.OwnerSession, caller, session ); }
				catch ( Exception ) { Log.Warning( "Garage pass return notice unavailable." ); }
				return "returned";
			}
			return "none";
		}

		private sealed record BulkGuestReview( Guid Token, double Started, GameManager Manager, Connection Caller, object Session,
			List<(FourWheelVehicle Car, Assignment Entry, GuestPass Pass)> Rows );
		private readonly Dictionary<(Guid Caller, bool Issued), BulkGuestReview> bulkGuestReviews = new();

		private bool CurrentReviewer( GameManager manager, Connection caller, object session ) =>
			!disposingGarage && CanReadGuestTerms && Scene == Game.ActiveScene && Scene.IsValid() && !Scene.IsDestroyed
			&& Get( Scene ) == this && manager.Scene == Scene && session is not null
			&& ReferenceEquals( manager.GarageSession( caller ), session );

		internal (Guid Token, int Count) ReviewGuestPasses( GameManager manager, Connection caller, object session,
			double now, bool issued, long? driver, bool? timed )
		{
			if ( !CurrentReviewer( manager, caller, session ) || !double.IsFinite( now ) ) return default;
			bulkGuestReviews.Remove( (caller.Id, issued) );
			var rows = new List<(FourWheelVehicle, Assignment, GuestPass)>();
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.PeekGuestAt( now ) is { } pass && (!driver.HasValue || (issued && pass.Account == driver.Value))
					&& (!timed.HasValue || timed.Value == (pass.Window is not null))
					&& ReferenceEquals( issued ? pass.Owner : pass.Guest, caller )
					&& ReferenceEquals( issued ? pass.OwnerSession : pass.GuestSession, session ) && SameLivePass( manager, car, entry, pass, now ) )
					rows.Add( (car, entry, pass) );
			}
			if ( rows.Count == 0 || !CurrentReviewer( manager, caller, session ) ) return default;
			var token = Guid.NewGuid();
			bulkGuestReviews[(caller.Id, issued)] = new( token, now, manager, caller, session, rows );
			return (token, rows.Count);
		}

		private BulkGuestReview TakeBulkGuestReview( GameManager manager, Connection caller, object session, Guid token, bool issued )
		{
			if ( token == Guid.Empty || !bulkGuestReviews.TryGetValue( (caller.Id, issued), out var review ) || review.Token != token
				|| !ReferenceEquals( review.Manager, manager ) || !ReferenceEquals( review.Caller, caller )
				|| !ReferenceEquals( review.Session, session ) || !CurrentReviewer( manager, caller, session ) ) return null;
			bulkGuestReviews.Remove( (caller.Id, issued) );
			return review;
		}

		internal void AbandonGuestReview( GameManager manager, Connection caller, object session, Guid token, bool issued ) =>
			TakeBulkGuestReview( manager, caller, session, token, issued );

		internal string ConfirmGuestPasses( GameManager manager, Connection caller, object session, Guid token, bool issued )
		{
			var unchanged = issued ? "unchanged" : "none";
			var review = TakeBulkGuestReview( manager, caller, session, token, issued );
			var now = Time.NowDouble;
			if ( review is null || !double.IsFinite( now ) || now < review.Started || now >= review.Started + 10d ) return unchanged;
			// Never rescan for new grants. SameLivePass pins the assignment and exact original pass.
			var changed = false;
			foreach ( var (car, entry, pass) in review.Rows )
			{
				if ( !SameLivePass( manager, car, entry, pass, now ) ) continue;
				entry.Guest = null;
				changed = true;
			}
			return changed ? (issued ? "cleared" : "returned") : unchanged;
		}

		internal static bool TryGuestAccount( string account, long owner, out long target )
		{
			const long individualBase = 0x0110000100000000L;
			target = 0;
			return account?.Length == 17 && long.TryParse( account, out target ) && target.ToString() == account
				&& target > individualBase && target <= individualBase + uint.MaxValue && target != owner;
		}

		internal string RevokeIssuedTo( GameManager manager, Connection caller, object session, string account )
		{
			// A missing or malformed target must never become an unfiltered revoke.
			if ( !TryGuestAccount( account, (long)caller.SteamId, out var target ) ) return "blocked";
			return ClearGuestPasses( manager, caller, session, driver: target ) == "cleared" ? "revoked" : "blocked";
		}

		internal string ClearGuestPasses( GameManager manager, Connection caller, object session, bool borrowed = false, long? driver = null )
		{
			if ( bindingBusy || !initialized || Scene != Game.ActiveScene || Get( Scene ) != this || manager.Scene != Scene
				|| session is null || !ReferenceEquals( manager.GarageSession( caller ), session ) ) return null;

			// Use the assignment registry directly, including parked, occupied and delisted vehicles.
			var account = (long)caller.SteamId;
			var cleared = false;
			foreach ( var entry in assigned.Values )
			{
				if ( entry.Guest is not { } pass || (driver.HasValue && pass.Account != driver.Value) ) continue;
				if ( borrowed )
				{
					if ( !BorrowedBy( entry, caller, session ) ) continue;
				}
				else if ( entry.Account != account || !ReferenceEquals( pass.Owner, caller )
					|| !ReferenceEquals( pass.OwnerSession, session ) ) continue;

				entry.Guest = null;
				cleared = true;
			}
			if ( borrowed ) return cleared ? "returned" : "none";
			return cleared ? "cleared" : "unchanged";
		}

		// A null parking record identifies an active review. A parked review pins the exact stored record.
		private sealed record GuestReview( Guid Token, double Started, Guid Id, FourWheelVehicle Car, object Record, Assignment Entry, GuestPass Pass );
		private readonly Dictionary<Guid, GuestReview> guestReviews = new();

		internal const int TimedGuestMinutes = 10;
		internal const int ShortGuestMinutes = 2;
		internal bool CanReadGuestTerms => initialized && !bindingBusy;

		// Keep successful request IDs for the entire admission, even when a reload lowers the cap.
		private sealed record GrantHistory( Connection Owner, object Session )
		{
			internal readonly HashSet<Guid> Requests = new();
		}

		private readonly Dictionary<Guid, GrantHistory> grantHistory = new();
		// Ordered by increasing restriction for immediate opt-outs during the reply throttle.
		internal enum IncomingMode { Allow, TimedOnly, ShortOnly, Decline }
		private const int IncomingPauseSeconds = 300;
		// A break can exist without a personal choice. Only an unset mode follows policy reloads.
		private readonly Dictionary<Guid, (Connection Guest, object Admission, IncomingMode? Mode, double? Until)> incomingPreferences = new();

		internal IncomingMode? SavedIncomingPreference( Connection guest, object admission, double now, out int remaining ) =>
			SavedIncomingPreference( guest, admission, now, out remaining, out _ );

		private static IncomingMode IncomingDefault => RpConfig.Current?.Enabled( "GarageIncomingOptIn" ) == true
			? IncomingMode.Decline : IncomingMode.Allow;

		internal IncomingMode? SavedIncomingPreference( Connection guest, object admission, double now, out int remaining,
			out IncomingMode? personal )
		{
			remaining = 0;
			personal = null;
			if ( disposingGarage || !initialized || !double.IsFinite( now ) ) return null;
			if ( incomingPreferences.TryGetValue( guest.Id, out var choice )
				&& ReferenceEquals( choice.Guest, guest ) && ReferenceEquals( choice.Admission, admission ) )
			{
				personal = choice.Mode;
				if ( choice.Until is double until && now < until )
					remaining = (int)Math.Min( IncomingPauseSeconds, Math.Ceiling( until - now ) );
			}
			return personal ?? IncomingDefault;
		}

		internal IncomingMode? IncomingPassPreference( Connection guest, object admission, double now, out int remaining,
			IncomingMode? desired = null, bool throttled = false, bool pause = false, bool resume = false, bool reset = false )
		{
			if ( SavedIncomingPreference( guest, admission, now, out remaining, out var personal ) is not { } saved ) return null;
			if ( reset )
			{
				var fallback = IncomingDefault;
				// Compare the underlying choices even while a break temporarily masks both.
				if ( throttled && (int)fallback <= (int)saved ) return null;
				if ( remaining > 0 )
					incomingPreferences[guest.Id] = (guest, admission, null, incomingPreferences[guest.Id].Until);
				else incomingPreferences.Remove( guest.Id );
				return remaining > 0 ? IncomingMode.Decline : fallback;
			}
			if ( pause )
			{
				var end = now + IncomingPauseSeconds;
				if ( !double.IsFinite( end ) || end <= now ) return null;
				incomingPreferences[guest.Id] = (guest, admission, personal, end);
				remaining = IncomingPauseSeconds;
				return IncomingMode.Decline;
			}
			var current = remaining > 0 ? IncomingMode.Decline : saved;
			if ( resume )
			{
				if ( throttled || remaining == 0 ) return current;
				remaining = 0;
				if ( personal.HasValue ) incomingPreferences[guest.Id] = (guest, admission, personal, null);
				else incomingPreferences.Remove( guest.Id );
				return saved;
			}
			if ( desired is not { } next || (throttled && (int)next < (int)current) ) return current;
			// Explicit decline during a pause must stay declined after the original deadline.
			remaining = 0;
			incomingPreferences[guest.Id] = (guest, admission, next, null);
			return next;
		}

		private bool AcceptsNewPasses( Connection guest, object admission, bool timed, bool shortPass ) =>
			IncomingPassPreference( guest, admission, Time.NowDouble, out _ ) switch
			{
				IncomingMode.Allow => true,
				IncomingMode.TimedOnly => timed,
				IncomingMode.ShortOnly => timed && shortPass,
				_ => false
			};

		private GrantHistory GrantHistoryFor( Connection caller, object session ) =>
			grantHistory.TryGetValue( caller.Id, out var history )
			&& ReferenceEquals( history.Owner, caller ) && ReferenceEquals( history.Session, session ) ? history : null;

		internal (int Remaining, int Limit) GuestGrantBudget( Connection caller, object session, RpSettings settings )
		{
			var used = GrantHistoryFor( caller, session )?.Requests.Count ?? 0;
			var limit = settings.MaxGarageGrantsPerAdmission;
			return (Math.Max( 0, limit - used ), limit);
		}

		private bool IsFreshGrantRequest( Connection caller, object session, Guid request, out GrantHistory history )
		{
			history = GrantHistoryFor( caller, session );
			return request != Guid.Empty && (history is null || !history.Requests.Contains( request ));
		}

		private sealed record LockReview( Guid Token, double Started, GameManager Manager, Connection Owner, object Session,
			Guid Id, bool Locked, FourWheelVehicle Car, object ParkingRecord, Assignment Entry, long Revision, GuestLock Held, GuestPass Pass );
		private readonly Dictionary<Guid, LockReview> lockReviews = new();

		private static string ApplyGuestLock( Assignment entry, Connection caller, object session, bool locked )
		{
			entry.Lock = locked ? new GuestLock( caller, session ) : null;
			return locked ? "locked" : "unlocked";
		}

		private bool CurrentLockReview( LockReview review, Func<FourWheelVehicle, bool> currentCar )
		{
			var (manager, caller, session) = (review.Manager, review.Owner, review.Session);
			var car = review.Car;
			var entry = review.Entry;
			if ( !CurrentReviewer( manager, caller, session ) || !PassRootCurrent( car, entry ) || !currentCar( car )
				|| !Unclaimed( car.GameObject ) || car.GameObject.GetComponentsInChildren<FourWheelVehicle>( true ).Count() != 1
				|| !CurrentReviewer( manager, caller, session ) || !ReferenceEquals( assigned.GetValueOrDefault( car ), entry )
				|| entry.RootId != review.Id || entry.Account != (long)caller.SteamId || !PassRootCurrent( car, entry )
				|| entry.DriverSeat is not GarageDriverSeat driver || !driver.IsValid() || driver.OwnerOnly
				|| !ReferenceEquals( car.Seat, driver ) || !ReferenceEquals( driver.GameObject, entry.SeatObject )
				|| !entry.SeatObject.IsValid() || entry.SeatObject.IsDestroyed || driver.Scene != Scene
				|| !ReferenceEquals( entry.SeatObject.Root, car.GameObject )
				|| entry.AccessRevision != review.Revision || !ReferenceEquals( entry.Lock, review.Held )
				|| (review.Held != null && !CurrentAssignmentLock( car, entry, caller, session )) ) return false;

			var now = Time.NowDouble;
			var elapsed = now - review.Started;
			return double.IsFinite( elapsed ) && elapsed >= 0 && elapsed < 10
				&& ReferenceEquals( entry.PeekGuestAt( now ), review.Pass )
				&& (review.Pass is not { } pass || (ReferenceEquals( pass.Owner, caller )
					&& ReferenceEquals( pass.OwnerSession, session ) && SameLivePass( manager, car, entry, pass, now )));
		}

		internal Guid ReviewLock( GameManager manager, Connection caller, object session, Guid id, bool locked,
			object parkingRecord, Func<FourWheelVehicle, bool> currentCar )
		{
			if ( !CurrentReviewer( manager, caller, session ) ) return Guid.Empty;
			lockReviews.Remove( caller.Id );
			if ( id == Guid.Empty || !authored.TryGetValue( id, out var car ) || !assigned.TryGetValue( car, out var entry )
				|| entry.Account != (long)caller.SteamId ) return Guid.Empty;
			var now = Time.NowDouble;
			var review = new LockReview( Guid.NewGuid(), now, manager, caller, session, id, locked, car,
				parkingRecord, entry, entry.AccessRevision, entry.Lock, entry.PeekGuestAt( now ) );
			if ( !CurrentLockReview( review, currentCar ) ) return Guid.Empty;
			lockReviews[caller.Id] = review;
			return review.Token;
		}

		internal string ConfirmLock( GameManager manager, Connection caller, object session, Guid id, bool locked,
			Guid token, object parkingRecord, Func<FourWheelVehicle, bool> currentCar )
		{
			if ( token == Guid.Empty || !lockReviews.TryGetValue( caller.Id, out var review ) || token != review.Token
				|| !ReferenceEquals( review.Owner, caller ) || !ReferenceEquals( review.Session, session )
				|| !ReferenceEquals( review.Manager, manager ) ) return "blocked";
			lockReviews.Remove( caller.Id );
			if ( id != review.Id || locked != review.Locked || !ReferenceEquals( parkingRecord, review.ParkingRecord )
				|| !CurrentLockReview( review, currentCar ) ) return "blocked";
			return ApplyGuestLock( review.Entry, caller, session, locked );
		}

		private sealed record GrantReview( LockReview Access, Connection Guest, object Admission, long Account,
			int Minutes, RpSettings Settings );
		private readonly Dictionary<Guid, GrantReview> grantReviews = new();

		private static Connection UniqueGuest( long account )
		{
			var matches = Connection.All.Where( c => c.IsActive && (long)c.SteamId == account ).Take( 2 ).ToArray();
			return matches.Length == 1 ? matches[0] : null;
		}

		private bool CurrentGrantReview( GrantReview review )
		{
			var access = review.Access;
			return ReferenceEquals( review.Settings, RpConfig.Current )
				&& ReferenceEquals( UniqueGuest( review.Account ), review.Guest )
				&& ReferenceEquals( access.Manager.GarageSession( review.Guest ), review.Admission )
				&& AcceptsNewPasses( review.Guest, review.Admission, review.Minutes != 0, review.Minutes == ShortGuestMinutes )
				&& CurrentLockReview( access, car => Available( car, access.Id ) )
				&& access.Entry.DriverSeat.Active && access.Held is null;
		}

		internal Guid ReviewGrant( GameManager manager, Connection caller, object session, Guid id, string account, int minutes, Guid request )
		{
			if ( !CurrentReviewer( manager, caller, session ) ) return Guid.Empty;
			grantReviews.Remove( caller.Id );
			if ( minutes is not (0 or ShortGuestMinutes or TimedGuestMinutes) || id == Guid.Empty
				|| RpConfig.Current is not { } settings || !authored.TryGetValue( id, out var car )
				|| !assigned.TryGetValue( car, out var entry ) || entry.Account != (long)caller.SteamId || entry.Lock != null
				|| !TryGuestAccount( account, entry.Account, out var target ) || UniqueGuest( target ) is not { } guest
				|| manager.GarageSession( guest ) is not { } admission ) return Guid.Empty;

			var now = Time.NowDouble;
			var access = new LockReview( Guid.NewGuid(), now, manager, caller, session, id, false, car, null,
				entry, entry.AccessRevision, entry.Lock, entry.PeekGuestAt( now ) );
			var review = new GrantReview( access, guest, admission, target, minutes, settings );
			if ( EditGuestCore( manager, caller, session, id, account, false, false, request, minutes != 0,
				shortPass: minutes == ShortGuestMinutes, reviewedGrant: review, previewGrant: true ) != "reviewed" )
				return Guid.Empty;
			grantReviews[caller.Id] = review;
			return access.Token;
		}

		internal string ConfirmGrant( GameManager manager, Connection caller, object session, Guid id, string account,
			int minutes, Guid token, Guid request )
		{
			if ( token == Guid.Empty || !grantReviews.TryGetValue( caller.Id, out var review ) ) return "blocked";
			var access = review.Access;
			if ( access.Token != token || !ReferenceEquals( access.Owner, caller ) || !ReferenceEquals( access.Session, session )
				|| !ReferenceEquals( access.Manager, manager ) ) return "blocked";
			grantReviews.Remove( caller.Id );
			if ( id != access.Id || minutes != review.Minutes || account != review.Account.ToString() ) return "blocked";
			return EditGuestCore( manager, caller, session, id, account, false, false, request, minutes != 0,
				shortPass: minutes == ShortGuestMinutes, reviewedGrant: review );
		}

		internal void RetireActiveReview( Connection caller, FourWheelVehicle car )
		{
			if ( grantReviews.TryGetValue( caller.Id, out var grant ) && ReferenceEquals( grant.Access.Car, car ) )
				grantReviews.Remove( caller.Id );
			if ( lockReviews.TryGetValue( caller.Id, out var pending ) && ReferenceEquals( pending.Car, car ) )
				lockReviews.Remove( caller.Id );
			if ( guestReviews.TryGetValue( caller.Id, out var review ) && review.Record is null && ReferenceEquals( review.Car, car ) )
				guestReviews.Remove( caller.Id );
		}

		internal Guid ReviewGuestPass( GameManager manager, Connection caller, object session, Guid id,
			object parkingRecord, Func<FourWheelVehicle, bool> currentCar )
		{
			// Each admitted review replaces the previous choice, including an unavailable selection.
			guestReviews.Remove( caller.Id );
			if ( id == Guid.Empty || bindingBusy || !initialized || Get( Scene ) != this
				|| Scene != Game.ActiveScene || manager.Scene != Scene || session is null
				|| !ReferenceEquals( manager.GarageSession( caller ), session )
				|| !authored.TryGetValue( id, out var car ) || !car.IsValid() || !assigned.TryGetValue( car, out var entry )
				|| entry.RootId != id || entry.Account != (long)caller.SteamId || entry.DriverSeat is not GarageDriverSeat
				|| !ReferenceEquals( entry.Members[0], car.GameObject ) || entry.Guest is not { } pass
				|| !ReferenceEquals( pass.Owner, caller ) || !ReferenceEquals( pass.OwnerSession, session )
				|| !currentCar( car ) || bindingBusy || !initialized || Get( Scene ) != this
				|| !ReferenceEquals( authored.GetValueOrDefault( id ), car ) || !ReferenceEquals( assigned.GetValueOrDefault( car ), entry )
				|| !ReferenceEquals( CurrentGuest( manager, car, entry ), pass.Guest ) || !ReferenceEquals( entry.Guest, pass ) )
				return Guid.Empty;

			var now = Time.NowDouble;
			if ( !double.IsFinite( now ) ) return Guid.Empty;
			var token = Guid.NewGuid();
			guestReviews[caller.Id] = new( token, now, id, car, parkingRecord, entry, pass );
			return token;
		}

		internal string EditGuest( GameManager manager, Connection caller, object session, Guid id, string account, bool revoke, bool statusOnly, Guid request, bool timed = false, bool? guestLock = null,
			Func<FourWheelVehicle, bool> vehicleGuard = null, Guid? reviewToken = null, object parkingRecord = null, bool shortPass = false ) =>
			EditGuestCore( manager, caller, session, id, account, revoke, statusOnly, request, timed, guestLock,
				vehicleGuard, reviewToken, parkingRecord, shortPass );

		private string EditGuestCore( GameManager manager, Connection caller, object session, Guid id, string account, bool revoke, bool statusOnly, Guid request, bool timed, bool? guestLock = null,
			Func<FourWheelVehicle, bool> vehicleGuard = null, Guid? reviewToken = null, object parkingRecord = null, bool shortPass = false,
			GrantReview reviewedGrant = null, bool previewGrant = false )
		{
			if ( previewGrant && reviewedGrant is null ) return "blocked";
			if ( shortPass && !timed ) return "blocked";
			if ( bindingBusy || !initialized || Scene != Game.ActiveScene || Get( Scene ) != this || manager.Scene != Scene || session is null
				|| !ReferenceEquals( manager.GarageSession( caller ), session )
				|| !authored.TryGetValue( id, out var car ) || !car.IsValid() || !assigned.TryGetValue( car, out var entry )
				|| entry.Account != (long)caller.SteamId || entry.RootId != id
				|| !car.GameObject.IsValid() || car.GameObject.IsDestroyed || car.Scene != Scene || car.GameObject.Id != id
				|| !ReferenceEquals( Scene.Directory.FindByGuid( id ), car.GameObject )
				|| !ReferenceEquals( entry.Members[0], car.GameObject ) ) return "blocked";

			if ( reviewToken.HasValue && vehicleGuard is null ) return "blocked";
			if ( vehicleGuard is not null )
			{
				if ( !revoke || statusOnly || timed || guestLock.HasValue || account is not null
					|| entry.DriverSeat is not GarageDriverSeat || entry.Guest is not { } pass
					|| !ReferenceEquals( pass.Owner, caller ) || !ReferenceEquals( pass.OwnerSession, session )
					|| !vehicleGuard( car ) || bindingBusy || !initialized || Get( Scene ) != this
					|| !ReferenceEquals( authored.GetValueOrDefault( id ), car )
					|| !ReferenceEquals( assigned.GetValueOrDefault( car ), entry )
					|| !ReferenceEquals( entry.Guest, pass ) ) return "blocked";

				if ( reviewToken is Guid token )
				{
					if ( token == Guid.Empty || !guestReviews.TryGetValue( caller.Id, out var review )
						|| review.Token != token || review.Id != id || !ReferenceEquals( review.Car, car ) || !ReferenceEquals( review.Record, parkingRecord )
						|| !ReferenceEquals( review.Entry, entry ) || !ReferenceEquals( review.Pass, pass ) ) return "blocked";
					guestReviews.Remove( caller.Id );
					var elapsed = Time.NowDouble - review.Started;
					if ( !double.IsFinite( elapsed ) || elapsed < 0 || elapsed >= 30
						|| !ReferenceEquals( CurrentGuest( manager, car, entry ), pass.Guest )
						|| !ReferenceEquals( entry.Guest, pass ) ) return "blocked";

					// Only notify for a live reviewed pass. A stale seat must not prevent removal.
					var notify = SameLivePass( manager, car, entry, pass, Time.NowDouble );
					entry.Guest = null;
					if ( notify )
					{
						try { manager.NotifyGarageGuestRevoked( pass.Guest, pass.GuestSession ); }
						catch ( Exception ) { Log.Warning( "Garage revocation notice unavailable." ); }
					}
					return "revoked";
				}
			}

			if ( statusOnly || guestLock.HasValue )
			{
				if ( !ReferenceEquals( car.GameObject.Root, car.GameObject )
					|| !ReferenceEquals( car.GameObject.GetComponent<FourWheelVehicle>( true ), car ) ) return "blocked";

				// Retire a replaced chair's pass before classifying the driver slot. Ignore passengers.
				var current = CurrentGuest( manager, car, entry );
				var driver = car.Seat;
				if ( entry.DriverSeat is not GarageDriverSeat || driver is not GarageDriverSeat || !driver.IsValid()
					|| !driver.GameObject.IsValid() || driver.GameObject.IsDestroyed || driver.Scene != Scene
					|| !ReferenceEquals( driver.GameObject.Root, car.GameObject ) ) return "unsupported_seat";
				if ( RetireOwnerOnlyPass( car, entry ) ) return "owner_only";
				if ( guestLock is bool locked )
				{
					if ( !ReferenceEquals( driver, entry.DriverSeat ) || !ReferenceEquals( driver.GameObject, entry.SeatObject )
						|| !Unclaimed( car.GameObject ) || car.GameObject.GetComponentsInChildren<FourWheelVehicle>( true ).Count() != 1 )
						return "blocked";
					return ApplyGuestLock( entry, caller, session, locked );
				}
				if ( ReferenceEquals( driver, entry.DriverSeat ) && GuestLocked( manager, entry ) ) return "locked";
				return current is null ? "unshared" : "shared";
			}

			if ( entry.DriverSeat is not GarageDriverSeat ) return "blocked";

			// Release is idempotent even if the guest left, the car is occupied or approvals were withdrawn.
			if ( revoke )
			{
				entry.Guest = null;
				return "revoked";
			}

			// This switch governs issuance only, including replacement of an existing pass.
			if ( RpConfig.Current is not { } settings || !settings.Enabled( "GarageGuestGrants" ) ) return "unavailable";

			// Discovery can replace the assignment or driver. Only the original owner may learn why a grant failed.
			string GrantSeatRefusal()
			{
				// A review must observe stale access without retiring a pass or changing a lock.
				if ( reviewedGrant != null ) return CurrentGrantReview( reviewedGrant ) ? null : "blocked";
				if ( bindingBusy || !initialized || Scene != Game.ActiveScene || Get( Scene ) != this || manager.Scene != Scene
					|| !ReferenceEquals( manager.GarageSession( caller ), session ) || entry.Account != (long)caller.SteamId
					|| !ReferenceEquals( authored.GetValueOrDefault( id ), car ) || !ReferenceEquals( assigned.GetValueOrDefault( car ), entry )
					|| !car.IsValid() || car.Scene != Scene || !car.GameObject.IsValid() || car.GameObject.IsDestroyed
					|| car.GameObject.Id != id || !ReferenceEquals( entry.Members[0], car.GameObject )
					|| !ReferenceEquals( Scene.Directory.FindByGuid( id ), car.GameObject )
					|| !ReferenceEquals( car.GameObject.Root, car.GameObject )
					|| !ReferenceEquals( car.GameObject.GetComponent<FourWheelVehicle>( true ), car ) ) return "blocked";

				var driver = car.Seat;
				if ( !RetireChangedDriver( car, entry ) )
					return RetireOwnerOnlyPass( car, entry ) ? "owner_only" : GuestLocked( manager, entry ) ? "locked" : null;
				return driver.IsValid() && driver.GameObject.IsValid() && !driver.GameObject.IsDestroyed
					&& driver.Scene == Scene && ReferenceEquals( driver.GameObject.Root, car.GameObject )
					? "seat_changed" : "blocked";
			}

			if ( GrantSeatRefusal() is { } refusal ) return refusal;

			if ( !IsFreshGrantRequest( caller, session, request, out _ ) ) return "blocked";

			if ( !TryGuestAccount( account, entry.Account, out var target ) ) return "blocked";
			if ( UniqueGuest( target ) is not { } guest || manager.GarageSession( guest ) is not { } guestSession ) return "blocked";
			if ( reviewedGrant != null && (!ReferenceEquals( guest, reviewedGrant.Guest )
				|| !ReferenceEquals( guestSession, reviewedGrant.Admission )) ) return "blocked";
			if ( !AcceptsNewPasses( guest, guestSession, timed, shortPass ) ) return "blocked";

			if ( !settings.Enabled( "Vehicles" ) || !settings.Enabled( "Characters" )
				|| !settings.Enabled( "Economy" ) || !settings.Enabled( "Commerce" ) || !settings.Enabled( "PropProtection" ) )
				return "unavailable";
			bool TenMinuteDisabled() => timed && !shortPass && !settings.Enabled( "GarageTenMinutePasses" );
			if ( TenMinuteDisabled() ) return "ten_disabled";
			var listings = VehicleListings.Get( Scene );
			IReadOnlyList<VehicleModel> catalog = null;
			var models = listings?.InspectGarage( out catalog );
			if ( GrantSeatRefusal() is { } afterDiscovery ) return afterDiscovery;
			if ( models is null || !ReferenceEquals( settings, RpConfig.Current ) || VehicleListings.Get( Scene ) != listings
				|| !listings.IsCurrentInspection( catalog ) )
				return "unavailable";
			if ( !ReferenceEquals( manager.GarageSession( guest ), guestSession ) || (long)guest.SteamId != target
				|| !entry.DriverSeat.IsValid() || !entry.DriverSeat.Active || !Available( car, id )
				|| !TryDriverRestriction( entry.DriverSeat, out var owner, inspectOnly: reviewedGrant != null ) || owner != entry.Account
				|| ApprovedModel( car, models, out var path ) != entry.ModelId || path != entry.Path ) return "blocked";

			if ( reviewedGrant is null && RetireOwnerOnlyPass( car, entry ) ) return "owner_only";
			var minutes = timed ? (shortPass ? ShortGuestMinutes : TimedGuestMinutes) : 0;
			(double Start, double End)? window = null;
			if ( timed )
			{
				var start = Time.NowDouble;
				var end = start + minutes * 60d;
				if ( !double.IsFinite( start ) || !double.IsFinite( end ) || end <= start ) return "blocked";
				window = (start, end);
			}
			if ( !ReferenceEquals( manager.GarageSession( guest ), guestSession ) || (long)guest.SteamId != target
				|| !AcceptsNewPasses( guest, guestSession, timed, shortPass ) ) return "blocked";
			if ( !ReferenceEquals( manager.GarageSession( caller ), session ) || !IsFreshGrantRequest( caller, session, request, out var history ) )
				return "blocked";
			if ( !ReferenceEquals( settings, RpConfig.Current ) || !settings.Enabled( "GarageGuestGrants" ) ) return "unavailable";
			if ( TenMinuteDisabled() ) return "ten_disabled";
			if ( !timed && !settings.Enabled( "GarageSessionPasses" ) ) return "timed_only";
			// Only a fresh, otherwise eligible grant may disclose the admission ceiling.
			if ( history is not null && history.Requests.Count >= settings.MaxGarageGrantsPerAdmission ) return "grant_limit";
			if ( reviewedGrant != null && (!CurrentGrantReview( reviewedGrant ) || VehicleListings.Get( Scene ) != listings
				|| !listings.IsCurrentInspection( catalog )) ) return "blocked";
			if ( previewGrant ) return "reviewed";
			var next = new GuestPass( caller, session, guest, guestSession, target, Guid.NewGuid(), window );
			if ( history is null ) grantHistory[caller.Id] = history = new GrantHistory( caller, session );
			if ( !history.Requests.Add( request ) ) return "blocked";
			entry.Guest = next;
			LogVehiclePass( caller, target, minutes );
			// The grant is committed. A failed private delivery must not turn it into a retry.
			try
			{
				if ( SameLivePass( manager, car, entry, next, Time.NowDouble ) )
					manager.NotifyGarageGuestGrant( guest, guestSession, minutes, next.ReturnReference );
			}
			catch ( Exception ) { Log.Warning( "Garage guest notice unavailable." ); }
			return shortPass ? "short_granted" : "granted";
		}

		private bool PassRootCurrent( FourWheelVehicle car, Assignment entry ) =>
			entry.DriverSeat is GarageDriverSeat && AssignmentRootCurrent( car, entry );

		private bool AssignmentRootCurrent( FourWheelVehicle car, Assignment entry )
		{
			return car.IsValid() && car.Scene == Scene && car.GameObject.IsValid() && !car.GameObject.IsDestroyed
				&& car.GameObject.Id == entry.RootId && ReferenceEquals( entry.Members[0], car.GameObject )
				&& ReferenceEquals( Scene.Directory.FindByGuid( entry.RootId ), car.GameObject )
				&& ReferenceEquals( authored.GetValueOrDefault( entry.RootId ), car )
				&& ReferenceEquals( car.GameObject.Root, car.GameObject )
				&& ReferenceEquals( car.GameObject.GetComponent<FourWheelVehicle>( true ), car );
		}

		private static bool PassSessionsCurrent( GameManager manager, FourWheelVehicle car, Assignment entry, GuestPass pass ) =>
			PassSeatCurrent( car, entry, pass )
			&& ReferenceEquals( manager.GarageSession( pass.Owner ), pass.OwnerSession )
			&& ReferenceEquals( manager.GarageSession( pass.Guest ), pass.GuestSession );

		private static bool PassSeatCurrent( FourWheelVehicle car, Assignment entry, GuestPass pass )
		{
			var seat = entry.DriverSeat;
			return seat.IsValid() && ReferenceEquals( car.Seat, seat ) && seat.GameObject.IsValid()
				&& !seat.GameObject.IsDestroyed && ReferenceEquals( seat.GameObject, entry.SeatObject )
				&& ReferenceEquals( seat.GameObject.Root, car.GameObject ) && seat.Scene == car.Scene
				&& (long)pass.Owner.SteamId == entry.Account && (long)pass.Guest.SteamId == pass.Account;
		}

		private string PassVehicleLabel( GameManager manager, FourWheelVehicle car, Assignment entry,
			VehicleListings listings, IReadOnlyList<VehicleModel> catalog, IReadOnlyDictionary<string, string> models, bool french, bool issued,
			GuestPass inspectedPass = null )
		{
			// A valid grant remains returnable after withdrawal. Never display stale model or seat details.
			var model = catalog.FirstOrDefault( item => item.Id == entry.ModelId );
			string label;
			if ( model is null || ApprovedModel( car, models, out var path ) != entry.ModelId || path != entry.Path )
			{
				label = issued
					? french ? "Autorisation du modèle indisponible" : "Vehicle approval unavailable"
					: french ? "Véhicule indisponible" : "Vehicle unavailable";
			}
			else
			{
				var parked = manager.IsGarageParked( Scene, entry.RootId, car );
				var inactive = !parked && (!car.Active || !entry.DriverSeat.Active || !car.GameObject.Enabled);
				if ( !Unclaimed( car.GameObject ) || (inactive && inspectedPass is null) )
					return issued ? french ? "Véhicule partagé indisponible" : "Shared vehicle unavailable" : null;
				label = listings.DisplayLabel( model, french );
				if ( parked ) label += french ? " (stationné)" : " (parked)";
				else if ( inspectedPass is not null )
				{
					// A momentary observation, independent of passenger occupancy and native entry rules.
					if ( inactive || !manager.CanChangeGarageBinding( Scene, entry.RootId )
						|| PassLocked( entry, inspectedPass ) || entry.DriverSeat.IsOccupied )
						label += french ? " · Siège conducteur indisponible" : " · Driver seat unavailable";
					else
						label += french ? " · Siège conducteur libre lors de la vérification" : " · Driver seat free at inspection";
				}
				else if ( entry.DriverSeat.IsOccupied ) label += french ? " (en service)" : " (in use)";
			}
			return label;
		}

		private static string FormatPassLabel( string name, GuestPass pass, double now, bool locked, bool french,
			bool showTerms = false )
		{
			var label = name;
			if ( locked ) label += french ? " · Accès invité verrouillé" : " · Guest access locked";
			else if ( showTerms ) label += french ? " · Accès invité déverrouillé" : " · Guest access unlocked";
			if ( pass.Window is { } window )
			{
				var remaining = window.End - now;
				var seconds = showTerms || remaining <= 60d;
				var amount = (int)Math.Ceiling( seconds ? remaining : remaining / 60d );
				var unit = seconds ? "s" : "min";
				label += french ? $" · Encore {amount} {unit}" : $" · {amount} {unit} left";
			}
			else if ( showTerms ) label += french ? " · Pour la session" : " · Session pass";
			return label;
		}

		private bool SameLivePass( GameManager manager, FourWheelVehicle car, Assignment entry, GuestPass pass, double now ) =>
			!bindingBusy && CurrentAssignmentPass( manager, car, entry, pass, now );

		// The binding writer also needs this check while it holds the busy guard.
		private bool CurrentAssignmentPass( GameManager manager, FourWheelVehicle car, Assignment entry, GuestPass pass, double now ) =>
			initialized && Scene == Game.ActiveScene && manager.Scene == Scene && Get( Scene ) == this
			&& ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) && ReferenceEquals( entry.PeekGuestAt( now ), pass )
			&& entry.Account != pass.Account && PassRootCurrent( car, entry ) && PassSessionsCurrent( manager, car, entry, pass )
			&& entry.DriverSeat is GarageDriverSeat { OwnerOnly: false };

		private static bool PassLocked( Assignment entry, GuestPass pass ) =>
			entry.Lock is { } held && ReferenceEquals( held.Owner, pass.Owner ) && ReferenceEquals( held.Session, pass.OwnerSession );

		internal Func<IReadOnlyDictionary<string, string>, bool> CaptureOccupiedModel( GameManager manager,
			FourWheelVehicle car, long account, string modelId ) =>
			initialized && !bindingBusy && assigned.TryGetValue( car, out var entry ) && entry.Account == account
			&& entry.ModelId == modelId && AssignmentRootCurrent( car, entry )
				? CaptureOccupiedVehicle( manager, car, entry ) : null;

		// Read only. BaseChair parents seated characters under the car, so the ordinary
		// empty-vehicle member check cannot be used to inspect an occupied vehicle.
		private Func<IReadOnlyDictionary<string, string>, bool> CaptureOccupiedVehicle( GameManager manager,
			FourWheelVehicle car, Assignment entry, bool allowEmpty = false )
		{
			var root = car.GameObject;
			var ledger = BuildLedger.Get( Scene );
			if ( ledger is null || !manager.CanChangeGarageBinding( Scene, entry.RootId ) ) return null;
			var sameOccupancy = CaptureOccupancy( root, entry.Members, allowEmpty );
			if ( sameOccupancy is null ) return null;

			return models =>
				ReferenceEquals( ledger, BuildLedger.Get( Scene ) ) && manager.CanChangeGarageBinding( Scene, entry.RootId )
				&& ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) && AssignmentRootCurrent( car, entry )
				&& car.Active && root.Enabled && Unclaimed( root ) && entry.DriverSeat.IsValid() && entry.DriverSeat.Active
				&& ReferenceEquals( entry.DriverSeat.GameObject, entry.SeatObject ) && entry.SeatObject.IsValid()
				&& !entry.SeatObject.IsDestroyed && ReferenceEquals( entry.SeatObject.Root, root ) && entry.DriverSeat.Scene == Scene
				&& ReferenceEquals( car.Seat, entry.DriverSeat ) && root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1
				&& sameOccupancy() && AddonMetadata.ValidId( entry.ModelId )
				&& ApprovedModel( car, models, out var path ) == entry.ModelId && path == entry.Path;
		}

		internal static Func<bool> CaptureOccupancy( GameObject root, GameObject[] members = null, bool allowEmpty = false )
		{
			var seats = root.GetComponentsInChildren<BaseChair>( true ).Select( seat => (seat, seat.IsOccupied) ).ToArray();
			if ( members is not null && !allowEmpty && !seats.Any( item => item.IsOccupied ) ) return null;
			var players = root.GetComponentsInChildren<PlayerController>( true )
				.Select( player => (player, player.GameObject, player.Network.Owner) ).ToArray();
			var npcs = root.GetComponentsInChildren<Sandbox.Npcs.BaseNpc>( true ).ToArray();
			var hierarchy = root.GetAllObjects( false ).Select( part => (part, part.Parent) ).ToArray();

			// GetAllObjects visits parents first. Ignore only character subtrees when
			// comparing the original members, but pin the entire hierarchy across discovery.
			if ( members is not null )
			{
				var riders = new HashSet<GameObject>();
				foreach ( var (part, parent) in hierarchy )
				{
					if ( riders.Contains( parent ) || players.Any( player => ReferenceEquals( player.GameObject, part ) )
						|| npcs.Any( npc => ReferenceEquals( npc.GameObject, part ) ) ) riders.Add( part );
				}
				if ( !members.SequenceEqual( hierarchy.Select( item => item.part ).Where( part => !riders.Contains( part ) ) ) )
					return null;
			}

			return () => hierarchy.SequenceEqual( root.GetAllObjects( false ).Select( part => (part, part.Parent) ) )
				&& seats.SequenceEqual( root.GetComponentsInChildren<BaseChair>( true ).Select( seat => (seat, seat.IsOccupied) ) )
				&& players.SequenceEqual( root.GetComponentsInChildren<PlayerController>( true )
					.Select( player => (player, player.GameObject, player.Network.Owner) ) )
				&& npcs.SequenceEqual( root.GetComponentsInChildren<Sandbox.Npcs.BaseNpc>( true ) );
		}

		internal string GuestLockSummary( GameManager manager, Connection caller, object session, VehicleListings listings, bool french )
		{
			if ( !CanReadGuestTerms || session is null || !ReferenceEquals( manager.GarageSession( caller ), session ) ) return null;
			var account = (long)caller.SteamId;
			var rows = new List<(FourWheelVehicle Car, Assignment Entry, GuestPass Pass, Func<IReadOnlyDictionary<string, string>, bool> Current)>();
			var models = listings.InspectGarage( out var catalog, prior =>
			{
				var before = Time.NowDouble;
				foreach ( var (car, entry) in assigned )
				{
					if ( entry.Account != account || !PassRootCurrent( car, entry )
						|| entry.DriverSeat is not GarageDriverSeat driver || !driver.IsValid() ) continue;
					var held = entry.Lock;
					var ownerOnly = driver.OwnerOnly;
					var check = car.Active ? CaptureOccupiedVehicle( manager, car, entry, allowEmpty: true )
						: manager.CaptureIssuedVehicle( caller, car, entry.RootId, entry.ModelId );
					bool CurrentSeat( IReadOnlyDictionary<string, string> approved ) =>
						ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) && PassRootCurrent( car, entry )
						&& ReferenceEquals( entry.Lock, held ) && driver.IsValid() && driver.OwnerOnly == ownerOnly
						&& ReferenceEquals( car.Seat, driver ) && driver.Scene == Scene && ReferenceEquals( driver.GameObject, entry.SeatObject )
						&& entry.SeatObject.IsValid() && !entry.SeatObject.IsDestroyed && ReferenceEquals( entry.SeatObject.Root, car.GameObject )
						&& check is not null && check( approved );
					if ( !CurrentSeat( prior ) ) continue;
					var pass = entry.PeekGuestAt( before );
					if ( pass is not null && (!PassLocked( entry, pass ) || !SameLivePass( manager, car, entry, pass, before )) )
						pass = null;
					rows.Add( (car, entry, pass, CurrentSeat) );
				}
			} );
			if ( models is null || !CanReadGuestTerms || !listings.IsCurrentInspection( catalog ) ) return null;

			// All suspended passes share one expiry boundary after catalog discovery.
			var now = Time.NowDouble;
			if ( !double.IsFinite( now ) ) return null;
			int locked = 0, unlocked = 0, permanent = 0, suspended = 0;
			foreach ( var (car, entry, pass, current) in rows )
			{
				if ( !current( models ) ) continue;
				if ( entry.DriverSeat is GarageDriverSeat { OwnerOnly: true } ) permanent++;
				else if ( !HasGuestLock( car, caller, session ) ) unlocked++;
				else
				{
					locked++;
					if ( pass is not null && PassLocked( entry, pass ) && SameLivePass( manager, car, entry, pass, now ) )
						suspended++;
				}
			}
			if ( !CanReadGuestTerms || !listings.IsCurrentInspection( catalog ) || (long)caller.SteamId != account
				|| !ReferenceEquals( manager.GarageSession( caller ), session ) ) return null;
			return french
				? $"Sièges conducteur · Verrouillés {locked} · Déverrouillés {unlocked} · Réservés au propriétaire {permanent} · Pass valides suspendus {suspended}"
				: $"Driver seats · Locked {locked} · Unlocked {unlocked} · Owner-only {permanent} · Valid passes suspended by locks {suspended}";
		}

		private static bool MatchesPassScope( PassChoiceScope scope, Assignment entry, GuestPass pass, GuestLock held ) =>
			scope switch
			{
				PassChoiceScope.All => true,
				PassChoiceScope.Session => !pass.Window.HasValue,
				PassChoiceScope.Timed => pass.Window.HasValue,
				PassChoiceScope.Suspended => ReferenceEquals( entry.Lock, held ) && PassLocked( entry, pass ),
				_ => false
			};

		internal delegate bool IssuedRowCheck( Guid id, IReadOnlyDictionary<string, string> models, double now );

		internal IssuedRowCheck CaptureIssuedRows(
			GameManager manager, Connection caller, object session, IReadOnlyDictionary<string, string> models,
			bool parkedOnly, List<Guid> directoryIds, PassChoiceScope scope )
		{
			if ( bindingBusy || !initialized || session is null ) return null;
			var checks = new Dictionary<Guid, Func<IReadOnlyDictionary<string, string>, double, bool>>();
			var now = Time.NowDouble;
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.Account != (long)caller.SteamId || entry.RootId == Guid.Empty
					|| entry.PeekGuestAt( now ) is not { } pass || !ReferenceEquals( pass.Owner, caller )
					|| !ReferenceEquals( pass.OwnerSession, session ) || !SameLivePass( manager, car, entry, pass, now ) ) continue;
				var held = entry.Lock;
				if ( !MatchesPassScope( scope, entry, pass, held ) ) continue;
				var parked = parkedOnly || (scope != PassChoiceScope.All && !car.Active);
				if ( parked && (car.Active || !manager.IsGarageParked( Scene, entry.RootId, car )) ) continue;
				if ( directoryIds is not null && !parked && (!car.Active || !manager.CanChangeGarageBinding( Scene, entry.RootId )) ) continue;
				var current = car.Active && Occupied( car.GameObject )
					? CaptureOccupiedVehicle( manager, car, entry )
					: manager.CaptureIssuedVehicle( caller, car, entry.RootId, entry.ModelId );
				if ( current is null || !current( models ) ) continue;
				checks[entry.RootId] = (approved, sampledAt) => SameLivePass( manager, car, entry, pass, sampledAt )
					&& current( approved )
					&& MatchesPassScope( scope, entry, pass, held );
			}
			directoryIds?.AddRange( checks.Keys );
			return (id, approved, sampledAt) => checks.TryGetValue( id, out var check ) && check( approved, sampledAt );
		}

		internal string IssuedPassLabel( GameManager manager, Connection caller, object session, Guid id, bool french,
			VehicleListings listings, Func<bool> inspectOwnerRow )
		{
			if ( bindingBusy || !initialized || session is null || id == Guid.Empty
				|| !authored.TryGetValue( id, out var car ) || !car.IsValid()
				|| !assigned.TryGetValue( car, out var entry ) || entry.RootId != id
				|| entry.PeekGuestAt( Time.NowDouble ) is not { } pass || !ReferenceEquals( pass.Owner, caller )
				|| !ReferenceEquals( pass.OwnerSession, session ) || !SameLivePass( manager, car, entry, pass, Time.NowDouble ) )
				return null;

			var occupied = car.Active && Occupied( car.GameObject );
			if ( occupied )
			{
				var current = CaptureOccupiedVehicle( manager, car, entry );
				if ( current is null ) return null;
				var before = false;
				var approved = listings.InspectGarage( out var catalog, models => before = current( models ) );
				if ( !before || approved is null || !listings.IsCurrentInspection( catalog ) || !current( approved ) ) return null;
			}
			else if ( !inspectOwnerRow() ) return null;
			var now = Time.NowDouble;
			if ( !SameLivePass( manager, car, entry, pass, now ) ) return null;
			var terms = FormatPassLabel( french ? "Pass accordé" : "Issued pass", pass, now, PassLocked( entry, pass ), french,
				showTerms: true );
			if ( !occupied ) return terms;
			// Occupied cars can be reviewed by root ID without becoming selectable for parking.
			return terms + (french
				? "\nPour y mettre fin, ouvrez le Garage et choisissez « Take back all ». Personne ne sera éjecté."
				: "\nTo end it, open the Garage and choose Take back all. Nobody will be ejected.");
		}

		private bool TryNextDriverPass( GameManager manager, Connection caller, object session,
			VehicleListings listings, IReadOnlyList<VehicleModel> catalog, IReadOnlyDictionary<string, string> models,
			bool french, bool issued, out (FourWheelVehicle Car, Assignment Entry, GuestPass Pass, string Name) best )
		{
			// Select after catalog discovery so callbacks cannot leave a stale deadline at the front.
			best = default;
			var now = Time.NowDouble;
			if ( bindingBusy || !initialized || session is null || !double.IsFinite( now ) ) return false;
			var earliest = double.PositiveInfinity;
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.PeekGuestAt( now ) is not { } pass || pass.Window is not { } window
					|| !ReferenceEquals( issued ? pass.Owner : pass.Guest, caller )
					|| !ReferenceEquals( issued ? pass.OwnerSession : pass.GuestSession, session )
					|| !double.IsFinite( window.End ) || window.End > earliest
					|| (window.End == earliest && pass.ReturnReference.CompareTo( best.Pass.ReturnReference ) >= 0)
					|| !SameLivePass( manager, car, entry, pass, now ) ) continue;
				var name = PassVehicleLabel( manager, car, entry, listings, catalog, models, french, issued );
				if ( name is null ) continue;
				best = (car, entry, pass, name);
				earliest = window.End;
			}
			return true;
		}

		internal Func<string> NearestBorrowedPassChoice( GameManager manager, Connection caller, object session,
			VehicleListings listings, Player player, Func<bool> live, int? passengers = null, bool requireMinute = false )
		{
			if ( passengers is < 1 or > 8 ) return null;
			bool EnoughTime( GuestPass pass, double at ) => !requireMinute || pass.Window is not { } window
				|| (double.IsFinite( window.End ) && window.End - at >= 60d);
			var before = Time.NowDouble;
			if ( !CanReadGuestTerms || disposingGarage || session is null || !double.IsFinite( before ) ) return null;
			var candidates = new List<(Assignment Entry, GuestPass Pass, Func<double, IReadOnlyDictionary<string, string>, bool> Current)>();
			var models = listings.InspectGarage( out var catalog, prior =>
			{
				foreach ( var (car, entry) in assigned )
				{
					// Peek only. Admission helpers that retire stale grants must not run on this read.
					if ( entry.PeekGuestAt( before ) is not { } pass || !ReferenceEquals( pass.Guest, caller )
						|| !ReferenceEquals( pass.GuestSession, session ) || pass.ReturnReference == Guid.Empty
						|| !EnoughTime( pass, before ) || !SameLivePass( manager, car, entry, pass, before ) || PassLocked( entry, pass )
						|| !entry.DriverSeat.Active || entry.DriverSeat.IsOccupied
						|| PendingDriverSeat( entry.DriverSeat, entry.RootId, true ) ) continue;
					// Seat capacity belongs to the verified assignment. The pass remains the caller's only authority.
					var vehicle = passengers is int count
						? CaptureActiveSeatMatch( manager, car, entry.Account, count )
						: CaptureOccupiedVehicle( manager, car, entry, allowEmpty: true );
					if ( vehicle is null || !vehicle( prior ) ) continue;
					bool Current( double at, IReadOnlyDictionary<string, string> approved ) =>
						EnoughTime( pass, at ) && SameLivePass( manager, car, entry, pass, at ) && !PassLocked( entry, pass )
						&& !entry.DriverSeat.IsOccupied && !PendingDriverSeat( entry.DriverSeat, entry.RootId, true )
						&& vehicle( approved );
					candidates.Add( (entry, pass, Current) );
				}
			} );
			bool Valid() => live() && CanReadGuestTerms && !disposingGarage && listings.IsCurrentInspection( catalog );
			if ( models is null || !Valid() ) return null;
			var now = Time.NowDouble;
			var origin = player.WorldPosition;
			if ( !double.IsFinite( now ) || (requireMinute && now < before) || !origin.IsFinite ) return null;
			var winner = -1;
			var distance = float.PositiveInfinity;
			for ( var i = 0; i < candidates.Count; i++ )
			{
				var row = candidates[i];
				if ( !row.Current( now, models ) ) continue;
				var range = (row.Entry.SeatObject.WorldPosition - origin).Length;
				if ( !float.IsFinite( range ) || range > distance || (range == distance
					&& row.Pass.ReturnReference.CompareTo( candidates[winner].Pass.ReturnReference ) >= 0) ) continue;
				distance = range;
				winner = i;
			}
			if ( !Valid() || !origin.Equals( player.WorldPosition ) ) return null;
			if ( winner < 0 ) return () => Valid() ? string.Empty : null;
			var best = candidates[winner];
			// Recheck the exact winning pass inside the private recipient scope, after discovery.
			return () =>
			{
				if ( !Valid() || !origin.Equals( player.WorldPosition ) ) return null;
				var final = Time.NowDouble;
				if ( !double.IsFinite( final ) || (requireMinute && final < now) || !best.Current( final, models )
					|| (best.Entry.SeatObject.WorldPosition - origin).Length != distance ) return null;
				return best.Pass.ReturnReference.ToString( "N" );
			};
		}

		internal string NextBorrowedPassChoice( GameManager manager, Connection caller, object session,
			VehicleListings listings, IReadOnlyList<VehicleModel> catalog, IReadOnlyDictionary<string, string> models, bool french )
		{
			if ( !TryNextDriverPass( manager, caller, session, listings, catalog, models, french, false, out var best ) ) return null;
			if ( best.Pass is null ) return string.Empty;
			return SameLivePass( manager, best.Car, best.Entry, best.Pass, Time.NowDouble )
				? best.Pass.ReturnReference.ToString( "N" ) : null;
		}

		internal string NextIssuedPassChoice( GameManager manager, Connection caller, object session,
			VehicleListings listings, IReadOnlyList<VehicleModel> catalog, IReadOnlyDictionary<string, string> models,
			bool french, IssuedRowCheck issuedRows )
		{
			if ( issuedRows is null || !TryNextDriverPass( manager, caller, session, listings, catalog, models, french, true, out var best ) )
				return null;
			// Match the text read. An anonymous earliest pass must not select a different vehicle.
			if ( best.Pass is null || !issuedRows( best.Entry.RootId, models, Time.NowDouble ) ) return string.Empty;
			return SameLivePass( manager, best.Car, best.Entry, best.Pass, Time.NowDouble )
				? best.Entry.RootId.ToString( "N" ) : null;
		}

		internal string NextDriverPassLabel( GameManager manager, Connection caller, object session,
			VehicleListings listings, IReadOnlyList<VehicleModel> catalog, IReadOnlyDictionary<string, string> models,
			bool french, bool issued, IssuedRowCheck issuedRows )
		{
			if ( !TryNextDriverPass( manager, caller, session, listings, catalog, models, french, issued, out var best ) ) return null;
			if ( best.Pass is null ) return issued
				? french ? "Aucun pass accordé à durée limitée." : "No timed issued passes."
				: french ? "Aucun pass emprunté à durée limitée." : "No timed borrowed passes.";
			var suffix = PassReferenceLabel( issued, issuedRows, best.Entry.RootId, models, Time.NowDouble, best.Pass, french );
			var now = Time.NowDouble;
			if ( !SameLivePass( manager, best.Car, best.Entry, best.Pass, now ) ) return null;
			return FormatPassLabel( best.Name, best.Pass, now, PassLocked( best.Entry, best.Pass ), french, showTerms: true ) + suffix;
		}

		private static string PassReferenceLabel( bool issued, IssuedRowCheck issuedRows, Guid rootId,
			IReadOnlyDictionary<string, string> models, double now, GuestPass pass, bool french )
		{
			if ( !issued ) return french ? $" · Retour {pass.ReturnReference:N}" : $" · Return {pass.ReturnReference:N}";
			if ( issuedRows?.Invoke( rootId, models, now ) != true ) return string.Empty;
			return french ? $" · Véhicule {rootId:N}" : $" · Vehicle {rootId:N}";
		}

		private bool CurrentBorrowedPass( GameManager manager, Connection caller, object session,
			FourWheelVehicle car, Assignment entry, GuestPass pass, double now ) =>
			ReferenceEquals( pass.Guest, caller ) && ReferenceEquals( pass.GuestSession, session )
			&& SameLivePass( manager, car, entry, pass, now );

		// Both callers have verified the exact live pass at this same clock sample.
		private static int RemainingPassSeconds( GuestPass pass, double now ) =>
			pass.Window is { } window ? (int)Math.Ceiling( window.End - now ) : -1;

		internal int IssuedPassWindow( GameManager manager, Connection caller, object session, Guid id )
		{
			if ( id == Guid.Empty || !CurrentReviewer( manager, caller, session )
				|| !authored.TryGetValue( id, out var car ) || !car.IsValid()
				|| !assigned.TryGetValue( car, out var entry ) || entry.RootId != id || entry.Account != (long)caller.SteamId
				|| !(manager.IsGarageParked( Scene, id, car ) || (car.Active && manager.CanChangeGarageBinding( Scene, id ))) )
				return 0;

			var now = Time.NowDouble;
			if ( !double.IsFinite( now ) || entry.PeekGuestAt( now ) is not { } pass
				|| !ReferenceEquals( pass.Owner, caller ) || !ReferenceEquals( pass.OwnerSession, session )
				|| !SameLivePass( manager, car, entry, pass, now ) ) return 0;
			return RemainingPassSeconds( pass, now );
		}

		internal int BorrowedPassWindow( GameManager manager, Connection caller, object session, Guid reference )
		{
			if ( reference == Guid.Empty || !CurrentReviewer( manager, caller, session ) ) return 0;
			var now = Time.NowDouble;
			if ( !double.IsFinite( now ) ) return 0;
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.PeekGuestAt( now ) is not { } pass || pass.ReturnReference != reference ) continue;
				if ( !CurrentBorrowedPass( manager, caller, session, car, entry, pass, now ) ) return 0;
				return RemainingPassSeconds( pass, now );
			}
			return 0;
		}

		internal string BorrowedPassLabel( GameManager manager, Connection caller, object session,
			VehicleListings listings, Guid reference, bool french )
		{
			if ( bindingBusy || !initialized || session is null || reference == Guid.Empty ) return null;
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.PeekGuestAt( Time.NowDouble ) is not { } pass || pass.ReturnReference != reference ) continue;
				bool CurrentPass( double sampledAt ) =>
					CurrentBorrowedPass( manager, caller, session, car, entry, pass, sampledAt );

				if ( !CurrentPass( Time.NowDouble ) ) return null;
				var models = listings.InspectGarage( out var catalog );
				if ( models is null || !listings.IsCurrentInspection( catalog ) || !CurrentPass( Time.NowDouble ) ) return null;
				var name = PassVehicleLabel( manager, car, entry, listings, catalog, models, french, issued: false, inspectedPass: pass );
				var now = Time.NowDouble;
				if ( name is null || !listings.IsCurrentInspection( catalog ) || !CurrentPass( now ) ) return null;
				return FormatPassLabel( name, pass, now, PassLocked( entry, pass ), french, showTerms: true );
			}
			return null;
		}

		private IEnumerable<KeyValuePair<FourWheelVehicle, Assignment>> OrderedPasses( Func<Assignment, bool> include ) =>
			assigned.Where( pair => include( pair.Value ) )
				.OrderBy( pair => pair.Value.ModelId, StringComparer.Ordinal )
				.ThenBy( pair => pair.Value.RootId );

		internal Func<string[]> BorrowedPassChoices( GameManager manager, Connection caller, object session,
			VehicleListings listings, bool french, int page, int size, PassChoiceScope scope, out int pages )
		{
			pages = 0;
			if ( !CanReadGuestTerms || session is null ) return null;
			bool Matches( FourWheelVehicle car, Assignment entry, GuestPass pass, GuestLock held, double at ) =>
				CurrentBorrowedPass( manager, caller, session, car, entry, pass, at ) && MatchesPassScope( scope, entry, pass, held );

			var before = Time.NowDouble;
			var candidates = new List<(FourWheelVehicle Car, Assignment Entry, GuestPass Pass, GuestLock Held)>();
			foreach ( var (car, entry) in OrderedPasses( item => item.PeekGuestAt( before ) is { } guest
				&& ReferenceEquals( guest.Guest, caller ) && ReferenceEquals( guest.GuestSession, session ) ) )
			{
				var pass = entry.PeekGuestAt( before );
				var held = entry.Lock;
				if ( pass is not null && Matches( car, entry, pass, held, before ) )
					candidates.Add( (car, entry, pass, held) );
			}

			var models = listings.InspectGarage( out var catalog );
			if ( models is null || !listings.IsCurrentInspection( catalog ) ) return null;
			var now = Time.NowDouble;
			var visible = candidates.Where( row => Matches( row.Car, row.Entry, row.Pass, row.Held, now )
				&& PassVehicleLabel( manager, row.Car, row.Entry, listings, catalog, models, french, issued: false ) is not null ).ToList();
			pages = visible.Count == 0 ? 1 : 1 + (visible.Count - 1) / size;
			if ( page > pages ) return null;
			var offset = (page - 1) * size;
			var selected = visible.Skip( offset ).Take( size ).ToArray();
			return () =>
			{
				var delivery = Time.NowDouble;
				if ( !listings.IsCurrentInspection( catalog ) || selected.Any( row =>
					!Matches( row.Car, row.Entry, row.Pass, row.Held, delivery ) ) ) return null;
				return selected.Select( row => row.Pass.ReturnReference.ToString( "N" ) ).ToArray();
			};
		}

		internal List<string> DriverPassLabels( GameManager manager, Connection caller, object session,
			VehicleListings listings, IReadOnlyList<VehicleModel> catalog, IReadOnlyDictionary<string, string> models, bool french, bool issued,
			IssuedRowCheck issuedRows, out int timedCount )
		{
			timedCount = 0;
			if ( bindingBusy || !initialized || manager.Scene != Scene || Get( Scene ) != this || Scene != Game.ActiveScene
				|| session is null || !ReferenceEquals( manager.GarageSession( caller ), session ) ) return null;

			bool RequestedPass( Assignment entry )
			{
				if ( entry.Guest is not { } pass ) return false;
				return issued
					? entry.Account == (long)caller.SteamId && ReferenceEquals( pass.Owner, caller )
						&& ReferenceEquals( pass.OwnerSession, session )
					: BorrowedBy( entry, caller, session );
			}

			var candidates = new List<(FourWheelVehicle Car, Assignment Entry, GuestPass Pass, string Label)>();
			foreach ( var (car, entry) in OrderedPasses( RequestedPass ) )
			{
				if ( !PassRootCurrent( car, entry ) )
				{
					entry.Guest = null;
					continue;
				}
				if ( RetireOwnerOnlyPass( car, entry ) || CurrentGuest( manager, car, entry ) is null || entry.Guest is not { } pass ) continue;

				var label = PassVehicleLabel( manager, car, entry, listings, catalog, models, french, issued );
				if ( label is null ) continue;
				candidates.Add( (car, entry, pass, label) );
			}

			// Sample once after discovery and formatting, before paging. Keep the return code last for copying.
			var now = Time.NowDouble;
			var rows = new List<string>( candidates.Count );
			foreach ( var (car, entry, pass, name) in candidates )
			{
				if ( !ReferenceEquals( assigned.GetValueOrDefault( car ), entry )
					|| !ReferenceEquals( entry.GuestAt( now ), pass ) ) continue;
				var label = FormatPassLabel( name, pass, now, GuestLocked( manager, entry ), french );
				rows.Add( label + PassReferenceLabel( issued, issuedRows, entry.RootId, models, now, pass, french ) );
				if ( pass.Window.HasValue ) timedCount++;
			}
			return rows;
		}

		internal object DriverAssignment( FourWheelVehicle car ) => assigned.GetValueOrDefault( car );

		internal static bool ValidOwnerLabel( string text ) => AddonMetadata.Plain( text, 32 )
			&& text.Count( char.IsDigit ) < 17 && text.All( c => char.IsLetterOrDigit( c ) || " -'’.".Contains( c ) );

		internal MapInstance LabelMap( RpSettings settings )
		{
			if ( bindingBusy || !initialized || settings is null || Get( Scene ) != this || Scene != Game.ActiveScene ) return null;
			var map = LaunchMap();
			var mapId = RpConfig.NormalizeMapId( map?.MapName );
			return !string.IsNullOrEmpty( mapId ) && ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( mapId ) )
				? map : null;
		}

		// Scan the map once per snapshot. Matching both translations still yields only one vehicle.
		internal IEnumerable<(GarageVehicleMarker Marker, string Key, FourWheelVehicle Car)> MatchingMarkers(
			MapInstance map, string text )
		{
			var mapId = RpConfig.NormalizeMapId( map.MapName );
			var markers = CaptureMarkers();
			foreach ( var key in markers.Keys )
			{
				if ( SlotIssue( mapId, key, markers, out var slot ) is not null ) continue;
				var marker = slot.Marker;
				if ( (slot.Car.Active && !marker.Active) || !ValidOwnerLabel( marker.OwnerLabel ) ) continue;
				if ( text is null || string.Equals( marker.OwnerLabel, text, StringComparison.OrdinalIgnoreCase )
					|| (ValidOwnerLabel( marker.FrenchOwnerLabel )
						&& string.Equals( marker.FrenchOwnerLabel, text, StringComparison.OrdinalIgnoreCase )) )
					yield return (marker, key, slot.Car);
			}
		}

		// Scene metadata is public. Only private owner reads consume this display text.
		internal (MapInstance Map, GarageVehicleMarker Marker, string Key, string Text) OwnerDisplay(
			FourWheelVehicle car, RpSettings settings, bool french )
		{
			var marker = car.GameObject.GetComponentsInChildren<GarageVehicleMarker>( true ).FirstOrDefault();
			if ( !marker.IsValid() || !AddonMetadata.ValidId( marker.VehicleKey ) ) return default;
			var map = LaunchMap();
			var mapId = RpConfig.NormalizeMapId( map?.MapName );
			if ( string.IsNullOrEmpty( mapId ) || !ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( mapId ) )
				|| SlotIssue( mapId, marker.VehicleKey, CaptureMarkers(), out var slot ) is not null
				|| !ReferenceEquals( slot.Marker, marker ) || !ReferenceEquals( slot.Car, car )
				|| (car.Active && !marker.Active) ) return default;

			if ( !ValidOwnerLabel( marker.OwnerLabel ) ) return default;
			var text = french && ValidOwnerLabel( marker.FrenchOwnerLabel ) ? marker.FrenchOwnerLabel : marker.OwnerLabel;
			return (map, marker, marker.VehicleKey, text);
		}

		internal string DriverPolicy( GameManager manager, FourWheelVehicle car, long account,
			IReadOnlyDictionary<string, string> approvals, BaseChair driver, GameObject seatObject, out string modelId )
		{
			modelId = null;
			if ( bindingBusy || !initialized || Get( Scene ) != this || manager.Scene != Scene || Scene != Game.ActiveScene ) return null;
			var entry = assigned.GetValueOrDefault( car );
			if ( entry is not null && (entry.Account != account || entry.RootId != car.GameObject.Id
				|| RetireChangedDriver( car, entry )) ) return null;
			var guest = entry is null ? null : CurrentGuest( manager, car, entry );
			if ( !ReferenceEquals( car.Seat, driver ) || !driver.IsValid() || !seatObject.IsValid() || seatObject.IsDestroyed
				|| !ReferenceEquals( driver.GameObject, seatObject ) || !ReferenceEquals( seatObject.Root, car.GameObject )
				|| driver.Scene != Scene || (car.Active && !driver.Active) ) return null;
			modelId = ApprovedModel( car, approvals, out var path );
			if ( modelId is null ) return null;
			if ( entry is null ) return driver is GarageDriverSeat ? null : "native";
			if ( !ReferenceEquals( entry.SeatObject, seatObject ) || !ReferenceEquals( entry.Members[0], car.GameObject )
				|| modelId != entry.ModelId
				|| !MatchesIdentity( car, account, path, entry.ModelId ) ) return null;
			if ( driver is not GarageDriverSeat ) return "native";
			if ( RetireOwnerOnlyPass( car, entry ) ) return "owner_only";
			if ( GuestLocked( manager, entry ) ) return guest is null ? "locked" : "locked_pass";
			return guest is null ? "unshared" : "shared";
		}

		internal bool GuestMayDrive( GameManager manager, BaseChair seat, Connection caller )
		{
			if ( seat is not GarageDriverSeat || !authored.TryGetValue( seat.GameObject.Root.Id, out var car )
				|| !car.IsValid() || !assigned.TryGetValue( car, out var entry ) || !ReferenceEquals( entry.DriverSeat, seat ) )
				return false;
			if ( RetireOwnerOnlyPass( car, entry ) || caller is null ) return false;
			var guest = CurrentGuest( manager, car, entry );
			return !GuestLocked( manager, entry ) && ReferenceEquals( guest, caller );
		}

		// Only the bound driver slot can retire a pass. Release paths do not require sharing to be enabled.
		private static bool RetireOwnerOnlyPass( FourWheelVehicle car, Assignment entry )
		{
			if ( entry.DriverSeat is not GarageDriverSeat driver || !driver.IsValid()
				|| !ReferenceEquals( car.Seat, driver ) || !driver.OwnerOnly ) return false;
			entry.Guest = null;
			return true;
		}

		private static bool RetireChangedDriver( FourWheelVehicle car, Assignment entry )
		{
			if ( ReferenceEquals( car.Seat, entry.DriverSeat ) ) return false;
			entry.Guest = null;
			return true;
		}

		// A parked or occupied car can still have a pass. Admission checks remain separate.
		private static Connection CurrentGuest( GameManager manager, FourWheelVehicle car, Assignment entry )
		{
			if ( entry.Guest is not { } pass ) return null;
			if ( !PassSessionsCurrent( manager, car, entry, pass ) )
			{
				entry.Guest = null;
				return null;
			}
			return pass.Guest;
		}
	}
}
