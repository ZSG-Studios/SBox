#if SERVER
using DarkRPNext;
using DarkRPNext.Api;

// B-36: courier work is NPC parcels, so a paid parcel counts where the old ground route did: the shift totals, the delivery
// run, the courier challenge and DeliveryCompleted. Only for the built-in Courier job, as before.
public sealed partial class GameManager
{
	partial void HoldingParcel( Connection owner, ref bool holding ) => holding |= parcels.Values.Any( p => p.Courier == owner );

	partial void ReadCourierMoney( Connection courier, ref long money )
	{
		if ( profiles.Get( courier.Id ) is { } profile ) money = (long)profile.Balance + profile.Cash;
	}

	partial void ParcelDelivered( Connection courier, Guid receipt, long moneyBefore, ref bool published )
	{
		if ( !ProfileReady( courier ) || !sessions.TryGetValue( courier.Id, out var session ) || session.CustomJob is not null ) return;
		var profile = profiles.Get( courier.Id );
		if ( profile.Job != JobId.Courier ) return;

		// What reached the courier: their cut, not the whole fee the business takes.
		var money = moneyBefore;
		ReadCourierMoney( courier, ref money );
		var pay = (int)Math.Clamp( money - moneyBefore, 0, int.MaxValue );
		var route = session.Route;
		route.Count( pay );

		// The delivery is paid. Optional progress cannot change that or suppress observers.
		var progress = "";
		try
		{
			var now = Time.NowDouble;
			var attempt = session.Challenge;
			var previous = attempt?.Count ?? 0;
			CountChallengeDelivery( courier, route, now );
			if ( attempt != null && attempt.Count > previous && session.Challenge == attempt )
				AppendChallengeProgress( courier, route, now, ref progress );
		}
		catch ( Exception ) { Log.Warning( "Courier challenge progress unavailable after delivery." ); }
		try { AdvanceParcelRun( courier, session, ref progress ); }
		catch ( Exception ) { Log.Warning( "Courier run progress unavailable after delivery." ); }

		// Activities observes this and counts the delivery, so the caller must not count it too.
		published = true;
		foreach ( var listener in deliveries.Publish( new DeliveryCompleted( profile.Account, receipt, pay ) ) )
			Log.Warning( $"Delivery observer {listener} failed after payment." );
		if ( progress.Length > 0 ) Reply( courier, progress.TrimStart( '\n' ) );
	}

	static partial void ParcelRunRules( int legs, bool french, ref string message ) =>
		message = french ? $"Tournée — {legs} colis à livrer. Aucun bonus." : $"Courier run — deliver {legs} parcels. No bonus.";

	static partial void ParcelRunStatus( int completed, int total, bool french, ref string status )
	{
		var title = french ? $"Tournée {completed}/{total}" : $"Courier run {completed}/{total}";
		status = completed == total ? title + (french ? " — Terminée." : " — Complete.")
			: title + (french ? " — Livrez le colis suivant." : " — Deliver your next parcel.");
	}
}
#endif
