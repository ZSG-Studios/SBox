using DarkRPNext;

// Services on the dedicated host (Docs/Business-Plan.md §3): the garage (repair and refuel through DrnVehicleCondition),
// the taxi company (calls, accept, metered fare) and the courier company (dispatcher, parcels, recipient NPCs). Every
// action resolves the actor from the RPC caller and checks alive, duty and role (Business), range and money here; money
// only moves through Business (PayService / CreditService) with a receipt fixed per job, so a retry never pays twice.
// No world markers: places and directions reach the player only through the pushed DrnServicesState (menu and map).
public sealed partial class GameManager
{
	private const string MechanicType = "service.mechanic", TaxiType = "service.taxi", CourierType = "service.courier";
	private const string ServiceFixtureTag = "drn_service";

	private sealed class TaxiCall
	{
		internal Guid Id;
		internal string Business;
		internal Connection Customer, Driver;
		internal Vector3 Pickup, LastSample;
		internal DrnTaxiStage Stage;
		internal double Created, Started, LastSampleAt;
		internal float Metered;
		internal int BaseFee;
	}

	private sealed class RepairJob
	{
		internal Guid Id;
		internal string Business, Work, VehicleName;
		internal Connection Customer, Mechanic;
		internal DrnVehicleCondition Vehicle;
		internal int Quoted;
		internal DrnRepairStage Stage;
		internal double Created;
	}

	private sealed class Parcel
	{
		internal Guid Id;
		internal string Business;
		internal Connection Courier;
		internal ServicePostSpec Recipient;
		internal int Pay;
		internal double ReadyAt, Expires;
		/// <summary>A Stores shipment (Shipments.Server.cs), else empty.</summary>
		internal Guid Shipment;
	}

	private readonly ServicesConfig servicesConfig = new();
	private bool servicesConfigLoaded;
	private string servicesMap;
	private bool servicesReload;
	private IReadOnlyList<ServicePostSpec> servicePosts = Array.Empty<ServicePostSpec>();
	private readonly Dictionary<string, GameObject> serviceNpcs = new( StringComparer.Ordinal );
	private readonly Dictionary<Guid, TaxiCall> taxiCalls = new();
	private readonly Dictionary<Guid, RepairJob> repairJobs = new();
	private readonly Dictionary<Guid, Parcel> parcels = new();
	private readonly Dictionary<Guid, double> serviceNextRequest = new();
	private readonly Dictionary<Guid, string> servicesPushed = new();
	private readonly HashSet<string> serviceSitesSet = new( StringComparer.Ordinal );
	private long servicesNotice;
	private RealTimeSince sinceServicesTick;
	private IDisposable taxiDutyCheck;

	private ServicesPolicy ServicesSettings => servicesConfig.Current;

	private static double ServiceNow => RealTime.NowDouble;
	private static long ServiceUnix( double real ) => BusinessNow + (long)Math.Round( real - ServiceNow );

	// ------------------------------------------------------------------ frame

	/// <summary>Host, every frame: config and posts, NPCs, the taxi meter, expiries and state pushes.</summary>
	internal void AdvanceServices()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || sinceServicesTick < 0.25f ) return;
		sinceServicesTick = 0;
		if ( !servicesConfigLoaded || servicesReload )
		{
			servicesConfigLoaded = true;
			if ( !servicesConfig.TryReload( out var error ) ) Log.Warning( $"[drn.services] {error}" );
			var s = ServicesSettings;
			DrnVehicleCondition.Tuning = new( s.Enabled && s.ConditionEnabled, s.SafeImpactSpeed, s.FatalImpactSpeed, s.DamagePercent / 100f,
				s.BrokenAt, s.FuelEnabled, s.UnitsPerTank, s.LimpSpeed );
		}
		var map = StoreMapId();
		if ( map != servicesMap || servicesReload )
		{
			servicesReload = false;
			servicesMap = map;
			string error = null;
			var loaded = map is null ? null : ServicePosts.Load( map, out error );
			if ( map is not null && loaded is null ) Log.Warning( $"[drn.services] {ServicePosts.PathFor( map )} not used: {error}. Keeping the previous posts." );
			servicePosts = loaded ?? (map is null ? Array.Empty<ServicePostSpec>() : servicePosts);
			ClearServiceNpcs();
			serviceSitesSet.Clear();
			if ( map != shipmentsMap ) LoadShipments( map );
		}
		if ( !Businesses.Available ) return;
		taxiDutyCheck ??= Businesses.SetDutyCheck( TaxiType, ( c, _ ) => ServicePawn( c ) is { } pawn && DrivenVehicle( pawn ) is not null );
		// Company vans (Settings' driver check, b358e1e): only staff on duty at the van's own business may drive it.
		if ( !vanDriverCheckSet ) { SetVehicleDriverCheck( ServiceVanTag, MayDriveServiceVan ); vanDriverCheckSet = true; }
		SetServiceSites();
		var now = ServiceNow;
		AdvanceTaxis( now );
		ExpireServiceJobs( now );
		SyncServiceObjectives();
		KeepServiceNpcs();
		foreach ( var id in serviceNextRequest.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) serviceNextRequest.Remove( id );
		foreach ( var id in servicesPushed.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) servicesPushed.Remove( id );
		foreach ( var player in Connection.All ) if ( player.IsActive ) PushServices( player, false );
	}

	internal void ReleaseServiceHooks()
	{
		taxiDutyCheck?.Dispose();
		taxiDutyCheck = null;
		if ( vanDriverCheckSet ) { SetDriverCheck( ServiceVanTag, null ); vanDriverCheckSet = false; }
		ClearServiceNpcs();
	}

	private Player ServicePawn( Connection caller ) =>
		caller is not null && FindLivePlayer( caller ) is { } pawn && pawn.IsValid() && pawn.Scene == Scene && pawn.Health > 0
		&& ReferenceEquals( pawn.Network.Owner, caller ) ? pawn : null;

	private FourWheelVehicle DrivenVehicle( Player pawn ) =>
		pawn is null ? null : Scene.GetAllComponents<FourWheelVehicle>().FirstOrDefault( v => v.IsValid() && v.Seat.IsValid()
			&& v.Seat.GetOccupant()?.GetComponent<Player>() is { } p && ReferenceEquals( p, pawn ) );

	private static bool IsType( string business, string type ) => Businesses.Get( business ) is { } b && b.Type == type;

	private bool ServiceOn( DrnServiceKind kind ) => ServicesSettings.Enabled && kind switch
	{
		DrnServiceKind.Mechanic => ServicesSettings.MechanicEnabled,
		DrnServiceKind.Taxi => ServicesSettings.TaxiEnabled,
		DrnServiceKind.Courier => ServicesSettings.CourierEnabled,
		_ => false
	};

	// A member who may serve now: on duty with Serve.
	private static bool Serving( Connection actor, string business ) =>
		actor is not null && Businesses.IsOnDuty( actor, business ) && Businesses.Can( actor, business, DrnBusinessPermission.Serve );

	private static DrnServiceRefusal FromBusiness( DrnBusinessRefusal r ) => r switch
	{
		DrnBusinessRefusal.None => DrnServiceRefusal.None,
		DrnBusinessRefusal.Unavailable or DrnBusinessRefusal.Disabled => DrnServiceRefusal.Unavailable,
		DrnBusinessRefusal.NoBusiness => DrnServiceRefusal.NoBusiness,
		DrnBusinessRefusal.NotEnoughMoney => DrnServiceRefusal.NotEnoughMoney,
		DrnBusinessRefusal.NotOnDuty => DrnServiceRefusal.NotOnDuty,
		DrnBusinessRefusal.NotMember or DrnBusinessRefusal.NoPermission or DrnBusinessRefusal.CityOwned => DrnServiceRefusal.NoPermission,
		DrnBusinessRefusal.Closed => DrnServiceRefusal.Closed,
		_ => DrnServiceRefusal.PaymentRefused
	};

	// A fixed receipt per job and purpose: the same job never pays twice.
	private static Guid ServiceReceipt( string purpose, Guid job ) => BusinessPayouts.Receipt( $"services/{purpose}/{job:N}" );

	// ------------------------------------------------------------------ requests

	internal void ServiceActOnHost( Connection caller, DrnServiceAction action, string business, Guid target, string text, Guid request )
	{
		if ( caller is null || !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return;
		var now = ServiceNow;
		if ( serviceNextRequest.TryGetValue( caller.Id, out var next ) && now < next )
		{
			SendServiceResult( caller, request, action, DrnServiceRefusal.TooSoon, "" );
			return;
		}
		serviceNextRequest[caller.Id] = now + ServicesSettings.RequestIntervalMs / 1000d;
		if ( action == DrnServiceAction.None ) { PushServices( caller, true ); return; }
		string detail = "";
		DrnServiceRefusal refusal;
		try
		{
			refusal = !ServicesSettings.Enabled ? DrnServiceRefusal.Disabled
				: !Businesses.Available ? DrnServiceRefusal.Unavailable
				: ServicePawn( caller ) is not { } pawn ? DrnServiceRefusal.NotAlive
				: action switch
				{
					DrnServiceAction.TaxiCall => TaxiCallOnHost( caller, pawn, business, now ),
					DrnServiceAction.TaxiCancel => TaxiCancelOnHost( caller, now ),
					DrnServiceAction.TaxiAccept => TaxiAcceptOnHost( caller, target ),
					DrnServiceAction.FareStart => FareStartOnHost( caller, pawn, now ),
					DrnServiceAction.FareEnd => FareEndOnHost( caller, now, out detail ),
					DrnServiceAction.RepairRequest => RepairRequestOnHost( caller, pawn, business, DrnServiceRules.Work( text ), now, out detail ),
					DrnServiceAction.RepairCancel => RepairCancelOnHost( caller ),
					DrnServiceAction.RepairAccept => RepairAcceptOnHost( caller, target ),
					DrnServiceAction.RepairDo => RepairDoOnHost( caller, pawn, out detail ),
					DrnServiceAction.CourierTake => text == "collect" ? ShipmentCollectOnHost( caller, pawn, now, out detail )
						: CourierTakeOnHost( caller, pawn, business, null, now, out detail ),
					DrnServiceAction.CourierDeliver => CourierHandOverOnHost( caller, pawn, now, out detail ),
					DrnServiceAction.CourierCancel => CourierCancelOnHost( caller ),
					DrnServiceAction.Use => ServiceUseOnHost( caller, pawn, text, now, out detail ),
					_ => DrnServiceRefusal.Unavailable
				};
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.services] {action} for {caller.SteamId.Value} failed: {e.Message}" );
			refusal = DrnServiceRefusal.Unavailable;
		}
		SendServiceResult( caller, request, action, refusal, detail );
		PushServices( caller, false );
	}

	private void SendServiceResult( Connection caller, Guid request, DrnServiceAction action, DrnServiceRefusal refusal, string detail )
	{
		if ( caller is null || request == Guid.Empty || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveServiceResult( caller.Id, request, (byte)action, (byte)refusal, detail ?? "" );
	}

	// Tell another player what happened to their job (the driver ended the fare, the courier's parcel lapsed...).
	private void NotifyService( Connection player, DrnServiceAction action, DrnServiceRefusal refusal, string detail )
	{
		if ( player is null || !player.IsActive || !Connection.All.Contains( player ) ) return;
		using ( Rpc.FilterInclude( player ) )
			ReceiveServiceResult( player.Id, Guid.NewGuid(), (byte)action, (byte)refusal, detail ?? "" );
		PushServices( player, false );
	}

	private DrnServiceRefusal ServiceUseOnHost( Connection caller, Player pawn, string postId, double now, out string detail )
	{
		detail = "";
		if ( servicePosts.FirstOrDefault( p => p.Id == postId ) is not { } post ) return DrnServiceRefusal.NoSuchJob;
		// Only an NPC that stands there now, in reach and in sight (as Places' and Stores' posts check).
		if ( !serviceNpcs.TryGetValue( post.Id, out var npc ) || !npc.IsValid() ) return DrnServiceRefusal.NoSuchJob;
		if ( !ServiceReaches( pawn, npc ) ) return DrnServiceRefusal.TooFar;
		switch ( post.Kind )
		{
			case DrnServicePostKind.Mechanic:
			case DrnServicePostKind.Dispatcher:
				// The NPC's screen: quotes or the job board. Its buttons are ordinary requests, checked again.
				SendServiceDesk( caller, ServiceDeskFor( caller, pawn, post, npc ) );
				return DrnServiceRefusal.None;
			case DrnServicePostKind.Recipient:
				return CourierDeliverOnHost( caller, pawn, post, now, out detail );
			default:
				return DrnServiceRefusal.NoSuchJob;
		}
	}

	private void SendServiceDesk( Connection caller, DrnServiceDesk desk )
	{
		if ( caller is null || !Connection.All.Contains( caller ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveServiceDesk( caller.Id, DrnServiceWire.Pack( desk ) );
	}

	private DrnServiceDesk ServiceDeskFor( Connection caller, Player pawn, ServicePostSpec post, GameObject npc )
	{
		var staffing = Businesses.Staffing( post.Business );
		var title = !string.IsNullOrWhiteSpace( post.Title ) ? post.Title : DrnServicePost.DefaultTitle( post.Kind );
		if ( post.Kind == DrnServicePostKind.Dispatcher )
		{
			var s = ServicesSettings;
			return new( npc.Id, post.Id, post.Kind, post.Business, DrnServiceWire.Text( title ), "", 0, 0, -1, -1, staffing,
				Businesses.IsOnDuty( caller, post.Business ) && Serving( caller, post.Business ), s.MinPay, s.MaxPay,
				shipments.Values.Count( x => !ShipmentTaken( x.Id ) && Businesses.IsOnDuty( caller, x.Store ) ) );
		}
		var vehicle = CustomerVehicle( caller, pawn, post.Position );
		return new( npc.Id, post.Id, post.Kind, post.Business, DrnServiceWire.Text( title ), vehicle is null ? "" : VehicleName( vehicle ),
			vehicle?.Condition ?? 0, vehicle?.Fuel ?? 0, GarageQuote( post, vehicle, "repair", staffing ), GarageQuote( post, vehicle, "refuel", staffing ),
			staffing, false, 0, 0 );
	}

	/// <summary>What <see cref="RepairRequestOnHost"/> would charge now: -1 when it isn't offered, 0 when not needed.</summary>
	private int GarageQuote( ServicePostSpec post, DrnVehicleCondition vehicle, string work, DrnBusinessStaffing staffing )
	{
		if ( vehicle is null || !ServiceOn( DrnServiceKind.Mechanic ) || !ServicesSettings.ConditionEnabled ) return -1;
		if ( work == "refuel" && !ServicesSettings.FuelEnabled ) return -1;
		if ( Businesses.Get( post.Business ) is { Open: false } ) return -1;
		int? fee = staffing switch
		{
			DrnBusinessStaffing.Staff => Businesses.Fee( post.Business, work ),
			DrnBusinessStaffing.Npc when ServicesSettings.NpcMechanic && Businesses.TypeOf( post.Business ) is { NpcFallback: true } type
				=> type.Service( work )?.Fee,
			_ => null
		};
		return fee is { } f && DrnServiceRules.TopUpPrice( f, Gauge( vehicle, work ) ) is { } price ? price : -1;
	}

	/// <summary>Use reach to a service NPC: the eye within 200 units of its chest, nothing solid in between but the NPC.</summary>
	internal const float ServiceUseReach = 200f, ServiceChestHeight = 50f;

	private bool ServiceReaches( Player pawn, GameObject npc )
	{
		var eye = pawn.EyeTransform.Position;
		var chest = npc.WorldPosition + Vector3.Up * ServiceChestHeight;
		var distance = eye.Distance( chest );
		if ( !(distance <= ServiceUseReach) ) return false;
		var hit = Scene.Trace.Ray( eye, chest ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || hit.Distance >= distance - 8f ) return true;
		var go = hit.GameObject;
		return go.IsValid() && (go == npc || go.IsAncestor( npc ) || npc.IsAncestor( go ));
	}

	// ------------------------------------------------------------------ taxi

	private DrnServiceRefusal TaxiCallOnHost( Connection caller, Player pawn, string business, double now )
	{
		if ( !ServiceOn( DrnServiceKind.Taxi ) ) return DrnServiceRefusal.Disabled;
		if ( taxiCalls.Values.Any( c => c.Customer == caller ) ) return DrnServiceRefusal.AlreadyActive;
		if ( taxiCalls.Values.Any( c => c.Driver == caller ) ) return DrnServiceRefusal.AlreadyActive;
		string[] companies;
		if ( !string.IsNullOrEmpty( business ) )
		{
			if ( !IsType( business, TaxiType ) ) return DrnServiceRefusal.NoBusiness;
			if ( Businesses.Get( business ) is { Open: false } ) return DrnServiceRefusal.Closed;
			companies = new[] { business };
		}
		else companies = Businesses.OfType( TaxiType ).Where( id => Businesses.Get( id ) is { Open: true } ).ToArray();
		var drivers = companies.Sum( id => Connection.All.Count( c => c != caller && Serving( c, id ) ) );
		if ( drivers == 0 ) return DrnServiceRefusal.NoStaff;
		var quoteFrom = companies.Length == 1 ? companies[0] : companies.FirstOrDefault( id => Connection.All.Any( c => Serving( c, id ) ) );
		var call = new TaxiCall
		{
			Id = Guid.NewGuid(), Business = companies.Length == 1 ? companies[0] : "", Customer = caller, Pickup = pawn.WorldPosition,
			Stage = DrnTaxiStage.Waiting, Created = now, BaseFee = quoteFrom is null ? 0 : Businesses.Fee( quoteFrom, "fare" ) ?? 0
		};
		taxiCalls[call.Id] = call;
		Log.Info( $"[drn.services] taxi call {call.Id:N} by {caller.SteamId.Value} ({(call.Business == "" ? "any company" : call.Business)})" );
		foreach ( var c in Connection.All ) if ( c != caller && companies.Any( id => Serving( c, id ) ) ) PushServices( c, false );
		return DrnServiceRefusal.None;
	}

	private DrnServiceRefusal TaxiCancelOnHost( Connection caller, double now )
	{
		if ( taxiCalls.Values.FirstOrDefault( c => c.Customer == caller ) is { } mine )
		{
			if ( mine.Stage == DrnTaxiStage.Riding ) return FareEndOnHost( caller, now, out _ );
			taxiCalls.Remove( mine.Id );
			if ( mine.Driver is { } d ) NotifyService( d, DrnServiceAction.TaxiCancel, DrnServiceRefusal.NoSuchJob, "The customer cancelled." );
			return DrnServiceRefusal.None;
		}
		if ( taxiCalls.Values.FirstOrDefault( c => c.Driver == caller ) is { } driving )
		{
			if ( driving.Stage == DrnTaxiStage.Riding ) return FareEndOnHost( caller, now, out _ );
			driving.Driver = null;
			driving.Stage = DrnTaxiStage.Waiting;
			NotifyService( driving.Customer, DrnServiceAction.TaxiCancel, DrnServiceRefusal.None, "Your driver dropped the call; it's open again." );
			return DrnServiceRefusal.None;
		}
		return DrnServiceRefusal.NoSuchJob;
	}

	private DrnServiceRefusal TaxiAcceptOnHost( Connection caller, Guid id )
	{
		if ( !ServiceOn( DrnServiceKind.Taxi ) ) return DrnServiceRefusal.Disabled;
		if ( !taxiCalls.TryGetValue( id, out var call ) ) return DrnServiceRefusal.NoSuchJob;
		if ( call.Customer == caller ) return DrnServiceRefusal.OwnJob;
		if ( call.Stage != DrnTaxiStage.Waiting ) return DrnServiceRefusal.Taken;
		if ( taxiCalls.Values.Any( c => c.Driver == caller || c.Customer == caller ) ) return DrnServiceRefusal.AlreadyActive;
		var company = call.Business != "" ? call.Business : Businesses.OfType( TaxiType ).FirstOrDefault( b => Serving( caller, b ) );
		if ( company is null || !Serving( caller, company ) )
			return company is not null && Businesses.IsOnDuty( caller, company ) ? DrnServiceRefusal.NoPermission : DrnServiceRefusal.NotOnDuty;
		call.Business = company;
		call.BaseFee = Businesses.Fee( company, "fare" ) ?? call.BaseFee;
		call.Driver = caller;
		call.Stage = DrnTaxiStage.Accepted;
		NotifyService( call.Customer, DrnServiceAction.TaxiAccept, DrnServiceRefusal.None, $"{caller.DisplayName} is on the way." );
		return DrnServiceRefusal.None;
	}

	private DrnServiceRefusal FareStartOnHost( Connection caller, Player pawn, double now )
	{
		if ( taxiCalls.Values.FirstOrDefault( c => c.Driver == caller ) is not { } call ) return DrnServiceRefusal.NoSuchJob;
		if ( call.Stage == DrnTaxiStage.Riding ) return DrnServiceRefusal.AlreadyActive;
		if ( !Serving( caller, call.Business ) ) return DrnServiceRefusal.NotOnDuty;
		if ( ServicesSettings.RequireVehicle && DrivenVehicle( pawn ) is null ) return DrnServiceRefusal.NotDriving;
		if ( ServicePawn( call.Customer ) is not { } customer ) return DrnServiceRefusal.NoSuchJob;
		if ( customer.WorldPosition.Distance( pawn.WorldPosition ) > ServicesSettings.StartRange ) return DrnServiceRefusal.TooFar;
		call.Stage = DrnTaxiStage.Riding;
		call.Started = now;
		call.LastSample = customer.WorldPosition;
		call.LastSampleAt = now;
		call.Metered = 0;
		NotifyService( call.Customer, DrnServiceAction.FareStart, DrnServiceRefusal.None, "The meter is running." );
		return DrnServiceRefusal.None;
	}

	private int CurrentFare( TaxiCall call, double now )
	{
		var p = ServicesSettings;
		var seconds = call.Stage == DrnTaxiStage.Riding ? Math.Max( 0, now - call.Started ) : 0;
		return DrnServiceRules.Fare( call.BaseFee, p.FarePerThousandUnits, p.FarePerMinute, p.MinFare, p.MaxFare, call.Metered, seconds ) ?? p.MinFare;
	}

	private DrnServiceRefusal FareEndOnHost( Connection caller, double now, out string detail )
	{
		detail = "";
		var call = taxiCalls.Values.FirstOrDefault( c => c.Driver == caller || c.Customer == caller );
		if ( call is null ) return DrnServiceRefusal.NoSuchJob;
		if ( call.Stage != DrnTaxiStage.Riding ) return DrnServiceRefusal.NotStarted;
		var refusal = ChargeFare( call, now, out detail );
		return refusal;
	}

	// Charge and close a ride. Unavailable (money journal down) keeps the ride open so it can be ended again.
	private DrnServiceRefusal ChargeFare( TaxiCall call, double now, out string detail )
	{
		var fare = CurrentFare( call, now );
		detail = $"${fare}";
		var performer = call.Driver is { } d && Serving( d, call.Business ) ? d : null;
		var result = FromBusiness( Businesses.PayService( call.Business, performer, call.Customer, fare, ServiceReceipt( "fare", call.Id ) ) );
		if ( result == DrnServiceRefusal.Unavailable ) return result;
		if ( result == DrnServiceRefusal.None && performer is not null ) DrnActivitiesHost.Record( performer, DrnActivityMetrics.Fare );
		taxiCalls.Remove( call.Id );
		Log.Info( $"[drn.services] fare {call.Id:N} {call.Business} ${fare} {call.Metered:0} units: {result}" );
		var text = result == DrnServiceRefusal.None ? $"Fare ${fare} paid." : $"Fare ${fare} not paid: {DrnServiceText.Reason( result )}";
		NotifyService( call.Customer, DrnServiceAction.FareEnd, result, text );
		if ( call.Driver is { } driver ) NotifyService( driver, DrnServiceAction.FareEnd, result, text );
		return result;
	}

	private void AdvanceTaxis( double now )
	{
		var p = ServicesSettings;
		foreach ( var call in taxiCalls.Values.ToArray() )
		{
			var customerGone = call.Customer is null || !call.Customer.IsActive || !Connection.All.Contains( call.Customer );
			if ( call.Stage != DrnTaxiStage.Riding )
			{
				if ( customerGone || now - call.Created > p.CallSeconds || !ServiceOn( DrnServiceKind.Taxi ) )
				{
					taxiCalls.Remove( call.Id );
					if ( !customerGone ) NotifyService( call.Customer, DrnServiceAction.TaxiCancel, DrnServiceRefusal.NoSuchJob, "Your taxi call lapsed." );
					if ( call.Driver is { } d ) NotifyService( d, DrnServiceAction.TaxiCancel, DrnServiceRefusal.NoSuchJob, "The call lapsed." );
				}
				else if ( call.Driver is { } driver && !Serving( driver, call.Business ) )
				{
					// The driver went off duty or left: the call is open again.
					call.Driver = null;
					call.Stage = DrnTaxiStage.Waiting;
				}
				continue;
			}
			if ( customerGone )
			{
				taxiCalls.Remove( call.Id );
				if ( call.Driver is { } d ) NotifyService( d, DrnServiceAction.FareEnd, DrnServiceRefusal.NoSuchJob, "The customer left; no fare." );
				continue;
			}
			var customer = ServicePawn( call.Customer );
			var driverPawn = ServicePawn( call.Driver );
			if ( customer is not null && driverPawn is not null )
			{
				var here = customer.WorldPosition;
				var step = here.Distance( call.LastSample );
				var dt = Math.Max( 0.001, now - call.LastSampleAt );
				// Metered only while the customer rides with the driver at a believable speed (teleports don't count).
				if ( here.Distance( driverPawn.WorldPosition ) <= p.RideRange && step / dt <= p.MaxRideSpeed ) call.Metered += step;
				call.LastSample = here;
				call.LastSampleAt = now;
			}
			if ( now - call.Started > p.MaxRideMinutes * 60d || customer is null || call.Driver is null || !call.Driver.IsActive )
				ChargeFare( call, now, out _ );
		}
	}

	// ------------------------------------------------------------------ garage

	// The customer's vehicle near a point: one they own (Ownable) or drive, nearest to the customer.
	private DrnVehicleCondition CustomerVehicle( Connection caller, Player pawn, Vector3 near )
	{
		var range = ServicesSettings.GarageRange;
		return Scene.GetAllComponents<DrnVehicleCondition>()
			.Where( c => c.IsValid() && c.Vehicle is { } v && v.IsValid() && c.WorldPosition.Distance( near ) <= range
				&& (c.GameObject.Root.Components.Get<Ownable>() is { } o && o.Owner == caller
					|| v.Seat.IsValid() && ReferenceEquals( v.Seat.GetOccupant()?.GetComponent<Player>(), pawn )) )
			.OrderBy( c => c.WorldPosition.Distance( pawn.WorldPosition ) ).FirstOrDefault();
	}

	private static string VehicleName( DrnVehicleCondition c )
	{
		var root = c.GameObject.Root;
		var label = root.Components.Get<GarageVehicleMarker>()?.OwnerLabel;
		var name = !string.IsNullOrWhiteSpace( label ) ? label : root.Name;
		return DrnServiceWire.Text( string.IsNullOrWhiteSpace( name ) ? "Vehicle" : name.Trim() );
	}

	private static float Gauge( DrnVehicleCondition c, string work ) => work == "refuel" ? c.Fuel : c.Condition;

	private DrnServiceRefusal RepairRequestOnHost( Connection caller, Player pawn, string business, string work, double now, out string detail )
	{
		detail = "";
		if ( !ServiceOn( DrnServiceKind.Mechanic ) || !ServicesSettings.ConditionEnabled ) return DrnServiceRefusal.Disabled;
		if ( work is null ) return DrnServiceRefusal.NoSuchJob;
		if ( work == "refuel" && !ServicesSettings.FuelEnabled ) return DrnServiceRefusal.Disabled;
		if ( repairJobs.Values.Any( j => j.Customer == caller ) ) return DrnServiceRefusal.AlreadyActive;
		// The garage: its mechanic post nearest to the customer, within range.
		var range = ServicesSettings.GarageRange;
		var post = servicePosts.Where( p => p.Kind == DrnServicePostKind.Mechanic && (string.IsNullOrEmpty( business ) || p.Business == business) )
			.OrderBy( p => p.Position.Distance( pawn.WorldPosition ) ).FirstOrDefault();
		if ( post is null ) return string.IsNullOrEmpty( business ) ? DrnServiceRefusal.TooFar : DrnServiceRefusal.NoBusiness;
		if ( post.Position.Distance( pawn.WorldPosition ) > range ) return DrnServiceRefusal.TooFar;
		if ( !IsType( post.Business, MechanicType ) ) return DrnServiceRefusal.NoBusiness;
		if ( Businesses.Get( post.Business ) is { Open: false } ) return DrnServiceRefusal.Closed;
		if ( CustomerVehicle( caller, pawn, post.Position ) is not { } vehicle ) return DrnServiceRefusal.NoVehicle;
		if ( Businesses.Fee( post.Business, work ) is not { } fee ) return DrnServiceRefusal.Disabled;
		if ( DrnServiceRules.TopUpPrice( fee, Gauge( vehicle, work ) ) is not { } price ) return DrnServiceRefusal.Unavailable;
		if ( price == 0 ) return DrnServiceRefusal.NothingToDo;
		var staffing = Businesses.Staffing( post.Business );
		if ( staffing == DrnBusinessStaffing.Staff )
		{
			var job = new RepairJob
			{
				Id = Guid.NewGuid(), Business = post.Business, Work = work, Customer = caller, Vehicle = vehicle,
				VehicleName = VehicleName( vehicle ), Quoted = price, Stage = DrnRepairStage.Waiting, Created = now
			};
			repairJobs[job.Id] = job;
			detail = $"${price}";
			foreach ( var c in Connection.All ) if ( c != caller && Serving( c, post.Business ) ) PushServices( c, false );
			return DrnServiceRefusal.None;
		}
		// No mechanic on duty: the NPC mechanic works at the type's base fee (never the owner's price).
		if ( staffing != DrnBusinessStaffing.Npc || !ServicesSettings.NpcMechanic || Businesses.TypeOf( post.Business ) is not { NpcFallback: true } type )
			return DrnServiceRefusal.NoStaff;
		if ( type.Service( work ) is not { } template || DrnServiceRules.TopUpPrice( template.Fee, Gauge( vehicle, work ) ) is not { } npcPrice || npcPrice == 0 )
			return DrnServiceRefusal.NothingToDo;
		var receipt = ServiceReceipt( $"npc-{work}", Guid.NewGuid() );
		var paid = FromBusiness( Businesses.PayService( post.Business, null, caller, npcPrice, receipt ) );
		if ( paid != DrnServiceRefusal.None ) return paid;
		if ( work == "refuel" ) vehicle.Refuel(); else vehicle.Repair();
		detail = $"${npcPrice}";
		Log.Info( $"[drn.services] NPC {work} at {post.Business} for {caller.SteamId.Value}: ${npcPrice}" );
		return DrnServiceRefusal.None;
	}

	private DrnServiceRefusal RepairCancelOnHost( Connection caller )
	{
		if ( repairJobs.Values.FirstOrDefault( j => j.Customer == caller ) is { } mine )
		{
			repairJobs.Remove( mine.Id );
			if ( mine.Mechanic is { } m ) NotifyService( m, DrnServiceAction.RepairCancel, DrnServiceRefusal.NoSuchJob, "The customer withdrew the job." );
			return DrnServiceRefusal.None;
		}
		if ( repairJobs.Values.FirstOrDefault( j => j.Mechanic == caller ) is { } working )
		{
			working.Mechanic = null;
			working.Stage = DrnRepairStage.Waiting;
			NotifyService( working.Customer, DrnServiceAction.RepairCancel, DrnServiceRefusal.None, "Your mechanic dropped the job; it's open again." );
			return DrnServiceRefusal.None;
		}
		return DrnServiceRefusal.NoSuchJob;
	}

	private DrnServiceRefusal RepairAcceptOnHost( Connection caller, Guid id )
	{
		if ( !ServiceOn( DrnServiceKind.Mechanic ) ) return DrnServiceRefusal.Disabled;
		if ( !repairJobs.TryGetValue( id, out var job ) ) return DrnServiceRefusal.NoSuchJob;
		if ( job.Customer == caller ) return DrnServiceRefusal.OwnJob;
		if ( job.Stage != DrnRepairStage.Waiting ) return DrnServiceRefusal.Taken;
		if ( repairJobs.Values.Any( j => j.Mechanic == caller ) ) return DrnServiceRefusal.AlreadyActive;
		if ( !Businesses.IsOnDuty( caller, job.Business ) ) return DrnServiceRefusal.NotOnDuty;
		if ( !Serving( caller, job.Business ) ) return DrnServiceRefusal.NoPermission;
		job.Mechanic = caller;
		job.Stage = DrnRepairStage.Accepted;
		NotifyService( job.Customer, DrnServiceAction.RepairAccept, DrnServiceRefusal.None, $"{caller.DisplayName} took your job." );
		return DrnServiceRefusal.None;
	}

	private DrnServiceRefusal RepairDoOnHost( Connection caller, Player pawn, out string detail )
	{
		detail = "";
		if ( repairJobs.Values.FirstOrDefault( j => j.Mechanic == caller ) is not { } job ) return DrnServiceRefusal.NoSuchJob;
		if ( !Serving( caller, job.Business ) ) return DrnServiceRefusal.NotOnDuty;
		if ( !job.Vehicle.IsValid() )
		{
			repairJobs.Remove( job.Id );
			NotifyService( job.Customer, DrnServiceAction.RepairDo, DrnServiceRefusal.NoVehicle, "Your vehicle is gone; the job was closed." );
			return DrnServiceRefusal.NoVehicle;
		}
		if ( job.Vehicle.WorldPosition.Distance( pawn.WorldPosition ) > ServicesSettings.WorkRange ) return DrnServiceRefusal.TooFar;
		// Never more than the customer agreed to; less when the gauge has since risen.
		var now = DrnServiceRules.TopUpPrice( Businesses.Fee( job.Business, job.Work ) ?? job.Quoted, Gauge( job.Vehicle, job.Work ) ) ?? 0;
		var price = Math.Min( now, job.Quoted );
		if ( price <= 0 )
		{
			repairJobs.Remove( job.Id );
			NotifyService( job.Customer, DrnServiceAction.RepairDo, DrnServiceRefusal.NothingToDo, "Your vehicle no longer needs it; no charge." );
			return DrnServiceRefusal.NothingToDo;
		}
		var paid = FromBusiness( Businesses.PayService( job.Business, caller, job.Customer, price, ServiceReceipt( job.Work, job.Id ) ) );
		if ( paid == DrnServiceRefusal.Unavailable ) return paid;
		repairJobs.Remove( job.Id );
		detail = $"${price}";
		if ( paid == DrnServiceRefusal.None )
		{
			if ( job.Work == "refuel" ) job.Vehicle.Refuel(); else job.Vehicle.Repair();
			// Activities challenges (1b16448): a paid repair by a mechanic player; refuels and the NPC mechanic don't count.
			if ( job.Work == "repair" ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Repair );
			Log.Info( $"[drn.services] {job.Work} {job.Id:N} at {job.Business} by {caller.SteamId.Value}: ${price}" );
		}
		NotifyService( job.Customer, DrnServiceAction.RepairDo, paid,
			paid == DrnServiceRefusal.None ? $"{(job.Work == "refuel" ? "Refuelled" : "Repaired")} for ${price}." : DrnServiceText.Reason( paid ) );
		return paid;
	}

	// ------------------------------------------------------------------ courier

	private DrnServiceRefusal CourierTakeOnHost( Connection caller, Player pawn, string business, ServicePostSpec at, double now, out string detail )
	{
		detail = "";
		if ( !ServiceOn( DrnServiceKind.Courier ) ) return DrnServiceRefusal.Disabled;
		if ( parcels.Values.Any( p => p.Courier == caller ) ) return DrnServiceRefusal.AlreadyActive;
		var depot = at ?? servicePosts.Where( p => p.Kind == DrnServicePostKind.Dispatcher && (string.IsNullOrEmpty( business ) || p.Business == business) )
			.OrderBy( p => p.Position.Distance( pawn.WorldPosition ) ).FirstOrDefault();
		if ( depot is null ) return DrnServiceRefusal.NoBusiness;
		if ( depot.Position.Distance( pawn.WorldPosition ) > ServicesSettings.DepotRange ) return DrnServiceRefusal.TooFar;
		if ( !IsType( depot.Business, CourierType ) ) return DrnServiceRefusal.NoBusiness;
		if ( Businesses.Get( depot.Business ) is { Open: false } ) return DrnServiceRefusal.Closed;
		if ( !Businesses.IsOnDuty( caller, depot.Business ) ) return DrnServiceRefusal.NotOnDuty;
		if ( !Serving( caller, depot.Business ) ) return DrnServiceRefusal.NoPermission;
		if ( !Businesses.LedgerReady ) return DrnServiceRefusal.Unavailable;
		// Stores' shipments go first; otherwise a parcel for a random recipient door.
		if ( TakeShipment( caller, depot, now, out detail ) ) return DrnServiceRefusal.None;
		var p = ServicesSettings;
		var busy = parcels.Values.Select( x => x.Recipient.Id ).ToHashSet( StringComparer.Ordinal );
		var choices = servicePosts.Where( r => r.Kind == DrnServicePostKind.Recipient && !busy.Contains( r.Id ) )
			.Where( r => r.Position.Distance( depot.Position ) is var d && d >= p.MinDistance && d <= p.MaxDistance ).ToArray();
		if ( choices.Length == 0 ) return DrnServiceRefusal.NoRecipients;
		var recipient = choices[System.Random.Shared.Next( choices.Length )];
		var distance = recipient.Position.Distance( depot.Position );
		var parcel = new Parcel
		{
			Id = Guid.NewGuid(), Business = depot.Business, Courier = caller, Recipient = recipient,
			Pay = DrnServiceRules.CourierPay( p.BasePay, p.PayPerThousandUnits, p.MinPay, p.MaxPay, distance ) ?? p.MinPay,
			ReadyAt = now + DrnServiceRules.MinTravelSeconds( distance, p.MaxCourierSpeed ), Expires = now + p.ParcelSeconds
		};
		parcels[parcel.Id] = parcel;
		detail = $"${parcel.Pay}";
		Log.Info( $"[drn.services] parcel {parcel.Id:N} {depot.Business} -> {recipient.Id} ({distance:0} units) for {caller.SteamId.Value}" );
		return DrnServiceRefusal.None;
	}

	private DrnServiceRefusal CourierCancelOnHost( Connection caller )
	{
		if ( parcels.Values.FirstOrDefault( p => p.Courier == caller ) is not { } parcel ) return DrnServiceRefusal.NoSuchJob;
		parcels.Remove( parcel.Id );
		return DrnServiceRefusal.None;
	}

	private DrnServiceRefusal CourierDeliverOnHost( Connection caller, Player pawn, ServicePostSpec post, double now, out string detail )
	{
		detail = "";
		if ( parcels.Values.FirstOrDefault( p => p.Courier == caller ) is not { } parcel ) return DrnServiceRefusal.NoSuchJob;
		if ( now > parcel.Expires ) return DrnServiceRefusal.NoSuchJob;
		if ( parcel.Recipient.Id != post.Id ) return DrnServiceRefusal.NoSuchJob;
		if ( post.Position.Distance( pawn.WorldPosition ) > ServicesSettings.HandoverRange ) return DrnServiceRefusal.TooFar;
		if ( now < parcel.ReadyAt ) return DrnServiceRefusal.TooSoon;
		if ( !Businesses.IsOnDuty( caller, parcel.Business ) ) return DrnServiceRefusal.NotOnDuty;
		// The recipient is an NPC: the delivery fee enters from outside; the courier's cut to their bank, the rest to the business.
		var paid = FromBusiness( Businesses.CreditService( parcel.Business, caller, parcel.Pay, ServiceReceipt( "delivery", parcel.Id ) ) );
		if ( paid == DrnServiceRefusal.Unavailable ) return paid;
		parcels.Remove( parcel.Id );
		detail = $"${parcel.Pay}";
		if ( paid == DrnServiceRefusal.None ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Delivery );
		Log.Info( $"[drn.services] parcel {parcel.Id:N} delivered by {caller.SteamId.Value}: ${parcel.Pay} {paid}" );
		return paid;
	}

	// ------------------------------------------------------------------ expiry

	private void ExpireServiceJobs( double now )
	{
		var p = ServicesSettings;
		foreach ( var job in repairJobs.Values.ToArray() )
		{
			var gone = job.Customer is null || !job.Customer.IsActive || !Connection.All.Contains( job.Customer ) || !job.Vehicle.IsValid();
			if ( gone || (job.Stage == DrnRepairStage.Waiting && now - job.Created > p.RepairRequestSeconds) || !ServiceOn( DrnServiceKind.Mechanic ) )
			{
				repairJobs.Remove( job.Id );
				if ( !gone ) NotifyService( job.Customer, DrnServiceAction.RepairCancel, DrnServiceRefusal.NoSuchJob, "Your garage request lapsed." );
				if ( job.Mechanic is { } m ) NotifyService( m, DrnServiceAction.RepairCancel, DrnServiceRefusal.NoSuchJob, "The garage job was closed." );
			}
			else if ( job.Mechanic is { } mechanic && !Serving( mechanic, job.Business ) )
			{
				job.Mechanic = null;
				job.Stage = DrnRepairStage.Waiting;
			}
		}
		foreach ( var parcel in parcels.Values.ToArray() )
		{
			var gone = parcel.Courier is null || !parcel.Courier.IsActive || !Connection.All.Contains( parcel.Courier );
			if ( gone || now > parcel.Expires || !ServiceOn( DrnServiceKind.Courier ) || !Businesses.IsOnDuty( parcel.Courier, parcel.Business )
				|| (parcel.Shipment == Guid.Empty ? !servicePosts.Contains( parcel.Recipient ) : !shipments.ContainsKey( parcel.Shipment )) )
			{
				parcels.Remove( parcel.Id );
				if ( !gone ) NotifyService( parcel.Courier, DrnServiceAction.CourierCancel, DrnServiceRefusal.NoSuchJob, "Your parcel went back to the depot." );
			}
		}
	}

	// ------------------------------------------------------------------ objective (Home and HUD, Server 5291ce5)

	private readonly Dictionary<Connection, string> serviceObjectives = new();

	/// <summary>The one line a courier, driver or mechanic is working on now, or "" for none.</summary>
	private string ServiceObjectiveFor( Connection player )
	{
		if ( parcels.Values.FirstOrDefault( p => p.Courier == player ) is { } parcel )
		{
			var who = string.IsNullOrWhiteSpace( parcel.Recipient.Title ) ? "the recipient" : DrnServiceWire.Text( parcel.Recipient.Title );
			return string.IsNullOrWhiteSpace( parcel.Recipient.Address ) ? $"Deliver the parcel to {who}" : $"Deliver the parcel to {who}, {DrnServiceWire.Text( parcel.Recipient.Address )}";
		}
		if ( taxiCalls.Values.FirstOrDefault( c => c.Driver == player ) is { } call )
		{
			var name = string.IsNullOrWhiteSpace( call.Customer?.DisplayName ) ? "your passenger" : DrnServiceWire.Text( call.Customer.DisplayName );
			return call.Stage == DrnTaxiStage.Riding ? $"Drive {name} to their stop" : $"Pick up {name}";
		}
		if ( repairJobs.Values.FirstOrDefault( j => j.Mechanic == player ) is { } job )
			return $"{(job.Work == "refuel" ? "Refuel" : "Repair")} {job.VehicleName}";
		return "";
	}

	private void SyncServiceObjectives()
	{
		foreach ( var gone in serviceObjectives.Keys.Where( c => !c.IsActive || !Connection.All.Contains( c ) ).ToArray() )
			serviceObjectives.Remove( gone );
		foreach ( var player in Connection.All )
		{
			if ( !player.IsActive ) continue;
			var text = ServiceObjectiveFor( player );
			if ( text.Length > ObjectiveMaxLength ) text = text[..ObjectiveMaxLength];
			var had = serviceObjectives.GetValueOrDefault( player ) ?? "";
			if ( text == had ) continue;
			// Clearing fails harmlessly when another module set the player's objective since; then ours is gone anyway.
			if ( SetObjective( player, "services", text ) || text.Length == 0 )
			{
				if ( text.Length == 0 ) serviceObjectives.Remove( player ); else serviceObjectives[player] = text;
			}
		}
	}

	// ------------------------------------------------------------------ posts and NPCs

	private void SetServiceSites()
	{
		foreach ( var post in servicePosts )
		{
			if ( post.Kind is DrnServicePostKind.Recipient or DrnServicePostKind.Van || serviceSitesSet.Contains( post.Business ) || Businesses.Get( post.Business ) is null ) continue;
			// A founded business already has its premises site; the city seeds take the first post on the map.
			if ( Businesses.SetSite( post.Business, post.Position ) ) serviceSitesSet.Add( post.Business );
		}
	}

	private static string NpcPrefab( DrnServicePostKind kind ) => kind switch
	{
		DrnServicePostKind.Mechanic => "prefabs/drn/npc/outfit_mechanic.prefab",
		DrnServicePostKind.Dispatcher => "prefabs/drn/npc/outfit_dispatcher.prefab",
		DrnServicePostKind.Recipient => "prefabs/drn/npc/outfit_resident.prefab",
		_ => null
	};

	// Who should stand where: the dispatcher always (while couriers are on), the mechanic while the NPC serves the garage,
	// a recipient only while a parcel is addressed to them, a parked van while Services is on.
	private bool WantsNpc( ServicePostSpec post ) => post.Kind switch
	{
		DrnServicePostKind.Dispatcher => ServiceOn( DrnServiceKind.Courier ),
		DrnServicePostKind.Mechanic => ServiceOn( DrnServiceKind.Mechanic ) && ServicesSettings.NpcMechanic
			&& Businesses.Staffing( post.Business ) == DrnBusinessStaffing.Npc,
		DrnServicePostKind.Recipient => ServiceOn( DrnServiceKind.Courier ) && parcels.Values.Any( p => p.Recipient.Id == post.Id ),
		DrnServicePostKind.Van => ServicesSettings.Enabled,
		_ => false
	};

	private void KeepServiceNpcs()
	{
		var ids = servicePosts.Select( p => p.Id ).ToHashSet( StringComparer.Ordinal );
		foreach ( var (id, go) in serviceNpcs.ToArray() )
			if ( !ids.Contains( id ) || !go.IsValid() ) { if ( go.IsValid() ) go.Destroy(); serviceNpcs.Remove( id ); }
		foreach ( var post in servicePosts )
		{
			var want = WantsNpc( post );
			var has = serviceNpcs.TryGetValue( post.Id, out var npc ) && npc.IsValid();
			if ( has && post.Kind == DrnServicePostKind.Van && VanLeftAway( post, npc ) ) { npc.Destroy(); serviceNpcs.Remove( post.Id ); has = false; }
			if ( !want && has ) { npc.Destroy(); serviceNpcs.Remove( post.Id ); }
			else if ( want && !has && !(serviceSpawnRetry.TryGetValue( post.Id, out var at ) && ServiceNow < at) )
			{
				// A failed spawn waits 30 s before the next try, so a missing prefab doesn't log every tick.
				if ( SpawnServiceNpc( post ) is { } spawned ) { serviceNpcs[post.Id] = spawned; serviceSpawnRetry.Remove( post.Id ); }
				else serviceSpawnRetry[post.Id] = ServiceNow + 30;
			}
		}
	}

	// A van left away from its post with nobody in it for VanReturnSeconds goes back (destroyed here, respawned at the post).
	private bool vanDriverCheckSet;

	// The van's business is its post's; a van this host didn't park (no post) refuses everyone.
	private bool MayDriveServiceVan( Connection caller, GameObject root )
	{
		if ( caller is null || !root.IsValid() ) return false;
		var postId = serviceNpcs.FirstOrDefault( x => x.Value == root ).Key;
		if ( postId is null || servicePosts.FirstOrDefault( p => p.Id == postId && p.Kind == DrnServicePostKind.Van ) is not { } post ) return false;
		return Businesses.IsOnDuty( caller, post.Business ) && Serving( caller, post.Business );
	}

	private bool VanLeftAway( ServicePostSpec post, GameObject van )
	{
		var vehicle = van.Components.Get<FourWheelVehicle>( FindMode.EverythingInSelfAndDescendants );
		var occupied = vehicle.IsValid() && vehicle.Seat.IsValid() && vehicle.Seat.GetOccupant().IsValid();
		if ( occupied || van.WorldPosition.Distance( post.Position ) <= VanAwayRange ) { vanAwaySince.Remove( post.Id ); return false; }
		if ( !vanAwaySince.TryGetValue( post.Id, out var since ) ) { vanAwaySince[post.Id] = ServiceNow; return false; }
		if ( ServiceNow - since < ServicesSettings.VanReturnSeconds ) return false;
		vanAwaySince.Remove( post.Id );
		Log.Info( $"[drn.services] van {post.Id} left empty away from its post; parked back" );
		return true;
	}

	private GameObject SpawnServiceNpc( ServicePostSpec post )
	{
		if ( post.Kind == DrnServicePostKind.Van ) return SpawnServiceVan( post );
		if ( NpcPrefab( post.Kind ) is not { } prefab ) return null;
		try
		{
			var go = GameObject.Clone( prefab, new CloneConfig { Transform = new Transform( post.Position, Rotation.FromYaw( post.Yaw ) ), StartEnabled = false } );
			if ( !go.IsValid() ) return null;
			go.Name = $"drn_service_{ServicePosts.KindText( post.Kind )} {post.Id}";
			go.Tags.Add( ServiceFixtureTag );
			go.Flags |= GameObjectFlags.NotSaved;
			var use = go.Components.Create<DrnServicePost>();
			use.Kind = post.Kind;
			use.Business = post.Business;
			use.PostId = post.Id;
			use.Title = string.IsNullOrEmpty( post.Title ) ? DrnServicePost.DefaultTitle( post.Kind ) : post.Title;
			if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } npc )
			{
				npc.Yaw = post.Yaw;
				// A recipient wears the resident outfit; it waits for a parcel, it doesn't sell anything (Places f885e1e).
				if ( post.Kind == DrnServicePostKind.Recipient ) npc.Greeting = "";
			}
			go.Enabled = true;
			go.NetworkSpawn();
			return go;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.services] NPC for {post.Id} not spawned: {error.Message}" );
			return null;
		}
	}

	/// <summary>Assets' parked service van (c8826f0): a static prop until Vehicles makes it driveable (ruling R-04).</summary>
	internal const string ServiceVanModel = "models/drn/vehicles/service_van.vmdl";
	internal const string ServiceVanPrefab = "prefabs/drn/vehicles/service_van.prefab";
	/// <summary>Tag on vans parked at van posts (a company vehicle, not anyone's owned car).</summary>
	internal const string ServiceVanTag = "drn_service_van";
	private const float VanAwayRange = 200f;
	private readonly Dictionary<string, double> vanAwaySince = new( StringComparer.Ordinal );
	private readonly Dictionary<string, double> serviceSpawnRetry = new( StringComparer.Ordinal );

	// The drivable van (Settings' drn.service_van, 005d61f); the static model when the prefab can't load.
	private GameObject SpawnServiceVan( ServicePostSpec post )
	{
		try
		{
			var transform = new Transform( post.Position, Rotation.FromYaw( post.Yaw ) );
			GameObject go = null;
			if ( ResourceLibrary.Get<PrefabFile>( ServiceVanPrefab ) is { } prefab )
				go = GameObject.Clone( prefab, new CloneConfig { Transform = transform, StartEnabled = false } );
			if ( !go.IsValid() )
			{
				var model = Model.Load( ServiceVanModel );
				if ( model is null || model.IsError ) { Log.Warning( $"[drn.services] van {post.Id}: neither {ServiceVanPrefab} nor {ServiceVanModel} found" ); return null; }
				go = new GameObject( false );
				go.WorldTransform = transform;
				go.Components.Create<ModelRenderer>().Model = model;
				var collider = go.Components.Create<ModelCollider>();
				collider.Model = model;
				collider.Static = true;
				// Tag this scenery as a fixture for the optional Safeguard adapter.
				go.Tags.Add( DrnWorldPickups.FixtureTag );
			}
			else
			{
				// A drivable company van is a vehicle, not a fixture (moving cars pass through fixtures). It only refuses the
				// physgun (Sandbox's own tag, on the root and each collider) so nobody carries it off.
				go.Tags.Add( "physgun_disabled" );
				foreach ( var c in go.Components.GetAll<Collider>( FindMode.EverythingInSelfAndDescendants ) ) c.GameObject.Tags.Add( "physgun_disabled" );
			}
			go.Name = $"drn_service_van {post.Id}";
			go.Tags.Add( ServiceFixtureTag );
			go.Tags.Add( ServiceVanTag );
			go.Flags |= GameObjectFlags.NotSaved;
			go.Enabled = true;
			go.NetworkSpawn();
			return go;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.services] van for {post.Id} not spawned: {error.Message}" );
			return null;
		}
	}

	private void ClearServiceNpcs()
	{
		foreach ( var go in serviceNpcs.Values ) if ( go.IsValid() ) go.Destroy();
		serviceNpcs.Clear();
	}

	// ------------------------------------------------------------------ state push

	private DrnTaxiCall Snapshot( TaxiCall c, double now ) => new( c.Id, c.Business, c.Customer?.SteamId.Value ?? 0,
		DrnServiceWire.Text( c.Customer?.DisplayName ), c.Pickup, c.Driver?.SteamId.Value ?? 0, DrnServiceWire.Text( c.Driver?.DisplayName ),
		c.Stage, c.BaseFee, MathF.Round( c.Metered / 10f ) * 10f, CurrentFare( c, now ), ServiceUnix( c.Created ) );

	private static DrnRepairJob Snapshot( RepairJob j ) => new( j.Id, j.Business, j.Customer?.SteamId.Value ?? 0, DrnServiceWire.Text( j.Customer?.DisplayName ),
		j.Work, j.VehicleName, j.Vehicle.IsValid() ? j.Vehicle.WorldPosition : default, j.Quoted, j.Mechanic?.SteamId.Value ?? 0,
		DrnServiceWire.Text( j.Mechanic?.DisplayName ), j.Stage, ServiceUnix( j.Created ) );

	private DrnServicesState ServicesStateFor( Connection player, double now )
	{
		var places = new List<DrnServicePlace>();
		foreach ( var post in servicePosts )
		{
			if ( post.Kind is DrnServicePostKind.Recipient or DrnServicePostKind.Van || places.Any( x => x.Business == post.Business ) ) continue;
			if ( Businesses.Get( post.Business ) is not { } b ) continue;
			var kind = b.Type switch { MechanicType => DrnServiceKind.Mechanic, TaxiType => DrnServiceKind.Taxi, CourierType => DrnServiceKind.Courier, _ => DrnServiceKind.None };
			if ( kind == DrnServiceKind.None || !ServiceOn( kind ) ) continue;
			places.Add( new( b.Id, kind, b.Name, post.Position, Businesses.Staffing( b.Id ), Businesses.IsOnDuty( player, b.Id ) ) );
		}
		var taxiDuty = Businesses.OfType( TaxiType ).Where( id => Serving( player, id ) ).ToHashSet( StringComparer.Ordinal );
		var garageDuty = Businesses.OfType( MechanicType ).Where( id => Serving( player, id ) ).ToHashSet( StringComparer.Ordinal );
		var parcel = parcels.Values.FirstOrDefault( p => p.Courier == player );
		return new DrnServicesState(
			places,
			taxiCalls.Values.FirstOrDefault( c => c.Customer == player ) is { } mine ? Snapshot( mine, now ) : null,
			taxiCalls.Values.FirstOrDefault( c => c.Driver == player ) is { } driving ? Snapshot( driving, now ) : null,
			taxiDuty.Count == 0 ? Array.Empty<DrnTaxiCall>()
				: taxiCalls.Values.Where( c => c.Stage == DrnTaxiStage.Waiting && c.Customer != player && (c.Business == "" || taxiDuty.Contains( c.Business )) )
					.OrderBy( c => c.Created ).Take( 16 ).Select( c => Snapshot( c, now ) ).ToArray(),
			repairJobs.Values.FirstOrDefault( j => j.Customer == player ) is { } repair ? Snapshot( repair ) : null,
			repairJobs.Values.FirstOrDefault( j => j.Mechanic == player ) is { } working ? Snapshot( working ) : null,
			garageDuty.Count == 0 ? Array.Empty<DrnRepairJob>()
				: repairJobs.Values.Where( j => j.Stage == DrnRepairStage.Waiting && j.Customer != player && garageDuty.Contains( j.Business ) )
					.OrderBy( j => j.Created ).Take( 16 ).Select( Snapshot ).ToArray(),
			parcel is null ? null : new DrnCourierParcel( parcel.Id, parcel.Business,
				string.IsNullOrEmpty( parcel.Recipient.Title ) ? "Resident" : parcel.Recipient.Title, parcel.Recipient.Address,
				parcel.Recipient.Position, parcel.Pay, ServiceUnix( parcel.ReadyAt ), ServiceUnix( parcel.Expires ) ) );
	}

	private void PushServices( Connection player, bool force )
	{
		if ( player is null || !player.IsActive || !Connection.All.Contains( player ) || !Businesses.Available ) return;
		var packed = DrnServiceWire.Pack( ServicesStateFor( player, ServiceNow ) );
		if ( !force && servicesPushed.TryGetValue( player.Id, out var last ) && last == packed ) return;
		servicesPushed[player.Id] = packed;
		using ( Rpc.FilterInclude( player ) )
			ReceiveServicesState( player.Id, ++servicesNotice, packed );
	}

	// ------------------------------------------------------------------ admin: posts

	internal void ServicesEditOnHost( Connection caller, string action, string kindText, string id, string business, string title, string address )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !OwnsActiveScene() ) return;
		if ( !Permissions.Has( caller, Permissions.Admin ) ) { Reply( caller, "Only admins can edit service posts." ); return; }
		if ( servicesMap is null ) { Reply( caller, "Services are not loaded on this map yet." ); return; }
		switch ( action )
		{
			case "reload":
				servicesReload = true;
				Reply( caller, $"Reloading {ServicesConfig.Path} and {ServicePosts.PathFor( servicesMap )}." );
				return;
			case "list":
				Reply( caller, servicePosts.Count == 0 ? $"No service posts on {servicesMap}. Add one with rp_services_place."
					: string.Join( "\n", servicePosts.Select( p => $"{p.Id} · {ServicePosts.KindText( p.Kind )} · {p.Business} · {p.Title} {p.Address}".TrimEnd()
						+ $" · ({p.Position.x:0}, {p.Position.y:0}, {p.Position.z:0})" ) ) );
				return;
			case "remove":
				if ( !servicePosts.Any( p => p.Id == id ) ) { Reply( caller, $"No post {id}. See rp_services_list." ); return; }
				SaveServicePosts( caller, servicePosts.Where( p => p.Id != id ).ToArray(), $"Removed {id}." );
				return;
		}
		if ( !ServicePosts.TryKind( kindText, out var kind ) || !ServicePosts.ValidId( id ) )
		{
			Reply( caller, "Use rp_services_place <mechanic|dispatcher|recipient|office|van> <area.name> [business id] [\"Name\"] [\"Address\"] while looking at the floor." );
			return;
		}
		business = string.IsNullOrEmpty( business ) ? ServicePosts.DefaultBusiness( kind ) : business;
		var wanted = kind switch { DrnServicePostKind.Mechanic => MechanicType, DrnServicePostKind.Office => TaxiType, _ => CourierType };
		if ( !IsType( business, wanted ) ) { Reply( caller, $"{business} isn't a {wanted} business." ); return; }
		title = (title ?? "").Trim();
		address = (address ?? "").Trim();
		if ( title.Length > 0 && !AddonMetadata.Plain( title, 32 ) || address.Length > 0 && !AddonMetadata.Plain( address, 48 ) )
		{
			Reply( caller, "The name is up to 32 and the address up to 48 plain characters." );
			return;
		}
		if ( servicePosts.Any( p => p.Id == id ) ) { Reply( caller, $"A post {id} already exists. Remove it first." ); return; }
		if ( servicePosts.Count >= ServicePosts.MaxPosts ) { Reply( caller, $"This map already has {ServicePosts.MaxPosts} posts." ); return; }
		if ( ServicePawn( caller ) is not { } pawn ) { Reply( caller, DrnServiceText.Reason( DrnServiceRefusal.NotAlive ) ); return; }
		var eye = pawn.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 300f ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || hit.Normal.z < 0.7f ) { Reply( caller, "Look at the floor within 3 m where the NPC should stand." ); return; }
		// The NPC faces the admin placing it: that side is where customers come from.
		var toward = (pawn.WorldPosition - hit.HitPosition).WithZ( 0 );
		var yaw = toward.Length > 1f ? Rotation.LookAt( toward.Normal ).Yaw() : eye.Rotation.Yaw() + 180f;
		var spec = new ServicePostSpec( id, kind, business, title, address, hit.HitPosition, yaw );
		SaveServicePosts( caller, servicePosts.Append( spec ).ToArray(), $"Placed {ServicePosts.KindText( kind )} {id} for {business}." );
	}

	private void SaveServicePosts( Connection caller, ServicePostSpec[] posts, string done )
	{
		if ( !ServicePosts.Save( servicesMap, posts, out var error ) ) { Reply( caller, $"Could not save {ServicePosts.PathFor( servicesMap )}: {error}" ); return; }
		servicesReload = true;
		Log.Info( $"[drn.services] {caller.SteamId.Value}: {done}" );
		Reply( caller, $"{done} Saved to {ServicePosts.PathFor( servicesMap )}." );
	}
}

namespace DarkRPNext
{
	/// <summary>Routes host frames to the active GameManager's services (posts, NPCs, taxi meter, expiries, pushes).</summary>
	internal sealed class DrnServicesSystem : GameObjectSystem<DrnServicesSystem>
	{
		public DrnServicesSystem( Scene scene ) : base( scene )
		{
			if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 3, Advance, "Services" );
		}

		private void Advance()
		{
			try { if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceServices(); }
			catch ( Exception e ) { Log.Warning( $"Services update skipped: {e.Message}" ); }
		}

		public override void Dispose()
		{
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.ReleaseServiceHooks();
			base.Dispose();
		}
	}
}
