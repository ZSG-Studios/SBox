using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Status row U4-07: the player's own receipts for purchases and payments, newest first, as the Receipts view of the
/// Payments page. <c>GameManager.RequestMyReceipts( page, request )</c> answers with <c>MyReceiptsReply</c> (Server APIs
/// 8b504df): 20 rows a page, private to the caller. Busy (asked within a second) retries by itself; Unavailable or no
/// answer shows Retry. Dev session: <c>rp_dev_receipts full|empty|busy|unavailable</c>, and
/// <c>rp_dev_page_state receipts loading|error</c>. Kept out of DrnPaymentsPage.razor.cs, which the offline Client
/// suite compiles on its own: that file only calls the partial hooks below.
/// </summary>
public partial class DrnPaymentsPage
{
	private enum ReceiptsLoad { Idle, Loading, Ready, Failed }

	private const int ReceiptsPageSize = 20;

	private CityOverlay.Audience receiptsOwner;
	private long receiptsAccount;
	private bool receiptsOpen;

	// A tab redraw can precede Tick. Retire the old rows before Razor reads them.
	private bool showReceipts
	{
		get { SyncReceiptOwner(); return receiptsOpen; }
		set => receiptsOpen = value;
	}

	private bool SyncReceiptOwner()
	{
		var local = Connection.Local;
		if ( receiptsOwner?.IsBound == true && receiptsAccount == local.SteamId.Value ) return true;
		if ( receiptsOwner != null )
		{
			receiptsOwner = null;
			receiptsAccount = 0;
			receiptsRequest = Guid.Empty;
			receiptsSince = receiptsRetryAt = 0;
			receiptsPage = 0;
			receiptsMore = false;
			receipts.Clear();
			receiptsState = ReceiptsLoad.Idle;
		}
		if ( local == null || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return false;
		receiptsOwner = new( GameManager.Current, local, local.Id );
		receiptsAccount = local.SteamId.Value;
		return true;
	}
	private ReceiptsLoad receiptsState = ReceiptsLoad.Idle;
	private readonly List<DrnReceipt> receipts = new();
	private int receiptsPage;
	private bool receiptsMore;
	private Guid receiptsRequest;
	private double receiptsSince;
	private double receiptsRetryAt;
#if !SERVER
	private bool receiptsSubscribed;
#endif
	private int receiptsDevRevision = DrnDevPageState.Revision;

	private static readonly IReadOnlyList<DrnTabs.Tab> ViewTabs = new List<DrnTabs.Tab>
	{
		new( "send", "Send", "send" ),
		new( "donate", "Donate", "volunteer_activism" ),
		new( "receipts", "Receipts", "receipt_long" ),
	};

	private string ViewId => showReceipts ? "receipts" : showDonate ? "donate" : "send";

	private void ChooseView( string id )
	{
		if ( id == ViewId ) return;
		showReceipts = id == "receipts";
		showDonate = id == "donate";
		if ( showReceipts ) LoadReceipts( 0 );
		if ( showDonate ) OpenDonate();
	}

	private void LoadReceipts( int page )
	{
		if ( !SyncReceiptOwner() ) return;
		if ( receiptsState == ReceiptsLoad.Idle ) page = 0;
		SubscribeReceipts();
		receiptsPage = Math.Clamp( page, 0, 24 );
		receiptsRequest = Guid.NewGuid();
		receiptsSince = RealTime.NowDouble;
		receiptsRetryAt = 0;
		receiptsState = ReceiptsLoad.Loading;
#if !SERVER
		switch ( DrnDevPageState.For( "receipts" ) )
		{
			case DrnDevPageState.Forced.Loading: return;
			case DrnDevPageState.Forced.Error: receiptsState = ReceiptsLoad.Failed; return;
		}
		GameManager.RequestMyReceipts( receiptsPage, receiptsRequest );
#endif
	}

	private void RetryReceipts() => LoadReceipts( receiptsPage );

	private void TurnReceipts( int offset ) => LoadReceipts( offset / ReceiptsPageSize );

	private void ReceiveReceipts( Guid request, DrnReceiptsStatus status, int page, bool more, IReadOnlyList<DrnReceipt> rows )
	{
		if ( !SyncReceiptOwner() || receiptsState != ReceiptsLoad.Loading || request == Guid.Empty
			|| request != receiptsRequest || page != receiptsPage || RealTime.NowDouble - receiptsSince > ReplySeconds ) return;
		switch ( status )
		{
			case DrnReceiptsStatus.Ok:
				receiptsRequest = Guid.Empty;
				receipts.Clear();
				if ( rows != null ) receipts.AddRange( rows );
				receiptsPage = page;
				receiptsMore = more;
				receiptsState = ReceiptsLoad.Ready;
				break;
			case DrnReceiptsStatus.Busy:
				receiptsRequest = Guid.Empty;
				// Asked within the host's one-second interval: ask again shortly, still loading.
				receiptsRetryAt = RealTime.NowDouble + 1.1;
				break;
			default:
				receiptsRequest = Guid.Empty;
				receiptsState = ReceiptsLoad.Failed;
				break;
		}
	}

	// ------------------------------------------------------------------ text

	private static string ReceiptIcon( DrnReceipt row ) => row.Kind switch
	{
		DrnReceiptKind.Purchase or DrnReceiptKind.StorePurchase => "shopping_bag",
		DrnReceiptKind.Service => "medical_services",
		DrnReceiptKind.Property => "home",
		DrnReceiptKind.PaymentSent => "north_east",
		DrnReceiptKind.PaymentReceived => "south_west",
		DrnReceiptKind.CashGiven or DrnReceiptKind.CashReceived => "volunteer_activism",
		DrnReceiptKind.BusinessPayment => "storefront",
		DrnReceiptKind.BusinessIncome => "work",
		_ => "receipt",
	};

	private static string ReceiptTitle( DrnReceipt row ) => row.Kind switch
	{
		DrnReceiptKind.Purchase or DrnReceiptKind.StorePurchase when !string.IsNullOrWhiteSpace( row.Item ) => row.Item,
		DrnReceiptKind.Purchase => "Shop purchase",
		DrnReceiptKind.StorePurchase => "Store purchase",
		DrnReceiptKind.Service => "Service",
		DrnReceiptKind.Property => "Property",
		DrnReceiptKind.PaymentSent => "Payment sent",
		DrnReceiptKind.PaymentReceived => "Payment received",
		DrnReceiptKind.CashGiven => "Cash given",
		DrnReceiptKind.CashReceived => "Cash received",
		DrnReceiptKind.BusinessPayment => "Paid a business",
		DrnReceiptKind.BusinessIncome => "From a business",
		_ => "Receipt",
	};

	private static string ReceiptDetail( DrnReceipt row )
	{
		var parts = new List<string>();
		if ( !string.IsNullOrWhiteSpace( row.Other ) ) parts.Add( row.Other );
		if ( row.CashDelta != 0 && row.BankDelta != 0 )
			parts.Add( $"Cash {DrnFormat.MoneyChange( row.CashDelta )} · Bank {DrnFormat.MoneyChange( row.BankDelta )}" );
		else if ( row.CashDelta != 0 ) parts.Add( "Cash" );
		else if ( row.BankDelta != 0 ) parts.Add( "Bank" );
		if ( row.UnixSeconds > 0 )
			parts.Add( DateTimeOffset.FromUnixTimeSeconds( row.UnixSeconds ).ToLocalTime().ToString( "d MMM, HH:mm", CultureInfo.InvariantCulture ) );
		parts.Add( $"#{row.Sequence.ToString( CultureInfo.InvariantCulture )}" );
		return string.Join( " · ", parts );
	}

	private static long ReceiptTotal( DrnReceipt row ) => row.CashDelta + row.BankDelta;

	private static DrnBadge.Tone ReceiptTone( DrnReceipt row ) =>
		ReceiptTotal( row ) > 0 ? DrnBadge.Tone.Success : DrnBadge.Tone.Neutral;

	// ------------------------------------------------------------------ hooks from DrnPaymentsPage.razor.cs

	partial void TickReceipts( double now )
	{
		if ( !SyncReceiptOwner() ) return;
		if ( receiptsDevRevision != DrnDevPageState.Revision )
		{
			receiptsDevRevision = DrnDevPageState.Revision;
			if ( showReceipts ) LoadReceipts( receiptsPage );
		}
		if ( receiptsOpen && receiptsState == ReceiptsLoad.Idle ) LoadReceipts( 0 );
		if ( receiptsState != ReceiptsLoad.Loading ) return;
		if ( DrnDevPageState.For( "receipts" ) == DrnDevPageState.Forced.Loading ) { receiptsSince = now; return; }
		if ( receiptsRetryAt > 0 && now >= receiptsRetryAt ) { LoadReceipts( receiptsPage ); return; }
		if ( receiptsRetryAt == 0 && now - receiptsSince > ReplySeconds )
		{
			receiptsRequest = Guid.Empty;
			receiptsState = ReceiptsLoad.Failed;
		}
	}

	partial void HashReceipts( ref HashCode hash )
	{
		hash.Add( showReceipts );
		hash.Add( receiptsState );
		hash.Add( receiptsPage );
		hash.Add( receiptsMore );
		foreach ( var r in receipts ) hash.Add( r );
	}

	partial void RefreshReceipts()
	{
		if ( showReceipts ) LoadReceipts( receiptsPage );
	}

	partial void UnsubscribeReceipts()
	{
#if !SERVER
		if ( !receiptsSubscribed ) return;
		receiptsSubscribed = false;
		GameManager.MyReceiptsReply -= ReceiveReceipts;
#endif
	}

	private void SubscribeReceipts()
	{
#if !SERVER
		if ( receiptsSubscribed ) return;
		receiptsSubscribed = true;
		GameManager.MyReceiptsReply += ReceiveReceipts;
#endif
	}
}
