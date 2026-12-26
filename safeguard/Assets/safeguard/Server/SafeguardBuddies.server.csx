/// <summary>Who each owner lets build and wire on their things. By Steam account, so it lasts until removed,
/// through a rejoin of either player, for as long as this scene's host runs.</summary>
public sealed class SafeguardBuddies
{
	// One entry per owner and buddy.
	sealed class Buddy
	{
		public string Owner;
		public string Guest;
		public bool All;
		public readonly HashSet<GameObject> Roots = new();
	}

	readonly List<Buddy> buddies = new();

	public bool Any => buddies.Count > 0;

	Buddy Find( string owner, string guest ) => buddies.FirstOrDefault( x => x.Owner == owner && x.Guest == guest );

	/// <summary>A null root means all the owner's builds. The limit holds per list: all builds, or one build.</summary>
	public bool Set( string owner, string guest, GameObject root, bool allow, int limit )
	{
		if ( string.IsNullOrEmpty( owner ) || string.IsNullOrEmpty( guest ) || owner == guest ) return false;
		var entry = Find( owner, guest );
		var has = entry != null && (root == null ? entry.All : entry.Roots.Contains( root ));
		if ( allow && !has )
		{
			var used = buddies.Count( x => x.Owner == owner && (root == null ? x.All : x.Roots.Contains( root )) );
			if ( used >= limit ) return false;
			if ( entry == null ) buddies.Add( entry = new Buddy { Owner = owner, Guest = guest } );
		}
		if ( entry == null ) return true;
		if ( root == null ) entry.All = allow;
		else if ( allow ) entry.Roots.Add( root );
		else entry.Roots.Remove( root );
		if ( !entry.All && entry.Roots.Count == 0 ) buddies.Remove( entry );
		return true;
	}

	public bool All( string owner, string guest ) => Find( owner, guest )?.All ?? false;

	public bool Has( string owner, string guest, GameObject root ) => Find( owner, guest )?.Roots.Contains( root ) ?? false;

	public void Clear( string owner ) => buddies.RemoveAll( x => x.Owner == owner );

	/// <summary>Cut every list to the limit, newest first, and forget builds that are gone.</summary>
	public void Trim( int limit )
	{
		var counts = new Dictionary<(string, GameObject), int>();
		foreach ( var entry in buddies )
		{
			entry.Roots.RemoveWhere( x => !x.IsValid() || x.IsDestroyed );
			if ( entry.All && Over( entry.Owner, null ) ) entry.All = false;
			foreach ( var root in entry.Roots.ToList() )
				if ( Over( entry.Owner, root ) ) entry.Roots.Remove( root );
		}
		buddies.RemoveAll( x => !x.All && x.Roots.Count == 0 );

		bool Over( string owner, GameObject root )
		{
			counts.TryGetValue( (owner, root), out var used );
			counts[(owner, root)] = used + 1;
			return used >= limit;
		}
	}
}
