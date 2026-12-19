using DarkRPNext;

public sealed partial class GameManager
{
	private void ShowGarageCapacity( Connection caller, bool french ) => ReadGarageOverview( caller, french, null );

	private void ShowDriverAccess( Connection caller, string id, bool french ) =>
		ReadGarageOverview( caller, french, id ?? string.Empty );

	private static GarageTitle[] GarageTitleRows( List<GarageTitle> titles, int page, bool french, out int pages )
	{
		const int size = 3;
		pages = titles.Count == 0 ? 1 : 1 + (titles.Count - 1) / size;
		if ( page < 1 || page > pages ) return null;
		return titles.OrderBy( title => title.Key is null )
			.ThenBy( title => french ? title.French : title.English, StringComparer.Ordinal )
			.ThenBy( title => title.Key, StringComparer.Ordinal ).ThenBy( title => title.Id )
			.Skip( (page - 1) * size ).Take( size ).ToArray();
	}

	private static string GarageTitlePage( List<GarageTitle> titles, int page, bool french, bool lockedOnly, bool labelMatches = false )
	{
		var selected = GarageTitleRows( titles, page, french, out var pages );
		if ( selected is null ) return french ? "Page de noms de véhicules invalide." : "Invalid vehicle title page.";
		if ( lockedOnly && titles.Count == 0 ) return french
			? "Aucun véhicule nommé avec accès invité verrouillé." : "No named vehicles with guest access locked.";
		if ( labelMatches && titles.Count == 0 ) return french ? "Aucun véhicule correspondant." : "No matching vehicles.";
		if ( titles.Count == 0 ) return french ? "Aucun véhicule nommé." : "No named vehicles.";

		var heading = lockedOnly ? (french ? "Accès invité verrouillé" : "Guest access locked")
			: (french ? "Noms des véhicules" : "Vehicle titles");
		var active = french ? "En activité" : "Active";
		var parked = french ? "Stationné" : "Parked";
		var locked = french ? " · Accès invité verrouillé" : " · Guest access locked";
		var rows = selected
			.Select( title => $"{(french ? title.French : title.English)} · {(title.Parked ? parked : active)}"
				+ (labelMatches ? $" · {title.Id:N}" : string.Empty)
				+ (title.Locked ? locked : string.Empty) );
		return $"{heading} · {page}/{pages}\n" + string.Join( "\n", rows );
	}

	private static string InvalidGarageModelPage( bool french ) =>
		french ? "Page de véhicules invalide." : "Invalid vehicle page.";

	private const int GarageChoiceSize = 3;

	private static Guid[] GarageModelRows( List<Guid> ids, int page, out int pages )
	{
		const int size = GarageChoiceSize;
		pages = ids.Count == 0 ? 1 : 1 + (ids.Count - 1) / size;
		if ( page < 1 || page > pages ) return null;
		ids.Sort();
		return ids.Skip( (page - 1) * size ).Take( size ).ToArray();
	}

	private void SendGarageChoices( Connection caller, Guid request, List<Guid> ids, int page,
		Func<bool> currentRead, Func<Guid, bool> currentRow = null, Func<IEnumerable<Guid>, bool> currentPrefix = null )
	{
		if ( request == Guid.Empty || ids is null || !currentRead() ) return;
		var choices = GarageModelRows( ids, page, out _ );
		if ( choices is null ) return;
		// GarageModelRows sorted the original IDs. Losing any skipped match shifts this page.
		SendGarageChoiceSlots( caller, request, choices, () =>
			(currentPrefix == null || currentPrefix( ids.Take( (page - 1) * GarageChoiceSize + choices.Length ) ))
			&& (currentRow == null || choices.All( currentRow )) && currentRead() );
	}

	private void SendGarageChoiceSlots( Connection caller, Guid request, Guid[] choices, Func<bool> stillCurrent = null )
	{
		string Slot( int index ) => index < choices.Length ? choices[index].ToString( "N" ) : "";
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( stillCurrent != null && !stillCurrent() ) return;
			ReceiveGarageModelChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ) );
		}
	}

	private static string GarageModelPage( List<Guid> ids, string model, bool parked, int page, bool french,
		bool occupied = false, bool showTotal = false )
	{
		var rows = GarageModelRows( ids, page, out var pages );
		if ( rows is null ) return InvalidGarageModelPage( french );
		if ( rows.Length == 0 ) return french ? "Aucun véhicule correspondant." : "No matching vehicles.";

		var state = occupied ? (french ? "Occupés" : "Occupied")
			: parked ? (french ? "Stationnés" : "Parked") : (french ? "En activité" : "Active");
		var total = showTotal && pages > 1 ? (french ? $" · {ids.Count} véhicules" : $" · {ids.Count} vehicles") : "";
		return $"{model} · {state} · {page}/{pages}{total}\n" + string.Join( "\n", rows.Select( id => id.ToString( "N" ) ) );
	}

	private bool SameModelMembership( Connection caller, VehicleListings listings, IReadOnlyList<VehicleModel> catalog,
		string term, bool parked, bool? metadataFrench, List<Guid> ids )
	{
		// Mirror the unique, priced path rule using only the pinned publication.
		IReadOnlyDictionary<string, int?> prices = null;
		bool? order = null;
		var paused = false;
		listings.ReadPublishedPrices( ref prices, ref paused, ref order );
		if ( paused || prices is null || catalog is null ) return false;
		var models = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var group in catalog.GroupBy( item => item.ModelPath, StringComparer.Ordinal ) )
		{
			if ( group.Count() != 1 ) continue;
			var key = group.First().Id;
			if ( prices.TryGetValue( key, out var price ) && price is > 0
				&& (metadataFrench is bool language ? listings.MatchesOwnedMetadata( key, term, language ) : key == term) )
				models.Add( group.Key, key );
		}
		if ( models.Count == 0 ) return ids.Count == 0;
		var remaining = new HashSet<Guid>( ids );
		if ( parked )
		{
			foreach ( var (id, saved) in parkedVehicles )
				if ( ListedParked( caller, id, saved, models ) && saved.Pose == saved.Vehicle.GameObject.WorldTransform
					&& !remaining.Remove( id ) ) return false;
		}
		else
		{
			foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
				if ( ListedActive( caller, car, models, out _ ) && !remaining.Remove( car.GameObject.Id ) ) return false;
		}
		return remaining.Count == 0;
	}

	private string GarageUsagePage( Connection caller, long account, int page, bool french, GarageBindings bindings,
		PropProtection ledger, VehicleListings listings, IReadOnlyDictionary<string, string> models, IReadOnlyList<VehicleModel> catalog,
		KeyValuePair<Guid, ParkedVehicle>[] parkedRecords, out Func<bool> currentUsage )
	{
		currentUsage = null;
		const int size = 3;
		var stored = parkedRecords is not null;
		var invalid = stored ? (french ? "Page de véhicules stationnés invalide." : "Invalid parked vehicle page.")
			: (french ? "Page de véhicules actifs invalide." : "Invalid active vehicle page.");
		if ( page < 1 || page > int.MaxValue / size ) return invalid;

		// Keep every counted slot. Only a verified owner-visible row may supply a model name.
		var totals = new Dictionary<string, (int Bound, int Attributed, int Parked)>( StringComparer.Ordinal );
		if ( stored )
		{
			string ParkedKey( Guid id, ParkedVehicle saved ) =>
				ListedParked( caller, id, saved, models ) && saved.Pose == saved.Vehicle.GameObject.WorldTransform
					? saved.ModelId : string.Empty;
			var keys = new Dictionary<Guid, string>();
			foreach ( var (id, saved) in parkedRecords )
			{
				var key = ParkedKey( id, saved );
				keys.Add( id, key );
				var count = totals.GetValueOrDefault( key );
				count.Parked++;
				totals[key] = count;
			}
			currentUsage = () => parkedRecords.All( pair => keys[pair.Key] == ParkedKey( pair.Key, pair.Value ) );
		}
		else
		{
			string ActiveKey( FourWheelVehicle car ) => ListedActive( caller, car, models, out var model ) ? model : string.Empty;
			var slots = new Dictionary<FourWheelVehicle, (GameObject Root, object Assignment, bool Bound, string Key)>();
			foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
			{
				if ( !CountsTowardActiveLimit( car, account, bindings, ledger, out var bound ) ) continue;
				var key = ActiveKey( car );
				slots[car] = (car.GameObject, bindings?.DriverAssignment( car ), bound, key);
				var count = totals.GetValueOrDefault( key );
				if ( bound ) count.Bound++;
				else count.Attributed++;
				totals[key] = count;
			}
			// Reuse the inspected models. Empty pages and unlisted slots also depend on this roster.
			currentUsage = () =>
			{
				var seen = new HashSet<FourWheelVehicle>();
				foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
				{
					if ( !CountsTowardActiveLimit( car, account, bindings, ledger, out var bound ) ) continue;
					if ( !slots.TryGetValue( car, out var slot ) || !seen.Add( car ) || slot.Bound != bound
						|| !ReferenceEquals( slot.Root, car.GameObject )
						|| !ReferenceEquals( slot.Assignment, bindings?.DriverAssignment( car ) )
						|| slot.Key != ActiveKey( car ) ) return false;
				}
				return seen.Count == slots.Count;
			};
		}

		var pages = Math.Max( 1, (totals.Count + size - 1) / size );
		if ( page > pages ) return invalid;
		if ( stored && totals.Count == 0 ) return french ? "Aucun véhicule stationné." : "No parked vehicles.";
		if ( totals.Count == 0 ) return french ? "Aucun véhicule actif." : "No active vehicles.";

		var heading = stored ? (french ? "Véhicules stationnés" : "Parked vehicles")
			: (french ? "Véhicules actifs" : "Active vehicles");
		var lines = new List<string> { $"{heading} · {page}/{pages}" };
		foreach ( var (key, count) in totals.OrderBy( pair => pair.Key.Length == 0 )
			.ThenBy( pair => pair.Key, StringComparer.Ordinal ).Skip( (page - 1) * size ).Take( size ) )
		{
			var item = key.Length == 0 ? null : catalog.FirstOrDefault( candidate => candidate.Id == key );
			var name = item is null ? (french ? "Modèles indisponibles" : "Unavailable models")
				: $"{listings.DisplayLabel( item, french )} [{item.Id}]";
			if ( stored )
				lines.Add( french ? $"{name} · Stationnés {count.Parked}" : $"{name} · Parked {count.Parked}" );
			else
				lines.Add( french ? $"{name} · Assignés {count.Bound} · Autres attribués {count.Attributed}"
					: $"{name} · Bound {count.Bound} · Separately attributed {count.Attributed}" );
		}
		return string.Join( "\n", lines );
	}

	private Func<IReadOnlyDictionary<string, string>, bool> CaptureOccupiedMatch( Connection caller, long account,
		string modelId, GarageBindings bindings, FourWheelVehicle car, bool bound )
	{
		if ( bound ) return bindings.CaptureOccupiedModel( this, car, account, modelId );
		var root = car.GameObject;
		var driver = car.Seat;
		var assignment = bindings.DriverAssignment( car );
		var sameOccupancy = GarageBindings.CaptureOccupancy( root );
		return models => ReferenceEquals( assignment, bindings.DriverAssignment( car ) )
			&& ListedActive( caller, car, models, out var key ) && key == modelId
			&& ReferenceEquals( car.GameObject, root ) && ReferenceEquals( car.Seat, driver ) && sameOccupancy();
	}

	private List<Guid> OccupiedModelIds( Connection caller, long account, string modelId, GarageBindings bindings,
		PropProtection ledger, VehicleListings listings, Func<bool> currentRead, out Func<bool> currentMembership )
	{
		currentMembership = null;
		var before = new Dictionary<Guid, (FourWheelVehicle Car, bool Bound, Func<IReadOnlyDictionary<string, string>, bool> Check)>();
		bool Scan( IReadOnlyDictionary<string, string> models, bool capture )
		{
			var seen = capture ? null : new HashSet<Guid>();
			foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
			{
				if ( !CountsTowardActiveLimit( car, account, bindings, ledger, out var bound )
					|| !car.GameObject.IsValid() || car.GameObject.IsDestroyed || !GarageBindings.Occupied( car.GameObject ) ) continue;
				var id = car.GameObject.Id;
				if ( !capture && before.TryGetValue( id, out var prior ) )
				{
					if ( !seen.Add( id ) || prior.Bound != bound || !ReferenceEquals( car, prior.Car ) || !prior.Check( models ) ) return false;
					continue;
				}
				var check = CaptureOccupiedMatch( caller, account, modelId, bindings, car, bound );
				if ( check?.Invoke( models ) != true ) continue;
				if ( !capture || id == Guid.Empty || !before.TryAdd( id, (car, bound, check) ) ) return false;
			}
			return capture || seen.Count == before.Count;
		}

		var captured = false;
		var approved = listings.InspectGarage( out var catalog, prior => captured = Scan( prior, true ) );
		bool Current() => currentRead() && bindings.CanReadGuestTerms && listings.IsCurrentInspection( catalog );
		bool SameRows() => Current() && Scan( approved, false ) && Current();
		if ( !captured || approved is null || !SameRows() ) return null;
		currentMembership = SameRows;
		return before.Keys.ToList();
	}

	// A stored path identifies only its own root for counting. Never add it to catalog approvals.
	private static IReadOnlyDictionary<string, string> StoredModelIdentity( string path, string modelId ) =>
		string.IsNullOrEmpty( path ) ? null : new Dictionary<string, string>( StringComparer.Ordinal ) { [path] = modelId };

	private (int ActiveUsed, int Selectable, int Occupied, int ParkedUsed, int Parked) CountOwnedModel(
		Connection caller, long account, string modelId, GarageBindings bindings, PropProtection ledger,
		IReadOnlyDictionary<string, string> models, bool includeRetained, out bool complete,
		List<Func<bool>> membership = null )
	{
		complete = true;
		var storedOnly = includeRetained && models is null;
		var activeUsed = 0;
		var selectable = 0;
		var occupied = 0;
		foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
		{
			if ( !CountsTowardActiveLimit( car, account, bindings, ledger, out var bound ) ) continue;
			activeUsed++;
			if ( membership is not null )
			{
				var assignment = bindings.DriverAssignment( car );
				membership.Add( () => CountsTowardActiveLimit( car, account, bindings, ledger, out var stillBound )
					&& stillBound == bound && ReferenceEquals( assignment, bindings.DriverAssignment( car ) ) );
			}
			if ( !car.GameObject.IsValid() || car.GameObject.IsDestroyed )
			{
				if ( storedOnly ) complete = false;
				continue;
			}
			var identity = models;
			if ( includeRetained && bindings.DriverAssignment( car ) is not null )
			{
				var stored = bindings.OwnedModelIdentity( car, account );
				if ( stored is { } known && known.Id != modelId ) continue;
				identity = StoredModelIdentity( stored?.Path, modelId );
			}
			// Attribution alone cannot rule a model in or out without a current catalog.
			if ( identity is null )
			{
				if ( storedOnly ) complete = false;
				continue;
			}
			var inUse = GarageBindings.Occupied( car.GameObject );
			if ( inUse )
			{
				var check = CaptureOccupiedMatch( caller, account, modelId, bindings, car, bound );
				if ( check?.Invoke( identity ) == true )
				{
					occupied++;
					membership?.Add( () => check( identity ) );
				}
				else if ( storedOnly ) complete = false;
			}
			else if ( ListedActive( caller, car, identity, out var key ) && key == modelId )
			{
				selectable++;
				var root = car.GameObject;
				membership?.Add( () => ReferenceEquals( car.GameObject, root ) &&
					LocatableActive( caller, identity, car, out var current ) && current == modelId );
			}
			else if ( storedOnly ) complete = false;
		}

		var parkedUsed = 0;
		var parked = 0;
		foreach ( var (id, saved) in parkedVehicles )
		{
			if ( saved.Account != account ) continue;
			parkedUsed++;
			if ( membership is not null )
			{
				var assignment = bindings.DriverAssignment( saved.Vehicle );
				membership.Add( () => ReferenceEquals( saved, parkedVehicles.GetValueOrDefault( id ) )
					&& ReferenceEquals( assignment, bindings.DriverAssignment( saved.Vehicle ) ) );
			}
			if ( saved.ModelId != modelId ) continue;
			var identity = includeRetained ? StoredModelIdentity( saved.Path, modelId ) : models;
			if ( identity != null && ListedParked( caller, id, saved, identity )
				&& (!storedOnly || bindings.DriverAssignment( saved.Vehicle ) is null
					|| bindings.OwnedModelPath( saved.Vehicle, account, modelId ) == saved.Path)
				&& saved.Pose == saved.Vehicle.GameObject.WorldTransform )
			{
				parked++;
				membership?.Add( () => ListedParked( caller, id, saved, identity )
					&& saved.Pose == saved.Vehicle.GameObject.WorldTransform );
			}
			else if ( storedOnly ) complete = false;
		}
		membership?.Add( () => parkedUsed == ParkedGarageUsage( account ) );
		return (activeUsed, selectable, occupied, parkedUsed, parked);
	}

	private (int Owned, int Parked, bool Complete) RetainedModelCount( Connection caller, long account, string modelId,
		GarageBindings bindings, PropProtection ledger, IReadOnlyDictionary<string, string> models,
		IReadOnlyList<VehicleModel> catalog, List<Func<bool>> membership = null )
	{
		// Ledger-only cars have no recorded ID. A unique mounted path can still identify
		// an unpriced model for counting, never for a garage action.
		if ( catalog?.FirstOrDefault( item => item.Id == modelId ) is { } exact
			&& models?.ContainsKey( exact.ModelPath ) == false
			&& catalog.Count( item => item.ModelPath == exact.ModelPath ) == 1 )
			models = new Dictionary<string, string>( StringComparer.Ordinal ) { [exact.ModelPath] = modelId };
		var counts = CountOwnedModel( caller, account, modelId, bindings, ledger, models, includeRetained: true, out var complete, membership );
		return (counts.Selectable + counts.Occupied + counts.Parked, counts.Parked, complete);
	}

	private string OwnedModelSummary( Connection caller, long account, string modelId, bool french,
		GarageBindings bindings, PropProtection ledger, IReadOnlyDictionary<string, string> models,
		IReadOnlyList<VehicleModel> catalog, int limit, RpSettings settings, List<Func<bool>> membership )
	{
		var (activeUsed, selectable, occupied, parkedUsed, parked) = models.Values.Contains( modelId )
			? CountOwnedModel( caller, account, modelId, bindings, ledger, models, includeRetained: false, out _, membership )
			: default;
		if ( selectable == 0 && occupied == 0 && parked == 0 )
		{
			membership.Clear();
			var retained = RetainedModelCount( caller, account, modelId, bindings, ledger, models, catalog, membership );
			if ( retained.Owned > 0 )
				return french
					? $"{modelId} · Vous en possédez toujours {retained.Owned}, dont {retained.Parked} en stationnement. Aucun véhicule approuvé correspondant."
					: $"{modelId} · You still own {retained.Owned}, including {retained.Parked} parked. No matching approved vehicles.";
			return french ? "Aucun véhicule correspondant." : "No matching vehicles.";
		}

		var activeRoom = limit < 0 ? (french ? "illimité" : "unlimited") : Math.Max( 0, limit - activeUsed ).ToString();
		var parkedRoom = Math.Max( 0, GarageParkingLimit( limit, settings ) - parkedUsed );
		return french
			? $"{modelId} · En activité {selectable + occupied} · Sélectionnables {selectable} · Occupés {occupied} · Stationnés {parked}\nPlaces restantes tous modèles confondus · En activité {activeRoom} · Stationnement {parkedRoom}"
			: $"{modelId} · Active {selectable + occupied} · Selectable {selectable} · Occupied {occupied} · Parked {parked}\nYour slots left across all models · Active {activeRoom} · Parking {parkedRoom}";
	}

	private void ReadGarageOverview( Connection caller, bool french, string vehicleId, string labelQuery = null,
		int? titlePage = null, int? usagePage = null, bool parkedUsage = false,
		(string Id, bool Parked)? titleFilter = null, bool lockedOnly = false, bool passTerms = false,
		(string Id, bool Parked, int Page)? modelPage = null, bool searchMetadata = false, string summaryModel = null,
		int? occupiedPage = null, bool seatsOnly = false, (int Passengers, int Page, bool Parked)? seatSearch = null,
		bool lockSummary = false, bool? nearestParked = null, string nearestModel = null, Guid modelRequest = default,
		Guid allowanceRequest = default, Guid roomRequest = default, Guid nearestRequest = default, int? nearestPassengers = null,
		Guid durationRequest = default, bool nearestUnlocked = false, Guid countRequest = default, Guid seatsRequest = default,
		bool nearestRide = false, Guid locationRequest = default, bool locationParked = false, bool parkedCapacity = false,
		Guid? labelCountRequest = null )
	{
		if ( labelCountRequest.HasValue && (labelCountRequest == Guid.Empty || labelQuery is null || lockedOnly
			|| titlePage.HasValue || nearestParked.HasValue || modelRequest != Guid.Empty) ) return;
		var countOnly = countRequest != Guid.Empty;
		if ( countOnly && !AddonMetadata.ValidId( summaryModel ) ) return;
		if ( nearestRide && (!nearestPassengers.HasValue || nearestUnlocked) ) return;
		var parkedRide = nearestRide && nearestParked == true;
		var parkedLabelSeats = nearestParked == true && labelQuery != null && nearestPassengers.HasValue && !nearestUnlocked && !nearestRide;
		if ( (nearestUnlocked || nearestPassengers.HasValue) && (nearestParked != (parkedRide || parkedLabelSeats) || nearestRequest == Guid.Empty) ) return;
		if ( nearestPassengers is < 1 or > 8 ) return;
		if ( changingGarage || editingGarageGuest || GarageSession( caller ) is not { } session ) return;
		var profile = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < profile.NextRequest ) return;
		profile.NextRequest = now + 0.25;

		var scene = Scene;
		var account = (long)caller.SteamId;
		var settings = RpConfig.Current;
		var listings = VehicleListings.Get( scene );
		var bindings = GarageBindings.Get( scene );
		var ledger = PropProtection.Get( scene );
		bool CurrentRead() => Scene == scene && Game.ActiveScene == scene && scene.IsValid() && !scene.IsDestroyed
			&& ReferenceEquals( GarageSession( caller ), session ) && (long)caller.SteamId == account
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( VehicleListings.Get( scene ), listings )
			&& ReferenceEquals( GarageBindings.Get( scene ), bindings ) && ReferenceEquals( PropProtection.Get( scene ), ledger );

		var roomOnly = roomRequest != Guid.Empty;
		if ( !CurrentRead() || ((roomOnly || countOnly) && bindings?.CanReadGarageRoom != true) ) return;
		var unavailable = vehicleId is null
			? french ? "Capacité du garage indisponible." : "Garage capacity unavailable."
			: french ? "Accès à la conduite indisponible." : "Driver access unavailable.";
		if ( labelQuery is not null || titlePage.HasValue )
			unavailable = french ? "Recherche de véhicules indisponible." : "Vehicle label lookup unavailable.";
		if ( passTerms )
			unavailable = french ? "Conditions des accès invités indisponibles." : "Guest pass terms unavailable.";
		if ( modelPage.HasValue || summaryModel is not null )
			unavailable = french ? "Recherche par modèle indisponible." : "Vehicle model lookup unavailable.";
		if ( seatsOnly || seatSearch.HasValue ) unavailable = french ? "Places indisponibles." : "Seat information unavailable.";
		if ( lockSummary ) unavailable = french ? "Résumé des verrous indisponible." : "Guest lock summary unavailable.";
		if ( nearestParked.HasValue ) unavailable = french ? "Localisation indisponible." : "Vehicle location unavailable.";
		var textModelSummary = summaryModel is not null && !countOnly && !occupiedPage.HasValue;
		var garageUnavailable = settings is null || !settings.Enabled( "Vehicles" ) || !settings.Enabled( "Characters" )
			|| !settings.Enabled( "Economy" ) || !settings.Enabled( "Commerce" ) || !settings.Enabled( "PropProtection" )
			|| (listings is null && !textModelSummary) || ledger is null || (passTerms && bindings?.CanReadGuestTerms != true);
		if ( locationRequest != Guid.Empty )
		{
			var recipient = caller.Id;
			var locationRevision = bindings?.MembershipRevision;
			bool CurrentLocationReader() => CurrentRead() && caller.Id == recipient
				&& bindings?.MembershipRevision == locationRevision;
			GarageLocation? exactLocation = null;
			Func<bool> locationCurrent = null;
			try
			{
				if ( !garageUnavailable && vehicleId?.Length == 32 && Guid.TryParseExact( vehicleId, "N", out var rootId )
					&& rootId != Guid.Empty && rootId.ToString( "N" ) == vehicleId )
					exactLocation = locationParked
						? ExactParkedLocation( caller, rootId, bindings, listings, CurrentLocationReader, out locationCurrent )
						: ExactActiveLocation( caller, rootId, bindings, listings, CurrentLocationReader, out locationCurrent );
			}
			catch ( Exception ) { return; }
			if ( !CurrentLocationReader() ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				try { if ( locationCurrent?.Invoke() == false ) return; }
				catch ( Exception ) { return; }
				if ( !CurrentLocationReader() ) return;
				if ( exactLocation is { } found && (double)found.Distance <= int.MaxValue )
					ReceiveOwnedLocation( recipient, locationRequest, found.Direction, (int)Math.Round( found.Distance, MidpointRounding.AwayFromZero ) );
				else
					ReceiveOwnedLocation( recipient, locationRequest, "", -1 );
			}
			return;
		}
		if ( garageUnavailable && !parkedRide && !seatsOnly && !modelPage.HasValue && !usagePage.HasValue )
		{
			if ( occupiedPage.HasValue && modelRequest == Guid.Empty )
			{
				ReplyIfCurrent( caller, unavailable, CurrentRead );
				return;
			}
			if ( !roomOnly && !countOnly && !labelCountRequest.HasValue && modelRequest == Guid.Empty && allowanceRequest == Guid.Empty && durationRequest == Guid.Empty && nearestRequest == Guid.Empty
				&& CurrentRead() ) ReplyIfCurrent( caller, unavailable, CurrentRead );
			return;
		}

		// A refresh attempt can change independently of the approved model list.
		var parkedPublication = parkedRide || parkedCapacity ? listings?.PageSnapshot : null;
		bool CurrentParkedPublication() => parkedPublication is not { } snapshot || listings.IsCurrentPage( snapshot );
		if ( nearestParked.HasValue )
		{
			if ( nearestModel is not null && !AddonMetadata.ValidId( nearestModel ) )
			{
				if ( nearestRequest == Guid.Empty ) ReplyIfCurrent( caller, french ? "Identifiant de modèle invalide." : "Invalid vehicle model ID.", CurrentRead );
				return;
			}
			var searchRevision = nearestUnlocked ? null : bindings?.MembershipRevision;
			var titleSnapshot = labelQuery != null ? listings.PageSnapshot : default;
			Func<bool> currentTitles = null;
			bool SameSearchMembership() => bindings?.MembershipRevision == searchRevision;
			bool CurrentSearch() => CurrentRead() && (labelQuery is null || listings.IsCurrentPage( titleSnapshot ))
				&& (!parkedRide || CurrentParkedPublication()) && (nearestUnlocked
				? bindings?.CanReadGarageRoom == true && settings.Enabled( "GarageGuestGrants" )
				: SameSearchMembership());
			if ( !CurrentSearch() ) return;
			var recipient = caller.Id;
			GarageLocation? location = null;
			Func<bool> deliveryCurrent = null;
			GarageLocation? InspectNearest()
			{
				Func<FourWheelVehicle, bool> matchesTitle = null;
				if ( labelQuery != null )
				{
					var label = ValidatedGarageLabel( labelQuery );
					if ( label is null ) return null;
					var map = bindings?.LabelMap( settings );
					if ( map is null ) return null;
					var mapId = RpConfig.NormalizeMapId( map.MapName );
					var matches = bindings.MatchingMarkers( map, label ).ToDictionary( row => row.Car,
						row => (row.Marker, row.Key, row.Marker.OwnerLabel, row.Marker.FrenchOwnerLabel) );
					matchesTitle = matches.ContainsKey;
					// Check the exact title set again, including a previously empty match, without remounting models.
					bool SameTitles()
					{
						if ( !CurrentSearch() || !ReferenceEquals( map, bindings.LabelMap( settings ) )
							|| RpConfig.NormalizeMapId( map.MapName ) != mapId ) return false;
						var count = 0;
						foreach ( var row in bindings.MatchingMarkers( map, label ) )
						{
							if ( !matches.TryGetValue( row.Car, out var prior ) || !ReferenceEquals( prior.Marker, row.Marker )
								|| prior.Key != row.Key || prior.OwnerLabel != row.Marker.OwnerLabel
								|| prior.FrenchOwnerLabel != row.Marker.FrenchOwnerLabel ) return false;
							count++;
						}
						return count == matches.Count;
					}
					currentTitles = SameTitles;
				}
				return NearestGarageVehicle( caller, bindings, listings, CurrentSearch, nearestParked.Value,
					nearestModel, nearestPassengers, nearestUnlocked ? session : null, out deliveryCurrent, matchesTitle );
			}
			try { if ( !garageUnavailable ) location = InspectNearest(); }
			catch ( Exception ) { location = null; }
			if ( !CurrentSearch() ) return;
			if ( nearestRequest != Guid.Empty )
			{
				if ( !location.HasValue && !parkedRide ) return;
				var result = location.GetValueOrDefault();
				if ( location.HasValue && nearestRide && deliveryCurrent is null ) return;
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( labelQuery != null )
					{
						if ( currentTitles is null || !CurrentLocationResult() || caller.Id != recipient ) return;
					}
					else if ( deliveryCurrent != null )
					{
						try { if ( !deliveryCurrent() || (!nearestUnlocked && !SameSearchMembership()) ) return; }
						catch ( Exception ) { return; }
					}
					else if ( !CurrentSearch() ) return;
					var rideId = result.Id == Guid.Empty ? "" : result.Id.ToString( "N" );
					if ( parkedRide )
					{
						if ( caller.Id != recipient || !CurrentSearch() ) return;
						ReceiveNearestParkedRide( recipient, nearestRequest, rideId, result.Id == Guid.Empty ? -1 : result.PassengerSeats.Total );
					}
					else if ( nearestRide )
						ReceiveNearestOwnedRide( caller.Id, nearestRequest, rideId, result.PassengerSeats.Free, result.PassengerSeats.Total );
					else
						ReceiveNearestGarageChoice( caller.Id, nearestRequest, rideId );
				}
				return;
			}
			var text = location.HasValue ? NearestGarageText( location.Value, french, nearestParked.Value, nearestModel != null, labelQuery != null ) : null;
			// A failed inspection has no winner to validate. A valid empty result still pins the search.
			bool CurrentLocationResult()
			{
				try
				{
					if ( !location.HasValue ) return CurrentSearch();
					return (currentTitles is null || currentTitles()) && deliveryCurrent?.Invoke() == true && SameSearchMembership();
				}
				catch ( Exception ) { return false; }
			}
			ReplyIfCurrent( caller, text ?? unavailable, CurrentLocationResult );
			return;
		}

		if ( lockSummary )
		{
			var publication = listings.PageSnapshot;
			bool CurrentSummaryText() => CurrentRead() && !changingGarage && !editingGarageGuest
				&& listings.IsCurrentPage( publication );
			string summary;
			try { summary = bindings?.GuestLockSummary( this, caller, session, listings, french ); }
			catch ( Exception ) { summary = null; }
			if ( CurrentSummaryText() ) ReplyIfCurrent( caller, summary ?? unavailable, CurrentSummaryText );
			return;
		}

		if ( seatSearch is { } party )
		{
			if ( party.Passengers is < 1 or > 8 )
			{
				if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, french ? "Indiquez de 1 à 8 passagers." : "Choose 1 to 8 passengers.", CurrentRead );
				return;
			}
			if ( party.Page < 1 )
			{
				if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, InvalidGarageModelPage( french ), CurrentRead );
				return;
			}
			List<Guid> matches;
			var publication = listings.PageSnapshot;
			var seatRevision = bindings?.MembershipRevision;
			bool SameSeatSource() => CurrentRead() && !changingGarage && !editingGarageGuest
				&& bindings?.MembershipRevision == seatRevision && listings.IsCurrentPage( publication );
			Func<IEnumerable<Guid>, bool> currentSeats = null;
			try
			{
				matches = bindings?.FindSeatMatches( this, caller, party.Passengers, listings, party.Parked,
					captureDeliveryCheck: check => currentSeats = check );
			}
			catch ( Exception ) { matches = null; }
			if ( !SameSeatSource() ) return;
			// The captured checks only cover positive matches. Watch for newly eligible
			// cars too, even when the original page was empty. No catalog rediscovery.
			IEnumerable<Guid> AdditionalCandidates( HashSet<Guid> known )
			{
				if ( party.Parked )
				{
					foreach ( var (id, saved) in parkedVehicles )
						if ( saved.Account == account && !known.Contains( id )
							&& bindings.CaptureParkedCapacity( this, caller, id, party.Passengers, out _ ) != null )
							yield return id;
					yield break;
				}
				foreach ( var car in scene.GetAllComponents<FourWheelVehicle>() )
					if ( car.IsValid() && car.GameObject.IsValid() && !known.Contains( car.GameObject.Id )
						&& bindings.CaptureActiveSeatMatch( this, car, account, party.Passengers ) != null )
						yield return car.GameObject.Id;
			}
			var knownSeats = matches is null ? null : new HashSet<Guid>( matches );
			try { if ( knownSeats != null ) knownSeats.UnionWith( AdditionalCandidates( knownSeats ) ); }
			catch ( Exception ) { return; }
			bool CurrentSeatPage( IEnumerable<Guid> prefix )
			{
				try
				{
					return SameSeatSource()
						&& (matches is null || (!AdditionalCandidates( knownSeats ).Any() && currentSeats?.Invoke( prefix ) == true))
						&& SameSeatSource();
				}
				catch ( Exception ) { return false; }
			}
			if ( modelRequest != Guid.Empty )
			{
				if ( currentSeats != null )
					SendGarageChoices( caller, modelRequest, matches, party.Page, CurrentRead, currentPrefix: CurrentSeatPage );
				return;
			}
			var heading = french ? $"Siège conducteur libre · Places passagers libres ≥ {party.Passengers}"
				: $"Driver seat free · Passenger seats free ≥ {party.Passengers}";
			if ( party.Parked ) heading = french
				? $"Capacité passagers prévue ≥ {party.Passengers} · Places libres et récupération non vérifiées"
				: $"Passenger design capacity ≥ {party.Passengers} · Free seats and retrieval unchecked";
			// The heading includes the page count, so later matches matter too.
			var seatMessage = matches is null ? unavailable : GarageModelPage( matches, heading, party.Parked, party.Page, french, showTotal: true );
			ReplyIfCurrent( caller, seatMessage, () => CurrentSeatPage( matches ) );
			return;
		}

		if ( seatsOnly )
		{
			var recipient = caller.Id;
			var originalMembership = bindings?.MembershipRevision;
			bool SameSeatReader() => CurrentRead() && caller.Id == recipient && bindings?.MembershipRevision == originalMembership;
			GarageBindings.SeatInspection seats = null;
			try
			{
				if ( !garageUnavailable && bindings is not null && vehicleId?.Length == 32 && Guid.TryParseExact( vehicleId, "N", out var rootId )
					&& rootId != Guid.Empty && rootId.ToString( "N" ) == vehicleId )
					seats = parkedCapacity
						? bindings.InspectParkedCapacity( this, caller, rootId, listings )
						: bindings.InspectSeats( this, account, rootId, listings, seatsRequest == Guid.Empty ? french : null );
			}
			catch ( Exception ) { seats = null; }
			bool CurrentSeats()
			{
				try { return SameSeatReader() && !changingGarage && !editingGarageGuest && (seats is null || seats.Current()) && SameSeatReader(); }
				catch ( Exception ) { return false; }
			}
			if ( !SameSeatReader() ) return;
			if ( seatsRequest == Guid.Empty )
			{
				ReplyIfCurrent( caller, seats?.Text ?? unavailable, CurrentSeats );
				return;
			}
			using ( Rpc.FilterInclude( caller ) )
			{
				var available = seats is not null && CurrentSeats();
				// A changed assignment invalidates the request even when inspection found no seats.
				if ( !SameSeatReader() ) return;
				if ( parkedCapacity )
				{
					if ( !CurrentParkedPublication() ) return;
					ReceiveOwnedParkedCapacity( recipient, seatsRequest, available ? seats.Total : -1 );
				}
				else
					ReceiveOwnedSeats( recipient, seatsRequest, available && seats.DriverFree,
						available ? seats.Free : -1, available ? seats.Total : -1 );
			}
			return;
		}

		if ( summaryModel is not null )
		{
			if ( countOnly )
			{
				var recipient = caller.Id;
				var original = listings.PageSnapshot;
				var countRevision = bindings.MembershipRevision;
				bool Ready() => CurrentRead() && caller.Id == recipient && !changingGarage && !editingGarageGuest
					&& bindings.CanReadGarageRoom && bindings.MembershipRevision == countRevision && listings.IsCurrentPage( original );
				var countModels = listings.InspectGarage( out var inspectedModels );
				if ( !Ready() ) return;
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !Ready() ) return;
					var counts = RetainedModelCount( caller, account, summaryModel, bindings, ledger, countModels, inspectedModels );
					if ( counts.Complete && Ready() ) ReceiveOwnedModelCount( recipient, countRequest, counts.Owned, counts.Parked );
				}
				return;
			}
			if ( !AddonMetadata.ValidId( summaryModel ) )
			{
				ReplyIfCurrent( caller, french ? "Identifiant de modèle invalide." : "Invalid vehicle model ID.", CurrentRead );
				return;
			}
			if ( occupiedPage is int requested )
			{
				if ( requested < 1 )
				{
					ReplyIfCurrent( caller, InvalidGarageModelPage( french ), CurrentRead );
					return;
				}
				List<Guid> occupiedIds = null;
				var publication = listings.PageSnapshot;
				Func<bool> currentOccupied = null;
				try
				{
					if ( bindings?.CanReadGuestTerms == true )
						occupiedIds = OccupiedModelIds( caller, account, summaryModel, bindings, ledger, listings, CurrentRead, out currentOccupied );
				}
				catch ( Exception ) { occupiedIds = null; }
				bool CurrentOccupiedPage()
				{
					try
					{
						return CurrentRead() && !changingGarage && !editingGarageGuest && listings.IsCurrentPage( publication )
							&& (occupiedIds is null || currentOccupied?.Invoke() == true) && listings.IsCurrentPage( publication );
					}
					catch ( Exception ) { return false; }
				}
				if ( CurrentRead() ) ReplyIfCurrent( caller, occupiedIds is null ? unavailable
					: GarageModelPage( occupiedIds, summaryModel, false, requested, french, occupied: true, showTotal: true ), CurrentOccupiedPage );
				return;
			}
			string summary = null;
			var ceiling = LimitsSystem.MaxVehicles;
			var pageBefore = listings?.PageSnapshot;
			var summaryRevision = bindings?.MembershipRevision;
			var membership = new List<Func<bool>>();
			bool CurrentSummary()
			{
				try
				{
					return CurrentRead() && !changingGarage && !editingGarageGuest
						&& (listings is null || listings.IsCurrentPage( pageBefore.Value ))
						&& bindings?.MembershipRevision == summaryRevision
						&& (summary is null || membership.All( check => check() ))
						&& bindings?.MembershipRevision == summaryRevision;
				}
				catch ( Exception ) { return false; }
			}
			try
			{
				// Pin the records before discovery. A failed inspection cannot establish an active total.
				bool MatchesStored( ParkedVehicle saved ) => saved.Account == account && saved.ModelId == summaryModel;
				var stored = parkedVehicles.Where( pair => MatchesStored( pair.Value ) )
					.Select( pair => (Id: pair.Key, Saved: pair.Value, Assignment: bindings?.DriverAssignment( pair.Value.Vehicle )) )
					.ToArray();
				IReadOnlyList<VehicleModel> snapshot = null;
				var approvals = listings?.InspectGarage( out snapshot );
				bool CurrentApprovals() => bindings?.CanReadGuestTerms == true
					&& listings.IsCurrentInspection( snapshot ) && LimitsSystem.MaxVehicles == ceiling;
				bool CurrentStored() => bindings?.CanReadGarageRoom == true
					&& parkedVehicles.Values.Count( MatchesStored ) == stored.Length
					&& stored.All( row => ReferenceEquals( row.Saved, parkedVehicles.GetValueOrDefault( row.Id ) )
						&& ReferenceEquals( row.Assignment, bindings.DriverAssignment( row.Saved.Vehicle ) )
						&& (row.Assignment is null || bindings.OwnedModelPath( row.Saved.Vehicle, account, summaryModel ) == row.Saved.Path)
						&& StoredModelIdentity( row.Saved.Path, summaryModel ) is { } identity
						&& ListedParked( caller, row.Id, row.Saved, identity )
						&& row.Saved.Pose == row.Saved.Vehicle.GameObject.WorldTransform );
				if ( !CurrentSummary() ) return;
				if ( approvals is not null && CurrentApprovals() )
				{
					summary = OwnedModelSummary( caller, account, summaryModel, french, bindings, ledger, approvals,
						snapshot, ceiling, settings, membership );
					membership.Add( CurrentApprovals );
				}
				else if ( approvals is null && stored.Length > 0 && CurrentStored() )
				{
					membership.Add( CurrentStored );
					summary = french
						? $"{summaryModel} · Véhicules stationnés uniquement · {stored.Length}. Nombre en activité indisponible. Vérifiez à nouveau au retour des annonces."
						: $"{summaryModel} · Parked only · {stored.Length}. Active count unavailable. Check again when listings return.";
				}
			}
			catch ( Exception ) { summary = null; }
			if ( CurrentRead() ) ReplyIfCurrent( caller, summary ?? unavailable, CurrentSummary );
			return;
		}

		if ( modelPage is { } query )
		{
			var publication = listings is null ? default : listings.PageSnapshot;
			var modelRevision = bindings?.MembershipRevision;
			bool CurrentModelPage() => CurrentRead() && !changingGarage && !editingGarageGuest
				&& bindings?.MembershipRevision == modelRevision && (listings is null || listings.IsCurrentPage( publication ));
			if ( garageUnavailable )
			{
				if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, unavailable, CurrentModelPage );
				return;
			}
			if ( searchMetadata && !DarkRPNext.Api.InventorySearch.IsValidPhrase( query.Id ) )
			{
				if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, french ? "Recherche de véhicule invalide." : "Invalid vehicle search.", CurrentModelPage );
				return;
			}
			if ( !searchMetadata && !AddonMetadata.ValidId( query.Id ) )
			{
				if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, french ? "Identifiant de modèle invalide." : "Invalid vehicle model ID.", CurrentModelPage );
				return;
			}
			if ( query.Page < 1 )
			{
				if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, InvalidGarageModelPage( french ), CurrentModelPage );
				return;
			}
			List<Guid> ids;
			Func<IEnumerable<Guid>, bool> currentPrefix = null;
			changingGarage = true;
			try
			{
				ids = InspectGarageModelIds( caller, query.Id, query.Parked, settings, listings, CurrentRead,
					single: false, metadataFrench: searchMetadata ? french : null,
					captureDeliveryCheck: check => currentPrefix = check );
			}
			catch ( Exception ) { ids = null; }
			finally { changingGarage = false; }

			if ( modelRequest != Guid.Empty )
			{
				if ( currentPrefix != null )
					SendGarageChoices( caller, modelRequest, ids, query.Page, CurrentModelPage, currentPrefix: currentPrefix );
				return;
			}
			if ( !CurrentModelPage() ) return;
			var modelMessage = ids is null ? unavailable : GarageModelPage( ids, query.Id, query.Parked, query.Page, french,
				showTotal: !searchMetadata );
			bool CurrentMatches()
			{
				try
				{
					if ( !CurrentModelPage() ) return false;
					if ( ids is null ) return true;
					// The text includes the total page count. Check all original rows and
					// detect additions even when there was no prefix to validate.
					return currentPrefix?.Invoke( ids ) == true
						&& SameModelMembership( caller, listings, publication.Catalog, query.Id, query.Parked,
							searchMetadata ? french : null, ids ) && CurrentModelPage();
				}
				catch ( Exception ) { return false; }
			}
			ReplyIfCurrent( caller, modelMessage, CurrentMatches );
			return;
		}

		// Policy only. No model discovery, vehicle selection or guest eligibility check.
		if ( passTerms )
		{
			var grantsEnabled = settings.Enabled( "GarageGuestGrants" );
			var sessionPassesEnabled = grantsEnabled && settings.Enabled( "GarageSessionPasses" );
			var tenEnabled = grantsEnabled && settings.Enabled( "GarageTenMinutePasses" );
			if ( durationRequest != Guid.Empty )
			{
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( CurrentRead() && bindings.CanReadGuestTerms )
						ReceiveGarageGrantDurations( caller.Id, durationRequest, grantsEnabled, tenEnabled, sessionPassesEnabled );
				}
				return;
			}
			if ( allowanceRequest != Guid.Empty )
			{
				var budget = bindings.GuestGrantBudget( caller, session, settings );
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( CurrentRead() && bindings.CanReadGuestTerms )
						ReceiveGarageGrantAllowance( caller.Id, allowanceRequest, budget.Remaining, budget.Limit,
							grantsEnabled, sessionPassesEnabled );
				}
				return;
			}
			// Personal acceptance is independent of what the server permits owners to issue.
			var incoming = bindings.IncomingPassPreference( caller, session, now, out var pauseSeconds );
			if ( !incoming.HasValue ) return;
			var preference = pauseSeconds > 0 ? IncomingPauseText( french, pauseSeconds ) : incoming.Value switch
			{
				GarageBindings.IncomingMode.Allow => french ? "Tous" : "All",
				GarageBindings.IncomingMode.TimedOnly => french ? "Durée limitée uniquement" : "Timed only",
				GarageBindings.IncomingMode.ShortOnly => ShortIncomingPassText( french ),
				_ => french ? "Aucun" : "None"
			};
			var incomingLine = french ? $"\nVotre préférence de réception pour cette session · {preference}"
				: $"\nYour incoming preference this session · {preference}";
			if ( !grantsEnabled )
			{
				if ( CurrentRead() ) Reply( caller, GarageGrantsDisabled( french ) + incomingLine );
				return;
			}
			var minutes = GarageBindings.TimedGuestMinutes;
			var shortMinutes = GarageBindings.ShortGuestMinutes;
			var terms = (sessionPassesEnabled, tenEnabled) switch
			{
				(true, true) => french ? $"Accès invité · Session, {shortMinutes} ou {minutes} minutes" : $"Guest passes · Session, {shortMinutes} or {minutes} minutes",
				(false, true) => french ? $"Accès invité · {shortMinutes} ou {minutes} minutes uniquement" : $"Guest passes · {shortMinutes} or {minutes} minutes only",
				(true, false) => french ? $"Accès invité · Session ou {shortMinutes} minutes" : $"Guest passes · Session or {shortMinutes} minutes",
				(false, false) => french ? $"Accès invité · {shortMinutes} minutes uniquement" : $"Guest passes · {shortMinutes} minutes only"
			};
			terms += GarageBudgetLine( bindings, caller, session, settings, french );
			terms += french ? "\nVéhicule et invité à vérifier." : "\nVehicle and guest eligibility still apply.";
			if ( CurrentRead() ) Reply( caller, terms + incomingLine );
			return;
		}

		if ( labelQuery is not null || titlePage.HasValue )
		{
			if ( titleFilter is { } filter && !AddonMetadata.ValidId( filter.Id ) )
			{
				ReplyIfCurrent( caller, french ? "Identifiant de modèle invalide." : "Invalid vehicle model ID.", CurrentRead );
				return;
			}

			var lockedDirectory = lockedOnly && titlePage.HasValue;
			var titleRecipient = caller.Id;
			var lockedLabel = lockedDirectory && labelQuery != null && modelRequest != Guid.Empty;
			var ordinaryLabel = !lockedDirectory && labelQuery != null && titlePage.HasValue && modelRequest != Guid.Empty;
			var ordinaryText = !lockedOnly && modelRequest == Guid.Empty;
			var captureTitles = ordinaryLabel || ordinaryText;
			var titlePublication = captureTitles ? listings.PageSnapshot : default;
			var titleMembership = captureTitles ? bindings?.MembershipRevision : null;
			bool SameTitleSource() => CurrentRead() && !changingGarage && !editingGarageGuest
				&& titleMembership.HasValue && bindings.MembershipRevision == titleMembership.Value
				&& listings.IsCurrentPage( titlePublication );
			Func<IEnumerable<Guid>, bool> checkTitlePrefix = null;
			Func<bool> checkLabels = null;
			List<GarageTitle> titles;
			changingGarage = true;
			try
			{
				titles = InspectGarageTitles( caller, labelQuery, settings, listings, CurrentRead, out _,
					includeLocks: lockedOnly || (modelRequest == Guid.Empty && titlePage.HasValue), lockedDirectory: lockedDirectory,
					captureDeliveryCheck: lockedLabel ? check => checkLabels = check : null,
					captureTitlePrefix: captureTitles ? check => checkTitlePrefix = check : null );
			}
			catch ( Exception ) { titles = null; }
			finally { changingGarage = false; }

			if ( !ReferenceEquals( GarageSession( caller ), session ) || (long)caller.SteamId != account ) return;
			if ( modelRequest != Guid.Empty )
			{
				if ( lockedLabel )
				{
					if ( titles is null || checkLabels is null || !CurrentRead() ) return;
					var ids = GarageModelRows( titles.Select( title => title.Id ).ToList(), titlePage.Value, out _ );
					if ( ids is null ) return;
					bool StillLocked()
					{
						if ( changingGarage || editingGarageGuest ) return false;
						changingGarage = true;
						try { return checkLabels(); }
						catch ( Exception ) { return false; }
						finally { changingGarage = false; }
					}
					SendGarageChoiceSlots( caller, modelRequest, ids, StillLocked );
				}
				else if ( lockedDirectory && titles != null && CurrentRead() )
				{
					var rows = GarageTitleRows( titles, titlePage.Value, french, out _ );
					if ( rows != null && CurrentRead() )
						SendGarageChoiceSlots( caller, modelRequest, rows.Select( row => row.Id ).ToArray() );
				}
				else if ( ordinaryLabel && titles != null && checkTitlePrefix != null )
					SendGarageChoices( caller, modelRequest, titles.Select( title => title.Id ).ToList(), titlePage.Value,
						SameTitleSource, currentPrefix: checkTitlePrefix );
				return;
			}
			if ( !CurrentRead() ) return;
			if ( titles is null )
			{
				if ( labelCountRequest.HasValue ) return;
				ReplyIfCurrent( caller, unavailable, CurrentRead );
				return;
			}
			if ( lockedOnly )
				titles = titles.Where( title => title.Locked ).ToList();
			// Both page totals and the active/parked summary depend on every counted title.
			bool CurrentTitlePage()
			{
				try
				{
					return SameTitleSource()
						&& checkTitlePrefix?.Invoke( titles.Select( title => title.Id ) ) == true
						&& SameTitleSource();
				}
				catch ( Exception ) { return false; }
			}
			if ( titlePage is int page )
			{
				// Filter only verified owner titles, before computing page totals and offsets.
				if ( titleFilter is { } model )
					titles = titles.Where( title => title.Model == model.Id && title.Parked == model.Parked ).ToList();
				var pageText = GarageTitlePage( titles, page, french, lockedOnly, labelMatches: !lockedOnly && labelQuery != null );
				if ( lockedOnly )
				{
					Reply( caller, pageText );
					return;
				}
				ReplyIfCurrent( caller, pageText, CurrentTitlePage );
				return;
			}
			var parkedCount = titles.Count( title => title.Parked );
			var activeCount = titles.Count - parkedCount;
			if ( labelCountRequest is Guid countNonce )
			{
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !CurrentTitlePage() || caller.Id != titleRecipient ) return;
					ReceiveGarageLabelCounts( titleRecipient, countNonce, activeCount, parkedCount );
				}
				return;
			}
			if ( lockedOnly && titles.Count == 0 )
			{
				Reply( caller, french ? "Aucun véhicule correspondant avec accès invité verrouillé."
					: "No matching vehicles with guest access locked." );
				return;
			}
			var heading = french ? "Véhicules correspondants" : "Vehicle matches";
			if ( lockedOnly )
				heading = (titles.Count > 1 ? (french ? "Nom ambigu · " : "Ambiguous title · ") : string.Empty)
					+ (french ? "Accès invité verrouillé · " : "Guest access locked · ") + heading;
			var titleSummary = french
				? $"{heading} {titles.Count} · En activité {activeCount} · Stationnés {parkedCount}"
				: $"{heading} {titles.Count} · Active {activeCount} · Parked {parkedCount}";
			if ( lockedOnly ) Reply( caller, titleSummary );
			else ReplyIfCurrent( caller, titleSummary, CurrentTitlePage );
			return;
		}

		if ( vehicleId is not null )
		{
			string label = null;
			string InspectDriver()
			{
				if ( bindings is null || vehicleId.Length != 32 || !Guid.TryParseExact( vehicleId, "N", out var key )
					|| key == Guid.Empty || key.ToString( "N" ) != vehicleId ) return null;
				var root = scene.Directory.FindByGuid( key );
				if ( !root.IsValid() || root.IsDestroyed ) return null;
				var car = root.GetComponent<FourWheelVehicle>( true );
				if ( !CurrentGarageInstance( car, key ) || !car.Seat.IsValid() ) return null;
				var driver = car.Seat;
				var seatObject = driver.GameObject;
				var assignment = bindings.DriverAssignment( car );
				bool CurrentOwner() => assignment is null ? ReferenceEquals( ledger.AutomationOwner( root ), caller )
					: bindings.AssignedTo( car, account );

				// Pin the parking record itself. A retrieve and re-park can reuse the same car and GUID.
				var saved = parkedVehicles.GetValueOrDefault( key );
				bool SameState() => CurrentGarageInstance( car, key ) && ReferenceEquals( root, car.GameObject )
					&& ReferenceEquals( assignment, bindings.DriverAssignment( car ) ) && CurrentOwner()
					&& ReferenceEquals( saved, parkedVehicles.GetValueOrDefault( key ) )
					&& (saved is null ? car.Active && root.Enabled
						: saved.Account == account && ReferenceEquals( saved.Vehicle, car ) && !car.Active && !root.Enabled
							&& saved.Pose == root.WorldTransform );
				if ( !SameState() ) return null;
				var before = bindings.OwnerDisplay( car, settings, french );
				var approvals = listings.InspectGarage( out var snapshot );
				if ( !CurrentRead() || approvals is null || !listings.IsCurrentInspection( snapshot ) || !SameState() ) return null;

				// Read the current pass only after both catalog and marker discovery have finished.
				var after = bindings.OwnerDisplay( car, settings, french );
				if ( !CurrentRead() || !listings.IsCurrentInspection( snapshot ) || !SameState() ) return null;

				string result;
				string modelId;
				if ( saved is not null )
				{
					if ( !ListedParked( caller, key, saved, approvals ) ) return null;
					modelId = saved.ModelId;
					var access = assignment is null ? "native"
						: bindings.DriverPolicy( this, car, account, approvals, driver, seatObject, out _ );
					result = access switch
					{
						"locked_pass" => "parked_locked_pass",
						"locked" => "parked_locked",
						null => null,
						_ => "parked"
					};
				}
				else
				{
					result = bindings.DriverPolicy( this, car, account, approvals, driver, seatObject, out modelId );
					if ( assignment is null && !OwnedVehicle( car, caller, approvals, out _, out _ ) ) return null;
				}
				if ( result is null ) return null;
				var model = snapshot.FirstOrDefault( candidate => candidate.Id == modelId );
				if ( model is null ) return null;
				label = after.Text is not null && ReferenceEquals( before.Map, after.Map )
					&& ReferenceEquals( before.Marker, after.Marker ) && before.Key == after.Key && before.Text == after.Text
					? after.Text : listings.DisplayLabel( model, french );
				return CurrentRead() && listings.IsCurrentInspection( snapshot ) && SameState() ? result : null;
			}

			var policy = InspectDriver();
			if ( !CurrentRead() ) return;
			var summary = policy switch
			{
				"parked_locked_pass" => french ? "Véhicule stationné. Accès invité verrouillé. Laissez-passer suspendu." : "Parked. Guest access locked. Pass suspended.",
				"parked_locked" => french ? "Véhicule stationné. Accès invité verrouillé. Aucun laissez-passer actif." : "Parked. Guest access locked. No active pass.",
				"locked" => french ? "Accès invité verrouillé. Aucun laissez-passer actif." : "Guest access locked. No active pass.",
				"locked_pass" => french ? "Accès invité verrouillé. Laissez-passer suspendu." : "Guest access locked. Pass suspended.",
				"parked" => french ? "Conduite indisponible pendant le stationnement." : "Driving unavailable while parked.",
				"native" => french ? "Les règles normales du siège conducteur s’appliquent." : "Standard driver seat rules apply.",
				"owner_only" => french ? "Conduite réservée au propriétaire." : "Only the owner may drive.",
				"shared" => french ? "Un laissez-passer de conduite est en cours de validité." : "A guest driver pass is active.",
				"unshared" when !settings.Enabled( "GarageGuestGrants" ) => french
					? "Nouveaux pass désactivés. Aucun pass actif." : "New guest passes disabled. No active pass.",
				"unshared" => french ? "Partage autorisé. Aucun laissez-passer actif." : "Guest passes allowed. No active pass.",
				_ => unavailable
			};
			Reply( caller, policy is null ? unavailable : $"{label} · {summary}" );
			return;
		}

		var usageRevision = bindings?.MembershipRevision;
		// Both capacity replies count parked slots. Only the active usage directory omits them.
		KeyValuePair<Guid, ParkedVehicle>[] CaptureParkedRecords() => parkedUsage || !usagePage.HasValue
			? parkedVehicles.Where( pair => pair.Value.Account == account ).ToArray() : null;
		var parkedRecords = CaptureParkedRecords();
		bool SameRecords() => parkedRecords is null || (parkedRecords.Length == ParkedGarageUsage( account )
			&& parkedRecords.All( pair => ReferenceEquals( parkedVehicles.GetValueOrDefault( pair.Key ), pair.Value ) ));

		var usagePublication = listings is null ? default : listings.PageSnapshot;
		bool CurrentUsageRead() => CurrentRead() && !changingGarage && !editingGarageGuest
			&& bindings?.MembershipRevision == usageRevision && (listings is null || listings.IsCurrentPage( usagePublication ));
		bool CurrentUsageText() => CurrentUsageRead() && SameRecords();
		if ( garageUnavailable )
		{
			if ( modelRequest == Guid.Empty ) ReplyIfCurrent( caller, unavailable, CurrentUsageText );
			return;
		}
		var models = listings.InspectGarage( out var catalog );
		if ( !CurrentRead() ) return;
		if ( models is null || !listings.IsCurrentInspection( catalog ) || !SameRecords() )
		{
			if ( usagePage.HasValue || !roomOnly )
			{
				// Discovery invalidated the counts. Only the generic refusal uses the post-inspection records.
				parkedRecords = CaptureParkedRecords();
				ReplyIfCurrent( caller, unavailable, CurrentUsageText );
			}
			return;
		}

		if ( usagePage is int requestedPage )
		{
			var usage = GarageUsagePage( caller, account, requestedPage, french, bindings, ledger, listings, models, catalog,
				parkedRecords, out var currentUsage );
			bool CurrentUsagePage()
			{
				try
				{
					return CurrentUsageText() && listings.IsCurrentInspection( catalog )
						&& (currentUsage is null || currentUsage()) && CurrentUsageText();
				}
				catch ( Exception ) { return false; }
			}
			if ( CurrentUsageRead() ) ReplyIfCurrent( caller, usage, CurrentUsagePage );
			return;
		}

		// Withdrawn approvals can hide rows without releasing slots. Count usage exactly as placement does.
		var limit = LimitsSystem.MaxVehicles;
		var countedCars = new List<(FourWheelVehicle Car, GameObject Root, Guid Id, bool Bound)>();
		var boundActive = 0;
		var reviewableBound = 0;
		var parked = parkedRecords.Length;
		var listedActive = 0;
		var listedParked = 0;
		var lockedActive = 0;
		var lockedParked = 0;
		foreach ( var car in scene.GetAllComponents<FourWheelVehicle>() )
		{
			if ( CountsTowardActiveLimit( car, account, bindings, ledger, out var bound ) )
			{
				countedCars.Add( (car, car.GameObject, car.GameObject.Id, bound) );
				if ( bound ) boundActive++;
			}
			if ( roomOnly || !ListedActive( caller, car, models, out _, out var verifiedBinding ) ) continue;
			// Attribution alone can list a car without verifying its garage assignment.
			if ( bound && verifiedBinding ) reviewableBound++;
			listedActive++;
			if ( bindings?.HasGuestLock( car, caller, session ) == true ) lockedActive++;
		}
		var active = countedCars.Count;
		var parking = GarageParkingLimit( limit, settings );
		bool CurrentCapacitySource() => CurrentUsageRead() && listings.IsCurrentInspection( catalog )
			&& LimitsSystem.MaxVehicles == limit && SameRecords();
		bool CurrentCapacityRead() => CurrentCapacitySource()
			&& countedCars.All( row => row.Car.IsValid() && row.Car.Scene == scene
				&& row.Root.IsValid() && !row.Root.IsDestroyed && ReferenceEquals( row.Car.GameObject, row.Root )
				&& row.Root.Id == row.Id && ReferenceEquals( scene.Directory.FindByGuid( row.Id ), row.Root )
				&& CountsTowardActiveLimit( row.Car, account, bindings, ledger, out var stillBound )
				&& stillBound == row.Bound );
		if ( roomOnly )
		{
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentCapacityRead() || !bindings.CanReadGarageRoom ) return;
				ReceiveGarageRoom( caller.Id, roomRequest, limit < 0 ? -1 : Math.Max( 0, limit - active ),
					Math.Max( 0, parking - parked ) );
			}
			return;
		}
		foreach ( var (id, saved) in parkedVehicles )
		{
			if ( !ListedParked( caller, id, saved, models ) ) continue;
			listedParked++;
			if ( bindings?.HasGuestLock( saved.Vehicle, caller, session ) == true ) lockedParked++;
		}
		if ( !CurrentCapacitySource() ) return;

		var maximum = limit < 0 ? (french ? "illimité" : "unlimited") : limit.ToString();
		var message = french
			? $"Garage · En activité {active}/{maximum} · Stationnés {parked}/{parking}"
			: $"Garage · Active {active}/{maximum} · Parked {parked}/{parking}";
		if ( settings.MaxParkedVehicles < RpSettings.Rules[nameof( RpSettings.MaxParkedVehicles )].Default || parking == 0 )
		{
			message += french
				? $"\nStationnement · Plafond configuré {settings.MaxParkedVehicles} · Limite effective {parking}"
				: $"\nParking · Configured ceiling {settings.MaxParkedVehicles} · Effective limit {parking}";
			if ( parking == 0 )
				message += french
					? "\nNouveau stationnement désactivé. Les retraits restent soumis aux vérifications habituelles."
					: "\nNew parking disabled. Retrieval still requires the usual checks.";
		}
		if ( parked > 0 && limit >= 0 && active >= limit )
		{
			message += french
				? $"\nRetrait bloqué par la limite de véhicules actifs · Assignés {boundActive} · Autres attribués {active - boundActive}"
				: $"\nActive limit blocks retrieval · Bound {boundActive} · Separately attributed {active - boundActive}";
			if ( parking > 0 )
				message += french
					? $"\nVéhicules assignés à vérifier pour le stationnement · {reviewableBound}"
					: $"\nBound cars listed for a parking check · {reviewableBound}";
		}
		if ( active != listedActive || parked != listedParked )
			message += french
				? $"\nDans la liste · En activité {listedActive} · Stationnés {listedParked}"
				: $"\nListed · Active {listedActive} · Parked {listedParked}";
		if ( lockedActive > 0 || lockedParked > 0 )
			message += french
				? $"\nAccès invité verrouillé · En activité {lockedActive} · Stationnés {lockedParked}"
				: $"\nGuest access locked · Active {lockedActive} · Parked {lockedParked}";
		if ( bindings is not null ) message += settings.Enabled( "GarageGuestGrants" )
			? GarageBudgetLine( bindings, caller, session, settings, french ) : "\n" + GarageGrantsDisabled( french );
		ReplyIfCurrent( caller, message, CurrentCapacityRead );
	}

	private static string GarageGrantsDisabled( bool french ) => french
		? "Nouveaux pass de conduite désactivés. Les pass existants peuvent être rendus ou révoqués."
		: "New driver passes disabled. Existing passes can still be returned or revoked.";

	private static string GarageBudgetLine( GarageBindings bindings, Connection caller, object session, RpSettings settings, bool french )
	{
		var budget = bindings.GuestGrantBudget( caller, session, settings );
		var line = french
			? $"\nAccès invités à accorder cette session · {budget.Remaining}/{budget.Limit}"
			: $"\nGuest grants remaining this session · {budget.Remaining}/{budget.Limit}";
		if ( budget.Remaining == 0 )
			line += french ? " · Révocation toujours possible" : " · Revocation still available";
		return line;
	}

	private void ShowBorrowedVehicles( Connection caller, int page, bool french ) =>
		ShowDriverPasses( caller, page, french, issued: false );

	private void ShowSharedVehicles( Connection caller, int page, bool french ) =>
		ShowDriverPasses( caller, page, french, issued: true );

	internal Func<IReadOnlyDictionary<string, string>, bool> CaptureIssuedVehicle( Connection caller,
		FourWheelVehicle car, Guid id, string modelId )
	{
		var ledger = PropProtection.Get( Scene );
		var saved = parkedVehicles.GetValueOrDefault( id );
		return models => ledger is not null && ReferenceEquals( ledger, PropProtection.Get( Scene ) )
			&& ReferenceEquals( saved, parkedVehicles.GetValueOrDefault( id ) )
			&& (saved is null
				? ListedActive( caller, car, models, out var model, out var bound ) && bound && model == modelId
				: ReferenceEquals( saved.Vehicle, car ) && saved.ModelId == modelId && saved.Pose == car.GameObject.WorldTransform
					&& ListedParked( caller, id, saved, models )
					&& GarageBindings.Get( Scene )?.Matches( car, saved.Account, saved.Path, modelId ) == true );
	}

	private void ShowDriverPasses( Connection caller, int page, bool french, bool issued, string reference = null,
		bool nextExpiring = false, bool? parkedPassIds = null, Guid choiceRequest = default, bool nearestBorrowed = false,
		int? passengers = null, bool requireMinute = false, PassChoiceScope scope = PassChoiceScope.All )
	{
		if ( scope != PassChoiceScope.All && (scope is not (PassChoiceScope.Session or PassChoiceScope.Timed or PassChoiceScope.Suspended)
			|| (choiceRequest == Guid.Empty && scope != PassChoiceScope.Suspended)
			|| reference != null || nextExpiring || parkedPassIds.HasValue || nearestBorrowed) ) return;
		if ( requireMinute && !passengers.HasValue ) return;
		if ( passengers.HasValue && (!nearestBorrowed || passengers is < 1 or > 8) ) return;
		if ( changingGarage || editingGarageGuest || GarageSession( caller ) is not { } session ) return;
		var profile = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < profile.NextRequest ) return;
		profile.NextRequest = now + 0.25;

		var scene = Scene;
		var account = (long)caller.SteamId;
		var settings = RpConfig.Current;
		var bindings = GarageBindings.Get( scene );
		var listings = VehicleListings.Get( scene );
		bool CurrentRead() => scene == Scene && scene == Game.ActiveScene && account == (long)caller.SteamId
			&& ReferenceEquals( GarageSession( caller ), session ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( bindings, GarageBindings.Get( scene ) ) && ReferenceEquals( listings, VehicleListings.Get( scene ) );
		if ( !CurrentRead() ) return;

		const int size = 3;
		var invalid = french ? "Page invalide. Commencez à la page 1." : "Invalid page. Start at page 1.";
		if ( page < 1 || page > int.MaxValue / size )
		{
			if ( choiceRequest == Guid.Empty ) Reply( caller, invalid );
			return;
		}

		var unavailable = (issued, reference is not null || nextExpiring) switch
		{
			(true, true) => french ? "Pass accordé indisponible." : "Issued pass unavailable.",
			(false, true) => french ? "Pass emprunté indisponible." : "Borrowed pass unavailable.",
			(true, false) => french ? "Liste des véhicules partagés indisponible." : "Shared vehicle list unavailable.",
			_ => french ? "Liste des véhicules empruntés indisponible." : "Borrowed vehicle list unavailable."
		};
		var available = settings is not null && settings.Enabled( "Vehicles" ) && settings.Enabled( "Characters" )
			&& settings.Enabled( "Economy" ) && settings.Enabled( "Commerce" ) && settings.Enabled( "PropProtection" )
			&& bindings is not null && listings is not null;
		var referenceId = Guid.Empty;
		var validReference = reference?.Length == 32 && Guid.TryParseExact( reference, "N", out referenceId )
			&& referenceId != Guid.Empty && referenceId.ToString( "N" ) == reference;
		if ( reference is not null && choiceRequest != Guid.Empty )
		{
			if ( nextExpiring || parkedPassIds.HasValue || nearestBorrowed ) return;
			var seconds = 0;
			if ( available && validReference )
				seconds = issued ? bindings.IssuedPassWindow( this, caller, session, referenceId )
					: bindings.BorrowedPassWindow( this, caller, session, referenceId );
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentRead() ) return;
				if ( issued ) ReceiveIssuedPassWindow( caller.Id, choiceRequest, seconds );
				else ReceiveBorrowedPassWindow( caller.Id, choiceRequest, seconds );
			}
			return;
		}
		if ( !available )
		{
			if ( choiceRequest == Guid.Empty ) Reply( caller, unavailable );
			return;
		}

		if ( nearestBorrowed )
		{
			if ( issued || choiceRequest == Guid.Empty || reference != null || nextExpiring || parkedPassIds.HasValue ) return;
			var player = FindLivePlayer( caller );
			if ( !player.IsValid() ) return;
			var controller = player.Controller;
			var data = player.PlayerData;
			bool Live() => CurrentRead() && !changingGarage && !editingGarageGuest && scene.IsValid() && !scene.IsDestroyed
				&& !scene.IsEditor && player.IsValid() && player.Active && player.Health > 0 && player.Scene == scene
				&& ReferenceEquals( FindLivePlayer( caller ), player ) && ReferenceEquals( player.Network.Owner, caller )
				&& controller.IsValid() && controller.Active && controller.Scene == scene && ReferenceEquals( player.Controller, controller )
				&& controller.GameObject.IsValid() && !controller.GameObject.IsDestroyed && !player.GameObject.IsDestroyed
				&& ReferenceEquals( controller.Network.Owner, caller ) && player.PlayerData == data && IsCurrentPlayerData( data, caller );
			if ( !Live() ) return;
			Func<string> readChoice;
			try { readChoice = bindings.NearestBorrowedPassChoice( this, caller, session, listings, player, Live, passengers, requireMinute ); }
			catch ( Exception ) { return; }
			if ( readChoice is null ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				string code;
				try { code = readChoice(); }
				catch ( Exception ) { return; }
				if ( code is not null && Live() && bindings.CanReadGuestTerms )
					ReceiveNearestBorrowedPassChoice( caller.Id, choiceRequest, code );
			}
			return;
		}

		if ( reference is not null )
		{
			string label = null;
			if ( validReference )
			{
				label = issued
					? bindings.IssuedPassLabel( this, caller, session, referenceId, french, listings,
						() => InspectGarageVehicle( caller, reference, settings, listings, CurrentRead ).Status == "matched" )
					: bindings.BorrowedPassLabel( this, caller, session, listings, referenceId, french );
			}
			if ( CurrentRead() ) Reply( caller, label ?? unavailable );
			return;
		}

		void ReplySuspended( string[] codes, int pageCount )
		{
			if ( !CurrentRead() ) return;
			if ( codes is null || !bindings.CanReadGuestTerms )
			{
				Reply( caller, pageCount > 0 && page > pageCount ? invalid : unavailable );
				return;
			}
			var title = issued
				? french ? "Pass accordés suspendus · Véhicules" : "Suspended issued passes · Vehicle IDs"
				: french ? "Pass empruntés suspendus · Codes de retour" : "Suspended borrowed passes · Return codes";
			var body = codes.Length == 0 ? (french ? "Aucun résultat." : "No matches.") : string.Join( "\n", codes );
			Reply( caller, $"{title} · {page}/{pageCount}\n{body}" );
		}

		if ( !issued && !nextExpiring && (choiceRequest != Guid.Empty || scope == PassChoiceScope.Suspended) )
		{
			var readPage = bindings.BorrowedPassChoices( this, caller, session, listings, french, page, size, scope, out var borrowedPages );
			if ( choiceRequest == Guid.Empty )
			{
				ReplySuspended( readPage?.Invoke(), borrowedPages );
				return;
			}
			if ( readPage is null ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				var choices = readPage();
				if ( choices is null ) return;
				string Slot( int index ) => index < choices.Length ? choices[index] : "";
				if ( CurrentRead() && bindings.CanReadGuestTerms )
					ReceiveBorrowedPassChoices( caller.Id, choiceRequest, Slot( 0 ), Slot( 1 ), Slot( 2 ) );
			}
			return;
		}

		GarageBindings.IssuedRowCheck issuedRows = null;
		var candidates = parkedPassIds.HasValue || (issued && scope != PassChoiceScope.All) ? new List<Guid>() : null;
		var models = listings.InspectGarage( out var catalog, issued
			? prior => issuedRows = bindings.CaptureIssuedRows( this, caller, session, prior, parkedPassIds == true, candidates, scope )
			: null );
		if ( !CurrentRead() ) return;
		if ( candidates is not null )
		{
			if ( issuedRows is null || models is null || !bindings.CanReadGuestTerms || !listings.IsCurrentInspection( catalog ) )
			{
				if ( choiceRequest == Guid.Empty ) Reply( caller, unavailable );
				return;
			}
			// Recheck the original pass and active hierarchy or parked record after discovery.
			var sampledAt = Time.NowDouble;
			var ids = candidates.Where( id => issuedRows( id, models, sampledAt ) ).ToList();
			if ( choiceRequest != Guid.Empty )
			{
				SendGarageChoices( caller, choiceRequest, ids, page,
					() => CurrentRead() && bindings.CanReadGuestTerms && listings.IsCurrentInspection( catalog ),
					id => issuedRows( id, models, Time.NowDouble ) );
				return;
			}
			if ( scope == PassChoiceScope.Suspended )
			{
				var selected = GarageModelRows( ids, page, out var issuedPages );
				var delivery = Time.NowDouble;
				ReplySuspended( selected != null && selected.All( id => issuedRows( id, models, delivery ) )
					&& listings.IsCurrentInspection( catalog ) ? selected.Select( id => id.ToString( "N" ) ).ToArray() : null, issuedPages );
				return;
			}
			var heading = french ? "Pass accordés en cours" : "Live issued passes";
			if ( CurrentRead() ) Reply( caller, bindings.CanReadGuestTerms && listings.IsCurrentInspection( catalog )
				? GarageModelPage( ids, heading, parkedPassIds == true, page, french ) : unavailable );
			return;
		}
		if ( nextExpiring )
		{
			if ( choiceRequest != Guid.Empty )
			{
				if ( models is null || !listings.IsCurrentInspection( catalog ) ) return;
				using ( Rpc.FilterInclude( caller ) )
				{
					var first = issued
						? bindings.NextIssuedPassChoice( this, caller, session, listings, catalog, models, french, issuedRows )
						: bindings.NextBorrowedPassChoice( this, caller, session, listings, catalog, models, french );
					if ( first is null || !CurrentRead() || !bindings.CanReadGuestTerms || !listings.IsCurrentInspection( catalog ) ) return;
					if ( issued ) ReceiveGarageModelChoices( caller.Id, choiceRequest, first, "", "" );
					else ReceiveBorrowedPassChoices( caller.Id, choiceRequest, first, "", "" );
				}
				return;
			}
			var next = models is null || !listings.IsCurrentInspection( catalog ) ? null
				: bindings.NextDriverPassLabel( this, caller, session, listings, catalog, models, french, issued, issuedRows );
			if ( CurrentRead() ) Reply( caller, next is not null && listings.IsCurrentInspection( catalog ) ? next : unavailable );
			return;
		}
		var timedCount = 0;
		var rows = models is null || !listings.IsCurrentInspection( catalog ) ? null
			: bindings.DriverPassLabels( this, caller, session, listings, catalog, models, french, issued, issuedRows, out timedCount );
		if ( !CurrentRead() ) return;
		if ( rows is null || !listings.IsCurrentInspection( catalog ) )
		{
			Reply( caller, unavailable );
			return;
		}

		var pages = Math.Max( 1, (rows.Count + size - 1) / size );
		if ( page > pages ) Reply( caller, invalid );
		else if ( rows.Count == 0 ) Reply( caller, issued
			? french ? "Aucun véhicule partagé." : "No shared vehicles."
			: french ? "Aucun véhicule emprunté." : "No borrowed vehicles." );
		else
		{
			var title = issued
				? french ? "Véhicules partagés" : "Shared vehicles"
				: french ? "Véhicules empruntés" : "Borrowed vehicles";
			if ( rows.Count > 1 )
			{
				title += french
					? $" · Durée limitée {timedCount} · Session {rows.Count - timedCount}"
					: $" · Timed {timedCount} · Session {rows.Count - timedCount}";
				if ( timedCount == 0 )
					title += french
						? " · La prochaine expiration exclut les pass de session."
						: " · Next expiring skips session passes.";
			}
			var body = string.Join( "\n", rows.Skip( (page - 1) * size ).Take( size ) );
			Reply( caller, $"{title} · {page}/{pages}\n{body}" );
		}
	}

	private void ShowVehiclePage( Connection caller, int page ) => ReadVehiclePage( caller, page, null );

	private void ShowVehicleBudget( Connection caller, int maximumPrice, int page ) =>
		ReadVehiclePage( caller, page, maximumPrice );

	private void ReadVehiclePage( Connection caller, int page, int? maximumPrice, bool? french = null, string term = null,
		Guid? choiceRequest = null, string priceId = null, string secondPriceId = null, bool cheapest = false,
		bool affordability = false, int? passengers = null, string capacityModel = null, string secondCapacityModel = null,
		bool roomiest = false, bool comparison = false )
	{
		if ( choiceRequest == Guid.Empty ) return;
		if ( comparison && (priceId is null || secondPriceId is null) ) return;
		if ( roomiest && (!choiceRequest.HasValue || term is null || maximumPrice is null or < -1 || cheapest
			|| passengers.HasValue || priceId != null || capacityModel != null || RpConfig.Current is null) ) return;
		if ( secondCapacityModel != null && (capacityModel is null || secondCapacityModel == capacityModel
			|| !AddonMetadata.ValidId( secondCapacityModel )) ) return;
		if ( capacityModel != null && (!choiceRequest.HasValue || !AddonMetadata.ValidId( capacityModel )
			|| priceId != null || cheapest || passengers.HasValue || RpConfig.Current is null) ) return;
		if ( passengers.HasValue && (!choiceRequest.HasValue || priceId != null || passengers is < 1 or > 8) ) return;
		if ( affordability && (priceId is null || comparison) ) return;
		if ( cheapest && (!choiceRequest.HasValue || priceId != null || term is null || RpConfig.Current is null) ) return;
		if ( secondPriceId != null && (priceId is null || secondPriceId == priceId || !AddonMetadata.ValidId( secondPriceId )) ) return;
		if ( priceId != null && (!choiceRequest.HasValue || !AddonMetadata.ValidId( priceId ) || RpConfig.Current is null) ) return;
		if ( GarageSession( caller ) is not { } admission ) return;
		var scene = Scene;
		var account = (long)caller.SteamId;
		var recipient = caller.Id;
		var session = sessions[recipient];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		var buyerProfile = affordability ? profiles.Get( recipient ) : null;
		var pairBalance = affordability && secondPriceId != null ? buyerProfile?.Balance ?? -1 : -1;
		if ( !RpConfig.EnsureLoaded() || RpConfig.Current is not { } settings || !settings.Enabled( "Characters" ) ) return;

		bool CurrentRequest() => Scene == scene && scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed
			&& ReferenceEquals( settings, RpConfig.Current ) && caller.Id == recipient && (long)caller.SteamId == account
			&& ReferenceEquals( GarageSession( caller ), admission );

		if ( !CurrentRequest() ) return;
		bool ListingsEnabled() => settings.Enabled( "Vehicles" ) && settings.Enabled( "Commerce" ) && settings.Enabled( "Economy" );
		var enabled = ListingsEnabled();
		if ( capacityModel != null && choiceRequest is Guid capacityRequest )
		{
			var source = enabled ? VehicleListings.Get( scene ) : null;
			var publication = source?.PageSnapshot ?? default;
			var layouts = source?.ListingCapacities( capacityModel, secondCapacityModel );
			var layout = layouts?.GetValueOrDefault( capacityModel );
			var secondLayout = secondCapacityModel is null ? null : layouts?.GetValueOrDefault( secondCapacityModel );
			bool CurrentCapacity() => (!enabled || ReferenceEquals( source, VehicleListings.Get( scene ) ))
				&& (source is null || source.IsCurrentPage( publication )) && CurrentRequest();
			if ( !CurrentCapacity() ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( layout != null && !layout.Current() ) return;
				if ( secondLayout != null && !secondLayout.Current() ) return;
				if ( !CurrentCapacity() ) return;
				if ( secondCapacityModel is null )
					ReceiveVehicleListingCapacity( recipient, capacityRequest, layout?.Total ?? -1 );
				else
					ReceiveVehicleCapacityPair( recipient, capacityRequest, layout?.Total ?? -1, secondLayout?.Total ?? -1 );
			}
			return;
		}
		if ( priceId != null && choiceRequest is Guid priceRequest )
		{
			var source = enabled ? VehicleListings.Get( scene ) : null;
			if ( comparison )
			{
				if ( source is null ) return;
				var result = source.ListingComparison( priceId, secondPriceId, out var validate );
				bool SameReader() => CurrentRequest() && ListingsEnabled() && ReferenceEquals( source, VehicleListings.Get( scene ) );
				if ( result is not { } pair || !SameReader() ) return;
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( !SameReader() || !validate() || !SameReader() ) return;
					ReceiveVehicleComparison( recipient, priceRequest, pair.FirstPrice, pair.FirstSeats, pair.SecondPrice, pair.SecondSeats );
				}
				return;
			}
			var publication = source?.PageSnapshot ?? default;
			IReadOnlyList<VehicleModel> snapshot = null;
			var (firstPrice, secondPrice) = source?.ListingPrices( priceId, secondPriceId, out snapshot ) ?? (-1, -1);
			if ( !CurrentRequest() ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				var current = source != null && ReferenceEquals( source, VehicleListings.Get( scene ) )
					&& source.IsCurrentPage( publication ) && source.IsCurrentInspection( snapshot );
				if ( !CurrentRequest() ) return;
				if ( affordability && secondPriceId != null )
				{
					// A retired comparison is silent. Only stable inputs can report unavailable models.
					if ( !settings.Enabled( "Characters" ) || enabled != ListingsEnabled()
						|| (enabled && !ReferenceEquals( source, VehicleListings.Get( scene ) ))
						|| (source != null && !source.IsCurrentPage( publication ))
						|| (snapshot != null && !current)
						|| !ReferenceEquals( buyerProfile, profiles.Get( recipient ) )
						|| (buyerProfile != null && (buyerProfile.Account != account || buyerProfile.Balance != pairBalance)) ) return;
					(int Price, int Shortfall) Compare( int price ) => current && pairBalance >= 0 && price > 0
						? (price, Math.Max( 0, price - pairBalance )) : (-1, -1);
					var first = Compare( firstPrice );
					var second = Compare( secondPrice );
					ReceiveVehicleAffordabilityPair( recipient, priceRequest, first.Price, first.Shortfall, second.Price, second.Shortfall );
				}
				else if ( affordability )
				{
					var available = current && firstPrice > 0 && buyerProfile is { Balance: >= 0 }
						&& buyerProfile.Account == account && ReferenceEquals( buyerProfile, profiles.Get( recipient ) );
					ReceiveVehicleAffordability( recipient, priceRequest, available ? firstPrice : -1,
						available ? Math.Max( 0, firstPrice - buyerProfile.Balance ) : -1 );
				}
				else if ( secondPriceId is null )
					ReceiveVehicleListingPrice( recipient, priceRequest, priceId, current ? firstPrice : -1 );
				else if ( current )
					ReceiveVehiclePricePair( recipient, priceRequest, firstPrice, secondPrice );
			}
			return;
		}
		if ( !enabled )
		{
			if ( choiceRequest is null )
				ReplyIfCurrent( caller, french == true ? "Annonces de véhicules désactivées." : "Vehicle listings disabled.",
					() => CurrentRequest() && settings.Enabled( "Characters" ) && !ListingsEnabled() );
			return;
		}

		var listings = VehicleListings.Get( Scene );
		if ( choiceRequest is Guid request )
		{
			if ( listings is null ) return;
			var publication = listings.PageSnapshot;
			bool CurrentListing( IReadOnlyList<VehicleModel> inspectedCatalog ) =>
				ReferenceEquals( listings, VehicleListings.Get( scene ) ) && listings.IsCurrentPage( publication )
				&& listings.IsCurrentInspection( inspectedCatalog ) && CurrentRequest();
			bool CurrentSelection( IReadOnlyList<VehicleModel> inspectedCatalog, Func<bool> validate )
			{
				if ( !CurrentListing( inspectedCatalog ) ) return false;
				if ( !passengers.HasValue && !roomiest ) return true;
				try { return validate?.Invoke() == true && CurrentListing( inspectedCatalog ); }
				catch ( Exception ) { return false; }
			}
			if ( cheapest )
			{
				IReadOnlyList<VehicleModel> inspected;
				Func<bool> layoutCurrent = null;
				var result = passengers is int minimum
					? listings.CheapestPartyListing( term, french == true, minimum, out inspected, out layoutCurrent )
					: listings.CheapestListing( term, french == true, out inspected );
				if ( result is not { } match || !CurrentRequest() ) return;
				using ( Rpc.FilterInclude( caller ) )
					if ( CurrentSelection( inspected, layoutCurrent ) )
						ReceiveCheapestVehicle( recipient, request, match.Id, match.Price );
				return;
			}
			var budget = maximumPrice == -1 ? null : maximumPrice;
			if ( roomiest )
			{
				var result = listings.RoomiestListing( term, budget, french == true, out var inspected, out var layoutCurrent );
				if ( result is not { } match || !CurrentRequest() ) return;
				using ( Rpc.FilterInclude( caller ) )
					if ( CurrentSelection( inspected, layoutCurrent ) )
						ReceiveRoomiestVehicle( recipient, request, match.Id, match.Price, match.Passengers );
				return;
			}
			IReadOnlyList<VehicleModel> catalog;
			Func<bool> layoutsCurrent = null;
			var ids = passengers is int partySize
				? listings.PartyListingChoices( page, budget, french == true, term, partySize, out catalog, out layoutsCurrent )
				: listings.ListingChoices( page, budget, french == true, term, out catalog );
			if ( ids is null || !CurrentRequest() ) return;
			string Slot( int index ) => index < ids.Length ? ids[index] : "";
			using ( Rpc.FilterInclude( caller ) )
				if ( CurrentSelection( catalog, layoutsCurrent ) )
					ReceiveVehicleListingChoices( recipient, request, Slot( 0 ), Slot( 1 ), Slot( 2 ) );
			return;
		}
		(object Refresh, IReadOnlyList<VehicleModel> Catalog) pageSnapshot = default;
		var message = listings?.BrowsePageForReply( page, maximumPrice, french, term, out pageSnapshot );

		// Discovery and filter entry can both replace the listing snapshot.
		bool CurrentPage() => CurrentRequest() && ReferenceEquals( listings, VehicleListings.Get( scene ) )
			&& (listings is null || listings.IsCurrentPage( pageSnapshot ));
		if ( !CurrentPage() ) return;
		ReplyIfCurrent( caller, message ?? (french == true ? "Annonces de véhicules indisponibles." : "Vehicle listings unavailable."),
			CurrentPage );
	}
}
