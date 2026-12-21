using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Job-gated doors (P-07): a server owner may restrict a door, or every door of a property group, to the members of listed
/// jobs, for example a police station's back rooms or City Hall offices. Host only; ask on every use, never cache the answer.
/// With no configuration every door is unrestricted, so behaviour is unchanged by default. Door modules (Downtown) call
/// <see cref="Allows"/> before opening, closing, locking or unlocking a door and refuse with <c>refusal</c> when false.
/// </summary>
internal static class DrnJobDoors
{
	internal const string Refusal = "Only staff of this department may use this door.";

	/// <summary>True when <paramref name="caller"/> may use <paramref name="door"/>: it is unrestricted, or the caller holds one of
	/// the jobs listed for its door key or property group. Off the host, or for an invalid door, true (nothing to gate).</summary>
	internal static bool Allows( Scene scene, Connection caller, GameObject door, out string refusal )
	{
		refusal = null;
		if ( !scene.IsValid() || scene.IsEditor || !Networking.IsHost || !door.IsValid() ) return true;
#if SERVER
		if ( !Application.IsDedicatedServer || GameManager.Current is not { } manager ) return true;
		var doorKey = door.GetComponent<PropertyDoorMarker>()?.DoorKey ?? door.GetComponent<DowntownDoor>()?.JobDoorKey;
		string groupId = null;
		if ( PropertyTitleLookup.Get( scene ) is { } lookup && lookup.Lookup( door, out var title ) == PropertyLookupStatus.Found )
			groupId = title.Door.Group.GroupId;
		if ( manager.JobDoorAllows( caller, doorKey, groupId ) ) return true;
		refusal = Refusal;
		return false;
#else
		return true;
#endif
	}
}
