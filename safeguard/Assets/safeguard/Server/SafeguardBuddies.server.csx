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

	/// <summary>Stop sharing everything of the owner's with this account.</summary>
	public void Remove( string owner, string guest ) => buddies.RemoveAll( x => x.Owner == owner && x.Guest == guest );

	public bool Knows( string owner, string guest ) => Find( owner, guest ) != null;

	/// <summary>All the owner's builds, or one that is joined to this root. What the guest joined does not count,
	/// or they could stretch one shared build to the owner's others.</summary>
	public bool Covers( string owner, string guest, Guid guestId, GameObject root, SafeguardGroups groups )
	{
		var entry = Find( owner, guest );
		if ( entry == null ) return false;
		if ( entry.All ) return true;
		if ( entry.Roots.Count == 0 ) return false;
		foreach ( var part in groups.Of( root, guestId ) )
			if ( entry.Roots.Contains( part ) ) return true;
		return false;
	}

	/// <summary>What this guest's own machine should not refuse early: owners' connection ids and single object
	/// ids. Only owners and builds with a buddy entry are looked at.</summary>
	public void Open( string guest, Dictionary<string, Guid> online,
		HashSet<GameObject> paid, SafeguardGroups groups, System.Func<GameObject, string> ownerOf, HashSet<Guid> open )
	{
		online.TryGetValue( guest, out var self );
		foreach ( var entry in buddies )
		{
			if ( entry.Guest != guest || !online.TryGetValue( entry.Owner, out var id ) ) continue;
			if ( entry.All )
			{
				open.Add( id );
				continue;
			}
			foreach ( var root in entry.Roots )
			{
				if ( !root.IsValid() ) continue;
				foreach ( var part in groups.Of( root, self ) )
					if ( !paid.Contains( part ) && ownerOf( part ) == entry.Owner ) open.Add( part.Id );
			}
		}
	}

	public void Clear( string owner ) => buddies.RemoveAll( x => x.Owner == owner );

	/// <summary>Cut every list to the limit, newest first, and forget builds that are gone.</summary>
	public void Trim( int limit )
	{
		// One list for each owner's all builds, and one for each owner and build. No tuple keys: the script
		// engine compiles them and throws when the method first runs.
		for ( var i = 0; i < buddies.Count; i++ )
		{
			var entry = buddies[i];
			entry.Roots.RemoveWhere( x => !x.IsValid() || x.IsDestroyed );
			if ( entry.All && buddies.Take( i ).Count( x => x.Owner == entry.Owner && x.All ) >= limit ) entry.All = false;
			foreach ( var root in entry.Roots.ToList() )
				if ( buddies.Take( i ).Count( x => x.Owner == entry.Owner && x.Roots.Contains( root ) ) >= limit )
					entry.Roots.Remove( root );
		}
		buddies.RemoveAll( x => !x.All && x.Roots.Count == 0 );
	}
}

/// <summary>Joined groups, each walked once for as long as the links it was read from are kept.</summary>
public sealed class SafeguardGroups
{
	// Walking the scene for welds and ropes is too dear for every physics step.
	readonly List<GameObject> from = new();
	readonly List<GameObject> to = new();
	readonly Dictionary<GameObject, List<GameObject>> groups = new();
	// The same without what one player joined, for each player asked about who joined anything.
	readonly Dictionary<Guid, Dictionary<GameObject, List<GameObject>>> without = new();
	double until;

	/// <summary>The same links with who made them.</summary>
	public readonly SafeguardJoins Joins = new();

	/// <summary>How many groups have been walked.</summary>
	public int Walks { get; private set; }

	public void Refresh( Scene scene )
	{
		if ( RealTime.Now >= until ) Load( scene, null );
	}

	void Load( Scene scene, HashSet<GameObject> except )
	{
		until = RealTime.Now + 0.5;
		from.Clear();
		to.Clear();
		groups.Clear();
		without.Clear();
		Joins.Read( scene, except );
		foreach ( var join in Joins.All )
		{
			from.Add( join.From );
			to.Add( join.To );
		}
	}

	/// <summary>Read the links anew, for a decision that must not rest on half a second ago. What is in
	/// <paramref name="except"/> is left out, to judge a new joint by how things were before it.</summary>
	public void Read( Scene scene, HashSet<GameObject> except = null ) => Load( scene, except );

	/// <summary>A root and what is joined to it other than by this player. Do not change the list.</summary>
	public List<GameObject> Of( GameObject root, Guid maker )
	{
		if ( !without.TryGetValue( maker, out var known ) ) without[maker] = known = Joins.MadeBy( maker ) ? new() : groups;
		if ( known == groups ) return Of( root );
		if ( known.TryGetValue( root, out var found ) && found.All( x => x.IsValid() ) ) return found;
		return known[root] = Joins.Without( root, maker );
	}

	/// <summary>A root and what is joined to it. Do not change the list.</summary>
	public List<GameObject> Of( GameObject root )
	{
		if ( groups.TryGetValue( root, out var found ) && found.All( x => x.IsValid() ) ) return found;
		Walks++;
		groups[root] = found = SafeguardLinks.Assembly( from, to, root );
		// Every member of a group of loose bodies reaches the same group.
		if ( !SafeguardBodies.IsCityRoot( root ) && !SafeguardPhysicsTags.IsPlayer( root ) &&
			root.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is not null )
			foreach ( var part in found ) groups[part] = found;
		return found;
	}
}
