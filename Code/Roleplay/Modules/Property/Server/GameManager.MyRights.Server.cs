#if SERVER
using DarkRPNext;

namespace DarkRPNext
{
	internal sealed partial class PropertyTitleLookup
	{
		internal bool TryReadMyRights( Connection actor, GameObject target, PropertyDoorTitle observed,
			out bool use, out bool canLock )
		{
			use = canLock = false;
			if ( actor is null || observed.Title is null || !Live || !sharingReady || !sharing.ShowMyRights
				|| journal.CurrentGeneration is not { } generation ) return false;

			var session = actor.Id;
			var account = (long)actor.SteamId;
			var gate = accessGate;
			var settings = RpConfig.Current;
			// A blocked or changing title is unavailable, not evidence of two denied rights.
			bool Current() => AllowsAccess( gate, observed.Title.Key ) && IsCurrent( target, observed )
				&& ReferenceEquals( Get( Scene ), this ) && journal.IsCurrent( generation )
				&& ReferenceEquals( settings, RpConfig.Current ) && settings.Enabled( "Characters" )
				&& actor.IsActive && actor.Id == session && (long)actor.SteamId == account
				&& ReferenceEquals( Connection.Find( session ), actor ) && Connection.All.Contains( actor );

			if ( account <= 0 || session == Guid.Empty || !Current() ) return false;
			var useDecision = journal.Check( observed.Title, session, PropertyAction.Use );
			if ( !Current() ) return false;
			var lockDecision = journal.Check( observed.Title, session, PropertyAction.Lock );
			if ( !Current() ) return false;

			use = useDecision is PropertyDecision.Owner or PropertyDecision.CoOwner;
			canLock = lockDecision is PropertyDecision.Owner or PropertyDecision.CoOwner;
			return true;
		}
	}
}

public sealed partial class GameManager
{
	partial void MyRoomRights( Connection actor, string building, string door, ref bool canUse, ref bool canLock );

	private void ShowMyPropertyRights( Connection actor )
	{
		if ( !ProfileReady( actor ) || !actor.IsActive ) return;
		var session = sessions[actor.Id];
		if ( !TryAimAtProperty( actor, out var target, out var door, out _ ) ) return;

		var message = "Property rights unavailable.";
		var lookup = PropertyTitleLookup.Get( Scene );
		if ( lookup is not null && lookup.Lookup( target, out var observed ) == PropertyLookupStatus.Found
			&& observed.Door.DoorKey == door.DoorKey && ReferenceEquals( observed.Door.Group, door.Group )
			&& lookup.TryReadMyRights( actor, target, observed, out var use, out var canLock ) )
		{
			MyRoomRights( actor, door.Group.GroupId, door.DoorKey, ref use, ref canLock );
			message = $"Your rights — Use: {(use ? "yes" : "no")} · Lock: {(canLock ? "yes" : "no")}";
		}

		if ( actor.IsActive && sessions.GetValueOrDefault( actor.Id ) == session )
			Reply( actor, message );
	}
}
#endif
