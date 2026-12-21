using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DarkRPNext.Client;

/// <summary>
/// Status U4-05: buying more than one unit (Server APIs 885992c). Every review gets <c>ShopQuantityReply</c> just before
/// <c>ShopReviewReply</c>: the quantity the quote buys, the most this player can buy now (1 hides the stepper: weapons,
/// gear and other single-unit items) and the total. Changing the quantity cancels the open quote and asks again with
/// <c>RequestShopReviewQuantity</c>; Confirm pays the quoted total. A partial buy ("Bought 2 of 3 …") says so.
/// Kept apart from the page's main file, which the offline Client suite compiles on its own.
/// </summary>
public partial class DrnShopPage
{
	private string quantityProduct;
	private int quantity = 1;
	private int quantityMax = 1;
	private long quantityTotal;
	private Guid quantityCode;
	private int boughtQuantity = 1;
#if !SERVER
	private bool quantitySubscribed;
#endif

	private static readonly Regex PartialBuy = new( @"^Bought (\d+) of (\d+)", RegexOptions.CultureInvariant );

	/// <summary>The stepper shows only once the host said this item stacks.</summary>
	private bool ShowsStepper( Product item ) => quantityProduct == item.Id && quantityMax > 1;

	private int QuantityFor( Product item ) => quantityProduct == item.Id ? quantity : 1;

	private string ConfirmText( Review quote ) =>
		quote.Units > 1
			? $"Confirm {quote.Units} for {DrnFormat.Money( quote.Total )}"
			: $"Confirm {DrnFormat.Money( quote.Cost )}";

	private string QuantityLabel => $"{quantity} of {quantityMax}";

	private void StepQuantity( Product item, int delta )
	{
		if ( !Bound || !ReferenceEquals( SelectedProduct, item ) || quantityProduct != item.Id || waiting || bought != null ) return;
		var next = Math.Clamp( quantity + delta, 1, quantityMax );
		if ( next == quantity ) return;
		quantity = next;
		// The open quote was for the old quantity: drop it and ask again.
		CancelReview();
		RequestReview( item );
	}

	partial void ResetQuantity()
	{
		quantityProduct = null;
		quantity = quantityMax = 1;
		quantityTotal = 0;
		quantityCode = Guid.Empty;
	}

	partial void SendReview( Product product, Guid request, ref bool sent )
	{
		SubscribeQuantity();
		if ( quantityProduct != product.Id )
		{
			quantityProduct = product.Id;
			quantity = 1;
			quantityMax = 1;
			quantityTotal = product.Cost;
		}
		// The editor's single-item endpoint does not send capacity. Ask for it even for one unit.
		quantityCode = Guid.Empty;
#if !SERVER
		GameManager.RequestShopReviewQuantity( product.Id, quantity, request );
		sent = true;
#endif
	}

	private void ReceiveQuantity( Guid request, Guid code, int amount, int max, long total )
	{
		if ( !Bound || !waiting || request != pendingRequest || quantityProduct != selectedId ) return;
		quantityCode = code;
		quantityMax = Math.Max( 1, max );
		quantity = Math.Clamp( amount, 1, quantityMax );
		quantityTotal = Math.Max( 0, total );
	}

	partial void ReadUnits( Guid code, int cost, ref int units )
	{
		units = quantityCode != Guid.Empty && quantityCode == code && quantityTotal == (long)cost * quantity
			? quantity : 0;
	}

	partial void NoteConfirm( int units ) => boughtQuantity = units;

	partial void DescribeBought( string name, string message, ref string text )
	{
		var match = PartialBuy.Match( message ?? "" );
		if ( match.Success && int.TryParse( match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var got )
			&& int.TryParse( match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var asked ) )
			text = $"Bought {got} of {asked} × {name}. The rest was refused.";
		else if ( boughtQuantity > 1 ) text = $"Bought {boughtQuantity} × {name}.";
		ResetQuantity();
	}

	partial void HashQuantity( ref HashCode hash )
	{
		hash.Add( quantityProduct );
		hash.Add( quantity );
		hash.Add( quantityMax );
		hash.Add( quantityTotal );
	}

	private void SubscribeQuantity()
	{
#if !SERVER
		if ( quantitySubscribed ) return;
		quantitySubscribed = true;
		GameManager.ShopQuantityReply += ReceiveQuantity;
#endif
	}

	partial void UnsubscribeQuantity()
	{
#if !SERVER
		if ( !quantitySubscribed ) return;
		quantitySubscribed = false;
		GameManager.ShopQuantityReply -= ReceiveQuantity;
#endif
	}
}
