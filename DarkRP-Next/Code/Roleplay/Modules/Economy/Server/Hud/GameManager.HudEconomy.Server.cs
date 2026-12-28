using DarkRPNext;
using DarkRPNext.Api;

namespace DarkRPNext
{
	internal sealed partial class Profiles
	{
		partial void NotifyWallet( Guid id, long account )
		{
			// A failed notification must never turn a durable commit into a failed operation.
			try { global::GameManager.Current?.WalletPublished( this, id, account ); }
			catch ( Exception ) { Log.Warning( "Private wallet update unavailable." ); }
		}
	}
}

public sealed partial class GameManager
{
	private static long economyNotice;

	private sealed partial class Session
	{
		internal long TitleNotice;
		internal long RoleChange;
		internal string TitledRole;
		internal Guid TitledPawn;
	}

	// The caller has already restricted the RPC audience to this verified owner.
	partial void SendOrderedTitle( Connection owner, Session session, Guid pawnId, string destination,
		string english, string french, bool changed, ref bool sent )
	{
		var notice = ++economyNotice;
		if ( changed ) session.RoleChange = notice;
		session.TitleNotice = notice;
		session.TitledRole = destination;
		session.TitledPawn = pawnId;
		ReceiveOrderedJobTitle( owner.Id, owner.SteamId.Value, pawnId, notice, session.RoleChange, english, french );
		sent = true;
	}

	partial void PublishSpawnEconomy( Connection owner ) => PublishHudEconomy( owner );

	internal void WalletPublished( Profiles source, Guid id, long account )
	{
		if ( ReferenceEquals( profiles, source ) && sessions.TryGetValue( id, out var session )
			&& session.Owner.SteamId.Value == account ) PublishHudEconomy( session.Owner );
	}

	partial void RefreshHudEconomy()
	{
		foreach ( var session in sessions.Values.ToArray() ) PublishHudEconomy( session.Owner );
	}

	partial void PublishHudEconomy( Connection owner )
	{
		try
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !OwnsActiveScene()
				|| Scene.IsEditor || owner is null || owner.Id == Guid.Empty || !sessions.TryGetValue( owner.Id, out var session )
				|| !ReferenceEquals( session.Owner, owner ) ) return;
			var account = owner.SteamId.Value;
			var pawn = FindLivePlayer( owner );
			if ( account <= 0 || !pawn.IsValid() || pawn.Scene != Scene || pawn.GameObject.Id == Guid.Empty
				|| !ReferenceEquals( pawn.Network.Owner, owner ) ) return;

			var profile = profiles.Get( owner.Id );
			var settings = RpConfig.Current;
			var policy = payPreview;
			var title = session.TitleNotice;
			var catalog = AddonJobCatalog.Current;
			var job = profile is null ? null : SessionJobId( profile, session );
			long wallet = -1, gross = -1;
			int interval = 0;
			if ( profile is not null )
			{
				if ( profile.Account != account || !CurrentApplicant( owner, session )
					|| !IsCurrentPlayerData( pawn.PlayerData, owner ) ) return;
				if ( settings?.Enabled( "Characters" ) == true && settings.Enabled( "Economy" ) )
				{
					wallet = profile.Balance;
					// Read only published policy. Do not trigger a lazy courier policy load.
					if ( title > 0 && session.TitledPawn == pawn.GameObject.Id && session.TitledRole == job
						&& policy is not null && settings.Enabled( "Jobs" )
						&& (profile.Job != JobId.Courier || builtinJobsReady)
						&& TryReadSessionJob( owner, out var active ) && active == job
						&& policy.Salaries.TryGetAmount( active, JobCatalogStartup.For( Scene )?.ActiveJobIds(), out var amount ) )
					{
						gross = amount;
						interval = policy.Salaries.IntervalSeconds;
					}
				}
			}

			// A withdrawn profile may only clear the original owner's display.
			if ( session.TitleNotice != title || !OwnsActiveScene() || !ReferenceEquals( sessions.GetValueOrDefault( owner.Id ), session )
				|| !ReferenceEquals( Connection.Find( owner.Id ), owner ) || owner.SteamId.Value != account
				|| !ReferenceEquals( UniqueJobMember( account ), owner ) || !ReferenceEquals( profiles.Get( owner.Id ), profile )
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( policy, payPreview )
				|| !ReferenceEquals( catalog, AddonJobCatalog.Current ) || !pawn.IsValid() || pawn.GameObject.IsDestroyed
				|| !ReferenceEquals( pawn.Network.Owner, owner ) || !ReferenceEquals( FindLivePlayer( owner ), pawn )
				|| (profile is not null && (SessionJobId( profile, session ) != job || !IsCurrentPlayerData( pawn.PlayerData, owner ))) ) return;
			using ( Rpc.FilterInclude( owner ) )
				ReceiveOrderedHudEconomy( owner.Id, account, pawn.GameObject.Id, ++economyNotice, title, wallet, gross, interval );
		}
		catch ( Exception ) { Log.Warning( "Private economy update unavailable." ); }
	}
}