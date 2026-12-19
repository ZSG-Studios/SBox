#if SERVER
using System;
using System.Collections.Generic;
using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	// One page of the structured job listing. Read-only: no admission, seat or salary is reserved.
	private void SendJobListing( Connection caller, int page, Guid token )
	{
		if ( page is < 1 or > 999 || token == Guid.Empty || !Application.IsDedicatedServer || !Networking.IsHost
			|| admitting || !ProfileReady( caller ) || !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;

		void Answer( bool hasNext = false, string payload = "" )
		{
			if ( Current != this || !ProfileReady( caller ) || !ReferenceEquals( sessions[caller.Id], session )
				|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) || !Connection.All.Contains( caller ) ) return;
			using ( Rpc.FilterInclude( caller ) )
				ReceiveJobListing( caller.Id, token, page, hasNext, payload );
		}

		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) || !RpConfig.Current.Enabled( "Jobs" )
			|| JobCatalogStartup.For( Scene ) is not { } startup || startup.ActiveJobIds() is not { } approved )
		{
			Answer();
			return;
		}

		// Built-ins first, then approved addon jobs in catalogue order.
		var ids = new List<(string Id, string Name)> { ("drn.citizen", "Citizen") };
		if ( approved.Contains( "drn.courier" ) && IsBuiltinJobEnabled( JobId.Courier ) ) ids.Add( ("drn.courier", "Courier") );
		foreach ( var job in AddonJobCatalog.Current )
		{
			if ( job.Id is "drn.citizen" or "drn.courier" || !approved.Contains( job.Id )
				|| !Rp.Server.TryGetApprovedJob( Scene, job.Id, out _, out _ ) ) continue;
			ids.Add( (job.Id, job.DisplayName) );
		}

		var first = (page - 1) * JobListingPageSize;
		if ( first >= ids.Count )
		{
			Answer();
			return;
		}

		if ( RpConfig.Current.Enabled( "Economy" ) && !salaryLoadAttempted ) LoadSalaries( approved );
		var pay = RpConfig.Current.Enabled( "Economy" ) ? payPreview : null;
		var briefs = new JobBriefConfig();
		var described = briefs.TryReload( approved, out _ );

		// Built-in occupancy: count ready sessions currently holding that job.
		int CountHolding( string id )
		{
			var count = 0;
			foreach ( var connection in Connection.All )
				if ( TryReadSessionJob( connection, out var held ) && held == id ) count++;
			return count;
		}

		var rows = new List<string>( JobListingPageSize );
		for ( var i = first; i < ids.Count && rows.Count < JobListingPageSize; i++ )
		{
			var (id, name) = ids[i];
			int occupied, seats;
			if ( id is "drn.citizen" or "drn.courier" ) { occupied = CountHolding( id ); seats = 0; }
			else if ( !TryReadJobOccupancy( id, out occupied, out seats ) ) continue;
			var gross = pay is not null && pay.Salaries.TryGetAmount( id, approved, out var amount ) ? amount : 0;
			var description = described ? briefs.Get( id, false ) : null;
			rows.Add( $"{id}\t{ListingField( name, 48 )}\t{occupied}\t{seats}\t{gross}\t{ListingField( description, 160 )}" );
		}
		Answer( first + JobListingPageSize < ids.Count, string.Join( "\n", rows ) );
	}
}
#endif
