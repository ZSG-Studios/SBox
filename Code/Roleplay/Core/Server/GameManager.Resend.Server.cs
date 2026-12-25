using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

// A world load, like a reconnect, gives a client a new scene that knows nothing, while the host keeps its systems and
// with them the records of what each player was already told. Everything the host sends only on a change or a spawn is
// sent again from here, once, to its owner alone, each time a player becomes active. The join event runs before a new
// client is told it is in, and drops what arrives until then, so it only queues: the next frame sends.
//
// All of it goes in one frame, ending with a marker (GameManager.JoinState.cs) the client can wait for.
//
// Sent again from here: cash and bank, wage and job title, pay timer, party with members and their cash, businesses
// and contracts seen by staff, service jobs, medical state, hotbar availability, courier destination, food, water and
// stamina rules, mail and chat channels, voice range, the others' away marks and emotes. Voice listeners are sent again
// from DrnStaffAdmin.OnActive.
// Not sent from here because the client asks by itself: inventory and hotbar layout, government status (custody,
// wanted, licences, emergency), objective, staff and build rights (synced or asked), property, rent and shares, city and
// law pages.
public sealed partial class GameManager
{
	private readonly List<Connection> resendDue = new();

	private readonly Dictionary<Guid, double> joinAskNext = new();

	partial void ResendPrivateState( Connection owner ) => resendDue.Add( owner );

	// A client that has not had the marker asks: queue it all again, at most five times a second.
	private void JoinStateOnHost( Connection caller )
	{
		if ( caller is null || !ProfileReady( caller ) || resendDue.Contains( caller )
			|| joinAskNext.TryGetValue( caller.Id, out var next ) && Time.NowDouble < next ) return;
		foreach ( var gone in joinAskNext.Keys.Where( x => !sessions.ContainsKey( x ) ).ToArray() ) joinAskNext.Remove( gone );
		joinAskNext[caller.Id] = Time.NowDouble + 0.2;
		ResendPrivateState( caller );
	}

	partial void AdvanceResend()
	{
		if ( resendDue.Count == 0 ) return;
		var due = resendDue.ToArray();
		resendDue.Clear();
		foreach ( var owner in due ) SendPrivateState( owner );
	}

	private void SendPrivateState( Connection owner )
	{
		if ( !ProfileReady( owner ) || !sessions.TryGetValue( owner.Id, out var session ) ) return;
		// Forget what was sent, then send it all now rather than at each tick's next turn.
		bankPushed.Remove( owner.Id );
		payClockSent.Remove( owner.Id );
		businessPushed.Remove( owner.Id );
		servicesPushed.Remove( owner.Id );
		medicalPushed.Remove( MedicalAccount( owner ) );
		partyPushed.Remove( owner.Id );
		medicalNextPush = 0;
		if ( session.Survival is { } survival ) survival.RulesSent = false;
		session.PushedAvailability = null;
		session.PushedLayoutRevision = -1;
		session.ShownRoute = Guid.Empty;
		var pawn = FindLivePlayer( owner );
		try
		{
			PushBankBalances( owner );
			// The job title and pay otherwise go out on spawn: before a new client listens, and never for a loaded pawn.
			if ( pawn.IsValid() )
			{
				if ( CurrentApplicant( owner, session ) && ReferenceEquals( UniqueJobMember( owner.SteamId.Value ), owner ) )
					TrySendJobTitle( owner, session, SessionJobId( profiles.Get( owner.Id ), session ), pawn, changed: false );
				PublishHudEconomy( owner );
			}
			PushPayClocks();
			if ( session.Survival is { } state && session.Needs is { } needsHandle )
				PushSurvivalState( owner, needsHandle, state, Time.NowDouble, false, true, true );
			if ( session.Equipment is not null ) SendEquipmentUpdate( owner, session, Guid.Empty, "" );
			PushShortcutAvailability( owner, session );
			PushPartyState( owner );
			PushMyBusinesses( owner, BusinessUnix );
			PushServices( owner, true );
			PublishCourierGuide( owner );
			DrnCommsHost.Current?.Forget( owner.Id );
			DrnActivitiesHost.Current?.Reintroduce( owner.Id );
		}
		catch ( Exception ) { Log.Warning( "Private state resend unavailable." ); }
		// Last, so that everything above has arrived when the client reads it. Sent even after a failure: the arrival
		// screen waits for it. Not before there is a body: title and pay need one, and the client asks once it has it.
		finally
		{
			if ( pawn.IsValid() )
				using ( Rpc.FilterInclude( owner ) )
					ReceiveJoinState( owner.Id );
		}
	}
}
