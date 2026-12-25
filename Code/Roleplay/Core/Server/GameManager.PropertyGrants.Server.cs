using DarkRPNext;

public sealed partial class GameManager
{
	private sealed record AccessChange( Guid Code, Session Owner, PropertyDoorTitle Observation,
		long Recipient, PropertyAction Right, bool Allow, double Created );
	private readonly Dictionary<Guid, AccessChange> accessChanges = new();

	private void PrepareAccess( Connection actor, string recipient, string right, string change )
	{
		// A replacement retires only this live session’s preview, even when the new aim misses.
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( actor )
			|| !Connection.All.Contains( actor ) ) return;
		var requestingSession = sessions[actor.Id];
		accessChanges.Remove( actor.Id );
		if ( !TryAimAtProperty( actor, out var target, out _, out _ )
			|| sessions.GetValueOrDefault( actor.Id ) != requestingSession ) return;
		var now = RealTime.NowDouble;
		foreach ( var entry in accessChanges.Where( p => now - p.Value.Created >= 30 || !sessions.ContainsKey( p.Key ) ).ToArray() )
			accessChanges.Remove( entry.Key );
		if ( recipient?.Length != 17 || recipient.Any( c => c is < '0' or > '9' )
			|| !long.TryParse( recipient, out var account ) || account <= 0 || account == actor.SteamId.Value
			|| right is not ("use" or "lock") || change is not ("grant" or "revoke") )
		{
			Reply( actor, "Use rp_access <another SteamID64> <use|lock> <grant|revoke>." );
			return;
		}
		var lookup = PropertyTitleLookup.Get( Scene );
		if ( lookup is null || lookup.Lookup( target, out var observed ) != PropertyLookupStatus.Found
			|| lookup.Check( actor, target, observed, PropertyAction.Grant ) != PropertyDecision.Owner )
		{
			Reply( actor, "Only the current property owner can change access." );
			return;
		}
		var action = right == "use" ? PropertyAction.Use : PropertyAction.Lock;
		if ( change == "grant" && !lookup.CanGrant( action ) )
		{
			Reply( actor, "New grants for this permission are disabled. Existing access can still be revoked." );
			return;
		}
		if ( change == "grant" && !Connection.All.Any( c => c.SteamId.Value == account && ProfileReady( c ) ) )
		{
			Reply( actor, "The recipient must be online for a new grant." );
			return;
		}
		var pending = new AccessChange( Guid.NewGuid(), requestingSession, observed, account, action, change == "grant", now );
		accessChanges.Add( actor.Id, pending );
		Reply( actor, $"{observed.Door.Group.GroupId} — {change} {right} for {account}? Aim at this door and enter rp_access_confirm {pending.Code:N} within 30 seconds." );
	}

	partial void LogAccessChange( Connection actor, long recipient, string right, bool allow, GameObject door );
	private void ApplyAccess( Connection actor, string code )
	{
		if ( !TryAimAtProperty( actor, out var target, out _, out _ ) ) return;
		if ( code?.Length != 32 || !Guid.TryParseExact( code, "N", out var id )
			|| !accessChanges.TryGetValue( actor.Id, out var pending ) || id != pending.Code )
		{
			Reply( actor, "No matching access request." );
			return;
		}
		accessChanges.Remove( actor.Id );
		if ( sessions[actor.Id] != pending.Owner || RealTime.NowDouble - pending.Created is not (>= 0 and < 30)
			|| (pending.Allow && !Connection.All.Any( c => c.SteamId.Value == pending.Recipient && ProfileReady( c ) ))
			|| PropertyTitleLookup.Get( Scene )?.SetCoOwner( actor, target, pending.Observation,
				pending.Recipient, pending.Right, pending.Allow ) != true )
		{
			Reply( actor, "Access change unconfirmed. Check the current title before retrying." );
			return;
		}
		LogAccessChange( actor, pending.Recipient, pending.Right.ToString(), pending.Allow, target );
		Reply( actor, "Property access updated." );
	}
}
