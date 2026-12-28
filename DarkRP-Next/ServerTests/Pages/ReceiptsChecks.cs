// U4-07: private receipts. The real DrnPaymentsPage.Receipts.cs, driven as the page's Tick and buttons drive it.
namespace DarkRPNext.Client;

public partial class DrnPaymentsPage
{
	public static void CheckReceipts( Action<bool, string> check )
	{
		RealTime.NowDouble = 100;
		Connection.Local = new() { SteamId = new( 7 ) };
		var sent = GameManager.ReceiptRequests;
		var page = new DrnPaymentsPage();
		DrnReceipt Row( int n, DrnReceiptKind kind = DrnReceiptKind.PaymentSent, long cash = 0, long bank = -5, string item = "" ) =>
			new( n, kind, item, "", "Alex", cash, bank, 0 );
		void Answer( DrnReceiptsStatus status, bool more = false, params DrnReceipt[] rows ) =>
			GameManager.Reply( sent[^1].Request, status, sent[^1].Page, more, rows );
		void Wait( double seconds ) { RealTime.NowDouble += seconds; page.TickReceipts( RealTime.NowDouble ); }

		page.ChooseView( "receipts" );
		check( sent.Count == 1 && sent[0].Page == 0 && sent[0].Request != Guid.Empty && page.receiptsState == ReceiptsLoad.Loading,
			"opening Receipts asks once for the first page and shows loading" );
		GameManager.Reply( Guid.NewGuid(), DrnReceiptsStatus.Ok, 0, false, new[] { Row( 1 ) } );
		GameManager.Reply( sent[0].Request, DrnReceiptsStatus.Ok, 3, false, new[] { Row( 1 ) } );
		check( page.receipts.Count == 0 && page.receiptsState == ReceiptsLoad.Loading, "an answer for another request or page is ignored" );
		Answer( DrnReceiptsStatus.Ok, true, Row( 2 ), Row( 1 ) );
		check( page.receiptsState == ReceiptsLoad.Ready && page.receiptsMore && page.receipts.Select( r => r.Sequence ).SequenceEqual( new[] { 2, 1 } ),
			"the matching answer fills the page, newest first as sent" );
		GameManager.Reply( sent[0].Request, DrnReceiptsStatus.Ok, 0, false, Array.Empty<DrnReceipt>() );
		check( page.receipts.Count == 2, "a repeated answer changes nothing" );

		page.TurnReceipts( ReceiptsPageSize );
		check( sent[^1].Page == 1 && page.receiptsState == ReceiptsLoad.Loading, "Next asks for the second page" );
		Answer( DrnReceiptsStatus.Busy );
		Wait( 0.5 );
		check( sent.Count == 2 && page.receiptsState == ReceiptsLoad.Loading, "Busy keeps loading and does not ask again at once" );
		Wait( 1 );
		check( sent.Count == 3 && sent[2].Page == 1 && sent[2].Request != sent[1].Request, "Busy asks again by itself with a new request" );
		Answer( DrnReceiptsStatus.Unavailable );
		check( page.receiptsState == ReceiptsLoad.Failed, "Unavailable shows the error state" );
		page.RetryReceipts();
		check( sent.Count == 4 && sent[3].Page == 1 && page.receiptsState == ReceiptsLoad.Loading, "Retry asks for the same page" );
		Wait( ReplySeconds + 0.1 );
		check( page.receiptsState == ReceiptsLoad.Failed, "no answer in time shows the error state" );
		Answer( DrnReceiptsStatus.Ok, false, Row( 9 ) );
		check( page.receiptsState == ReceiptsLoad.Failed && page.receipts.All( r => r.Sequence != 9 ), "an answer after the timeout is ignored" );
		page.TurnReceipts( 9999 * ReceiptsPageSize );
		check( sent[^1].Page == 24, "paging stops at the last page the host serves" );
		Answer( DrnReceiptsStatus.Ok, false, Row( 3 ) );

		// Another session: nothing of the old account's may stay or arrive.
		page.RetryReceipts();
		var old = sent[^1];
		CityOverlay.Session++;
		Connection.Local = new() { SteamId = new( 8 ) };
		GameManager.Reply( old.Request, DrnReceiptsStatus.Ok, old.Page, false, new[] { Row( 4 ) } );
		check( page.receipts.Count == 0 && page.receiptsState == ReceiptsLoad.Idle,
			"a new session clears the old rows and ignores the old answer" );
		page.TickReceipts( RealTime.NowDouble );
		check( page.showReceipts && sent[^1].Page == 0 && sent[^1].Request != old.Request, "the open view then loads the first page for the new session" );
		Answer( DrnReceiptsStatus.Ok );

		DrnDevSession.Active = true;
		var asked = sent.Count;
		DrnDevPageState.Set( "receipts", "error" );
		page.TickReceipts( RealTime.NowDouble );
		check( page.receiptsState == ReceiptsLoad.Failed && sent.Count == asked, "rp_dev_page_state receipts error fails without asking" );
		DrnDevPageState.Set( "receipts", "loading" );
		page.TickReceipts( RealTime.NowDouble );
		Wait( 60 );
		check( page.receiptsState == ReceiptsLoad.Loading && sent.Count == asked, "a forced loading state never times out" );
		DrnDevPageState.Set( "receipts", "off" );
		page.TickReceipts( RealTime.NowDouble );
		check( sent.Count == asked + 1, "ending the force asks the host again" );
		DrnDevSession.Active = false;

		page.UnsubscribeReceipts();
		check( GameManager.ReceiptListeners == 0, "closing the page stops listening" );

		check( ReceiptTitle( Row( 1, DrnReceiptKind.Purchase, item: "Medkit" ) ) == "Medkit"
			&& ReceiptTitle( Row( 1, DrnReceiptKind.Purchase ) ) == "Shop purchase"
			&& ReceiptTitle( Row( 1, (DrnReceiptKind)200 ) ) == "Receipt", "a receipt is titled by its item or kind" );
		var split = ReceiptDetail( Row( 12, cash: -20, bank: -30 ) );
		check( split == "Alex · Cash -$20 · Bank -$30 · #12", "a split payment shows both amounts and the receipt number: " + split );
		check( ReceiptTone( Row( 1, bank: 40 ) ) == DrnBadge.Tone.Success && ReceiptTone( Row( 1, bank: -40 ) ) == DrnBadge.Tone.Neutral,
			"only money received is shown as a gain" );
	}
}
