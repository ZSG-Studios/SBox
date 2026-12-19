using DarkRPNext;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal NeedsController Needs;
		internal bool ReminderFrench;
	}

	private readonly NeedsLifecycle needs = new();
	private readonly NeedsSetup needsSetup = new();
	private bool needsLoaded;
	private double nextNeedsSample;

	partial void JoinNeeds( Connection owner, Session admitted )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitted.Needs is not null ) return;
		if ( !needsLoaded )
		{
			needsLoaded = true;
			if ( needsSetup.TryReload( out _ ) )
				needs.ApplyPolicy( needsSetup.Policy );
		}
		if ( !needsSetup.Policy.Enabled || !ProfileReady( owner )
			|| !sessions.TryGetValue( owner.Id, out var current ) || current != admitted ) return;

		needs.TryJoin( owner.Id, true, out admitted.Needs );
	}

	partial void LeaveNeeds( Connection owner, Session departing )
	{
		if ( departing.Needs is null ) return;
		needs.Disconnect( owner.Id, departing.Needs );
		departing.Needs = null;
		departing.ReminderFrench = false;
	}

	// One scene owns one roster. No file reads or player scans while disabled.
	private void AdvanceNeeds()
	{
		if ( !needsLoaded || !needsSetup.Policy.Enabled || sessions.Count == 0
			|| !Networking.IsHost || !OwnsActiveScene() ) return;
		var now = Time.NowDouble;
		if ( now < nextNeedsSample ) return;
		nextNeedsSample = now + 1;
		List<Session> pending = null;
		foreach ( var session in sessions.Values )
		{
			if ( session.Needs is not { } handle ) continue;
			SampleNeeds( session, now );
			if ( handle.ReminderPending )
				(pending ??= new()).Add( session );
		}

		// Deliver outside the roster walk. An earlier reply may retire a later session.
		if ( pending is null ) return;
		foreach ( var session in pending )
		{
			var owner = session.Owner;
			if ( session.Needs is not { } handle || !CurrentNeedsSession( owner, session )
				|| !handle.TakeLowFullnessReminder() ) continue;
			Reply( owner, session.ReminderFrench
				? $"Satiété faible : {handle.Fullness}/100. Ouvrez votre inventaire pour voir l’aperçu des aliments."
				: $"Low fullness: {handle.Fullness}/100. Open Inventory to preview food." );
		}
	}

	internal bool TryReadReminderThreshold( out int threshold )
	{
		threshold = 0;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || Scene.IsEditor
			|| !needsLoaded || needsSetup.Policy is not { Enabled: true, AllowLowFullnessReminder: true, LowFullnessHint: int value } )
			return false;
		threshold = value;
		return true;
	}

	private bool CurrentNeedsSession( Connection owner, Session session ) =>
		Application.IsDedicatedServer && Networking.IsHost && ProfileReady( owner ) && owner.IsActive
		&& ReferenceEquals( Connection.Find( owner.Id ), owner ) && Connection.All.Contains( owner )
		&& sessions.GetValueOrDefault( owner.Id ) == session && session.Needs is { } handle
		&& needs.TryGetStatus( owner.Id, handle, out _ );

	partial void NeedsReminderCommand( Connection owner, string action, ref string message )
	{
		if ( !sessions.TryGetValue( owner.Id, out var session ) || !CurrentNeedsSession( owner, session ) ) return;
		var handle = session.Needs;
		var french = action.EndsWith( " fr", StringComparison.Ordinal );
		var off = french ? "Rappels de satiété désactivés." : "Fullness reminders off.";
		if ( action is "remindoff" or "remindoff fr" )
		{
			handle.TrySetReminder( false );
			message = off;
			return;
		}
		if ( !TryReadReminderThreshold( out var threshold ) ) return;
		if ( action is "remindon" or "remindon fr" )
		{
			if ( !handle.TrySetReminder( true ) ) return;
			session.ReminderFrench = french;
		}
		else if ( action is not ("remindstatus" or "remindstatus fr") ) return;
		message = !handle.ReminderEnabled ? off : french
			? $"Rappels de satiété activés pour cette session à {threshold}/100 ou moins."
			: $"Fullness reminders on for this session at {threshold}/100 or below.";
	}

	private void SampleNeeds( Session session, double now )
	{
		var owner = session.Owner;
		var player = FindLivePlayer( owner );
		var alive = player.IsValid() && player.Health > 0 && player.Controller.IsValid()
			&& IsCurrentPlayerData( player.PlayerData, owner );
		needs.Sample( owner.Id, session.Needs, now, ProfileReady( owner ), alive, true );
	}

	partial void ReadNeeds( Connection owner, double now, ref string message ) =>
		ReadNeedsStatus( owner, now, false, ref message );

	partial void ReadNeedsFrench( Connection owner, double now, ref string message ) =>
		ReadNeedsStatus( owner, now, true, ref message );

	private void ReadNeedsStatus( Connection owner, double now, bool french, ref string message )
	{
		if ( !sessions.TryGetValue( owner.Id, out var session ) || session.Needs is null ) return;
		SampleNeeds( session, now );
		if ( !needs.TryGetStatus( owner.Id, session.Needs, out var status, out var lowFullness ) || !status.Enabled ) return;
		message = french ? $"Satiété : {status.Fullness}/100." : $"Fullness: {status.Fullness}/100.";
		if ( needsSetup.LowFullnessTarget is int target && status.Fullness > target )
			message += french ? $" Points au-dessus du seuil de satiété faible : {status.Fullness - target}."
				: $" Points above the low fullness threshold: {status.Fullness - target}.";
		if ( lowFullness )
			message += french
				? " Votre satiété est faible. Consultez l’aperçu d’un aliment dans votre inventaire avant de le consommer."
				: " Low fullness. Check Inventory for food and preview an item before using it.";
	}
}
