namespace DarkRPNext;

/// <summary>Host-only mapping from authored scene markers to validated groups. No title changes.</summary>
internal sealed class PropertyBindings : GameObjectSystem<PropertyBindings>, ISceneStartup
{
	private sealed record Bound( PropertyDoorMarker Marker, PropertyDoorBinding Door );
	private sealed record DirectoryEntry( PropertyGroupDefinition Group, GameObject[] Targets );
	private sealed record Snapshot( MapInstance Map, string Id, Dictionary<GameObject, Bound> Doors, PropertyPrices Prices,
		PropertyLabelsConfig Labels, DirectoryEntry[] Directory, bool PricedOnly );
	private Snapshot active;
	private object latestRefresh;
	// Retained inspection prices cannot authorize a purchase after a failed refresh.
	internal object PurchaseGeneration { get; private set; }

	public PropertyBindings( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		active = null;
		if ( Application.IsDedicatedServer && !Game.IsOnMenu ) Refresh();
	}

	[ConCmd( "rp_property_refresh", ConVarFlags.Server | ConVarFlags.Admin, Help = "Revalidate map door markers, groups and optional prices." )]
	public static void RefreshCommand( Connection caller )
	{
		if ( Application.IsDedicatedServer && caller?.IsHost == true && Game.ActiveScene.IsValid() )
			Get( Game.ActiveScene )?.Refresh();
	}

	private MapInstance CurrentMap()
	{
		var maps = Scene.GetAllComponents<MapInstance>().Where( m => m.IsValid() && m.Scene == Scene && m.Active && m.UseMapFromLaunch && m.IsLoaded ).Take( 2 ).ToArray();
		return maps.Length == 1 ? maps[0] : null;
	}

	/// <summary>Rebind now (DrnPropertyDoors.RequestRefresh). Same checks as the startup refresh.</summary>
	internal void RefreshNow() => Refresh();

	private void Refresh()
	{
		// A nested reload may publish a newer map or remove a price during discovery.
		PurchaseGeneration = null;
		var attempt = latestRefresh = new object();
		var map = CurrentMap();
		if ( latestRefresh != attempt ) return;
		var id = RpConfig.NormalizeMapId( map?.MapName );
		if ( active?.Map != map || active?.Id != id ) active = null;
		if ( id.Length == 0 ) return;
		if ( !TryBuildSnapshot( map, id, out var candidate, out var skipped, out var error ) )
		{
			Log.Warning( $"Property refresh rejected on {id}. {error}" );
			return;
		}

		if ( latestRefresh != attempt ) return;
		if ( map != CurrentMap() || latestRefresh != attempt
			|| !map.IsValid() || RpConfig.NormalizeMapId( map.MapName ) != id ) return;
		active = candidate;
		PurchaseGeneration = candidate is null ? null : attempt;
		if ( candidate is not null )
			Log.Info( $"Bound {candidate.Doors.Count} property doors on {id}." );
		foreach ( var line in skipped )
		{
			if ( line.StartsWith( "marker ", StringComparison.Ordinal ) )
				Log.Warning( $"Property door skipped on {id}: {line}. Its door is not property until its group is in the catalogue." );
			else
				Log.Info( $"Property group skipped on {id}: {line}. Not usable or for sale until every door has a marker." );
		}
	}

	private bool TryBuildSnapshot( MapInstance map, string id, out Snapshot candidate, out List<string> skipped, out string error )
	{
		candidate = null;
		skipped = new List<string>();
		error = "Check mounted property group definitions for invalid or duplicate entries.";
		try
		{
			if ( !PropertyGroupCatalog.TryDiscover( out var catalog, out _ ) ) return false;

			error = "Match active door markers to this map's group keys: every key once, one marker per object.";
			var markers = Scene.GetAllComponents<PropertyDoorMarker>().Where( m => m.IsValid() && m.Active ).ToArray();
			if ( markers.Length == 0 && !catalog.Groups.Any( g => g.MapId == id ) )
			{
				error = null;
				return true;
			}
			// Marker conflicts reject everything; an unmatched marker or a group missing a marker (a runtime door that did not install) is skipped.
			if ( !PropertyDoorBinder.TryBind( catalog, id, markers, out var bindings, out skipped, out var bindError ) )
			{
				error = bindError;
				return false;
			}

			var byKey = bindings.ToDictionary( b => b.Door.DoorKey, b => b.Marker, StringComparer.Ordinal );
			var doors = new Dictionary<GameObject, Bound>();
			foreach ( var binding in bindings )
				if ( !doors.TryAdd( binding.Marker.GameObject, new Bound( binding.Marker, binding.Door ) ) ) return false;
			var boundGroups = bindings.Select( b => b.Door.Group.GroupId ).ToHashSet( StringComparer.Ordinal );

			var trusted = catalog.Groups.Select( g => (g.MapId, g.GroupId) ).ToArray();
			var prices = new PropertyPrices();
			var path = $"darkrp/property-prices/{id}.json";
			error = $"Cannot check {path}. Check server read access.";
			if ( (FileSystem.Data.FileExists( path ) || PropertyPrices.BuiltIn.ContainsKey( id ))
				&& !prices.TryReload( id, trusted, out var priceError ) )
			{
				error = priceError;
				return false;
			}

			// Optional display text never replaces an authored group or changes its price.
			var labels = new PropertyLabelsConfig();
			if ( !labels.TryReload( id, trusted, out _ ) )
				labels = null;
			var directory = new PropertyDirectoryConfig();
			var entries = Array.Empty<DirectoryEntry>();
			if ( directory.TryReload( id, trusted, out _ ) && directory.Groups.Count > 0 )
			{
				// Only bound groups: every key of each is matched. Keep the original targets for later validation.
				var groups = catalog.Groups.ToDictionary( group => group.GroupId, StringComparer.Ordinal );
				entries = directory.Groups.Where( boundGroups.Contains ).Select( key => groups[key] )
					.Select( group => new DirectoryEntry( group, group.DoorKeys.Select( key => byKey[key].GameObject ).ToArray() ) )
					.ToArray();
			}
			candidate = new Snapshot( map, id, doors, prices, labels, entries, directory.PricedOnly );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

#if SANDBOX
	// Keep the fitted door implementation out of the Property module.
	internal static bool FittedDoorLocked( GameObject target )
	{
		var leaf = target.GetComponent<DowntownDoor>( true );
		return leaf.IsValid() && leaf.Active && leaf.IsLocked;
	}
#endif

	internal static string PriceText( int? price, bool french )
	{
		if ( price is not int amount ) return french ? "Aucun prix indiqué" : "No listed price";
		return french ? $"Prix configuré : {DrnMoney.Number( amount )} $" : $"Configured price {DrnMoney.Text( amount )}";
	}

	internal string DirectoryPage( int page, bool french, int? maximum = null )
	{
		const int size = 4;
		var snapshot = active;
		if ( maximum is <= 0 || page is < 1 or > 8 || snapshot is null || snapshot.Directory.Length == 0
			|| !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| Scene != Game.ActiveScene || Get( Scene ) != this || !RpConfig.Current.Enabled( "Property" )
			|| !snapshot.Map.IsValid() || snapshot.Map != CurrentMap()
			|| snapshot.Id != RpConfig.NormalizeMapId( snapshot.Map.MapName ) ) return null;

		var first = (page - 1) * size;
		var matched = 0;
		var rows = new List<string>( size + 1 );
		foreach ( var entry in snapshot.Directory )
		{
			foreach ( var target in entry.Targets )
			{
				if ( !target.IsValid() || target.Scene != Scene || !snapshot.Doors.TryGetValue( target, out var bound )
					|| !bound.Marker.IsValid() || !bound.Marker.Active || bound.Marker.GameObject != target
					|| bound.Marker.DoorKey != bound.Door.DoorKey ) return null;
			}
			var id = entry.Group.GroupId;
			int? price = snapshot.Prices.TryGetPrice( snapshot.Id, id, out var amount ) ? amount : null;
			if ( price is null && (snapshot.PricedOnly || maximum.HasValue) ) continue;
			if ( maximum is int limit && price > limit ) continue;
			if ( matched++ < first || rows.Count == size ) continue;
			var title = snapshot.Labels?.Get( snapshot.Id, id, french ) ?? entry.Group.Title;
			rows.Add( $"{title} | {PriceText( price, french )}" );
		}
		if ( rows.Count == 0 ) return french ? "Aucune propriété sur cette page." : "No properties on that page.";
		if ( matched > first + size )
		{
			var command = maximum is int budget ? $"rp_property_budget {budget}" : "rp_properties";
			rows.Add( french ? $"Page suivante : {command} {page + 1} true" : $"Next page: {command} {page + 1}" );
		}
		return ReferenceEquals( active, snapshot ) ? string.Join( "\n", rows ) : null;
	}

	internal bool TryResolve( GameObject target, out PropertyDoorBinding door, out int? price ) =>
		TryResolve( target, out door, out price, null, out _ );

	internal bool TryResolve( GameObject target, out PropertyDoorBinding door, out int? price, bool? french, out string title )
	{
		title = null;
		door = default;
		price = null;
		var snapshot = active;
		if ( !Application.IsDedicatedServer || snapshot is null || !target.IsValid() || target.Scene != Scene
			|| !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Property" ) ) return false;
		if ( !ReferenceEquals( active, snapshot ) ) return false;
		if ( !snapshot.Map.IsValid() || snapshot.Map != CurrentMap()
			|| snapshot.Id != RpConfig.NormalizeMapId( snapshot.Map.MapName ) )
		{
			if ( ReferenceEquals( active, snapshot ) ) active = null;
			return false;
		}
		if ( !ReferenceEquals( active, snapshot ) || !snapshot.Doors.TryGetValue( target, out var entry ) || !entry.Marker.IsValid() || !entry.Marker.Active
			|| entry.Marker.GameObject != target || entry.Marker.DoorKey != entry.Door.DoorKey ) return false;
		door = entry.Door;
		title = french is bool language ? snapshot.Labels?.Get( snapshot.Id, door.Group.GroupId, language ) ?? door.Group.Title : door.Group.Title;
		if ( snapshot.Prices.TryGetPrice( snapshot.Id, door.Group.GroupId, out var amount ) ) price = amount;
		return true;
	}

	/// <summary>Groups bound on the current map: one door object each (its lowest key) and the configured price, if any.</summary>
	internal IReadOnlyList<(PropertyKey Key, GameObject Target, int? Price)> BoundGroups()
	{
		var snapshot = active;
		if ( !Application.IsDedicatedServer || snapshot is null || !snapshot.Map.IsValid() || snapshot.Map != CurrentMap()
			|| snapshot.Id != RpConfig.NormalizeMapId( snapshot.Map.MapName ) ) return Array.Empty<(PropertyKey, GameObject, int?)>();
		return snapshot.Doors.Values
			.GroupBy( bound => bound.Door.Group.GroupId, StringComparer.Ordinal )
			.Select( group =>
			{
				var first = group.OrderBy( bound => bound.Door.DoorKey, StringComparer.Ordinal ).First();
				int? price = snapshot.Prices.TryGetPrice( snapshot.Id, group.Key, out var amount ) ? amount : null;
				return (new PropertyKey( first.Door.Group.MapId, group.Key ), first.Marker.GameObject, price);
			} )
			.ToArray();
	}

	internal bool IsBound( PropertyKey key ) => BoundGroups().Any( group => group.Key == key );

	/// <summary>The current map id, or null while no bindings are live.</summary>
	internal string MapId => active?.Id;

	/// <summary>Every bound door key of one group on the current map.</summary>
	internal IReadOnlyCollection<string> DoorKeysOf( string groupId ) => active?.Doors.Values
		.Where( bound => bound.Door.Group.GroupId == groupId ).Select( bound => bound.Door.DoorKey ).ToArray();
}
