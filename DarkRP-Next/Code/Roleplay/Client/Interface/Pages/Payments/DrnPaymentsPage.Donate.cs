using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Status P-23: the Payments page's Donate view. Pick the city or a business you know of (your own, and businesses with
/// open positions from <c>RequestBusinessOpenings</c>), then <see cref="DrnDonateCard"/> sends Banking's donation. A gift
/// to a player is the Send view's Cash tab (give cash). Dev session: the dev bank accepts "city" and the business "dev".
/// </summary>
public partial class DrnPaymentsPage
{
	private sealed record DonateTarget( string Id, string Name, string Detail );

	private bool showDonate;

	// Only this tab pairs cards; the others are one column, so they can run to the bottom of the menu.
	partial void TickColumns() => SetClass( "pay-single", !showDonate );

	private string donateTarget = "city";
	private readonly List<DonateTarget> donateKnown = new();
	private Guid donateOpeningsRequest;
#if !SERVER
	private bool donateSubscribed;
#endif

	private IReadOnlyList<DonateTarget> DonateTargets
	{
		get
		{
			var list = new List<DonateTarget> { new( "city", "The city", "City treasury: funds public services" ) };
#if !SERVER
			foreach ( var mine in GameManager.LocalBusinesses )
				if ( list.All( t => t.Id != mine.Id ) ) list.Add( new( mine.Id, mine.Name, "Your business" ) );
#endif
			foreach ( var known in donateKnown )
				if ( list.All( t => t.Id != known.Id ) ) list.Add( known );
#if !SERVER
			if ( DrnDevSession.Active && list.All( t => t.Id != "dev" ) ) list.Add( new( "dev", "Dev business", "Editor dev session" ) );
#endif
			return list;
		}
	}

	private DonateTarget ChosenDonateTarget => DonateTargets.FirstOrDefault( t => t.Id == donateTarget ) ?? DonateTargets[0];

	private string DonateTargetName => ChosenDonateTarget.Id == "city" ? "the city" : ChosenDonateTarget.Name;

	private void OpenDonate()
	{
		SubscribeDonate();
		donateOpeningsRequest = Guid.NewGuid();
#if !SERVER
		GameManager.RequestBusinessOpenings( donateOpeningsRequest );
#endif
	}

	private void ReceiveDonateOpenings( Guid request, IReadOnlyList<DrnBusinessOpeningRow> rows )
	{
		if ( request != donateOpeningsRequest ) return;
		donateOpeningsRequest = Guid.Empty;
		donateKnown.Clear();
		foreach ( var row in rows ?? Array.Empty<DrnBusinessOpeningRow>() )
			if ( !string.IsNullOrEmpty( row.BusinessId ) && donateKnown.All( k => k.Id != row.BusinessId ) )
				donateKnown.Add( new( row.BusinessId, row.BusinessName, "Business in the city" ) );
	}

	partial void UnsubscribeDonate()
	{
#if !SERVER
		if ( !donateSubscribed ) return;
		donateSubscribed = false;
		GameManager.BusinessOpeningsReply -= ReceiveDonateOpenings;
#endif
	}

	private void SubscribeDonate()
	{
#if !SERVER
		if ( donateSubscribed ) return;
		donateSubscribed = true;
		GameManager.BusinessOpeningsReply += ReceiveDonateOpenings;
#endif
	}

	partial void HashDonate( ref HashCode hash )
	{
		hash.Add( showDonate );
		hash.Add( donateTarget );
		hash.Add( donateKnown.Count );
	}
}
