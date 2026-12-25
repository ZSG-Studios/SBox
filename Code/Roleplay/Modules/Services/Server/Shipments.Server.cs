using System.Text.Json;
using System.Text.Json.Nodes;
using DarkRPNext;

namespace DarkRPNext
{
	/// <summary>
	/// Host seam between Stores and the courier company (U4-09 ruling): a store's wholesale stock travels as a shipment.
	/// Stores calls <see cref="PostShipment"/> after charging wholesale plus <see cref="ShippingFee"/>; a courier on duty takes
	/// it at the depot (shipments come before random parcels), or the store's own staff collect it there, and hand it over
	/// within HandoverRange of the door. Then Services calls <see cref="ShipmentArrived"/> once, by id, also for shipments
	/// that were waiting across a restart (they are saved in <c>drn_services/shipments/&lt;map&gt;.json</c>).
	/// </summary>
	public static class Services
	{
		/// <summary>Stores registers this once at startup: (shipment id, store site id, courier or null when the store's staff carried it).</summary>
		public static Action<Guid, string, Connection> ShipmentArrived { get; set; }

		/// <summary>Host: the shipping fee for <paramref name="units"/> units, or null when shipments are off or this map has no courier depot (restock at once).</summary>
		public static int? ShippingFee( int units ) => GameManager.Current?.ShippingFeeOnHost( units );

		/// <summary>
		/// Host: send a shipment from the depot to <paramref name="door"/>. False when shipments or couriers are off, there is
		/// no depot on this map, or the input is bad; then the store restocks at once and charges no fee.
		/// </summary>
		public static bool PostShipment( Guid shipmentId, string storeBusiness, string siteId, string storeTitle, Vector3 door, string unitsText ) =>
			GameManager.Current?.PostShipmentOnHost( shipmentId, storeBusiness, siteId, storeTitle, door, unitsText ) ?? false;

		/// <summary>Host: whether <see cref="PostShipment"/> would accept a shipment for this store now (ask before charging the fee).</summary>
		public static bool CanPostShipment( string storeBusiness, string siteId ) => GameManager.Current?.CanPostShipmentOnHost( storeBusiness, siteId ) ?? false;

		/// <summary>Host: shipments waiting or on the way for a store business.</summary>
		public static int PendingShipments( string storeBusiness ) => GameManager.Current?.PendingShipmentsOnHost( storeBusiness ) ?? 0;
	}
}

public sealed partial class GameManager
{
	private sealed class Shipment
	{
		internal Guid Id;
		internal string Store, Site, Title, Units;
		internal Vector3 Door;
		internal int Pay;
		internal long Created;
	}

	private const int MaxShipments = 256;
	private const string ShipmentsRoot = "drn_services/shipments";
	private readonly Dictionary<Guid, Shipment> shipments = new();
	private string shipmentsMap;

	private static string ShipmentsPath( string map ) => $"{ShipmentsRoot}/{map}.json";

	private bool ShipmentsOn => ServicesSettings is { Enabled: true, CourierEnabled: true, ShipmentsEnabled: true };

	internal int? ShippingFeeOnHost( int units )
	{
		if ( !Networking.IsHost || !ShipmentsOn || !HasCourierDepot ) return null;
		var s = ServicesSettings;
		return DrnServiceRules.ShippingFee( s.ShipmentBaseFee, s.ShipmentFeePerUnit, s.ShipmentMaxFee, units );
	}

	internal bool PostShipmentOnHost( Guid id, string store, string site, string title, Vector3 door, string units )
	{
		if ( id == Guid.Empty || shipments.ContainsKey( id ) || !door.IsFinite || !CanPostShipmentOnHost( store, site ) ) return false;
		var units1 = DrnServiceWire.Text( units );
		var pay = ShippingFeeOnHost( Math.Max( 1, UnitCount( units1 ) ) ) ?? 0;
		shipments[id] = new Shipment
		{
			Id = id, Store = store, Site = site, Title = DrnServiceWire.Text( string.IsNullOrWhiteSpace( title ) ? store : title ),
			Units = units1, Door = door, Pay = pay, Created = BusinessNow
		};
		SaveShipments();
		Log.Info( $"[drn.services] shipment {id:N} for {store} ({units1}) posted, ${pay}" );
		return true;
	}

	private bool HasCourierDepot => servicesMap is not null && servicePosts.Any( p => p.Kind == DrnServicePostKind.Dispatcher && IsType( p.Business, CourierType ) );

	internal bool CanPostShipmentOnHost( string store, string site ) =>
		Networking.IsHost && ShipmentsOn && HasCourierDepot && shipments.Count < MaxShipments && BusinessPolicy.ValidId( store ) && Businesses.Get( store ) is not null
		&& !string.IsNullOrWhiteSpace( site ) && site.Length <= 64;

	internal int PendingShipmentsOnHost( string store ) => shipments.Values.Count( s => s.Store == store );

	// "12 × water, 4 × bread" → 16, for the fee when Stores passes only text; at least 1.
	private static int UnitCount( string units ) =>
		(int)Math.Min( 10_000, System.Text.RegularExpressions.Regex.Matches( units ?? "", @"(\d+)\s*×" )
			.Sum( m => long.TryParse( m.Groups[1].Value, out var n ) ? n : 0 ) );

	private bool ShipmentTaken( Guid id ) => parcels.Values.Any( p => p.Shipment == id );

	/// <summary>The recipient a shipment parcel is handed to: the store's door, not a service post.</summary>
	private static ServicePostSpec ShipmentDoor( Shipment s ) =>
		new( $"shipment.{s.Id:N}", DrnServicePostKind.Recipient, s.Store, s.Title, $"Shipment: {s.Units}", s.Door, 0 );

	// A paid NPC delivery also counts for runs, challenges, shift goals and delivery observers (Core).
	partial void ReadCourierMoney( Connection courier, ref long money );
	partial void ParcelDelivered( Connection courier, Guid receipt, long moneyBefore, ref bool published );

	/// <summary>Courier at the depot: the oldest free shipment, if any, becomes their parcel.</summary>
	private bool TakeShipment( Connection caller, ServicePostSpec depot, double now, out string detail )
	{
		detail = "";
		if ( !ShipmentsOn || shipments.Values.Where( s => !ShipmentTaken( s.Id ) ).OrderBy( s => s.Created ).FirstOrDefault() is not { } shipment ) return false;
		var p = ServicesSettings;
		var distance = shipment.Door.Distance( depot.Position );
		var parcel = new Parcel
		{
			Id = Guid.NewGuid(), Business = depot.Business, Courier = caller, Recipient = ShipmentDoor( shipment ), Pay = shipment.Pay,
			Shipment = shipment.Id, ReadyAt = now + DrnServiceRules.MinTravelSeconds( distance, p.MaxCourierSpeed ), Expires = now + p.ParcelSeconds
		};
		parcels[parcel.Id] = parcel;
		detail = $"{DrnMoney.Text( parcel.Pay )}";
		Log.Info( $"[drn.services] shipment {shipment.Id:N} for {shipment.Store} taken by courier {caller.SteamId.Value}" );
		return true;
	}

	/// <summary>Store staff on duty at the depot: carry their own store's oldest waiting shipment, unpaid.</summary>
	private DrnServiceRefusal ShipmentCollectOnHost( Connection caller, Player pawn, double now, out string detail )
	{
		detail = "";
		if ( !ShipmentsOn ) return DrnServiceRefusal.Disabled;
		if ( parcels.Values.Any( p => p.Courier == caller ) ) return DrnServiceRefusal.AlreadyActive;
		var depot = servicePosts.Where( p => p.Kind == DrnServicePostKind.Dispatcher ).OrderBy( p => p.Position.Distance( pawn.WorldPosition ) ).FirstOrDefault();
		if ( depot is null ) return DrnServiceRefusal.NoBusiness;
		if ( depot.Position.Distance( pawn.WorldPosition ) > ServicesSettings.DepotRange ) return DrnServiceRefusal.TooFar;
		if ( shipments.Values.Where( s => !ShipmentTaken( s.Id ) && Businesses.IsOnDuty( caller, s.Store ) )
			.OrderBy( s => s.Created ).FirstOrDefault() is not { } shipment ) return DrnServiceRefusal.NoSuchJob;
		var distance = shipment.Door.Distance( depot.Position );
		var parcel = new Parcel
		{
			Id = Guid.NewGuid(), Business = shipment.Store, Courier = caller, Recipient = ShipmentDoor( shipment ), Pay = 0,
			Shipment = shipment.Id, ReadyAt = now + DrnServiceRules.MinTravelSeconds( distance, ServicesSettings.MaxCourierSpeed ),
			Expires = now + ServicesSettings.ParcelSeconds
		};
		parcels[parcel.Id] = parcel;
		Log.Info( $"[drn.services] shipment {shipment.Id:N} collected by {shipment.Store} staff {caller.SteamId.Value}" );
		return DrnServiceRefusal.None;
	}

	/// <summary>"Hand over" from the menu: a shipment at the store's door, or a parcel at its recipient's post.</summary>
	private DrnServiceRefusal CourierHandOverOnHost( Connection caller, Player pawn, double now, out string detail )
	{
		detail = "";
		if ( parcels.Values.FirstOrDefault( p => p.Courier == caller ) is not { } parcel ) return DrnServiceRefusal.NoSuchJob;
		if ( parcel.Shipment == Guid.Empty ) return CourierDeliverOnHost( caller, pawn, parcel.Recipient, now, out detail );
		if ( now > parcel.Expires ) return DrnServiceRefusal.NoSuchJob;
		if ( !shipments.TryGetValue( parcel.Shipment, out var shipment ) ) { parcels.Remove( parcel.Id ); return DrnServiceRefusal.NoSuchJob; }
		if ( shipment.Door.Distance( pawn.WorldPosition ) > ServicesSettings.HandoverRange ) return DrnServiceRefusal.TooFar;
		if ( now < parcel.ReadyAt ) return DrnServiceRefusal.TooSoon;
		if ( !Businesses.IsOnDuty( caller, parcel.Business ) ) return DrnServiceRefusal.NotOnDuty;
		var paid = DrnServiceRefusal.None;
		long before = 0;
		ReadCourierMoney( caller, ref before );
		if ( parcel.Pay > 0 )
		{
			paid = FromBusiness( Businesses.CreditService( parcel.Business, caller, parcel.Pay, ServiceReceipt( "shipment", shipment.Id ) ) );
			if ( paid == DrnServiceRefusal.Unavailable ) return paid;
		}
		parcels.Remove( parcel.Id );
		shipments.Remove( shipment.Id );
		SaveShipments();
		detail = parcel.Pay > 0 ? $"{DrnMoney.Text( parcel.Pay )}" : "";
		if ( parcel.Pay > 0 && paid == DrnServiceRefusal.None )
		{
			var published = false;
			ParcelDelivered( caller, ServiceReceipt( "shipment", shipment.Id ), before, ref published );
			if ( !published ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Delivery );
		}
		var courier = parcel.Pay > 0 ? caller : null;
		Log.Info( $"[drn.services] shipment {shipment.Id:N} arrived at {shipment.Site} ({shipment.Store}) by {caller.SteamId.Value}: {paid}" );
		try { DarkRPNext.Services.ShipmentArrived?.Invoke( shipment.Id, shipment.Site, courier ); }
		catch ( Exception e ) { Log.Warning( $"[drn.services] ShipmentArrived for {shipment.Id:N} failed: {e.Message}" ); }
		// The stock arrived either way; a refused courier credit is reported, not undone.
		return paid;
	}

	// ------------------------------------------------------------------ persistence

	private void LoadShipments( string map )
	{
		shipments.Clear();
		shipmentsMap = map;
		if ( map is null ) return;
		try
		{
			var path = ShipmentsPath( map );
			if ( !FileSystem.Data.FileExists( path ) ) return;
			if ( JsonNode.Parse( FileSystem.Data.ReadAllText( path ) )?["Shipments"] is not JsonArray list ) return;
			foreach ( var node in list.Take( MaxShipments ) )
			{
				if ( node is not JsonObject o || !Guid.TryParse( o["Id"]?.GetValue<string>(), out var id ) || o["Door"] is not JsonArray d || d.Count != 3 ) continue;
				var door = new Vector3( d[0].GetValue<float>(), d[1].GetValue<float>(), d[2].GetValue<float>() );
				var store = o["Store"]?.GetValue<string>();
				var site = o["Site"]?.GetValue<string>();
				if ( !door.IsFinite || !BusinessPolicy.ValidId( store ) || string.IsNullOrWhiteSpace( site ) ) continue;
				shipments[id] = new Shipment
				{
					Id = id, Store = store, Site = site, Title = DrnServiceWire.Text( o["Title"]?.GetValue<string>() ),
					Units = DrnServiceWire.Text( o["Units"]?.GetValue<string>() ), Door = door,
					Pay = Math.Clamp( o["Pay"]?.GetValue<int>() ?? 0, 0, DrnServiceRules.MaxAmount ), Created = o["Created"]?.GetValue<long>() ?? 0
				};
			}
			if ( shipments.Count > 0 ) Log.Info( $"[drn.services] {shipments.Count} shipments waiting on {map}" );
		}
		catch ( Exception e ) when ( e is JsonException or InvalidOperationException or FormatException or System.IO.IOException )
		{
			Log.Warning( $"[drn.services] {ShipmentsPath( map )} not read: {e.Message}" );
		}
	}

	private void SaveShipments()
	{
		if ( shipmentsMap is null ) return;
		try
		{
			var json = new JsonObject
			{
				["Shipments"] = new JsonArray( shipments.Values.OrderBy( s => s.Created ).Select( s => (JsonNode)new JsonObject
				{
					["Id"] = s.Id.ToString( "N" ), ["Store"] = s.Store, ["Site"] = s.Site, ["Title"] = s.Title, ["Units"] = s.Units,
					["Door"] = new JsonArray( s.Door.x, s.Door.y, s.Door.z ), ["Pay"] = s.Pay, ["Created"] = s.Created
				} ).ToArray() )
			}.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
			FileSystem.Data.CreateDirectory( ShipmentsRoot );
			FileSystem.Data.WriteAllText( ShipmentsPath( shipmentsMap ), json );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.services] shipments not saved: {e.Message}" ); }
	}
}
