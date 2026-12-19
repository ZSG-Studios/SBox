#if !SERVER
using System.Linq;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Api;

/// <summary>Explicit player actions for local guide pages and city announcements.</summary>
public static class CityGuide
{
	/// <summary>Request the city bulletin once without opening or switching guide pages.</summary>
	public static void RequestBulletin() => RequestBulletin( false );

	/// <summary>Request French when selected, otherwise use the default bulletin request.</summary>
	public static void RequestBulletin( bool french ) =>
		GameManager.RoleplayCommand( french ? "bulletin fr" : "bulletin" );

	/// <summary>Request the bulletin in English or French. True means local dispatch only.</summary>
	public static bool TryRequestBulletin( bool french = false )
	{
		if ( !CanRequestCityInfo() ) return false;
		RequestBulletin( french );
		return true;
	}

	private static bool CanRequestCityInfo() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local
		&& local.Id != System.Guid.Empty && CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	private static bool TryDispatchEventRequest( System.Action<bool> send, bool french )
	{
		if ( !CanRequestCityInfo() ) return false;
		send( french );
		return true;
	}

	/// <summary>Request the current city event once in English or French.</summary>
	public static void RequestCityEvent( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "event fr" : "event" );

	/// <summary>Check the current event. True means local dispatch only.</summary>
	public static bool TryRequestCityEvent( bool french = false ) =>
		TryDispatchEventRequest( RequestCityEvent, french );

	/// <summary>Request the meeting place once without changing attendance.</summary>
	public static void RequestEventVenue( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "eventvenue fr" : "eventvenue" );

	/// <summary>Check the meeting place. True means local dispatch only.</summary>
	public static bool TryRequestEventVenue( bool french = false ) =>
		TryDispatchEventRequest( RequestEventVenue, french );

	/// <summary>Request attendance status without joining or leaving the event.</summary>
	public static void RequestEventAttendance() => RequestEventAttendance( false );

	public static void RequestEventAttendance( bool french ) =>
		GameManager.RoleplayCommand( french ? "eventstatus fr" : "eventstatus" );

	/// <summary>Check attendance without changing it. True means local dispatch only.</summary>
	public static bool TryRequestEventAttendance( bool french = false ) =>
		TryDispatchEventRequest( RequestEventAttendance, french );

	/// <summary>Ask the host to join the current city event.</summary>
	public static void JoinCityEvent() => JoinCityEvent( false );

	public static void JoinCityEvent( bool french ) =>
		GameManager.RoleplayCommand( french ? "eventjoin fr" : "eventjoin" );

	/// <summary>Explicitly ask to join the current event. True means local dispatch only.</summary>
	public static bool TryJoinCityEvent( bool french = false ) =>
		TryDispatchEventRequest( JoinCityEvent, french );

	/// <summary>Explicitly request a place on the current event's waiting list.</summary>
	public static void RequestEventWaitlist() => RequestEventWaitlist( false );

	public static void RequestEventWaitlist( bool french ) =>
		GameManager.RoleplayCommand( french ? "eventwait fr" : "eventwait" );

	/// <summary>Explicitly request a place on the waiting list. True means local dispatch only.
	/// Wait for the host to confirm your place.</summary>
	public static bool TryRequestEventWaitlist( bool french = false ) =>
		TryDispatchEventRequest( RequestEventWaitlist, french );

	/// <summary>Ask the host to leave the current city event.</summary>
	public static void LeaveCityEvent() => LeaveCityEvent( false );

	public static void LeaveCityEvent( bool french ) =>
		GameManager.RoleplayCommand( french ? "eventleave fr" : "eventleave" );

	/// <summary>Explicitly ask to leave the current event. True means local dispatch only.</summary>
	public static bool TryLeaveCityEvent( bool french = false ) =>
		TryDispatchEventRequest( LeaveCityEvent, french );

	/// <summary>Check your volunteer status or draw result without changing participation.
	/// True means local dispatch only. The host accepts no language argument for this read.</summary>
	public static bool TryRequestVolunteerStatus()
	{
		if ( !CanRequestCityInfo() ) return false;
		GameManager.RoleplayCommand( "volunteerstatus" );
		return true;
	}

	/// <summary>Open the menu on City › Notices when idle. Sends no host request.</summary>
	public static void OpenNotices()
	{
		if ( CanOpen() ) DrnCityPage.OpenNotices();
	}

	/// <summary>Ask the host to read the nearby board under the player's aim, independent of local browsing.</summary>
	public static void RequestNearbyNotice() => GameManager.ReadNoticeboard();

	/// <summary>Request the noticeboard under the player's aim. True means local dispatch only.</summary>
	public static bool TryRequestNearbyNotice()
	{
		if ( !CanRequestCityInfo() ) return false;
		RequestNearbyNotice();
		return true;
	}

	/// <summary>Open the menu on Help (M › Help) when idle. Requests nothing and sends no chat.</summary>
	public static void OpenChatHelp() => OpenPage( "help" );

	/// <summary>Open the menu on Help when idle. Sends no chat.</summary>
	public static void OpenWhisperHelp() => OpenPage( "help" );

	/// <summary>Open the menu on Help when idle. Does not query or change aside consent.</summary>
	public static void OpenAsideHelp() => OpenPage( "help" );

	/// <summary>Open the menu on Help when idle. Sends no message.</summary>
	public static void OpenTeamChatHelp() => OpenPage( "help" );

	/// <summary>Open the menu on Messages (postcards are letters now) when idle. Does not opt in, read or send a letter.</summary>
	public static void OpenPostcards() => OpenPage( "messages" );

	/// <summary>Open the menu on Messages when idle. Does not query the host.</summary>
	public static void OpenPostcardStatus() => OpenPage( "messages" );

	/// <summary>Open the menu on Messages when idle. Never supplies a recipient or sends a letter.</summary>
	public static void OpenPostcardComposer() => OpenPage( "messages" );

	/// <summary>Open the menu on Jobs when idle without requesting or changing a job.</summary>
	public static void OpenJobs() => OpenPage( "jobs" );

	/// <summary>Open the menu on Help when idle. Does not acknowledge activity.</summary>
	public static void OpenActivityHelp() => OpenPage( "help" );

	/// <summary>Open the menu on Property when idle without inspecting a door or changing access.</summary>
	public static void OpenProperty() => OpenPage( "property" );

	/// <summary>Open the menu on City (elections and polls) when idle. Requests no ballot and submits no vote.</summary>
	public static void OpenVoting() => OpenPage( "city" );

	/// <summary>Open the menu on City, which lists the laws in force, when idle.</summary>
	public static void OpenLaws() => OpenPage( "city" );

	/// <summary>Open the menu on Shop when idle without requesting a quote.</summary>
	public static void OpenShop() => OpenPage( "shop" );

	/// <summary>Open the menu on Payments with another player's exact SteamID64 selected for local review.
	/// True means the page began opening. Does not check the recipient or request a payment.</summary>
	public static bool TryOpenPaymentRecipient( string id )
	{
		if ( !PropertyActions.IsIndividualAccount( id ) || !CanOpen() || Game.IsOnMenu || !Networking.IsActive
			|| Connection.Local is not { } local
			|| local.SteamId.Value.ToString( System.Globalization.CultureInfo.InvariantCulture ) == id ) return false;

		DrnPaymentsPage.PrefillRecipient( long.Parse( id, System.Globalization.CultureInfo.InvariantCulture ) );
		if ( OpenPage( "payments" ) ) return true;
		DrnPaymentsPage.PrefillRecipient( 0 );
		return false;
	}

	/// <summary>Open the menu on Shop with this exact product selected once the catalogue loads. True means the ID and idle
	/// checks passed. Availability and any quote still require a separate request.</summary>
	public static bool TryOpenShopProduct( string id )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanOpen() ) return false;
		DrnShopPage.PrefillProduct( id );
		if ( OpenPage( "shop" ) ) return true;
		DrnShopPage.PrefillProduct( null );
		return false;
	}

	/// <summary>Open the menu on Inventory when idle.</summary>
	public static void OpenInventory() => OpenPage( "inventory" );

	/// <summary>Open the menu on Inventory for a numbered collection (1-12) without requesting its checklist.
	/// True means the index and idle checks passed. The host may have fewer goals.</summary>
	public static bool TryOpenCollection( int index )
	{
		if ( index is < 1 or > 12 || !CanOpen() ) return false;
		return OpenPage( "inventory" );
	}

	/// <summary>Open the menu on Inventory for a numbered collection (1-12) without fetching hints or tracking it.
	/// True means the index and idle checks passed. It says nothing about availability.</summary>
	public static bool TryOpenCollectionSources( int index )
	{
		if ( index is < 1 or > 12 || !CanOpen() ) return false;
		return OpenPage( "inventory" );
	}

	/// <summary>Open the menu on Inventory when idle without using an item.</summary>
	public static void OpenNeeds() => OpenPage( "inventory" );

	/// <summary>Open the menu on Inventory when idle without selecting food.</summary>
	public static void OpenFoodPicker() => OpenPage( "inventory" );

	/// <summary>Open the menu on Inventory when idle without starting rest.</summary>
	public static void OpenRest() => OpenPage( "inventory" );

	/// <summary>Open the menu on Inventory when idle without starting rest.</summary>
	public static void OpenRestBenefitHelp() => OpenPage( "inventory" );

	/// <summary>Open the menu on Inventory when idle. Requests no treatment.</summary>
	public static void OpenClinicHelp() => OpenPage( "inventory" );

	/// <summary>Open the menu on Inventory when idle. Requests no directory or treatment.</summary>
	public static void OpenClinicDirectory() => OpenPage( "inventory" );

	/// <summary>Request one private four-item page without opening the guide.
	/// True means local dispatch only. The host may return an empty page.</summary>
	public static bool TryRequestInventoryPage( int page )
	{
		if ( page is < 1 or > int.MaxValue / 4 || !InventoryActions.CanReadInventory() ) return false;
		GameManager.BrowseInventory( page );
		return true;
	}

	/// <summary>Request one unfiltered inventory page in English or French.
	/// True means local dispatch only. Wait for the private host reply.</summary>
	public static bool TryRequestInventoryPage( int page, bool french )
	{
		if ( page is < 1 or > int.MaxValue / 4 || !InventoryActions.CanReadInventory() ) return false;
		GameManager.BrowseLocalizedInventory( page, french );
		return true;
	}

	/// <summary>Open the menu on Jobs (courier status lives there) when idle without requesting a route.</summary>
	public static void OpenCourier() => OpenPage( "jobs" );

	/// <summary>Open the menu on City (directory and map) when idle. The city greeter NPC calls this. False when it can't open now.</summary>
	public static bool TryOpenCity() => OpenPage( "city" );

	/// <summary>Open the city menu on any rail page by id (Rp.Ui.TryOpenPage). False for an unknown id or when it can't open now.</summary>
	public static bool TryOpenPage( string id ) => id is { Length: > 0 and <= 32 } && OpenPage( id );

	// Every guide entry opens a page of the M menu (DrnMenu.PageIds rail ids), never an old guide topic body.
	private static bool OpenPage( string id ) => CanOpen() && DrnMenu.TryOpenPage( id );

	// Both entry points switch overlays. Preserve the current visit and any unsent draft.
	private static bool CanOpen()
	{
		var scene = Game.ActiveScene;
		return !Application.IsDedicatedServer && DrnFocus.Has && scene.IsValid()
			&& !scene.IsDestroyed && !scene.IsEditor && InputFocus.Current is not TextEntry && InputFocus.Next is not TextEntry
			&& !scene.GetAllComponents<CityOverlay>().Any() && !CityOverlay.ReportOpen( scene )
			&& !PrivateReplies.CoversQuote( scene );
	}
}
#endif
