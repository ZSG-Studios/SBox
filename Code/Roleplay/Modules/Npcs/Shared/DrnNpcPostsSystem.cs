namespace DarkRPNext;

/// <summary>
/// Host: keeps one business NPC standing at every NPC post of the loaded map (Docs/Places.md). Posts come from the
/// map's post file on a dedicated host (<c>darkrp/npcs/&lt;map&gt;.json</c>, DrnNpcPostsSystem.Server.cs) and from
/// <see cref="DrnNpcPostRules.BuiltIn"/> otherwise, including the editor dev session (<c>rp_dev_session 1</c>), so
/// the NPCs can be seen in editor play mode. Each NPC is Assets' outfit prefab with Server's
/// <see cref="DrnBusinessNpc"/> (a <c>drn_fixture</c>: unkillable, unpushable), plus a <see cref="DrnNpcPost"/> for
/// Use. NPCs are never saved and come back if removed. Nothing else is placed: no marker, label or arrow.
/// </summary>
internal sealed partial class DrnNpcPostsSystem : GameObjectSystem<DrnNpcPostsSystem>
{
	private const float ReconcileSeconds = 2f;
	private const float RetrySeconds = 10f;

	private readonly Dictionary<string, (DrnNpcPostSpec Spec, GameObject Npc)> spawned = new( StringComparer.Ordinal );
	private readonly Dictionary<string, RealTimeSince> failed = new( StringComparer.Ordinal );
	private string boundMap;
	private RealTimeSince sinceReconcile;
	private RealTimeSince sinceReady;
	private bool wasReady;

	public DrnNpcPostsSystem( Scene scene ) : base( scene )
	{
		if ( !scene.IsEditor ) Listen( Stage.StartUpdate, 6, Advance, "DarkRP Next NPC posts" );
	}

	/// <summary>The posts standing now (host only), by post id.</summary>
	internal IEnumerable<DrnNpcPostSpec> Standing => spawned.Values.Where( x => x.Npc.IsValid() ).Select( x => x.Spec );

	private bool Runs =>
		Networking.IsHost && (Application.IsDedicatedServer || DrnDevSession.Active)
		&& Scene == Game.ActiveScene && !Scene.IsLoading && GameManager.Current?.Scene == Scene;

	private void Advance()
	{
		if ( !Runs )
		{
			wasReady = false;
			if ( spawned.Count > 0 && !Networking.IsHost ) spawned.Clear();
			else if ( spawned.Count > 0 && !Application.IsDedicatedServer && !DrnDevSession.Active ) RemoveAll();
			return;
		}
		if ( !wasReady ) { wasReady = true; sinceReady = 0; }
		// Let the map settle.
		if ( sinceReady < 3f || sinceReconcile < ReconcileSeconds ) return;
		sinceReconcile = 0;
		Reconcile();
	}

	private void Reconcile()
	{
		var map = LoadedMap();
		if ( map != boundMap ) { RemoveAll(); boundMap = map; failed.Clear(); }
		if ( map is null ) return;

		var posts = Posts( map );
		var wanted = new HashSet<string>( posts.Select( x => x.Id ), StringComparer.Ordinal );
		foreach ( var id in spawned.Keys.ToList() )
		{
			var (spec, npc) = spawned[id];
			var now = posts.FirstOrDefault( x => x.Id == id );
			if ( !wanted.Contains( id ) || now != spec || !npc.IsValid() )
			{
				if ( npc.IsValid() ) npc.Destroy();
				spawned.Remove( id );
			}
		}

		foreach ( var spec in posts )
		{
			if ( spawned.ContainsKey( spec.Id ) ) continue;
			if ( failed.TryGetValue( spec.Id, out var since ) && since < RetrySeconds ) continue;
			GameObject npc = null;
			try { npc = Spawn( spec ); }
			catch ( Exception e ) { Log.Warning( $"[drn.npcs] {spec.Id} not spawned: {e.Message}" ); }
			if ( npc.IsValid() ) { spawned[spec.Id] = (spec, npc); failed.Remove( spec.Id ); }
			else failed[spec.Id] = 0;
		}
	}

	private IReadOnlyList<DrnNpcPostSpec> Posts( string map )
	{
		IReadOnlyList<DrnNpcPostSpec> posts = null;
		LoadConfigured( map, ref posts );
		return posts ?? DrnNpcPostRules.BuiltIn( map );
	}

	/// <summary>Dedicated host: the map's post file, or leave <paramref name="posts"/> null for the built-in list.</summary>
	partial void LoadConfigured( string map, ref IReadOnlyList<DrnNpcPostSpec> posts );

	private string LoadedMap()
	{
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
			if ( map.IsValid() && map.Active && map.IsLoaded && !string.IsNullOrEmpty( map.MapName ) )
				return map.MapName;
		return null;
	}

	private void RemoveAll()
	{
		foreach ( var (_, npc) in spawned.Values )
			if ( npc.IsValid() ) npc.Destroy();
		spawned.Clear();
	}

	private float FacingYaw( DrnNpcPostSpec spec )
	{
		if ( float.IsFinite( spec.Yaw ) ) return spec.Yaw;
		// Face the nearest player spawn, so players walking from it see the NPC's front.
		var nearest = Scene.GetAllComponents<SpawnPoint>().Where( s => s.IsValid() )
			.OrderBy( s => s.WorldPosition.DistanceSquared( spec.Position ) ).FirstOrDefault();
		var flat = nearest is null ? Vector3.Zero : (nearest.WorldPosition - spec.Position).WithZ( 0 );
		return flat.Length > 1f ? Rotation.LookAt( flat.Normal ).Yaw() : 0f;
	}

	private GameObject Spawn( DrnNpcPostSpec spec )
	{
		var yaw = FacingYaw( spec );
		var go = GameObject.Clone( spec.Prefab, new CloneConfig { Transform = new Transform( spec.Position, Rotation.FromYaw( yaw ) ), StartEnabled = false } );
		if ( !go.IsValid() ) { Log.Warning( $"[drn.npcs] {spec.Id}: prefab {spec.Prefab} missing" ); return null; }
		go.Name = $"drn_npc {spec.Id}";
		go.Tags.Add( DrnNpcPostRules.Tag );
		go.Flags |= GameObjectFlags.NotSaved;

		var post = go.Components.GetOrCreate<DrnNpcPost>();
		post.PostId = spec.Id;
		post.Kind = spec.Kind;
		post.DisplayName = spec.Name;
		post.Business = spec.Business;

		var npc = go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants );
		if ( npc is not null )
		{
			npc.Role = spec.Role;
			npc.Yaw = yaw;
		}

		if ( spec.Kind == DrnNpcPostKind.Teller )
		{
			// The teller's desk: a Banking ATM in front of the NPC, with no model or collider of its own, so Use lands on
			// the NPC (DrnNpcPost) and Banking's own host checks run on the desk when the screen opens. 70 units out puts it on
			// the customer's side of a counter or teller window (the bank's window is about 38 in front of the teller), so
			// Banking's reach and sight checks measure from where the customer stands.
			var desk = new GameObject( false, "drn_teller_desk" );
			desk.SetParent( go, false );
			desk.LocalPosition = Vector3.Forward * 70f;
			desk.Flags |= GameObjectFlags.NotSaved;
			desk.Components.Create<DrnAtm>().Label = spec.Name;
			desk.Enabled = true;
		}

		go.Enabled = true;
		npc?.FacePost();
		go.NetworkSpawn();
		return go;
	}
}
