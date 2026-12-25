using DarkRPNext;
using System;
using System.Linq;

// Editor dev session: job list, job application and leaving a job (see GameManager.DevSession.cs).
// Answers the host's own requests from a fixed test catalogue in memory. Never compiled with SERVER,
// inert unless DrnDevSession.Active, and the dedicated host's handlers are untouched.
public sealed partial class GameManager
{
#if !SERVER
	private sealed record DevJob( string Id, string English, string French, int Seats, long Gross, string Description );

	// Test jobs. IDs are namespaced like addon jobs so the F4 listing and apply flow parse them unchanged.
	private static readonly DevJob[] devJobs =
	{
		new( "dev.medic", "Medic", "Médecin", 4, 220, "Heal injured citizens." ),
		new( "dev.mechanic", "Mechanic", "Mécanicien", 3, 190, "Repair vehicles." ),
		new( "dev.chef", "Chef", "Cuisinier", 2, 170, "Cook meals." ),
		new( "dev.guard", "Security guard", "Agent de sécurité", 1, 240, "Guard a building." ),
		new( "dev.taxi", "Taxi driver", "Chauffeur de taxi", 5, 160, "Drive passengers." ),
	};

	private const long DevCitizenGross = 150;

	// A stand-in holds the only Security guard seat, so the job reads 1/1 and applying is refused as a full job is on a host.
	private const string DevFullJob = "dev.guard";

	private static int DevOccupied( DevProfile dev, DevJob job ) => (dev.JobId == job.Id ? 1 : 0) + (job.Id == DevFullJob ? 1 : 0);

	/// <summary>Editor dev session only: set the test wallet, then resend the HUD economy as a host does after a change.</summary>
	[ConCmd( "rp_dev_wallet", Help = "Editor dev session only: set the test wallet, 0-10000000 (starts at 2500)." )]
	public static void DevSetWallet( int amount ) => Current?.DevWallet( amount );

	private void DevWallet( int amount )
	{
		if ( DevSessionFor( Connection.Local ) is not { } dev )
		{
			Log.Info( "rp_dev_wallet works only in the editor with rp_dev_session 1." );
			return;
		}
		dev.Wallet = Math.Clamp( amount, 0, 10_000_000 );
		DevPushJob( dev, Player.FindLocalPlayer() );
		Log.Info( $"Dev wallet set to ${dev.Wallet}." );
	}

	// Hooks declared beside the host RPCs; the caller is read here, inside the same RPC call.
	partial void DevJobRequestHook( string id, bool applicationOnly ) => DevJobRequest( Rpc.Caller, id, applicationOnly );
	partial void DevRoleplayRequest( string action ) => DevRoleplay( Rpc.Caller, action );
	partial void DevJobListingRequest( int page, Guid token ) => DevJobListing( Rpc.Caller, page, token );

	/// <summary>Structured listing in the host's row format: Citizen first, then the test jobs.</summary>
	private void DevJobListing( Connection caller, int page, Guid token )
	{
		if ( DevSessionFor( caller ) is not { } dev || page is < 1 or > 999 || token == Guid.Empty || !DevPaced( dev ) ) return;
		var rows = new[] { $"drn.citizen\tCitizen\t{(dev.JobId == "drn.citizen" ? 1 : 0)}\t0\t{DevCitizenGross}\tThe default job." }
			.Concat( devJobs.Select( j => $"{j.Id}\t{j.English}\t{DevOccupied( dev, j )}\t{j.Seats}\t{j.Gross}\t{j.Description}" ) )
			.ToArray();
		var first = (page - 1) * JobListingPageSize;
		var payload = string.Join( "\n", rows.Skip( first ).Take( JobListingPageSize ) );
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveJobListing( Connection.Local.Id, token, page, first + JobListingPageSize < rows.Length, payload );
	}

	// The same per-request pacing a dedicated host applies (0.25 s).
	private bool DevPaced( DevProfile dev )
	{
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < dev.NextRequest ) return false;
		dev.NextRequest = now + 0.25;
		return true;
	}

	// A private reply, in the host's "job | $wallet | message" form, through the normal private reply path.
	private void DevReply( DevProfile dev, string message )
	{
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveRoleplay( Connection.Local.Id, dev.Ticket, $"{dev.JobEnglish} | {DrnMoney.Text( dev.Wallet )} | {message}" );
	}

	/// <summary>Same layout as the host's job page: four rows, then a next-page line.</summary>
	private static string DevJobPage( DevProfile dev, int page )
	{
		const int size = 4;
		if ( page < 1 || page > int.MaxValue / size ) return "Use rp_job 1 to browse.";
		var rows = devJobs.Skip( (page - 1) * size ).Take( size + 1 ).ToArray();
		if ( rows.Length == 0 ) return "No optional jobs on this page.";
		var lines = rows.Take( size ).Select( j => $"{j.English} ({DevOccupied( dev, j )}/{j.Seats}) — rp_job {j.Id}" ).ToList();
		if ( rows.Length > size ) lines.Add( $"Next page: rp_job {page + 1}" );
		return string.Join( "\n", lines );
	}

	private void DevJobRequest( Connection caller, string id, bool applicationOnly )
	{
		if ( DevSessionFor( caller ) is not { } dev || id is null || id.Length > 65 || !DevPaced( dev ) ) return;
		if ( !applicationOnly && (id.Length == 0 || int.TryParse( id, out _ )) )
		{
			DevReply( dev, DevJobPage( dev, id.Length == 0 ? 1 : int.Parse( id ) ) );
			return;
		}
		var job = devJobs.FirstOrDefault( j => j.Id == id );
		var pawn = Player.FindLocalPlayer();
		if ( job is null ) { DevReply( dev, "Job unavailable. Use rp_job to check openings." ); return; }
		if ( dev.JobId == job.Id ) { DevReply( dev, "Already employed here." ); return; }
		if ( DevOccupied( dev, job ) >= job.Seats ) { DevReply( dev, "Job unavailable. Use rp_job to check openings." ); return; }
		if ( !pawn.IsValid() || !(pawn.Health > 0) ) { DevReply( dev, "Spawn before applying." ); return; }
		DevSetJob( dev, pawn, job.Id, job.English, job.French, job.Gross );
		DevReply( dev, $"Joined {job.English}. Use rp citizen to leave." );
	}

	private void DevSetJob( DevProfile dev, Player pawn, string id, string english, string french, long gross )
	{
		dev.JobId = id;
		dev.JobEnglish = english;
		dev.JobFrench = french;
		dev.Gross = gross;
		dev.RoleChange++;
		// Revision first: the title and HUD economy bind to the current LocalJobRevision when they arrive.
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveJobRevision( Connection.Local.Id );
		DevPushJob( dev, pawn );
	}

	/// <summary>Handles "rp citizen" and "rp status"; other actions answer that the dev session does not cover them.</summary>
	private void DevRoleplay( Connection caller, string action )
	{
		if ( DevSessionFor( caller ) is not { } dev || action is not { Length: <= 64 } || !DevPaced( dev ) ) return;
		var pawn = Player.FindLocalPlayer();
		switch ( action )
		{
			case "citizen":
				if ( dev.JobId == "drn.citizen" ) { DevReply( dev, "Already employed here." ); return; }
				if ( !pawn.IsValid() || !(pawn.Health > 0) ) { DevReply( dev, "Spawn before working." ); return; }
				DevSetJob( dev, pawn, "drn.citizen", "Citizen", "Citoyen", DevCitizenGross );
				DevReply( dev, "Back to Citizen." );
				return;
			case "status":
				DevReply( dev, $"Salary {DrnMoney.Text( dev.Gross )} every {dev.Interval}s." );
				return;
			default:
				DevReply( dev, $"\"rp {action}\" is not answered in the editor dev session." );
				return;
		}
	}
#endif
}
