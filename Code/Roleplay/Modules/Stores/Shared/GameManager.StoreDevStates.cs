using DarkRPNext;

// Editor dev session: states a host shows that the dev test store couldn't, so Screen Check can see them without a server.
//   clerk        the test store gets Assets' clerk behind its counter while the NPC sells; when staff go on duty it walks
//                out the back on the nav mesh (or despawns), as GameManager.StoreClerkExit.Server.cs does; it returns once
//                the NPC sells again (B-15).
//   rp_dev_store_disable <product> [0|1]   take a product (or car) off the test store, as the store file's DisabledProducts does (R-56).
//   rp_dev_store_ship [0|1|arrive]         restocks become courier orders with Services' default shipping fee and arrive on
//                                          "arrive", as with Services shipments (U4-09).
public sealed partial class GameManager
{
#if !SERVER
	private const string DevStoreClerkPrefab = "prefabs/drn/npc/outfit_clerk.prefab";
	private const float DevStoreClerkBehind = 20f;

	private readonly HashSet<string> devStoreDisabled = new( StringComparer.Ordinal );
	private readonly Dictionary<string, int> devStoreOnOrder = new( StringComparer.Ordinal );
	private bool devStoreShipping;

	private GameObject devStoreClerk;
	private double devStoreClerkRetry;
	private (GameObject Npc, Vector3 Exit, double Until, Vector3 Last, double Moved)? devStoreLeaving;

	private void DevClearStoreClerk()
	{
		if ( devStoreClerk.IsValid() ) devStoreClerk.Destroy();
		devStoreClerk = null;
		if ( devStoreLeaving?.Npc is { } npc && npc.IsValid() ) npc.Destroy();
		devStoreLeaving = null;
	}

	private void DevStoreClerkTick( DrnStoreSite site )
	{
		DevAdvanceLeavingClerk();
		var want = DrnStoreRules.NpcSells( site.Mode );
		if ( want && !devStoreClerk.IsValid() && devStoreLeaving is null && RealTime.NowDouble >= devStoreClerkRetry )
		{
			devStoreClerk = DevSpawnStoreClerk( site );
			if ( !devStoreClerk.IsValid() ) devStoreClerkRetry = RealTime.NowDouble + 5;
		}
		else if ( site.Mode == DrnStoreMode.Staffed && devStoreClerk.IsValid() ) DevStoreClerkLeave( site );
		else if ( !want && devStoreClerk.IsValid() ) DevClearStoreClerk();
	}

	private GameObject DevSpawnStoreClerk( DrnStoreSite site )
	{
		try
		{
			var rotation = Rotation.FromYaw( site.WorldRotation.Yaw() );
			var at = new Transform( site.WorldPosition - rotation.Forward * DevStoreClerkBehind, rotation );
			var go = GameObject.Clone( DevStoreClerkPrefab, new CloneConfig { Transform = at, StartEnabled = false } );
			if ( !go.IsValid() ) return null;
			go.Name = "drn_store_clerk (dev)";
			go.Flags |= GameObjectFlags.NotSaved;
			go.Components.Create<DrnStoreUse>().Site = site.SiteKey;
			if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } npc ) npc.Yaw = rotation.Yaw();
			go.Enabled = true;
			Log.Info( "[drn.stores dev] the clerk is at the counter" );
			return go;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores dev] clerk not spawned: {error.Message}" );
			return null;
		}
	}

	private void DevStoreClerkLeave( DrnStoreSite site )
	{
		var go = devStoreClerk;
		devStoreClerk = null;
		foreach ( var use in go.Components.GetAll<DrnStoreUse>( FindMode.EverythingInSelfAndDescendants ).ToList() ) use.Destroy();
		var agent = go.Components.Get<NavMeshAgent>( FindMode.EverythingInSelfAndDescendants );
		if ( agent is null || Scene.NavMesh is not { IsEnabled: true } )
		{
			Log.Info( "[drn.stores dev] staff on duty: the clerk despawns (no nav mesh here)" );
			go.Destroy();
			return;
		}
		if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } npc ) npc.Enabled = false;
		var back = Rotation.FromYaw( site.WorldRotation.Yaw() ).Backward;
		var exit = Scene.NavMesh.GetClosestPoint( site.WorldPosition + back * 320f ) ?? go.WorldPosition;
		if ( exit.Distance( go.WorldPosition ) < 12f ) { go.Destroy(); return; }
		agent.MoveTo( exit );
		var now = RealTime.NowDouble;
		devStoreLeaving = (go, exit, now + 10, go.WorldPosition, now);
		Log.Info( "[drn.stores dev] staff on duty: the clerk walks out the back" );
	}

	private void DevAdvanceLeavingClerk()
	{
		if ( devStoreLeaving is not { } leaving ) return;
		if ( !leaving.Npc.IsValid() ) { devStoreLeaving = null; return; }
		var now = RealTime.NowDouble;
		var at = leaving.Npc.WorldPosition;
		if ( at.Distance( leaving.Last ) >= 12f ) devStoreLeaving = leaving = leaving with { Last = at, Moved = now };
		var arrived = at.WithZ( 0 ).Distance( leaving.Exit.WithZ( 0 ) ) <= 40f;
		if ( !arrived && now < leaving.Until && now - leaving.Moved < 2 ) return;
		Log.Info( $"[drn.stores dev] the clerk is gone ({(arrived ? "reached the back" : now >= leaving.Until ? "10 s up" : "blocked")})" );
		leaving.Npc.Destroy();
		devStoreLeaving = null;
	}

	/// <summary>Restock for the test store: instant, or a courier order while rp_dev_store_ship is on (not for cars).</summary>
	private string DevRestock( DrnStoreSite site, DevStoreItem product, int amount )
	{
		var wholesale = (long)product.Cost * amount;
		if ( devStoreShipping && site.Kind != DrnStoreKind.Car && DrnServiceRules.ShippingFee( 30, 2, 400, amount ) is int fee )
		{
			devStoreOnOrder[product.Id] = devStoreOnOrder.GetValueOrDefault( product.Id ) + amount;
			return $"[drn.stores dev] Ordered {amount} × {product.Name} for ${wholesale + fee:N0} (${fee:N0} shipping). A courier brings it to the store, or your staff can collect it at the depot. rp_dev_store_ship arrive delivers it now.";
		}
		devStoreStock[product.Id] = devStoreStock.GetValueOrDefault( product.Id ) + amount;
		return $"[drn.stores dev] bought {amount} × {product.Id} wholesale for ${wholesale:N0} from the business account; {devStoreStock[product.Id]} in stock";
	}

	[ConCmd( "rp_dev_store_disable", Help = "Editor dev session only: take a product off the test store, as the store file's DisabledProducts does. rp_dev_store_disable <product> [0|1]" )]
	public static void DevStoreDisable( string productId, int off = 1 )
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is null || !AddonMetadata.ValidId( productId ) ) return;
		if ( off != 0 ) manager.devStoreDisabled.Add( productId );
		else manager.devStoreDisabled.Remove( productId );
		Log.Info( $"[drn.stores dev] {productId} is {(off != 0 ? "off" : "back on")} the test store; disabled: {string.Join( ", ", manager.devStoreDisabled.DefaultIfEmpty( "none" ) )}" );
	}

	[ConCmd( "rp_dev_store_ship", Help = "Editor dev session only: restocks become courier orders (1), instant (0), or deliver every order now (arrive). rp_dev_store_ship [0|1|arrive]" )]
	public static void DevStoreShip( string what = "1" )
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is null ) return;
		switch ( what?.Trim().ToLowerInvariant() )
		{
			case "arrive":
				if ( manager.devStoreOnOrder.Count == 0 ) { Log.Info( "[drn.stores dev] nothing on order" ); return; }
				foreach ( var (id, units) in manager.devStoreOnOrder )
				{
					manager.devStoreStock[id] = manager.devStoreStock.GetValueOrDefault( id ) + units;
					Log.Info( $"[drn.stores dev] shipment arrived: {units} × {id}; {manager.devStoreStock[id]} in stock" );
				}
				manager.devStoreOnOrder.Clear();
				return;
			case "0":
				manager.devStoreShipping = false;
				Log.Info( "[drn.stores dev] restocks arrive at once" );
				return;
			default:
				manager.devStoreShipping = true;
				Log.Info( "[drn.stores dev] restocks are courier orders now ($30 + $2 a unit shipping, at most $400); rp_dev_store_ship arrive delivers them" );
				return;
		}
	}
#endif
}
