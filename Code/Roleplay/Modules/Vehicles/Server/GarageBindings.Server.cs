namespace DarkRPNext;

/// <summary>Host assignments of existing scene vehicles. Never infer an owner from a driver or network controller.</summary>
internal sealed partial class GarageBindings : GameObjectSystem<GarageBindings>, ISceneStartup
{
	private sealed partial record Assignment( long Account, string ModelId, string Path, GameObject[] Members, string StartupKey,
		Guid RootId, BaseChair DriverSeat, GameObject SeatObject );
	private readonly Dictionary<Guid, FourWheelVehicle> authored = new();
	private readonly Dictionary<Guid, (BaseChair Seat, GameObject Part, bool Active, bool Driver)[]> authoredSeats = new();
	private Dictionary<FourWheelVehicle, Assignment> assigned = new();
	private Guid[] orderedIds = Array.Empty<Guid>();
	private bool initialized;
	private bool manualChange;
	private bool bindingBusy;

	internal bool CanReadGarageRoom => initialized && !bindingBusy && pending is null;
	internal long MembershipRevision { get; private set; }

	public GarageBindings( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( initialized || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu ) return;
		initialized = true;
		foreach ( var car in Scene.GetAllComponents<FourWheelVehicle>() )
		{
			if ( !car.IsValid() || car.Scene != Scene || !car.Active ) continue;
			var root = car.GameObject;
			if ( root.Root != root || root.Id == Guid.Empty || root.GetComponentsInChildren<Ownable>( true ).Any() ) continue;
			if ( !authored.TryAdd( root.Id, car ) ) authored[root.Id] = null;
			else authoredSeats[root.Id] = root.GetComponentsInChildren<BaseChair>( true )
				.Where( seat => seat.IsValid() ).Select( seat => (seat, seat.GameObject, seat.Active, ReferenceEquals( seat, car.Seat )) ).ToArray();
		}
		orderedIds = authored.Keys.OrderBy( id => id ).ToArray();
		PrepareStartupAssignments();
	}

	partial void PrepareStartupAssignments();

	internal sealed record SeatSnapshot( bool DriverOccupied, int Free, int Total,
		Func<IReadOnlyDictionary<string, string>, bool> Current );

	private SeatSnapshot CaptureSeats( GameManager manager, long account, Guid id )
	{
		if ( !CanReadGuestTerms || !authored.TryGetValue( id, out var car ) || !car.IsValid()
			|| !assigned.TryGetValue( car, out var entry ) || entry.Account != account || entry.RootId != id
			|| !AssignmentRootCurrent( car, entry ) || !authoredSeats.TryGetValue( id, out var original ) )
			return null;

		var current = CaptureOccupiedVehicle( manager, car, entry, allowEmpty: true );
		if ( current is null ) return null;
		// Ignore chairs added after startup, including those attached to seated characters.
		IEnumerable<(BaseChair Seat, bool Occupied)> ActiveSeats()
		{
			foreach ( var seat in car.GameObject.GetComponentsInChildren<BaseChair>( true ) )
			{
				if ( !seat.IsValid() || !seat.Active || seat.Scene != Scene ) continue;
				var part = seat.GameObject;
				if ( part.IsValid() && !part.IsDestroyed && ReferenceEquals( part.Root, car.GameObject )
					&& entry.Members.Contains( part )
					&& original.Any( item => ReferenceEquals( item.Seat, seat ) && ReferenceEquals( item.Part, part ) ) )
					yield return (seat, seat.IsOccupied);
			}
		}
		var seats = ActiveSeats().ToArray();
		if ( !seats.Any( item => ReferenceEquals( item.Seat, entry.DriverSeat ) ) ) return null;
		var passengers = seats.Where( item => !ReferenceEquals( item.Seat, entry.DriverSeat ) ).ToArray();
		return new SeatSnapshot( entry.DriverSeat.IsOccupied, passengers.Count( item => !item.Occupied ), passengers.Length,
			models => CanReadGuestTerms && current( models ) && seats.SequenceEqual( ActiveSeats() ) );
	}

	internal sealed record SeatInspection( bool DriverFree, int Free, int Total, Func<bool> Current, string Text );

	internal SeatInspection InspectSeats( GameManager manager, long account, Guid id, VehicleListings listings, bool? french )
	{
		var seats = CaptureSeats( manager, account, id );
		if ( seats is null ) return null;
		var before = false;
		var models = listings.InspectGarage( out var catalog, prior => before = seats.Current( prior ) );
		bool Current() => listings.IsCurrentInspection( catalog ) && seats.Current( models );
		if ( !before || models is null || !Current() ) return null;
		return new SeatInspection( !seats.DriverOccupied, seats.Free, seats.Total, Current,
			french is bool language ? DescribeSeats( seats, language ) : null );
	}

	private static string DescribeSeats( SeatSnapshot seats, bool french ) =>
		french
			? $"Siège conducteur {(seats.DriverOccupied ? "occupé" : "libre")} · Places passagers libres {seats.Free}/{seats.Total}"
			: $"Driver seat {(seats.DriverOccupied ? "occupied" : "free")} · Passenger seats free {seats.Free}/{seats.Total}";

	internal Func<IReadOnlyDictionary<string, string>, bool> CaptureParkedCapacity( GameManager manager,
		Connection caller, Guid id, int minimum, out int capacity )
	{
		capacity = -1;
		if ( !CanReadGuestTerms || !authored.TryGetValue( id, out var car ) || !car.IsValid()
			|| !assigned.TryGetValue( car, out var entry ) || entry.Account != (long)caller.SteamId || entry.RootId != id )
			return null;
		return CaptureParkedSeats( manager, caller, car, entry, minimum, out capacity );
	}

	internal SeatInspection InspectParkedCapacity( GameManager manager, Connection caller, Guid id, VehicleListings listings )
	{
		var check = CaptureParkedCapacity( manager, caller, id, 0, out var capacity );
		if ( check is null ) return null;
		var before = false;
		var models = listings.InspectGarage( out var catalog, prior => before = check( prior ) );
		bool Current() => CanReadGuestTerms && listings.IsCurrentInspection( catalog ) && check( models );
		if ( !before || models is null || !Current() ) return null;
		// Only design capacity is known while the root is inactive.
		return new SeatInspection( false, -1, capacity, Current, null );
	}

	private bool CurrentAuthoredChairs( GameObject root, (BaseChair Seat, GameObject Part, bool Active, bool Driver)[] original )
	{
		// Match every startup chair once, including inactive ones. Parking changes activity, not design.
		var matched = new bool[original.Length];
		var remaining = original.Length;
		foreach ( var chair in root.GetComponentsInChildren<BaseChair>( true ) )
		{
			var index = Array.FindIndex( original, item => ReferenceEquals( item.Seat, chair ) );
			if ( index < 0 || matched[index] || !chair.IsValid() || chair.Scene != Scene ) return false;
			var part = original[index].Part;
			if ( !part.IsValid() || part.IsDestroyed || !ReferenceEquals( part.Root, root )
				|| !ReferenceEquals( chair.GameObject, part ) ) return false;
			matched[index] = true;
			remaining--;
		}
		return remaining == 0;
	}

	private Func<IReadOnlyDictionary<string, string>, bool> CaptureParkedSeats( GameManager manager, Connection caller,
		FourWheelVehicle car, Assignment entry, int passengers, out int capacity )
	{
		capacity = -1;
		var id = entry.RootId;
		if ( !AssignmentRootCurrent( car, entry ) || !manager.IsGarageParked( Scene, id, car )
			|| !authoredSeats.TryGetValue( id, out var original ) ) return null;
		// Parking deactivates the whole root. Use the startup layout, never live free-seat counts.
		var layout = original.Where( item => item.Active ).ToArray();
		capacity = layout.Count( item => !item.Driver );
		if ( !layout.Any( item => item.Driver && ReferenceEquals( item.Seat, entry.DriverSeat )
				&& ReferenceEquals( item.Part, entry.SeatObject ) )
			|| capacity < passengers ) return null;
		var current = manager.CaptureIssuedVehicle( caller, car, id, entry.ModelId );
		return models =>
		{
			if ( !ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) || !AssignmentRootCurrent( car, entry )
				|| !ReferenceEquals( car.Seat, entry.DriverSeat ) || !current( models ) ) return false;
			return ReferenceEquals( authoredSeats.GetValueOrDefault( id ), original )
				&& CurrentAuthoredChairs( car.GameObject, original );
		};
	}

	internal Func<IReadOnlyDictionary<string, string>, bool> CaptureActiveSeatMatch( GameManager manager,
		FourWheelVehicle car, long account, int passengers, string modelId = null ) =>
		CaptureActiveSeatSnapshot( manager, car, account, passengers, modelId )?.Current;

	internal SeatSnapshot CaptureActiveSeatSnapshot( GameManager manager,
		FourWheelVehicle car, long account, int passengers, string modelId )
	{
		if ( passengers is < 1 or > 8 || !car.IsValid() || !assigned.TryGetValue( car, out var entry ) || entry.Account != account
			|| (modelId is not null && entry.ModelId != modelId)
			|| !manager.CanChangeGarageBinding( Scene, entry.RootId ) || !ReferenceEquals( authored.GetValueOrDefault( entry.RootId ), car ) )
			return null;
		// Current rechecks this exact assignment, its approved model and the original occupancy on every call.
		var seats = CaptureSeats( manager, account, entry.RootId );
		return seats is { DriverOccupied: false } && seats.Free >= passengers ? seats : null;
	}

	internal List<Guid> FindSeatMatches( GameManager manager, Connection caller, int passengers, VehicleListings listings, bool parked,
		Action<Func<IEnumerable<Guid>, bool>> captureDeliveryCheck = null )
	{
		if ( !CanReadGuestTerms || passengers is < 1 or > 8 ) return null;
		var account = (long)caller.SteamId;
		var candidates = new List<(Guid Id, Func<IReadOnlyDictionary<string, string>, bool> Current)>();
		// Pin all eligible rows across one catalog inspection, then drop any that changed.
		var models = listings.InspectGarage( out var catalog, prior =>
		{
			foreach ( var (car, entry) in assigned )
			{
				if ( entry.Account != account ) continue;
				var check = parked ? CaptureParkedSeats( manager, caller, car, entry, passengers, out _ )
					: CaptureActiveSeatMatch( manager, car, account, passengers );
				if ( check is not null && check( prior ) ) candidates.Add( (entry.RootId, check) );
			}
		} );
		if ( models is null || !CanReadGuestTerms || !listings.IsCurrentInspection( catalog ) ) return null;
		var ids = candidates.Where( seats => seats.Current( models ) ).Select( seats => seats.Id ).ToList();
		if ( captureDeliveryCheck != null )
		{
			var checks = candidates.ToDictionary( row => row.Id, row => row.Current );
			bool Current() => CanReadGuestTerms && listings.IsCurrentInspection( catalog );
			captureDeliveryCheck( prefix => Current() && prefix.All( id => checks[id]( models ) ) && Current() );
		}
		return CanReadGuestTerms && listings.IsCurrentInspection( catalog ) ? ids : null;
	}

	[ConCmd( "rp_garage_bind", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Assign one existing scene vehicle for this scene only: rp_garage_bind <SteamID64> <root GUID without dashes> <approved model ID>." )]
	public static void Bind( Connection caller, string account, string id, string modelId ) =>
		RunBinding( caller, account, id, modelId, commit: true );

	[ConCmd( "rp_garage_check_bind", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Check only. Use rp_garage_check_bind <SteamID64> <lowercase root GUID without dashes> <approved model ID>." )]
	public static void CheckBind( Connection caller, string account, string id, string modelId ) =>
		RunBinding( caller, account, id, modelId, commit: false );

	private const string BindingUnavailable = "Garage binding unavailable. Check the unassigned scene vehicle and current settings.";
	private const string UnapprovedModel = "Vehicle model unapproved. Check the exact model ID, unique path and positive price approval.";
	private const string CapacityReached = "Vehicle capacity reached. Free a slot on the receiving account.";

	private static void RunBinding( Connection caller, string account, string id, string modelId, bool commit )
	{
		var registry = IdleHost( caller );
		if ( registry is null ) return;
		string issue;
		var allowance = "";
		registry.bindingBusy = true;
		try
		{
			if ( !TryIdentity( account, id, out var owner, out var key ) )
				issue = "Specify the account and exact lowercase vehicle GUID without dashes.";
			else
			{
				var received = commit ? GameManager.Current?.PrepareGarageAssignmentNotice( owner, received: true ) : null;
				issue = registry.BindingIssue( caller, owner, key, modelId, out var candidate );
				if ( !commit && issue is null )
					allowance = ActiveAllowance( candidate.Car, owner, candidate.Slots );
				if ( commit && issue is null )
				{
					if ( registry.assigned.TryAdd( candidate.Car, candidate.Entry ) )
					{
						registry.MembershipRevision++;
						registry.manualChange = true;
						received?.Invoke();
					}
					else issue = BindingUnavailable;
				}
			}
		}
		catch ( Exception ) { issue = BindingUnavailable; }
		finally { registry.bindingBusy = false; }

		if ( !HostConsole( caller ) || Get( Game.ActiveScene ) != registry ) return;
		if ( issue is not null ) Log.Warning( issue );
		else Log.Info( commit ? "Garage vehicle assigned for this scene."
			: "Garage binding check passed. No changes made. Use rp_garage_bind to recheck and assign." + allowance );
	}

	[ConCmd( "rp_garage_unbind", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Release an active, empty scene vehicle: rp_garage_unbind <original SteamID64> <root GUID without dashes>." )]
	public static void Unbind( Connection caller, string account, string id ) =>
		RunRelease( caller, account, id, commit: true );

	[ConCmd( "rp_garage_check_unbind", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Check only. Use rp_garage_check_unbind <original SteamID64> <lowercase root GUID without dashes>." )]
	public static void CheckUnbind( Connection caller, string account, string id ) =>
		RunRelease( caller, account, id, commit: false );

	private const string ReleaseUnavailable = "Garage release unavailable. Check the original binding and current scene vehicle.";

	private static void RunRelease( Connection caller, string account, string id, bool commit )
	{
		var registry = IdleHost( caller );
		if ( registry is null ) return;
		string issue;
		var impact = "";
		registry.bindingBusy = true;
		try
		{
			issue = TryIdentity( account, id, out var owner, out var key )
				? registry.Release( caller, owner, key, commit, out impact )
				: "Specify the original account and exact lowercase vehicle GUID without dashes.";
		}
		catch ( Exception ) { issue = ReleaseUnavailable; }
		finally { registry.bindingBusy = false; }

		if ( !HostConsole( caller ) || Get( Game.ActiveScene ) != registry ) return;
		if ( issue is not null ) Log.Warning( issue );
		else Log.Info( commit ? "Garage assignment released for this scene."
			: "Garage release check passed. No changes made. Use rp_garage_unbind to recheck and release." + impact );
	}

	[ConCmd( "rp_garage_reassign", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Transfer one empty, active manual binding for this scene only. Use rp_garage_reassign <original SteamID64> <new SteamID64> <lowercase root GUID without dashes>." )]
	public static void Reassign( Connection caller, string originalAccount, string newAccount, string exactRootId ) =>
		RunReassignment( caller, originalAccount, newAccount, exactRootId, commit: true );

	[ConCmd( "rp_garage_check_reassign", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Check only. Use rp_garage_check_reassign <original SteamID64> <new SteamID64> <lowercase root GUID without dashes>." )]
	public static void CheckReassign( Connection caller, string originalAccount, string newAccount, string exactRootId ) =>
		RunReassignment( caller, originalAccount, newAccount, exactRootId, commit: false );

	private const string ReassignmentUnavailable = "Garage reassignment unavailable. Check the original account, vehicle, scene and model approval.";

	private static void RunReassignment( Connection caller, string originalAccount, string newAccount, string exactRootId, bool commit )
	{
		var registry = IdleHost( caller );
		if ( registry is null ) return;
		string issue;
		var impact = "";
		registry.bindingBusy = true;
		try
		{
			if ( !TryIdentity( originalAccount, exactRootId, out var original, out var id )
				|| !TryGuestAccount( newAccount, original, out var recipient ) )
				issue = "Specify two distinct accounts and the exact lowercase vehicle GUID without dashes.";
			else
			{
				var manager = GameManager.Current;
				var released = commit ? manager?.PrepareGarageAssignmentNotice( original, received: false ) : null;
				var received = commit ? manager?.PrepareGarageAssignmentNotice( recipient, received: true ) : null;
				issue = registry.ReassignmentIssue( caller, original, recipient, id, out var candidate );
				if ( !commit && issue is null )
					impact = registry.GuestRemovalImpact( GameManager.Current, candidate.Car, candidate.Entry )
						+ ActiveAllowance( candidate.Car, recipient, candidate.Slots );
				if ( commit && issue is null )
				{
					if ( !registry.ReplaceAssignment( candidate.Car, candidate.Entry, candidate.Pass, recipient ) )
						issue = ReassignmentUnavailable;
					else
					{
						received?.Invoke();
						released?.Invoke();
					}
				}
			}
		}
		catch ( Exception ) { issue = ReassignmentUnavailable; }
		finally { registry.bindingBusy = false; }

		if ( !HostConsole( caller ) || Get( Game.ActiveScene ) != registry ) return;
		if ( issue is not null ) Log.Warning( issue );
		else Log.Info( commit ? "Garage vehicle reassigned for this scene."
			: "Garage reassignment check passed. No changes made. Use rp_garage_reassign to recheck and transfer." + impact );
	}

	private string GuestRemovalImpact( GameManager manager, FourWheelVehicle car, Assignment entry )
	{
		var now = Time.NowDouble;
		var pass = entry.PeekGuestAt( now ) is { } current && CurrentAssignmentPass( manager, car, entry, current, now );
		var locked = entry.Lock is { } held && CurrentAssignmentLock( car, entry, held.Owner, manager.GarageSession( held.Owner ) );
		return (pass, locked) switch
		{
			(true, true) => " Would revoke the current guest pass and clear the guest lock.",
			(true, false) => " Would revoke the current guest pass.",
			(false, true) => " Would clear the guest lock.",
			_ => ""
		};
	}

	private string ReassignmentIssue( Connection caller, long original, long recipient, Guid id,
		out (FourWheelVehicle Car, Assignment Entry, GuestPass Pass, int Slots) candidate )
	{
		candidate = default;
		if ( !authored.TryGetValue( id, out var car ) || !car.IsValid() || !assigned.TryGetValue( car, out var entry )
			|| entry.Account != original || entry.RootId != id || !AddonMetadata.ValidId( entry.ModelId )
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Vehicles" ) ) return ReassignmentUnavailable;

		var manager = GameManager.Current;
		var listings = VehicleListings.Get( Scene );
		var ledger = PropProtection.Get( Scene );
		var root = car.GameObject;
		bool CurrentAuthority() => HostConsole( caller ) && initialized && bindingBusy && Game.ActiveScene == Scene
			&& ReferenceEquals( Get( Scene ), this ) && ReferenceEquals( GameManager.Current, manager )
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( listings, VehicleListings.Get( Scene ) )
			&& ReferenceEquals( ledger, PropProtection.Get( Scene ) ) && ReferenceEquals( authored.GetValueOrDefault( id ), car )
			&& ReferenceEquals( assigned.GetValueOrDefault( car ), entry );
		bool CurrentBinding() => CurrentAuthority() && Available( car, id )
			&& ReferenceEquals( root, car.GameObject ) && ReferenceEquals( Scene.Directory.FindByGuid( id ), root )
			&& ReferenceEquals( root.GetComponent<FourWheelVehicle>( true ), car )
			&& root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1
			&& ReferenceEquals( car.Seat, entry.DriverSeat ) && car.Seat.Active && car.Seat.Scene == Scene
			&& ReferenceEquals( car.Seat.GameObject, entry.SeatObject ) && entry.Members.SequenceEqual( root.GetAllObjects( false ) );

		if ( manager is null || listings is null || ledger is null || !CurrentAuthority()
			|| !root.IsValid() || root.IsDestroyed || !ReferenceEquals( Scene.Directory.FindByGuid( id ), root ) )
			return ReassignmentUnavailable;
		if ( entry.StartupKey is not null ) return "Startup assignment. Choose a manually bound vehicle.";
		if ( manager.IsGarageParked( Scene, id, car ) ) return "Vehicle parked. Retrieve it before reassignment.";
		if ( Occupied( root ) || (car.Seat.IsValid() && car.Seat.IsOccupied) )
			return "Vehicle occupied. Wait for all occupants to leave.";
		if ( !CurrentBinding() ) return ReassignmentUnavailable;

		// Pin the pass before discovery. A new grant must never receive the old pass's notice.
		var priorPass = entry.PeekGuestAt( Time.NowDouble );
		var models = listings.InspectGarage( out var catalog );
		if ( models is null || !CurrentBinding() ) return ReassignmentUnavailable;
		var limit = LimitsSystem.MaxVehicles;
		var room = HasManualRoom( manager, recipient, limit, out var slots );
		if ( !CurrentBinding() || ApprovedModel( car, models, out var path ) != entry.ModelId || path != entry.Path
			|| !listings.IsCurrentInspection( catalog ) || LimitsSystem.MaxVehicles != limit || !CurrentAuthority() )
			return ReassignmentUnavailable;
		if ( !room ) return CapacityReached;

		candidate = (car, entry, priorPass, slots);
		return null;
	}

	private bool ReplaceAssignment( FourWheelVehicle car, Assignment entry, GuestPass priorPass, long? recipient )
	{
		if ( !bindingBusy || !ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) ) return false;
		var reviews = guestReviews.Where( pair => ReferenceEquals( pair.Value.Entry, entry ) ).Select( pair => pair.Key ).ToArray();
		var manager = GameManager.Current;
		// A guest becoming the new owner receives just the assignment notice.
		var notify = priorPass is not null && priorPass.Account != recipient && manager is not null
			&& CurrentAssignmentPass( manager, car, entry, priorPass, Time.NowDouble );

		// Construct a fresh assignment. A record copy would carry the old guest and lock.
		if ( recipient is long account )
			assigned[car] = new( account, entry.ModelId, entry.Path, entry.Members, null, entry.RootId, entry.DriverSeat, entry.SeatObject );
		else if ( !assigned.Remove( car ) ) return false;
		MembershipRevision++;
		foreach ( var key in reviews ) guestReviews.Remove( key );
		manualChange = true;
		if ( notify )
		{
			try { manager.NotifyGarageGuestRevoked( priorPass.Guest, priorPass.GuestSession ); }
			catch ( Exception ) { Log.Warning( "Garage revocation notice unavailable." ); }
		}
		return true;
	}

	private static GarageBindings IdleHost( Connection caller )
	{
		if ( !HostConsole( caller ) ) return null;
		var registry = Get( Game.ActiveScene );
		return registry is not null && registry.initialized && !registry.bindingBusy ? registry : null;
	}

	private static bool HostConsole( Connection caller ) => Application.IsDedicatedServer && Networking.IsHost
		&& caller?.IsHost == true && !Game.IsOnMenu && Game.ActiveScene.IsValid()
		&& !Game.ActiveScene.IsDestroyed && !Game.ActiveScene.IsEditor;

	private static bool TryIdentity( string account, string id, out long owner, out Guid key )
	{
		owner = 0;
		key = Guid.Empty;
		return account?.Length == 17 && long.TryParse( account, out owner ) && owner > 0 && owner.ToString() == account
			&& TryVehicleId( id, out key );
	}

	private static bool TryVehicleId( string id, out Guid key )
	{
		key = Guid.Empty;
		return id?.Length == 32 && Guid.TryParseExact( id, "N", out key ) && key != Guid.Empty && key.ToString( "N" ) == id;
	}

	private string Release( Connection caller, long account, Guid id, bool commit, out string impact )
	{
		impact = "";
		if ( !authored.TryGetValue( id, out var car ) || !car.IsValid()
			|| !assigned.TryGetValue( car, out var entry ) || entry.Account != account || entry.RootId != id
			|| !AssignmentRootCurrent( car, entry ) || GameManager.Current is not { } manager ) return ReleaseUnavailable;
		var priorPass = commit ? entry.PeekGuestAt( Time.NowDouble ) : null;
		var released = commit ? manager.PrepareGarageAssignmentNotice( account, received: false ) : null;
		if ( manager.IsGarageParked( Scene, id, car ) ) return "Vehicle parked. Retrieve it before release.";
		if ( Occupied( car.GameObject ) || (car.Seat.IsValid() && car.Seat.IsOccupied) )
			return "Vehicle occupied. Wait for all occupants to leave.";
		if ( !Available( car, id ) || !entry.Members.SequenceEqual( car.GameObject.GetAllObjects( false ) )
			|| !HostConsole( caller ) || !ReferenceEquals( GameManager.Current, manager )
			|| !ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) ) return ReleaseUnavailable;
		if ( !commit )
		{
			impact = GuestRemovalImpact( manager, car, entry );
			return null;
		}

		// Only the explicit assignment is removed. Rebinding must pass the full current approval checks.
		if ( !ReplaceAssignment( car, entry, priorPass, recipient: null ) ) return ReleaseUnavailable;
		released?.Invoke();
		return null;
	}

	private bool Available( FourWheelVehicle car, Guid id ) =>
		Game.ActiveScene == Scene && Get( Scene ) == this && GameManager.Current?.CanChangeGarageBinding( Scene, id ) == true
		&& car.IsValid() && car.Active && car.Scene == Scene && car.GameObject.IsValid() && car.GameObject.Id == id
		&& Scene.Directory.FindByGuid( id ) == car.GameObject && car.GameObject.Enabled && Unowned( car.GameObject )
		&& car.Seat.IsValid() && car.Seat.GameObject.Root == car.GameObject && !car.Seat.IsOccupied
		&& PropProtection.Get( Scene ) is { } ledger && ledger.AutomationOwner( car.GameObject ) is null;

	[ConCmd( "rp_garage_inspect", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Inspect one scene vehicle, guest lock and pass. Use rp_garage_inspect <lowercase root GUID without dashes>." )]
	public static void Inspect( Connection caller, string vehicleId )
	{
		if ( !HostConsole( caller ) ) return;
		var registry = Get( Game.ActiveScene );
		string row = null;
		try
		{
			if ( TryVehicleId( vehicleId, out var id ) ) row = registry?.DescribeVehicle( id );
		}
		catch ( Exception ) { row = null; }
		if ( HostConsole( caller ) && ReferenceEquals( Get( Game.ActiveScene ), registry ) )
			Log.Info( row ?? "Garage vehicle unavailable." );
	}

	private string DescribeVehicle( Guid id )
	{
		if ( !CanReadGarageRoom || disposingGarage || GameManager.Current is not { } manager
			|| !authored.TryGetValue( id, out var car ) || !car.IsValid() || !car.GameObject.IsValid() ) return null;
		var root = car.GameObject;
		var entry = assigned.GetValueOrDefault( car );
		var held = entry?.Lock;
		var parked = manager.IsGarageParked( Scene, id, car );
		bool Current() => CanReadGarageRoom && !disposingGarage && Scene == Game.ActiveScene
			&& ReferenceEquals( manager, GameManager.Current ) && ReferenceEquals( Get( Scene ), this )
			&& ReferenceEquals( authored.GetValueOrDefault( id ), car ) && car.IsValid() && car.Scene == Scene
			&& ReferenceEquals( car.GameObject, root ) && root.IsValid() && !root.IsDestroyed
			&& !Scene.GetAllComponents<FourWheelVehicle>().Any( other => !ReferenceEquals( other, car )
				&& other.IsValid() && other.GameObject.IsValid() && other.GameObject.Id == id )
			&& ReferenceEquals( assigned.GetValueOrDefault( car ), entry ) && ReferenceEquals( entry?.Lock, held )
			&& (parked ? entry is not null && manager.IsGarageParked( Scene, id, car )
				: car.Active && root.Enabled && manager.CanChangeGarageBinding( Scene, id ))
			&& (entry is null ? CurrentUnassignedRoot( id )
				: entry.RootId == id && AssignmentRootCurrent( car, entry )
					&& root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1
					&& ReferenceEquals( car.Seat, entry.DriverSeat ) && car.Seat.IsValid() && car.Seat.Scene == Scene
					&& ReferenceEquals( car.Seat.GameObject, entry.SeatObject ) && entry.SeatObject.IsValid()
					&& !entry.SeatObject.IsDestroyed && ReferenceEquals( entry.SeatObject.Root, root ));
		if ( !Current() ) return null;

		var settings = RpConfig.Current;
		var listings = VehicleListings.Get( Scene );
		var prior = entry?.PeekGuestAt( Time.NowDouble );
		var seats = entry is not null && !parked ? CaptureSeats( manager, entry.Account, id ) : null;
		IReadOnlyList<VehicleModel> catalog = null;
		var models = settings?.Enabled( "Vehicles" ) == true ? listings?.InspectGarage( out catalog ) : null;
		if ( !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( listings, VehicleListings.Get( Scene ) )
			|| (models is not null && !listings.IsCurrentInspection( catalog )) || !Current() ) return null;

		var model = ApprovedModel( car, models, out var path );
		if ( entry is null ) return $"{id:N} | {model ?? "-"} | unassigned";
		var approved = model == entry.ModelId && path == entry.Path;
		var state = parked ? (approved ? "parked" : "parked unavailable") : "active";
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return null;
		var pass = entry.PeekGuestAt( now );
		if ( !ReferenceEquals( pass, prior?.ActiveAt( now ) == true ? prior : null ) ) return null;
		var locked = held is not null && HasGuestLock( car, held.Owner, manager.GarageSession( held.Owner ) );
		var access = entry.DriverSeat is not GarageDriverSeat driver ? "native seat"
			: driver.OwnerOnly ? "owner-only seat" : locked ? "guest access locked" : "guest access unlocked";
		var grant = pass is null || !SameLivePass( manager, car, entry, pass, now ) ? "no current grant"
			: pass.Window is { } window ? $"{(int)Math.Ceiling( window.End - now )} s left · timed pass" : "session pass";
		var layout = approved && seats is not null && seats.Current( models )
			? DescribeSeats( seats, french: false ) : "Seat counts unavailable";
		return $"{id:N} | {(approved ? model : "-")} | {state} · {access} · {grant} · {layout}";
	}

	[ConCmd( "rp_garage_list", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List startup garage vehicles and parked approval problems. Use rp_garage_list 1." )]
	public static void ListAssignments( Connection caller, int page = 1 ) =>
		ShowAssignments( caller, page, AssignmentView.All );

	[ConCmd( "rp_garage_list_owner", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List current garage assignments for one owner. Use rp_garage_list_owner <SteamID64> [page]." )]
	public static void ListOwnerAssignments( Connection caller, string account, int page = 1 ) =>
		ShowOwnerAssignments( caller, account, page, AssignmentView.Owner );

	[ConCmd( "rp_garage_list_owner_parked", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List one owner's parked assignments and approval problems. Use rp_garage_list_owner_parked <SteamID64> [page]." )]
	public static void ListOwnerParked( Connection caller, string account, int page = 1 ) =>
		ShowOwnerAssignments( caller, account, page, AssignmentView.OwnerParked );

	[ConCmd( "rp_garage_list_owner_shared", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List one owner's live driver passes and active/parked totals. Use rp_garage_list_owner_shared <SteamID64> [page]." )]
	public static void ListOwnerShared( Connection caller, string account, int page = 1 ) =>
		ShowOwnerAssignments( caller, account, page, AssignmentView.OwnerShared );

	[ConCmd( "rp_garage_list_owner_model", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List one owner's assignments for an approved model. Use rp_garage_list_owner_model <SteamID64> <modelId> [page]." )]
	public static void ListOwnerModelAssignments( Connection caller, string account, string modelId, int page = 1 ) =>
		ShowOwnerAssignments( caller, account, page, AssignmentView.OwnerModel, modelId );

	private static void ShowOwnerAssignments( Connection caller, string account, int page, AssignmentView view, string modelId = null )
	{
		if ( !HostConsole( caller ) ) return;
		if ( !TryGuestAccount( account, 0, out var owner ) )
		{
			Log.Warning( "Specify one exact individual SteamID64." );
			return;
		}
		ShowAssignments( caller, page, view, owner, modelId );
	}

	[ConCmd( "rp_garage_list_unassigned", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List unassigned scene vehicles. Use rp_garage_list_unassigned [page], then rp_garage_check_bind to check eligibility." )]
	public static void ListUnassigned( Connection caller, int page = 1 ) =>
		ShowAssignments( caller, page, AssignmentView.Unassigned );

	[ConCmd( "rp_garage_list_parked", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List parked garage assignments and approval problems. Use rp_garage_list_parked [page]." )]
	public static void ListParked( Connection caller, int page = 1 ) =>
		ShowAssignments( caller, page, AssignmentView.Parked );

	[ConCmd( "rp_garage_list_shared", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List live driver passes with timed and session totals for active and parked vehicles. Use rp_garage_list_shared [page]." )]
	public static void ListShared( Connection caller, int page = 1 ) =>
		ShowAssignments( caller, page, AssignmentView.Shared );

	public static void ListLocked( Connection caller, int page ) => ListLocked( caller, page, null );

	[ConCmd( "rp_garage_list_locked", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Inspect guest locks on active and parked vehicles. Use rp_garage_list_locked [page] [owner SteamID64]." )]
	public static void ListLocked( Connection caller, int page = 1, string account = null )
	{
		if ( account is null ) ShowAssignments( caller, page, AssignmentView.Locked );
		else ShowOwnerAssignments( caller, account, page, AssignmentView.OwnerLocked );
	}

	[ConCmd( "rp_garage_list_model", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "List assignments for one approved model. Use rp_garage_list_model <modelId> [page]." )]
	public static void ListModelAssignments( Connection caller, string modelId, int page = 1 ) =>
		ShowAssignments( caller, page, AssignmentView.Model, modelId: modelId );

	private enum AssignmentView { All, Owner, Unassigned, Parked, Shared, Model, OwnerModel, OwnerParked, OwnerShared, Locked, OwnerLocked }

	private static bool FiltersModel( AssignmentView view ) => view is AssignmentView.Model or AssignmentView.OwnerModel;

	private static void ShowAssignments( Connection caller, int page, AssignmentView view, long owner = 0, string modelId = null )
	{
		if ( !HostConsole( caller ) ) return;
		if ( FiltersModel( view ) && !AddonMetadata.ValidId( modelId ) )
		{
			Log.Warning( "Specify one exact vehicle model ID in pack.item form." );
			return;
		}
		var registry = Get( Game.ActiveScene );
		var report = registry?.DescribePage( page, view, owner, modelId );
		if ( !HostConsole( caller ) || Get( Game.ActiveScene ) != registry ) return;
		Log.Info( report ?? "Garage registry unavailable." );
	}

	private bool CurrentUnassignedRoot( Guid id )
	{
		if ( !authored.TryGetValue( id, out var car ) || !car.IsValid() || car.Scene != Scene
			|| assigned.ContainsKey( car ) ) return false;
		var root = car.GameObject;
		return root.IsValid() && !root.IsDestroyed && root.Id == id && ReferenceEquals( root.Root, root )
			&& ReferenceEquals( Scene.Directory.FindByGuid( id ), root )
			&& ReferenceEquals( root.GetComponent<FourWheelVehicle>( true ), car )
			&& root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1;
	}

	private string DescribePage( int page, AssignmentView view, long owner, string modelId )
	{
		const int size = 8;
		if ( !initialized ) return null;
		var byOwner = view is AssignmentView.Owner or AssignmentView.OwnerModel or AssignmentView.OwnerParked
			or AssignmentView.OwnerShared or AssignmentView.OwnerLocked;
		var sharedReview = view is AssignmentView.Shared or AssignmentView.OwnerShared;
		var lockedReview = view is AssignmentView.Locked or AssignmentView.OwnerLocked;
		var parkedReview = view is AssignmentView.Parked or AssignmentView.OwnerParked;
		var byModel = FiltersModel( view );
		var command = view switch
		{
			AssignmentView.Owner => "rp_garage_list_owner <SteamID64>",
			AssignmentView.Model => $"rp_garage_list_model {modelId}",
			AssignmentView.OwnerModel => $"rp_garage_list_owner_model <SteamID64> {modelId}",
			AssignmentView.Unassigned => "rp_garage_list_unassigned",
			AssignmentView.Parked => "rp_garage_list_parked",
			AssignmentView.OwnerParked => "rp_garage_list_owner_parked <SteamID64>",
			AssignmentView.Shared => "rp_garage_list_shared",
			AssignmentView.Locked => "rp_garage_list_locked",
			AssignmentView.OwnerLocked => "rp_garage_list_locked <page> <SteamID64>",
			AssignmentView.OwnerShared => "rp_garage_list_owner_shared <SteamID64>",
			_ => "rp_garage_list"
		};
		var manager = GameManager.Current;
		if ( view != AssignmentView.All )
		{
			if ( pending is not null ) return "Garage startup assignments pending. Check again after startup.";
			if ( bindingBusy || manager is null ) return null;
		}
		var sampledAt = sharedReview ? Time.NowDouble : 0d;
		IReadOnlyDictionary<string, string> approvedModels = null;
		bool MatchesView( Guid id )
		{
			if ( view == AssignmentView.Unassigned ) return CurrentUnassignedRoot( id );
			var car = authored[id];
			if ( !car.IsValid() || !assigned.TryGetValue( car, out var entry ) || entry.RootId != id ) return false;
			if ( byOwner && entry.Account != owner ) return false;
			if ( sharedReview )
				return entry.PeekGuestAt( sampledAt ) is { } pass && SameLivePass( manager, car, entry, pass, sampledAt );
			if ( !AssignmentRootCurrent( car, entry ) ) return false;
			if ( lockedReview )
				return entry.Lock is { } held && HasGuestLock( car, held.Owner, manager.GarageSession( held.Owner ) )
					&& entry.DriverSeat is GarageDriverSeat { OwnerOnly: false }
					&& (manager.IsGarageParked( Scene, id, car ) || (car.Active && manager.CanChangeGarageBinding( Scene, id )));
			if ( byModel )
				return entry.ModelId == modelId && ApprovedModel( car, approvedModels, out var path ) == modelId && path == entry.Path;
			return !parkedReview || manager.IsGarageParked( Scene, id, car );
		}
		var settings = RpConfig.Current;
		var listings = VehicleListings.Get( Scene );
		IReadOnlyList<VehicleModel> catalog = null;
		var enabled = settings?.Enabled( "Vehicles" ) == true;
		Guid[] ids = null;
		bool CurrentView() => CanReadGarageRoom && ReferenceEquals( manager, GameManager.Current )
			&& ids is not null && ids.SequenceEqual( orderedIds.Where( MatchesView ) );
		if ( byModel )
		{
			if ( !enabled || listings is null ) return "Garage model approvals unavailable.";
			approvedModels = listings.InspectGarage( out catalog, prior =>
			{
				approvedModels = prior;
				ids = orderedIds.Where( MatchesView ).ToArray();
			} );
			if ( approvedModels is null || !ReferenceEquals( settings, RpConfig.Current )
				|| listings != VehicleListings.Get( Scene ) || !CurrentView() ) return "Garage model approvals unavailable.";
			if ( !approvedModels.Values.Contains( modelId ) ) return "Model is not approved for garage assignments.";
		}
		else ids = view == AssignmentView.All ? orderedIds : orderedIds.Where( MatchesView ).ToArray();
		var pages = Math.Max( 1, (ids.Length - 1) / size + 1 );
		if ( page < 1 || page > pages ) return $"Use {command} with a page from 1 to {pages}.";
		if ( ids.Length == 0 ) return view switch
		{
			AssignmentView.Unassigned => "No unassigned garage vehicles in this scene.",
			AssignmentView.Owner => "No current garage assignments for this owner.",
			AssignmentView.Model => "No current garage assignments for this model.",
			AssignmentView.OwnerModel => "No current garage assignments for this owner and model.",
			AssignmentView.Parked => "No parked garage assignments in this scene.",
			AssignmentView.OwnerParked => "No parked garage assignments for this owner.",
			AssignmentView.Shared => "No garage assignments with live driver passes in this scene.",
			AssignmentView.Locked => "No current owner guest locks in this scene.",
			AssignmentView.OwnerLocked => "No current guest locks for this owner.",
			AssignmentView.OwnerShared => "No garage assignments with live driver passes for this owner.",
			_ => "No startup garage vehicles in this scene."
		};

		// A release and relock can preserve the root ID but replace the owner's decision.
		var locks = lockedReview ? ids.Select( id =>
		{
			var entry = assigned[authored[id]];
			return (Id: id, Entry: entry, Held: entry.Lock);
		} ).ToArray() : null;
		var models = approvedModels ?? (enabled ? listings?.InspectGarage( out catalog ) : null);
		if ( !ReferenceEquals( settings, RpConfig.Current ) || listings != VehicleListings.Get( Scene ) ) return null;
		// Recheck the whole filtered page boundary after discovery, without retiring expired passes.
		if ( sharedReview || lockedReview ) sampledAt = Time.NowDouble;
		if ( view != AssignmentView.All && !byModel && !CurrentView() ) return null;
		if ( lockedReview && (!double.IsFinite( sampledAt ) || locks.Any( row =>
			!ReferenceEquals( assigned[authored[row.Id]], row.Entry ) || !ReferenceEquals( row.Entry.Lock, row.Held ) )) ) return null;
		var restore = false;
		var heading = sharedReview || lockedReview ? "status (inspection only, release and reassignment unchecked)"
			: "status (account limits checked at bind)";
		if ( sharedReview )
		{
			// Use the validated membership and the same post-discovery instant as the visible rows.
			int activeTimed = 0, activeSession = 0, parkedTimed = 0, parkedSession = 0, inactive = 0;
			foreach ( var id in ids )
			{
				var car = authored[id];
				if ( assigned[car].PeekGuestAt( sampledAt ) is not { } pass ) return null;
				if ( manager.IsGarageParked( Scene, id, car ) )
				{
					if ( pass.Window.HasValue ) parkedTimed++;
					else parkedSession++;
				}
				else if ( car.Active )
				{
					if ( pass.Window.HasValue ) activeTimed++;
					else activeSession++;
				}
				else inactive++;
			}
			heading += $" · All pages · Active {activeTimed} timed, {activeSession} session · Parked {parkedTimed} timed, {parkedSession} session";
			if ( inactive > 0 ) heading += $" · Inactive {inactive}";
		}
		var lines = new List<string> { $"Garage {page}/{pages} · GUID | approved model | {heading}" };
		if ( view == AssignmentView.Owner && ids.Length > 1 )
		{
			// Stored vehicles still occupy a parking slot when approval is withdrawn.
			int active = 0, parkedCount = 0, inactive = 0, unavailableActive = 0, unavailableParked = 0;
			foreach ( var id in ids )
			{
				var car = authored[id];
				var entry = assigned[car];
				var stored = manager.IsGarageParked( Scene, id, car );
				if ( !stored && !car.Active )
				{
					inactive++;
					continue;
				}
				var approved = ApprovedModel( car, models, out var path ) == entry.ModelId && path == entry.Path;
				if ( stored )
				{
					parkedCount++;
					if ( !approved ) unavailableParked++;
				}
				else
				{
					active++;
					if ( !approved ) unavailableActive++;
				}
			}
			string ApprovalNote( int count ) => count == 0 ? "" : $" ({count} unavailable)";
			lines.Add( $"All pages · Active {active}{ApprovalNote( unavailableActive )} · Parked {parkedCount}{ApprovalNote( unavailableParked )} · Inactive {inactive}" );
		}
		// Count each parked root once with the same approval check used for visible rows.
		int unavailable = 0, firstAffectedPage = 0;
		string firstRecovery = null;
		var start = (page - 1) * size;
		var end = start + Math.Min( size, ids.Length - start );
		for ( var index = parkedReview ? 0 : start; index < (parkedReview ? ids.Length : end); index++ )
		{
			var id = ids[index];
			var car = authored[id];
			if ( view == AssignmentView.Unassigned )
			{
				var approvedId = ApprovedModel( car, models, out _ );
				lines.Add( $"{id:N} | {approvedId ?? "-"} | unassigned" );
				continue;
			}
			if ( car.IsValid() && car.Scene == Scene && car.GameObject.IsValid() && !car.GameObject.IsDestroyed
				&& car.GameObject.Id == id && Scene.Directory.FindByGuid( id ) == car.GameObject
				&& assigned.TryGetValue( car, out var binding ) )
			{
				if ( byOwner && binding.Account != owner ) return null;
				var parked = GameManager.Current?.IsGarageParked( Scene, id, car ) == true;
				if ( parkedReview && !parked ) return null;
				var approved = ApprovedModel( car, models, out var path ) == binding.ModelId && path == binding.Path;
				if ( byModel && (!approved || binding.ModelId != modelId) ) return null;
				string reason = null;
				if ( parkedReview )
				{
					if ( !approved )
					{
						if ( unavailable == 0 )
						{
							firstAffectedPage = index / size + 1;
							(reason, firstRecovery) = ParkedIssue( binding, enabled, catalog, path );
						}
						unavailable++;
					}
					if ( index < start || index >= end ) continue;
				}
				var source = binding.StartupKey is null ? "" : $" · startup {binding.StartupKey}";
				if ( lockedReview )
				{
					var retained = binding.PeekGuestAt( sampledAt ) is { } currentPass && PassLocked( binding, currentPass )
						&& SameLivePass( manager, car, binding, currentPass, sampledAt );
					source = retained ? " · guest access locked · retained pass" : " · guest access locked · no current grant";
				}
				if ( sharedReview )
				{
					if ( binding.PeekGuestAt( sampledAt ) is not { } pass ) return null;
					source += binding.DriverSeat.IsOccupied || Occupied( car.GameObject )
						? " · occupied" : " · empty at inspection";
					source += PassLocked( binding, pass ) ? " · guest access locked" : " · guest access unlocked";
					source += pass.Window is { } window
						? $" · {(int)Math.Ceiling( window.End - sampledAt )} s left · timed pass" : " · session pass";
				}
				if ( parked && !approved )
				{
					reason ??= ParkedIssue( binding, enabled, catalog, path ).Reason;
					lines.Add( $"{id:N} | - | parked unavailable · original {binding.ModelId} · {reason}{source}" );
					restore = true;
				}
				else
				{
					var state = parked ? "parked" : view == AssignmentView.All ? "assigned" : car.Active ? "active" : "inactive";
					lines.Add( $"{id:N} | {(approved ? binding.ModelId : "-")} | {state}{source}" );
				}
				continue;
			}

			if ( view != AssignmentView.All ) return null;
			var model = LimitsSystem.MaxVehicles == 0 ? null : BindableModel( id, car, models, out _ );
			lines.Add( $"{id:N} | {model ?? "-"} | {(model is null ? "ineligible" : "eligible")}" );
		}
		if ( view == AssignmentView.Unassigned ) lines.Add( "Use rp_garage_check_bind to check the vehicle, account and model before binding." );
		if ( unavailable > 0 )
		{
			lines.Add( $"All pages · Parked approvals unavailable {unavailable}/{ids.Length} · First affected page: {command} {firstAffectedPage}" );
			lines.Add( firstRecovery );
		}
		else if ( restore ) lines.Add( enabled
			? "Restore the original model and positive price approval, then run rp_vehicles_refresh. Parking is retained."
			: "Check Vehicles in the current settings, then run rp_settings_reload. Parking is retained." );
		if ( page < pages ) lines.Add( view == AssignmentView.OwnerLocked
			? $"Next: rp_garage_list_locked {page + 1} <SteamID64>"
			: $"Next: {command} {page + 1}" );
		return string.Join( "\n", lines );
	}

	private static (string Reason, string Recovery) ParkedIssue( Assignment binding, bool enabled, IReadOnlyList<VehicleModel> catalog, string path )
	{
		if ( !enabled ) return ("Vehicles disabled or settings unavailable", "Check Vehicles with rp_settings_status. Parking is retained.");
		if ( catalog is null ) return ("catalog changed or refresh failed",
			"Check the mounted vehicle catalog and its last refresh. Parking is retained.");
		var original = catalog.FirstOrDefault( model => model.Id == binding.ModelId );
		const string definition = "Check the first affected model ID and its original path in the mounted catalog. Parking is retained.";
		if ( original is null ) return ("original model ID missing", definition);
		if ( original.ModelPath != binding.Path ) return ("original model ID points to a different model", definition);
		if ( path != binding.Path ) return ("parked renderer missing or changed", path is null
			? "Check the original model and renderer. Preview price rules with rp_settings_doctor vehicles. Parking is retained."
			: "Check the first affected scene root and restore its original renderer model. Parking is retained.");
		if ( catalog.Count( model => model.ModelPath == binding.Path ) > 1 ) return ("multiple IDs share this model",
			"Check for duplicate model paths in the mounted catalog. Parking is retained.");
		return ("price approval missing or blocked",
			$"First affected model and renderer match. Check the price rule with rp_settings_doctor vehicles {binding.ModelId}. Parking is retained.");
	}

	private string BindableModel( Guid id, FourWheelVehicle car, IReadOnlyDictionary<string, string> models, out string path )
	{
		path = null;
		if ( models is null || !car.IsValid() || assigned.ContainsKey( car ) || !Available( car, id ) ) return null;
		return ApprovedModel( car, models, out path );
	}

	private static string ApprovedModel( FourWheelVehicle car, IReadOnlyDictionary<string, string> models, out string path )
	{
		path = null;
		if ( models is null ) return null;
		var renderer = car.GameObject.GetComponent<SkinnedModelRenderer>( true );
		if ( !renderer.IsValid() || !renderer.Enabled || renderer.Model is not { IsValid: true, IsError: false } model
			|| string.IsNullOrEmpty( model.ResourcePath ) ) return null;
		path = model.ResourcePath;
		return models.GetValueOrDefault( path );
	}

	private bool HasManualRoom( GameManager manager, long account, int limit, out int slots )
	{
		slots = 0;
		return HasAssignmentRoom( assigned, account, limit ) && manager.HasActiveGarageRoom( account, limit, out slots );
	}

	private static string ActiveAllowance( FourWheelVehicle car, long account, int slots )
	{
		if ( slots < 0 ) return " Active slots after assignment remain unlimited.";
		// An attributed vehicle already consumes one active slot before the binding changes.
		var remaining = PropProtection.Get( car.Scene ).AttributedTo( car.GameObject, account ) ? slots : slots - 1;
		return $" Active slots remaining after assignment · {remaining}.";
	}

	private string BindingIssue( Connection caller, long owner, Guid id, string modelId,
		out (FourWheelVehicle Car, Assignment Entry, int Slots) candidate )
	{
		candidate = default;
		if ( !AddonMetadata.ValidId( modelId ) ) return UnapprovedModel;
		if ( !authored.TryGetValue( id, out var car ) || !car.IsValid() || assigned.ContainsKey( car )
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Vehicles" ) ) return BindingUnavailable;

		var manager = GameManager.Current;
		var listings = VehicleListings.Get( Scene );
		var ledger = PropProtection.Get( Scene );
		var root = car.GameObject;
		var seat = car.Seat;
		if ( manager is null || listings is null || ledger is null || !root.IsValid() || root.IsDestroyed
			|| !ReferenceEquals( Scene.Directory.FindByGuid( id ), root ) || !seat.IsValid() ) return BindingUnavailable;
		if ( seat.IsOccupied || Occupied( root ) ) return "Vehicle occupied. Wait for all occupants to leave.";

		var seatObject = seat.GameObject;
		var members = root.GetAllObjects( false ).ToArray();
		bool CurrentAuthority() => HostConsole( caller ) && initialized && bindingBusy && Game.ActiveScene == Scene
			&& ReferenceEquals( Get( Scene ), this ) && ReferenceEquals( GameManager.Current, manager )
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( listings, VehicleListings.Get( Scene ) )
			&& ReferenceEquals( ledger, PropProtection.Get( Scene ) ) && ReferenceEquals( authored.GetValueOrDefault( id ), car )
			&& !assigned.ContainsKey( car );
		bool Eligible() => CurrentAuthority() && Available( car, id ) && ReferenceEquals( car.GameObject, root )
			&& ReferenceEquals( root.GetComponent<FourWheelVehicle>( true ), car )
			&& root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1
			&& ReferenceEquals( car.Seat, seat ) && seat.Active && seat.Scene == Scene
			&& ReferenceEquals( seat.GameObject, seatObject ) && members.SequenceEqual( root.GetAllObjects( false ) );

		if ( !Eligible() ) return BindingUnavailable;
		var models = listings.InspectGarage( out var catalog );
		if ( !Eligible() || models is null || !listings.IsCurrentInspection( catalog ) ) return BindingUnavailable;
		if ( ApprovedModel( car, models, out var path ) != modelId ) return UnapprovedModel;
		var limit = LimitsSystem.MaxVehicles;
		var room = HasManualRoom( manager, owner, limit, out var slots );
		if ( !Eligible() || ApprovedModel( car, models, out var currentPath ) != modelId || currentPath != path
			|| !listings.IsCurrentInspection( catalog ) || LimitsSystem.MaxVehicles != limit || !CurrentAuthority() )
			return BindingUnavailable;
		if ( !room ) return CapacityReached;
		candidate = (car, new Assignment( owner, modelId, path, members, null, id, seat, seatObject ), slots);
		return null;
	}

	private bool TryBind( Dictionary<FourWheelVehicle, Assignment> target, FourWheelVehicle car, Guid id,
		long account, string modelId, IReadOnlyDictionary<string, string> models, string startupKey )
	{
		if ( !authored.TryGetValue( id, out var original ) || !ReferenceEquals( original, car )
			|| BindableModel( id, car, models, out var path ) != modelId ) return false;
		if ( !HasAssignmentRoom( target, account, LimitsSystem.MaxVehicles ) ) return false;
		return target.TryAdd( car, new( account, modelId, path, car.GameObject.GetAllObjects( false ).ToArray(),
			startupKey, id, car.Seat, car.Seat.GameObject ) );
	}

	private static bool HasAssignmentRoom( Dictionary<FourWheelVehicle, Assignment> target, long account, int limit ) =>
		target.Count( pair => pair.Key.IsValid() && pair.Value.Account == account ) < (limit < 0 ? 32 : Math.Min( limit, 32 ));

	private static bool Unowned( GameObject root ) => Unclaimed( root ) && !Occupied( root );

	private static bool Unclaimed( GameObject root ) => root.IsValid() && !root.IsDestroyed && root.Root == root
		&& root.Network.Active && !root.IsProxy && root.Network.Owner is null
		&& !root.GetComponentsInChildren<Ownable>( true ).Any();

	internal static bool Occupied( GameObject root ) =>
		root.GetComponentsInChildren<BaseChair>( true ).Any( seat => seat.IsOccupied )
		|| root.GetComponentsInChildren<PlayerController>( true ).Any()
		|| root.GetComponentsInChildren<Sandbox.Npcs.BaseNpc>( true ).Any();

	internal bool AssignedTo( FourWheelVehicle car, long account ) =>
		assigned.TryGetValue( car, out var entry ) && entry.Account == account;

	internal (string Id, string Path)? OwnedModelIdentity( FourWheelVehicle car, long account ) =>
		assigned.TryGetValue( car, out var entry ) && entry.Account == account && AssignmentRootCurrent( car, entry )
			? (entry.ModelId, entry.Path) : null;

	internal string OwnedModelPath( FourWheelVehicle car, long account, string modelId ) =>
		OwnedModelIdentity( car, account ) is { } stored && stored.Id == modelId ? stored.Path : null;

	internal bool Matches( FourWheelVehicle car, long account, string path, string modelId ) =>
		MatchesIdentity( car, account, path, modelId ) && !Occupied( car.GameObject );

	// Only for an occupancy denial. Actual access always requires Matches.
	internal bool MatchesIdentity( FourWheelVehicle car, long account, string path, string modelId ) =>
		assigned.TryGetValue( car, out var entry ) && entry.Account == account && entry.Path == path
		&& entry.ModelId == modelId && car.Scene == Scene && Unclaimed( car.GameObject )
		&& authored.GetValueOrDefault( car.GameObject.Id ) == car && entry.Members.SequenceEqual( car.GameObject.GetAllObjects( false ) );
}
