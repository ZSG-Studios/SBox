/// <summary>Host throw limits, collision and motion budgets, and lag response.</summary>
public sealed class SafeguardMotionGuards
{
	readonly SafeguardGuardLog log = new();
	public SafeguardGuardLog LogState => log;
	private readonly List<SafeguardPropSafety> unfrozen = new();
	private RealTimeSince sinceGuard = 10, sinceSpamWindow, sinceLagAction = 60;
	private double lastFrame = double.NaN;
	private int lagFrames, lagStage;
	// The unfrozen props as last judged with nothing to freeze, so links are not read again for the same ones.
	int quiet;
	double quietUntil;
	readonly SafeguardFreezeNotices notices = new();
	SafeguardGroups groups = new();
	/// <summary>The joined groups, shared with the host's sharing checks.</summary>
	public SafeguardGroups Groups { get => groups; set => groups = value; }
	/// <summary>How many owners the last guard told.</summary>
	public int Told => notices.Told;

	/// <summary>Host: slow (or freeze) a loose prop or unpowered build a player let go of, threw or punted, for
	/// as long as Sandbox counts it as thrown. What drives itself, is sat in or is held is left alone.</summary>
	public void LimitThrow( SafeguardPropSafety safety, SafeguardPhysicsRules current )
	{
		if ( safety.Held ) return;
		var root = safety.GameObject;
		if ( DamageBlame.GetThrownVelocity( root ) is null ) return;

		var max = (float)current.MaxThrowSpeed;
		var speed = SafeguardBodies.Speed( root );
		if ( speed <= max ) return;

		groups.Refresh( root.Scene );
		var group = groups.Of( root );
		if ( SafeguardUse.Occupied( group ) || SafeguardUse.Held( group ) || SafeguardUse.Driven( group ) ) return;

		if ( current.FreezeThrowAbove > 0 && speed > current.FreezeThrowAbove )
		{
			groups.Read( root.Scene );
			group = groups.Of( root );
			Freeze( group );
			notices.Add( group );
			notices.Send( "frozen_throw" );
			log.Report( $"throw:{root.Id}", $"froze {Describe( root )}: thrown at {speed:0} u/s (limit {current.FreezeThrowAbove})" );
			return;
		}

		// The whole build by one factor, so no part drags the rest.
		var scale = max / speed;
		foreach ( var part in group )
			foreach ( var body in part.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( !body.MotionEnabled ) continue;
				body.Velocity *= scale;
				body.AngularVelocity *= scale;
			}
	}

	static void Freeze( List<GameObject> group )
	{
		foreach ( var part in group ) SafeguardBodies.Freeze( part );
	}

	public void Guard( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current )
	{
		if ( sinceSpamWindow >= 1f )
		{
			var window = (float)sinceSpamWindow;
			sinceSpamWindow = 0;
			SpamGuard( tracked, current, window );
		}
		if ( sinceGuard < 0.5f ) return;
		sinceGuard = 0;
		BrokenGuard( tracked );
		UnfrozenGuard( tracked, current );
	}

	/// <summary>
	/// Crash guard: a player-made prop whose position or motion is no longer a finite number (an exploded constraint, a
	/// degenerate shape) is removed before it can poison the physics step for everyone.
	/// </summary>
	private void BrokenGuard( List<SafeguardPropSafety> tracked )
	{
		foreach ( var safety in tracked )
		{
			if ( !safety.IsValid() ) continue;
			var root = safety.GameObject;
			if ( !root.IsValid() || root.IsDestroyed || Finite( root ) ) continue;
			Log.Warning( $"[safeguard.physics] removed {Describe( root )}: its physics state is not a finite number" );
			root.Destroy();
		}
	}

	private static bool Finite( GameObject root )
	{
		if ( !root.WorldPosition.IsFinite || !root.WorldRotation.IsFinite ) return false;
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( !body.WorldPosition.IsFinite || (body.MotionEnabled && (!body.Velocity.IsFinite || !body.AngularVelocity.IsFinite)) ) return false;
		}
		return true;
	}

	/// <summary>Freeze each prop whose reported collision rate is over the limit.</summary>
	public void SpamGuard( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current, float window )
	{
		var limit = current.CollisionSpamPerSecond * window;
		var suspects = new List<SafeguardPropSafety>();
		foreach ( var safety in tracked )
			if ( limit > 0 && safety.IsValid() && safety.Collisions > limit ) suspects.Add( safety );
		suspects.Sort( ( a, b ) =>
		{
			var order = b.Collisions.CompareTo( a.Collisions );
			if ( order == 0 ) order = SafeguardBodies.Speed( b.GameObject ).CompareTo( SafeguardBodies.Speed( a.GameObject ) );
			return order != 0 ? order : b.Order.CompareTo( a.Order );
		} );
		// The links are read once and each joined group is judged once: a pile can have hundreds of suspects.
		var judged = new HashSet<GameObject>();
		var read = false;
		foreach ( var safety in suspects )
		{
			var root = safety.GameObject;
			var count = safety.Collisions;
			if ( judged.Contains( root ) || !Unfrozen( root ) ) continue;
			if ( !read )
			{
				groups.Read( root.Scene );
				read = true;
			}
			var group = groups.Of( root );
			foreach ( var part in group ) judged.Add( part );
			if ( SafeguardUse.Occupied( group ) || SafeguardUse.Held( group ) ) continue;
			Freeze( group );
			notices.Add( group );
			var rate = count / window;
			log.Report( $"spam:{root.Id}", $"froze {Describe( root )} and what is joined to it: {rate:0} collisions a second (limit {current.CollisionSpamPerSecond})" );
		}
		notices.Send( "frozen_collisions" );
		foreach ( var safety in tracked )
		{
			if ( !safety.IsValid() ) continue;
			safety.Collisions = 0;
		}
	}

	// One loose prop or one joined build, as the limits count it.
	sealed class Unit
	{
		public List<GameObject> Parts;
		public int Roots;
		public long Order = long.MaxValue;
		public Guid Owner;
		public bool Spared;
		public bool Frozen;
	}

	// The unfrozen roots as whole groups: loose props before builds, newest first in each.
	List<Unit> Units( List<SafeguardPropSafety> moving )
	{
		var units = new Dictionary<GameObject, Unit>();
		var found = new List<Unit>();
		var owned = new Dictionary<Unit, Dictionary<Guid, int>>();
		foreach ( var safety in moving )
		{
			var root = safety.GameObject;
			if ( !units.TryGetValue( root, out var unit ) )
			{
				unit = new Unit { Parts = groups.Of( root ) };
				unit.Spared = SafeguardUse.Occupied( unit.Parts ) || SafeguardUse.Held( unit.Parts );
				foreach ( var part in unit.Parts ) units[part] = unit;
				units[root] = unit;
				found.Add( unit );
				owned[unit] = new();
			}
			unit.Roots++;
			unit.Order = Math.Min( unit.Order, safety.Order );
			if ( SafeguardUse.Owner( root ) is { } owner ) owned[unit][owner.Id] = owned[unit].GetValueOrDefault( owner.Id ) + 1;
		}
		// A build counts for whoever has the most of it.
		foreach ( var unit in found )
			if ( owned[unit].Count > 0 ) unit.Owner = owned[unit].OrderByDescending( x => x.Value ).First().Key;
		return found.OrderBy( x => x.Parts.Count > 1 ? 1 : 0 ).ThenByDescending( x => x.Order ).ToList();
	}

	private void UnfrozenGuard( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current )
	{
		unfrozen.Clear();
		var perOwner = new Dictionary<Guid, int>();
		var over = false;
		var signature = current.MaxUnfrozenPerPlayer * 397 ^ current.MaxUnfrozenTotal;
		foreach ( var safety in tracked )
		{
			if ( !safety.IsValid() ) continue;
			var root = safety.GameObject;
			if ( !Unfrozen( root ) ) continue;
			unfrozen.Add( safety );
			signature = signature * 31 + root.Id.GetHashCode();
			foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
				signature = signature * 31 + body.Joints.Count();
			var owner = SafeguardUse.Owner( root )?.Id ?? Guid.Empty;
			if ( owner == Guid.Empty ) continue;
			var count = perOwner.GetValueOrDefault( owner ) + 1;
			perOwner[owner] = count;
			over |= current.MaxUnfrozenPerPlayer > 0 && count > current.MaxUnfrozenPerPlayer;
		}
		over |= current.MaxUnfrozenTotal > 0 && unfrozen.Count > current.MaxUnfrozenTotal;
		if ( !over || signature == quiet && RealTime.Now < quietUntil ) return;

		groups.Read( unfrozen[0].GameObject.Scene );
		var units = Units( unfrozen );
		var froze = false;

		if ( current.MaxUnfrozenPerPlayer > 0 )
		{
			foreach ( var owner in perOwner.Keys )
			{
				var mine = units.Where( x => x.Owner == owner && !SafeguardUse.Held( x.Parts ) ).ToList();
				var excess = mine.Count - current.MaxUnfrozenPerPlayer;
				foreach ( var unit in mine )
				{
					if ( excess <= 0 ) break;
					if ( unit.Spared ) continue;
					froze |= Take( unit );
					excess--;
				}
			}
			notices.Send( "frozen_limit" );
		}

		// The server's limit still counts every root, so no welded heap gets past it.
		if ( current.MaxUnfrozenTotal > 0 )
		{
			var left = units.Where( x => !x.Frozen ).Sum( x => x.Roots );
			foreach ( var unit in units )
			{
				if ( left <= current.MaxUnfrozenTotal ) break;
				if ( unit.Spared || unit.Frozen ) continue;
				froze |= Take( unit );
				left -= unit.Roots;
			}
			notices.Send( "frozen_total" );
		}

		if ( froze ) log.Report( "cap", $"froze props and builds over the unfrozen limits: {unfrozen.Count} unfrozen roots" );
		else
		{
			quiet = signature;
			quietUntil = RealTime.Now + 5;
		}
	}

	bool Take( Unit unit )
	{
		Freeze( unit.Parts );
		unit.Frozen = true;
		notices.Add( unit.Parts );
		return true;
	}

	public void LagGuard( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current )
	{
		var now = RealTime.Now;
		var frameMs = double.IsNaN( lastFrame ) ? 0 : (now - lastFrame) * 1000;
		lastFrame = now;
		if ( current.LagFrameMs <= 0 ) { lagFrames = 0; return; }

		lagFrames = frameMs > current.LagFrameMs ? lagFrames + 1 : 0;
		if ( lagFrames < Math.Max( 1, current.LagFrames ) || sinceLagAction < 10f ) return;
		lagFrames = 0;
		var acted = LagSpike( tracked, current );
		if ( acted > 0 ) Log.Warning( $"[safeguard.physics] lag guard acted on {acted} props and builds after {current.LagFrames} frames over {current.LagFrameMs} ms (last {frameMs:0} ms)." );
	}

	/// <summary>One lag spike's answer: loose props first; if the lag comes back within a minute, builds that
	/// stand on their own, then ones that drive themselves. Returns how many props and builds it took.</summary>
	public int LagSpike( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current )
	{
		if ( sinceLagAction > 60f ) lagStage = 0;
		sinceLagAction = 0;
		var moving = tracked.Where( x => x.IsValid() && x.GameObject.IsValid() && !x.GameObject.IsDestroyed && Awake( x.GameObject ) ).ToList();
		if ( moving.Count == 0 ) return 0;
		groups.Read( moving[0].GameObject.Scene );
		var units = Units( moving ).Where( x => !x.Spared ).ToList();
		int Kind( Unit unit ) => SafeguardUse.Driven( unit.Parts ) ? 2 : unit.Parts.Count > 1 ? 1 : 0;

		var taken = new List<Unit>();
		for ( ; lagStage <= 2 && taken.Count == 0; lagStage++ )
			taken = units.Where( x => Kind( x ) <= lagStage ).ToList();
		// Everything was taken once already: whatever moves again.
		if ( taken.Count == 0 ) taken = units;

		var remove = current.LagAction == SafeguardLagAction.Remove;
		foreach ( var unit in taken )
		{
			notices.Add( unit.Parts );
			if ( !remove ) Freeze( unit.Parts );
			else
				foreach ( var part in unit.Parts.ToArray() ) part.Destroy();
		}
		notices.Send( remove ? "removed_lag" : "frozen_lag" );
		return taken.Count;
	}

	private static bool Unfrozen( GameObject root )
	{
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			if ( body.MotionEnabled ) return true;
		return false;
	}

	private static bool Awake( GameObject root )
	{
		foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			if ( body.MotionEnabled && !body.Sleeping ) return true;
		return false;
	}

	static string Describe( GameObject root ) => root.Name;
}
