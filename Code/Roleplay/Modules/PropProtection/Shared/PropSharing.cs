namespace DarkRPNext;

internal static class PropSharing
{
	[ContextMenu( Order = 180 )]
	static void Build( ContextMenuBuilder menu )
	{
		var target = menu.Target;
		if ( target.GetComponent<Ownable>( true )?.Owner != Connection.Local || target.FindPlayer().IsValid() ) return;

		var sharing = menu.AddSubmenu( "Share prop", "group" );
		foreach ( var player in Connection.All )
		{
			if ( player == Connection.Local || player.IsHost ) continue;
			var id = player.Id;
			var options = sharing.AddSubmenu( player.DisplayName, "person" );
			options.AddOption( "Allow or renew axis locks", () => Change( target, id, PropAction.AxisLocks, true ) );
			options.AddOption( "Revoke axis locks", () => Change( target, id, PropAction.AxisLocks, false ) );
			options.AddOption( "Allow or renew collisions", () => Change( target, id, PropAction.Collisions, true ) );
			options.AddOption( "Revoke collisions", () => Change( target, id, PropAction.Collisions, false ) );
		}

		sharing.AddOption( "Revoke all access", () => RevokeAll( target ), "person_remove" );
	}

	[Rpc.Host]
	static void Change( GameObject target, Guid recipient, PropAction action, bool allow )
	{
#if SERVER
		if ( target.IsValid() && !target.IsDestroyed ) PropProtection.Get( target.Scene )?.InspectShare( Rpc.Caller, target, recipient, action, allow );
#endif
	}

	[Rpc.Host]
	static void RevokeAll( GameObject target )
	{
#if SERVER
		if ( target.IsValid() && !target.IsDestroyed ) PropProtection.Get( target.Scene )?.InspectRevokeAll( Rpc.Caller, target );
#endif
	}
}
