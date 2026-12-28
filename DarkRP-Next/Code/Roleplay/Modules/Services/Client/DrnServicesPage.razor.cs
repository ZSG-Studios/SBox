using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Services page (rail id "services", found by DrnMenuPageHost by name). Reads GameManager.LocalServices, which
/// the host pushes when it changes, and acts through the GameManager.Request* service calls; the host checks duty, role,
/// range and money and answers on ServiceResultReply. One request at a time; the answer shows for a few seconds as
/// the subtitle of the card it came from, so nothing on the page moves.
/// </summary>
public partial class DrnServicesPage
{
	private const double ReplySeconds = 6;
	private const double LoadSeconds = 6;

	/// <summary>Set by DrnMenuPageHost: switch to another rail id (here "jobs", where company openings are).</summary>
	[Parameter] public Action<string> Navigate { get; set; }

	private bool started;
	private bool loaded;
	private bool failed;
	private double loadSince;
	private int devRevision;

	private Guid pending;
	private string pendingKey;
	private double pendingSince;

	public DrnServicesPage() => AddClass( "drn-services-page" );

#if !SERVER
	private static DrnServicesState State => GameManager.LocalServices;
#else
	private static DrnServicesState State => DrnServicesState.Empty;
#endif

	private bool Busy => pending != Guid.Empty;

	private DrnPage.Status PageState =>
		DrnDevPageState.For( "services" ) == DrnDevPageState.Forced.Error ? DrnPage.Status.Error
		: DrnDevPageState.For( "services" ) == DrnDevPageState.Forced.Loading ? DrnPage.Status.Loading
		: Connection.Local is null || GameManager.Current is null || failed ? DrnPage.Status.Error
		: !loaded ? DrnPage.Status.Loading
		: DrnPage.Status.Ready;

	private string StateTitle => PageState switch
	{
		DrnPage.Status.Error when Connection.Local is null => "Not connected",
		DrnPage.Status.Error => "Services didn't load",
		_ => null,
	};

	private string StateDetail => PageState switch
	{
		DrnPage.Status.Error when Connection.Local is null => "Join a server to use taxis, garages and couriers.",
		DrnPage.Status.Error => "The server didn't answer.",
		_ => null,
	};

	private string DutyLine
	{
		get
		{
			var kinds = State.Places.Where( p => p.OnDuty ).Select( p => p.Kind ).Distinct().ToList();
			if ( kinds.Count == 0 ) return null;
			return "On duty: " + string.Join( ", ", kinds.Select( DutyName ) );
		}
	}

	private static string DutyName( DrnServiceKind kind ) => kind switch
	{
		DrnServiceKind.Taxi => "taxi driver",
		DrnServiceKind.Mechanic => "mechanic",
		DrnServiceKind.Courier => "courier",
		_ => "service",
	};

	private static bool OnDuty( DrnServiceKind kind ) => State.Places.Any( p => p.Kind == kind && p.OnDuty );

	// ------------------------------------------------------------------ requests

	private void Reload()
	{
		devRevision = DrnDevPageState.Revision;
		// A forced state sends nothing (rp_dev_page_state services).
		if ( DrnDevPageState.For( "services" ) != DrnDevPageState.Forced.None ) return;
		failed = false;
		loadSince = RealTime.NowDouble;
		Subscribe();
		GameManager.RequestServices();
	}

	private void Send( string key, Action<Guid> request )
	{
		if ( Busy ) return;
		Subscribe();
		pending = Guid.NewGuid();
		pendingKey = key;
		pendingSince = RealTime.NowDouble;
		request( pending );
	}

	private void Receive( Guid request, DrnServiceAction action, DrnServiceRefusal refusal, string detail )
	{
		if ( request == Guid.Empty || request != pending ) return;
		pending = Guid.Empty;
		pendingKey = null;
		var good = refusal == DrnServiceRefusal.None;
		var money = good && !string.IsNullOrWhiteSpace( detail ) && action is DrnServiceAction.FareEnd
			or DrnServiceAction.RepairRequest or DrnServiceAction.RepairDo or DrnServiceAction.CourierDeliver;
		DrnNotify.Show( !good ? DrnNotifyKind.Warning : money ? DrnNotifyKind.Money : DrnNotifyKind.Success,
			good ? DoneText( action, detail ) : DrnServiceText.Reason( refusal ), key: "services" );
	}

	private static string DoneText( DrnServiceAction action, string detail )
	{
		var amount = string.IsNullOrWhiteSpace( detail ) ? "" : $" {detail}";
		return action switch
		{
			DrnServiceAction.TaxiCall => "Taxi called. A driver will accept it here.",
			DrnServiceAction.TaxiCancel => "Cancelled.",
			DrnServiceAction.TaxiAccept => "Accepted. Drive to the pickup.",
			DrnServiceAction.FareStart => "Meter running.",
			DrnServiceAction.FareEnd => $"Fare ended.{amount}",
			DrnServiceAction.RepairRequest => string.IsNullOrWhiteSpace( detail ) ? "Asked. A mechanic will take it." : $"Done.{amount}",
			DrnServiceAction.RepairCancel => "Cancelled.",
			DrnServiceAction.RepairAccept => "Accepted. Go to the vehicle.",
			DrnServiceAction.RepairDo => $"Work done.{amount}",
			DrnServiceAction.CourierTake => "Parcel taken. The address is below.",
			DrnServiceAction.CourierCancel => "Parcel handed back.",
			DrnServiceAction.CourierDeliver => $"Delivered.{amount}",
			_ => "Done.",
		};
	}

	// ------------------------------------------------------------------ text

	private static string Name( string name ) => string.IsNullOrWhiteSpace( name ) ? "Someone" : name;

	private static string Here( Vector3 target )
	{
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return null;
		var me = pawn.WorldPosition;
		var text = DrnMedicalRules.Directions( me.x, me.y, me.z, target.x, target.y, target.z );
		return string.IsNullOrEmpty( text ) ? null : text;
	}

	private static string Join( params string[] parts ) => string.Join( " · ", parts.Where( p => !string.IsNullOrWhiteSpace( p ) ) );

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static string CallTitle( DrnTaxiCall call ) => call.Stage switch
	{
		DrnTaxiStage.Waiting => "Waiting for a driver",
		DrnTaxiStage.Accepted => $"{Name( call.DriverName )} is on the way",
		_ => $"Riding with {Name( call.DriverName )}",
	};

	private static string CallDetail( DrnTaxiCall call ) => call.Stage == DrnTaxiStage.Riding
		? $"Fare so far {DrnFormat.Money( call.Fare )}"
		: Join( $"Base fare {DrnFormat.Money( call.BaseFee )}", call.Stage == DrnTaxiStage.Waiting ? "Stay near the pickup" : null );

	private static string DrivingDetail( DrnTaxiCall fare ) => fare.Stage == DrnTaxiStage.Riding
		? $"Meter {DrnFormat.Money( fare.Fare )}"
		: Join( Here( fare.Pickup ), "Start the fare with them beside your vehicle" );

	private static string OpenCallDetail( DrnTaxiCall call ) =>
		Join( Here( call.Pickup ), $"Base fare {DrnFormat.Money( call.BaseFee )}", Waited( call.Created ) );

	private static string Waited( long created )
	{
		var seconds = Now - created;
		return seconds > 0 ? $"waiting {DrnFormat.Duration( seconds )}" : null;
	}

	private static string TaxiOffer
	{
		get
		{
			var taxis = State.Places.Where( p => p.Kind == DrnServiceKind.Taxi ).ToList();
			if ( taxis.Count == 0 ) return "No taxi company on this map";
			return taxis.Any( p => p.Staffing == DrnBusinessStaffing.Staff ) ? "A driver is on duty" : "No driver on duty right now";
		}
	}

	private static string WorkName( string work ) => work == "refuel" ? "Refuel" : "Repair";
	private static string WorkIcon( string work ) => work == "refuel" ? "local_gas_station" : "build";

	private static string RepairTitle( DrnRepairJob job ) => job.Stage == DrnRepairStage.Waiting
		? $"{WorkName( job.Work )}: waiting for a mechanic"
		: $"{WorkName( job.Work )}: {Name( job.MechanicName )} is on it";

	private static string RepairDetail( DrnRepairJob job ) => Join( job.Vehicle, DrnFormat.Money( job.Price ) );

	private static string WorkingDetail( DrnRepairJob job ) => Join( job.Vehicle, Here( job.Position ), DrnFormat.Money( job.Price ) );

	private static string OpenRepairDetail( DrnRepairJob job ) => Join( job.Vehicle, DrnFormat.Money( job.Price ), Waited( job.Created ) );

	private static string GarageDetail( string work )
	{
		var garage = Nearest( DrnServiceKind.Mechanic );
		if ( garage is null ) return "No garage on this map";
		var what = work == "refuel" ? "Fill the tank" : "Fix damage";
		return Join( what, $"at {garage.Value.Name}", garage.Value.Staffing == DrnBusinessStaffing.Closed ? "closed" : null );
	}

	private static string CourierSubtitle => OnDuty( DrnServiceKind.Courier )
		? "Take a parcel at the depot, then hand it over at the door"
		: "Couriers deliver parcels for a courier company";

	private static string CourierOffer
	{
		get
		{
			var depot = Nearest( DrnServiceKind.Courier );
			if ( depot is null ) return "No courier depot on this map";
			if ( !OnDuty( DrnServiceKind.Courier ) ) return "Join a courier company and go on duty first";
			return Join( $"At {depot.Value.Name}", Here( depot.Value.Position ) );
		}
	}

	private static string ParcelDetail( DrnCourierParcel parcel )
	{
		var now = Now;
		var ready = parcel.ReadyAt > now ? $"hand over in {DrnFormat.Duration( parcel.ReadyAt - now )}" : null;
		var expires = parcel.Expires > now ? $"expires in {DrnFormat.Duration( parcel.Expires - now )}" : "expired";
		return Join( parcel.Address, Here( parcel.Drop ), DrnFormat.Money( parcel.Pay ), ready ?? expires );
	}

	private static DrnServicePlace? Nearest( DrnServiceKind kind )
	{
		var pawn = Player.FindLocalPlayer();
		var places = State.Places.Where( p => p.Kind == kind );
		if ( !pawn.IsValid() ) return places.Cast<DrnServicePlace?>().FirstOrDefault();
		var me = pawn.WorldPosition;
		return places.OrderBy( p => p.Position.DistanceSquared( me ) ).Cast<DrnServicePlace?>().FirstOrDefault();
	}

	private static string KindIcon( DrnServiceKind kind ) => kind switch
	{
		DrnServiceKind.Taxi => "local_taxi",
		DrnServiceKind.Mechanic => "car_repair",
		DrnServiceKind.Courier => "local_shipping",
		_ => "storefront",
	};

	private static string PlaceDetail( DrnServicePlace place ) => Join( DrnServiceText.KindName( place.Kind ), Here( place.Position ) );

	private static string StaffingText( DrnServicePlace place ) => place.Staffing switch
	{
		DrnBusinessStaffing.Staff => "Staffed",
		DrnBusinessStaffing.Grace => "Staffed",
		DrnBusinessStaffing.Npc => "Open",
		_ => "Closed",
	};

	private static DrnBadge.Tone StaffingTone( DrnServicePlace place ) => place.Staffing switch
	{
		DrnBusinessStaffing.Staff or DrnBusinessStaffing.Grace => DrnBadge.Tone.Success,
		DrnBusinessStaffing.Npc => DrnBadge.Tone.Neutral,
		_ => DrnBadge.Tone.Warning,
	};

	// ------------------------------------------------------------------ lifecycle

	public override void Tick()
	{
		base.Tick();
		if ( !started && GameManager.Current is not null && Connection.Local is not null )
		{
			started = true;
			Reload();
		}
		if ( started && devRevision != DrnDevPageState.Revision ) Reload();
		// The host may have pushed before this page opened.
		if ( !loaded && !ReferenceEquals( State, DrnServicesState.Empty ) ) loaded = true;
		var now = RealTime.NowDouble;
		if ( started && !loaded && !failed && now - loadSince > LoadSeconds ) failed = true;
		if ( Busy && now - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			pendingKey = null;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the server. Try again.", key: "services" );
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( State );
		hash.Add( pendingKey );
		hash.Add( Navigate != null );
		// Directions and countdowns change as the player moves and time passes.
		if ( Player.FindLocalPlayer() is { } pawn && pawn.IsValid() )
			hash.Add( ((int)(pawn.WorldPosition.x / 200), (int)(pawn.WorldPosition.y / 200)) );
		hash.Add( (long)RealTime.NowDouble );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.ServiceResultReply += Receive;
		GameManager.LocalServicesChanged += Changed;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.ServiceResultReply -= Receive;
		GameManager.LocalServicesChanged -= Changed;
#endif
	}

	private void Changed()
	{
		loaded = true;
		failed = false;
		StateHasChanged();
	}
}
