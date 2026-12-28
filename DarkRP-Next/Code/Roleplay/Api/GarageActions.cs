#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Api;

/// <summary>Private garage reads and explicit incoming pass preferences. Callback requests discard
/// replies from before a local ownership or guest change notice. Dispose on leaving the view.</summary>
public static class GarageActions
{
	/// <summary>Ask to allow or decline new guest passes for this session. Existing passes
	/// are unaffected. Check the host's private reply for the result.</summary>
	public static void SetIncomingPasses( bool enabled, bool french ) =>
		GameManager.SetIncomingGaragePasses( enabled, french );

	/// <summary>Ask to clear the session override and follow the server default for new passes.
	/// An active break keeps its deadline. Existing passes stay unchanged. Check the private reply.</summary>
	public static void ResetIncomingGaragePasses( bool french ) => GameManager.ResetIncomingGaragePasses( french );

	/// <summary>Ask to accept only new timed guest passes this session. Existing passes
	/// are unchanged. The host decides whether the change takes effect.</summary>
	public static void AcceptTimedPasses( bool french ) => GameManager.AcceptTimedGaragePasses( french );

	/// <summary>Ask to accept only new two-minute passes this session. Existing passes
	/// are unchanged. Check the private host reply before relying on the preference.</summary>
	public static void AcceptShortPasses( bool french ) => GameManager.AcceptShortGaragePasses( french );

	/// <summary>Ask to pause new passes for five minutes. The host keeps the current
	/// session preference and existing passes. Check the private reply for status.</summary>
	public static void PauseIncomingPasses( bool french ) => GameManager.PauseIncomingGaragePasses( french );

	/// <summary>Ask to end an active break early and restore the saved preference,
	/// including decline. Without a break the current mode stays unchanged.</summary>
	public static void ResumeIncomingPasses( bool french ) => GameManager.ResumeIncomingGaragePasses( french );

	/// <summary>Check the current session's incoming pass preference privately without changing it.</summary>
	public static void RequestIncomingPasses( bool french ) =>
		GameManager.ReadIncomingGaragePasses( french );

	/// <summary>Read the effective mode ("all", "timed", "short" or "none"). A pause also
	/// returns "none". Use RequestIncomingPasses for remaining break time. This says nothing
	/// about existing passes or server grant policy. True means local dispatch only.
	/// Dispose on preference change, replacement or view exit, even without a reply.</summary>
	public static bool TryRequestIncomingPassChoice( Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new IncomingPassChoiceRequest( receive ).TrySend( out request );
	}

	private sealed class IncomingPassChoiceRequest( Action<string> callback )
		: InventoryActions.InventoryLookup<string>( callback )
	{
		private readonly Func<bool> current = CaptureGarageVisit();

		protected override void Send( Guid token )
		{
			GameManager.IncomingPassChoiceReply += Reply;
			GameManager.RequestIncomingPassChoice( token );
		}

		protected override void Unsubscribe() => GameManager.IncomingPassChoiceReply -= Reply;

		private void Reply( Guid token, string mode )
		{
			if ( !Matches( token ) ) return;
			if ( !current() || !ValidIncomingMode( mode ) )
			{
				Dispose();
				return;
			}
			Complete( mode );
		}
	}

	private static bool ValidIncomingMode( string mode ) => mode is "all" or "timed" or "short" or "none";

	/// <summary>Read seconds left (zero when inactive) and the saved incoming mode, including
	/// during a pause. Dispose on preference change or view exit. This never resumes passes.</summary>
	public static bool TryRequestIncomingBreak( Action<int, string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		var current = CaptureGarageVisit();
		return current() && new IncomingBreakRequest( current, row => receive( row.Seconds, row.Mode ) )
			.TrySend( out request );
	}

	private sealed class IncomingBreakRequest( Func<bool> current, Action<(int Seconds, string Mode)> receive )
		: InventoryActions.InventoryLookup<(int, string)>( receive )
	{
		protected override void Send( Guid nonce )
		{
			GameManager.IncomingBreakReply += Reply;
			GameManager.ReadIncomingBreak( nonce );
		}

		protected override void Unsubscribe() => GameManager.IncomingBreakReply -= Reply;

		private void Reply( Guid nonce, int seconds, string mode )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() || seconds is < 0 or > 300 || !ValidIncomingMode( mode ) )
			{
				Dispose();
				return;
			}
			Complete( (seconds, mode) );
		}
	}

	/// <summary>Capture a private garage view. Discard its results after a local ownership
	/// or guest change notice, session replacement or scene change. No access is granted.</summary>
	public static Func<bool> CaptureGarageVisit()
	{
		if ( !Networking.IsActive || Game.IsOnMenu || Connection.Local is not { } local || local.Id == Guid.Empty )
			return static () => false;
		var scene = Game.ActiveScene;
		var audience = new DarkRPNext.Client.CityOverlay.Audience( GameManager.Current, local, local.Id );
		if ( !audience.IsBound ) return static () => false;
		var account = local.SteamId.Value;
		var revision = GameManager.LocalGarageRevision;
		return () => Networking.IsActive && !Game.IsOnMenu && ReferenceEquals( scene, Game.ActiveScene )
			&& audience.IsBound && local.SteamId.Value == account
			&& ReferenceEquals( revision, GameManager.LocalGarageRevision );
	}

	/// <summary>Check a borrowed pass by its private return reference. Zero means unavailable,
	/// -1 means session length, otherwise seconds remaining rounded up. Dispose on selection change.</summary>
	public static bool TryRequestBorrowedPassWindow( string reference, Action<int> receive, out IDisposable request ) =>
		RequestPassWindow( reference, false, receive, out request );

	/// <summary>Check the pass issued for an owned vehicle by its exact root ID. Zero means unavailable,
	/// -1 means session length, otherwise seconds remaining rounded up. Dispose on selection change.</summary>
	public static bool TryRequestIssuedPassWindow( string vehicleId, Action<int> receive, out IDisposable request ) =>
		RequestPassWindow( vehicleId, true, receive, out request );

	private static bool RequestPassWindow( string id, bool issued, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !VehicleActions.ValidGarageId( id ) ) return false;
		return new PassWindowRequest( id, issued, receive ).TrySend( out request );
	}

	private sealed class PassWindowRequest( string id, bool issued, Action<int> receive )
		: InventoryActions.InventoryLookup<int>( receive )
	{
		private readonly Func<bool> current = CaptureGarageVisit();

		protected override void Send( Guid nonce )
		{
			if ( issued )
			{
				GameManager.IssuedPassWindowReply += Reply;
				GameManager.ReadIssuedPassWindow( id, nonce );
			}
			else
			{
				GameManager.BorrowedPassWindowReply += Reply;
				GameManager.ReadBorrowedPassWindow( id, nonce );
			}
		}

		protected override void Unsubscribe()
		{
			if ( issued ) GameManager.IssuedPassWindowReply -= Reply;
			else GameManager.BorrowedPassWindowReply -= Reply;
		}

		private void Reply( Guid nonce, int seconds )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() || seconds < -1 ) Dispose();
			else Complete( seconds );
		}
	}

	/// <summary>Review returning your current borrowed passes. An empty review gives
	/// Guid.Empty and zero. Dispose on leaving the view and drop the token on garage change.</summary>
	public static bool TryRequestBorrowedReturn( Action<Guid, int> receive, out IDisposable request )
		=> ReviewBorrowedReturn( GameManager.ReadBorrowedReturn, receive, out request );

	/// <summary>Review only session-length borrowed passes, excluding timed passes.
	/// Keep the exact token for explicit confirmation or abandonment during this garage visit.</summary>
	public static bool TryRequestSessionPassReturn( Action<Guid, int> receive, out IDisposable request )
		=> ReviewBorrowedReturn( GameManager.ReadSessionPassReturn, receive, out request );

	/// <summary>Review returning only timed borrowed passes. Session passes stay.
	/// Confirm or abandon the borrowed return token separately during this visit.</summary>
	public static bool TryRequestTimedPassReturn( Action<Guid, int> receive, out IDisposable request )
		=> ReviewBorrowedReturn( GameManager.ReadTimedPassReturn, receive, out request );

	private static bool ReviewBorrowedReturn( Action<Guid> read, Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new PassReviewRequest( false, read, row => receive( row.Token, row.Count ) )
			.TrySend( out request );
	}

	/// <summary>Review your issued passes, including parked vehicles. Empty returns
	/// Guid.Empty and zero. Dispose on view change and drop the token on garage change.</summary>
	public static bool TryRequestIssuedRevocation( Action<Guid, int> receive, out IDisposable request )
		=> ReviewIssuedRevocation( GameManager.ReadIssuedRevocation, receive, out request );

	/// <summary>Review only session-length passes you issued. Timed passes are excluded.
	/// Confirm or abandon the exact issued review separately. Dispose on visit change.</summary>
	public static bool TryRequestSessionPassRevocation( Action<Guid, int> receive, out IDisposable request )
		=> ReviewIssuedRevocation( GameManager.ReadSessionPassRevocation, receive, out request );

	/// <summary>Review revoking only timed passes you issued. Session passes stay.
	/// Confirm or abandon the issued revocation token separately during this visit.</summary>
	public static bool TryRequestTimedPassRevocation( Action<Guid, int> receive, out IDisposable request )
		=> ReviewIssuedRevocation( GameManager.ReadTimedPassRevocation, receive, out request );

	private static bool ReviewIssuedRevocation( Action<Guid> read, Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new PassReviewRequest( true, read, row => receive( row.Token, row.Count ) )
			.TrySend( out request );
	}

	/// <summary>Review only passes issued to another driver's exact SteamID64. Use
	/// TryConfirmIssuedRevocation or TryAbandonIssuedRevocation with that token only.
	/// Dispose and discard the review on driver, garage or visit change.</summary>
	public static bool TryRequestDriverRevocation( string account, Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !PropertyActions.IsIndividualAccount( account ) || Connection.Local is not { } local
			|| local.SteamId.Value.ToString( System.Globalization.CultureInfo.InvariantCulture ) == account ) return false;
		return new PassReviewRequest( true, nonce => GameManager.ReadDriverRevocation( account, nonce ),
			row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review one owned vehicle's requested guest lock state. An empty token means
	/// unavailable. Dispose on edit or visit change. Never confirm from the reply callback.</summary>
	public static bool TryReviewGuestLock( string id, bool locked, Action<Guid> receive, out IDisposable request )
	{
		request = null;
		if ( !VehicleActions.ValidGarageId( id ) || receive is null ) return false;
		return new GuestLockReview( id, locked, receive ).TrySend( out request );
	}

	private sealed class GuestLockReview( string id, bool locked, Action<Guid> receive )
		: InventoryActions.InventoryLookup<Guid>( receive )
	{
		private readonly Func<bool> current = CaptureGarageVisit();
		private static GuestLockReview pending;

		protected override void Send( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.GuestLockReviewReply += Reply;
			GameManager.ReviewGuestLock( id, locked, nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.GuestLockReviewReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, string root, bool requested, Guid token )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() || root != id || requested != locked ) { Dispose(); return; }
			Complete( token );
		}
	}

	/// <summary>Confirm the exact reviewed vehicle and lock state once within ten seconds.
	/// Only the private reply reports locked, unlocked or blocked. Dispose on leaving the view.</summary>
	public static bool TryConfirmGuestLock( string id, bool locked, Guid token, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( !VehicleActions.ValidGarageId( id ) || token == Guid.Empty || receive is null ) return false;
		return new GuestLockConfirmation( id, locked, token, receive ).TrySend( out request );
	}

	private sealed class GuestLockConfirmation( string id, bool locked, Guid token, Action<string> receive )
		: InventoryActions.InventoryLookup<string>( receive )
	{
		private readonly Func<bool> current = CaptureGarageVisit();

		protected override void Send( Guid nonce )
		{
			GameManager.GarageGuestReply += Reply;
			GameManager.ConfirmGuestLock( id, locked, token, nonce );
		}

		protected override void Unsubscribe() => GameManager.GarageGuestReply -= Reply;

		private void Reply( Guid nonce, string status )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() || (status != "blocked" && status != (locked ? "locked" : "unlocked")) )
			{
				Dispose();
				return;
			}
			Complete( status );
		}
	}

	private sealed class PassReviewRequest( bool issued, Action<Guid> read, Action<(Guid Token, int Count)> receive )
		: InventoryActions.InventoryLookup<(Guid, int)>( receive )
	{
		private readonly Func<bool> current = CaptureGarageVisit();

		protected override void Send( Guid nonce )
		{
			if ( issued ) GameManager.IssuedRevocationReply += Reply;
			else GameManager.BorrowedReturnReply += Reply;
			read( nonce );
		}

		protected override void Unsubscribe()
		{
			if ( issued ) GameManager.IssuedRevocationReply -= Reply;
			else GameManager.BorrowedReturnReply -= Reply;
		}

		private void Reply( Guid nonce, Guid token, int count )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() || count < 0 || (count == 0) != (token == Guid.Empty) ) { Dispose(); return; }
			Complete( (token, count) );
		}
	}

	/// <summary>Confirm only the reviewed passes within ten seconds. The private result
	/// is "returned" or "none". True means dispatch only. Dispose on visit change.</summary>
	public static bool TryConfirmBorrowedReturn( Guid token, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( token == Guid.Empty || receive is null ) return false;
		return new PassConfirmation( token, false, receive ).TrySend( out request );
	}

	/// <summary>Explicitly revoke reviewed issued passes within ten seconds. The private
	/// result is "cleared" or "unchanged". True means dispatch only. Dispose on visit change.</summary>
	public static bool TryConfirmIssuedRevocation( Guid token, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( token == Guid.Empty || receive is null ) return false;
		return new PassConfirmation( token, true, receive ).TrySend( out request );
	}

	private sealed class PassConfirmation( Guid token, bool issued, Action<string> receive )
		: InventoryActions.InventoryLookup<string>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid nonce )
		{
			GameManager.GarageGuestReply += Reply;
			if ( issued ) GameManager.ConfirmIssuedRevocation( token, nonce );
			else GameManager.ConfirmBorrowedReturn( token, nonce );
		}

		protected override void Unsubscribe() => GameManager.GarageGuestReply -= Reply;

		private void Reply( Guid nonce, string status )
		{
			if ( !Matches( nonce ) ) return;
			var valid = issued ? status is "cleared" or "unchanged" : status is "returned" or "none";
			if ( Connection.Local?.SteamId.Value != account || !valid ) { Dispose(); return; }
			Complete( status );
		}
	}

	/// <summary>Keep all passes and abandon the exact review.</summary>
	public static bool TryAbandonBorrowedReturn( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonBorrowedReturn( token );
		return true;
	}

	/// <summary>Keep issued passes and retire only the exact revocation review.</summary>
	public static bool TryAbandonIssuedRevocation( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonIssuedRevocation( token );
		return true;
	}

	/// <summary>Read remaining active slots (-1 for unlimited) and parking slots, in that order.
	/// No slot is reserved. Dispose on leaving the menu or replacing the request.</summary>
	public static bool TryRequestGarageRoom( Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new RoomRequest( room => receive( room.Active, room.Parked ) ).TrySend( out request );
	}

	private sealed class RoomRequest( Action<(int Active, int Parked)> receive )
		: InventoryActions.InventoryLookup<(int, int)>( receive )
	{
		private readonly object revision = GameManager.LocalGarageRevision;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.GarageRoomReply += Reply;
			GameManager.RequestGarageRoom( token );
		}

		protected override void Unsubscribe() => GameManager.GarageRoomReply -= Reply;

		private void Reply( Guid token, int active, int parked )
		{
			if ( !Matches( token ) ) return;
			if ( !ReferenceEquals( revision, GameManager.LocalGarageRevision )
				|| Connection.Local?.SteamId.Value != account || active < -1 || parked is < 0 or > 32 )
			{
				Dispose();
				return;
			}
			Complete( (active, parked) );
		}
	}

	/// <summary>Read the current session's remaining grant budget, maximum, grants enabled
	/// and session passes enabled, in that order. A positive budget does not authorize a grant.
	/// True means local dispatch only. Dispose when leaving the menu or replacing the request.</summary>
	public static bool TryRequestGarageGrantAllowance( Action<int, int, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new AllowanceRequest( result => receive( result.Remaining, result.Maximum,
			result.GrantsEnabled, result.SessionPassesEnabled ) ).TrySend( out request );
	}

	/// <summary>Read enabled grant durations in two-minute, ten-minute, session order.
	/// Policy only. Dispose on view change. No vehicle or guest eligibility is implied.</summary>
	public static bool TryRequestGarageGrantDurations( Action<bool, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new GrantDurationsRequest( row => receive( row.Short, row.Ten, row.Session ) ).TrySend( out request );
	}

	private sealed class GrantDurationsRequest( Action<(bool Short, bool Ten, bool Session)> receive )
		: InventoryActions.InventoryLookup<(bool, bool, bool)>( receive )
	{
		private readonly Func<bool> current = CaptureGarageVisit();

		protected override void Send( Guid nonce )
		{
			GameManager.GarageGrantDurationsReply += Reply;
			GameManager.ReadGarageGrantDurations( nonce );
		}

		protected override void Unsubscribe() => GameManager.GarageGrantDurationsReply -= Reply;

		private void Reply( Guid nonce, bool shortEnabled, bool tenEnabled, bool sessionEnabled )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() ) { Dispose(); return; }
			Complete( (shortEnabled, tenEnabled, sessionEnabled) );
		}
	}

	public enum PassDuration { TwoMinutes, TenMinutes, Session }

	/// <summary>Submit one explicitly reviewed grant. Only the requested duration is attempted.
	/// Dispose on leaving the view. A missing reply is not proof of rejection.</summary>
	public static bool TryGrantPass( string vehicleId, string account, PassDuration duration,
		Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !VehicleActions.ValidGarageId( vehicleId ) || !PropertyActions.IsIndividualAccount( account )
			|| Connection.Local is not { } local || local.SteamId.Value.ToString( System.Globalization.CultureInfo.InvariantCulture ) == account
			|| duration is not (PassDuration.TwoMinutes or PassDuration.TenMinutes or PassDuration.Session) ) return false;
		return new GrantRequest( vehicleId, account, duration, receive ).TrySend( out request );
	}

	private sealed class GrantRequest( string vehicleId, string account, PassDuration duration, Action<string> receive )
		: InventoryActions.InventoryLookup<string>( receive )
	{
		private readonly Func<bool> current = CaptureGarageVisit();

		protected override void Send( Guid nonce )
		{
			GameManager.GarageGuestReply += Reply;
			switch ( duration )
			{
				case PassDuration.TwoMinutes: GameManager.RequestShortGarageGuest( vehicleId, account, nonce ); break;
				case PassDuration.TenMinutes: GameManager.RequestTimedGarageGuest( vehicleId, account, nonce ); break;
				case PassDuration.Session: GameManager.RequestGarageGuest( vehicleId, account, false, nonce ); break;
			}
		}

		protected override void Unsubscribe() => GameManager.GarageGuestReply -= Reply;

		private void Reply( Guid nonce, string status )
		{
			if ( !Matches( nonce ) ) return;
			if ( !current() ) { Dispose(); return; }
			Complete( status switch
			{
				"ten_disabled" when duration == PassDuration.TenMinutes => status,
				"timed_only" when duration == PassDuration.Session => status,
				"short_granted" when duration == PassDuration.TwoMinutes => status,
				"granted" when duration != PassDuration.TwoMinutes => status,
				"grant_limit" => status,
				_ => "unavailable"
			} );
		}
	}

	private sealed class AllowanceRequest( Action<(int Remaining, int Maximum, bool GrantsEnabled, bool SessionPassesEnabled)> receive )
		: InventoryActions.InventoryLookup<(int, int, bool, bool)>( receive )
	{
		private readonly object revision = GameManager.LocalGarageRevision;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.GarageGrantAllowanceReply += Reply;
			GameManager.RequestGarageGrantAllowance( token );
		}

		protected override void Unsubscribe() => GameManager.GarageGrantAllowanceReply -= Reply;

		private void Reply( Guid token, int remaining, int maximum, bool grantsEnabled, bool sessionPassesEnabled )
		{
			if ( !Matches( token ) ) return;
			if ( !ReferenceEquals( revision, GameManager.LocalGarageRevision )
				|| Connection.Local?.SteamId.Value != account || maximum is < 1 or > 1_024 || remaining < 0 || remaining > maximum )
			{
				Dispose();
				return;
			}
			Complete( (remaining, maximum, grantsEnabled, sessionPassesEnabled) );
		}
	}

	/// <summary>Request up to three occupied vehicle IDs for an exact owned model.
	/// True validates only the inputs. The read never selects a vehicle.</summary>
	public static bool TryRequestOccupiedModelVehicles( string modelId, int page, bool french )
	{
		if ( page is < 1 or > int.MaxValue / 3 || !AddonMetadata.ValidId( modelId ) ) return false;
		GameManager.ReadOccupiedModelVehicles( modelId, page, french );
		return true;
	}

	/// <summary>Request private active and parked counts for one exact model ID.
	/// True only validates the ID. The host determines ownership and capacity.</summary>
	public static bool TryRequestOwnedModelSummary( string modelId, bool french )
	{
		if ( !AddonMetadata.ValidId( modelId ) ) return false;
		GameManager.ReadOwnedModelSummary( modelId, french );
		return true;
	}

	/// <summary>Search owned vehicles by localized model label, tag or alias. True only validates
	/// the phrase and three-row page. The host determines access and matches.</summary>
	public static bool SearchGarageModels( string term, bool parked, int page, bool french )
	{
		if ( !ValidSearch( term, page ) ) return false;
		GameManager.SearchGarageModels( term, parked, page, french );
		return true;
	}

	private static bool ValidSearch( string term, int page ) =>
		page is >= 1 and <= int.MaxValue / 3 && InventorySearch.IsValidPhrase( term );

	/// <summary>Request one private page of zero to three owned vehicle root IDs in host order.
	/// True means local dispatch only. Dispose on changing search, scope, page, language or visit,
	/// even if no reply arrives. The snapshot neither selects a vehicle nor grants access.</summary>
	public static bool TryRequestGarageModelChoices( string term, bool parked, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidSearch( term, page ) ) return false;
		return new ModelChoicesRequest( token => GameManager.RequestGarageModelChoices( term, parked, page, french, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Read up to three owned roots for one exact model ID. No alias search or selection.
	/// Dispose the previous request before switching model, search mode, page, language or visit.</summary>
	public static bool TryRequestGarageExactModelChoices( string model, bool parked, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 3 || !AddonMetadata.ValidId( model ) ) return false;
		return new ModelChoicesRequest( token => GameManager.RequestGarageExactModelChoices( model, parked, page, french, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Read up to three owned vehicle IDs with guest access locked, active or parked.
	/// No vehicle is selected or unlocked. Dispose on page, language or visit change.</summary>
	public static bool TryRequestLockedGarageChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 3 ) return false;
		return new ModelChoicesRequest( token => GameManager.RequestLockedGarageChoices( page, french, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Read owned roots for 1–8 passengers. Active vehicles match free passenger seats,
	/// parked vehicles match design capacity. Dispose when changing filters, page, language or visit.
	/// This read never selects a vehicle or reserves seats.</summary>
	public static bool TryRequestGarageSeatChoices( int passengers, bool parked, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 || page is < 1 or > int.MaxValue / 3 ) return false;
		return new ModelChoicesRequest( token => GameManager.RequestGarageSeatChoices( passengers, parked, page, french, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Read up to three owned active vehicle roots with live issued passes, including
	/// suspended passes. IDs alone convey no driving rights. Dispose on page, language or visit change.</summary>
	public static bool TryRequestIssuedPassChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestIssuedPage( page, french, GameManager.RequestIssuedPassChoices, receive, out request );

	/// <summary>Read up to three owned parked vehicle IDs with live issued passes.
	/// Dispose on page, language or visit change. Selecting an ID does not revoke a pass.</summary>
	public static bool TryRequestParkedIssuedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestIssuedPage( page, french, GameManager.RequestParkedIssuedChoices, receive, out request );

	/// <summary>Read up to three owned vehicle root IDs with suspended, unexpired issued passes.
	/// No pass is revoked. Dispose on filter, page, language or visit change.</summary>
	public static bool TryRequestSuspendedIssuedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestIssuedPage( page, french, GameManager.RequestSuspendedIssuedChoices, receive, out request );

	/// <summary>Read up to three active or parked vehicle IDs with an unexpired timed pass
	/// issued this visit. Dispose on scope, page, language or visit change.</summary>
	public static bool TryRequestTimedIssuedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestIssuedPage( page, french, GameManager.RequestTimedIssuedChoices, receive, out request );

	/// <summary>Read up to three active or parked vehicle IDs with a session-only pass
	/// issued this visit. Dispose on scope, page, language or visit change.</summary>
	public static bool TryRequestSessionIssuedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestIssuedPage( page, french, GameManager.RequestSessionIssuedChoices, receive, out request );

	private static bool RequestIssuedPage( int page, bool french, Action<int, bool, Guid> send,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 3 ) return false;
		return new ModelChoicesRequest( token => send( page, french, token ), receive ).TrySend( out request );
	}

	/// <summary>Read the next expiring issued pass as one owned vehicle root ID or an empty list.
	/// No pass is revoked. Dispose on visit or language change, even if no reply arrives.</summary>
	public static bool TryRequestNextIssuedPassChoice( bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new ModelChoicesRequest( token => GameManager.RequestNextIssuedPassChoice( french, token ),
			receive, singleton: true ).TrySend( out request );
	}

	/// <summary>Count active and parked vehicles, in that order, matching a full English or
	/// French title. Two zeroes mean no match. Only the latest count request can deliver.
	/// Dispose on title edits, language changes or leaving the view.</summary>
	public static bool TryRequestGarageLabelCounts( string text, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !VehicleActions.ValidGarageLabel( text ) || !DrnFocus.Has ) return false;
		return new LabelCountsRequest( text, row => receive( row.Active, row.Parked ) ).TrySend( out request );
	}

	private sealed class LabelCountsRequest( string text, Action<(int Active, int Parked)> receive )
		: InventoryActions.InventoryLookup<(int, int)>( receive )
	{
		private static LabelCountsRequest pending;
		private readonly Func<bool> current = CaptureGarageVisit();
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.GarageLabelCountsReply += Reply;
			GameManager.ReadGarageLabelCounts( text, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.GarageLabelCountsReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int active, int parked )
		{
			if ( !Matches( token ) ) return;
			if ( active < 0 || parked < 0 || !DrnFocus.Has || !current() || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (active, parked) );
		}
	}

	/// <summary>Read up to three owned vehicle roots matching a full English or French label.
	/// The original label is sent unchanged. No vehicle is selected or opened.
	/// Dispose on label edits, page changes, language changes or leaving the menu.</summary>
	public static bool TryRequestGarageLabelChoices( string label, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestLabelPage( label, page, french, GameManager.RequestGarageLabelChoices, receive, out request );

	/// <summary>Read up to three locked owned vehicle IDs matching the exact English or French
	/// label. Dispose on edits, scope, page, language or visit change. No lock is changed.</summary>
	public static bool TryRequestLockedGarageLabelChoices( string label, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestLabelPage( label, page, french, GameManager.RequestLockedGarageLabelChoices, receive, out request );

	private static bool RequestLabelPage( string label, int page, bool french, Action<string, int, bool, Guid> send,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 3 || !VehicleActions.ValidGarageLabel( label ) ) return false;
		return new ModelChoicesRequest( token => send( label, page, french, token ), receive ).TrySend( out request );
	}

	/// <summary>Read up to three opaque borrowed-pass return references. Keep them separate
	/// from vehicle root IDs. This request never returns a pass or selects a vehicle.
	/// Dispose on page, language or visit change even if no reply arrives.</summary>
	public static bool TryRequestBorrowedPassChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestBorrowedPage( page, french, GameManager.RequestBorrowedPassChoices, receive, out request );

	/// <summary>Read up to three private return references for session-only borrowed passes.
	/// Timed passes are excluded. Dispose on filter, page, language or visit change.</summary>
	public static bool TryRequestSessionBorrowedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestBorrowedPage( page, french, GameManager.RequestSessionBorrowedChoices, receive, out request );

	/// <summary>Read up to three private return references for suspended borrowed passes.
	/// The host checks suspension and expiry regardless of pass duration. No pass is returned.
	/// Dispose on filter, page, language or visit change.</summary>
	public static bool TryRequestSuspendedBorrowedChoices( int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestBorrowedPage( page, french, GameManager.RequestSuspendedBorrowedChoices, receive, out request );

	private static bool RequestBorrowedPage( int page, bool french, Action<int, bool, Guid> send,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 3 ) return false;
		return new BorrowedPassPageRequest( token => send( page, french, token ), receive ).TrySend( out request );
	}

	/// <summary>Read the next expiring borrowed pass as one opaque return reference or an empty list.
	/// No pass is returned. Dispose on visit or language change, even if no reply arrives.</summary>
	public static bool TryRequestNextBorrowedPassChoice( bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new BorrowedPassPageRequest( token => GameManager.RequestNextBorrowedPassChoice( french, token ),
			receive, singleton: true ).TrySend( out request );
	}

	/// <summary>Request the nearest eligible owned vehicle in the active or parked group.
	/// The result is an exact vehicle ID or an empty string for no match. This snapshot
	/// grants no access. Dispose on view change or close, even if no reply arrives.</summary>
	public static bool TryRequestNearestGarageChoice( bool parked, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestGarageChoice( parked, token ), receive )
			.TrySend( out request );
	}

	/// <summary>Find the nearest active vehicle with an unlocked driver seat eligible
	/// for sharing at the time of the check. Returns the exact vehicle ID or empty.
	/// Dispose on visit change. No pass is granted or seat reserved.</summary>
	public static bool TryRequestNearestUnlockedGarageChoice( Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new NearestGarageRequest( GameManager.RequestNearestUnlockedGarageChoice, receive ).TrySend( out request );
	}

	/// <summary>Find the nearest shareable active vehicle with at least the requested
	/// number of free passenger seats (1–8). Empty means no match. Dispose on filter
	/// or visit change. This grants no pass and reserves no seats.</summary>
	public static bool TryRequestNearestUnlockedSeatChoice( int passengers, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestUnlockedSeatChoice( passengers, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Find the nearest eligible vehicle of this exact model in the specified group.
	/// An empty string means no match. Dispose when the model, group or visit changes.</summary>
	public static bool TryRequestNearestGarageModelChoice( string modelId, bool parked, Action<string> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !AddonMetadata.ValidId( modelId ) ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestGarageModelChoice( modelId, parked, token ), receive )
			.TrySend( out request );
	}

	/// <summary>Find the nearest owned vehicle matching a full English or French title among
	/// active vehicles (false) or parked vehicles (true). An empty ID means no match.
	/// Dispose when the title, scope, language or visit changes.</summary>
	public static bool TryRequestNearestGarageLabelChoice( string text, bool parked, Action<string> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !VehicleActions.ValidGarageLabel( text ) ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestGarageLabelChoice( text, parked, token ), receive )
			.TrySend( out request );
	}

	/// <summary>Find the nearest eligible active vehicle with the requested minimum of free passenger seats (1–8).
	/// Empty means no match. No seats are reserved. Dispose on filter or visit change.</summary>
	public static bool TryRequestNearestSeatChoice( int passengers, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestSeatChoice( passengers, token ), receive )
			.TrySend( out request );
	}

	/// <summary>Find the nearest eligible active vehicle of this exact model with at least
	/// 1–8 free passenger seats. Empty means no match. Dispose when either filter changes.</summary>
	public static bool TryRequestNearestModelSeatChoice( string modelId, int passengers, Action<string> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 || !AddonMetadata.ValidId( modelId ) ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestModelSeatChoice( modelId, passengers, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Find the nearest eligible active vehicle matching a full English or French title
	/// with at least the requested 1–8 free passenger seats. Empty means no match.
	/// Dispose on title, passenger count, language or visit change. No seats are reserved.</summary>
	public static bool TryRequestNearestGarageLabelSeats( string text, int passengers, Action<string> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 || !VehicleActions.ValidGarageLabel( text ) ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestGarageLabelSeats( text, passengers, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Find the nearest parked vehicle matching a full English or French title
	/// with capacity for the requested 1–8 passengers. Empty means no match.
	/// Dispose on title, passenger count, language or visit change. No vehicle is retrieved.</summary>
	public static bool TryRequestNearestParkedLabelSeats( string text, int passengers, Action<string> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 || !VehicleActions.ValidGarageLabel( text ) ) return false;
		return new NearestGarageRequest( token => GameManager.RequestNearestParkedLabelSeats( text, passengers, token ),
			receive ).TrySend( out request );
	}

	private sealed class NearestGarageRequest( Action<Guid> send, Action<string> receive )
		: GaragePageRequest( ids => receive( ids.Count == 0 ? "" : ids[0] ), true )
	{
		protected override void Send( Guid token )
		{
			GameManager.NearestGarageChoiceReply += ReceiveNearest;
			send( token );
		}

		private void ReceiveNearest( Guid token, string id ) => GarageReply( token, id, "", "" );

		protected override void Unsubscribe() => GameManager.NearestGarageChoiceReply -= ReceiveNearest;
	}

	// Keep the shared receipt and staff ID parser independent of garage turnover.
	private abstract class GaragePageRequest( Action<IReadOnlyList<string>> receive, bool singleton )
		: ExactIdPageRequest( receive )
	{
		private readonly object revision = GameManager.LocalGarageRevision;

		protected void GarageReply( Guid token, string first, string second, string third )
		{
			if ( !ReferenceEquals( revision, GameManager.LocalGarageRevision ) )
			{
				if ( Matches( token ) ) Dispose();
				return;
			}
			if ( singleton && (second != "" || third != "") ) return;
			Reply( token, first, second, third );
		}
	}

	/// <summary>Read the nearest eligible borrowed pass as a private return reference,
	/// or an empty string for no match. Use only with borrowed-pass controls. This
	/// neither returns the pass nor reserves a seat. Dispose on leaving the view.</summary>
	public static bool TryRequestNearestBorrowedPassChoice( Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new NearestBorrowedRequest( GameManager.RequestNearestBorrowedPassChoice, receive ).TrySend( out request );
	}

	/// <summary>Read the nearest eligible borrowed pass with the requested minimum of
	/// free passenger seats (1–8). Returns a private return reference or an empty string.
	/// No seats are reserved. Dispose on filter or visit change.</summary>
	public static bool TryRequestNearestBorrowedSeatChoice( int passengers, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 ) return false;
		return new NearestBorrowedRequest( token => GameManager.RequestNearestBorrowedSeatChoice( passengers, token ),
			receive ).TrySend( out request );
	}

	/// <summary>Read the nearest borrowed pass with room for 1–8 passengers and either
	/// session duration or at least 60 seconds left. Returns a private return reference
	/// or an empty string. No seats are reserved. Dispose on filter or visit change.</summary>
	public static bool TryRequestNearestBorrowedMinuteChoice( int passengers, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || passengers is < 1 or > 8 ) return false;
		return new NearestBorrowedRequest( token => GameManager.RequestNearestBorrowedMinuteChoice( passengers, token ),
			receive ).TrySend( out request );
	}

	private sealed class NearestBorrowedRequest( Action<Guid> send, Action<string> receive )
		: GaragePageRequest( references => receive( references.Count == 0 ? "" : references[0] ), true )
	{
		protected override void Send( Guid token )
		{
			GameManager.NearestBorrowedPassChoiceReply += ReceiveReference;
			send( token );
		}

		private void ReceiveReference( Guid token, string reference ) => GarageReply( token, reference, "", "" );

		protected override void Unsubscribe() => GameManager.NearestBorrowedPassChoiceReply -= ReceiveReference;
	}

	private sealed class BorrowedPassPageRequest( Action<Guid> send, Action<IReadOnlyList<string>> receive, bool singleton = false )
		: GaragePageRequest( receive, singleton )
	{
		protected override void Send( Guid token )
		{
			GameManager.BorrowedPassChoicesReply += GarageReply;
			send( token );
		}

		protected override void Unsubscribe() => GameManager.BorrowedPassChoicesReply -= GarageReply;
	}

	private sealed class ModelChoicesRequest( Action<Guid> send, Action<IReadOnlyList<string>> receive, bool singleton = false )
		: GaragePageRequest( receive, singleton )
	{
		protected override void Send( Guid token )
		{
			GameManager.GarageModelChoicesReply += GarageReply;
			send( token );
		}

		protected override void Unsubscribe() => GameManager.GarageModelChoicesReply -= GarageReply;
	}
}
#endif
