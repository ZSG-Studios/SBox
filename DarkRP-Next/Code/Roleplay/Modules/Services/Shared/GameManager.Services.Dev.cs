using DarkRPNext;

// Editor dev session for Services (see DrnDevSession): a dev garage, depot and taxi office beside the local player,
// answered through the same events as the host. Nothing is stored and no money moves. Never compiled with SERVER and
// inert unless DrnDevSession.Active.
//   rp_dev_services driver 0|1    on duty as a taxi driver, with two open calls
//   rp_dev_services mechanic 0|1  on duty as a mechanic, with an open garage job (off: the NPC mechanic answers)
//   rp_dev_services courier 0|1   on duty as a courier (needed to take a parcel)
//   rp_dev_services busy 0|1      the local player already has a taxi call, a garage job and a parcel
//   rp_dev_services empty 0|1     no service places on the map (the empty state)
//   rp_dev_services shipment 0|1  a Stores shipment waits at the depot for your store (dispatcher: Collect)
//   rp_dev_services npcs 0|1      a mechanic, a dispatcher and a recipient NPC in front of the player (Use answers as above)
//   rp_dev_services desk mechanic|dispatcher  open that NPC's screen as if Used (after npcs 1, standing where you were)
//   rp_dev_vehicle_gauges <condition> <fuel>  set the gauges (0-100) of the vehicle within 5 m (low fuel, limping)
public sealed partial class GameManager
{
#if !SERVER
	private static bool devSvcDriver, devSvcMechanic, devSvcCourier, devSvcBusy, devSvcEmpty, devSvcShipment;
	private DrnTaxiCall? devSvcMyCall, devSvcDriving;
	private DrnRepairJob? devSvcMyRepair, devSvcWorking;
	private DrnCourierParcel? devSvcParcel;
	private readonly List<DrnTaxiCall> devSvcCalls = new();
	private readonly List<DrnRepairJob> devSvcRepairs = new();
	private long devSvcNotice;

	private const string DevMechanicPost = "dev.mechanic", DevDispatcherPost = "dev.dispatcher", DevRecipientPost = "dev.recipient";
	private readonly List<GameObject> devServiceNpcs = new();

	// Editor only: the three service NPCs on Assets' outfit prefabs with DrnBusinessNpc and DrnServicePost, 3 m in front
	// of the player, facing them, so the look-at prompt and Use can be seen without a server.
	private void DevServiceNpcs( bool on )
	{
		foreach ( var go in devServiceNpcs ) if ( go.IsValid() ) go.Destroy();
		devServiceNpcs.Clear();
		if ( !on || Player.FindLocalPlayer() is not { } player || !player.IsValid() ) return;
		var forward = player.EyeTransform.Rotation.Forward.WithZ( 0 ).Normal;
		var right = Rotation.LookAt( forward ).Right;
		var face = Rotation.LookAt( -forward ).Yaw();
		var posts = new (DrnServicePostKind Kind, string Id, string Prefab, string Title, string Business, float Side)[]
		{
			(DrnServicePostKind.Mechanic, DevMechanicPost, "prefabs/drn/npc/outfit_mechanic.prefab", "Sal", "drn.mechanic", -80f),
			(DrnServicePostKind.Dispatcher, DevDispatcherPost, "prefabs/drn/npc/outfit_dispatcher.prefab", "Dispatch", "drn.courier", 0f),
			(DrnServicePostKind.Recipient, DevRecipientPost, "prefabs/drn/npc/outfit_resident.prefab", "Mrs. Alvarez", "drn.courier", 80f)
		};
		foreach ( var p in posts )
		{
			try
			{
				var at = player.WorldPosition + forward * 150f + right * p.Side;
				var go = GameObject.Clone( p.Prefab, new CloneConfig { Transform = new Transform( at, Rotation.FromYaw( face ) ), StartEnabled = false } );
				if ( !go.IsValid() ) { Log.Warning( $"Dev services: {p.Prefab} didn't load." ); continue; }
				go.Name = $"drn_service_dev {p.Id}";
				go.Flags |= GameObjectFlags.NotSaved;
				var use = go.Components.Create<DrnServicePost>();
				use.Kind = p.Kind;
				use.Business = p.Business;
				use.PostId = p.Id;
				use.Title = p.Title;
				SetBusinessNpcFacing( go, face );
				go.Enabled = true;
				go.NetworkSpawn();
				devServiceNpcs.Add( go );
			}
			catch ( Exception e ) { Log.Warning( $"Dev services: {p.Id} not spawned: {e.Message}" ); }
		}
		Log.Info( $"Dev services: {devServiceNpcs.Count} NPCs placed. Use them, or toggle courier 1 first to take a parcel." );
	}

	[ConCmd( "rp_dev_services", Help = "Editor dev session: rp_dev_services <driver|mechanic|courier|busy|empty|shipment|npcs> <0|1>, or no arguments to list." )]
	public static void DevServicesToggle( string name = "", string value = "" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_services needs the editor dev session (rp_dev_session 1)." ); return; }
		var on = value is "1" or "on" or "true";
		switch ( name )
		{
			case "driver": devSvcDriver = on; break;
			case "mechanic": devSvcMechanic = on; break;
			case "courier": devSvcCourier = on; break;
			case "busy": devSvcBusy = on; break;
			case "empty": devSvcEmpty = on; break;
			case "shipment": devSvcShipment = on; break;
			case "npcs": Current?.DevServiceNpcs( on ); break;
			// Open a service NPC's screen without a Use key (Screen Check): desk mechanic|dispatcher, after npcs 1.
			case "desk": Current?.DevServiceDesk( value == "dispatcher" ? DevDispatcherPost : DevMechanicPost ); return;
			case "": break;
			default: Log.Info( "Toggles: driver, mechanic, courier, busy, empty, shipment, npcs; desk mechanic|dispatcher opens an NPC screen." ); return;
		}
		Log.Info( $"Dev services: driver {devSvcDriver}, mechanic {devSvcMechanic}, courier {devSvcCourier}, busy {devSvcBusy}, empty {devSvcEmpty}" );
		Current?.DevServicesReset();
	}

	[ConCmd( "rp_dev_vehicle_gauges", Help = "Editor dev session: set condition and fuel (0-100) of the vehicle you sit in or the nearest one within 5 m." )]
	public static void DevVehicleGauges( float condition = 100f, float fuel = 100f )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_vehicle_gauges needs the editor dev session (rp_dev_session 1)." ); return; }
		var scene = Game.ActiveScene;
		if ( scene is null ) return;
		var here = DevSvcHere;
		var vehicle = scene.GetAllComponents<FourWheelVehicle>()
			.Where( v => v.IsValid() && v.WorldPosition.Distance( here ) <= 200f )
			.OrderBy( v => v.WorldPosition.Distance( here ) ).FirstOrDefault();
		if ( vehicle is null ) { Log.Info( "Dev services: no vehicle within 5 m." ); return; }
		var gauges = DrnVehicleCondition.Of( vehicle.GameObject ) ?? vehicle.Components.Create<DrnVehicleCondition>();
		gauges.SetGauges( condition, fuel );
		Log.Info( $"Dev services: {vehicle.GameObject.Name} condition {gauges.Condition:0}%, fuel {gauges.Fuel:0}%." );
	}

	// Editor only: the screen a mechanic or dispatcher NPC opens on Use, with made-up quotes (busy 1: the parcel is out).
	private void DevServiceDesk( string post )
	{
		var npc = devServiceNpcs.FirstOrDefault( n => n.IsValid() && n.Components.Get<DrnServicePost>()?.PostId == post );
		var id = npc.IsValid() ? npc.Id : Guid.NewGuid();
		DrnServiceDesk desk = post == DevMechanicPost
			? new( id, post, DrnServicePostKind.Mechanic, "drn.mechanic", "Sal", "Buggy", 62, 18, devSvcMechanic ? 76 : 60, devSvcMechanic ? 33 : 26,
				devSvcMechanic ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc, false, 0, 0 )
			: new( id, post, DrnServicePostKind.Dispatcher, "drn.courier", "Dispatch", "", 0, 0, -1, -1,
				devSvcCourier ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc, devSvcCourier, 20, 400, devSvcShipment ? 1 : 0 );
		DeliverServiceDesk( DrnServiceWire.Pack( desk ) );
	}

	private static Vector3 DevSvcHere => Player.FindLocalPlayer() is { } p && p.IsValid() ? p.WorldPosition : default;
	private static long DevSvcUnix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
	private static long DevSvcAccount => Connection.Local?.SteamId.Value ?? 1;

	private void DevServicesReset()
	{
		var here = DevSvcHere;
		var now = DevSvcUnix;
		devSvcCalls.Clear();
		devSvcRepairs.Clear();
		if ( devSvcDriver )
		{
			devSvcCalls.Add( new( Guid.NewGuid(), "drn.taxi", 1000000000000011, "Test Rider", here + new Vector3( 1800, 400, 0 ), 0, "",
				DrnTaxiStage.Waiting, 50, 0, 50, now - 40 ) );
			devSvcCalls.Add( new( Guid.NewGuid(), "", 1000000000000012, "Second Rider", here + new Vector3( -3200, 900, 0 ), 0, "",
				DrnTaxiStage.Waiting, 50, 0, 50, now - 5 ) );
		}
		if ( devSvcMechanic )
			devSvcRepairs.Add( new( Guid.NewGuid(), "drn.mechanic", 1000000000000013, "Test Driver", "repair", "Buggy", here + new Vector3( 120, 60, 0 ),
				140, 0, "", DrnRepairStage.Waiting, now - 30 ) );
		if ( devSvcBusy )
		{
			devSvcMyCall = new( Guid.NewGuid(), "drn.taxi", DevSvcAccount, "You", here, 1000000000000014, "Test Driver", DrnTaxiStage.Accepted, 50, 0, 50, now - 20 );
			devSvcMyRepair = new( Guid.NewGuid(), "drn.mechanic", DevSvcAccount, "You", "refuel", "Buggy", here + new Vector3( 80, 0, 0 ), 24, 0, "", DrnRepairStage.Waiting, now - 10 );
			devSvcParcel = new( Guid.NewGuid(), "drn.courier", "Mrs. Alvarez", "14 Harbor Street", here + new Vector3( 4200, -1500, 0 ), 92, now + 8, now + 900 );
		}
		else devSvcMyCall = devSvcDriving = null;
		if ( !devSvcBusy ) { devSvcMyRepair = devSvcWorking = null; devSvcParcel = null; }
		DevServicesPush();
	}

	private void DevServicesPush()
	{
		var here = DevSvcHere;
		var places = devSvcEmpty ? Array.Empty<DrnServicePlace>() : new DrnServicePlace[]
		{
			new( "drn.mechanic", DrnServiceKind.Mechanic, "Downtown Garage", here + new Vector3( 300, 200, 0 ),
				devSvcMechanic ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc, devSvcMechanic ),
			new( "drn.taxi", DrnServiceKind.Taxi, "City Cabs", here + new Vector3( -600, 900, 0 ),
				devSvcDriver ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Closed, devSvcDriver ),
			new( "drn.courier", DrnServiceKind.Courier, "City Couriers", here + new Vector3( 1500, -700, 0 ),
				devSvcCourier ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc, devSvcCourier ),
		};
		var state = new DrnServicesState( places, devSvcMyCall, devSvcDriving, devSvcDriver ? devSvcCalls.ToArray() : Array.Empty<DrnTaxiCall>(),
			devSvcMyRepair, devSvcWorking, devSvcMechanic ? devSvcRepairs.ToArray() : Array.Empty<DrnRepairJob>(), devSvcParcel );
		DeliverServicesState( ++devSvcNotice + lastServicesNotice, DrnServiceWire.Pack( state ) );
	}

	partial void DevServiceAct( Connection caller, DrnServiceAction action, string business, Guid target, string text, Guid request )
	{
		if ( !DrnDevSession.Active || caller is null || caller != Connection.Local ) return;
		if ( !ValidServiceRequest( (byte)action, business, text ) ) return;
		var detail = "";
		var refusal = DevServiceRefusal( action, target, text, ref detail );
		if ( action != DrnServiceAction.None && request != Guid.Empty ) DeliverServiceResult( request, (byte)action, (byte)refusal, detail );
		DevServicesPush();
	}

	// The dev session runs Activities in process, so its job and event cards show these counts (R-67; rp_dev_activities status).
	private static void DevServiceMetric( string metric ) =>
		Log.Info( $"[drn.services] dev: Activities {metric} {(DrnActivitiesHost.Record( Connection.Local, metric ) ? "counted" : "not counted (Activities off or not ready)")}" );

	private DrnServiceRefusal DevServiceRefusal( DrnServiceAction action, Guid target, string text, ref string detail )
	{
		var now = DevSvcUnix;
		switch ( action )
		{
			case DrnServiceAction.None: return DrnServiceRefusal.None;
			case DrnServiceAction.TaxiCall:
				if ( devSvcMyCall is not null ) return DrnServiceRefusal.AlreadyActive;
				devSvcMyCall = new( Guid.NewGuid(), "", DevSvcAccount, "You", DevSvcHere, 0, "", DrnTaxiStage.Waiting, 50, 0, 50, now );
				return DrnServiceRefusal.None;
			case DrnServiceAction.TaxiCancel:
				if ( devSvcMyCall is null && devSvcDriving is null ) return DrnServiceRefusal.NoSuchJob;
				devSvcMyCall = null;
				devSvcDriving = null;
				return DrnServiceRefusal.None;
			case DrnServiceAction.TaxiAccept:
				if ( !devSvcDriver ) return DrnServiceRefusal.NotOnDuty;
				if ( devSvcDriving is not null ) return DrnServiceRefusal.AlreadyActive;
				var call = devSvcCalls.FirstOrDefault( c => c.Id == target );
				if ( call.Id == Guid.Empty ) return DrnServiceRefusal.NoSuchJob;
				devSvcCalls.Remove( call );
				devSvcDriving = call with { Business = "drn.taxi", Driver = DevSvcAccount, DriverName = "You", Stage = DrnTaxiStage.Accepted };
				return DrnServiceRefusal.None;
			case DrnServiceAction.FareStart:
				if ( devSvcDriving is not { } d ) return DrnServiceRefusal.NoSuchJob;
				devSvcDriving = d with { Stage = DrnTaxiStage.Riding, Metered = 2400, Fare = DrnServiceRules.Fare( 50, 20, 5, 10, 1000, 2400, 90 ) ?? 50 };
				return DrnServiceRefusal.None;
			case DrnServiceAction.FareEnd:
				var ride = devSvcDriving ?? devSvcMyCall;
				if ( ride is not { } r ) return DrnServiceRefusal.NoSuchJob;
				if ( r.Stage != DrnTaxiStage.Riding ) return DrnServiceRefusal.NotStarted;
				detail = $"{DrnMoney.Text( r.Fare )}";
				// Activities counts the fare for the driver only, as on the host (91341ef).
				if ( devSvcDriving is not null ) DevServiceMetric( DrnActivityMetrics.Fare );
				devSvcDriving = null;
				devSvcMyCall = null;
				return DrnServiceRefusal.None;
			case DrnServiceAction.RepairRequest:
				var work = DrnServiceRules.Work( text );
				if ( work is null ) return DrnServiceRefusal.NoSuchJob;
				if ( devSvcMyRepair is not null ) return DrnServiceRefusal.AlreadyActive;
				if ( !devSvcMechanic ) { detail = work == "refuel" ? "$26" : "$60"; return DrnServiceRefusal.None; }
				devSvcMyRepair = new( Guid.NewGuid(), "drn.mechanic", DevSvcAccount, "You", work, "Buggy", DevSvcHere, work == "refuel" ? 33 : 76, 0, "", DrnRepairStage.Waiting, now );
				detail = $"{DrnMoney.Text( devSvcMyRepair.Value.Price )}";
				return DrnServiceRefusal.None;
			case DrnServiceAction.RepairCancel:
				if ( devSvcMyRepair is null && devSvcWorking is null ) return DrnServiceRefusal.NoSuchJob;
				devSvcMyRepair = null;
				devSvcWorking = null;
				return DrnServiceRefusal.None;
			case DrnServiceAction.RepairAccept:
				if ( !devSvcMechanic ) return DrnServiceRefusal.NotOnDuty;
				if ( devSvcWorking is not null ) return DrnServiceRefusal.AlreadyActive;
				var job = devSvcRepairs.FirstOrDefault( j => j.Id == target );
				if ( job.Id == Guid.Empty ) return DrnServiceRefusal.NoSuchJob;
				devSvcRepairs.Remove( job );
				devSvcWorking = job with { Mechanic = DevSvcAccount, MechanicName = "You", Stage = DrnRepairStage.Accepted };
				return DrnServiceRefusal.None;
			case DrnServiceAction.RepairDo:
				if ( devSvcWorking is not { } w ) return DrnServiceRefusal.NoSuchJob;
				detail = $"{DrnMoney.Text( w.Price )}";
				if ( w.Work == "repair" ) DevServiceMetric( DrnActivityMetrics.Repair );
				devSvcWorking = null;
				return DrnServiceRefusal.None;
			case DrnServiceAction.CourierTake:
				if ( text == "collect" )
				{
					if ( !devSvcShipment ) return DrnServiceRefusal.NoSuchJob;
					if ( devSvcParcel is not null ) return DrnServiceRefusal.AlreadyActive;
					devSvcParcel = new( Guid.NewGuid(), "drn.store", "Corner Store", "Shipment: 12 × water", DevSvcHere + new Vector3( 900, -400, 0 ), 0, now + 5, now + 900 );
					devSvcShipment = false;
					return DrnServiceRefusal.None;
				}
				if ( !devSvcCourier ) return DrnServiceRefusal.NotOnDuty;
				if ( devSvcParcel is not null ) return DrnServiceRefusal.AlreadyActive;
				devSvcParcel = new( Guid.NewGuid(), "drn.courier", "Mr. Okafor", "3 Station Road", DevSvcHere + new Vector3( -2600, 3100, 0 ), 76, now + 5, now + 900 );
				detail = "$76";
				return DrnServiceRefusal.None;
			case DrnServiceAction.CourierCancel:
				if ( devSvcParcel is null ) return DrnServiceRefusal.NoSuchJob;
				devSvcParcel = null;
				return DrnServiceRefusal.None;
			case DrnServiceAction.Use when text is DevMechanicPost or DevDispatcherPost:
				DevServiceDesk( text );
				return DrnServiceRefusal.None;
			case DrnServiceAction.CourierDeliver:
			case DrnServiceAction.Use:
				if ( devSvcParcel is not { } p ) return DrnServiceRefusal.NoSuchJob;
				if ( now < p.ReadyAt ) return DrnServiceRefusal.TooSoon;
				detail = $"{DrnMoney.Text( p.Pay )}";
				if ( p.Pay > 0 ) DevServiceMetric( DrnActivityMetrics.Delivery );
				devSvcParcel = null;
				return DrnServiceRefusal.None;
			default: return DrnServiceRefusal.Unavailable;
		}
	}
#endif
}
