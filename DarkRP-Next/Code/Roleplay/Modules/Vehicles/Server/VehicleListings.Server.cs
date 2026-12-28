namespace DarkRPNext;

internal sealed class VehicleListings : GameObjectSystem<VehicleListings>, ISceneStartup
{
	private object latestRefresh;
	private VehiclePrices prices = new();
	private bool? publishedOrder;
	private VehicleLabelsConfig labels;
	private IReadOnlyList<VehicleModel> approved;
	private IReadOnlyList<VehicleModel> budgetOrder;
	private IReadOnlyDictionary<string, string> garageModels;

	public VehicleListings( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( Application.IsDedicatedServer && !Game.IsOnMenu ) Refresh();
	}

	[ConCmd( "rp_vehicles_refresh", ConVarFlags.Server | ConVarFlags.Admin, Help = "Refresh vehicle definitions and server prices together." )]
	public static void Reload( Connection caller )
	{
		if ( Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true && Game.ActiveScene.IsValid() )
			Get( Game.ActiveScene )?.Refresh();
	}

	private static bool OperatorCurrent( Connection caller, Scene scene ) =>
		Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true
		&& !Game.IsOnMenu && scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor;

	[ConCmd( "rp_vehicles_unpriced", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List mounted vehicle IDs with no price rule. Explicitly blocked IDs are excluded. Usage: rp_vehicles_unpriced [page]." )]
	public static void ListUnpriced( Connection caller, int page = 1 ) =>
		ListVehicleRules( caller, page, blocked: false );

	[ConCmd( "rp_vehicles_blocked", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List mounted vehicle IDs explicitly blocked by the active price rules. Usage: rp_vehicles_blocked [page]." )]
	public static void ListBlocked( Connection caller, int page = 1 ) =>
		ListVehicleRules( caller, page, blocked: true );

	private static void ListVehicleRules( Connection caller, int page, bool blocked )
	{
		var scene = Game.ActiveScene;
		if ( !OperatorCurrent( caller, scene ) ) return;
		var listings = Get( scene );
		if ( listings?.approved is not { } snapshot )
		{
			Log.Info( "Vehicle catalog paused or unavailable." );
			return;
		}
		var current = listings.CatalogCurrent( invalidate: false );
		if ( !OperatorCurrent( caller, scene ) || !ReferenceEquals( Get( scene ), listings )
			|| !listings.IsCurrentInspection( snapshot ) ) return;
		if ( !current )
		{
			Log.Info( "Vehicle catalog unavailable. Mounted definitions do not match the active snapshot." );
			return;
		}

		// The approved snapshot is in ordinal ID order. A present key with a null price is an explicit block.
		const int size = 8;
		var rules = listings.prices.AcceptedRules;
		var ids = snapshot.Where( model => blocked
			? rules != null && rules.TryGetValue( model.Id, out var price ) && price is null
			: rules is null || !rules.ContainsKey( model.Id ) )
			.Select( model => model.Id ).ToArray();
		var pages = Math.Max( 1, (ids.Length + size - 1) / size );
		if ( page < 1 || page > pages )
		{
			Log.Warning( blocked ? $"Choose a blocked vehicle page from 1 to {pages}."
				: $"Choose an unpriced vehicle page from 1 to {pages}." );
			return;
		}
		if ( ids.Length == 0 )
		{
			Log.Info( blocked ? "No blocked vehicle models." : "No unpriced vehicle models." );
			return;
		}
		var title = blocked ? "Blocked vehicle models" : "Unpriced vehicle models";
		Log.Info( $"{title} · {ids.Length} total · Page {page}/{pages}" );
		foreach ( var id in ids.Skip( (page - 1) * size ).Take( size ) ) Log.Info( id );
	}

	[ConCmd( "rp_vehicles_check", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Inspect the current catalog without refreshing it. Usage: rp_vehicles_check <pack.vehicle>." )]
	public static void CheckListing( Connection caller, string id )
	{
		var scene = Game.ActiveScene;
		if ( !OperatorCurrent( caller, scene ) ) return;
		if ( !AddonMetadata.ValidId( id ) )
		{
			Log.Warning( "Use rp_vehicles_check with an exact lowercase pack.vehicle ID." );
			return;
		}

		var listings = Get( scene );
		if ( listings is null || listings.approved is null )
		{
			Log.Info( "Vehicle catalog paused or unavailable." );
			return;
		}
		var snapshot = listings.approved;
		var current = listings.CatalogCurrent( out var mounted, invalidate: false );
		if ( !OperatorCurrent( caller, scene ) || !ReferenceEquals( Get( scene ), listings ) || !listings.IsCurrentInspection( snapshot ) ) return;
		if ( mounted != null && !mounted.Any( model => model.Id == id ) )
			Log.Info( "Vehicle model missing from current mounts." );
		else if ( !current )
			Log.Info( "Vehicle catalog unavailable. Mounted definitions do not match the active snapshot." );
		else if ( listings.prices.TryGetPrice( id, out var price ) )
			Log.Info( $"Vehicle listed at ${price}." );
		else if ( listings.prices.AcceptedRules is { } rules && rules.TryGetValue( id, out var rule ) && rule is null )
			Log.Info( "Vehicle listing explicitly blocked." );
		else
			Log.Info( "Vehicle mounted but unpriced." );
	}

	private void Refresh()
	{
		var scene = Scene;
		bool CurrentHost() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
			&& scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor
			&& Scene == scene && ReferenceEquals( Get( scene ), this );
		if ( !CurrentHost() ) return;
		var attempt = latestRefresh = new object();
		bool CurrentAttempt() => CurrentHost() && ReferenceEquals( latestRefresh, attempt );

		// Keep reads paused during discovery. Only this attempt's local candidates can change before publication.
		approved = null;
		garageModels = null;
		var discovered = VehicleModelCatalog.TryDiscover( out var candidate, out var error );
		if ( !CurrentAttempt() ) return;
		if ( !discovered )
		{
			Log.Warning( $"Vehicle listings paused. {error}" );
			return;
		}

		var ids = candidate.Select( model => model.Id );
		var nextPrices = new VehiclePrices();
		var priced = nextPrices.TryReload( ids, out error );
		if ( !CurrentAttempt() ) return;
		// An absent file is allowed only before any price rules have been accepted, including an explicit {}.
		if ( !priced || (prices.AcceptedRules != null && nextPrices.AcceptedRules is null) )
		{
			error ??= $"Cannot load {VehiclePrices.Path}. Missing price file. Use {{}} to clear approvals.";
			Log.Warning( $"Vehicle listings paused. {error}" );
			return;
		}

		var order = new VehicleListingOrder();
		var ordered = order.TryReload( out error );
		if ( !CurrentAttempt() ) return;
		if ( !ordered || (publishedOrder.HasValue && !order.AcceptedOrder.HasValue) )
		{
			error ??= $"Missing {VehicleListingOrder.Path}. Use {{}} to restore defaults.";
			Log.Warning( $"Keeping previous vehicle listing order. {error}" );
			if ( !CurrentAttempt() ) return;
		}
		var nextOrder = order.AcceptedOrder ?? publishedOrder;
		var nextBudget = nextOrder == true
			? candidate.OrderBy( model => nextPrices.TryGetPrice( model.Id, out var price ) ? price : int.MaxValue )
				.ThenBy( model => model.Id, System.StringComparer.Ordinal ).ToArray()
			: candidate;
		var names = new VehicleLabelsConfig();
		var nextLabels = names.TryReload( ids, out _ ) ? names : null;
		if ( !CurrentAttempt() ) return;

		// No callbacks between the final identity check and making this catalog visible.
		prices = nextPrices;
		publishedOrder = nextOrder;
		budgetOrder = nextBudget;
		labels = nextLabels;
		approved = candidate;
		Log.Info( $"Vehicle listings refreshed from {candidate.Count} models." );
	}

	internal void ReadPublishedPrices( ref IReadOnlyDictionary<string, int?> baseline, ref bool paused, ref bool? affordableFirst )
	{
		if ( Scene != Game.ActiveScene || !Scene.IsValid() || Scene.IsDestroyed || Scene.IsEditor || Get( Scene ) != this ) return;
		baseline = prices.AcceptedRules;
		affordableFirst = publishedOrder;
		paused = approved is null;
	}

	private bool CatalogCurrent( bool invalidate = true ) => CatalogCurrent( out _, invalidate );

	private bool CatalogCurrent( out IReadOnlyList<VehicleModel> mounted, bool invalidate )
	{
		mounted = null;
		var snapshot = approved;
		if ( snapshot is null ) return false;
		if ( VehicleModelCatalog.TryDiscover( out var current, out _ ) && ReferenceEquals( snapshot, approved ) )
		{
			mounted = current;
			if ( snapshot.Select( Identity ).SequenceEqual( current.Select( Identity ) ) ) return true;
		}
		if ( invalidate && ReferenceEquals( snapshot, approved ) ) approved = null;
		return false;
	}

	// Parked vehicles have a physical model path. Never guess between IDs sharing a model.
	internal IReadOnlyDictionary<string, string> GarageModels()
	{
		if ( !CatalogCurrent() ) return null;
		return garageModels ??= BuildGarageModels();
	}

	// Host diagnostics must neither publish an approval nor invalidate the active snapshot.
	internal IReadOnlyDictionary<string, string> InspectGarage( out IReadOnlyList<VehicleModel> catalog,
		Action<IReadOnlyDictionary<string, string>> beforeDiscovery = null )
	{
		catalog = null;
		var snapshot = approved;
		if ( snapshot is null ) return null;
		// Model searches pin owner rows before mounted resource discovery can run callbacks.
		var models = garageModels;
		if ( beforeDiscovery is not null ) beforeDiscovery( models ??= BuildGarageModels() );
		if ( !ReferenceEquals( snapshot, approved ) || !CatalogCurrent( invalidate: false ) ) return null;
		catalog = snapshot;
		return models ?? BuildGarageModels();
	}

	internal bool IsCurrentInspection( IReadOnlyList<VehicleModel> catalog ) =>
		catalog is not null && ReferenceEquals( catalog, approved );

	private IReadOnlyDictionary<string, string> BuildGarageModels()
	{
		var models = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var group in approved.GroupBy( m => m.ModelPath, StringComparer.Ordinal ) )
		{
			var model = group.First();
			if ( group.Count() == 1 && prices.TryGetPrice( model.Id, out var price ) && price > 0 )
				models.Add( model.ModelPath, model.Id );
		}
		return models;
	}

	internal bool IsCurrentGarage( IReadOnlyDictionary<string, string> models ) =>
		approved is not null && ReferenceEquals( models, garageModels );

	internal string DisplayLabel( VehicleModel model, bool french ) =>
		labels?.Get( model.Id, french ) ?? model.DisplayName;

	// Call only after the active or parked row has passed its owner checks.
	internal bool MatchesOwnedMetadata( string id, string term, bool french ) =>
		labels?.MatchesMetadata( id, term, french, includeAliases: true ) == true;

	internal string Browse( int page ) => BrowsePage( page, null );

	internal string BrowseWithinBudget( int maximumPrice, int page ) => BrowsePage( page, maximumPrice );

	private const int PageSize = 3;

	private IEnumerable<(VehicleModel Model, int Price)> ListingRows( int page, int? maximumPrice, bool french, string term,
		Func<string, bool> eligible = null )
	{
		var skip = (page - 1) * PageSize;
		foreach ( var model in maximumPrice.HasValue ? budgetOrder : approved )
		{
			if ( !prices.TryGetPrice( model.Id, out var price ) || price > maximumPrice ) continue;
			if ( term is not null && !model.Id.Contains( term, System.StringComparison.OrdinalIgnoreCase )
				&& !model.DisplayName.Contains( term, System.StringComparison.OrdinalIgnoreCase )
				&& labels?.MatchesMetadata( model.Id, term, french, includeAliases: false ) != true ) continue;
			if ( eligible != null && !eligible( model.Id ) ) continue;
			if ( skip-- > 0 ) continue;
			yield return (model, price);
		}
	}

	internal (int First, int Second) ListingPrices( string first, string second, out IReadOnlyList<VehicleModel> catalog )
	{
		catalog = null;
		if ( !AddonMetadata.ValidId( first ) || (second != null && (second == first || !AddonMetadata.ValidId( second )))
			|| !CatalogCurrent( invalidate: false ) ) return (-1, -1);
		catalog = approved;
		return PublishedPrices( first, second, catalog );
	}

	private (int First, int Second) PublishedPrices( string first, string second, IReadOnlyList<VehicleModel> catalog )
	{
		var firstPrice = -1;
		var secondPrice = -1;
		foreach ( var model in catalog )
		{
			if ( model.Id != first && model.Id != second ) continue;
			if ( !prices.TryGetPrice( model.Id, out var price ) ) continue;
			if ( model.Id == first ) firstPrice = price;
			else secondPrice = price;
		}
		return (firstPrice, secondPrice);
	}

	internal (int FirstPrice, int FirstSeats, int SecondPrice, int SecondSeats)? ListingComparison(
		string first, string second, out Func<bool> current )
	{
		current = null;
		if ( first == second || !AddonMetadata.ValidId( first ) || !AddonMetadata.ValidId( second ) ) return null;
		var publication = PageSnapshot;
		var bindings = GarageBindings.Get( Scene );
		IReadOnlyDictionary<string, GarageBindings.ListingLayout> layouts = null;
		var models = InspectGarage( out var catalog, prior => layouts = bindings?.ListingLayouts( prior, 0, first, second ) );
		if ( models is null || !IsCurrentPage( publication ) || !IsCurrentInspection( catalog ) ) return null;
		var (firstPrice, secondPrice) = PublishedPrices( first, second, catalog );
		var left = layouts?.GetValueOrDefault( first );
		var right = layouts?.GetValueOrDefault( second );
		bool SameSource() => IsCurrentPage( publication ) && IsCurrentInspection( catalog )
			&& ReferenceEquals( bindings, GarageBindings.Get( Scene ) );
		current = () =>
		{
			if ( !SameSource() || left?.Current() == false || right?.Current() == false ) return false;
			// A previously unknown layout can become available during recipient filtering.
			var live = bindings?.ListingLayouts( models, 0, first, second );
			return live?.GetValueOrDefault( first )?.Total == left?.Total
				&& live?.GetValueOrDefault( second )?.Total == right?.Total && SameSource();
		};
		return (firstPrice, left?.Total ?? -1, secondPrice, right?.Total ?? -1);
	}

	internal string[] ListingChoices( int page, int? maximumPrice, bool french, string term, out IReadOnlyList<VehicleModel> catalog )
	{
		catalog = null;
		if ( page is < 1 or > 9999 || maximumPrice < 0 || term is null
			|| (term.Length > 0 && !Api.InventorySearch.IsValidPhrase( term )) || !CatalogCurrent() ) return null;
		catalog = approved;
		return ListingRows( page, maximumPrice, french, term.Length == 0 ? null : term )
			.Take( PageSize ).Select( row => row.Model.Id ).ToArray();
	}

	internal (string Id, int Price)? CheapestListing( string term, bool french, out IReadOnlyList<VehicleModel> catalog )
	{
		catalog = null;
		if ( term is null || (term.Length > 0 && !Api.InventorySearch.IsValidPhrase( term ))
			|| !CatalogCurrent( invalidate: false ) ) return null;
		catalog = approved;
		return LowestMatch( term.Length == 0 ? null : term, french );
	}

	internal IReadOnlyDictionary<string, GarageBindings.ListingLayout> ListingCapacities( string model, string second )
	{
		if ( !AddonMetadata.ValidId( model ) || (second != null && (second == model || !AddonMetadata.ValidId( second ))) )
			return null;
		var bindings = GarageBindings.Get( Scene );
		IReadOnlyDictionary<string, GarageBindings.ListingLayout> layouts = null;
		var models = InspectGarage( out _, prior =>
			layouts = bindings?.ListingLayouts( prior, 0, model, second ) );
		return models is null ? null : layouts;
	}

	private Func<string, int> PartyCapacity( string term, int passengers, out IReadOnlyList<VehicleModel> catalog,
		out Func<Func<string, int>> deliveryFilter )
	{
		catalog = null;
		deliveryFilter = null;
		if ( passengers is < 1 or > 8 || term is null || (term.Length > 0 && !Api.InventorySearch.IsValidPhrase( term )) )
			return null;

		var bindings = GarageBindings.Get( Scene );
		IReadOnlyDictionary<string, GarageBindings.ListingLayout> layouts = null;
		var models = InspectGarage( out catalog, prior => layouts = bindings?.ListingLayouts( prior, passengers ) );
		if ( models is null ) return null;
		static int Capacity( GarageBindings.ListingLayout layout ) => layout?.Current() == true ? layout.Total : -1;
		// An invalid layout can recover during filtering. Recheck all authored layouts
		// against the same model paths without repeating mounted resource discovery.
		deliveryFilter = () =>
		{
			if ( !ReferenceEquals( bindings, GarageBindings.Get( Scene ) ) ) return null;
			var current = bindings?.ListingLayouts( models, passengers );
			return id => Capacity( current?.GetValueOrDefault( id ) );
		};
		return id => Capacity( layouts?.GetValueOrDefault( id ) );
	}

	private Func<string, bool> PartyFilter( string term, int passengers, out IReadOnlyList<VehicleModel> catalog,
		out Func<Func<string, bool>> deliveryFilter )
	{
		var capacity = PartyCapacity( term, passengers, out catalog, out var refresh );
		if ( capacity is null )
		{
			deliveryFilter = null;
			return null;
		}
		deliveryFilter = () => refresh() is { } current ? id => current( id ) >= passengers : null;
		return id => capacity( id ) >= passengers;
	}

	internal (string Id, int Price, int Passengers)? RoomiestListing( string term, int? maximumPrice, bool french,
		out IReadOnlyList<VehicleModel> catalog, out Func<bool> layoutCurrent )
	{
		layoutCurrent = null;
		catalog = null;
		if ( maximumPrice < 0 ) return null;
		var capacity = PartyCapacity( term, 1, out catalog, out var refresh );
		if ( capacity is null ) return null;
		var snapshot = catalog;
		(string Id, int Price, int Passengers) Best( Func<string, int> seats )
		{
			(string Id, int Price, int Passengers) best = ("", -1, -1);
			foreach ( var (model, price) in ListingRows( 1, maximumPrice, french, term.Length == 0 ? null : term ) )
			{
				var total = seats( model.Id );
				if ( total < 1 || total < best.Passengers ) continue;
				if ( total == best.Passengers && (price > best.Price
					|| (price == best.Price && StringComparer.Ordinal.Compare( model.Id, best.Id ) >= 0)) ) continue;
				best = (model.Id, price, total);
			}
			return best;
		}
		var match = Best( capacity );
		layoutCurrent = () => IsCurrentInspection( snapshot ) && (match.Id.Length == 0 || capacity( match.Id ) == match.Passengers)
			&& refresh() is { } current && Best( current ) == match;
		return match;
	}

	internal string[] PartyListingChoices( int page, int? maximumPrice, bool french, string term, int passengers,
		out IReadOnlyList<VehicleModel> catalog, out Func<bool> layoutsCurrent )
	{
		catalog = null;
		layoutsCurrent = null;
		if ( page is < 1 or > 9999 || maximumPrice < 0 ) return null;
		var eligible = PartyFilter( term, passengers, out catalog, out var deliveryFilter );
		if ( eligible is null ) return null;
		var snapshot = catalog;
		IEnumerable<string> PageIds( Func<string, bool> filter ) => ListingRows( page, maximumPrice, french, term.Length == 0 ? null : term, filter )
			.Take( PageSize ).Select( row => row.Model.Id );
		var ids = PageIds( eligible ).ToArray();
		// Preserve the original layout checks and reject insertions before or on this page.
		layoutsCurrent = () => IsCurrentInspection( snapshot ) && PageIds( eligible ).SequenceEqual( ids, StringComparer.Ordinal )
			&& deliveryFilter() is { } current && PageIds( current ).SequenceEqual( ids, StringComparer.Ordinal );
		return ids;
	}

	internal (string Id, int Price)? CheapestPartyListing( string term, bool french, int passengers,
		out IReadOnlyList<VehicleModel> catalog, out Func<bool> layoutCurrent )
	{
		layoutCurrent = null;
		var eligible = PartyFilter( term, passengers, out catalog, out var deliveryFilter );
		if ( eligible is null ) return null;
		var snapshot = catalog;
		var search = term.Length == 0 ? null : term;
		var match = LowestMatch( search, french, eligible );
		layoutCurrent = () => IsCurrentInspection( snapshot ) && (match.Id.Length == 0 || eligible( match.Id ))
			&& deliveryFilter() is { } current && LowestMatch( search, french, current ) == match;
		return match;
	}

	private (string Id, int Price) LowestMatch( string term, bool french, Func<string, bool> eligible = null )
	{
		// Without a ceiling ListingRows follows ordinal model ID order, so the first equal price wins.
		var cheapestId = string.Empty;
		var minimum = -1;
		foreach ( var (model, price) in ListingRows( 1, null, french, term ) )
		{
			if ( minimum >= 0 && price >= minimum ) continue;
			if ( eligible != null && !eligible( model.Id ) ) continue;
			cheapestId = model.Id;
			minimum = price;
		}
		return (cheapestId, minimum);
	}

	internal string BrowsePage( int page, int? maximumPrice, bool? french = null, string term = null ) =>
		BrowsePageForReply( page, maximumPrice, french, term, out _ );

	internal (object Refresh, IReadOnlyList<VehicleModel> Catalog) PageSnapshot => (latestRefresh, approved);

	internal bool IsCurrentPage( (object Refresh, IReadOnlyList<VehicleModel> Catalog) snapshot ) =>
		ReferenceEquals( latestRefresh, snapshot.Refresh ) && ReferenceEquals( approved, snapshot.Catalog );

	internal string BrowsePageForReply( int page, int? maximumPrice, bool? french, string term,
		out (object Refresh, IReadOnlyList<VehicleModel> Catalog) snapshot )
	{
		snapshot = PageSnapshot;
		if ( term is not null && (!Api.InventorySearch.IsValidPhrase( term ) || page is < 1 or > 9999) )
			return french == true ? "Recherche de véhicule invalide." : "Invalid vehicle search.";
		if ( maximumPrice < 0 ) return french == true ? "Indiquez un budget de zéro ou plus." : "Enter a vehicle budget of zero or more.";
		var command = maximumPrice.HasValue ? $"rp_vehicle_budget {maximumPrice}" : "rp_vehicles";
		if ( page < 1 || page > int.MaxValue / PageSize ) return french == true ? "Choisissez une page à partir de 1." : $"Use {command} 1 to browse.";
		if ( !CatalogCurrent() )
		{
			// A genuine discovery failure pauses this catalog. A nested refresh has a different identity.
			snapshot.Catalog = null;
			return french == true ? "Annonces de véhicules indisponibles." : "Vehicle listings unavailable.";
		}

		var lines = new List<string>();
		foreach ( var (model, price) in ListingRows( page, maximumPrice, french == true, term ) )
		{
			if ( lines.Count == PageSize )
			{
				if ( term is not null && page == 9999 ) break;
				if ( term is not null && maximumPrice is int limit )
				{
					lines.Add( french == true
						? $"Page suivante {page + 1} · Recherche « {term} » · Maximum {DrnMoney.Number( limit )} $"
						: $"Next page {page + 1} · Search “{term}” · Maximum {DrnMoney.Text( limit )}" );
					break;
				}
				lines.Add( french switch
				{
					true => $"Page suivante : {page + 1}",
					false => $"Next page: {page + 1}",
					null => $"Next page: {command} {page + 1}"
				} );
				break;
			}
			var name = french is bool language ? DisplayLabel( model, language ) : model.DisplayName;
			lines.Add( french == true ? $"{name} ({model.Id}) — {DrnMoney.Number( price )} $" : $"{name} ({model.Id}) — {DrnMoney.Text( price )}" );
		}
		if ( lines.Count > 0 ) return string.Join( "\n", lines );
		if ( page == 1 && french is bool localized && maximumPrice is int budget )
		{
			var (cheapestId, minimum) = LowestMatch( term, localized );
			if ( minimum > budget )
				return localized
					? $"Aucun résultat dans ce budget. Le prix le plus bas est de {DrnMoney.Number( minimum )} $ ({cheapestId})."
					: $"No matches within budget. The lowest matching price is {DrnMoney.Text( minimum )} ({cheapestId}).";
		}
		if ( term is not null && maximumPrice.HasValue )
			return french == true ? "Aucun véhicule ne correspond à cette recherche et à ce budget sur cette page."
				: "No vehicles match this search and budget on this page.";
		if ( french == true ) return maximumPrice.HasValue ? "Aucun véhicule dans ce budget sur cette page." : "Aucune annonce de véhicule sur cette page.";
		return maximumPrice.HasValue ? "No vehicles within budget on this page." : "No vehicle listings on this page.";
	}

	private static (string, string, string) Identity( VehicleModel model ) =>
		(model.Id, model.DisplayName, model.ModelPath);
}

// Catalog models carry no seat metadata. Only the original scene chairs establish design capacity.
internal sealed partial class GarageBindings
{
	internal sealed record ListingLayout( int Total, Func<bool> Current );

	internal IReadOnlyDictionary<string, ListingLayout> ListingLayouts( IReadOnlyDictionary<string, string> models,
		int minimum, string exactModel = null, string secondModel = null )
	{
		if ( !initialized ) return null;
		var layouts = new Dictionary<string, ListingLayout>( StringComparer.Ordinal );
		var counts = new Dictionary<string, int>( StringComparer.Ordinal );
		foreach ( var id in orderedIds )
		{
			var car = authored[id];
			if ( !car.IsValid() || !car.GameObject.IsValid() || ApprovedModel( car, models, out _ ) is not { } model
				|| (exactModel != null && model != exactModel && model != secondModel)
				|| !authoredSeats.TryGetValue( id, out var original ) ) continue;
			var root = car.GameObject;
			var count = original.Count( item => item.Active && !item.Driver );
			// A single model ID cannot distinguish conflicting scene configurations.
			if ( !counts.TryAdd( model, count ) && counts[model] != count )
			{
				counts[model] = -1;
				layouts.Remove( model );
				continue;
			}
			if ( count < minimum || layouts.ContainsKey( model ) ) continue;
			bool Current()
			{
				if ( !ReferenceEquals( Get( Scene ), this ) || !ReferenceEquals( authored.GetValueOrDefault( id ), car )
					|| !ReferenceEquals( authoredSeats.GetValueOrDefault( id ), original )
					|| !car.IsValid() || car.Scene != Scene || !ReferenceEquals( car.GameObject, root )
					|| !root.IsValid() || root.IsDestroyed || root.Id != id || root.Root != root
					|| ApprovedModel( car, models, out _ ) != model
					|| !original.Any( item => item.Active && item.Driver && ReferenceEquals( item.Seat, car.Seat ) ) ) return false;
				return CurrentAuthoredChairs( root, original );
			}
			if ( Current() ) layouts.Add( model, new ListingLayout( count, Current ) );
		}
		return layouts;
	}
}

internal static partial class VehiclePriceComparison
{
	static partial void ReadPublished( ref IReadOnlyDictionary<string, int?> baseline, ref bool paused, ref bool? affordableFirst )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || !Game.ActiveScene.IsValid() ) return;
		VehicleListings.Get( Game.ActiveScene )?.ReadPublishedPrices( ref baseline, ref paused, ref affordableFirst );
	}
}
