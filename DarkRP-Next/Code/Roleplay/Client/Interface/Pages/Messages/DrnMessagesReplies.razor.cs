namespace DarkRPNext.Client;

// The inventory API exists only on the client. These live in a .cs file so the server build leaves the calls out.
public partial class DrnMessagesReplies
{
	private static bool CanCheckCapacity( PrivateReplies.Entry item )
	{
#if !SERVER
		return item.Kind == PrivateReplies.QuoteKind.Purchase && DarkRPNext.Api.InventoryActions.CanReadInventory();
#else
		return false;
#endif
	}

	// The private check buys nothing; the quote's own deadline still applies.
	private void CheckCapacity( PrivateReplies.Entry item )
	{
		if ( !item.Live ) return;
		unavailable = null;
#if !SERVER
		if ( !DarkRPNext.Api.InventoryActions.TryRequestCapacity( DrnMenu.FrenchSelected() ) ) unavailable = item;
#endif
		StateHasChanged();
	}
}
