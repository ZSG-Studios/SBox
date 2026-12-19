namespace DarkRPNext.Client;

/// <summary>
/// Status P-23: a Donate button on the store counter, the business's public face. An owned store's business id is its
/// site id; a city store (no owner) gives to the city. <see cref="DrnDonateCard"/> sends Banking's donation.
/// </summary>
public partial class DrnStoreScreen
{
	private bool donateOpen;

	private (string Id, string Name) DonateTo
	{
		get
		{
			if ( Snapshot.Mode == DrnStoreMode.City ) return ("city", "the city");
#if !SERVER
			var site = DrnStoreSite.Find( Game.ActiveScene, Snapshot.Site );
			if ( site.IsValid() && !string.IsNullOrEmpty( site.SiteId ) ) return (site.SiteId, Snapshot.Title);
#endif
			return ("city", "the city");
		}
	}

	private void ToggleDonate() => donateOpen = !donateOpen;
}
