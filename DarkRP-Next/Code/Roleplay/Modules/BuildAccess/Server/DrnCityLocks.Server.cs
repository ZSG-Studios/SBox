namespace DarkRPNext;

/// <summary>
/// Host: city fixtures and map objects belong to the city. Only admins may move, freeze, delete or tool them; players,
/// business owners included, may not. Use (Pressable) and each module's own RPCs (store restock, ATM, NPC talk) are
/// not ownership actions and are unaffected.
/// <para>
/// Every scene root the city placed gets an <see cref="Ownable"/> owned by <see cref="Connection.Host"/> (on the host,
/// <c>Connection.Find</c> resolves that id to the host itself) plus a host-only <see cref="DrnCityLock"/>. Sandbox's
/// <c>GameObject.HasAccess</c> then refuses every non-admin caller of its tool, remover, duplicator and inspector RPCs,
/// and DrnCityLock refuses the physgun.
/// </para>
/// City-placed means a root with something to aim at (a collider or a model) that is not the world or terrain, not a
/// player or carried by one, not debris, not in Protection's ledger, and whose owner record is missing or empty.
/// Player builds are attributed when they spawn; one swept in between is handed back by BuildLedger.Register, and
/// DrnCityLock stands down once the owner is not the host. Checked every two seconds; each root once.
/// </summary>
internal sealed class DrnCityLocks : GameObjectSystem<DrnCityLocks>
{
	/// <summary>
	/// On since Physics Safety 6ed9cf0: it skips roots carrying a locked DrnCityLock, so map props, NPCs and counters are
	/// never adopted as player props (ghosting, push guards). Set false to stop new locks without removing the code.
	/// </summary>
	internal static bool Armed => true;

	private readonly HashSet<GameObject> seen = new();
	private RealTimeSince sinceSweep = 1000;

	public DrnCityLocks( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 20, Sweep, "DarkRP city locks" );
	}

	private void Sweep()
	{
		if ( !Armed || !Networking.IsHost || sinceSweep < 2 || Scene is null || Scene.IsDestroyed || Scene.IsLoading ) return;
		sinceSweep = 0;
		if ( !BuildLedger.Enabled || Connection.Host is not { } city || Connection.Find( city.Id ) != city ) return;
		var protection = BuildLedger.Get( Scene );
		if ( seen.Count > 8192 ) seen.RemoveWhere( go => !go.IsValid() );
		foreach ( var root in Scene.Children.ToArray() )
		{
			if ( !root.IsValid() || root.IsDestroyed ) continue;
			// The map loads under one object, its ground included. Owning that object would make the ground the city's and
			// stop tools on it, so each thing inside is taken on its own and what is tagged world stays open.
			if ( root.Components.Get<MapInstance>( FindMode.EverythingInSelf ) is not null )
				foreach ( var piece in root.Children.ToArray() ) Claim( piece );
			else Claim( root );
		}

		void Claim( GameObject root )
		{
			if ( !root.IsValid() || root.IsDestroyed || !seen.Add( root ) ) return;
			if ( CityPlaced( root, protection ) ) Lock( root, city );
			// A map or a model still loading has nothing to aim at yet. Look again next sweep, or it never gets an owner
			// and the city does not protect it.
			else if ( !root.Components.Get<Collider>( FindMode.EverythingInSelfAndDescendants ).IsValid()
				&& !root.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) seen.Remove( root );
		}
	}

	internal static bool CityPlaced( GameObject root, BuildLedger protection )
	{
		if ( root.Tags.Has( "world" ) || root.Tags.Has( "player" ) || root.Tags.Has( "debris" ) ) return false;
		if ( root.Components.Get<Terrain>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) return false;
		if ( root.Components.Get<Player>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) return false;
		if ( protection?.OwnerAccount( root ) is not null ) return false;
		if ( root.Components.Get<Ownable>( FindMode.EverythingInSelf ) is { } owner && owner.IsValid() && !owner.OwnedBy( Guid.Empty ) )
			return false;
		return root.Components.Get<Collider>( FindMode.EverythingInSelfAndDescendants ).IsValid()
			|| root.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ).IsValid();
	}

	private static void Lock( GameObject root, Connection city )
	{
		var owner = root.Components.Get<Ownable>( FindMode.EverythingInSelf );
		if ( !owner.IsValid() ) owner = root.AddComponent<Ownable>();
		owner.Owner = city;
		// Circuit asks the prop owner before a player may set a PIN, on both sides. On a property door the title decides,
		// so clients never see the city's record there. The host still refuses every tool with it.
		if ( root.Components.Get<PropertyDoorMarker>( FindMode.EverythingInSelf ).IsValid() ) owner.Flags |= ComponentFlags.NotNetworked;
		root.GetOrAddComponent<DrnCityLock>();
		root.Tags.Add( DrnCityLock.CityTag );
		if ( root.NetworkMode == NetworkMode.Object && root.Network.Active ) root.Network.Refresh();
	}
}
