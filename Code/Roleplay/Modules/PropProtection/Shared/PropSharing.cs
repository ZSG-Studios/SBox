namespace DarkRPNext;

internal static class PropSharing
{
	[ContextMenu( Order = 180 )]
	static void Build( ContextMenuBuilder menu )
	{
		var target = menu.Target;
		if ( target.GetComponent<Ownable>( true )?.Owner != Connection.Local || target.FindPlayer().IsValid() ) return;

		// The card and the menu are rebuilt from here, so the labels follow the host's latest answer.
		Refresh( target );
		var sharing = menu.AddSubmenu( "Share prop", "group" );
		foreach ( var player in Connection.All )
		{
			if ( player == Connection.Local ) continue;
			// A dedicated server's own connection has no pawn and is nobody to share with.
			if ( player.IsHost && !Player.FindForConnection( player ).IsValid() ) continue;
			var id = player.Id;
			var options = sharing.AddSubmenu( player.DisplayName, "person" );
			if ( player.IsHost )
			{
				options.AddOption( "The host can't be given a share", () => { }, enabled: false );
				continue;
			}
			Offer( options, target, id, PropAction.AxisLocks, "axis locks" );
			Offer( options, target, id, PropAction.Collisions, "collisions" );
			Offer( options, target, id, PropAction.Keypad, "keypad" );
		}
#if !SERVER
		// Editor dev session only: it has no second player, so one stand-in shows the labels and the time left.
		if ( DrnDevSession.Active )
		{
			var test = sharing.AddSubmenu( "Test player (dev)", "person" );
			Offer( test, target, StandIn, PropAction.AxisLocks, "axis locks" );
			Offer( test, target, StandIn, PropAction.Collisions, "collisions" );
			Offer( test, target, StandIn, PropAction.Keypad, "keypad" );
		}
#endif

		sharing.AddOption( "Revoke direct shares on this prop", () => Revoke( target ), "person_remove" );
	}

	static void Offer( ContextMenuBuilder options, GameObject target, Guid player, PropAction action, string name )
	{
		var here = SecondsLeft( target, player, action );
		var everywhere = SecondsLeft( target, player, action, allBuilds: true );
		var allow = here > 0 ? $"Renew {name} (on, {Clock( here )} left)"
			: everywhere > 0 ? $"Allow {name} (on for all builds, {Clock( everywhere )} left)" : $"Allow {name}";
		options.AddOption( allow, () => Send( target, player, action, true ) );
		// Offered until the host has answered, so a slow reply never blocks a withdrawal.
		options.AddOption( $"Revoke {name}", () => Send( target, player, action, false ),
			enabled: here > 0 || !Known( target ) );
	}

	static string Clock( int seconds ) => seconds >= 3600 ? $"{seconds / 3600}h {seconds / 60 % 60:00}m" : $"{seconds / 60}:{seconds % 60:00}";

	// What the host last said, per prop: seconds left for each (all builds?, player, right) when it was received.
	private sealed record Snapshot( double Received, Dictionary<(bool AllBuilds, Guid Player, PropAction Action), int> Left );
	private static readonly Dictionary<Guid, Snapshot> known = new();
	private static readonly Dictionary<Guid, double> asked = new();

	/// <summary>Whether the host has answered for this prop.</summary>
	internal static bool Known( GameObject target ) => target.IsValid() && known.ContainsKey( target.Id );

	/// <summary>Seconds left of a share with this player, on this prop or (allBuilds) on all of your builds. 0 when there
	/// is none or the host has not answered yet; call <see cref="Refresh"/> to ask.</summary>
	internal static int SecondsLeft( GameObject target, Guid player, PropAction action, bool allBuilds = false )
	{
		if ( !target.IsValid() || !known.TryGetValue( target.Id, out var snapshot )
			|| !snapshot.Left.TryGetValue( (allBuilds, player, action), out var seconds ) ) return 0;
		return Math.Max( 0, (int)Math.Ceiling( snapshot.Received + seconds - RealTime.Now ) );
	}

	/// <summary>Ask the host for this prop's shares, at most once a second.</summary>
	internal static void Refresh( GameObject target )
	{
		if ( !target.IsValid() || Application.IsDedicatedServer ) return;
		var now = (double)RealTime.Now;
		if ( asked.TryGetValue( target.Id, out var last ) && now >= last && now - last < 1 ) return;
		if ( asked.Count > 64 )
		{
			asked.Clear();
			known.Clear();
		}
		asked[target.Id] = now;
		RequestShares( target );
	}

	[Rpc.Host]
	static void RequestShares( GameObject target )
	{
#if SERVER
		GameManager.Current?.SendPropShares( Rpc.Caller, target );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	internal static void ReceiveShares( Guid recipient, Guid target, string rows )
	{
		if ( Connection.Local?.Id != recipient || rows is null || rows.Length > 16384 ) return;
		var left = new Dictionary<(bool, Guid, PropAction), int>();
		// Safeguard's own rows: "prop|trust.<player>.<locks|collisions|keypad>=<seconds>".
		foreach ( var row in rows.Split( '\n' ) )
		{
			var at = row.IndexOf( '=' );
			var parts = at > 0 ? row[..at].Split( '.' ) : null;
			if ( parts is not { Length: 3 } || parts[0] is not ("prop" or "trust") || !Guid.TryParse( parts[1], out var player )
				|| !int.TryParse( row[(at + 1)..], out var seconds ) ) continue;
			PropAction? action = parts[2] == "locks" ? PropAction.AxisLocks : parts[2] == "collisions" ? PropAction.Collisions
				: parts[2] == "keypad" ? PropAction.Keypad : null;
			if ( action is { } right ) left[(parts[0] == "trust", player, right)] = seconds;
		}
		known[target] = new( RealTime.Now, left );
	}

	// The player's side of a change. A host RPC body never runs on a client, so what the client does is here.
	static void Send( GameObject target, Guid recipient, PropAction action, bool allow )
	{
#if !SERVER
		// Editor dev session only: the stand-in has no host to ask.
		if ( DrnDevSession.Active && recipient == StandIn && target.IsValid() ) StandInShare( target, action, allow );
		else
#endif
		Change( target, recipient, action, allow );
		// The next rebuild asks the host again at once.
		if ( target.IsValid() ) asked.Remove( target.Id );
	}

	static void Revoke( GameObject target )
	{
		RevokeAll( target );
		if ( target.IsValid() ) asked.Remove( target.Id );
	}

	[Rpc.Host]
	static void Change( GameObject target, Guid recipient, PropAction action, bool allow )
	{
#if SERVER
		GameManager.Current?.ChangePropShare( Rpc.Caller, target, recipient, action, allow );
#endif
	}

#if !SERVER
	internal static readonly Guid StandIn = new( "d0d0d0d0-0000-4000-8000-000000000001" );

	// The stand-in's shares live only on this editor client, ten minutes like the server's default.
	static void StandInShare( GameObject target, PropAction action, bool allow )
	{
		var rows = new List<string>();
		foreach ( var right in new[] { PropAction.AxisLocks, PropAction.Collisions, PropAction.Keypad } )
		{
			var left = right == action ? allow ? 600 : 0 : SecondsLeft( target, StandIn, right );
			var key = right == PropAction.AxisLocks ? "locks" : right == PropAction.Collisions ? "collisions" : "keypad";
			if ( left > 0 ) rows.Add( $"prop.{StandIn}.{key}={left}" );
		}
		ReceiveShares( Connection.Local.Id, target.Id, string.Join( "\n", rows ) );
	}
#endif

	[Rpc.Host]
	static void RevokeAll( GameObject target )
	{
#if SERVER
		GameManager.Current?.ChangePropShare( Rpc.Caller, target, Guid.Empty, PropAction.AxisLocks, false, true );
#endif
	}
}
