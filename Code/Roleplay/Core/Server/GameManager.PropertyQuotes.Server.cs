using DarkRPNext;

public sealed partial class GameManager
{
	private sealed record PropertyQuote( Guid Code, PropertyIntent Terms, Profile Buyer,
		PropertyDoorTitle Door, RpSettings Settings, double IssuedAt );

	private sealed partial class Session
	{
		internal PropertyQuote PropertyOffer;
		internal bool CheckingProperty;
	}

	// The temporary capacity check ends before the player sees the price. A quote
	// cannot hold a door, reserve money or guarantee it will still be available.
	private bool TryQuoteProperty( Connection caller, out Guid code, out int price )
	{
		code = default;
		price = 0;
		if ( !ProfileReady( caller ) || sessions[caller.Id] is not { CheckingProperty: false } session ) return false;
		session.PropertyOffer = null;
		session.CheckingProperty = true;
		try
		{
			using var hold = ReserveAimedProperty( caller );
			if ( hold is null || sessions.GetValueOrDefault( caller.Id ) != session ) return false;
			var door = hold.Observation;
			var buyer = Accounts.Get( caller.Id );
			var now = RealTime.NowDouble;
			if ( buyer is null || door.Price is not > 0 || !double.IsFinite( now ) || now < 0
				|| !hold.IsCurrent( caller, door.Target ) ) return false;

			var key = door.Title.Key;
			var terms = new PropertyIntent( Guid.NewGuid(), buyer.Account, key.MapId, key.GroupId,
				door.Title.Revision, door.Price.Value );
			if ( !terms.Valid ) return false;
			code = Guid.NewGuid();
			price = terms.Price;
			session.PropertyOffer = new( code, terms, buyer, door, RpConfig.Current, now );
			return true;
		}
		finally { session.CheckingProperty = false; }
	}

	// Consume matching consent before tracing. A stale code never cancels a newer offer.
	// Caller owns the returned reservation and must dispose it on every path.
	private PropertyTitleLookup.VacancyReservation TakePropertyQuote( Connection caller, Guid code,
		out PropertyIntent terms )
	{
		terms = default;
		if ( code == Guid.Empty || !ProfileReady( caller ) ) return null;
		var session = sessions[caller.Id];
		if ( session.CheckingProperty || session.PropertyOffer is not { } offer || offer.Code != code ) return null;
		session.PropertyOffer = null;
		session.CheckingProperty = true;
		PropertyTitleLookup.VacancyReservation hold = null;
		var accepted = false;
		try
		{
			bool CurrentOffer() => RealTime.NowDouble - offer.IssuedAt is >= 0 and < 30
				&& sessions.GetValueOrDefault( caller.Id ) == session && ProfileReady( caller )
				&& ReferenceEquals( offer.Buyer, Accounts.Get( caller.Id ) )
				&& ReferenceEquals( offer.Settings, RpConfig.Current );

			if ( !CurrentOffer() ) return null;
			hold = ReserveAimedProperty( caller );
			if ( hold is null || !hold.IsCurrent( caller, offer.Door.Target ) || !CurrentOffer() ) return null;
			var current = hold.Observation;
			if ( !ReferenceEquals( current.Title, offer.Door.Title )
				|| !ReferenceEquals( current.Door.Group, offer.Door.Door.Group )
				|| current.Door.DoorKey != offer.Door.Door.DoorKey || current.Price != offer.Terms.Price ) return null;

			terms = offer.Terms;
			accepted = true;
			return hold;
		}
		finally
		{
			session.CheckingProperty = false;
			if ( !accepted ) hold?.Dispose();
		}
	}
}
