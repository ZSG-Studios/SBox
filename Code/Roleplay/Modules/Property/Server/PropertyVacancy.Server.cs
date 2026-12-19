#if SERVER
namespace DarkRPNext;

internal sealed partial class PropertyTitleLookup
{
	private readonly HashSet<VacancyReservation> reservations = new();

	private void ReleaseVacancies()
	{
		foreach ( var reservation in reservations.ToArray() ) reservation.Dispose();
	}

	private bool CurrentVacancy( Connection actor, Guid session, long account, GameObject target, PropertyDoorTitle expected, RpSettings settings )
	{
		if ( !ReferenceEquals( settings, RpConfig.Current ) || session == Guid.Empty || account <= 0 || expected.Price is not > 0
			|| expected.Title is not { Owner: null, IsWorld: false }
			|| !IsCurrent( target, expected, checkPrice: true ) || !settings.Enabled( "Characters" ) )
			return false;

		long? current = actor?.SteamId;
		return current == account && actor.Id == session && ReferenceEquals( Connection.Find( session ), actor )
			&& Connection.All.Contains( actor ) && ReferenceEquals( settings, RpConfig.Current );
	}

	/// <summary>Host game thread only. Caller checks the live profile and exact aimed target.
	/// No funds are reserved. Dispose it on every exit.</summary>
	internal VacancyReservation ReserveVacancy( Connection actor, GameObject target, PropertyDoorTitle expected )
	{
		if ( journal.CurrentGeneration is null ) return null;

		// A caller may have disappeared without cancelling. Check before contention
		// so neither a title nor an account slot remains blocked by a stale hold.
		foreach ( var stale in reservations.Where( hold => !hold.Valid ).ToArray() ) stale.Dispose();

		long? account = actor?.SteamId;
		if ( account is not > 0 ) return null;
		var session = actor.Id;
		var settings = RpConfig.Current;
		if ( settings is null || !CurrentVacancy( actor, session, account.Value, target, expected, settings ) ) return null;

		var claim = journal.ReserveAcquisition( expected.Title, account.Value, settings.MaxProperties, session );
		if ( claim is null ) return null;
		if ( !ReferenceEquals( settings, RpConfig.Current ) )
		{
			claim.Dispose();
			return null;
		}

		var hold = new VacancyReservation( this, actor, expected, claim, settings );
		reservations.Add( hold );
		return hold;
	}

	internal sealed class VacancyReservation( PropertyTitleLookup lookup, Connection actor,
		PropertyDoorTitle expected, PropertyJournal.AcquisitionReservation claim, RpSettings settings ) : IDisposable
	{
		internal PropertyDoorTitle Observation => expected;

		// Every accepted settings reload ends the hold, even if the effective values match again.
		private bool Bound => lookup.reservations.Contains( this )
			&& ReferenceEquals( PropertyTitleLookup.Get( lookup.Scene ), lookup )
			&& lookup.CurrentVacancy( actor, claim.Session, claim.Account, expected.Target, expected, settings );

		internal bool Valid => Bound
			&& claim.IsCurrent( expected.Title, claim.Account, settings.MaxProperties );

		/// <summary>Repeat host targeting and profile checks before calling. A stale claim is released.</summary>
		internal bool IsCurrent( Connection caller, GameObject target )
		{
			if ( Valid ) return ReferenceEquals( caller, actor ) && ReferenceEquals( target, expected.Target );
			Dispose();
			return false;
		}

		/// <summary>Consumes a matching hold. The trusted caller must recheck live aim, profile
		/// and transaction authorization inside authorize. Unconfirmed writes require recovery.</summary>
		internal AcquisitionResult CommitAcquisition( Connection caller, GameObject target,
			PropertyAcquisition request, Func<bool> authorize )
		{
			if ( !ReferenceEquals( caller, actor ) || !ReferenceEquals( target, expected.Target ) )
				return AcquisitionResult.Rejected;

			try
			{
				if ( authorize is null || !Valid || !settings.Enabled( "Economy" )
					|| request.Buyer != claim.Account || request.Key != expected.Title.Key
					|| request.VacantRevision != expected.Title.Revision )
					return AcquisitionResult.Rejected;

				// The writer is busy here. It verifies claim identity and counts other holds
				// against the returned limit after authorization, immediately before append.
				var generation = PropertyBindings.Get( lookup.Scene )?.PurchaseGeneration;
				bool CurrentApproval() => generation is not null && Bound
					&& generation == PropertyBindings.Get( lookup.Scene )?.PurchaseGeneration
					&& ReferenceEquals( settings, RpConfig.ValidatedSettingsForMap( expected.Title.Key.MapId ) );

				int AuthorizedLimit() => CurrentApproval() && authorize() && CurrentApproval() ? settings.MaxProperties : 0;
				return lookup.journal.CommitAcquisition( request, claim, AuthorizedLimit, CurrentApproval );
			}
			finally
			{
				Dispose();
			}
		}

		public void Dispose()
		{
			if ( lookup.reservations.Remove( this ) ) claim.Dispose();
		}
	}
}
#endif
