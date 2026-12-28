using DarkRPNext;

public sealed partial class GameManager
{
	private sealed record BuilderOffer( Guid Code, Connection Recipient, object RecipientSession, long Account,
		PropAction Action, RpSettings Settings, double Created );

	private sealed partial class Session
	{
		internal readonly object BuilderIdentity = new();
		internal BuilderOffer Builder;
		internal double NextWithdrawal;
		internal int Withdrawals;
	}

	private bool BuilderReady( Connection actor ) => Application.IsDedicatedServer && Networking.IsHost
		&& !Game.IsOnMenu && Scene == Game.ActiveScene && Scene.IsValid() && !Scene.IsDestroyed
		&& actor is not null && ProfileReady( actor ) && Connection.Find( actor.Id ) == actor && Connection.All.Contains( actor );

	partial void LogBuilder( Connection actor, long account, string change );
	partial void LogBuilderPace( Connection actor );
	private bool BeginBuilderRequest( Connection actor, out bool admitted )
	{
		admitted = false;
		if ( !BuilderReady( actor ) ) return false;
		var session = sessions[actor.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return false;
		admitted = now >= session.NextRequest;
		if ( !admitted ) LogBuilderPace( actor );
		if ( admitted ) session.NextRequest = now + 0.25;
		return true;
	}

	// Owner withdrawals bypass ordinary request pacing within a bounded burst.
	private bool WithdrawalAllowed( Connection actor )
	{
		var session = sessions[actor.Id];
		if ( Time.NowDouble >= session.NextWithdrawal )
		{
			session.NextWithdrawal = Time.NowDouble + 1;
			session.Withdrawals = 0;
		}
		if ( session.Withdrawals >= 8 ) return false;
		session.Withdrawals++;
		return true;
	}

	private static bool BuilderGrantsEnabled( RpSettings settings ) =>
		settings != null && settings.Enabled( "Characters" ) && settings.Enabled( "Building" )
		&& settings.Enabled( "PropProtection" ) && settings.MaxPropRecipients > 0;

	private void ManageBuilderAccess( Connection actor, string account, string action, string change )
	{
		if ( !BeginBuilderRequest( actor, out var admitted ) ) return;
		var session = sessions[actor.Id];
		var clear = account == "clear" && action == "" && change == "";
		if ( !admitted && (!(clear || change == "revoke") || !WithdrawalAllowed( actor )) ) return;

		// Withdrawals cannot wait behind a grant. During cooldown only real state
		// changes earn a reply, so repeating an empty withdrawal produces no traffic.
		var pending = session.Builder is not null;
		if ( admitted ) session.Builder = null;
		if ( clear )
		{
			session.Builder = null;
			var cleared = DrnSafeguardBridge.Change( actor, null, null, "clear", false );
			if ( cleared ) LogBuilder( actor, 0, "all builder grants cleared" );
			if ( admitted || pending || cleared )
				Reply( actor, cleared ? "Builder grants cleared. Individual prop shares unchanged."
					: pending ? "Pending builder offer cancelled." : "No active builder grants cleared." );
			return;
		}
		if ( account?.Length != 17 || account[0] == '0' || account.Any( c => c is < '0' or > '9' )
			|| !long.TryParse( account, out var id ) || id == actor.SteamId.Value
			|| action is not ("axis" or "collisions" or "keypad") || change is not ("grant" or "revoke") )
		{
			if ( admitted ) Reply( actor, "Use rp_builder <another SteamID64> <axis|collisions|keypad> <grant|revoke> or rp_builder clear." );
			return;
		}
		var right = action == "axis" ? PropAction.AxisLocks : action == "keypad" ? PropAction.Keypad : PropAction.Collisions;
		if ( change == "revoke" )
		{
			session.Builder = null;
			var peer = Connection.All.FirstOrDefault( c => c.SteamId.Value == id );
			var revoked = peer != null && DrnSafeguardBridge.Change( actor, null, peer, action, false );
			if ( revoked ) LogBuilder( actor, id, $"{action} revoked" );
			if ( admitted || pending || revoked )
				Reply( actor, revoked ? "Builder right revoked. Individual shares unchanged."
					: pending ? "Pending builder offer cancelled. No matching builder grant." : "No matching builder grant." );
			return;
		}
		if ( !DrnSafeguardBridge.Ready( Scene ) ) { Reply( actor, "Safeguard is not ready." ); return; }
		var settings = RpConfig.Current;
		var recipient = Connection.All.FirstOrDefault( c => c.SteamId.Value == id );
		var now = RealTime.NowDouble;
		if ( !BuilderGrantsEnabled( settings ) || !BuilderReady( recipient ) || !double.IsFinite( now ) )
		{
			Reply( actor, "Builder grants require enabled building and an online recipient with a ready profile." );
			return;
		}
		var offer = new BuilderOffer( Guid.NewGuid(), recipient, sessions[recipient.Id].BuilderIdentity, id, right, settings, now );
		session.Builder = offer;
		Reply( actor, $"Allow {id} to change {right} on ALL your eligible current and future builds for {settings.PropShareSeconds}s? Enter rp_builder_confirm {offer.Code:N} within 30s." );
		using ( Rpc.FilterInclude( actor ) )
			ReceiveBuilderOffer( actor.Id, offer.Code, id, action, 30, settings.PropShareSeconds );
	}

	private void ApplyBuilderAccess( Connection actor, string code )
	{
		if ( !BeginBuilderRequest( actor, out var admitted ) || !admitted ) return;
		var session = sessions[actor.Id];
		if ( code?.Length != 32 || !Guid.TryParseExact( code, "N", out var token )
			|| session.Builder is not { } offer || token != offer.Code )
		{
			Reply( actor, "No matching builder request." );
			return;
		}
		session.Builder = null;
		var granted = RealTime.NowDouble - offer.Created is >= 0 and < 30
			&& ReferenceEquals( RpConfig.Current, offer.Settings ) && BuilderGrantsEnabled( offer.Settings )
			&& BuilderReady( offer.Recipient ) && offer.Recipient.SteamId.Value == offer.Account
			&& sessions[offer.Recipient.Id].BuilderIdentity == offer.RecipientSession
			&& DrnSafeguardBridge.Change( actor, null, offer.Recipient,
				offer.Action == PropAction.AxisLocks ? "axis" : offer.Action == PropAction.Keypad ? "keypad" : "collisions", true );
		LogBuilder( actor, offer.Account, $"{offer.Action} {(granted ? "granted" : "grant not applied")}" );
		Reply( actor, granted ? "Builder right granted. Use rp_builder clear to revoke all builder rights."
			: "Grant not applied. Check the recipient, settings and limits before retrying." );
	}
	// Everything the owner has handed out: trusted-builder rights and every prop share. A withdrawal, so never paced away.
	private void ClearAllShares( Connection actor )
	{
		if ( !BeginBuilderRequest( actor, out var admitted ) || (!admitted && !WithdrawalAllowed( actor )) ) return;
		sessions[actor.Id].Builder = null;
		var cleared = DrnSafeguardBridge.Change( actor, null, null, "clearall", false );
		if ( cleared ) LogBuilder( actor, 0, "all shares cleared" );
		if ( admitted || cleared ) Reply( actor, cleared ? "All your shares are cleared." : "Shares not cleared. Safeguard is not ready." );
	}

	partial void LogPropShare( Connection actor, Connection peer, string right, bool allow, GameObject prop );

	internal void ChangePropShare( Connection actor, GameObject target, Guid recipient, PropAction action, bool allow, bool clear = false )
	{
		if ( !BeginBuilderRequest( actor, out var admitted ) || (!admitted && (allow || !WithdrawalAllowed( actor ))) ) return;
		if ( !target.IsValid() || target.IsDestroyed || target.Scene != Scene || target.FindPlayer().IsValid()
			|| target.GetComponent<Ownable>( true )?.Owner != actor || action is not (PropAction.AxisLocks or PropAction.Collisions or PropAction.Keypad) ) return;
		var peer = clear ? null : Connection.Find( recipient );
		if ( !clear && (peer == null || peer == actor || peer.Id != recipient || peer.IsHost) ) return;
		if ( allow && (!BuilderGrantsEnabled( RpConfig.Current ) || !BuilderReady( peer )) )
		{
			Reply( actor, "Sharing requires enabled building and an online player." );
			return;
		}
		var key = clear ? "clear" : action == PropAction.AxisLocks ? "axis" : action == PropAction.Keypad ? "keypad" : "collisions";
		var changed = DrnSafeguardBridge.Change( actor, target, peer, key, allow );
		if ( changed ) LogPropShare( actor, peer, key, allow, target );
		if ( admitted || changed ) Reply( actor, changed ? allow ? "Prop access granted." : "Prop access revoked."
			: "No prop access changed. Check ownership, sharing limits and Safeguard." );
	}
}
