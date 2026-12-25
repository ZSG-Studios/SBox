using DarkRPNext;

// Services (mechanic, taxi, courier): client API, wire and commands. Requests carry a business id, a job id, a short
// text and a request id only; the host resolves the actor from Rpc.Caller and checks duty, role, range and money
// itself (GameManager.Services.Server.cs). The editor dev session answers from GameManager.Services.Dev.cs.
// Menus (Client UI / UI Commerce) read LocalServices and ServiceResultReply; nothing here draws in the world.
public sealed partial class GameManager
{
#if !SERVER
	private DrnServicesState localServices = DrnServicesState.Empty;
	private long lastServicesNotice;
	private readonly HashSet<Guid> serviceConsoleRequests = new();

	/// <summary>The local player's service state: places, taxi calls, garage jobs and courier parcel. Pushed by the host.</summary>
	internal static DrnServicesState LocalServices => Current?.localServices ?? DrnServicesState.Empty;

	/// <summary>Raised after <see cref="LocalServices"/> changes.</summary>
	internal static event Action LocalServicesChanged;

	/// <summary>Outcome of one action: request id, action, refusal (None = done), detail (an amount such as "$120", or empty).</summary>
	internal static event Action<Guid, DrnServiceAction, DrnServiceRefusal, string> ServiceResultReply;

	/// <summary>The host opened a service NPC's screen (Use on a mechanic or dispatcher): show it.</summary>
	internal static event Action<DrnServiceDesk> ServiceDeskOpened;
#endif

	// ------------------------------------------------------------------ client API

	/// <summary>Ask the host to refresh <c>LocalServices</c> on the client.</summary>
	internal static void RequestServices() => Act( DrnServiceAction.None, "", Guid.Empty, "", Guid.Empty );

	/// <summary>Call a taxi from <paramref name="business"/> (empty: any taxi company) to where you stand.</summary>
	internal static void RequestTaxiCall( string business, Guid request ) => Act( DrnServiceAction.TaxiCall, business, Guid.Empty, "", request );

	/// <summary>Cancel your waiting call (customer) or drop the call you accepted (driver, before the fare starts).</summary>
	internal static void RequestTaxiCancel( Guid request ) => Act( DrnServiceAction.TaxiCancel, "", Guid.Empty, "", request );

	/// <summary>Driver on duty: take a waiting call.</summary>
	internal static void RequestTaxiAccept( Guid call, Guid request ) => Act( DrnServiceAction.TaxiAccept, "", call, "", request );

	/// <summary>Driver: start the meter (customer beside you, you in the driver's seat).</summary>
	internal static void RequestFareStart( Guid request ) => Act( DrnServiceAction.FareStart, "", Guid.Empty, "", request );

	/// <summary>Driver or customer: stop the meter; the customer is charged and the driver gets the role cut.</summary>
	internal static void RequestFareEnd( Guid request ) => Act( DrnServiceAction.FareEnd, "", Guid.Empty, "", request );

	/// <summary>At a garage: ask for <paramref name="work"/> ("repair" or "refuel") on your vehicle there.</summary>
	internal static void RequestRepair( string business, string work, Guid request ) => Act( DrnServiceAction.RepairRequest, business, Guid.Empty, work, request );

	/// <summary>Withdraw your request (customer) or drop the job you accepted (mechanic).</summary>
	internal static void RequestRepairCancel( Guid request ) => Act( DrnServiceAction.RepairCancel, "", Guid.Empty, "", request );

	/// <summary>Mechanic on duty: take a waiting garage job.</summary>
	internal static void RequestRepairAccept( Guid job, Guid request ) => Act( DrnServiceAction.RepairAccept, "", job, "", request );

	/// <summary>Mechanic: do the accepted job at the vehicle; the customer is charged.</summary>
	internal static void RequestRepairDo( Guid request ) => Act( DrnServiceAction.RepairDo, "", Guid.Empty, "", request );

	/// <summary>Courier on duty at the depot: take a parcel (empty business: the nearest courier company).</summary>
	internal static void RequestCourierTake( string business, Guid request ) => Act( DrnServiceAction.CourierTake, business, Guid.Empty, "", request );

	/// <summary>Courier: hand your parcel back to the depot, unpaid.</summary>
	internal static void RequestCourierCancel( Guid request ) => Act( DrnServiceAction.CourierCancel, "", Guid.Empty, "", request );

	/// <summary>Courier or store staff: hand the parcel or shipment over where you stand (the recipient's door or the store's door, within HandoverRange).</summary>
	internal static void RequestCourierHandOver( Guid request ) => Act( DrnServiceAction.CourierDeliver, "", Guid.Empty, "", request );

	/// <summary>Store staff on duty, at the depot: carry your store's oldest waiting shipment yourself (unpaid).</summary>
	internal static void RequestShipmentCollect( Guid request ) => Act( DrnServiceAction.CourierTake, "", Guid.Empty, "collect", request );

	/// <summary>Use on a service NPC (DrnServicePost). The host decides what it does.</summary>
	internal static void RequestServiceUse( string post, Guid request ) => Act( DrnServiceAction.Use, "", Guid.Empty, post, request );

	private static void Act( DrnServiceAction action, string business, Guid target, string text, Guid request ) =>
		Current?.RequestServiceAct( (byte)action, business ?? "", target, text ?? "", request );

	private static bool ValidServiceRequest( byte action, string business, string text ) =>
		Enum.IsDefined( typeof( DrnServiceAction ), action ) && business is { Length: <= 48 } && text is { Length: <= 48 };

	[Rpc.Host]
	private void RequestServiceAct( byte action, string business, Guid target, string text, Guid request )
	{
#if SERVER
		if ( !ValidServiceRequest( action, business, text ) ) return;
		ServiceActOnHost( Rpc.Caller, (DrnServiceAction)action, business, target, text, request );
#else
		DevServiceAct( Rpc.Caller, (DrnServiceAction)action, business, target, text, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveServiceResult( Guid recipient, Guid request, byte action, byte refusal, string detail )
	{
#if !SERVER
		if ( !ServiceReplyFor( recipient ) ) return;
		DeliverServiceResult( request, action, refusal, detail );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveServicesState( Guid recipient, long notice, string packed )
	{
#if !SERVER
		if ( !ServiceReplyFor( recipient ) ) return;
		DeliverServicesState( notice, packed );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveServiceDesk( Guid recipient, string packed )
	{
#if !SERVER
		if ( !ServiceReplyFor( recipient ) ) return;
		DeliverServiceDesk( packed );
#endif
	}

#if !SERVER
	private void DeliverServiceResult( Guid request, byte action, byte refusal, string detail )
	{
		if ( request == Guid.Empty || !Enum.IsDefined( typeof( DrnServiceAction ), action ) || !Enum.IsDefined( typeof( DrnServiceRefusal ), refusal ) ) return;
		var r = (DrnServiceRefusal)refusal;
		var text = DrnServiceWire.Text( detail );
		if ( serviceConsoleRequests.Remove( request ) )
			Log.Info( r == DrnServiceRefusal.None ? $"Services: {(DrnServiceAction)action} done. {text}".TrimEnd() : $"Services: {DrnServiceText.Reason( r )}" );
		ServiceResultReply?.Invoke( request, (DrnServiceAction)action, r, text );
	}

	private void DeliverServicesState( long notice, string packed )
	{
		if ( notice <= lastServicesNotice ) return;
		lastServicesNotice = notice;
		localServices = DrnServiceWire.Unpack( packed );
		LocalServicesChanged?.Invoke();
	}

	private void DeliverServiceDesk( string packed )
	{
		if ( DrnServiceWire.UnpackDesk( packed ) is { } desk && desk.Npc != Guid.Empty ) ServiceDeskOpened?.Invoke( desk );
	}

	private bool ServiceReplyFor( Guid recipient ) => recipient != Guid.Empty && !HostIgnoresOwnReplies && HasLocalRecipient( recipient );
#endif

#if !SERVER
	partial void DevServiceAct( Connection caller, DrnServiceAction action, string business, Guid target, string text, Guid request );
#endif

	// ------------------------------------------------------------------ console (players)

	private static void ConsoleAct( DrnServiceAction action, string business, Guid target, string text )
	{
		var request = Guid.NewGuid();
#if !SERVER
		Current?.serviceConsoleRequests.Add( request );
#endif
		Act( action, business, target, text, request );
	}

	[ConCmd( "rp_services", Help = "Show your taxi call, garage job and courier parcel, and the service places." )]
	public static void ServicesStatusCommand()
	{
#if !SERVER
		var s = LocalServices;
		foreach ( var p in s.Places ) Log.Info( $"{DrnServiceText.KindName( p.Kind )} · {p.Name} [{p.Business}] · {p.Staffing}{(p.OnDuty ? " · you are on duty" : "")}" );
		if ( s.MyCall is { } c ) Log.Info( $"Your taxi: {c.Stage}{(c.Driver != 0 ? $" · driver {c.DriverName}" : "")} · fare ${c.Fare}" );
		if ( s.Driving is { } d ) Log.Info( $"Driving {d.CustomerName}: {d.Stage} · {d.Metered:0} units · fare ${d.Fare}" );
		for ( var i = 0; i < s.OpenCalls.Count; i++ ) Log.Info( $"Call {i + 1}: {s.OpenCalls[i].CustomerName} · {(int)Math.Round( s.OpenCalls[i].Pickup.Distance( Player.FindLocalPlayer()?.WorldPosition ?? default ) )} units" );
		if ( s.MyRepair is { } m ) Log.Info( $"Your garage job: {m.Work} on {m.Vehicle} · ${m.Price} · {m.Stage}" );
		if ( s.Working is { } w ) Log.Info( $"Working: {w.Work} on {w.CustomerName}'s {w.Vehicle} · ${w.Price}" );
		for ( var i = 0; i < s.OpenRepairs.Count; i++ ) Log.Info( $"Job {i + 1}: {s.OpenRepairs[i].Work} · {s.OpenRepairs[i].CustomerName} · ${s.OpenRepairs[i].Price}" );
		if ( s.Parcel is { } p2 ) Log.Info( $"Parcel for {p2.Recipient}, {p2.Address} · ${p2.Pay}" );
		RequestServices();
#endif
	}

	[ConCmd( "rp_taxi_call", Help = "Call a taxi to where you stand. rp_taxi_call [business id]" )]
	public static void TaxiCallCommand( string business = "" ) => ConsoleAct( DrnServiceAction.TaxiCall, business, Guid.Empty, "" );

	[ConCmd( "rp_taxi_cancel", Help = "Cancel your taxi call, or (driver) drop the call you accepted." )]
	public static void TaxiCancelCommand() => ConsoleAct( DrnServiceAction.TaxiCancel, "", Guid.Empty, "" );

	[ConCmd( "rp_taxi_accept", Help = "Driver on duty: take open call n from rp_services (default 1)." )]
	public static void TaxiAcceptCommand( int n = 1 )
	{
#if !SERVER
		var calls = LocalServices.OpenCalls;
		if ( n < 1 || n > calls.Count ) { Log.Info( "No such call. See rp_services." ); return; }
		ConsoleAct( DrnServiceAction.TaxiAccept, "", calls[n - 1].Id, "" );
#endif
	}

	[ConCmd( "rp_fare_start", Help = "Driver: start the meter with your customer beside you." )]
	public static void FareStartCommand() => ConsoleAct( DrnServiceAction.FareStart, "", Guid.Empty, "" );

	[ConCmd( "rp_fare_end", Help = "Driver or customer: stop the meter and pay the fare." )]
	public static void FareEndCommand() => ConsoleAct( DrnServiceAction.FareEnd, "", Guid.Empty, "" );

	[ConCmd( "rp_repair", Help = "At a garage with your vehicle: ask for a repair. rp_repair [business id]" )]
	public static void RepairCommand( string business = "" ) => ConsoleAct( DrnServiceAction.RepairRequest, business, Guid.Empty, "repair" );

	[ConCmd( "rp_refuel", Help = "At a garage with your vehicle: ask for a full tank. rp_refuel [business id]" )]
	public static void RefuelCommand( string business = "" ) => ConsoleAct( DrnServiceAction.RepairRequest, business, Guid.Empty, "refuel" );

	[ConCmd( "rp_repair_cancel", Help = "Withdraw your garage request, or (mechanic) drop the job you accepted." )]
	public static void RepairCancelCommand() => ConsoleAct( DrnServiceAction.RepairCancel, "", Guid.Empty, "" );

	[ConCmd( "rp_repair_accept", Help = "Mechanic on duty: take open garage job n from rp_services (default 1)." )]
	public static void RepairAcceptCommand( int n = 1 )
	{
#if !SERVER
		var jobs = LocalServices.OpenRepairs;
		if ( n < 1 || n > jobs.Count ) { Log.Info( "No such job. See rp_services." ); return; }
		ConsoleAct( DrnServiceAction.RepairAccept, "", jobs[n - 1].Id, "" );
#endif
	}

	[ConCmd( "rp_repair_do", Help = "Mechanic: do your accepted job at the vehicle." )]
	public static void RepairDoCommand() => ConsoleAct( DrnServiceAction.RepairDo, "", Guid.Empty, "" );

	[ConCmd( "rp_courier_take", Help = "Courier on duty at the depot: take a parcel. rp_courier_take [business id]" )]
	public static void CourierTakeCommand( string business = "" ) => ConsoleAct( DrnServiceAction.CourierTake, business, Guid.Empty, "" );

	[ConCmd( "rp_courier_drop", Help = "Courier: hand your parcel back to the depot, unpaid." )]
	public static void CourierDropCommand() => ConsoleAct( DrnServiceAction.CourierCancel, "", Guid.Empty, "" );

	// ------------------------------------------------------------------ console (admins: posts per map)

	[ConCmd( "rp_services_place", Help = "Admin: place a service post where you look. rp_services_place <mechanic|dispatcher|recipient> <area.name> [business id] [\"Name\"] [\"Address\"]" )]
	public static void ServicesPlaceCommand( string kind = "", string id = "", string business = "", string title = "", string address = "" ) =>
		Current?.RequestServicesEdit( "place", kind, id, business, title, address );

	[ConCmd( "rp_services_remove", Help = "Admin: remove a service post. rp_services_remove <area.name>" )]
	public static void ServicesRemoveCommand( string id = "" ) => Current?.RequestServicesEdit( "remove", "", id, "", "", "" );

	[ConCmd( "rp_services_list", Help = "Admin: list this map's service posts." )]
	public static void ServicesListCommand() => Current?.RequestServicesEdit( "list", "", "", "", "", "" );

	[ConCmd( "rp_services_reload", Help = "Admin: reload darkrp/services.json and darkrp/services/<map>.json." )]
	public static void ServicesReloadCommand() => Current?.RequestServicesEdit( "reload", "", "", "", "", "" );

	[Rpc.Host]
	private void RequestServicesEdit( string action, string kind, string id, string business, string title, string address )
	{
#if SERVER
		if ( action is not ("place" or "remove" or "list" or "reload") || kind is not { Length: <= 16 } || id is not { Length: <= 49 }
			|| business is not { Length: <= 48 } || title is not { Length: <= 48 } || address is not { Length: <= 48 } ) return;
		ServicesEditOnHost( Rpc.Caller, action, kind, id, business, title, address );
#endif
	}
}
