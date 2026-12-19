using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	/// <summary>Set by city government: true when the actor may detain and release as police on duty. Null means staff only.</summary>
	private Func<Connection, bool> CustodyDeputy { get; set; }

	// Caller must resolve the target on the host and commit synchronously after this check.
	private bool CanStartCustody( Connection actor, Connection target, CustodyPolicy policy )
	{
		const string capability = "drn.custody.detain";
		if ( policy is null || !CustodyParticipantsReady( actor, target, capability ) ) return false;

		var settings = RpConfig.Current;
		var source = sessions[actor.Id];
		var destination = sessions[target.Id];
		// An addon veto can reload roles or replace a session before it returns.
		return CustodyAdmissionRules.CanDetain( Scene, actor, target, policy.DurationSeconds )
			&& CustodyParticipantsReady( actor, target, capability )
			&& ReferenceEquals( settings, RpConfig.Current )
			&& sessions[actor.Id] == source && sessions[target.Id] == destination;
	}

	// Automatic expiry and recovery never depend on a staff member being present.
	private bool CanReleaseCustody( Connection actor, Connection target ) =>
		CustodyParticipantsReady( actor, target, "drn.custody.release" );

	private bool CustodyParticipantsReady( Connection actor, Connection target, string capability )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || Current != this
			|| Scene != Game.ActiveScene || !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor
			|| !CurrentParticipant( actor ) || !CurrentParticipant( target )
			|| actor.SteamId.Value == target.SteamId.Value ) return false;

		// Staff need Moderation and the capability; police on duty (government's deputy rule) need neither.
		return RpConfig.Current is { } settings && settings.Enabled( "Characters" ) && settings.Enabled( "Custody" )
			&& ((settings.Enabled( "Moderation" ) && Rp.Server.HasStaffCapability( actor, capability ))
				|| CustodyDeputy?.Invoke( actor ) == true);

		bool CurrentParticipant( Connection player ) => ProfileReady( player )
			&& ReferenceEquals( Connection.Find( player.Id ), player ) && Connection.All.Contains( player );
	}
}

