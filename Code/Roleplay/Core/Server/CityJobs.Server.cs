using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>One built-in city job. Reached only by going on duty in a business whose role names it (BusinessRole.JobId).</summary>
internal sealed record CityJob( string Id, string Title, int Tint, string BusinessType, IReadOnlyList<string> DefaultLoadout = null );

/// <summary>
/// City jobs (PauseReports ruling "Police job"): built-in, approved whenever Jobs are on, never listed on the Jobs page and
/// never joinable with rp job. A business role whose JobId names one switches its member to it on duty (cad20c7); the job
/// holds only while that member stays on duty there, so going off duty, leaving or being fired returns them to Citizen on the
/// next job reconcile. No job salary: staff are paid wages by their business, which the city budget funds.
/// </summary>
internal static class CityJobs
{
	internal const string Police = "drn.police";

	/// <summary>Seats are limited by the business roles, not by the job.</summary>
	internal const int MaxSeats = 64;

	internal static readonly IReadOnlyList<CityJob> All = new[]
	{
		new CityJob( Police, "Police Officer", 1, "gov.police",
			new[] { "weapons/police/handcuffs.prefab", "weapons/police/baton.prefab" } ),
	};

	// Approval identities never change: a city job is not refreshed or withdrawn like an addon approval.
	private static readonly Dictionary<string, object> identities = new( System.StringComparer.Ordinal );

	internal static CityJob Find( string id )
	{
		if ( id is null ) return null;
		foreach ( var job in All ) if ( job.Id == id ) return job;
		return null;
	}

	internal static bool Is( string id ) => Find( id ) is not null;

	internal static object Identity( string id )
	{
		if ( !Is( id ) ) return null;
		if ( !identities.TryGetValue( id, out var identity ) ) identities[id] = identity = new object();
		return identity;
	}

	internal static JobApproval Approval( string id ) =>
		Find( id ) is { } job ? new JobApproval( job.Id, job.Title, MaxSeats ) : default;
}
