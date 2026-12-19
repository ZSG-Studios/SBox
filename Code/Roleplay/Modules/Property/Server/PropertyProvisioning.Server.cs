#if SERVER
namespace DarkRPNext;

internal sealed partial class PropertyTitleLookup
{
	private bool ProvisionWriter => Available && ReferenceEquals( Get( Scene ), this );

	/// <summary>Caller supplies independently verified evidence, including explicit first-install approval.</summary>
	internal PropertyJournal.ContinuityMatch CompareContinuity( long expectedSequence, byte[] expectedTip, bool firstInstallApproved )
		=> ProvisionWriter
			? PropertyJournal.ContinuityMatch.Compare( journal, expectedSequence, expectedTip, firstInstallApproved )
			: null;

	private bool TryProvisionBinding( GameObject target, PropertyKey key, out PropertyDoorBinding door, out int price )
	{
		door = default;
		price = 0;
		if ( !ProvisionWriter || !key.Valid || !target.IsValid() || target.IsDestroyed || target.Scene != Scene
			|| PropertyBindings.Get( Scene ) is not { } bindings
			|| !bindings.TryResolve( target, out var current, out var amount ) || amount is not > 0
			|| string.IsNullOrEmpty( current.DoorKey ) || current.Group is null
			|| key != new PropertyKey( current.Group.MapId, current.Group.GroupId ) ) return false;

		door = current;
		price = amount.Value;
		return true;
	}

	/// <summary>Maintenance only. Missing history is never proof of a first-time vacancy.</summary>
	internal sealed class VacancyProvision
	{
		private readonly GameObject target;
		private readonly PropertyDoorBinding door;
		private readonly int price;
		private readonly PropertyJournal.MissingTitle missing;
		private readonly PropertyJournal.ContinuityMatch match;

		private VacancyProvision( GameObject target, PropertyDoorBinding door, int price,
			PropertyJournal.MissingTitle missing, PropertyJournal.ContinuityMatch match )
		{
			this.target = target;
			this.door = door;
			this.price = price;
			this.missing = missing;
			this.match = match;
		}

		internal static VacancyProvision Observe( PropertyTitleLookup lookup, GameObject target, PropertyKey approvedKey,
			PropertyJournal.ContinuityMatch match )
		{
			if ( lookup is null || match is null
				|| !lookup.TryProvisionBinding( target, approvedKey, out var door, out var price )
				|| !match.IsCurrent( lookup.journal ) || lookup.journal.ObserveMissing( approvedKey ) is not { } missing ) return null;

			return new( target, door, price, missing, match );
		}

		/// <summary>Call only after independently proving history continuity. Storage errors require replay.</summary>
		internal bool Commit( PropertyTitleLookup lookup, GameObject currentTarget )
		{
			return lookup is not null && ReferenceEquals( target, currentTarget )
				&& lookup.TryProvisionBinding( currentTarget, missing.Key, out var current, out var amount )
				&& ReferenceEquals( door.Group, current.Group ) && door.DoorKey == current.DoorKey
				&& price == amount && match.IsCurrent( lookup.journal )
				&& lookup.journal.ProvisionVacant( missing );
		}
	}
}
#endif
