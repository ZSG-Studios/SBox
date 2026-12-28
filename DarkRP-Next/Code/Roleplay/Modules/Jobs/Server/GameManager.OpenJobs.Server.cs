using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private void ShowOpenJobs( Connection actor, int page, bool french = false )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( actor )
			|| Connection.Find( actor.Id ) != actor ) return;
		var session = sessions[actor.Id];
		var account = actor.SteamId.Value;
		bool CurrentReader() => Current == this && !admitting && actor.IsActive && actor.SteamId.Value == account
			&& ReferenceEquals( Connection.Find( actor.Id ), actor ) && Connection.All.Contains( actor )
			&& ProfileReady( actor ) && ReferenceEquals( sessions[actor.Id], session );
		var now = Time.NowDouble;
		if ( !CurrentReader() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() || !RpConfig.Current.Enabled( "Characters" ) ) return;

		var settings = RpConfig.Current;
		var enabled = settings.Enabled( "Jobs" );
		var startup = JobCatalogStartup.For( Scene );
		var catalog = AddonJobCatalog.Current;
		bool CurrentSource() => CurrentReader() && ReferenceEquals( settings, RpConfig.Current )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Jobs" ) == enabled
			&& ReferenceEquals( startup, JobCatalogStartup.For( Scene ) ) && ReferenceEquals( catalog, AddonJobCatalog.Current );
		var message = enabled ? OpenJobPage( page, french ) : (french ? "Les métiers sont désactivés." : "Jobs are disabled.");
		// Seat changes can shift the page even when the catalog is unchanged.
		ReplyIfCurrent( actor, message, () => CurrentSource()
			&& (!enabled || (OpenJobPage( page, french ) == message && CurrentSource())) );
	}

	private Dictionary<string, int> CountOpenJobOccupants()
	{
		// Count only uninterrupted approvals. A free seat is not an admission decision.
		var seats = new Dictionary<string, int>( StringComparer.Ordinal );
		foreach ( var session in sessions.Values )
		{
			if ( session.ActiveCustomJob is { } id )
				seats[id] = seats.GetValueOrDefault( id ) + 1;
		}
		return seats;
	}

	private string OpenJobPage( int page, bool french )
	{
		const int size = 4;
		if ( page < 1 || page > int.MaxValue / size ) return french ? "Page invalide. Utilisez rp_open_jobs 1." : "Use rp_open_jobs 1 to browse.";

		var seats = CountOpenJobOccupants();
		var skip = (page - 1) * size;
		var lines = new List<string>( size + 1 );
		foreach ( var item in AddonJobCatalog.Current )
		{
			if ( !Rp.Server.TryGetApprovedJob( Scene, item.Id, out var job, out var limit ) ) continue;
			var occupied = seats.GetValueOrDefault( job.Id );
			if ( occupied >= limit || skip-- > 0 ) continue;
			if ( lines.Count == size )
			{
				lines.Add( french ? $"Page suivante : rp_open_jobs {page + 1}" : $"Next page: rp_open_jobs {page + 1}" );
				break;
			}
			lines.Add( $"{job.DisplayName} ({occupied}/{limit}) — rp_job {job.Id}" );
		}

		return lines.Count == 0 ? (french ? "Aucun métier optionnel avec une place libre sur cette page." : "No open optional jobs on this page.") : string.Join( "\n", lines );
	}
}
