using DarkRPNext;

public sealed partial class GameManager
{
	// Parking retains the actual spawned object. No prefab, replacement instance or purchase is created.
	private sealed record ParkedVehicle( long Account, FourWheelVehicle Vehicle, string ModelId,
		string Path, Transform Pose, BBox Bounds, GameObject[] Members );

	private readonly Dictionary<Guid, ParkedVehicle> parkedVehicles = new();
	private bool changingGarage;

	internal bool CanChangeGarageBinding( Scene scene, Guid id ) =>
		Scene == scene && !changingGarage && !parkedVehicles.ContainsKey( id );

	internal bool IsGarageParked( Scene scene, Guid id, FourWheelVehicle car ) =>
		Scene == scene && parkedVehicles.TryGetValue( id, out var saved ) && saved.Vehicle == car
		&& !car.GameObject.Enabled;

	// One admission-scoped window for both garage RPC families. Never replay a previous result.
	private static bool TryRememberGarageRequest( Queue<Guid> recent, Guid request )
	{
		if ( request == Guid.Empty || recent.Contains( request ) ) return false;
		if ( recent.Count >= 64 ) recent.Dequeue();
		recent.Enqueue( request );
		return true;
	}

	private void HandleGarage( Connection caller, string action, string id, Guid request = default )
	{
		if ( changingGarage || editingGarageGuest || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !ProfileReady( caller ) || !Connection.All.Contains( caller ) ) return;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		var account = (long)caller.SteamId;
		var recipient = caller.Id;
		var aim = action == "aim";
		bool? parkedLabel = action switch
		{
			"find_label_active" => false,
			"find_label_parked" => true,
			_ => null
		};
		var findVehicle = action == "find_vehicle";
		var findModel = action is "find_model_active" or "find_model_parked";
		var findLabel = parkedLabel.HasValue || action == "find_label";
		var preview = action is "check_park" or "check_retrieve";
		var activeLocate = action == "locate_active";
		var activeOnly = action is "active_list" or "active_list_after" or "active_list_before";
		var parkedOnly = action is "parked_list" or "parked_list_after" or "parked_list_before";
		var filtered = activeOnly || parkedOnly;
		var nextBatch = action is "list_after" or "active_list_after" or "parked_list_after";
		var previousBatch = action is "list_before" or "active_list_before" or "parked_list_before";
		var paging = filtered || nextBatch || previousBatch;
		if ( (aim || findLabel || findModel || findVehicle || preview || activeLocate || paging) && request == Guid.Empty ) return;
		if ( request != Guid.Empty && !TryRememberGarageRequest( session.RecentGarageRequests, request ) ) return;
		bool CurrentCaller() => Networking.IsHost && !Game.IsOnMenu && Current == this && Game.ActiveScene == Scene
			&& caller.IsActive && caller.Id == recipient && ProfileReady( caller ) && account > 0
			&& account == (long)caller.SteamId && sessions.GetValueOrDefault( recipient ) == session
			&& ReferenceEquals( Connection.Find( recipient ), caller ) && Connection.All.Contains( caller );

		var rows = "";
		var status = "unavailable";
		changingGarage = true;
		try
		{
			if ( CurrentCaller() && RpConfig.Current is { } settings && settings.Enabled( "Vehicles" )
				&& settings.Enabled( "Characters" ) && settings.Enabled( "Commerce" )
				&& settings.Enabled( "Economy" ) && settings.Enabled( "PropProtection" ) )
			{
				var listings = VehicleListings.Get( Scene );
				if ( findVehicle )
				{
					(status, rows) = InspectGarageVehicle( caller, id, settings, listings, CurrentCaller );
				}
				else if ( findModel )
				{
					(status, rows) = InspectGarageModel( caller, id, action == "find_model_parked", settings, listings, CurrentCaller );
				}
				else if ( findLabel )
				{
					(status, rows) = InspectGarageLabel( caller, id, settings, listings, CurrentCaller, parkedLabel );
				}
				else if ( aim )
				{
					(status, rows) = InspectAimedGarage( caller, settings, listings, CurrentCaller );
				}
				else
				{
					var locate = activeLocate || action == "locate";
					var key = Guid.Empty;
					var exactId = id?.Length == 32 && Guid.TryParseExact( id, "N", out key )
						&& key != Guid.Empty && key.ToString( "N" ) == id;
					// Pin the requested instance before catalog discovery, which can run callbacks.
					var pinCursor = previousBatch || (filtered && nextBatch);
					var selected = (activeLocate || pinCursor) && exactId ? Scene.Directory.FindByGuid( key ) : null;
					var savedCursor = parkedOnly && pinCursor ? parkedVehicles.GetValueOrDefault( key ) : null;
					var vehicle = selected.IsValid() && !selected.IsDestroyed
						&& (parkedOnly ? savedCursor is not null && !selected.Enabled : selected.Enabled && !parkedVehicles.ContainsKey( key ))
						? selected.GetComponent<FourWheelVehicle>( true ) : null;
					var active = activeLocate && vehicle.IsValid() && vehicle.Active && !GarageBindings.Occupied( selected )
						&& (GarageBindings.Get( Scene )?.AssignedTo( vehicle, account ) == true
							|| ReferenceEquals( PropProtection.Get( Scene )?.AutomationOwner( selected ), caller ));
					var inspect = locate || preview || paging;
					IReadOnlyList<VehicleModel> catalog = null;
					var models = inspect ? listings?.InspectGarage( out catalog ) : listings?.GarageModels();
					var player = FindLivePlayer( caller );
					bool Ready() => CurrentCaller() && ReferenceEquals( settings, RpConfig.Current )
						&& VehicleListings.Get( Scene ) == listings
						&& (inspect ? listings.IsCurrentInspection( catalog ) : listings.IsCurrentGarage( models ));
					if ( models is not null && Ready() )
					{
						status = action == "list" ? "list" : "blocked";
						if ( paging )
						{
							var validCursor = pinCursor
								? exactId && selected.IsValid() && !selected.IsDestroyed && vehicle.IsValid()
									&& ReferenceEquals( Scene.Directory.FindByGuid( key ), selected )
									&& ReferenceEquals( selected.GetComponent<FourWheelVehicle>( true ), vehicle )
									&& (!parkedOnly || ReferenceEquals( savedCursor, parkedVehicles.GetValueOrDefault( key ) ))
								: filtered ? string.IsNullOrEmpty( id ) : exactId || id == "";
							if ( validCursor )
							{
								var batch = GarageRows( caller, models, out var more, prune: false,
									after: nextBatch ? key : null, before: previousBatch ? key : null,
									activeOnly: activeOnly, parkedOnly: parkedOnly );
								if ( batch is not null )
								{
									rows = batch;
									status = more ? "list_more" : "list";
								}
							}
						}
						else if ( inspect )
						{
							var focus = exactId && (activeLocate || action == "check_park") ? key : Guid.Empty;
							rows = GarageRows( caller, models, out _, prune: false, focus: focus );
						}
						if ( (preview || action is "park" or "retrieve" || (locate && request != Guid.Empty)) && player.IsValid() && exactId )
						{
							var data = player.PlayerData;
							var controller = player.Controller;
							bool Live() => Ready() && player.IsValid() && player.Health > 0 && FindLivePlayer( caller ) == player
								&& controller.IsValid() && controller.Active && player.Controller == controller
								&& player.PlayerData == data && IsCurrentPlayerData( data, caller );
							if ( Live() )
							{
								if ( activeLocate )
								{
									if ( active ) status = LocateActiveGarage( caller, player, models, key, selected, vehicle, rows, Live );
								}
								else if ( locate ) status = LocateGarage( caller, player, models, key, Live );
								else status = ChangeGarage( caller, player, models, key, action is "park" or "check_park",
									Live, preview, catalog, settings );
							}
						}
						if ( !inspect && Ready() )
						{
							// Failed callbacks may have detached the original vehicle or replaced its reservation.
							var focus = exactId && (action == "park" || status == "retrieved") ? key : Guid.Empty;
							rows = GarageRows( caller, models, out var more,
								prune: action == "list" || status is "parked" or "retrieved", focus: focus );
							if ( more && action == "list" && request != Guid.Empty ) status = "list_more";
						}
						if ( !Ready() ) (status, rows) = ("unavailable", "");
					}
				}
			}
		}
		catch ( Exception )
		{
			(status, rows) = ("unavailable", "");
		}
		finally { changingGarage = false; }

		// Player-owned cars (GameManager.OwnedVehicles.Server.cs): take out, store and list beside the map cars.
		if ( CurrentCaller() && RpConfig.Current is { } ownedSettings && ownedSettings.Enabled( "Vehicles" ) )
		{
			try { OwnedGarage( caller, action, id, ref status, ref rows ); }
			catch ( Exception error ) { Log.Warning( $"[drn.garage] owned vehicle request failed: {error.Message}" ); }
		}

		if ( request == Guid.Empty && status is ("occupied" or "too_far" or "obstructed" or "moving" or "no_floor" or "steep_ground") ) status = "blocked";
		if ( CurrentCaller() )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveGarage( recipient, status, rows, request );
	}

	private (Guid Recipient, string Id, string Title)? HandleGarageTitle( Connection caller, string id, Guid request, bool french )
	{
		if ( request == Guid.Empty || changingGarage || editingGarageGuest || GarageSession( caller ) is not { } admission ) return null;
		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return null;
		session.NextRequest = now + 0.25;
		if ( !TryRememberGarageRequest( session.RecentGarageRequests, request ) ) return null;

		var scene = Scene;
		var recipient = caller.Id;
		var account = (long)caller.SteamId;
		bool CurrentOwner() => scene == Scene && scene == Game.ActiveScene && scene.IsValid() && !scene.IsDestroyed
			&& caller.Id == recipient && (long)caller.SteamId == account && ReferenceEquals( GarageSession( caller ), admission );

		var title = string.Empty;
		changingGarage = true;
		try
		{
			if ( id?.Length != 32 || !Guid.TryParseExact( id, "N", out var key ) || key == Guid.Empty || key.ToString( "N" ) != id )
				id = string.Empty;
			else if ( CurrentOwner() && RpConfig.Current is { } settings && settings.Enabled( "Vehicles" )
				&& settings.Enabled( "Characters" ) && settings.Enabled( "Commerce" ) && settings.Enabled( "Economy" )
				&& settings.Enabled( "PropProtection" ) )
			{
				var titles = InspectGarageTitles( caller, null, settings, VehicleListings.Get( scene ), CurrentOwner, out _, key );
				if ( titles is { Count: 1 } && titles[0].Id == key )
					title = french ? titles[0].French : titles[0].English;
			}
		}
		catch ( Exception ) { title = string.Empty; }
		finally { changingGarage = false; }

		return CurrentOwner() ? (recipient, id, title) : null;
	}

	private readonly record struct GarageLabelCandidate( Guid Id, GarageVehicleMarker Marker, string English, string French,
		string Key, FourWheelVehicle Car, GameObject Root, object Assignment, ParkedVehicle Saved, object Held );

	private readonly record struct GarageTitle( string English, string French, string Key, bool Parked, Guid Id, string Model, bool Locked );

	private (string Status, string Rows) InspectGarageLabel( Connection caller, string input, RpSettings settings,
		VehicleListings listings, Func<bool> currentCaller, bool? parkedLabel )
	{
		if ( input is null ) return ("blocked", "");
		var matches = InspectGarageTitles( caller, input, settings, listings, currentCaller, out var invalid );
		if ( matches is null ) return (invalid ? "blocked" : "unavailable", "");
		if ( parkedLabel is bool parked ) matches.RemoveAll( item => item.Parked != parked );
		return GarageMatch( matches.Select( item => (item.Id, item.Model, item.Parked) ) );
	}

	private static (string Status, string Rows) GarageMatch( IEnumerable<(Guid Id, string Model, bool Parked)> matches )
	{
		using var rows = matches.GetEnumerator();
		if ( !rows.MoveNext() ) return ("blocked", "");
		var match = rows.Current;
		if ( rows.MoveNext() ) return ("ambiguous", "");
		return MatchedGarageRow( match.Id, match.Model, match.Parked );
	}

	private static (string Status, string Rows) MatchedGarageRow( Guid id, string model, bool parked )
	{
		var state = parked ? "parked" : "active";
		return ("matched", $"{id:N}:{model}:{state}");
	}

	private (string Status, string Rows) InspectGarageVehicle( Connection caller, string input, RpSettings settings,
		VehicleListings listings, Func<bool> currentCaller )
	{
		if ( input?.Length != 32 || !Guid.TryParseExact( input, "N", out var id )
			|| id == Guid.Empty || id.ToString( "N" ) != input ) return ("blocked", "");

		var scene = Scene;
		var bindings = GarageBindings.Get( scene );
		var ledger = PropProtection.Get( scene );
		if ( listings is null || ledger is null ) return ("unavailable", "");

		var root = scene.Directory.FindByGuid( id );
		if ( !root.IsValid() || root.IsDestroyed ) return ("blocked", "");
		var car = root.GetComponent<FourWheelVehicle>( true );
		if ( !CurrentGarageInstance( car, id ) ) return ("blocked", "");
		var assignment = bindings?.DriverAssignment( car );
		var saved = parkedVehicles.GetValueOrDefault( id );
		var account = (long)caller.SteamId;

		bool SameOwnerRow() => CurrentGarageInstance( car, id ) && ReferenceEquals( root, car.GameObject )
			&& ReferenceEquals( assignment, bindings?.DriverAssignment( car ) )
			&& ReferenceEquals( saved, parkedVehicles.GetValueOrDefault( id ) )
			&& (saved is null || (saved.Account == account && ReferenceEquals( saved.Vehicle, car ) && saved.Pose == root.WorldTransform ))
			&& (assignment is null ? ReferenceEquals( ledger.AutomationOwner( root ), caller ) : bindings.AssignedTo( car, account ));

		string ListedModel( IReadOnlyDictionary<string, string> models )
		{
			if ( saved is not null ) return ListedParked( caller, id, saved, models ) ? saved.ModelId : null;
			return ListedActive( caller, car, models, out var model ) ? model : null;
		}

		if ( !SameOwnerRow() ) return ("blocked", "");
		string before = null;
		var inspected = listings.InspectGarage( out var catalog, models => before = ListedModel( models ) );
		if ( inspected is null || !currentCaller() || Scene != scene || !scene.IsValid() || scene.IsDestroyed
			|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( listings, VehicleListings.Get( scene ) )
			|| !ReferenceEquals( bindings, GarageBindings.Get( scene ) ) || !ReferenceEquals( ledger, PropProtection.Get( scene ) )
			|| !listings.IsCurrentInspection( catalog ) ) return ("unavailable", "");
		if ( before is null || !SameOwnerRow() || ListedModel( inspected ) != before ) return ("blocked", "");
		return MatchedGarageRow( id, before, saved is not null );
	}

	private (string Status, string Rows) InspectGarageModel( Connection caller, string model, bool parked,
		RpSettings settings, VehicleListings listings, Func<bool> currentCaller )
	{
		if ( !AddonMetadata.ValidId( model ) ) return ("blocked", "");
		var ids = InspectGarageModelIds( caller, model, parked, settings, listings, currentCaller, single: true );
		if ( ids is null ) return ("unavailable", "");
		return GarageMatch( ids.Select( id => (id, model, parked) ) );
	}

	private List<Guid> InspectGarageModelIds( Connection caller, string model, bool parked, RpSettings settings,
		VehicleListings listings, Func<bool> currentCaller, bool single, bool? metadataFrench = null,
		Action<Func<IEnumerable<Guid>, bool>> captureDeliveryCheck = null )
	{
		var scene = Scene;
		var bindings = GarageBindings.Get( scene );
		var ledger = PropProtection.Get( scene );
		if ( listings is null || ledger is null ) return null;
		bool CurrentModelRead() => currentCaller() && Scene == scene && scene.IsValid() && !scene.IsDestroyed
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( VehicleListings.Get( scene ), listings )
			&& ReferenceEquals( GarageBindings.Get( scene ), bindings ) && ReferenceEquals( PropProtection.Get( scene ), ledger );

		// Untitled vehicles participate too. Never prune parked records or stop at a page boundary.
		bool Matches( string key ) => metadataFrench is bool french
			? listings.MatchesOwnedMetadata( key, model, french ) : key == model;
		IEnumerable<(Guid Id, FourWheelVehicle Car, ParkedVehicle Saved, string Model)> Candidates( IReadOnlyDictionary<string, string> models )
		{
			if ( parked )
			{
				foreach ( var (id, saved) in parkedVehicles )
					if ( saved.Account == (long)caller.SteamId && ListedParked( caller, id, saved, models )
						&& saved.Pose == saved.Vehicle.GameObject.WorldTransform && Matches( saved.ModelId ) )
						yield return (id, saved.Vehicle, saved, saved.ModelId);
				yield break;
			}
			foreach ( var car in scene.GetAllComponents<FourWheelVehicle>() )
				if ( ListedActive( caller, car, models, out var key ) && Matches( key ) )
					yield return (car.GameObject.Id, car, null, key);
		}

		Dictionary<Guid, (FourWheelVehicle Car, GameObject Root, object Assignment, ParkedVehicle Saved, string Model)> before = new();
		var inspected = listings.InspectGarage( out var catalog, prior =>
		{
			foreach ( var item in Candidates( prior ) )
				before.Add( item.Id, (item.Car, item.Car.GameObject, bindings?.DriverAssignment( item.Car ), item.Saved, item.Model) );
		} );
		if ( inspected is null || !CurrentModelRead() || !listings.IsCurrentInspection( catalog ) ) return null;

		// The single finder needs only two IDs for ambiguity. Both reads verify every pinned record.
		var matches = new List<Guid>( single ? 2 : before.Count );
		var pinned = captureDeliveryCheck is null ? null : before.ToDictionary( row => row.Key, row => row.Value );
		foreach ( var item in Candidates( inspected ) )
		{
			if ( !before.Remove( item.Id, out var prior ) || prior.Model != item.Model || !ReferenceEquals( prior.Car, item.Car )
				|| !ReferenceEquals( prior.Root, item.Car.GameObject ) || !ReferenceEquals( prior.Saved, item.Saved )
				|| !ReferenceEquals( prior.Assignment, bindings?.DriverAssignment( item.Car ) ) ) return null;
			if ( !single || matches.Count < 2 ) matches.Add( item.Id );
		}
		if ( before.Count != 0 || !CurrentModelRead() || !listings.IsCurrentInspection( catalog ) ) return null;
		if ( pinned != null )
		{
			bool StillListed( Guid id )
			{
				if ( !pinned.TryGetValue( id, out var row ) || !CurrentGarageInstance( row.Car, id )
					|| !ReferenceEquals( row.Root, row.Car.GameObject )
					|| !ReferenceEquals( row.Assignment, bindings?.DriverAssignment( row.Car ) ) ) return false;
				if ( !parked ) return ListedActive( caller, row.Car, inspected, out var key ) && key == row.Model;
				return parkedVehicles.TryGetValue( id, out var saved ) && ReferenceEquals( saved, row.Saved )
					&& ReferenceEquals( saved.Vehicle, row.Car ) && saved.ModelId == row.Model
					&& saved.Pose == row.Root.WorldTransform && ListedParked( caller, id, saved, inspected );
			}
			captureDeliveryCheck( prefix => CurrentModelRead() && listings.IsCurrentInspection( catalog )
				&& prefix.All( StillListed ) && CurrentModelRead() && listings.IsCurrentInspection( catalog ) );
		}
		return matches;
	}

	private static string ValidatedGarageLabel( string input )
	{
		if ( input.Length > 64 || input.Any( char.IsControl ) ) return null;
		var text = input.Trim( ' ' ).Normalize();
		return GarageBindings.ValidOwnerLabel( text ) ? text : null;
	}

	// The directory, single-title lookup and text searches share the same two snapshots.
	private List<GarageTitle> InspectGarageTitles( Connection caller, string input, RpSettings settings,
		VehicleListings listings, Func<bool> currentCaller, out bool invalid, Guid? selectedId = null, bool includeLocks = false,
		bool lockedDirectory = false, Action<Func<bool>> captureDeliveryCheck = null,
		Action<Func<IEnumerable<Guid>, bool>> captureTitlePrefix = null )
	{
		invalid = false;
		string text = null;
		if ( input is not null )
		{
			invalid = true;
			text = ValidatedGarageLabel( input );
			if ( text is null ) return null;
			invalid = false;
		}
		var scene = Scene;
		var bindings = GarageBindings.Get( scene );
		var ledger = PropProtection.Get( scene );
		if ( bindings is null || listings is null || ledger is null ) return null;
		var map = bindings.LabelMap( settings );
		if ( lockedDirectory && !bindings.CanReadGuestTerms ) return null;
		if ( map is null && (!lockedDirectory || text is not null) ) return null;
		var admission = GarageSession( caller );
		if ( admission is null ) return null;
		var account = (long)caller.SteamId;
		bool CurrentLookup() => currentCaller() && ReferenceEquals( GarageSession( caller ), admission )
			&& Scene == scene && scene.IsValid() && !scene.IsDestroyed
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( listings, VehicleListings.Get( scene ) )
			&& ReferenceEquals( bindings, GarageBindings.Get( scene ) ) && ReferenceEquals( ledger, PropProtection.Get( scene ) )
			&& (!lockedDirectory || bindings.CanReadGuestTerms) && ReferenceEquals( map, bindings.LabelMap( settings ) );

		// Never choose a different car if discovery changes which titles match.
		IEnumerable<GarageLabelCandidate> Candidates()
		{
			var rows = lockedDirectory ? bindings.LockedGarageRows( map, caller, admission, text )
				: bindings.MatchingMarkers( map, text ).Select( row => (row.Marker, row.Key, row.Car, (object)null) );
			foreach ( var (marker, key, car, held) in rows )
			{
				var root = car.GameObject;
				var id = root.Id;
				if ( selectedId.HasValue && id != selectedId.Value ) continue;
				if ( !CurrentGarageInstance( car, id ) ) continue;
				var assignment = bindings.DriverAssignment( car );
				if ( assignment is null ? !ReferenceEquals( ledger.AutomationOwner( root ), caller )
					: !bindings.AssignedTo( car, account ) ) continue;
				var saved = parkedVehicles.GetValueOrDefault( id );
				if ( saved is null ? !car.Active || !root.Enabled
					: saved.Account != account || !ReferenceEquals( saved.Vehicle, car ) || car.Active || root.Enabled
						|| saved.Pose != root.WorldTransform ) continue;
				yield return new GarageLabelCandidate( id, marker, marker?.OwnerLabel, marker?.FrenchOwnerLabel, key, car, root, assignment, saved, held );
			}
		}

		string ListedModel( GarageLabelCandidate item, IReadOnlyDictionary<string, string> approved )
		{
			if ( item.Saved is not null )
			{
				if ( !ListedParked( caller, item.Id, item.Saved, approved ) ) return null;
				if ( lockedDirectory && !bindings.Matches( item.Car, account, item.Saved.Path, item.Saved.ModelId ) ) return null;
				return item.Saved.ModelId;
			}
			if ( !ListedActive( caller, item.Car, approved, out var model, out var bound ) ) return null;
			return lockedDirectory && !bound ? null : model;
		}

		static bool SameRow( GarageLabelCandidate prior, GarageLabelCandidate item ) =>
			prior.Key == item.Key && prior.English == item.English && prior.French == item.French
			&& ReferenceEquals( prior.Marker, item.Marker ) && ReferenceEquals( prior.Held, item.Held )
			&& ReferenceEquals( prior.Car, item.Car ) && ReferenceEquals( prior.Root, item.Root )
			&& ReferenceEquals( prior.Assignment, item.Assignment ) && ReferenceEquals( prior.Saved, item.Saved );

		var before = Candidates().ToDictionary( candidate => candidate.Id );
		var original = captureDeliveryCheck is null && captureTitlePrefix is null
			? null : new Dictionary<Guid, GarageLabelCandidate>( before );
		Dictionary<Guid, string> pinned = null;
		void PinModels( IReadOnlyDictionary<string, string> prior ) =>
			pinned = before.Values.ToDictionary( item => item.Id, item => ListedModel( item, prior ) );
		var models = listings.InspectGarage( out var catalog, lockedDirectory ? PinModels : null );
		if ( !CurrentLookup() || models is null || !listings.IsCurrentInspection( catalog ) ) return null;
		var titles = new List<GarageTitle>();
		foreach ( var item in Candidates() )
		{
			if ( !before.Remove( item.Id, out var prior ) || !SameRow( prior, item ) ) return null;

			var model = ListedModel( item, models );
			if ( lockedDirectory && pinned[item.Id] != model ) return null;
			if ( model is null ) continue;
			var french = GarageBindings.ValidOwnerLabel( item.French ) ? item.French : item.English ?? "Sans nom";
			var locked = includeLocks && bindings.HasGuestLock( item.Car, caller, admission );
			if ( lockedDirectory && !locked ) return null;
			titles.Add( new GarageTitle( item.English ?? "Untitled", french, item.Key, item.Saved is not null, item.Id, model, locked ) );
		}
		if ( before.Count != 0 || !CurrentLookup() || !listings.IsCurrentInspection( catalog ) ) return null;
		if ( captureTitlePrefix != null && !lockedDirectory )
		{
			var listed = titles.ToDictionary( title => title.Id, title => title.Model );
			var mapId = RpConfig.NormalizeMapId( map.MapName );
			bool SameTitle( Guid id )
			{
				if ( !original.TryGetValue( id, out var row ) || !listed.TryGetValue( id, out var model )
					|| !CurrentGarageInstance( row.Car, id ) || !ReferenceEquals( row.Root, row.Car.GameObject )
					|| !ReferenceEquals( row.Assignment, bindings.DriverAssignment( row.Car ) )
					|| (row.Assignment != null && !bindings.AssignedTo( row.Car, account ))
					|| !ReferenceEquals( row.Saved, parkedVehicles.GetValueOrDefault( id ) )
					|| (row.Saved != null && row.Saved.Pose != row.Root.WorldTransform) ) return false;
				var marker = row.Marker;
				if ( !marker.IsValid() || !marker.Enabled || (row.Car.Active && !marker.Active)
					|| marker.MapId != mapId || marker.VehicleKey != row.Key || !ReferenceEquals( marker.GameObject, row.Root )
					|| marker.OwnerLabel != row.English || marker.FrenchOwnerLabel != row.French ) return false;
				var markers = row.Root.GetComponentsInChildren<GarageVehicleMarker>( true ).ToArray();
				return markers.Length == 1 && ReferenceEquals( markers[0], marker ) && ListedModel( row, models ) == model;
			}
			captureTitlePrefix( prefix => CurrentLookup() && RpConfig.NormalizeMapId( map.MapName ) == mapId
				&& listings.IsCurrentInspection( catalog )
				&& prefix.All( SameTitle ) && CurrentLookup() && listings.IsCurrentInspection( catalog ) );
		}
		// A lock or title change anywhere in the filtered set can shift the requested page.
		if ( original != null && lockedDirectory )
			captureDeliveryCheck( () =>
			{
				if ( !CurrentLookup() || !listings.IsCurrentInspection( catalog ) ) return false;
				foreach ( var item in Candidates() )
					if ( !original.Remove( item.Id, out var prior ) || !SameRow( prior, item )
						|| pinned[item.Id] != ListedModel( item, models ) ) return false;
				return original.Count == 0 && CurrentLookup() && listings.IsCurrentInspection( catalog );
			} );
		return titles;
	}

	private (string Status, string Rows) InspectAimedGarage( Connection caller, RpSettings settings,
		VehicleListings listings, Func<bool> currentCaller )
	{
		const int range = 256;
		var scene = Scene;
		var player = FindLivePlayer( caller );
		var bindings = GarageBindings.Get( scene );
		var ledger = PropProtection.Get( scene );
		if ( listings is null || ledger is null || scene.IsEditor ) return ("unavailable", "");
		if ( !player.IsValid() ) return ("blocked", "");
		var controller = player.Controller;
		var data = player.PlayerData;
		var account = (long)caller.SteamId;
		bool Live() => currentCaller() && scene == Scene && scene.IsValid() && !scene.IsDestroyed
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( listings, VehicleListings.Get( scene ) )
			&& ReferenceEquals( ledger, PropProtection.Get( scene ) ) && ReferenceEquals( bindings, GarageBindings.Get( scene ) )
			&& player.IsValid() && player.Active && player.Scene == scene && player.Health > 0
			&& ReferenceEquals( player.Network.Owner, caller ) && ReferenceEquals( FindLivePlayer( caller ), player )
			&& controller.IsValid() && controller.Active && ReferenceEquals( player.Controller, controller )
			&& player.PlayerData == data && IsCurrentPlayerData( data, caller );

		if ( !Live() ) return ("blocked", "");
		var eye = player.EyeTransform;
		var origin = eye.Position;
		var forward = eye.Forward;
		bool SameAim() => Live() && player.EyeTransform.Position == origin && player.EyeTransform.Forward == forward
			&& origin.Distance( player.WorldPosition ) <= 100;
		if ( !SameAim() || forward.Length is not (>= 0.999f and <= 1.001f) ) return ("blocked", "");
		var hit = scene.Trace.Ray( origin, origin + forward * range ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !SameAim() || !hit.Hit || hit.StartedSolid || !(origin.Distance( hit.HitPosition ) <= range)
			|| !hit.GameObject.IsValid() || hit.GameObject.IsDestroyed || hit.GameObject.Scene != scene ) return ("blocked", "");

		var root = hit.GameObject.Root;
		if ( !root.IsValid() || root.IsDestroyed ) return ("blocked", "");
		var key = root.Id;
		var car = root.GetComponent<FourWheelVehicle>( true );
		if ( !CurrentGarageInstance( car, key ) ) return ("blocked", "");
		var assignment = bindings?.DriverAssignment( car );
		var pose = root.WorldTransform;
		bool StillOwned() => SameAim() && hit.GameObject.IsValid() && !hit.GameObject.IsDestroyed
			&& hit.GameObject.Scene == scene && ReferenceEquals( hit.GameObject.Root, root )
			&& CurrentGarageInstance( car, key ) && ReferenceEquals( car.GameObject, root )
			&& root.Enabled && car.Active && root.WorldTransform == pose && !parkedVehicles.ContainsKey( key )
			&& ReferenceEquals( assignment, bindings?.DriverAssignment( car ) )
			&& (assignment is null ? ReferenceEquals( ledger.AutomationOwner( root ), caller ) : bindings.AssignedTo( car, account ));

		if ( !StillOwned() ) return ("blocked", "");
		var models = listings.InspectGarage( out var catalog );
		if ( !StillOwned() || models is null || !listings.IsCurrentInspection( catalog ) ) return ("unavailable", "");
		if ( !ListedActive( caller, car, models, out var model ) || !StillOwned() || !listings.IsCurrentInspection( catalog ) )
			return ("blocked", "");
		return ("aimed", $"{key:N}:{model}:active");
	}

	private bool OwnedVehicle( FourWheelVehicle vehicle, Connection caller, IReadOnlyDictionary<string, string> models,
		out string path, out string modelId ) =>
		OwnedVehicle( vehicle, caller, models, out path, out modelId, out _ );

	private bool OwnedVehicle( FourWheelVehicle vehicle, Connection caller, IReadOnlyDictionary<string, string> models,
		out string path, out string modelId, out bool verifiedBinding )
	{
		verifiedBinding = false;
		path = modelId = null;
		if ( !vehicle.IsValid() || vehicle.Scene != Scene ) return false;
		var root = vehicle.GameObject;
		if ( !root.IsValid() || root.IsDestroyed || root.Root != root || root.IsProxy || !root.Network.Active ) return false;

		var renderer = root.GetComponent<SkinnedModelRenderer>( true );
		if ( !renderer.IsValid() || !renderer.Enabled || renderer.Model is not { IsValid: true, IsError: false } model ) return false;
		path = model.ResourcePath;
		if ( string.IsNullOrEmpty( path ) || !models.TryGetValue( path, out modelId ) ) return false;
		var account = (long)caller.SteamId;
		verifiedBinding = GarageBindings.Get( Scene )?.Matches( vehicle, account, path, modelId ) == true;
		if ( verifiedBinding ) return true;

		var ledger = PropProtection.Get( Scene );
		return ledger is not null && ReferenceEquals( ledger.AutomationOwner( root ), caller )
			&& root.GetAllObjects( false ).All( go => ledger.AttributedTo( go, account ) );
	}

	private string LocateActiveGarage( Connection caller, Player player, IReadOnlyDictionary<string, string> models,
		Guid id, GameObject root, FourWheelVehicle car, string rows, Func<bool> live )
	{
		if ( !LocatableActive( caller, models, car, out var model )
			|| !ReferenceEquals( car.GameObject, root ) || root.Id != id
			|| !rows.Split( '\n' ).Contains( $"{id:N}:{model}:active" ) || !live() ) return "blocked";

		return GarageDirection( player.WorldPosition, root.WorldPosition );
	}

	// ListedActive enforces the same exact root, model and owner checks used to build the focused row.
	private bool LocatableActive( Connection caller, IReadOnlyDictionary<string, string> models,
		FourWheelVehicle car, out string model ) =>
		ListedActive( caller, car, models, out model ) && !GarageBindings.Occupied( car.GameObject );

	// Null means the inspection failed. An empty root is a valid search with no eligible vehicle.
	private readonly record struct GarageLocation( Guid Id, float Distance, string Direction )
	{
		public (int Free, int Total) PassengerSeats { get; init; }
	}

	private Player GarageLocator( Connection caller, Func<bool> currentRead, out Func<bool> live )
	{
		live = null;
		var player = FindLivePlayer( caller );
		if ( !player.IsValid() ) return null;
		var controller = player.Controller;
		var data = player.PlayerData;
		bool Live() => currentRead() && !changingGarage && !editingGarageGuest && player.IsValid()
			&& player.Health > 0 && FindLivePlayer( caller ) == player && controller.IsValid() && controller.Active
			&& player.Controller == controller && player.PlayerData == data && IsCurrentPlayerData( data, caller );
		live = Live;
		return Live() ? player : null;
	}

	private GarageLocation? ExactActiveLocation( Connection caller, Guid id, GarageBindings bindings,
		VehicleListings listings, Func<bool> currentRead, out Func<bool> deliveryCurrent )
	{
		deliveryCurrent = null;
		var player = GarageLocator( caller, currentRead, out var live );
		if ( player is null ) return null;
		var root = Scene.Directory.FindByGuid( id );
		if ( !root.IsValid() || root.IsDestroyed ) return null;
		var car = root.GetComponent<FourWheelVehicle>( true );
		if ( !CurrentGarageInstance( car, id ) ) return null;
		var seat = car.Seat;
		var assignment = bindings?.DriverAssignment( car );
		var origin = player.WorldPosition;
		var destination = root.WorldPosition;
		var publication = listings.PageSnapshot;
		string model = null;
		var models = listings.InspectGarage( out var catalog, prior =>
		{
			if ( LocatableActive( caller, prior, car, out var key ) ) model = key;
		} );
		bool Current() => live() && listings.IsCurrentPage( publication )
			&& (model is null || models is null || (listings.IsCurrentInspection( catalog )
				&& LocatableActive( caller, models, car, out var key ) && key == model
				&& ReferenceEquals( car.GameObject, root ) && root.Id == id && ReferenceEquals( car.Seat, seat )
				&& ReferenceEquals( bindings?.DriverAssignment( car ), assignment )
				&& origin.Equals( player.WorldPosition ) && destination.Equals( root.WorldPosition )));
		deliveryCurrent = Current;
		if ( model is null || models is null || !Current() ) return null;
		return VerifiedGarageLocation( id, origin, destination, (destination - origin).Length );
	}

	private GarageLocation? ExactParkedLocation( Connection caller, Guid id, GarageBindings bindings,
		VehicleListings listings, Func<bool> currentRead, out Func<bool> deliveryCurrent )
	{
		deliveryCurrent = null;
		if ( !parkedVehicles.TryGetValue( id, out var saved ) || saved.Account != (long)caller.SteamId
			|| !CurrentGarageInstance( saved.Vehicle, id ) ) return null;
		var player = GarageLocator( caller, currentRead, out var live );
		if ( player is null ) return null;
		var origin = player.WorldPosition;
		var root = saved.Vehicle.GameObject;
		var assignment = bindings?.DriverAssignment( saved.Vehicle );
		if ( assignment is not null && !bindings.AssignedTo( saved.Vehicle, saved.Account ) ) return null;

		bool Eligible( IReadOnlyDictionary<string, string> approvals ) =>
			CurrentGarageInstance( saved.Vehicle, id ) && ReferenceEquals( root, saved.Vehicle.GameObject )
			&& ReferenceEquals( assignment, bindings?.DriverAssignment( saved.Vehicle ) )
			&& CanLocateParked( caller, approvals, id, saved );

		var publication = listings.PageSnapshot;
		var before = false;
		var models = listings.InspectGarage( out var catalog, prior => before = Eligible( prior ) );
		bool SameSearch() => live() && listings.IsCurrentPage( publication ) && origin.Equals( player.WorldPosition );
		if ( !before || models is null )
		{
			deliveryCurrent = SameSearch;
			return null;
		}
		deliveryCurrent = () => SameSearch() && listings.IsCurrentInspection( catalog ) && Eligible( models );
		var destination = saved.Pose.Position;
		return VerifiedGarageLocation( id, origin, destination, (destination - origin).Length );
	}

	private GarageLocation? NearestGarageVehicle( Connection caller, GarageBindings bindings,
		VehicleListings listings, Func<bool> currentRead, bool parked, string modelId, int? passengers, object sharingSession,
		out Func<bool> deliveryCurrent, Func<FourWheelVehicle, bool> matchesTitle = null )
	{
		deliveryCurrent = null;
		var player = GarageLocator( caller, currentRead, out var Live );
		if ( player is null ) return null;
		if ( !parked ) return NearestActiveVehicle( caller, bindings, listings, player, Live, modelId, passengers, sharingSession,
			out deliveryCurrent, matchesTitle );

		// Pin the parked record, root and ownership source before mounted catalog callbacks.
		bool LayoutReady() => !passengers.HasValue || bindings?.CanReadGuestTerms == true;
		if ( !LayoutReady() ) return null;
		var candidates = new List<(Guid Id, ParkedVehicle Saved, GameObject Root, object Assignment,
			int Capacity, Func<IReadOnlyDictionary<string, string>, bool> Layout)>();
		var models = listings.InspectGarage( out var catalog, prior =>
		{
			foreach ( var (id, saved) in parkedVehicles )
			{
				if ( modelId is not null && saved.ModelId != modelId ) continue;
				if ( matchesTitle != null && !matchesTitle( saved.Vehicle ) ) continue;
				if ( !ListedParked( caller, id, saved, prior ) || saved.Vehicle.GameObject.WorldTransform != saved.Pose ) continue;
				var assignment = bindings?.DriverAssignment( saved.Vehicle );
				if ( assignment is not null && !bindings.AssignedTo( saved.Vehicle, saved.Account ) ) continue;
				var capacity = -1;
				Func<IReadOnlyDictionary<string, string>, bool> layout = null;
				if ( passengers is int minimum )
				{
					layout = bindings.CaptureParkedCapacity( this, caller, id, minimum, out capacity );
					if ( layout is null || !layout( prior ) ) continue;
				}
				candidates.Add( (id, saved, saved.Vehicle.GameObject, assignment, capacity, layout) );
			}
		} );
		if ( models is null || !listings.IsCurrentInspection( catalog ) || !Live() || !player.WorldPosition.IsFinite ) return null;
		var origin = player.WorldPosition;
		bool StillParked( int index )
		{
			var (id, saved, root, assignment, _, layout) = candidates[index];
			return (modelId is null || saved.ModelId == modelId)
				&& (matchesTitle is null || matchesTitle( saved.Vehicle ))
				&& (!passengers.HasValue || layout?.Invoke( models ) == true)
				&& CurrentGarageInstance( saved.Vehicle, id ) && ReferenceEquals( root, saved.Vehicle.GameObject )
				&& ReferenceEquals( assignment, bindings?.DriverAssignment( saved.Vehicle ) )
				&& CanLocateParked( caller, models, id, saved );
		}
		var winner = -1;
		var distance = float.PositiveInfinity;
		for ( var i = 0; i < candidates.Count; i++ )
		{
			var range = (candidates[i].Saved.Pose.Position - origin).Length;
			if ( !float.IsFinite( range ) || range > distance
				|| (range == distance && candidates[i].Id.CompareTo( candidates[winner].Id ) >= 0) ) continue;
			if ( !StillParked( i ) ) continue;
			winner = i;
			distance = range;
		}
		// Repeat only the selected record and original search checks at private delivery.
		bool CurrentParkedResult() => Live() && LayoutReady() && listings.IsCurrentInspection( catalog )
			&& origin.Equals( player.WorldPosition ) && (winner < 0 || StillParked( winner ));
		if ( !CurrentParkedResult() ) return null;
		deliveryCurrent = CurrentParkedResult;
		if ( winner < 0 ) return default( GarageLocation );
		var selected = candidates[winner];
		var location = VerifiedGarageLocation( selected.Id, origin, selected.Saved.Pose.Position, distance );
		if ( passengers.HasValue && location is { } ride )
			return ride with { PassengerSeats = (-1, selected.Capacity) };
		return location;
	}

	private GarageLocation? NearestActiveVehicle( Connection caller, GarageBindings bindings,
		VehicleListings listings, Player player, Func<bool> live, string modelId, int? passengers, object sharingSession,
		out Func<bool> deliveryCurrent, Func<FourWheelVehicle, bool> matchesTitle )
	{
		deliveryCurrent = null;
		var sample = sharingSession is null ? 0d : Time.NowDouble;
		if ( !double.IsFinite( sample ) ) return null;
		bool Shareable( FourWheelVehicle car ) => sharingSession is null ||
			bindings.CanOfferGuestSeat( car, caller, sharingSession, sample );
		bool Ready() => !passengers.HasValue || bindings?.CanReadGuestTerms == true;
		if ( !Ready() ) return null;
		// Only the ordinary seat finder permits seated passengers.
		var ordinarySeatSearch = passengers.HasValue && sharingSession is null;
		var candidates = new List<(Guid Id, GameObject Root, FourWheelVehicle Car, BaseChair Seat, object Assignment,
			string Model, GarageBindings.SeatSnapshot Seats)>();
		var models = listings.InspectGarage( out var catalog, prior =>
		{
			foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
			{
				if ( matchesTitle != null && !matchesTitle( car ) ) continue;
				string model = null;
				if ( !ordinarySeatSearch )
				{
					if ( !LocatableActive( caller, prior, car, out model ) ) continue;
					if ( modelId is not null && model != modelId ) continue;
					if ( !Shareable( car ) ) continue;
				}
				GarageBindings.SeatSnapshot seats = null;
				if ( passengers is int requiredSeats )
				{
					seats = bindings.CaptureActiveSeatSnapshot( this, car, (long)caller.SteamId, requiredSeats, modelId );
					if ( seats is null || !seats.Current( prior ) ) continue;
				}
				var root = car.GameObject;
				candidates.Add( (root.Id, root, car, car.Seat, bindings?.DriverAssignment( car ), model, seats) );
			}
		} );
		if ( models is null || !Ready() || !listings.IsCurrentInspection( catalog ) || !live() || !player.WorldPosition.IsFinite ) return null;
		if ( sharingSession is not null )
		{
			var now = Time.NowDouble;
			if ( !double.IsFinite( now ) || now < sample ) return null;
			sample = now;
		}
		var origin = player.WorldPosition;
		bool StillEligible( int index )
		{
			var (id, root, car, seat, assignment, model, seats) = candidates[index];
			if ( matchesTitle != null && !matchesTitle( car ) ) return false;
			if ( passengers.HasValue && (seats is null || !seats.Current( models )) ) return false;
			if ( ordinarySeatSearch ) return true;
			return LocatableActive( caller, models, car, out var current ) && current == model
				&& (modelId is null || current == modelId)
				&& ReferenceEquals( root, car.GameObject ) && root.Id == id && ReferenceEquals( seat, car.Seat )
				&& ReferenceEquals( assignment, bindings?.DriverAssignment( car ) ) && Shareable( car );
		}
		var winner = -1;
		var distance = float.PositiveInfinity;
		var destination = default( Vector3 );
		for ( var i = 0; i < candidates.Count; i++ )
		{
			if ( !StillEligible( i ) ) continue;
			var position = candidates[i].Root.WorldPosition;
			var range = (position - origin).Length;
			if ( !float.IsFinite( range ) || range > distance
				|| (range == distance && candidates[i].Id.CompareTo( candidates[winner].Id ) >= 0) ) continue;
			destination = position;
			distance = range;
			winner = i;
		}
		if ( !live() || !Ready() || !listings.IsCurrentInspection( catalog ) || !origin.Equals( player.WorldPosition ) ) return null;
		if ( sharingSession is null )
		{
			// StillEligible rechecks the original seat layout and occupancy for passenger searches.
			deliveryCurrent = () => live() && Ready() && listings.IsCurrentInspection( catalog ) && origin.Equals( player.WorldPosition )
				&& (winner < 0 || (StillEligible( winner ) && destination.Equals( candidates[winner].Root.WorldPosition )));
		}
		if ( winner < 0 ) return default( GarageLocation );
		if ( !StillEligible( winner ) ) return null;
		var selected = candidates[winner];
		var location = VerifiedGarageLocation( selected.Id, origin, selected.Root.WorldPosition, distance );
		if ( ordinarySeatSearch && location is { } ride )
			return ride with { PassengerSeats = (selected.Seats.Free, selected.Seats.Total) };
		return location;
	}

	private static GarageLocation? VerifiedGarageLocation( Guid id, Vector3 origin, Vector3 destination, float distance )
	{
		if ( (destination - origin).Length != distance ) return null;
		var direction = GarageDirection( origin, destination );
		return direction == "blocked" ? null : new GarageLocation( id, distance, direction );
	}

	private static string NearestGarageText( GarageLocation location, bool french, bool parked, bool filtered, bool byTitle = false )
	{
		var (id, distance, direction) = location;
		if ( id == Guid.Empty )
		{
			if ( byTitle ) return parked
				? (french ? "Aucun véhicule stationné localisable avec ce nom." : "No eligible parked vehicles with this title.")
				: (french ? "Aucun véhicule actif localisable avec ce nom." : "No eligible active vehicles with this title.");
			if ( !parked && filtered ) return french ? "Aucun véhicule actif localisable pour ce modèle." : "No eligible active vehicles for this model.";
			if ( !parked ) return french ? "Aucun véhicule actif localisable." : "No eligible active vehicles.";
			if ( filtered ) return french ? "Aucun véhicule stationné localisable pour ce modèle." : "No eligible parked vehicles for this model.";
			return french ? "Aucun véhicule stationné localisable." : "No eligible parked vehicles.";
		}
		if ( !french )
		{
			var title = parked ? "Nearest parked vehicle" : "Nearest active vehicle";
			return $"{title} · {id:N} · {distance:0} units · {direction}";
		}
		var translated = direction switch
		{
			"near" => "à proximité", "north" => "au nord", "south" => "au sud",
			"east" => "à l’est", "west" => "à l’ouest", "above" => "au-dessus", "below" => "en dessous",
			_ => null
		};
		var heading = parked ? "Véhicule stationné le plus proche" : "Véhicule actif le plus proche";
		return translated is null ? null : $"{heading} · {id:N} · {distance:0} unités · {translated}";
	}

	private string LocateGarage( Connection caller, Player player, IReadOnlyDictionary<string, string> models,
		Guid id, Func<bool> live )
	{
		if ( !parkedVehicles.TryGetValue( id, out var saved ) || saved.Account != (long)caller.SteamId
			|| !live() || !CanLocateParked( caller, models, id, saved ) ) return "blocked";

		return GarageDirection( player.WorldPosition, saved.Pose.Position );
	}

	private bool CanLocateParked( Connection caller, IReadOnlyDictionary<string, string> models, Guid id, ParkedVehicle saved )
	{
		if ( Game.ActiveScene != Scene || Current != this || saved.Account != (long)caller.SteamId
			|| !ReferenceEquals( parkedVehicles.GetValueOrDefault( id ), saved ) || !saved.Vehicle.IsValid() ) return false;
		var car = saved.Vehicle;
		var root = car.GameObject;
		return root.IsValid() && !root.IsDestroyed && !root.Enabled && !car.Active && root.Id == id
			&& Scene.Directory.FindByGuid( id ) == root && root.WorldTransform == saved.Pose
			&& OwnedVehicle( car, caller, models, out var path, out var model )
			&& saved.Path == path && saved.ModelId == model && saved.Members.SequenceEqual( root.GetAllObjects( false ) )
			&& GarageBodyReady( car, saved.Members, false );
	}

	private static string GarageDirection( Vector3 origin, Vector3 destination )
	{
		if ( !origin.IsFinite || !destination.IsFinite ) return "blocked";
		var delta = destination - origin;
		var distance = delta.Length;
		if ( !float.IsFinite( distance ) ) return "blocked";
		if ( distance <= 256f ) return "near";
		var vertical = Math.Abs( delta.z );
		if ( vertical > Math.Abs( delta.x ) && vertical > Math.Abs( delta.y ) )
			return delta.z > 0 ? "above" : "below";
		// World axes: +X north and -Y east. Prefer the north/south axis for equal displacements.
		if ( Math.Abs( delta.x ) >= Math.Abs( delta.y ) ) return delta.x > 0 ? "north" : "south";
		return delta.y < 0 ? "east" : "west";
	}

	private bool CurrentGarageInstance( FourWheelVehicle car, Guid id )
	{
		if ( id == Guid.Empty || !car.IsValid() || car.Scene != Scene ) return false;
		var root = car.GameObject;
		return root.IsValid() && !root.IsDestroyed && root.Id == id && ReferenceEquals( root.Root, root )
			&& ReferenceEquals( Scene.Directory.FindByGuid( id ), root )
			&& root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1
			&& ReferenceEquals( root.GetComponent<FourWheelVehicle>( true ), car );
	}

	private bool ListedParked( Connection caller, Guid id, ParkedVehicle saved, IReadOnlyDictionary<string, string> models )
	{
		var car = saved.Vehicle;
		return saved.Account == (long)caller.SteamId && CurrentGarageInstance( car, id ) && !car.Active && !car.GameObject.Enabled
			&& saved.Members.SequenceEqual( car.GameObject.GetAllObjects( false ) )
			&& OwnedVehicle( car, caller, models, out var path, out var model ) && saved.Path == path
			&& saved.ModelId == model && AddonMetadata.ValidId( model );
	}

	private bool ListedActive( Connection caller, FourWheelVehicle car, IReadOnlyDictionary<string, string> models, out string model ) =>
		ListedActive( caller, car, models, out model, out _ );

	private bool ListedActive( Connection caller, FourWheelVehicle car, IReadOnlyDictionary<string, string> models,
		out string model, out bool verifiedBinding )
	{
		verifiedBinding = false;
		model = null;
		if ( !car.IsValid() || !car.Active || !car.GameObject.IsValid() || !car.GameObject.Enabled ) return false;
		var id = car.GameObject.Id;
		return !parkedVehicles.ContainsKey( id ) && CurrentGarageInstance( car, id )
			&& OwnedVehicle( car, caller, models, out _, out model, out verifiedBinding ) && AddonMetadata.ValidId( model );
	}

	private string GarageRows( Connection caller, IReadOnlyDictionary<string, string> models,
		out bool more, bool prune, Guid? after = null, Guid? before = null, Guid focus = default,
		bool activeOnly = false, bool parkedOnly = false )
	{
		const int capacity = 32;
		more = false;
		var rows = new List<string>();
		var seen = new HashSet<Guid>();
		var account = (long)caller.SteamId;

		// Filter the complete owner roster before counting page boundaries.
		IEnumerable<(Guid Id, string Model, bool Parked)> Eligible()
		{
			if ( !activeOnly )
			{
				foreach ( var (id, saved) in parkedVehicles.Where( p => p.Value.Account == account ).OrderBy( p => p.Key ).ToArray() )
				{
					var car = saved.Vehicle;
					if ( !car.IsValid() || !car.GameObject.IsValid() || car.GameObject.IsDestroyed || car.GameObject.Enabled )
					{
						if ( prune && ReferenceEquals( parkedVehicles.GetValueOrDefault( id ), saved ) ) parkedVehicles.Remove( id );
						continue;
					}
					if ( ListedParked( caller, id, saved, models ) && seen.Add( id ) )
						yield return (id, saved.ModelId, true);
				}
			}
			if ( parkedOnly ) yield break;
			foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>()
				.Where( vehicle => vehicle.IsValid() && vehicle.Active && vehicle.GameObject.IsValid() )
				.OrderBy( vehicle => vehicle.GameObject.Id ) )
			{
				var id = car.GameObject.Id;
				if ( ListedActive( caller, car, models, out var model ) && seen.Add( id ) )
					yield return (id, model, false);
			}
		}

		// Only an initial mixed page filled by parked cars has no active cursor.
		var position = 0;
		var waiting = after.HasValue;
		var seeking = focus != Guid.Empty;
		string firstBatch = null;
		foreach ( var (id, model, parked) in Eligible() )
		{
			if ( waiting && after == Guid.Empty && !parked )
			{
				if ( position != capacity || activeOnly || parkedOnly ) return null;
				waiting = false;
			}
			if ( before.HasValue )
			{
				if ( id == before )
				{
					if ( rows.Count != capacity ) return null;
					more = true;
					return string.Join( "\n", rows );
				}
				if ( rows.Count == capacity ) rows.Clear();
				rows.Add( $"{id:N}:{model}:{(parked ? "parked" : "active")}" );
				continue;
			}
			if ( waiting )
			{
				position++;
				if ( id != after ) continue;
				if ( (parked && !parkedOnly) || position % capacity != 0 ) return null;
				waiting = false;
				continue;
			}
			if ( rows.Count == capacity )
			{
				if ( !seeking )
				{
					more = true;
					break;
				}
				firstBatch ??= string.Join( "\n", rows );
				rows.Clear();
			}
			if ( id == focus ) seeking = false;
			rows.Add( $"{id:N}:{model}:{(parked ? "parked" : "active")}" );
		}
		if ( seeking && firstBatch is not null ) return firstBatch;
		if ( before.HasValue || waiting || (after.HasValue && rows.Count == 0) ) return null;
		return string.Join( "\n", rows );
	}
}
