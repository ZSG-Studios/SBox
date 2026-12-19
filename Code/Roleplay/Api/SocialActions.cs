#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Api;

/// <summary>Explicit social requests for the local player.</summary>
public static partial class SocialActions
{
	/// <summary>Ask the host to roll one six-sided die for a social interaction.</summary>
	public static void RequestDieRoll() => GameManager.RoleplayCommand( "roll" );

	/// <summary>Request the host's private gesture list without performing a gesture.</summary>
	public static void RequestAvailableGestures() => GameManager.RoleplayCommand( "gestures" );

	/// <summary>Read the localized nearby gesture sentence, falling back to English.
	/// Unsupported IDs return null. This does not query host availability.</summary>
	public static string GetGesturePhrase( string id )
	{
		if ( CivilianGestures.GetPhraseKey( id ) is not { } key ) return null;
		var phrase = Game.Language?.GetPhrase( key );
		return string.IsNullOrWhiteSpace( phrase ) || phrase == key
			? $"Someone nearby {CivilianGestures.GetFallback( id )}."
			: phrase;
	}

	/// <summary>True means the exact gesture ID passed local validation and the command was attempted.</summary>
	public static bool TryRequestGesture( string id )
	{
		if ( !CivilianGestures.IsSupported( id ) ) return false;
		GameManager.RoleplayCommand( "gesture " + id );
		return true;
	}

	/// <summary>Request a private identity check for the nearby player in view.</summary>
	public static void RequestNearbyIdentity() => GameManager.RoleplayCommand( "who" );

	/// <summary>Request the local player's current session name in a private reply.</summary>
	public static void RequestMyCharacterName() => GameManager.RoleplayCommand( "name" );

	/// <summary>Ask whether nearby players can see the caller's character name through rp who this session.</summary>
	public static void RequestNameVisibility() => GameManager.RoleplayCommand( "namevisibility" );

	/// <summary>Privately read this session's mode ("default", "hide" or "show"), effective
	/// hidden flag and identification range. "unavailable" returns false and zero.
	/// True indicates local dispatch only. Dispose on language change, replacement or view exit.</summary>
	public static bool TryRequestIdentifyPreference( Action<string, bool, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || Connection.Local is not { } local || local.SteamId.Value <= 0 )
			return false;
		return new IdentifyPreferenceRequest( local.SteamId.Value, row => receive( row.Mode, row.Hidden, row.Range ) )
			.TrySend( out request );
	}

	private sealed class IdentifyPreferenceRequest( long account, Action<(string Mode, bool Hidden, int Range)> callback )
		: InventoryActions.InventoryLookup<(string, bool, int)>( callback )
	{
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.IdentifyPreferenceReply += Reply;
			GameManager.ReadIdentifyPreference( token );
		}

		protected override void Unsubscribe() => GameManager.IdentifyPreferenceReply -= Reply;

		private void Reply( Guid token, string mode, bool hidden, int range )
		{
			if ( !Matches( token ) ) return;
			bool inRange = range is > 0 and <= 320;
			bool valid = mode switch
			{
				"default" => inRange,
				"hide" => inRange && hidden,
				"show" => inRange && !hidden,
				"unavailable" => !hidden && range == 0,
				_ => false
			};
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account
				|| Game.Language?.SelectedCode != language || !valid )
			{
				Dispose();
				return;
			}
			Complete( (mode, hidden, range) );
		}
	}

	/// <summary>Request that rp who hide or show the caller's character name for this session.</summary>
	public static void SetNameHidden( bool hidden ) =>
		GameManager.RoleplayCommand( hidden ? "namevisibility hide" : "namevisibility show" );

	/// <summary>Ask the host to clear this session's hide/show override for nearby name checks.
	/// Once cleared, visibility follows the server default, including later policy changes.</summary>
	public static void UseDefaultNameVisibility() => GameManager.RoleplayCommand( "namevisibility default" );

	/// <summary>Explicitly ask the host to clear only the caller's session name.
	/// Clearing does not bypass the host's rename cooldown.</summary>
	public static void RequestClearCharacterName() => GameManager.RoleplayCommand( "clearname" );

	/// <summary>Request a private review of the current session name without clearing it.
	/// The callback receives an opaque version or Guid.Empty when unavailable. True means
	/// local dispatch only. Dispose on replacement or view exit, even without a reply.
	/// Discard any returned version when canceling review or leaving the session.</summary>
	public static bool TryRequestNameClearReview( Action<Guid> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new NameClearReviewRequest( GameManager.ReadNameClearReview, receive ).TryRead( out request );
	}

	/// <summary>Review only the literal name on the private card. An empty version means unavailable.
	/// Dispose on replacement or exit. Confirm a fresh version only on a separate player click.</summary>
	public static bool TryRequestDisplayedNameClearReview( string expected, Action<Guid> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CivilianNames.IsValidLabel( expected ) ) return false;
		return new NameClearReviewRequest( token => GameManager.ReadDisplayedNameClearReview( expected, token ),
			receive ).TryRead( out request );
	}

	private sealed class NameClearReviewRequest( Action<Guid> read, Action<Guid> callback )
		: NameRead<Guid>( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.NameClearReviewReply += Reply;
			read( token );
		}

		protected override void Unsubscribe() => GameManager.NameClearReviewReply -= Reply;

		private void Reply( Guid token, Guid version )
		{
			if ( CurrentReply( token ) ) Complete( version );
		}
	}

	/// <summary>Explicitly cancel the matching review without clearing the name or changing
	/// the cooldown. True means only that a nonempty version was supplied.</summary>
	public static bool TryAbandonNameClear( Guid version )
	{
		if ( version == Guid.Empty ) return false;
		GameManager.AbandonNameClear( version );
		return true;
	}

	/// <summary>Call only on explicit confirmation of the reviewed version. True means
	/// the version was nonempty. The host rechecks the current name, policy and cooldown.</summary>
	public static bool TryConfirmNameClear( Guid version, bool french )
	{
		if ( version == Guid.Empty ) return false;
		GameManager.ConfirmNameClear( version, french );
		return true;
	}

	/// <summary>Privately check an exact draft without submitting or reserving it. True means
	/// local dispatch only. "unavailable" and "reserved" return -1 for the wait. "words", "unchanged",
	/// "taken", "available" and "invalid" return remaining seconds.
	/// Dispose on draft change or view exit even without a reply.</summary>
	public static bool TryRequestNameDraft( string draft, Action<string, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CivilianNames.IsValidLabel( draft ) ) return false;
		return new NameDraftRequest( draft, row => receive( row.Status, row.WaitSeconds ) ).TryRead( out request );
	}

	private abstract class NameRead<T>( Action<T> callback ) : InventoryActions.InventoryLookup<T>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		private bool Current => DrnFocus.Has && Connection.Local?.SteamId.Value == account
			&& Game.Language?.SelectedCode == language;

		internal bool TryRead( out IDisposable request )
		{
			request = null;
			return Current && TrySend( out request );
		}

		protected bool CurrentReply( Guid token )
		{
			if ( !Matches( token ) ) return false;
			if ( Current ) return true;
			Dispose();
			return false;
		}
	}

	private sealed class NameDraftRequest( string draft, Action<(string Status, int WaitSeconds)> callback )
		: NameRead<(string, int)>( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.NameDraftReply += Reply;
			GameManager.ReadNameDraft( draft, token );
			draft = null;
		}

		protected override void Unsubscribe() => GameManager.NameDraftReply -= Reply;

		private void Reply( Guid token, string status, int waitSeconds )
		{
			if ( !CurrentReply( token ) ) return;
			bool valid = status switch
			{
				"unavailable" or "reserved" => waitSeconds == -1,
				"words" or "unchanged" or "taken" or "available" or "invalid" => waitSeconds >= 0,
				_ => false
			};
			if ( !valid )
			{
				Dispose();
				return;
			}
			Complete( (status, waitSeconds) );
		}
	}

	/// <summary>Attempt an exact name request after local validation.
	/// The host decides availability, uniqueness and cooldown.</summary>
	public static bool TryRequestCharacterName( string name )
	{
		if ( !CivilianNames.IsValidLabel( name ) ) return false;
		GameManager.RoleplayCommand( "name " + name );
		return true;
	}

	/// <summary>Ask the host for a private tip quote for the nearby player in view.
	/// This request never confirms a payment.</summary>
	public static void RequestNearbyTip() => GameManager.RoleplayCommand( "tip" );
}
#endif
