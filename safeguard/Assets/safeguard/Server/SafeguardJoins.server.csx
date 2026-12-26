/// <summary>One joint, rope or wire between two roots, and who made it.</summary>
public sealed class SafeguardJoin
{
	public GameObject From;
	public GameObject To;
	/// <summary>Connection id of the player whose join it is. Empty when they left.</summary>
	public Guid Maker;
	/// <summary>False when nothing says who made it.</summary>
	public bool Known;
	/// <summary>A joint a player placed. Not a rope's look, a wire, or what a latch or socket caught by itself.</summary>
	public bool Placed;
	/// <summary>A wire carries signals and moves nothing. It is recorded under the target's owner, whoever drew it.</summary>
	public bool Wire;
	/// <summary>Only a rope's look, which holds nothing and is not copied along.</summary>
	public bool Look;
}

/// <summary>Every link between two roots, by root and with its maker. Permission goes by who joined what.</summary>
public sealed class SafeguardJoins
{
	readonly Dictionary<GameObject, List<SafeguardJoin>> joins = new();

	public readonly List<SafeguardJoin> All = new();

	/// <summary>Walks the whole scene, disabled parts too, but not what is in <paramref name="except"/>.</summary>
	public void Read( Scene scene, HashSet<GameObject> except = null )
	{
		joins.Clear();
		All.Clear();
		foreach ( var go in scene.GetAllObjects( false ) )
		{
			if ( except is not null && except.Contains( go ) ) continue;
			foreach ( var part in go.Components.GetAll( FindMode.EverythingInSelf ) )
			{
				if ( part is ManualLink link ) Found( go, link.Body, false, true );
				if ( part is VerletRope rope ) Found( go, rope.Attachment, false, false, true );
				if ( part is Joint joint )
				{
					Found( go, joint.Body, true, false );
					Found( go, joint.AnchorBody, true, false );
				}
			}
		}
	}

	void Found( GameObject holder, GameObject other, bool joint, bool wire, bool look = false )
	{
		if ( !holder.IsValid() || !other.IsValid() || holder.Root == other.Root ) return;
		// A weld's own object names its maker; a wheel or button is one object with its joint.
		var item = holder.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors );
		Add( new SafeguardJoin
		{
			From = holder.Root,
			To = other.Root,
			Maker = item.IsValid() && item.Owner is { } owner ? owner.Id : Guid.Empty,
			Known = item.IsValid(),
			Placed = joint && (holder.Flags & GameObjectFlags.NotNetworked) == 0,
			Wire = wire,
			Look = look
		} );
	}

	public void Add( SafeguardJoin join )
	{
		All.Add( join );
		At( join.From ).Add( join );
		At( join.To ).Add( join );
	}

	List<SafeguardJoin> At( GameObject root )
	{
		if ( !joins.TryGetValue( root, out var list ) ) joins[root] = list = new();
		return list;
	}

	static bool Follows( GameObject next ) => next.IsValid() && !SafeguardBodies.IsCityRoot( next ) && !SafeguardPhysicsTags.IsPlayer( next ) &&
		next.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is not null;

	/// <summary>A root and everything this player placed a joint to it with, directly or through more of their
	/// joints. Not wires: Sandbox's say nobody drew them, and Circuit's name the target's owner.</summary>
	public List<GameObject> Placed( GameObject root, Guid maker )
	{
		var found = new List<GameObject> { root };
		var seen = new HashSet<GameObject> { root };
		for ( var i = 0; i < found.Count; i++ )
		{
			if ( maker == Guid.Empty || !joins.TryGetValue( found[i], out var here ) ) continue;
			foreach ( var join in here )
			{
				if ( !join.Placed || join.Wire || join.Maker != maker ) continue;
				var next = join.From == found[i] ? join.To : join.From;
				if ( Follows( next ) && seen.Add( next ) ) found.Add( next );
			}
		}
		return found;
	}

	/// <summary>A root and what is joined to it that counts for this caller. On a build with an owner, wires and
	/// what anyone but the caller or the owner joined to it do not: nobody may lock an owner out that way.</summary>
	public List<GameObject> Counted( GameObject root, Guid owner, Guid caller )
	{
		var found = new List<GameObject> { root };
		var seen = new HashSet<GameObject> { root };
		for ( var i = 0; i < found.Count; i++ )
		{
			if ( !joins.TryGetValue( found[i], out var here ) ) continue;
			foreach ( var join in here )
			{
				if ( owner != Guid.Empty && (join.Wire || join.Known && join.Maker != caller && join.Maker != owner) ) continue;
				var next = join.From == found[i] ? join.To : join.From;
				if ( Follows( next ) && seen.Add( next ) ) found.Add( next );
			}
		}
		return found;
	}

	/// <summary>What Sandbox's Duplicator would copy with a root, wires and all, but only what is open and not
	/// beyond something closed. What was closed is added to <paramref name="closed"/>.</summary>
	public List<GameObject> Copied( GameObject root, System.Func<GameObject, bool> open, List<GameObject> closed )
	{
		var found = new List<GameObject> { root };
		var seen = new HashSet<GameObject> { root };
		for ( var i = 0; i < found.Count; i++ )
		{
			if ( !joins.TryGetValue( found[i], out var here ) ) continue;
			foreach ( var join in here )
			{
				var next = join.From == found[i] ? join.To : join.From;
				if ( join.Look || seen.Contains( next ) || !Follows( next ) ) continue;
				seen.Add( next );
				(open( next ) ? found : closed).Add( next );
			}
		}
		return found;
	}

	/// <summary>The ids of all roots that are tied, over any number of joins, to one of another owner. Each root is
	/// looked at once. Those with an empty key belong to nobody and only pass it on.</summary>
	public HashSet<Guid> Crossing( System.Func<GameObject, Guid> keyOf )
	{
		var ids = new HashSet<Guid>();
		var seen = new HashSet<GameObject>();
		foreach ( var start in joins.Keys )
		{
			if ( !seen.Add( start ) || !Follows( start ) ) continue;
			var found = new List<GameObject> { start };
			var key = Guid.Empty;
			var crosses = false;
			for ( var i = 0; i < found.Count; i++ )
			{
				var here = keyOf( found[i] );
				if ( key == Guid.Empty ) key = here;
				else if ( here != Guid.Empty && here != key ) crosses = true;
				foreach ( var join in joins[found[i]] )
				{
					var next = join.From == found[i] ? join.To : join.From;
					if ( !join.Look && seen.Add( next ) && Follows( next ) ) found.Add( next );
				}
			}
			if ( crosses )
				foreach ( var root in found ) ids.Add( root.Id );
		}
		return ids;
	}

	/// <summary>Whether this part's own owner joined it to something of the caller's: directly, or with
	/// <paramref name="far"/> through more of their own joints.</summary>
	public bool Attached( GameObject part, Guid caller, bool far, System.Func<GameObject, Guid> ownerOf )
	{
		var maker = ownerOf( part );
		if ( maker == Guid.Empty || caller == Guid.Empty || maker == caller ) return false;
		var found = new List<GameObject> { part };
		var seen = new HashSet<GameObject> { part };
		for ( var i = 0; i < (far ? found.Count : 1); i++ )
		{
			if ( !joins.TryGetValue( found[i], out var here ) ) continue;
			foreach ( var join in here )
			{
				if ( !join.Placed || join.Maker != maker ) continue;
				var next = join.From == found[i] ? join.To : join.From;
				if ( !next.IsValid() ) continue;
				if ( ownerOf( next ) == caller ) return true;
				if ( Follows( next ) && seen.Add( next ) ) found.Add( next );
			}
		}
		return false;
	}

	/// <summary>For each player, the ids of others' parts that <see cref="Attached"/> lets them grab.</summary>
	public void Open( System.Func<GameObject, Guid> ownerOf, Dictionary<Guid, HashSet<Guid>> open )
	{
		foreach ( var join in All )
		{
			if ( !join.Placed || join.Maker == Guid.Empty || !join.From.IsValid() || !join.To.IsValid() ) continue;
			var from = ownerOf( join.From );
			var to = ownerOf( join.To );
			if ( from == to || from == Guid.Empty || to == Guid.Empty || join.Maker != from && join.Maker != to ) continue;
			var guest = join.Maker == from ? to : from;
			var start = join.Maker == from ? join.From : join.To;
			if ( !open.TryGetValue( guest, out var ids ) ) open[guest] = ids = new();
			if ( ids.Contains( start.Id ) ) continue;
			var found = new List<GameObject> { start };
			var seen = new HashSet<GameObject> { start };
			for ( var i = 0; i < found.Count; i++ )
			{
				if ( ownerOf( found[i] ) == join.Maker ) ids.Add( found[i].Id );
				foreach ( var other in At( found[i] ) )
				{
					if ( !other.Placed || other.Maker != join.Maker ) continue;
					var next = other.From == found[i] ? other.To : other.From;
					if ( Follows( next ) && seen.Add( next ) ) found.Add( next );
				}
			}
		}
	}
}
