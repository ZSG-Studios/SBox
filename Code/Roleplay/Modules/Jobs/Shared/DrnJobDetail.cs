using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DarkRPNext;

// U4-02 job detail (Server APIs): one job as the Jobs page shows it, with this player's eligibility worked out by the host
// from the same checks rp job runs (approval, seats, admission rules, switch cooldown, return delay), without applying.

/// <summary>Where a job comes from.</summary>
public enum DrnJobCategory : byte
{
	/// <summary>Citizen: the default job, always open.</summary>
	Citizen = 0,
	/// <summary>A built-in DarkRP Next job (Courier).</summary>
	BuiltIn = 1,
	/// <summary>A city job (Police): reached only by going on duty in its business.</summary>
	City = 2,
	/// <summary>An addon job approved by the server owner.</summary>
	Addon = 3
}

/// <summary>Whether this player can take the job now, and if not the first reason.</summary>
public enum DrnJobEligibility : byte
{
	Eligible = 0,
	/// <summary>The player already holds it.</summary>
	Current = 1,
	/// <summary>Every seat is taken.</summary>
	Full = 2,
	/// <summary>The job switch cooldown is running: see <see cref="DrnJobDetail.CooldownSeconds"/>.</summary>
	Cooldown = 3,
	/// <summary>A return delay after leaving or being demoted from this job: see <see cref="DrnJobDetail.RejoinSeconds"/>.</summary>
	RejoinWait = 4,
	/// <summary>An admission rule (an addon's requirement) refuses this player: see <see cref="DrnJobDetail.Rule"/>.</summary>
	Requirement = 5,
	/// <summary>A city job: join its business and go on duty instead.</summary>
	BusinessDuty = 6,
	/// <summary>The player must be alive (spawned) to apply.</summary>
	NotAlive = 7,
	/// <summary>Jobs are off, or the job is not (or no longer) approved.</summary>
	Unavailable = 8
}

/// <summary>How the host answered one job detail request.</summary>
public enum DrnJobDetailStatus : byte
{
	Ok = 0,
	/// <summary>Asked again within the request interval.</summary>
	Busy = 1,
	/// <summary>No such approved job, jobs off, or no ready profile.</summary>
	Unavailable = 2
}

/// <summary>
/// One job. <paramref name="Seats"/> 0 means unlimited. <paramref name="Salary"/> is the gross pay per salary interval
/// (0 when Economy is off or the job pays none). <paramref name="CooldownSeconds"/> is this player's remaining job switch
/// cooldown (0 none; Citizen is exempt) and <paramref name="CooldownTotal"/> the server's full cooldown.
/// <paramref name="Rule"/> names the admission rule that refused (Requirement only). <paramref name="UniformTint"/> is
/// the appearance preset id the job requires (0 none) and <paramref name="UniformHue"/> its hue name.
/// <paramref name="Loadout"/> lists the weapon prefab paths the job gives while held (never droppable).
/// </summary>
public sealed record DrnJobDetail( string Id, string Name, DrnJobCategory Category, string Description, int Occupied, int Seats,
	long Salary, DrnJobEligibility Eligibility, int CooldownSeconds, int CooldownTotal, int RejoinSeconds, string Rule,
	bool UniformRequired, int UniformTint, string UniformHue, IReadOnlyList<string> Loadout );

internal static class DrnJobDetailWire
{
	/// <summary>Seconds between two requests from one player.</summary>
	internal const double RequestInterval = 0.5;
	internal const int MaxLoadout = 8;

	private static string F( string value, int max ) => GameManager.ListingField( value, max );
	private static string N( long value ) => value.ToString( CultureInfo.InvariantCulture );

	/// <summary>One tab-separated line; the loadout is the last field, its paths joined by '|'.</summary>
	internal static string Pack( DrnJobDetail d ) => d is null ? "" : string.Join( "\t",
		F( d.Id, 64 ), F( d.Name, 48 ), N( (byte)d.Category ), F( d.Description, 160 ), N( d.Occupied ), N( d.Seats ), N( d.Salary ),
		N( (byte)d.Eligibility ), N( d.CooldownSeconds ), N( d.CooldownTotal ), N( d.RejoinSeconds ), F( d.Rule, 64 ),
		d.UniformRequired ? "1" : "0", N( d.UniformTint ), F( d.UniformHue, 32 ),
		string.Join( "|", (d.Loadout ?? Array.Empty<string>()).Take( MaxLoadout ).Select( p => F( p, 128 ).Replace( "|", "" ) ) ) );

	internal static DrnJobDetail Unpack( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > 2048 ) return null;
		var f = text.Split( '\t' );
		if ( f.Length != 16 ) return null;
		static bool I( string s, out int v ) => int.TryParse( s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v );
		if ( f[0].Length == 0 || !byte.TryParse( f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var category )
			|| !Enum.IsDefined( typeof( DrnJobCategory ), category )
			|| !I( f[4], out var occupied ) || !I( f[5], out var seats )
			|| !long.TryParse( f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var salary )
			|| !byte.TryParse( f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var eligibility )
			|| !Enum.IsDefined( typeof( DrnJobEligibility ), eligibility )
			|| !I( f[8], out var cooldown ) || !I( f[9], out var total ) || !I( f[10], out var rejoin )
			|| f[12] is not ("0" or "1") || !I( f[13], out var tint ) ) return null;
		var loadout = f[15].Split( '|', StringSplitOptions.RemoveEmptyEntries ).Take( MaxLoadout ).ToArray();
		return new DrnJobDetail( f[0], f[1], (DrnJobCategory)category, f[3], Math.Max( 0, occupied ), Math.Max( 0, seats ), Math.Max( 0, salary ),
			(DrnJobEligibility)eligibility, Math.Max( 0, cooldown ), Math.Max( 0, total ), Math.Max( 0, rejoin ), f[11],
			f[12] == "1", Math.Max( 0, tint ), f[14], loadout );
	}
}
