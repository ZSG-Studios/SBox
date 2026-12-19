#if SERVER
using DarkRPNext;

namespace DarkRPNext
{
	internal sealed partial class PropertyTitleLookup
	{
		internal bool CanListAccess( Connection actor, GameObject target, PropertyDoorTitle observed ) =>
			Live && sharingReady && sharing.ShowAccessList && ReferenceEquals( Get( Scene ), this )
			&& Check( actor, target, observed, PropertyAction.Grant ) == PropertyDecision.Owner
			&& IsCurrent( target, observed ) && ReferenceEquals( Get( Scene ), this )
			&& ReferenceEquals( Connection.Find( actor.Id ), actor ) && observed.Title.Owner == (long)actor.SteamId;
	}
}

public sealed partial class GameManager
{
	private void ShowPropertyAccessList( Connection actor, int page )
	{
		if ( !ProfileReady( actor ) || !actor.IsActive ) return;
		var session = sessions[actor.Id];
		if ( !TryAimAtProperty( actor, out var target, out var door, out _ ) ) return;

		var lookup = PropertyTitleLookup.Get( Scene );
		var message = "Property access list unavailable.";
		if ( lookup is not null && lookup.Lookup( target, out var observed ) == PropertyLookupStatus.Found
			&& observed.Door.DoorKey == door.DoorKey && ReferenceEquals( observed.Door.Group, door.Group )
			&& lookup.CanListAccess( actor, target, observed ) )
			message = PropertyAccessPage( observed.Title, page );

		if ( actor.IsActive && sessions.GetValueOrDefault( actor.Id ) == session
			&& RpConfig.Current?.Enabled( "Characters" ) == true )
			Reply( actor, message );
	}

	private static string PropertyAccessPage( PropertySnapshot title, int page )
	{
		const int size = 4;
		const string invalid = "No such property access page.";
		if ( page < 1 ) return invalid;
		var grants = title.Grants;
		if ( grants.Count == 0 ) return page == 1 ? "No shared access for this property." : invalid;

		// Snapshots are sorted by account, with at most one grant of each right.
		var first = (page - 1L) * size;
		var rows = new List<string>( size );
		var recipients = 0;
		for ( var i = 0; i < grants.Count; i++ )
		{
			var grant = grants[i];
			var both = i + 1 < grants.Count && grants[i + 1].Account == grant.Account;
			if ( both ) i++;
			if ( recipients++ < first || rows.Count == size ) continue;
			var rights = both ? "Use + Lock" : grant.Action == PropertyAction.Use ? "Use" : "Lock";
			rows.Add( $"{grant.Account} — {rights}" );
		}

		if ( rows.Count == 0 ) return invalid;
		var pages = 1 + (recipients - 1) / size;
		return $"Property access {page}/{pages}\n{string.Join( "\n", rows )}";
	}
}
#endif
