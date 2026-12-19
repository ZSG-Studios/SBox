using System;
using Sandbox;

namespace DarkRPNext.Client;

// Buy and sell for the door in front of the player. The host quotes, holds nothing, and checks the aim, the
// money and the title again on confirm; this side only shows the offer and the outcome.
public partial class DrnPropertyPage
{
	private enum Deal { Buy, Sell }
	private enum DealStep { None, Asking, Offer, Confirming }

	private const float DealReplyTimeout = 6f;
	private const float OfferLifetime = 30f;

	private Deal deal;
	private DealStep dealStep;
	private PropertyDoorInteraction dealDoor;
	private Guid dealToken, dealCode;
	private int dealAmount;
	private string dealTitle;
	private string dealNote;
	private RealTimeSince sinceDeal;
	private int dealRevision;
#if !SERVER
	private bool dealSubscribed;
#endif

	private bool Dealing => dealStep != DealStep.None;

	private bool CanBuy => facing?.Row?.Ownership == PropertyDoorOwnership.ForSale && !Dealing;

	private bool CanSell => facing?.Row is { Mine: true } && !Dealing;

	private string BuyText() => facing?.Row is { Price: > 0 } row ? $"Buy · {DrnFormat.Money( row.Price )}" : "Buy";

	private string OfferText() => deal == Deal.Buy
		? $"Buy {dealTitle} for {DrnFormat.Money( dealAmount )}?"
		: dealAmount > 0 ? $"Sell {dealTitle}? You get {DrnFormat.Money( dealAmount )} back." : $"Sell {dealTitle}? You get nothing back.";

	private void StartDeal( Deal kind )
	{
		var door = facing?.Door;
		if ( !door.IsValid() || door != AimedDoor( Game.ActiveScene ) ) { DealNote( "Look at the door again, then retry." ); return; }
		deal = kind;
		dealDoor = door;
		dealStep = DealStep.Asking;
		dealToken = Guid.NewGuid();
		dealCode = Guid.Empty;
		dealNote = null;
		lockNote = null;
		sinceDeal = 0;
		SubscribeDeals( true );
		if ( kind == Deal.Buy ) SendQuote( dealToken ); else SendRelease( dealToken );
		DealChanged();
	}

	private void ConfirmDeal()
	{
		if ( dealStep != DealStep.Offer || dealCode == Guid.Empty ) return;
		if ( dealDoor != AimedDoor( Game.ActiveScene ) ) { EndDeal( "Look at the same door to finish." ); return; }
		dealStep = DealStep.Confirming;
		sinceDeal = 0;
		if ( deal == Deal.Buy ) SendPurchase( dealCode ); else SendReleaseConfirm( dealCode );
		DealChanged();
	}

	private void CancelDeal() => EndDeal( null );

	private void EndDeal( string note )
	{
		dealStep = DealStep.None;
		dealToken = dealCode = Guid.Empty;
		dealDoor = null;
		dealNote = note;
		DealChanged();
	}

	private void DealNote( string note )
	{
		dealNote = note;
		DealChanged();
	}

	/// <summary>Called from Tick: timeouts, offer expiry, and dropping the offer when the player looks away.</summary>
	private void TickDeal( PropertyDoorInteraction aimed )
	{
		if ( dealStep is DealStep.Asking or DealStep.Confirming && sinceDeal > DealReplyTimeout )
			EndDeal( "The server didn't answer." );
		else if ( dealStep == DealStep.Offer && sinceDeal > OfferLifetime )
			EndDeal( "That offer ended." );
		else if ( dealStep == DealStep.Offer && aimed != dealDoor )
			EndDeal( null );
		if ( aimed == null && dealNote != null && !Dealing ) { dealNote = null; DealChanged(); }
	}

	private void ReceiveQuote( Guid token, Guid code, int amount, string title, PropertyMarketReason reason ) =>
		ReceiveOffer( Deal.Buy, token, code, amount, title, reason );

	private void ReceiveReleaseQuote( Guid token, Guid code, int amount, string title, PropertyMarketReason reason ) =>
		ReceiveOffer( Deal.Sell, token, code, amount, title, reason );

	private void ReceiveOffer( Deal kind, Guid token, Guid code, int amount, string title, PropertyMarketReason reason )
	{
		if ( dealStep != DealStep.Asking || deal != kind || token != dealToken ) return;
		if ( reason != PropertyMarketReason.None || code == Guid.Empty ) { EndDeal( ReasonText( reason ) ); return; }
		dealCode = code;
		dealAmount = Math.Max( 0, amount );
		dealTitle = string.IsNullOrWhiteSpace( title ) ? facing?.Name ?? "this property" : title;
		dealStep = DealStep.Offer;
		sinceDeal = 0;
		DealChanged();
	}

	private void ReceivePurchase( Guid code, bool completed, PropertyMarketReason reason )
	{
		if ( dealStep != DealStep.Confirming || deal != Deal.Buy || code != dealCode ) return;
		EndDeal( completed
			? reason == PropertyMarketReason.Pending ? "Payment is going through. The keys follow shortly." : $"You bought {dealTitle}."
			: ReasonText( reason ) );
	}

	private void ReceiveRelease( Guid code, bool completed, int refund, PropertyMarketReason reason )
	{
		if ( dealStep != DealStep.Confirming || deal != Deal.Sell || code != dealCode ) return;
		EndDeal( !completed ? ReasonText( reason )
			: reason == PropertyMarketReason.Pending ? $"Sold {dealTitle}. Your refund arrives shortly."
			: refund > 0 ? $"Sold {dealTitle}. {DrnFormat.Money( refund )} refunded." : $"Sold {dealTitle}." );
	}

	private static string ReasonText( PropertyMarketReason reason ) => reason switch
	{
		PropertyMarketReason.NotForSale => "This property isn't for sale.",
		PropertyMarketReason.Owned => "Someone already owns it.",
		PropertyMarketReason.NoPrice => "It has no price yet.",
		PropertyMarketReason.Funds => "You can't afford it.",
		PropertyMarketReason.Unavailable => "Property sales are paused. Try again soon.",
		PropertyMarketReason.Disabled => "Property is turned off on this server.",
		PropertyMarketReason.Stale => "That offer ended. Try again.",
		PropertyMarketReason.Pending => "Still settling. Try again shortly.",
		PropertyMarketReason.NotOwner => "You don't own this property.",
		PropertyMarketReason.Limit => "You already own as many properties as you're allowed.",
		_ => "That didn't go through.",
	};

	private void DealChanged()
	{
		dealRevision++;
		StateHasChanged();
	}

	public override void OnDeleted()
	{
		base.OnDeleted();
		SubscribeDeals( false );
		SubscribeAccess( false );
	}

	// The market replies exist only in client builds; the server build keeps the members so the markup compiles.
#if SERVER
	private void SubscribeDeals( bool on ) { }
	private static void SendQuote( Guid token ) { }
	private static void SendRelease( Guid token ) { }
	private static void SendPurchase( Guid code ) { }
	private static void SendReleaseConfirm( Guid code ) { }
#else
	private void SubscribeDeals( bool on )
	{
		if ( on == dealSubscribed ) return;
		dealSubscribed = on;
		if ( on )
		{
			GameManager.PropertyQuoteReply += ReceiveQuote;
			GameManager.PropertyPurchaseResult += ReceivePurchase;
			GameManager.PropertyReleaseReply += ReceiveReleaseQuote;
			GameManager.PropertyReleaseResult += ReceiveRelease;
		}
		else
		{
			GameManager.PropertyQuoteReply -= ReceiveQuote;
			GameManager.PropertyPurchaseResult -= ReceivePurchase;
			GameManager.PropertyReleaseReply -= ReceiveReleaseQuote;
			GameManager.PropertyReleaseResult -= ReceiveRelease;
		}
	}

	private static void SendQuote( Guid token ) => GameManager.RequestPropertyQuote( token );
	private static void SendRelease( Guid token ) => GameManager.RequestPropertyRelease( token );
	private static void SendPurchase( Guid code ) => GameManager.ConfirmPropertyPurchase( code );
	private static void SendReleaseConfirm( Guid code ) => GameManager.ConfirmPropertyRelease( code );
#endif
}
