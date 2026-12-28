#if !SERVER
using System;
using System.Globalization;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

/// <summary>Explicit client requests for the caller's inventory.</summary>
public static partial class InventoryActions
{
	internal static bool CanReadInventory() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local && local.Id != Guid.Empty
		&& CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	/// <summary>Ask for a private capacity read. The host checks capacity again for purchases.
	/// This request reserves no space and does not confirm that a purchase is possible.</summary>
	public static void RequestCapacity( bool french ) =>
		TryRequestCapacity( french );

	/// <summary>Request private inventory capacity while in play. True means local dispatch only.</summary>
	public static bool TryRequestCapacity( bool french )
	{
		if ( !CanReadInventory() ) return false;
		GameManager.ReadInventoryCapacity( french );
		return true;
	}

	/// <summary>Preview how discarding 1–8 units would affect held units and occupied stacks.
	/// True means the client dispatched the preview request. It grants no discard permission
	/// and removes no items. Check the private host reply for the estimate.</summary>
	public static bool TryPreviewDiscardRoom( string id, int quantity, bool french )
	{
		if ( quantity is < 1 or > 8 || !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;
		GameManager.PreviewDiscardRoom( id, quantity, french );
		return true;
	}

	/// <summary>Check available space for one exact product. True means the client dispatched
	/// the request. The private host reply reserves no space and grants no purchase approval.</summary>
	public static bool TryRequestStackRoom( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;
		GameManager.ReadStackRoom( id, french );
		return true;
	}

	/// <summary>Ask whether two distinct held stacks have room to grow together.
	/// True means local dispatch only. The host checks capacity privately and reserves nothing.</summary>
	public static bool TryRequestHeldPairRoom( string first, string second, bool french )
	{
		if ( !ValidHeldPair( first, second ) || !CanReadInventory() ) return false;
		GameManager.ReadHeldPairRoom( first, second, french );
		return true;
	}

	/// <summary>Request private unit and stack totals, including saved items whose products are unavailable.</summary>
	public static void RequestSummary( bool french ) =>
		TryRequestSummary( french );

	/// <summary>Request private unit and stack totals while in play. True means local dispatch only.</summary>
	public static bool TryRequestSummary( bool french )
	{
		if ( !CanReadInventory() ) return false;
		GameManager.BrowseInventorySummary( french );
		return true;
	}

	/// <summary>Check the literal tag syntax only. The host owns tag assignments.</summary>
	public static bool IsValidProtectionTag( string tag )
	{
		if ( tag is not { Length: >= 1 and <= 24 } ) return false;
		foreach ( var c in tag )
			if ( c is not ( (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' ) ) return false;
		return true;
	}

	/// <summary>Request private totals for one exact held tag without changing protection.
	/// True means local dispatch only.</summary>
	public static bool TryRequestHeldTagSummary( string tag, bool french )
	{
		if ( !IsValidProtectionTag( tag ) || !CanReadInventory() ) return false;
		GameManager.ReadHeldTagSummary( tag, french );
		return true;
	}

	/// <summary>Request a private projection of matching held stacks and free protection slots.
	/// True means local dispatch only. This leaves protection unchanged.</summary>
	public static bool TryRequestHeldTagProtection( string tag, bool french )
	{
		if ( !IsValidProtectionTag( tag ) || !CanReadInventory() ) return false;
		GameManager.ReadHeldTagProtection( tag, french );
		return true;
	}

	/// <summary>Ask privately whether deliberate discard is enabled and how many units
	/// one action allows. Reading the rules leaves inventory and protections unchanged.</summary>
	public static void RequestDiscardRules( bool french ) =>
		TryRequestDiscardRules( french );

	/// <summary>Request private discard rules while in play. True means local dispatch only.</summary>
	public static bool TryRequestDiscardRules( bool french )
	{
		if ( !CanReadInventory() ) return false;
		GameManager.ReadDiscardRules( french );
		return true;
	}

	/// <summary>After explicit confirmation, ask to protect all stacks held at processing time
	/// from discard for this session. The host checks the protection limit.</summary>
	public static void ProtectHeldStacks( bool french ) =>
		GameManager.ProtectHeldStacks( french );

	/// <summary>Request session discard protection for all stacks held with this exact tag
	/// when processed. True validates only the tag syntax.</summary>
	public static bool TryProtectHeldTag( string tag, bool french )
	{
		if ( !IsValidProtectionTag( tag ) ) return false;
		GameManager.ProtectHeldTag( tag, french );
		return true;
	}

	/// <summary>Request session discard protection for two distinct held stacks together.
	/// True only validates the IDs. The host rechecks quantities and protection capacity.</summary>
	public static bool TryProtectHeldPair( string first, string second, bool french )
	{
		if ( first == second || !AddonMetadata.ValidId( first ) || !AddonMetadata.ValidId( second ) ) return false;
		GameManager.ProtectHeldPair( first, second, french );
		return true;
	}

	private static bool ValidQuickSet( string first, string second, string third ) =>
		first != second && first != third && second != third
		&& AddonMetadata.ValidId( first ) && AddonMetadata.ValidId( second ) && AddonMetadata.ValidId( third );

	/// <summary>Ask privately for counts and discard protection in the supplied order.
	/// True means local dispatch only. This leaves protection unchanged.</summary>
	public static bool TryRequestQuickSet( string first, string second, string third, bool french )
	{
		if ( !ValidQuickSet( first, second, third ) || !CanReadInventory() ) return false;
		GameManager.ReadQuickSet( first, second, third, french );
		return true;
	}

	/// <summary>Ask for a private estimate to replace one unit of each depleted quick slot.
	/// True means local dispatch only. This creates no quote or purchase.</summary>
	public static bool TryRequestQuickRestock( string first, string second, string third, bool french )
	{
		if ( !ValidQuickSet( first, second, third ) || !CanReadInventory() ) return false;
		GameManager.ReadQuickRestock( first, second, third, french );
		return true;
	}

	/// <summary>Request discard protection for three distinct stacks together this session.
	/// True means the IDs passed local checks. The host verifies holdings and capacity.</summary>
	public static bool TryProtectQuickSet( string first, string second, string third, bool french )
	{
		if ( !ValidQuickSet( first, second, third ) ) return false;
		GameManager.ProtectQuickSet( first, second, third, french );
		return true;
	}

	/// <summary>Request up to three unprotected stacks small enough for one discard.
	/// True means local dispatch only. The request never discards or unlocks anything.</summary>
	public static bool TryRequestReclaimableStacks( int page, bool french )
	{
		if ( page is < 1 or > int.MaxValue / 3 || !CanReadInventory() ) return false;
		GameManager.ReadReclaimableStacks( page, french );
		return true;
	}

	/// <summary>Request up to four held stacks without discard protection, largest first.
	/// True means local dispatch only. This read changes no protections.</summary>
	public static bool TryRequestUnprotectedStacks( int page, bool french )
	{
		if ( !ValidStackPage( page ) || !CanReadInventory() ) return false;
		GameManager.ReadUnprotectedStacks( page, french );
		return true;
	}

	/// <summary>Request four held stacks per private page, sorted by localized label.
	/// The host uses exact IDs for missing labels and ties. True means local dispatch only.</summary>
	public static bool TryRequestByLabel( int page, bool french )
	{
		if ( !ValidStackPage( page ) || !CanReadInventory() ) return false;

		GameManager.ReadInventoryByLabel( page, french );
		return true;
	}

	/// <summary>Search your inventory by localized label or product ID fragment in label order.
	/// Supply a nonblank literal of up to 64 characters without controls. True means local dispatch only.</summary>
	public static bool TrySearchByLabel( string term, int page, bool french )
	{
		if ( !CanSearchByLabel( term, page ) ) return false;
		GameManager.SearchInventoryByLabel( term, page, french );
		return true;
	}

	private static bool CanSearchByLabel( string term, int page )
	{
		if ( !ValidStackPage( page ) || term is not { Length: >= 1 and <= 64 } || string.IsNullOrWhiteSpace( term ) ) return false;
		foreach ( var c in term )
			if ( char.IsControl( c ) ) return false;

		return CanReadInventory();
	}

	/// <summary>Request four owned stacks per private page, largest first.
	/// True means local dispatch only. The host determines whether the page has results.</summary>
	public static bool TryRequestLargestStacks( int page, bool french )
	{
		if ( !ValidStackPage( page ) || !CanReadInventory() ) return false;

		GameManager.BrowseLargestStacks( page, french );
		return true;
	}

	/// <summary>Request up to four held stacks per private page, smallest quantity first,
	/// with ties in ordinal product ID order. True means local dispatch only.</summary>
	public static bool TryRequestSmallestStacks( int page, bool french )
	{
		if ( !ValidStackPage( page ) || !CanReadInventory() ) return false;

		GameManager.ReadSmallestStacks( page, french );
		return true;
	}

	/// <summary>Request up to four positive stacks at or below the inclusive quantity limit.
	/// True means local dispatch only. The host reports current holdings privately.</summary>
	public static bool TryRequestLowStacks( int maximumQuantity, int page, bool french )
	{
		if ( maximumQuantity is < 1 or > 9999 || page is < 1 or > 9999 || !CanReadInventory() ) return false;

		GameManager.ReadLowStacks( maximumQuantity, page, french );
		return true;
	}

	/// <summary>Request a private page of held stacks within inclusive quantity bounds.
	/// Quantities and page numbers range from 1 to 9999. True means local dispatch only.</summary>
	public static bool TryRequestStackRangePage( int minimum, int maximum, int page, bool french )
	{
		if ( !ValidStackRange( minimum, maximum ) || page is < 1 or > 9999 || !CanReadInventory() ) return false;

		GameManager.ReadStackRangePage( minimum, maximum, page, french );
		return true;
	}

	/// <summary>Ask for a private estimate to reach a desired total for one exact held ID.
	/// True means local dispatch only. The host checks holdings and pricing. No order is placed.</summary>
	public static bool TryRequestRestockEstimate( string id, int desiredTotal, bool french )
	{
		if ( desiredTotal is < 1 or > 9999 || !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;

		GameManager.ReadRestockEstimate( id, desiredTotal, french );
		return true;
	}

	/// <summary>Request one private estimate for two desired held totals, first item first.
	/// True means local dispatch only. The host checks availability and reserves nothing.</summary>
	public static bool TryRequestRestockList( string first, int firstTarget, string second, int secondTarget, bool french )
	{
		if ( !ValidRestockPair( first, firstTarget, second, secondTarget ) || !CanReadInventory() ) return false;

		GameManager.ReadRestockList( first, firstTarget, second, secondTarget, french );
		return true;
	}

	private static bool ValidRestockPair( string first, int firstTarget, string second, int secondTarget ) =>
		firstTarget is >= 1 and <= 9999 && secondTarget is >= 1 and <= 9999 && first != second
		&& AddonMetadata.ValidId( first ) && AddonMetadata.ValidId( second );

	/// <summary>Estimate three distinct desired totals in the supplied order. True means
	/// local dispatch only. The private estimate reserves and buys nothing.</summary>
	public static bool TryRequestRestockTrio( string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget, bool french )
	{
		if ( !ValidRestockTrio( first, firstTarget, second, secondTarget, third, thirdTarget )
			|| !CanReadInventory() ) return false;

		GameManager.ReadRestockTrio( first, firstTarget, second, secondTarget, third, thirdTarget, french );
		return true;
	}

	private static bool ValidRestockTrio( string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget ) => firstTarget is >= 1 and <= 9999 && secondTarget is >= 1 and <= 9999
		&& thirdTarget is >= 1 and <= 9999 && ValidQuickSet( first, second, third );

	/// <summary>Request up to three sellers listing both distinct products.
	/// True means local dispatch only. This read never requests a quote.</summary>
	public static bool TryRequestJointSellers( string first, string second, int page, bool french )
	{
		if ( page is < 1 or > 9999 || first == second
			|| !AddonMetadata.ValidId( first ) || !AddonMetadata.ValidId( second ) || !CanReadInventory() ) return false;

		GameManager.ReadJointSellers( first, second, page, french );
		return true;
	}

	/// <summary>Request a private check of two products at one vendor. True means local dispatch only.</summary>
	public static bool TryRequestVendorStockPair( string vendorId, string first, string second, bool french )
	{
		if ( !AddonMetadata.ValidId( vendorId ) || first == second
			|| !AddonMetadata.ValidId( first ) || !AddonMetadata.ValidId( second ) || !CanReadInventory() ) return false;

		GameManager.ReadVendorStockPair( vendorId, first, second, french );
		return true;
	}

	/// <summary>Request saved stacks absent from the approved catalog. True means local
	/// dispatch only. An unavailable catalog leaves listing status unknown.</summary>
	public static bool TryRequestDelistedStacks( int page, bool french )
	{
		if ( !ValidStackPage( page ) || !CanReadInventory() ) return false;

		GameManager.BrowseDelistedStacks( page, french );
		return true;
	}

	private static bool ValidStackPage( int page ) => page is >= 1 and <= int.MaxValue / 4;

	/// <summary>Request private details for one exact product ID. True means local dispatch only.
	/// The host checks current holdings and whether catalog information is available.</summary>
	public static bool TryInspectHeldStack( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;

		GameManager.InspectHeldStack( id, french );
		return true;
	}

	/// <summary>Request private discard protection totals and available slots for this session.
	/// Checking whether all held stacks would fit leaves every protection unchanged.</summary>
	public static void RequestProtectedSummary( bool french ) =>
		TryRequestProtectedSummary( french );

	/// <summary>Request private protection totals while in play. True means local dispatch only.</summary>
	public static bool TryRequestProtectedSummary( bool french )
	{
		if ( !CanReadInventory() ) return false;
		GameManager.ReadProtectedSummary( french );
		return true;
	}

	/// <summary>Ask whether this session protects an exact product ID from discard.
	/// True means local dispatch only. Read the host reply for protection status.</summary>
	public static bool TryRequestDiscardProtection( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;

		GameManager.ReadDiscardProtection( id, french );
		return true;
	}

	/// <summary>Explicitly enable or disable personal discard protection for one exact product ID.
	/// True means local dispatch only. The host decides whether to change protection.</summary>
	public static bool TrySetDiscardProtection( string id, bool enabled, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;

		GameManager.SetDiscardProtection( id, enabled, french );
		return true;
	}

	/// <summary>Ask to remove one discard protection only if the exact item is still absent.
	/// True means local dispatch only. Check the private reply for the host decision.</summary>
	public static bool TryUnprotectDepletedStack( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;

		GameManager.UnprotectDepletedStack( id, french );
		return true;
	}

	/// <summary>Request four protected IDs per private page, including depleted stacks.
	/// Pages 1–16 cover up to 64 protections. True means local dispatch only.</summary>
	public static bool TryRequestProtectedStacks( int page, bool french )
	{
		if ( page is < 1 or > 16 || !CanReadInventory() ) return false;

		GameManager.ReadProtectedStacks( page, french );
		return true;
	}

	/// <summary>Read personal locks on page 1–16 within an inclusive held quantity range
	/// of 0–9999. Zero includes depleted stacks. True means local dispatch only.</summary>
	public static bool TryRequestLockedStockRange( int minimum, int maximum, int page, bool french )
	{
		if ( minimum < 0 || maximum > 9999 || minimum > maximum
			|| page is < 1 or > 16 || !CanReadInventory() ) return false;

		GameManager.ReadLockedStockRange( minimum, maximum, page, french );
		return true;
	}

	/// <summary>Request the caller's quantity for one exact saved product ID.
	/// True means local dispatch only. Only the host knows the holdings.</summary>
	public static bool TryRequestCount( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadInventory() ) return false;

		GameManager.RoleplayCommand( (french ? "itemcountfr " : "itemcount ") + id );
		return true;
	}

	/// <summary>Request up to three numbered goals. True means local dispatch only.</summary>
	public static bool TryRequestGoals( int page, bool french )
	{
		if ( page is < 1 or > 4 || !CanReadInventory() ) return false;

		GameManager.RoleplayCommand( (french ? "goalsfr " : "goals ") + page.ToString( CultureInfo.InvariantCulture ) );
		return true;
	}

	/// <summary>Request one private checklist by its one-based position.
	/// True means local dispatch only. The host determines which collections exist.</summary>
	public static bool TryRequestCollection( int index, bool french ) =>
		RequestGoal( index, french ? "collectionfr " : "collection " );

	/// <summary>Request only the items still needed for one collection. True means local dispatch only.</summary>
	public static bool TryRequestMissingItems( int index, bool french ) =>
		RequestGoal( index, french ? "missingfr " : "missing " );

	private static bool RequestGoal( int index, string prefix )
	{
		if ( index is < 1 or > 12 || !CanReadInventory() ) return false;

		GameManager.RoleplayCommand( prefix + index.ToString( CultureInfo.InvariantCulture ) );
		return true;
	}

	/// <summary>Request one page of owned items matching a single search term.
	/// True means local dispatch only. The host determines the results.</summary>
	public static bool TryFind( string term, int page, bool french )
	{
		if ( page is < 1 or > 9999 || !InventorySearch.IsValidTerm( term ) || !CanReadInventory() ) return false;

		var prefix = french ? "invfindfr " : "invfind ";
		GameManager.RoleplayCommand( prefix + page.ToString( CultureInfo.InvariantCulture ) + " " + term );
		return true;
	}
}
#endif
