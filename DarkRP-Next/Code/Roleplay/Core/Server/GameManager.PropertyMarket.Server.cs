#if SERVER
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DarkRPNext;

// Property purchase and release (option C with a host checkpoint; Docs/Architecture.md, "Property purchase and release").
// Purchase: quote, then one profile debit row keyed by the quote's transaction ID, then one title acquisition row
// carrying that same ID. Release: one title row carrying a release ID, then a credit whose receipt is that ID.
// Startup (and after any uncertain write) refunds each debit that has no title and credits each unpaid release,
// exactly once, before purchases reopen. The older multi-journal engine (GameManager.PropertyPurchase.Server.cs)
// stays unused; see the note there.
public sealed partial class GameManager
{
	private const double PropertyOfferSeconds = 30;

	private sealed record PropertyReleaseOffer( Guid Code, PropertySnapshot Title, GameObject Target, int Refund,
		RpSettings Settings, double IssuedAt );

	private sealed partial class Session
	{
		internal PropertyReleaseOffer ReleaseOffer;
	}

	private readonly PropertyCheckpoint propertyCheckpoint = new LocalPropertyCheckpoint();
	private PropertyJournal marketJournal;
	private bool marketVerified;
	private bool marketMismatch;
	private bool marketRepaired;
	private double nextMarketRetry;

	/// <summary>Deterministic, so a retried refund always finds its earlier receipt.</summary>
	internal static Guid PropertyRefundReceipt( Guid transactionId ) =>
		new( SHA256.HashData( Encoding.UTF8.GetBytes( "drn.property.refund:" + transactionId.ToString( "N" ) ) ).AsSpan( 0, 16 ) );

	/// <summary>Host, once a second: check the checkpoint and settle interrupted purchases before any player asks.</summary>
	internal void TickPropertyMarket()
	{
		if ( (marketVerified && marketRepaired) || marketMismatch || !(RealTime.NowDouble >= nextMarketRetry) ) return;
		if ( PropertyMarketDisabled() is null && OpenPropertyMarket() is null && !marketMismatch )
			nextMarketRetry = Math.Max( nextMarketRetry, RealTime.NowDouble + 5 );
	}

	private PropertyMarketReason? PropertyMarketDisabled()
	{
		if ( !RpConfig.EnsureLoaded() || RpConfig.Current is not { } settings ) return PropertyMarketReason.Unavailable;
		return settings.Enabled( "Property" ) && settings.Enabled( "Characters" ) && settings.Enabled( "Economy" )
			&& settings.MaxProperties > 0 ? null : PropertyMarketReason.Disabled;
	}

	/// <summary>The title journal once it matches the checkpoint and every interrupted purchase or release is settled.</summary>
	private PropertyJournal OpenPropertyMarket()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || startingProperty ) return null;
		var lookup = PropertyTitleLookup.Get( Scene );
		var journal = lookup?.RecoveryJournal;
		if ( journal is null ) return null;
		if ( !ReferenceEquals( journal, marketJournal ) )
		{
			if ( marketJournal is not null ) marketJournal.Appended -= WritePropertyCheckpoint;
			marketJournal = journal;
			journal.Appended += WritePropertyCheckpoint;
			marketVerified = marketMismatch = marketRepaired = false;
		}

		var now = RealTime.NowDouble;
		if ( journal.Tip is not { } tip )
		{
			// An uncertain title write closes the journal until a full replay.
			if ( !(now >= nextMarketRetry) ) return null;
			nextMarketRetry = now + 5;
			if ( !lookup.TryRecover() || journal.Tip is not { } recovered ) return null;
			tip = recovered;
			marketVerified = marketRepaired = false;
		}
		if ( marketMismatch ) return null;
		if ( !marketVerified && !VerifyPropertyCheckpoint( journal, tip ) ) return null;
		ConvertUnitTitles( journal );
		if ( !marketRepaired && !RepairPropertyMarket( journal, now ) ) return null;
		return journal;
	}

	private bool VerifyPropertyCheckpoint( PropertyJournal journal, (long Sequence, byte[] Tip) tip )
	{
		try
		{
			var latest = propertyCheckpoint.Latest();
			if ( latest is null )
			{
				propertyCheckpoint.Write( tip.Sequence, tip.Tip, false );
				Log.Info( $"Property checkpoint started at title row {tip.Sequence}." );
			}
			else if ( !journal.Extends( latest.Sequence, latest.Tip ) )
			{
				marketMismatch = true;
				Log.Warning( $"PROPERTY PURCHASES AND RELEASES ARE OFF. The title journal (drn_property/titles, {tip.Sequence} rows) "
					+ $"does not contain checkpoint row {latest.Sequence}: titles were rolled back, cut short or replaced. "
					+ "Check the data folder, then run rp_property_attest on the server console to accept the current titles." );
				return false;
			}
			else if ( latest.Sequence != tip.Sequence ) propertyCheckpoint.Write( tip.Sequence, tip.Tip, false );
			marketVerified = true;
			return true;
		}
		catch ( Exception error )
		{
			Log.Warning( $"Property checkpoint unavailable; purchases stay off. {error.Message}" );
			return false;
		}
	}

	private void WritePropertyCheckpoint( long sequence, byte[] tip )
	{
		if ( !marketVerified ) return; // Unchecked or mismatched: verification compares against the older row.
		try { propertyCheckpoint.Write( sequence, tip, false ); }
		catch ( Exception error )
		{
			marketVerified = false;
			Log.Warning( $"Property checkpoint write failed; purchases stay off until it succeeds. {error.Message}" );
		}
	}

	// Once per server start: owners of a unit that is now part of a whole building are paid back.
	private bool unitTitlesConverted;

	private void ConvertUnitTitles( PropertyJournal journal )
	{
		// Without the debit history a paid price would read as unknown: wait for it.
		if ( unitTitlesConverted || profiles.AllPropertyDebits() is not { } debits ) return;
		unitTitlesConverted = true;
		var units = DowntownBuildings.Retired.Select( unit => new PropertyKey( DowntownOpenings.MapId, unit.Id ) ).ToArray();
		try
		{
			// One full read: a title missing from it was never paid for, not merely unreadable just now.
			foreach ( var row in PropertyConversion.Run( journal, units, ( who, id ) => debits.Where( d => d.Before.Account == who && d.TransactionId == id ).Select( d => (int?)d.Price ).FirstOrDefault(),
				(account, amount, receipt) => profiles.CreditOnce( account, amount, receipt, out _ ) ) )
				Log.Info( $"Property {row.Group} is now part of a whole building: ${row.Paid:N0} returned to {row.Owner}, {row.LostGrants} shared keys ended." );
		}
		catch ( Exception error )
		{
			unitTitlesConverted = false;
			Log.Warning( $"Property conversion failed and retries. {error.Message}" );
		}
	}

	/// <summary>Refund debits with no title and credit unpaid releases, each once. Purchases stay off until all succeed.</summary>
	private bool RepairPropertyMarket( PropertyJournal journal, double now )
	{
		if ( !(now >= nextMarketRetry) ) return false;
		nextMarketRetry = now + 5;
		try
		{
			var debits = profiles.AllPropertyDebits();
			var releases = journal.CaptureReleases();
			if ( debits is null || releases is null ) return false;
			var settled = true;
			foreach ( var debit in debits )
			{
				if ( journal.HasAcquisition( debit.TransactionId ) ) continue;
				if ( !profiles.CreditOnce( debit.Before.Account, debit.Price, PropertyRefundReceipt( debit.TransactionId ), out var credited ) )
					settled = false;
				else if ( credited )
					Log.Info( $"Property purchase {debit.TransactionId:N} had no title; refunded ${debit.Price:N0} to {debit.Before.Account}." );
			}
			foreach ( var release in releases.Where( release => release.Refund > 0 ) )
			{
				if ( !profiles.CreditOnce( release.Seller, release.Refund, release.ReleaseId, out var credited ) ) settled = false;
				else if ( credited )
					Log.Info( $"Property release {release.ReleaseId:N} credited ${release.Refund:N0} to {release.Seller}." );
			}
			if ( !settled ) Log.Warning( "Property repair incomplete (an account was busy or unreadable); purchases stay off and it retries." );
			return marketRepaired = settled;
		}
		catch ( Exception error )
		{
			Log.Warning( $"Property repair failed; purchases stay off and it retries. {error.Message}" );
			return false;
		}
	}

	[ConCmd( "rp_property_attest", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "After checking the data folder, accept the current property titles as correct and reopen purchases." )]
	public static void AttestPropertyCommand( Connection caller )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true || Game.IsOnMenu
			|| Current is not { } manager || !manager.OwnsActiveScene() ) return;
		var journal = PropertyTitleLookup.Get( manager.Scene )?.RecoveryJournal;
		if ( journal?.Tip is not { } tip || manager.startingProperty )
		{
			Log.Warning( "Property attest unavailable: titles are not loaded. Nothing changed." );
			return;
		}
		try
		{
			manager.propertyCheckpoint.Write( tip.Sequence, tip.Tip, true );
			if ( !ReferenceEquals( journal, manager.marketJournal ) ) manager.OpenPropertyMarket();
			manager.marketMismatch = false;
			manager.marketVerified = true;
			manager.marketRepaired = false;
			manager.nextMarketRetry = 0;
			Log.Info( $"Property titles attested at row {tip.Sequence}. Purchases reopen after the startup repair." );
			manager.OpenPropertyMarket();
		}
		catch ( Exception error ) { Log.Warning( $"Property attest failed. {error.Message}" ); }
	}

	private bool PropertyMarketCaller( Connection caller, Guid id, out Session session )
	{
		session = null;
		if ( id == Guid.Empty || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !ProfileReady( caller ) || !caller.IsActive || !Connection.All.Contains( caller )
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return false;
		session = sessions[caller.Id];
		var now = Time.NowDouble;
		// The aim helper used below paces too, so only check here and set the pace after the call.
		return double.IsFinite( now ) && now >= session.NextRequest;
	}

	private void PaceProperty( Session session )
	{
		var now = Time.NowDouble;
		if ( double.IsFinite( now ) ) session.NextRequest = Math.Max( session.NextRequest, now + 0.25 );
	}

	/// <summary>The property door the caller looks at, with no pacing or chat reply.</summary>
	private bool AimedPropertyDoor( Connection caller, out GameObject target, out int? price, out string title )
	{
		target = null;
		price = null;
		title = "";
		var player = FindLivePlayer( caller );
		var bindings = PropertyBindings.Get( Scene );
		if ( bindings is null || !player.IsValid() || !(player.Health > 0) || !player.Controller.IsValid()
			|| !IsCurrentPlayerData( player.PlayerData, caller ) ) return false;
		var eye = player.EyeTransform;
		if ( !(eye.Position.Distance( player.WorldPosition ) <= 100) ) return false;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110 )
			.IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || !(eye.Position.Distance( hit.HitPosition ) <= 110)
			|| !bindings.TryResolve( hit.GameObject, out _, out price, false, out var label ) ) return false;
		target = hit.GameObject;
		title = label ?? "";
		return true;
	}

	private void SendPropertyQuote( Connection caller, Guid token )
	{
		if ( !PropertyMarketCaller( caller, token, out var session ) ) return;
		var reason = PropertyMarketReason.Unavailable;
		var code = Guid.Empty;
		var price = 0;
		var title = "";
		try
		{
			session.PropertyOffer = null;
			reason = PropertyMarketDisabled() ?? (OpenPropertyMarket() is { } journal
				? QuotePropertyReason( caller, journal, out price, out title ) : PropertyMarketReason.Unavailable);
			if ( reason == PropertyMarketReason.None )
			{
				if ( TryQuoteProperty( caller, out code, out var quoted ) ) price = quoted;
				else reason = PropertyMarketReason.Stale;
			}
		}
		catch ( Exception error )
		{
			Log.Warning( $"Property quote failed. {error.Message}" );
			reason = PropertyMarketReason.Unavailable;
		}
		finally { PaceProperty( session ); }
		if ( reason != PropertyMarketReason.None ) code = Guid.Empty;
		using ( Rpc.FilterInclude( caller ) )
			ReceivePropertyQuote( caller.Id, token, code, reason == PropertyMarketReason.None ? price : Math.Max( 0, price ), title, (int)reason );
	}

	/// <summary>Premises of a city department (Police, City Hall, Hospital funded by the city: business group Government) are never
	/// for sale (PauseReports ruling "Government premises"). Downtown refuses the same through IsHeld.</summary>
	private static bool CityDepartmentPremises( string group ) =>
		Businesses.ForPremises( group ) is { } business && Businesses.TypeOf( business )?.Group == DrnBusinessGroup.Government;

	private PropertyMarketReason QuotePropertyReason( Connection caller, PropertyJournal journal, out int price, out string title )
	{
		price = 0;
		if ( !AimedPropertyDoor( caller, out var target, out var listed, out title ) ) return PropertyMarketReason.NotForSale;
		var lookup = PropertyTitleLookup.Get( Scene );
		if ( lookup?.Lookup( target, out var observed ) is not PropertyLookupStatus.Found ) return PropertyMarketReason.Unavailable;
		if ( observed.Title.IsWorld ) return PropertyMarketReason.NotForSale;
		if ( CityDepartmentPremises( observed.Door.Group.GroupId ) ) return PropertyMarketReason.NotForSale;
		if ( observed.Title.Owner is not null ) return PropertyMarketReason.Owned;
		if ( listed is not > 0 ) return PropertyMarketReason.NoPrice;
		price = listed.Value;
		if ( profiles.Get( caller.Id ) is not { } buyer ) return PropertyMarketReason.Unavailable;
		if ( buyer.Balance < price ) return PropertyMarketReason.Funds;
		if ( journal.OwnedCount( buyer.Account ) >= RpConfig.Current.MaxProperties ) return PropertyMarketReason.Limit;
		return PropertyMarketReason.None;
	}

	partial void LogPropertyPurchase( Connection caller, bool completed, PropertyMarketReason reason, string group );
	partial void LogPropertyRelease( Connection caller, bool completed, int refund, PropertyMarketReason reason, string group );
	private void CompletePropertyPurchase( Connection caller, Guid code )
	{
		if ( !PropertyMarketCaller( caller, code, out var session ) ) return;
		var group = session.PropertyOffer?.Terms.GroupId;
		var completed = false;
		PropertyMarketReason reason;
		try { reason = BuyProperty( caller, session, code, out completed ); }
		catch ( Exception error )
		{
			// Nothing here is known to have moved money, but the repair pass decides that from the journals.
			marketRepaired = false;
			Log.Warning( $"Property purchase failed. {error.Message}" );
			reason = PropertyMarketReason.Pending;
		}
		finally { PaceProperty( session ); }
		LogPropertyPurchase( caller, completed, reason, group );
		using ( Rpc.FilterInclude( caller ) ) ReceivePropertyPurchase( caller.Id, code, completed, (int)reason );
	}

	private PropertyMarketReason BuyProperty( Connection caller, Session session, Guid code, out bool completed )
	{
		completed = false;
		if ( session.PropertyOffer is not { } offer || offer.Code != code ) return PropertyMarketReason.Stale;
		if ( PropertyMarketDisabled() is { } disabled ) { session.PropertyOffer = null; return disabled; }
		if ( OpenPropertyMarket() is not { } journal ) return PropertyMarketReason.Unavailable;
		if ( profiles.Get( caller.Id ) is not { } current ) return PropertyMarketReason.Unavailable;
		if ( current.Balance < offer.Terms.Price ) { session.PropertyOffer = null; return PropertyMarketReason.Funds; }

		// Consumes the quote whatever happens next: a second confirm with the same code is Stale.
		using var claim = TakePropertyQuote( caller, code, out var terms );
		if ( claim is null ) return PropertyMarketReason.Stale;
		startingProperty = true;
		try
		{
			var buyer = profiles.Get( caller.Id );
			if ( buyer is null || buyer.Account != terms.Buyer ) return PropertyMarketReason.Stale;
			if ( buyer.Balance < terms.Price ) return PropertyMarketReason.Funds;
			var door = claim.Observation;
			var key = door.Title.Key;

			// 1. Money first: one debit row keyed by the transaction ID.
			var debit = profiles.DebitProperty( caller.Id, buyer, terms.TransactionId, Guid.NewGuid(), terms.Price );
			if ( debit != PropertyDebitResult.Applied )
				return debit == PropertyDebitResult.Rejected ? PropertyMarketReason.Stale : PropertyMarketReason.Unavailable;

			// 2. Title row carrying the same ID, after rechecking aim, profile and capacity.
			var paid = profiles.Get( caller.Id );
			bool Authorized() => paid is not null && ReferenceEquals( profiles.Get( caller.Id ), paid )
				&& StillAimingAtProperty( caller, door.Target, door, paid );
			var request = new PropertyAcquisition( terms.TransactionId, key, terms.VacantRevision, terms.Buyer );
			AcquisitionResult result;
			try { result = claim.CommitAcquisition( caller, door.Target, request, Authorized ); }
			catch ( Exception error )
			{
				// The row may be on disk. Replay decides: a title keeps the money, no title is refunded once.
				marketRepaired = false;
				Log.Warning( $"Property title write uncertain for {terms.TransactionId:N}; repair will settle it. {error.Message}" );
				return PropertyMarketReason.Pending;
			}
			if ( result is AcquisitionResult.Committed or AcquisitionResult.AlreadyCommitted )
			{
				completed = true;
				return PropertyMarketReason.None;
			}

			// 3. No title: the claim is gone, so no later row can carry this ID. Refund once.
			if ( !journal.HasAcquisition( terms.TransactionId )
				&& profiles.CreditOnce( terms.Buyer, terms.Price, PropertyRefundReceipt( terms.TransactionId ), out _ ) )
				return PropertyMarketReason.Stale;
			marketRepaired = false;
			return PropertyMarketReason.Pending;
		}
		finally { startingProperty = false; }
	}

	private int PropertyReleaseRefund( PropertyJournal journal, PropertySnapshot title )
	{
		if ( title.Owner is not long owner || journal.LastAcquisition( title.Key ) is not { } bought || bought.Buyer != owner )
			return 0; // Given or transferred titles were not paid for by this owner.
		var percent = Math.Clamp( RpConfig.Current.PropertyRefundPercent, 0, 100 );
		if ( percent == 0 || profiles.PropertyPrice( owner, bought.TransactionId ) is not int price || price <= 0 ) return 0;
		return (int)((long)price * percent / 100);
	}

	private void SendPropertyRelease( Connection caller, Guid token )
	{
		if ( !PropertyMarketCaller( caller, token, out var session ) ) return;
		var reason = PropertyMarketReason.Unavailable;
		var code = Guid.Empty;
		var refund = 0;
		var title = "";
		try
		{
			session.ReleaseOffer = null;
			reason = PropertyMarketDisabled() ?? PropertyMarketReason.None;
			var journal = reason == PropertyMarketReason.None ? OpenPropertyMarket() : null;
			if ( reason == PropertyMarketReason.None && journal is null ) reason = PropertyMarketReason.Unavailable;
			if ( reason == PropertyMarketReason.None )
			{
				var lookup = PropertyTitleLookup.Get( Scene );
				if ( !AimedPropertyDoor( caller, out var target, out _, out title ) ) reason = PropertyMarketReason.NotForSale;
				else if ( lookup?.Lookup( target, out var observed ) is not PropertyLookupStatus.Found ) reason = PropertyMarketReason.Unavailable;
				else if ( observed.Title.IsWorld ) reason = PropertyMarketReason.NotForSale;
				else if ( observed.Title.Owner != (long)caller.SteamId ) reason = PropertyMarketReason.NotOwner;
				else
				{
					refund = PropertyReleaseRefund( journal, observed.Title );
					code = Guid.NewGuid();
					session.ReleaseOffer = new( code, observed.Title, target, refund, RpConfig.Current, RealTime.NowDouble );
				}
			}
		}
		catch ( Exception error )
		{
			Log.Warning( $"Property release quote failed. {error.Message}" );
			reason = PropertyMarketReason.Unavailable;
			code = Guid.Empty;
			refund = 0;
		}
		finally { PaceProperty( session ); }
		using ( Rpc.FilterInclude( caller ) ) ReceivePropertyRelease( caller.Id, token, code, refund, title, (int)reason );
	}

	private void CompletePropertyRelease( Connection caller, Guid code )
	{
		if ( !PropertyMarketCaller( caller, code, out var session ) ) return;
		var group = session.ReleaseOffer?.Title.Key.GroupId;
		var completed = false;
		var refund = 0;
		PropertyMarketReason reason;
		try { reason = ReleaseProperty( caller, session, code, out completed, out refund ); }
		catch ( Exception error )
		{
			marketRepaired = false;
			Log.Warning( $"Property release failed. {error.Message}" );
			reason = PropertyMarketReason.Pending;
		}
		finally { PaceProperty( session ); }
		LogPropertyRelease( caller, completed, refund, reason, group );
		using ( Rpc.FilterInclude( caller ) ) ReceivePropertyReleaseResult( caller.Id, code, completed, refund, (int)reason );
	}

	private PropertyMarketReason ReleaseProperty( Connection caller, Session session, Guid code, out bool completed, out int refund )
	{
		completed = false;
		refund = 0;
		if ( session.ReleaseOffer is not { } offer || offer.Code != code ) return PropertyMarketReason.Stale;
		session.ReleaseOffer = null; // Single use.
		var now = RealTime.NowDouble;
		if ( !(now - offer.IssuedAt is >= 0 and < PropertyOfferSeconds) || !ReferenceEquals( offer.Settings, RpConfig.Current ) )
			return PropertyMarketReason.Stale;
		if ( PropertyMarketDisabled() is { } disabled ) return disabled;
		if ( OpenPropertyMarket() is not { } journal ) return PropertyMarketReason.Unavailable;
		var lookup = PropertyTitleLookup.Get( Scene );
		if ( !AimedPropertyDoor( caller, out var target, out _, out _ ) || !ReferenceEquals( target, offer.Target )
			|| lookup?.Lookup( target, out var observed ) is not PropertyLookupStatus.Found
			|| !ReferenceEquals( observed.Title, offer.Title ) ) return PropertyMarketReason.Stale;
		if ( observed.Title.Owner != (long)caller.SteamId ) return PropertyMarketReason.NotOwner;
		// A building with tenants is not released until their leases end.
		if ( BuildingLet( observed.Door.Group.GroupId ) ) return PropertyMarketReason.Tenanted;

		startingProperty = true;
		try
		{
			var seller = (long)caller.SteamId;
			var releaseId = Guid.NewGuid();
			bool StillAuthorized() => ProfileReady( caller ) && ReferenceEquals( Connection.Find( caller.Id ), caller )
				&& Connection.All.Contains( caller ) && sessions.GetValueOrDefault( caller.Id ) == session;
			bool released;
			try { released = journal.Release( offer.Title, caller.Id, releaseId, offer.Refund, StillAuthorized ); }
			catch ( Exception error )
			{
				marketRepaired = false;
				Log.Warning( $"Property release write uncertain for {releaseId:N}; repair will settle it. {error.Message}" );
				return PropertyMarketReason.Pending;
			}
			if ( !released ) return PropertyMarketReason.Stale;

			completed = true;
			if ( offer.Refund <= 0 ) return PropertyMarketReason.None;
			if ( profiles.CreditOnce( seller, offer.Refund, releaseId, out _ ) )
			{
				refund = offer.Refund;
				return PropertyMarketReason.None;
			}
			marketRepaired = false;
			return PropertyMarketReason.Pending;
		}
		finally { startingProperty = false; }
	}
}
#endif
