using DarkRPNext;

// Editor dev session for U4-02 job detail (see DrnDevSession). Answers from the dev session's test jobs
// (GameManager.DevSession.Jobs.cs) through the same reply RPC and codec as the host. Never compiled with SERVER and
// inert unless DrnDevSession.Active. Each test job shows a different state so every one can be seen:
// medic eligible with a uniform and loadout, mechanic on cooldown, chef requirement, guard full, taxi return delay.
public sealed partial class GameManager
{
#if !SERVER
	private double devJobDetailNext;

	partial void DevJobDetail( Connection caller, string jobId, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		var now = RealTime.NowDouble;
		DrnJobDetail detail = null;
		var status = DrnJobDetailStatus.Ok;
		if ( now < devJobDetailNext ) status = DrnJobDetailStatus.Busy;
		else
		{
			devJobDetailNext = now + DrnJobDetailWire.RequestInterval;
			detail = DevJobDetailFor( dev, jobId );
			if ( detail is null ) status = DrnJobDetailStatus.Unavailable;
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveJobDetail( Connection.Local.Id, request, (byte)status, DrnJobDetailWire.Pack( detail ) );
	}

	private DrnJobDetail DevJobDetailFor( DevProfile dev, string id )
	{
		const int total = 60;
		if ( id == "drn.citizen" )
			return new( id, "Citizen", DrnJobCategory.Citizen, "The default job.", dev.JobId == id ? 1 : 0, 0, DevCitizenGross,
				dev.JobId == id ? DrnJobEligibility.Current : DrnJobEligibility.Eligible, 0, total, 0, "", false, 0, "", Array.Empty<string>() );
		var job = devJobs.FirstOrDefault( j => j.Id == id );
		if ( job is null ) return null;
		var occupied = DevOccupied( dev, job );
		var (eligibility, cooldown, rejoin, rule) = id switch
		{
			_ when dev.JobId == id => (DrnJobEligibility.Current, 0, 0, ""),
			"dev.mechanic" => (DrnJobEligibility.Cooldown, 42, 0, ""),
			"dev.chef" => (DrnJobEligibility.Requirement, 0, 0, "dev.food_permit"),
			"dev.guard" => (DrnJobEligibility.Full, 0, 0, ""),
			"dev.taxi" => (DrnJobEligibility.RejoinWait, 0, 95, ""),
			_ => (DrnJobEligibility.Eligible, 0, 0, "")
		};
		if ( eligibility == DrnJobEligibility.Full ) occupied = job.Seats;
		var medic = id == "dev.medic";
		return new( id, job.English, DrnJobCategory.Addon, job.Description, occupied, job.Seats, job.Gross, eligibility, cooldown, total,
			rejoin, rule, medic, medic ? 1 : 0, medic ? "sky_blue" : "",
			medic ? new[] { "weapons/crowbar/crowbar.prefab" } : Array.Empty<string>() );
	}
#endif
}
