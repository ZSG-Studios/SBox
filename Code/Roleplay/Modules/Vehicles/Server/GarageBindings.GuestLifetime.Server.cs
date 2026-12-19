namespace DarkRPNext;

internal sealed partial class GarageBindings : Global.IConnectionEvents
{
	private bool disposingGarage;

	void Global.IConnectionEvents.OnPlayerLeft( PlayerData data )
	{
		if ( disposingGarage ) return;
		var leaving = data.Network.Owner;
		if ( leaving is not null )
		{
			foreach ( var issued in new[] { false, true } )
			{
				var key = (leaving.Id, issued);
				if ( bulkGuestReviews.TryGetValue( key, out var bulk ) && ReferenceEquals( bulk.Caller, leaving ) )
					bulkGuestReviews.Remove( key );
			}
		}
		if ( leaving is not null && incomingPreferences.TryGetValue( leaving.Id, out var choice )
			&& ReferenceEquals( choice.Guest, leaving ) ) incomingPreferences.Remove( leaving.Id );
		foreach ( var (id, history) in grantHistory.ToArray() )
			if ( ReferenceEquals( leaving, history.Owner ) || !history.Owner.IsActive ) grantHistory.Remove( id );
		foreach ( var (id, review) in guestReviews.ToArray() )
		{
			var reviewed = review.Pass;
			if ( ReferenceEquals( leaving, reviewed.Owner ) || ReferenceEquals( leaving, reviewed.Guest )
				|| !reviewed.Owner.IsActive || !reviewed.Guest.IsActive ) guestReviews.Remove( id );
		}
		foreach ( var (id, grant) in grantReviews.ToArray() )
			if ( ReferenceEquals( leaving, grant.Access.Owner ) || ReferenceEquals( leaving, grant.Guest )
				|| !grant.Access.Owner.IsActive || !grant.Guest.IsActive ) grantReviews.Remove( id );
		foreach ( var (id, review) in lockReviews.ToArray() )
			if ( ReferenceEquals( leaving, review.Owner ) || !review.Owner.IsActive
				|| (review.Pass is { } guestPass && ReferenceEquals( leaving, guestPass.Guest )) ) lockReviews.Remove( id );
		var ended = new List<(FourWheelVehicle Car, Assignment Entry, GuestPass Pass, bool OwnerLeft)>();
		var now = Time.NowDouble;
		foreach ( var (car, entry) in assigned )
		{
			if ( entry.Lock is { } held && (ReferenceEquals( leaving, held.Owner ) || !held.Owner.IsActive) ) entry.Lock = null;
			if ( entry.GuestAt( now ) is not { } pass ) continue;
			var ownerLeft = ReferenceEquals( leaving, pass.Owner );
			if ( ownerLeft || ReferenceEquals( leaving, pass.Guest ) )
				ended.Add( (car, entry, pass, ownerLeft) );
			else if ( pass.Owner.IsActive && pass.Guest.IsActive ) continue;
			entry.Guest = null;
		}

		// Complete all cleanup before any RPC. Prefer revocation if the pair shared in both directions.
		if ( ended.Count == 0 || GameManager.Current is not { } manager ) return;
		var notified = new HashSet<Guid>();
		foreach ( var (car, entry, pass, ownerLeft) in ended.OrderByDescending( item => item.OwnerLeft ) )
		{
			try
			{
				if ( disposingGarage || !initialized || Scene != Game.ActiveScene || !Scene.IsValid() || Scene.IsDestroyed
					|| manager.Scene != Scene || GameManager.Current != manager || Get( Scene ) != this ) return;
				var recipient = ownerLeft ? pass.Guest : pass.Owner;
				var admission = ownerLeft ? pass.GuestSession : pass.OwnerSession;
				var deliveryTime = Time.NowDouble;
				if ( !pass.ActiveAt( deliveryTime ) || entry.PeekGuestAt( deliveryTime ) is not null
					|| !ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) || entry.Account == pass.Account
					|| !PassRootCurrent( car, entry ) || !PassSeatCurrent( car, entry, pass )
					|| entry.DriverSeat is not GarageDriverSeat { OwnerOnly: false }
					|| !manager.GarageDepartureMatches( leaving, ownerLeft ? pass.OwnerSession : pass.GuestSession )
					|| !ReferenceEquals( manager.GarageSession( recipient ), admission ) || !notified.Add( recipient.Id ) ) continue;
				if ( ownerLeft ) manager.NotifyGarageGuestRevoked( recipient, admission );
				else manager.NotifyGaragePassEnded( recipient, admission );
			}
			catch ( Exception ) { Log.Warning( "Garage pass departure notice unavailable." ); }
		}
	}

	public override void Dispose()
	{
		disposingGarage = true;
		incomingPreferences.Clear();
		grantHistory.Clear();
		guestReviews.Clear();
		lockReviews.Clear();
		grantReviews.Clear();
		bulkGuestReviews.Clear();
		foreach ( var entry in assigned.Values )
		{
			entry.Lock = null;
			entry.Guest = null;
		}
		base.Dispose();
	}
}
