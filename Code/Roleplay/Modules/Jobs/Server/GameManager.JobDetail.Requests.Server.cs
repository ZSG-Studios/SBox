using DarkRPNext;
using DarkRPNext.Api;

// U4-02 job detail on the host (Server APIs). Read-only: the same checks ApplyJob runs (GameManager.AddonJobs.Server.cs),
// in the same order, with nothing reserved, committed or pruned. Two requests a second per player; the reply goes only
// to the caller.
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, double> jobDetailNextRequest = new();

	private void JobDetailOnHost( Connection caller, string jobId, Guid request )
	{
		if ( request == Guid.Empty || caller is null ) return;
		void Send( DrnJobDetailStatus status, DrnJobDetail detail = null )
		{
			using ( Rpc.FilterInclude( caller ) ) ReceiveJobDetail( caller.Id, request, (byte)status, DrnJobDetailWire.Pack( detail ) );
		}
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || !ProfileReady( caller ) || !caller.IsActive
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) || jobId is not { Length: > 0 and <= 64 } )
		{
			Send( DrnJobDetailStatus.Unavailable );
			return;
		}
		var now = RealTime.NowDouble;
		if ( jobDetailNextRequest.TryGetValue( caller.Id, out var next ) && now < next )
		{
			Send( DrnJobDetailStatus.Busy );
			return;
		}
		if ( jobDetailNextRequest.Count > 256 )
			foreach ( var stale in jobDetailNextRequest.Where( x => x.Value <= now ).Select( x => x.Key ).ToArray() ) jobDetailNextRequest.Remove( stale );
		jobDetailNextRequest[caller.Id] = now + DrnJobDetailWire.RequestInterval;

		var detail = BuildJobDetail( caller, jobId, now );
		Send( detail is null ? DrnJobDetailStatus.Unavailable : DrnJobDetailStatus.Ok, detail );
	}

	private DrnJobDetail BuildJobDetail( Connection caller, string id, double now )
	{
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) || !RpConfig.Current.Enabled( "Jobs" )
			|| JobCatalogStartup.For( Scene ) is not { } startup || startup.ActiveJobIds() is not { } approved ) return null;
		var settings = RpConfig.Current;
		var profile = Accounts.Get( caller.Id );
		if ( profile is null || !sessions.TryGetValue( caller.Id, out var session ) ) return null;

		// Identity and seats, as the listing shows them.
		DrnJobCategory category;
		string name;
		int occupied, seats;
		if ( id == "drn.citizen" ) { category = DrnJobCategory.Citizen; name = "Citizen"; occupied = CountHoldingJob( id ); seats = 0; }
		else if ( id == "drn.courier" )
		{
			if ( !approved.Contains( id ) || !IsBuiltinJobEnabled( JobId.Courier ) ) return null;
			category = DrnJobCategory.BuiltIn; name = "Courier"; occupied = CountHoldingJob( id ); seats = 0;
		}
		else
		{
			if ( !AddonMetadata.ValidId( id ) || !approved.Contains( id ) || !Rp.Server.TryGetApprovedJob( Scene, id, out var job, out _ )
				|| !TryReadJobOccupancy( id, out occupied, out seats ) ) return null;
			var city = CityJobs.Find( id );
			category = city is not null ? DrnJobCategory.City : DrnJobCategory.Addon;
			name = city?.Title ?? job.DisplayName;
		}

		if ( settings.Enabled( "Economy" ) && !salaryLoadAttempted ) LoadSalaries( approved );
		var pay = settings.Enabled( "Economy" ) ? payPreview : null;
		var salary = pay is not null && pay.Salaries.TryGetAmount( id, approved, out var amount ) ? amount : 0;
		var briefs = new JobBriefConfig();
		var described = briefs.TryReload( approved, out _ );
		var description = described ? briefs.Get( id, false ) : null;
		if ( id == "drn.citizen" && string.IsNullOrEmpty( description ) ) description = "The default job.";

		// Uniform: a city job's tint, or a brief with UniformRequired; only when that tint can be worn here.
		int? configured = CityJobs.Find( id )?.Tint;
		if ( configured is null && described && id is not ("drn.citizen" or "drn.courier") && briefs.GetUniformRequired( id ) )
			configured = briefs.GetSuggestedTint( id );
		var uniform = AllowedUniformTint( settings, configured );

		// Cooldown and return delay, read without pruning.
		if ( !switchLoadAttempted ) LoadJobSwitches();
		var clock = double.IsFinite( now ) && now >= 0;
		double? elapsed = lastJobAdmission.TryGetValue( profile.Account, out var last ) ? now - last : null;
		var cooldown = id == "drn.citizen" || !clock ? 0 : jobSwitches.Current.RemainingSeconds( elapsed ) ?? 0;
		var rejoin = clock ? Math.Max( 0, JobRejoinWait( profile.Account, id, now, prune: false ) ) : 0;

		// Eligibility, first reason in ApplyJob's order.
		string rule = "";
		var held = TryReadSessionJob( caller, out var current ) ? current : null;
		var pawn = FindLivePlayer( caller );
		var eligibility = DrnJobEligibility.Eligible;
		if ( held == id ) eligibility = DrnJobEligibility.Current;
		else if ( category == DrnJobCategory.City ) eligibility = DrnJobEligibility.BusinessDuty;
		else if ( id != "drn.citizen" && session.CustomJob is not null && session.ActiveCustomJob is null ) eligibility = DrnJobEligibility.Unavailable;
		else if ( id != "drn.citizen" && (!pawn.IsValid() || !(pawn.Health > 0) || !IsCurrentPlayerData( pawn.PlayerData, caller )) )
			eligibility = DrnJobEligibility.NotAlive;
		else if ( rejoin > 0 ) eligibility = DrnJobEligibility.RejoinWait;
		else if ( seats > 0 && occupied >= seats ) eligibility = DrnJobEligibility.Full;
		else if ( category == DrnJobCategory.Addon && !Rp.Server.CanEnterJob( Scene, caller, id, occupied, out var denial ) )
		{
			eligibility = denial is { } d ? DrnJobEligibility.Requirement : DrnJobEligibility.Unavailable;
			rule = denial?.RuleId ?? "";
		}
		else if ( cooldown > 0 || (id != "drn.citizen" && !jobSwitches.Current.CanSwitch( id, elapsed )) ) eligibility = DrnJobEligibility.Cooldown;

		return new DrnJobDetail( id, name, category, description ?? "", occupied, seats, salary, eligibility, cooldown,
			jobSwitches.Current.CooldownSeconds, rejoin, rule, uniform is not null, uniform?.Id ?? 0, uniform?.Hue ?? "",
			JobLoadout( id ) );
	}

	private int CountHoldingJob( string id )
	{
		var count = 0;
		foreach ( var connection in Connection.All )
			if ( TryReadSessionJob( connection, out var held ) && held == id ) count++;
		return count;
	}
}
