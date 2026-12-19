using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager : Global.IPlayerEvents
{
	partial void PublishSpawnEconomy( Connection owner );
	partial void SendOrderedTitle( Connection owner, Session session, Guid pawnId, string destination,
		string english, string french, bool changed, ref bool sent );

	// The shared spawn path posts this after NetworkSpawn, including forced replacements.
	void Global.IPlayerEvents.OnPlayerSpawned( Player player )
	{
		if ( RemoveUnprofiledSpawn( player ) ) return;
		try
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !OwnsActiveScene()
				|| Scene.IsEditor || !player.IsValid() || player.Scene != Scene || player.Network.Owner is not { } owner
				|| owner.Id == Guid.Empty || !ProfileReady( owner ) || !CurrentApplicant( owner, sessions[owner.Id] )
				|| !ReferenceEquals( UniqueJobMember( owner.SteamId.Value ), owner )
				|| !ReferenceEquals( FindLivePlayer( owner ), player ) ) return;

			var session = sessions[owner.Id];
			var destination = SessionJobId( profiles.Get( owner.Id ), session );
			try
			{
				if ( !TrySendJobTitle( owner, session, destination, player, changed: false ) )
					PlayerData.For( owner )?.ClearPublicJob();
			}
			finally { PublishSpawnEconomy( owner ); }
		}
		catch ( Exception ) { Log.Warning( "Private job title unavailable on spawn." ); }
	}

	partial void SendTitledJobRevision( Connection owner, Session session, string destination, ref bool delivered )
	{
		try { delivered = TrySendJobTitle( owner, session, destination, FindLivePlayer( owner ), changed: true ); }
		finally
		{
			// Even a missing title retires earlier salary terms and out-of-order title messages.
			// A job change without a deliverable title must not leave the previous public job showing.
			if ( !delivered ) PlayerData.For( owner )?.ClearPublicJob();
			if ( !delivered && CurrentApplicant( owner, session ) && ReferenceEquals( UniqueJobMember( owner.SteamId.Value ), owner ) )
			{
				using ( Rpc.FilterInclude( owner ) )
					SendOrderedTitle( owner, session, Guid.Empty, destination, "", "", true, ref delivered );
			}
		}
	}

	// Resolve labels before entering the private delivery filter.
	private bool TrySendJobTitle( Connection owner, Session session, string destination, Player pawn, bool changed )
	{
		var settings = RpConfig.Current;
		if ( settings?.Enabled( "Characters" ) != true || !settings.Enabled( "Jobs" )
			|| !pawn.IsValid() || !ReferenceEquals( pawn.Network.Owner, owner ) || !IsCurrentPlayerData( pawn.PlayerData, owner ) ) return false;

		string english, french;
		if ( destination == "drn.citizen" )
			(english, french) = ("Citizen", "Citoyen");
		else if ( destination == "drn.courier" )
		{
			if ( !IsBuiltinJobEnabled( JobId.Courier ) ) return false;
			(english, french) = ("Courier", "Coursier");
		}
		else
		{
			if ( session.ActiveCustomJob != destination
				|| !Rp.Server.TryGetApprovedJob( Scene, destination, out var job, out _ )
				|| JobCatalogStartup.For( Scene )?.ActiveJobIds() is not { } approved
				|| !approved.Contains( destination ) ) return false;
			var briefs = new JobBriefConfig();
			var loaded = briefs.TryReload( approved, out _ );
			english = loaded ? briefs.GetPickerLabel( destination, false ) ?? job.DisplayName : job.DisplayName;
			french = loaded ? briefs.GetPickerLabel( destination, true ) ?? job.DisplayName : job.DisplayName;
			if ( session.ActiveCustomJob != destination ) return false;
		}

		if ( !ReferenceEquals( settings, RpConfig.Current ) || !CurrentApplicant( owner, session )
			|| profiles.Get( owner.Id ) is not { } profile || profile.Account != owner.SteamId.Value
			|| SessionJobId( profile, session ) != destination || !pawn.IsValid() || pawn.GameObject.Id == Guid.Empty
			|| !ReferenceEquals( pawn.Network.Owner, owner ) || !ReferenceEquals( UniqueJobMember( profile.Account ), owner )
			|| !ReferenceEquals( pawn, FindLivePlayer( owner ) ) || !IsCurrentPlayerData( pawn.PlayerData, owner ) ) return false;
		using ( Rpc.FilterInclude( owner ) )
		{
			var sent = false;
			SendOrderedTitle( owner, session, pawn.GameObject.Id, destination, english, french, changed, ref sent );
			if ( !sent ) ReceiveTitledJobRevision( owner.Id, pawn.GameObject.Id, english, french, changed );
		}
		// The same validated title becomes the public job everyone else sees.
		pawn.PlayerData.SetPublicJob( destination, english, french );
		return true;
	}
}
