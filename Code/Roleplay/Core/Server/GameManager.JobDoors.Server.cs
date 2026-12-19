using DarkRPNext;

/// <summary>
/// Job-gated doors (P-07, <see cref="DrnJobDoors"/>). Server-owner configuration (darkrp/job-doors.json, Settings) lists, per
/// door key or property group id, the job ids whose members may use the door. A listed door key decides alone: its jobs, or
/// open to everyone when its list is empty ([] opens one door inside a restricted group). An unlisted door key falls back to
/// its group's list; an unlisted or empty group list is unrestricted. A caller with no readable job (not ready, Jobs off) is
/// refused at a restricted door. Fails open only when the configuration itself cannot be read, so a broken file never locks
/// the city.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Server-owner configuration fills this (door key or group id → job ids). Null when the key is not listed.</summary>
	static partial void ReadJobDoorAccess( string key, ref IReadOnlyList<string> jobs );

	/// <summary>The configured list for <paramref name="key"/> exactly as listed: null when unlisted (or unreadable), possibly empty.</summary>
	internal static IReadOnlyList<string> JobDoorJobs( string key )
	{
		if ( string.IsNullOrEmpty( key ) ) return null;
		IReadOnlyList<string> jobs = null;
		try { ReadJobDoorAccess( key, ref jobs ); }
		catch ( Exception ) { return null; }
		return jobs;
	}

	internal bool JobDoorAllows( Connection caller, string doorKey, string groupId )
	{
		var jobs = JobDoorJobs( doorKey ) ?? JobDoorJobs( groupId );
		if ( jobs is null || jobs.Count == 0 ) return true;
		if ( caller is null || !TryReadSessionJob( caller, out var job ) || string.IsNullOrEmpty( job ) ) return false;
		foreach ( var allowed in jobs )
			if ( string.Equals( allowed, job, StringComparison.Ordinal ) ) return true;
		return false;
	}
}
