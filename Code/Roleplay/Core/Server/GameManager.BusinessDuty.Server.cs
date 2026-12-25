using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	// Jobs become business roles (Business-Plan): a role may name a job (BusinessRole.JobId, e.g. drn.courier). Going on duty
	// switches the member to that job through the ordinary job change (switch policy, rejoin waits, seat limits); going
	// off duty returns them to Citizen if they still hold it. A role without a job, a refused switch or a member who is
	// not spawned changes nothing but a private reply. Dedicated host only; the static event outlives a hotload, so it
	// is hooked once and always routes to the current host.
	private static bool businessDutyHooked;
	// Fire, quit, dismissal and ownership transfer can remove the role before its off-duty event.
	private readonly Dictionary<(string Business, long Account), string> dutyJobs = new();

	partial void HookBusinessDuty()
	{
		if ( !Application.IsDedicatedServer ) return;
		ReconcileBusinessLabels();
		if ( dutyJobChanges is null )
			Rp.Server.TryObserveJobChanges( Scene, "drn.business_duty", 0, OnDutyJobChanged, out dutyJobChanges );
		if ( businessDutyHooked ) return;
		Businesses.DutyChanged += OnBusinessDuty;
		businessDutyHooked = true;
	}

	// Disposed with the scene's business hooks (ReleaseBusinessHooks).
	private IDisposable dutyJobChanges;

	// A role is the member's job while they are on duty (Business-Plan section 2): taking up another job ends the shift, so
	// the last worker who leaves this way starts the NPC's grace period. So does returning to Citizen, by choice, a demotion
	// or being away. A shift's own job switch keeps that shift.
	private static void OnDutyJobChanged( JobChanged change )
	{
		if ( Current is not { } host || host.returningFromDuty || !Networking.IsHost || host.Scene != Game.ActiveScene
			|| host.businessBook is not { Loaded: true } book ) return;
		foreach ( var (id, _) in book.AllOnDuty().Where( d => d.Account == change.Account ).ToArray() )
		{
			if ( !BusinessBook.JobChangeEndsDuty( BusinessRoleJob( id, change.Account ), change.CurrentJobId ) ) continue;
			host.EndBusinessDuty( id, change.Account, RealTime.NowDouble, BusinessUnix );
			if ( host.OnlineAccount( change.Account ) is { } worker )
				host.Reply( worker, $"You changed jobs, so your shift at {book.Get( id )?.Name} ended." );
		}
	}

	// Duty itself returns a member to Citizen when a shift with a job ends, or when their role changes to one without a job.
	// That switch must not end the shift they keep.
	private bool returningFromDuty;

	/// <summary>True when an away worker's shift at <paramref name="id"/> should end (the duty sweep asks).</summary>
	private bool AwayFromDuty( string id, Connection worker, long account )
	{
		if ( !DrnActivitiesHost.IsAwayOnHost( worker ) || !sessions.TryGetValue( worker.Id, out var session )
			|| profiles.Get( worker.Id ) is not { } profile ) return false;
		return BusinessBook.AwayEndsDuty( BusinessRoleJob( id, account ), SessionJobId( profile, session ) );
	}

	private static void OnBusinessDuty( string id, long account, bool on )
	{
		if ( Current is not { } host || !Networking.IsHost || host.Scene != Game.ActiveScene ) return;
		host.OnBusinessDutyLabel( id, account, on );
		host.ApplyBusinessDuty( id, account, on );
	}

	/// <summary>The job id of the role <paramref name="account"/> holds at business <paramref name="id"/>, or null.</summary>
	private static string BusinessRoleJob( string id, long account )
	{
		if ( Businesses.Get( id ) is not { } record || account <= 0 ) return null;
		var roleId = record.Members?.FirstOrDefault( m => m.Account == account )?.RoleId;
		var role = roleId is not null ? record.Roles?.FirstOrDefault( r => r.Id == roleId )
			: record.Owner == account ? record.Roles?.Where( r => r.Rank == 0 ).FirstOrDefault() : null;
		return string.IsNullOrEmpty( role?.JobId ) ? null : role.JobId;
	}

	// Changing roles keeps the shift active. Only its current job mapping changes.
	private void RefreshBusinessDutyRole( string id, long account, string previous )
	{
		if ( !dutyLabels.TryGetValue( account, out var active ) || active != id ) return;
		var next = BusinessRoleJob( id, account );
		if ( previous == next ) return;
		if ( next is null || next == Rp.Jobs.GetCanonicalId( JobId.Citizen ) )
		{
			dutyJobs[(id, account)] = previous;
			ApplyBusinessDuty( id, account, false );
			return;
		}
		ApplyBusinessDuty( id, account, true );
	}

	private void ApplyBusinessDuty( string id, long account, bool on )
	{
		var key = (id, account);
		string jobId;
		if ( on )
		{
			jobId = BusinessRoleJob( id, account );
			dutyJobs[key] = jobId;
		}
		else if ( !dutyJobs.Remove( key, out jobId ) )
		{
			// A shift may predate the hotload that added the cache.
			jobId = BusinessRoleJob( id, account );
		}
		if ( admitting || string.IsNullOrEmpty( jobId ) ) return;
		if ( UniqueJobMember( account ) is not { } actor || !ProfileReady( actor ) || !sessions.TryGetValue( actor.Id, out var session ) )
			return;
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) || !RpConfig.Current.Enabled( "Jobs" ) ) return;
		var profile = profiles.Get( actor.Id );
		if ( profile is null ) return;
		var current = SessionJobId( profile, session );

		string reply;
		if ( !on )
		{
			// Off duty: only a member still holding the role's job goes back to Citizen.
			if ( current != jobId || !LiveWorker( actor ) ) return;
			// Leaving an older shift must not drop the same job held at the active business.
			if ( dutyLabels.TryGetValue( account, out var active ) && active != id && OnDutyAsJob( account, jobId ) ) return;
			returningFromDuty = true;
			try { reply = SwitchBuiltinJob( actor, profile, JobId.Citizen ); }
			finally { returningFromDuty = false; }
		}
		else if ( current == jobId ) return;
		else if ( !LiveWorker( actor ) ) reply = "On duty. Spawn to start your job.";
		else if ( jobId == Rp.Jobs.GetCanonicalId( JobId.Courier ) ) reply = SwitchBuiltinJob( actor, profile, JobId.Courier );
		else if ( jobId == Rp.Jobs.GetCanonicalId( JobId.Citizen ) ) return;
		else
		{
			admitting = cityDutyAdmission = true;
			try { reply = ApplyJob( actor, session, jobId, false ); }
			finally { admitting = cityDutyAdmission = false; }
		}
		if ( reply is not null && ProfileReady( actor ) && ReferenceEquals( sessions[actor.Id], session ) ) Reply( actor, reply );
	}

	private bool LiveWorker( Connection actor ) =>
		FindLivePlayer( actor ) is { } player && player.IsValid() && player.Health > 0 && IsCurrentPlayerData( player.PlayerData, actor );
}

public sealed partial class GameManager
{
	/// <summary>True while <paramref name="account"/> is on duty at the business they last went on duty for, in a role whose
	/// job is <paramref name="jobId"/>. City jobs hold only while this is true.</summary>
	private bool OnDutyAsJob( long account, string jobId ) =>
		dutyLabels.TryGetValue( account, out var business ) && UniqueJobMember( account ) is { } owner
		&& Businesses.IsOnDuty( owner, business ) && BusinessRoleJob( business, account ) == jobId;
}
