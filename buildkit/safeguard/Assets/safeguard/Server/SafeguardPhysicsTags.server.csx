/// <summary>Host tag access uses the same configuration as the predicted collision rules.</summary>
public static class SafeguardPhysicsTags
{
	public static bool IsPlayer( GameObject root ) => root.Tags.Has( "player" ) || root.Tags.Has( SafeguardGhostSettings.Current().Player );
	public static string GhostTag() => SafeguardGhostSettings.Current().Ghost;
	public static string PickupTag() => SafeguardGhostSettings.Current().Pickup;
	public static string FixtureTag() => SafeguardGhostSettings.Current().Fixture;
	public static string VehicleGhostTag() => SafeguardGhostSettings.Current().FixturePass;
	public static void SetTag( GameObject go, string tag, bool on )
	{
		if ( go.Tags.Has( tag, false ) == on ) return;
		if ( on ) go.Tags.Add( tag );
		else go.Tags.Remove( tag );
		Resend( go, tag != GhostTag() ? 2 : on ? 0 : 1 );
	}

	// A guest gets an object's tags only with its spawn or a refresh. A few roots go each frame, each once:
	// ghosts first, then what turns solid, then everything else, so a big paste delays no ghost.
	static readonly Queue<GameObject>[] changed = { new(), new(), new() };
	static readonly Dictionary<GameObject, int> waiting = new();

	public static void Resend( GameObject go ) => Resend( go, 2 );

	static void Resend( GameObject go, int rank )
	{
		if ( !Networking.IsHost || !go.IsValid() ) return;
		var root = go.Root;
		// A player's object belongs to their own machine; a refresh from here would overwrite it.
		if ( !root.Network.Active || IsPlayer( root ) || waiting.TryGetValue( root, out var queued ) && queued <= rank ) return;
		waiting[root] = rank;
		changed[rank].Enqueue( root );
	}

	public static void Flush() => Send( changed.Length );

	/// <summary>Sends new ghosts now, not with the next frame: until then a guest inside one is pushed out of it.</summary>
	public static void SendGhosts() => Send( 1 );

	static void Send( int ranks )
	{
		var sent = 0;
		for ( var rank = 0; rank < ranks; rank++ )
			while ( sent < 8 && changed[rank].Count > 0 )
			{
				var root = changed[rank].Dequeue();
				// Moved to a faster queue meanwhile, or sent from it.
				if ( !waiting.TryGetValue( root, out var queued ) || queued != rank ) continue;
				waiting.Remove( root );
				if ( root.IsValid() && !root.IsDestroyed && root.Network.Active ) root.Network.Refresh();
				sent++;
			}
	}
}
