namespace DarkRPNext;

/// <summary>
/// Host: city fixtures and map objects belong to the city. Only admins may move, freeze, delete or tool them; players,
/// business owners included, may not. Use (Pressable) and each module's own RPCs (store restock, ATM, NPC talk) are
/// not ownership actions and are unaffected.
/// <para>
/// Every scene root the city placed gets an <see cref="Ownable"/> owned by <see cref="Connection.Host"/> (on the host,
/// <c>Connection.Find</c> resolves that id to the host itself) plus a host-only <see cref="DrnCityLock"/>. Sandbox's
/// <c>GameObject.HasAccess</c> then refuses every non-admin caller of its tool, remover, duplicator and inspector RPCs,
/// and DrnCityLock refuses the physgun, which Sandbox never checks.
/// </para>
/// City-placed means a root with something to aim at (a collider or a model) that is not the world or terrain, not a
/// player or carried by one, not debris, not in Protection's ledger, and whose owner record is missing or empty.
/// Player builds are attributed when they spawn; one swept in between is handed back by PropProtection.Register, and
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
		if ( !PropProtection.Enabled || Connection.Host is not { } city || Connection.Find( city.Id ) != city ) return;
		var protection = PropProtection.Get( Scene );
		if ( seen.Count > 8192 ) seen.RemoveWhere( go => !go.IsValid() );
		foreach ( var root in Scene.Children.ToArray() )
		{
			if ( !root.IsValid() || root.IsDestroyed || !seen.Add( root ) ) continue;
			if ( CityPlaced( root, protection ) ) Lock( root, city );
		}
	}

	internal static bool CityPlaced( GameObject root, PropProtection protection )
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
		root.GetOrAddComponent<DrnCityLock>();
		root.Tags.Add( DrnCityLock.CityTag );
		if ( root.NetworkMode == NetworkMode.Object && root.Network.Active ) root.Network.Refresh();
	}
}
