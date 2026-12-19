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

	partial void HookBusinessDuty()
	{
		if ( !Application.IsDedicatedServer ) return;
		ReconcileBusinessLabels();
		if ( businessDutyHooked ) return;
		Businesses.DutyChanged += OnBusinessDuty;
		businessDutyHooked = true;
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

	private void ApplyBusinessDuty( string id, long account, bool on )
	{
		if ( admitting || BusinessRoleJob( id, account ) is not { } jobId ) return;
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
			reply = SwitchBuiltinJob( actor, profile, JobId.Citizen );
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
