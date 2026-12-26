/// <summary>What others have opened to this player: owners' connection ids and single object ids. The host
/// sends each player their own list, so their machine does not refuse early what the host would allow.
/// The host decides either way.</summary>
public static class SafeguardOpen
{
	static readonly HashSet<Guid> ids = new();

	public static bool Has( Guid id ) => ids.Contains( id );

	public static void Send( Connection to, string wire )
	{
		if ( !Networking.IsHost || to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Receive( to.Id, wire );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Receive( Guid recipient, string wire )
	{
		if ( Networking.IsHost || Connection.Local == null || Connection.Local.Id != recipient || wire == null ) return;
		ids.Clear();

		foreach ( var text in wire.Split( ',' ) )
			if ( Guid.TryParse( text, out var id ) ) ids.Add( id );
	}
}
