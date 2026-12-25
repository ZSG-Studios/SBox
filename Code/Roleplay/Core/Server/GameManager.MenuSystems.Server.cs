using DarkRPNext;

// The dedicated host's answer to RequestMenuSystems (GameManager.MenuSystems.cs): a system is off when its own policy says
// so. Only the caller gets the answer, and each caller at most once a second.
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, double> menuSystemsNext = new();

	private void MenuSystemsOnHost( Connection caller )
	{
		if ( caller is null || !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return;
		var now = RealTime.NowDouble;
		if ( menuSystemsNext.TryGetValue( caller.Id, out var next ) && now < next ) return;
		// Entries older than their second say nothing; drop them so departed connections don't pile up.
		if ( menuSystemsNext.Count >= 256 ) menuSystemsNext.Clear();
		menuSystemsNext[caller.Id] = now + 1.0;
		// Load the policies if nothing has yet; a failure leaves their defaults (on).
		EnsureBusinesses();
		EnsureParties();
		var off = 0;
		if ( !businessConfig.Current.Enabled ) off |= MenuSystemBit( "business" );
		if ( !ServicesSettings.Enabled ) off |= MenuSystemBit( "services" );
		if ( !partyConfig.Current.Enabled ) off |= MenuSystemBit( "party" );
		using ( Rpc.FilterInclude( caller ) )
			ReceiveMenuSystems( caller.Id, off );
	}
}
