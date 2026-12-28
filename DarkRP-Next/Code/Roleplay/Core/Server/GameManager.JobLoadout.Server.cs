using DarkRPNext;

/// <summary>
/// Job loadouts (PauseReports ruling "Job loadouts"): weapons a job gives while the player holds it, taken back when they leave
/// it, never droppable (the held-weapon drop only drops weapons of owned items). Applied through DrnLoadoutGuard's rule, on every
/// spawn and right after each committed job change. Server owners set them per job; until a job lists any, a job adds nothing
/// beyond the starting tools, except a city job's built-in default (Police: handcuffs and baton, R-49), which applies
/// while job-loadouts.json has no list for it.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Server-owner configuration fills this (job id → weapon prefab paths). Empty when unconfigured.</summary>
	static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons );

	internal const int JobLoadoutMax = 8;

	/// <summary>The weapon prefab paths <paramref name="jobId"/> gives, validated and capped. Never null.</summary>
	internal static IReadOnlyList<string> JobLoadout( string jobId )
	{
		if ( string.IsNullOrEmpty( jobId ) || jobId == "drn.citizen" ) return Array.Empty<string>();
		IReadOnlyList<string> weapons = null;
		try { ReadJobLoadout( jobId, ref weapons ); }
		catch ( Exception ) { weapons = null; }
		// No configured list: a city job's built-in default (server owners replace it by listing the job in job-loadouts.json; [] means no weapons).
		if ( weapons is null ) weapons = CityJobs.Find( jobId )?.DefaultLoadout;
		return (weapons ?? Array.Empty<string>())
			.Where( path => !string.IsNullOrWhiteSpace( path ) && path.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase ) )
			.Select( path => path.Trim() ).Distinct( StringComparer.OrdinalIgnoreCase ).Take( JobLoadoutMax ).ToArray();
	}

	/// <summary>Every weapon key any known job gives: city jobs and the addon catalogue.</summary>
	private static HashSet<string> AllJobLoadoutKeys()
	{
		var keys = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var id in CityJobs.All.Select( job => job.Id ).Append( "drn.courier" ).Concat( AddonJobCatalog.Current.Select( job => job.Id ) ) )
			foreach ( var path in JobLoadout( id ) ) keys.Add( DrnLoadoutGuard.Key( path ) );
		return keys;
	}

	/// <summary>The current job's weapons for <paramref name="owner"/>, or none.</summary>
	private IReadOnlyList<string> CurrentJobLoadout( Connection owner ) =>
		owner is not null && TryReadSessionJob( owner, out var job ) ? JobLoadout( job ) : Array.Empty<string>();

	/// <summary>Give or take job weapons now, after a committed job change.</summary>
	private void RefreshJobLoadout( long account )
	{
		if ( UniqueJobMember( account ) is not { } owner || FindLivePlayer( owner ) is not { } player || !player.IsValid() ) return;
		try { DrnLoadoutGuard.Enforce( player, new HashSet<string>( StringComparer.Ordinal ) ); }
		catch ( Exception e ) { Log.Warning( $"Job loadout update skipped: {e.Message}" ); }
	}
}
