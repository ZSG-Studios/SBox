#if !SERVER
using System;

namespace DarkRPNext.Api;

/// <summary>Explicit client requests for the local player's needs.</summary>
public static class NeedsActions
{
	/// <summary>Request a private status reply without previewing or consuming an item.</summary>
	public static void RequestStatus() => RequestStatus( false );

	/// <summary>Request a private needs update in English or French without requesting food.</summary>
	public static void RequestStatus( bool french ) =>
		GameManager.RoleplayCommand( french ? "needs fr" : "needs" );

	/// <summary>Request the caller's low-fullness reminder status without changing it.</summary>
	public static void RequestReminderStatus() => RequestReminderStatus( false );

	/// <summary>Read the current preference in English or French without opting in.</summary>
	public static void RequestReminderStatus( bool french ) =>
		GameManager.RoleplayCommand( french ? "remindstatus fr" : "remindstatus" );

	/// <summary>Request a session preference change. Wait for the host reply before updating the display.</summary>
	public static void SetReminder( bool enabled ) => SetReminder( enabled, false );

	/// <summary>Request an explicit opt-in or opt-out with an English or French reply.</summary>
	public static void SetReminder( bool enabled, bool french )
	{
		var command = enabled ? "remindon" : "remindoff";
		GameManager.RoleplayCommand( french ? command + " fr" : command );
	}

	/// <summary>Ask the host for a held food suggestion without selecting, previewing or consuming an item.</summary>
	public static void RequestFoodSuggestion() => RequestFoodSuggestion( false );

	/// <summary>Request a private food suggestion in English or French without changing the selection.</summary>
	public static void RequestFoodSuggestion( bool french ) =>
		GameManager.RoleplayCommand( french ? "foodsuggest fr" : "foodsuggest" );

	/// <summary>Read a suggested held product and estimated fullness gain. Empty ID and zero
	/// mean no suggestion. Dispose on visit or selection change even if no response arrives.
	/// This snapshot neither reserves the item nor creates an offer.</summary>
	public static bool TryRequestSuggestedMeal( bool french, Action<string, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new MealRequest( french, meal => receive( meal.Id, meal.Gain ) ).TrySend( out request );
	}

	private sealed class MealRequest( bool french, Action<(string Id, int Gain)> callback )
		: InventoryActions.InventoryLookup<(string, int)>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.SuggestedMealReply += Reply;
			GameManager.RequestSuggestedMeal( french, token );
		}

		protected override void Unsubscribe() => GameManager.SuggestedMealReply -= Reply;

		private void Reply( Guid token, string id, int gain )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| !(id == "" && gain == 0 || AddonMetadata.ValidId( id ) && gain is >= 1 and <= 100) )
			{
				Dispose();
				return;
			}
			Complete( (id, gain) );
		}
	}

	/// <summary>Ask for an approved product's base fullness value before purchase.
	/// True means the exact ID passed local validation. No held item is required.</summary>
	public static bool TryRequestFoodInfo( string productId ) => TryRequestFoodInfo( productId, false );

	/// <summary>Ask for the base food value in English or French. True means the ID passed local checks.</summary>
	public static bool TryRequestFoodInfo( string productId, bool french )
	{
		if ( !AddonMetadata.ValidId( productId ) ) return false;
		GameManager.RoleplayCommand( (french ? "foodinfofr " : "foodinfo ") + productId );
		return true;
	}

	/// <summary>Compare two distinct held foods in the supplied order. True means local dispatch only.
	/// The host checks holdings and approvals without previewing or using either food.</summary>
	public static bool TryCompareHeldFood( string first, string second, bool french )
	{
		if ( first == second || !AddonMetadata.ValidId( first ) || !AddonMetadata.ValidId( second )
			|| !InventoryActions.CanReadInventory() ) return false;
		GameManager.CompareHeldFood( first, second, french );
		return true;
	}

	/// <summary>Request a preview only. True means local validation passed.
	/// A processed preview retires any pending meal offer without creating a new one.</summary>
	public static bool TryRequestFoodPreview( string productId )
	{
		const string prefix = "food ";
		if ( !AddonMetadata.ValidId( productId ) || prefix.Length + productId.Length > 103 ) return false;

		GameManager.RoleplayCommand( prefix + productId );
		return true;
	}
}
#endif
