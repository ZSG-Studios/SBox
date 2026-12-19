using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private sealed record BuilderOffer( Guid Code, Connection Recipient, object RecipientSession, long Account,
		PropAction Action, RpSettings Settings, double Created );

	private sealed partial class Session
	{
		internal readonly object BuilderIdentity = new();
		internal BuilderOffer Builder;
	}

	private bool BuilderReady( Connection actor ) => Application.IsDedicatedServer && Networking.IsHost
		&& !Game.IsOnMenu && Scene == Game.ActiveScene && Scene.IsValid() && !Scene.IsDestroyed
		&& ProfileReady( actor ) && Connection.Find( actor.Id ) == actor && Connection.All.Contains( actor );

	private bool BeginBuilderRequest( Connection actor )
	{
		if ( !BuilderReady( actor ) ) return false;
		var session = sessions[actor.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		return true;
	}

	private static bool BuilderGrantsEnabled( RpSettings settings ) =>
		settings != null && settings.Enabled( "Characters" ) && settings.Enabled( "Building" )
		&& settings.Enabled( "PropProtection" ) && settings.MaxPropRecipients > 0;

	private void ManageBuilderAccess( Connection actor, string account, string action, string change )
	{
		if ( !BeginBuilderRequest( actor ) ) return;
		var session = sessions[actor.Id];
		session.Builder = null;
		if ( account == "clear" && action == "" && change == "" )
		{
			Reply( actor, Rp.Props.RevokeAllTrustedBuilders( actor )
				? "Builder grants cleared. Individual prop shares unchanged." : "No builder grants to clear." );
			return;
		}
		if ( account?.Length != 17 || account[0] == '0' || account.Any( c => c is < '0' or > '9' )
			|| !long.TryParse( account, out var id ) || id == actor.SteamId.Value
			|| action is not ("axis" or "collisions") || change is not ("grant" or "revoke") )
		{
			Reply( actor, "Use rp_builder <another SteamID64> <axis|collisions> <grant|revoke> or rp_builder clear." );
			return;
		}
		var right = action == "axis" ? PropAction.AxisLocks : PropAction.Collisions;
		if ( change == "revoke" )
		{
			Reply( actor, Rp.Props.RevokeTrustedBuilder( actor, id, right )
				? "Builder right revoked. Individual shares unchanged." : "No matching builder grant." );
			return;
		}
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
		if ( !BeginBuilderRequest( actor ) ) return;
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
			&& Rp.Props.GrantTrustedBuilder( actor, offer.Recipient, offer.Action );
		Reply( actor, granted ? "Builder right granted. Use rp_builder clear to revoke all builder rights."
			: "Grant not applied. Check the recipient, settings and limits before retrying." );
	}
}
