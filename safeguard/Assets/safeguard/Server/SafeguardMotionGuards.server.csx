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
	readonly SafeguardBodyGroups groups = new();
	/// <summary>What moves together, shared with the ghosting.</summary>
	public SafeguardBodyGroups Bodies => groups;
	int spikes;
	/// <summary>How many owners the last guard told.</summary>
	public int Told => notices.Told;

	/// <summary>Seconds after a release, throw or punt in which the speed limit applies.</summary>
	public const float ThrowWindow = 0.25f;

	/// <summary>Host: for a moment after a player lets go of a build, hold all of it to the throw speed by one
	/// factor. What gravity, thrusters or wheels add afterwards is no throw.</summary>
	public void LimitThrow( SafeguardPropSafety safety, SafeguardPhysicsRules current )
	{
		if ( safety.Held || safety.SinceReleased > ThrowWindow ) return;
		var root = safety.GameObject;
		groups.Refresh( root.Scene );
		var group = groups.Of( root );
		var max = (float)current.MaxThrowSpeed;
		// Only what is above the floor it was let go on was thrown.
		var carrier = safety.Carrier;
		var moving = new List<Rigidbody>();
		var sum = Vector3.Zero;
		var mass = 0f;
		foreach ( var part in group )
			foreach ( var body in part.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( !body.MotionEnabled ) continue;
				moving.Add( body );
				sum += body.Velocity * MathF.Max( body.Mass, 0.001f );
				mass += MathF.Max( body.Mass, 0.001f );
			}
		// A spinning build turns a part's swing into its flight a moment later, so the two are added up: how fast the
		// whole flies, and the fastest swing about that. One body swings about itself by nothing.
		var flight = moving.Count > 0 ? sum / mass : Vector3.Zero;
		var swing = 0f;
		foreach ( var body in moving ) swing = MathF.Max( swing, (body.Velocity - flight).Length );
		var speed = moving.Count > 0 ? (flight - carrier).Length + swing : 0f;
		if ( speed <= max || SafeguardUse.Held( group ) ) return;

		if ( current.FreezeThrowAbove > 0 && speed > current.FreezeThrowAbove && !SafeguardUse.InUse( group ) )
		{
			groups.Read( root.Scene );
			group = groups.Of( root );
			Freeze( group );
			notices.Add( group );
			notices.Send( "frozen_throw" );
			log.Report( $"throw:{root.Id}", $"froze {Describe( root )}: thrown at {speed:0} u/s (limit {current.FreezeThrowAbove})" );
			return;
		}

		var scale = max / speed;
		foreach ( var part in group )
			foreach ( var body in part.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( !body.MotionEnabled ) continue;
				body.Velocity = carrier + (body.Velocity - carrier) * scale;
				body.AngularVelocity *= scale;
			}
	}

	static void Freeze( List<GameObject> group )
	{
		foreach ( var part in group ) SafeguardBodies.Freeze( part );
	}

	/// <summary>Without <paramref name="due"/> the limits are checked when half a second has passed.</summary>
	public void Guard( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current, bool? due = null )
	{
		if ( sinceSpamWindow >= 1f )
		{
			var window = (float)sinceSpamWindow;
			sinceSpamWindow = 0;
			SpamGuard( tracked, current, window );
		}
		if ( due == false || due is null && sinceGuard < 0.5f ) return;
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
			if ( !root.IsValid() || root.IsDestroyed || Finite( safety ) ) continue;
			Log.Warning( $"[safeguard.physics] removed {Describe( root )}: its physics state is not a finite number" );
			root.Destroy();
		}
	}

	private static bool Finite( SafeguardPropSafety safety )
	{
		var root = safety.GameObject;
		if ( !root.WorldPosition.IsFinite || !root.WorldRotation.IsFinite ) return false;
		foreach ( var body in safety.Bodies() )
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
			if ( SafeguardUse.InUse( group ) ) continue;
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
		public readonly Dictionary<Guid, int> Owned = new();
		public int Roots;
		public long Order = long.MaxValue;
		public Guid Owner;
		public bool Used;
		public bool Theirs;
		public bool Frozen;
	}

	// The moving roots as whole groups: what is not in use first, loose props before builds, newest first.
	List<Unit> Units( List<SafeguardPropSafety> moving )
	{
		var units = new Dictionary<GameObject, Unit>();
		var found = new List<Unit>();
		foreach ( var safety in moving )
		{
			var root = safety.GameObject;
			if ( !units.TryGetValue( root, out var unit ) )
			{
				unit = new Unit { Parts = groups.Of( root ) };
				unit.Used = SafeguardUse.InUse( unit.Parts );
				unit.Theirs = SafeguardUse.ByPlayer( unit.Parts );
				foreach ( var part in unit.Parts ) units[part] = unit;
				units[root] = unit;
				found.Add( unit );
			}
			unit.Roots++;
			unit.Order = Math.Min( unit.Order, safety.Order );
			if ( SafeguardUse.Owner( root ) is { } owner ) unit.Owned[owner.Id] = unit.Owned.GetValueOrDefault( owner.Id ) + 1;
		}
		// A build counts for whoever has the most of it.
		foreach ( var unit in found )
			if ( unit.Owned.Count > 0 ) unit.Owner = unit.Owned.OrderByDescending( x => x.Value ).First().Key;
		return found.OrderBy( x => x.Used ? 1 : 0 ).ThenBy( x => x.Parts.Count > 1 ? 1 : 0 ).ThenByDescending( x => x.Order ).ToList();
	}

	private void UnfrozenGuard( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current )
	{
		unfrozen.Clear();
		var perOwner = new Dictionary<Guid, int>();
		var over = false;
		var units = current.MaxUnfrozenPerPlayer;
		var bodies = current.MaxUnfrozenBodiesPerPlayer;
		var signature = units * 397 ^ bodies * 31 ^ current.MaxUnfrozenTotal;
		foreach ( var safety in tracked )
		{
			if ( !safety.IsValid() ) continue;
			var root = safety.GameObject;
			if ( !safety.Bodies().Any( x => x.MotionEnabled ) ) continue;
			unfrozen.Add( safety );
			signature = signature * 31 + root.Id.GetHashCode();
			foreach ( var body in root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
				signature = signature * 31 + body.Joints.Count();
			var owner = SafeguardUse.Owner( root )?.Id ?? Guid.Empty;
			if ( owner == Guid.Empty ) continue;
			var count = perOwner.GetValueOrDefault( owner ) + 1;
			perOwner[owner] = count;
			over |= units > 0 && count > units || bodies > 0 && count > bodies;
		}
		over |= current.MaxUnfrozenTotal > 0 && unfrozen.Count > current.MaxUnfrozenTotal;
		if ( !over || signature == quiet && RealTime.Now < quietUntil ) return;

		groups.Read( unfrozen[0].GameObject.Scene );
		// What rigid welds hold to something frozen can't move and takes no place. On springy ones it can, so it
		// takes none only while it hardly does.
		var loose = unfrozen.Where( x => !groups.Pinned( x.GameObject ) && !(groups.Welded( x.GameObject ) && x.Still()) ).ToList();
		var all = Units( loose );
		var froze = false;

		// Each owner keeps one build whatever its size: the one in use, else the one with most loose parts that count. Nothing is in use yet in
		// the moment a physgun's reload lets a base go, so use alone would freeze a craft as it takes off.
		var spared = new Dictionary<Guid, Unit>();
		// A single prop, in the hand say, never takes the place from a joined build.
		bool Before( Unit unit, Unit best ) => unit.Parts.Count > 1 != best.Parts.Count > 1 ? unit.Parts.Count > 1
			: unit.Used != best.Used ? unit.Used : unit.Roots > best.Roots;
		foreach ( var unit in all.Where( x => x.Used || x.Parts.Count > 1 ) )
			if ( !spared.TryGetValue( unit.Owner, out var best ) || Before( unit, best ) ) spared[unit.Owner] = unit;
		bool Kept( Unit unit ) => spared.TryGetValue( unit.Owner, out var kept ) && kept == unit;
		var free = all.Where( x => !Kept( x ) ).ToList();
		var mine = new Dictionary<Guid, int>();
		foreach ( var safety in loose )
			if ( SafeguardUse.Owner( safety.GameObject ) is { } owner ) mine[owner.Id] = mine.GetValueOrDefault( owner.Id ) + 1;

		foreach ( var owner in mine.Keys.ToArray() )
		{
			var extraUnits = units > 0 ? all.Count( x => x.Owner == owner ) - units : 0;
			// What a player holds, sits in or drives counts, and is never frozen by this limit.
			foreach ( var unit in free.Where( x => x.Owner == owner && !x.Theirs ) )
			{
				if ( extraUnits <= 0 && (bodies <= 0 || mine[owner] <= bodies) ) break;
				froze |= Take( unit, mine );
				extraUnits--;
			}
		}
		notices.Send( "frozen_limit" );

		// The server's limit counts every part and takes from whoever has the most.
		if ( current.MaxUnfrozenTotal > 0 )
		{
			var left = all.Where( x => !x.Frozen ).Sum( x => x.Roots );
			// Sent only when over it: an empty send would report that the limit above told nobody.
			if ( left > current.MaxUnfrozenTotal )
			{
				while ( left > current.MaxUnfrozenTotal )
				{
					// Whoever has the most pays first, with the build they keep last and what they are not using before
					// what they are. A kept build in use that fits the part limit is left alone here too.
					var next = all.Where( x => !x.Frozen && !(Kept( x ) && x.Used && (bodies <= 0 || x.Roots <= bodies)) )
						.OrderByDescending( x => mine.GetValueOrDefault( x.Owner ) ).ThenBy( x => Kept( x ) ? 1 : 0 )
						.ThenBy( x => x.Used ? 1 : 0 ).FirstOrDefault();
					if ( next is null ) break;
					froze |= Take( next, mine );
					left -= next.Roots;
				}
				notices.Send( "frozen_total" );
			}
		}

		if ( froze ) log.Report( "cap", $"froze props and builds over the unfrozen limits: {unfrozen.Count} unfrozen roots" );
		else
		{
			quiet = signature;
			quietUntil = RealTime.Now + 5;
		}
	}

	bool Take( Unit unit, Dictionary<Guid, int> mine )
	{
		Freeze( unit.Parts );
		unit.Frozen = true;
		foreach ( var pair in unit.Owned )
			if ( mine.ContainsKey( pair.Key ) ) mine[pair.Key] -= pair.Value;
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
	/// stand on their own, then ones that drive themselves. What is in use is spared the first time only: after
	/// that the largest of it goes too. Returns how many props and builds it took.</summary>
	public int LagSpike( List<SafeguardPropSafety> tracked, SafeguardPhysicsRules current )
	{
		if ( sinceLagAction > 60f ) lagStage = spikes = 0;
		sinceLagAction = 0;
		spikes++;
		var moving = tracked.Where( x => x.IsValid() && x.GameObject.IsValid() && !x.GameObject.IsDestroyed && Awake( x.GameObject ) ).ToList();
		if ( moving.Count == 0 ) return 0;
		groups.Read( moving[0].GameObject.Scene );
		var units = Units( moving );
		var idle = units.Where( x => !x.Used ).ToList();
		int Kind( Unit unit ) => SafeguardUse.Driven( unit.Parts ) ? 2 : unit.Parts.Count > 1 ? 1 : 0;

		var taken = new List<Unit>();
		for ( ; lagStage <= 2 && taken.Count == 0; lagStage++ )
			taken = idle.Where( x => Kind( x ) <= lagStage ).ToList();
		// Everything idle was taken once already: whatever moves again.
		if ( taken.Count == 0 ) taken = idle;
		if ( spikes > 1 && units.Where( x => x.Used ).OrderByDescending( x => x.Parts.Count ).FirstOrDefault() is { } largest )
			taken.Add( largest );
		if ( taken.Count == 0 ) return 0;

		var remove = current.LagAction == SafeguardLagAction.Remove;
		foreach ( var unit in taken )
		{
			notices.Add( unit.Parts );
			// Nothing someone uses is ever destroyed.
			if ( !remove || unit.Used ) Freeze( unit.Parts );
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
