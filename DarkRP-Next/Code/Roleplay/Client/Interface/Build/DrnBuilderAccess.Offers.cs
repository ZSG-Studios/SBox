namespace DarkRPNext.Client;

public partial class DrnBuilderAccess
{
#if !SERVER
	partial void ListenForOffers( bool listen )
	{
		GameManager.BuilderOffered -= OnOffer;
		if ( listen ) GameManager.BuilderOffered += OnOffer;
	}

	private void OnOffer( BuilderOfferReply offer )
	{
		if ( offer is null ) return;
		TakeOffer( offer.Code, offer.Account, offer.Action, offer.ShareSeconds );
	}
#endif
}
