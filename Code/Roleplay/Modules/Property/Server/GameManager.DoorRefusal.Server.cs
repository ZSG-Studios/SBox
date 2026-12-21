#if SERVER
using DarkRPNext;

/// <summary>
/// P-07 door refusal text on the host (Server APIs). For a job-gated door, names the jobs the configuration lists for its
/// door key or property group, the same lookup as DrnJobDoors.Allows: "Police only.", "Police or Medic only.". Other
/// reasons use the fixed text. Read only; the door module has already refused.
/// </summary>
public sealed partial class GameManager
{
	private string DoorRefusalText( Connection caller, GameObject door, DrnDoorRefusal reason )
	{
		if ( reason != DrnDoorRefusal.JobOnly || !door.IsValid() ) return DoorRefusalDefault( reason );
		var doorKey = door.GetComponent<PropertyDoorMarker>()?.DoorKey ?? door.GetComponent<DowntownDoor>()?.JobDoorKey;
		string groupId = null;
		if ( PropertyTitleLookup.Get( Scene ) is { } lookup && lookup.Lookup( door, out var title ) == PropertyLookupStatus.Found )
			groupId = title.Door.Group.GroupId;
		var jobs = JobDoorJobs( doorKey ) ?? JobDoorJobs( groupId );
		if ( jobs is null || jobs.Count == 0 ) return DoorRefusalDefault( reason );
		var names = jobs.Take( 3 ).Select( JobNoticeLabel ).Distinct().ToList();
		var list = names.Count switch
		{
			1 => names[0],
			2 => $"{names[0]} or {names[1]}",
			_ => $"{names[0]}, {names[1]} or {names[2]}",
		};
		return jobs.Count > 3 ? "Listed jobs only." : $"{list} only.";
	}
}
#endif
