using DarkRPNext;

// Editor dev session only: the map's built-in store counters and clerks, so they can be checked without a dedicated
// server. Local objects, always city run, and removed when the session is off. Buying works as at the test store;
// staff, stock and trade commands stay on the rp_dev_store test store.
public sealed partial class GameManager
{
#if !SERVER
	private readonly List<(GameObject Counter, GameObject Clerk)> devBuiltInStores = new();
	private string devBuiltInMap;

	internal void DevBuiltInStoresTick()
	{
		if ( DevSessionFor( Connection.Local ) is null ) { DevClearBuiltInStores(); return; }
		var map = Scene.GetAll<MapInstance>().FirstOrDefault( x => x.IsValid() && x.Active )?.MapName;
		// A map cleanup removes them, so place them again.
		if ( map == devBuiltInMap && devBuiltInStores.All( x => x.Counter.IsValid() ) ) return;
		DevClearBuiltInStores();
		devBuiltInMap = map;
		foreach ( var spec in DrnStoreBuiltIns.For( map ) )
		{
			var go = Scene.CreateObject( false );
			go.Name = $"drn_store (dev) {spec.Id}";
			go.Tags.Add( DrnBusinessNpc.FixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			go.WorldPosition = spec.Position;
			go.WorldRotation = Rotation.FromYaw( spec.Yaw );
			var model = Model.Load( DrnStoreSite.DefaultCounterModel );
			if ( model is null || model.IsError ) model = Model.Load( DrnStoreSite.FallbackCounterModel );
			if ( !spec.MapCounter ) go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			var site = go.Components.Create<DrnStoreSite>();
			site.SiteId = spec.Id;
			site.Kind = spec.Kind;
			site.Title = spec.Title;
			site.Mode = DrnStoreMode.City;
			site.Markup = DrnStoreRules.CityMarkup;
			go.Components.Create<DrnStoreUse>().Site = go.Id;
			go.Enabled = true;
			devBuiltInStores.Add( (go, DevSpawnStoreClerk( site )) );
		}
		if ( devBuiltInStores.Count > 0 ) Log.Info( $"[drn.stores dev] {devBuiltInStores.Count} built-in stores placed on {map}" );
	}

	internal void DevClearBuiltInStores()
	{
		foreach ( var (counter, clerk) in devBuiltInStores )
		{
			if ( counter.IsValid() ) counter.Destroy();
			if ( clerk.IsValid() ) clerk.Destroy();
		}
		devBuiltInStores.Clear();
		devBuiltInMap = null;
	}
#endif
}
