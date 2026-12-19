using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Reads the host's case reply text for the staff Reports queue, kept free of UI so tests can pin it.
/// Format (GameManager.Reports.Server SendReportReview):
/// "{heading}\nID {id:N}\nFrom {reporter}  •  About {target}\nReason: {reason}", then optional note lines
/// ("Clarification pending.", "Claim remaining: Ns | Renewal available", …). Unknown lines become notes.
/// </summary>
internal static class DrnStaffCaseText
{
	internal sealed record CaseView( string Id, string Heading, long Reporter, long Target, string Reason,
		IReadOnlyList<string> Notes, bool Mine, bool TakenByOther, bool CanRenew );

	/// <summary>Non-empty trimmed lines of a reply.</summary>
	internal static string[] Lines( string message ) =>
		(message ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries );

	/// <summary>"#" and the first eight characters of a report ID.</summary>
	internal static string Short( string id ) => id is { Length: >= 8 } ? $"#{id[..8]}" : id;

	/// <summary>The case, or null for empty text. Mine: "Claimed by you", a "My claimed …" / "My claims …" heading or a claim-remaining line; French forms too.</summary>
	internal static CaseView Parse( string id, string[] lines )
	{
		if ( lines == null || lines.Length == 0 ) return null;
		var heading = lines[0];
		long reporter = 0, target = 0;
		string reason = null;
		var notes = new List<string>();
		foreach ( var line in lines.Skip( 1 ) )
		{
			if ( line.StartsWith( "ID ", StringComparison.Ordinal ) ) continue;
			if ( People( line ) is { } parts )
			{
				long.TryParse( parts[0].Trim().TrimEnd( '•' ).Trim(), out reporter );
				long.TryParse( parts[1].Trim(), out target );
				continue;
			}
			if ( reason == null && line.StartsWith( "Reason: ", StringComparison.Ordinal ) ) { reason = line[8..]; continue; }
			if ( reason == null && line.StartsWith( "Motif : ", StringComparison.Ordinal ) ) { reason = line[8..]; continue; }
			notes.Add( line );
		}
		var mine = heading.Contains( "Claimed by you", StringComparison.Ordinal ) || heading.Contains( "Pris en charge par vous", StringComparison.Ordinal )
			|| heading.StartsWith( "My claimed", StringComparison.Ordinal ) || heading.StartsWith( "My claims", StringComparison.Ordinal )
			|| heading.StartsWith( "Mes signalements", StringComparison.Ordinal )
			|| notes.Any( n => n.StartsWith( "Claim remaining", StringComparison.Ordinal ) || n.StartsWith( "Prise en charge :", StringComparison.Ordinal ) );
		var other = !mine && (heading.Contains( "Already claimed", StringComparison.Ordinal ) || heading.Contains( "Déjà pris en charge", StringComparison.Ordinal ));
		var renew = notes.Any( n => n.Contains( "Renewal available", StringComparison.Ordinal ) || n.Contains( "Renouvellement disponible", StringComparison.Ordinal ) );
		return new CaseView( id, heading, reporter, target, reason ?? "", notes, mine, other, renew );
	}

	/// <summary>The rows of a case trail reply ("Report trail p/n" or "Historique du signalement p/n", then rows),
	/// an empty array for "no actions", or null when the text is not a trail reply.</summary>
	internal static string[] Trail( string message )
	{
		var lines = Lines( message );
		if ( lines.Length == 0 ) return null;
		if ( lines[0].StartsWith( "No report actions on this page.", StringComparison.Ordinal ) ||
			lines[0].StartsWith( "Aucune action sur cette page.", StringComparison.Ordinal ) ) return Array.Empty<string>();
		if ( !lines[0].StartsWith( "Report trail ", StringComparison.Ordinal ) &&
			!lines[0].StartsWith( "Historique du signalement ", StringComparison.Ordinal ) ) return null;
		return lines.Skip( 1 ).ToArray();
	}

	/// <summary>One trail row or case note for display: its " | " parts without the report ID, joined with " · " ("Claimed · 312s ago", "Claim remaining: 412s · Renewal available").</summary>
	internal static string TrailText( string row ) =>
		string.Join( " · ", (row ?? "").Split( " | " ).Select( p => p.Trim() )
			.Where( p => p.Length > 0 && !(p.Length == 32 && Guid.TryParseExact( p, "N", out _ )) ) );

	// "From {reporter}  •  About {target}" or, in French, "De {reporter}  •  À propos de {target}".
	private static string[] People( string line )
	{
		if ( line.StartsWith( "From ", StringComparison.Ordinal ) && line.Contains( "About ", StringComparison.Ordinal ) )
			return line[5..].Split( "About ", 2 );
		if ( line.StartsWith( "De ", StringComparison.Ordinal ) && line.Contains( "À propos de ", StringComparison.Ordinal ) )
			return line[3..].Split( "À propos de ", 2 );
		return null;
	}
}
