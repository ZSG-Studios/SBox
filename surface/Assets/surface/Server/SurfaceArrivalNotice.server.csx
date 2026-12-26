//
// Host only. What arriving props lost (paste, save or blueprint), told once per paste and not per prop.
//

/// <summary>
/// Collects the props that arrived without all of their Surface look, and sends each owner one notice:
/// how many, and why. Props without an owner, as after loading a save, are told to the host.
/// </summary>
public static class SurfaceArrivalNotice
{
	/// <summary>Over the player's limit: the whole look was removed.</summary>
	public const string Limit = "limit";

	/// <summary>The server's rules don't allow the look, or part of it.</summary>
	public const string Blocked = "blocked";

	/// <summary>A material couldn't be loaded.</summary>
	public const string Missing = "missing";

	const float Quiet = 0.5f;
	const float Longest = 30f;

	sealed class SurfaceArrivalBatch
	{
		public readonly Dictionary<GameObject, string> Lost = new();
		public int Fetching;
		public float First;
		public float Last;
	}

	sealed class SurfaceArrivalState
	{
		public readonly Dictionary<Connection, SurfaceArrivalBatch> Batches = new();
		public GameObject Ticker;
	}

	static readonly SurfaceArrivalState state = new();

	/// <summary>Record that a prop lost its look or part of it. A prop counts once, under its worst reason.</summary>
	public static void Lost( Connection owner, GameObject prop, string reason )
	{
		var batch = Open( owner, prop.Scene );
		if ( batch is null ) return;
		if ( !batch.Lost.TryGetValue( prop, out var known ) || reason == Limit || known == Missing ) batch.Lost[prop] = reason;
	}

	/// <summary>A material of an arriving prop is being fetched: hold the notice until it is settled.</summary>
	public static void Fetching( Connection owner, GameObject prop )
	{
		var batch = Open( owner, prop.Scene );
		if ( batch is not null ) batch.Fetching++;
	}

	/// <summary>The fetches of one arriving prop are settled.</summary>
	public static void Fetched( Connection owner )
	{
		var key = Key( owner );
		if ( key is not null && state.Batches.TryGetValue( key, out var batch ) ) batch.Fetching--;
	}

	/// <summary>
	/// Send the notices that are due, or all of them with <paramref name="all"/>. Returns what was sent.
	/// </summary>
	public static List<SurfaceArrivalNote> Flush( bool all )
	{
		var sent = new List<SurfaceArrivalNote>();
		foreach ( var owner in state.Batches.Keys.ToList() )
		{
			var batch = state.Batches[owner];
			var waiting = batch.Fetching > 0 && Time.Now - batch.First < Longest;
			if ( !all && ( waiting || Time.Now - batch.Last < Quiet ) ) continue;

			// A fetch that has not answered yet keeps the batch, so its loss is still told.
			if ( batch.Lost.Count > 0 ) sent.Add( Send( owner, batch ) );
			if ( batch.Fetching > 0 && !all )
			{
				batch.Lost.Clear();
				batch.First = Time.Now;
				continue;
			}

			state.Batches.Remove( owner );
		}

		return sent;
	}

	/// <summary>Drop what has not been sent.</summary>
	public static void Clear() => state.Batches.Clear();

	public static void Tick( GameObject ticker )
	{
		Flush( false );
		if ( state.Batches.Count == 0 ) ticker.Destroy();
	}

	static Connection Key( Connection owner ) => owner ?? Connection.Host ?? Connection.Local;

	static SurfaceArrivalBatch Open( Connection owner, Scene scene )
	{
		var key = Key( owner );
		if ( key is null ) return null;

		if ( !state.Ticker.IsValid() || state.Ticker.IsDestroyed || state.Ticker.Scene != scene )
		{
			var go = new GameObject( scene, true, "surface arrival notice" );
			go.Flags |= GameObjectFlags.NotNetworked | GameObjectFlags.NotSaved | GameObjectFlags.Hidden;
			go.NetworkMode = NetworkMode.Never;
			go.AddComponent<SurfaceArrivalTicker>();
			state.Ticker = go;
		}

		if ( !state.Batches.TryGetValue( key, out var batch ) ) state.Batches[key] = batch = new SurfaceArrivalBatch { First = Time.Now };
		batch.Last = Time.Now;
		return batch;
	}

	static SurfaceArrivalNote Send( Connection owner, SurfaceArrivalBatch batch )
	{
		var limit = batch.Lost.Values.Count( x => x == Limit );
		var blocked = batch.Lost.Values.Count( x => x == Blocked );
		var missing = batch.Lost.Values.Count( x => x == Missing );
		var count = batch.Lost.Count;

		var phrase = limit == count ? "#surface.lost.limit"
			: blocked == count ? "#surface.lost.blocked"
			: missing == count ? "#surface.lost.missing"
			: "#surface.lost.mixed";
		var tokens = new Dictionary<string, string>
		{
			{ "count", count.ToString() },
			{ "limit", limit.ToString() },
			{ "blocked", blocked.ToString() },
			{ "missing", missing.ToString() },
			{ "max", SurfaceServerHost.Policy().MaxEditedPerPlayer.ToString() }
		};

		Notices.SendLocalizedNotice( owner, "block", SurfaceLook.Invalid, phrase, tokens, 10 );
		Log.Info( $"Surface: {count} arriving props lost their look or part of it for {owner.DisplayName} ({limit} over the limit, {blocked} not allowed, {missing} material not loaded)" );
		return new SurfaceArrivalNote { Owner = owner, Phrase = phrase, Tokens = tokens };
	}
}

/// <summary>One notice as it was sent.</summary>
public sealed class SurfaceArrivalNote
{
	public Connection Owner { get; set; }
	public string Phrase { get; set; }
	public Dictionary<string, string> Tokens { get; set; }
}

/// <summary>
/// Host only. Sends the collected notices once a paste has settled, then removes itself.
/// </summary>
public sealed class SurfaceArrivalTicker : Component
{
	protected override void OnUpdate() => SurfaceArrivalNotice.Tick( GameObject );
}
