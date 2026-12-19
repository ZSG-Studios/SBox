using DarkRPNext;

public sealed partial class GameManager
{
	private CustodyTransitions custodyState;
	private bool advancingCustody;
	private double nextExitRetry;

	private bool CustodyHostReady() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& Current == this && Scene == Game.ActiveScene && Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor;

	// Expiry is independent of staff presence, module reloads and the target's connection.
	private void AdvanceCustody()
	{
		if ( advancingCustody || custodyState is not { } state || !CustodyHostReady() ) return;
		advancingCustody = true;
		try
		{
			var now = RealTime.NowDouble;
			if ( !state.TryAdvance( now, out var expired ) || !CustodyHostReady()
				|| !ReferenceEquals( state, custodyState ) || (expired.Count == 0 && now < nextExitRetry) ) return;
			nextExitRetry = now + 1;

			// A reconnect uses the account's original pending token. Never save a connection for a retry.
			foreach ( var (id, session) in sessions.ToArray() )
			{
				if ( !CustodyHostReady() || !ReferenceEquals( state, custodyState ) ) return;
				var target = session.Owner;
				if ( sessions.GetValueOrDefault( id ) != session || !ProfileReady( target )
					|| !ReferenceEquals( Connection.Find( id ), target ) || !Connection.All.Contains( target )
					|| !state.TryGetPendingRecovery( target.SteamId.Value, out _ ) ) continue;
				TryRecoverCustodyExit( state, target );
			}
		}
		finally { advancingCustody = false; }
	}

	// The host must supply the exact timer it observed for this request. Ending a timer
	// never depends on immediate placement. A failed exit remains queued for recovery.
	private bool TryReleaseCustody( Connection actor, Connection target, Guid expectedToken )
	{
		if ( advancingCustody || custodyState is not { } state || expectedToken == Guid.Empty
			|| !CustodyHostReady() || actor is null || target is null
			|| !sessions.TryGetValue( actor.Id, out var source )
			|| !sessions.TryGetValue( target.Id, out var recipient ) ) return false;

		advancingCustody = true;
		try
		{
			var now = RealTime.NowDouble;
			var account = target.SteamId.Value;
			if ( !state.TryAdvance( now, out _ ) || !ReferenceEquals( state, custodyState )
				|| !state.TryRead( account, now, out var timer ) || timer?.Token != expectedToken
				|| !CanReleaseCustody( actor, target ) || target.SteamId.Value != account
				|| sessions.GetValueOrDefault( actor.Id ) != source || sessions.GetValueOrDefault( target.Id ) != recipient
				|| !ReferenceEquals( state, custodyState ) ) return false;

			// Expiration observers may advance the clock during TryAdvance. The
			// ledger commits against its sampled timestamp only while still active.
			var checkedAt = RealTime.NowDouble;
			if ( !(checkedAt >= now && checkedAt < timer.Value.ExpiresAt)
				|| !state.TryCommitRelease( account, expectedToken, now ) ) return false;

			nextExitRetry = 0;
			return true;
		}
		finally { advancingCustody = false; }
	}

	// Resolve again after respawn callbacks. A pose is not evidence of arrival.
	// Never renew a timer on reconnect or send an expired account back to detention.
	private bool TryCustodySpawn( Connection target, out Transform destination )
	{
		destination = default;
		if ( advancingCustody || custodyState is not { } state || !CustodyHostReady() || target is null
			|| !sessions.TryGetValue( target.Id, out var session ) ) return false;

		var account = target.SteamId.Value;
		bool CurrentTarget() => CustodyHostReady() && ReferenceEquals( state, custodyState )
			&& sessions.GetValueOrDefault( target.Id ) == session && ProfileReady( target )
			&& ReferenceEquals( Connection.Find( target.Id ), target ) && Connection.All.Contains( target )
			&& target.SteamId.Value == account;

		advancingCustody = true;
		try
		{
			var now = RealTime.NowDouble;
			if ( !CurrentTarget() || !state.TryAdvance( now, out _ ) || !CurrentTarget()
				|| !state.TryRead( account, now, out var timer ) ) return false;

			if ( timer is null )
			{
				if ( !state.TryGetPendingRecovery( account, out var token )
					|| !TryRecoveryDestination( target, out var exit ) || !CurrentTarget()
					|| !state.TryGetPendingRecovery( account, out var pending ) || pending != token ) return false;
				destination = exit;
				return true;
			}

			var settings = RpConfig.Current;
			var map = CurrentCustodyMap();
			if ( map is null || settings?.Enabled( "Custody" ) != true || !settings.Enabled( "Characters" )
				|| !settings.Enabled( "Moderation" ) || !TryCustodyPlacements( out var pose, target ) || !CurrentTarget()
				|| !ReferenceEquals( settings, RpConfig.Current ) || CurrentCustodyMap() != map
				|| !state.TryRead( account, now, out var current ) || current != timer ) return false;
			var checkedAt = RealTime.NowDouble;
			if ( !(checkedAt >= now && checkedAt < timer.Value.ExpiresAt) ) return false;

			destination = pose;
			return true;
		}
		finally { advancingCustody = false; }
	}

	private void CloseCustody()
	{
		CustodyMapGeneration = null;
		custodyState?.Dispose();
		custodyState = null;
		nextExitRetry = 0;
	}
}
