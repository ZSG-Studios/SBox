using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// A service NPC's screen inside <see cref="DrnServiceDeskOverlay"/> (Docs/Business-Plan.md section 3). Shows the desk
/// the host sent with <c>ServiceDeskOpened</c>. Mechanic: the vehicle's gauges and the price of Repair and Refuel; with a
/// mechanic on duty the request waits for them and is charged when done, otherwise the NPC charges and works at once.
/// Dispatcher: the courier's parcel, or Take. Buttons are the ordinary Services requests, answered by
/// <c>ServiceResultReply</c>; after a success the screen asks the host to open the NPC again for fresh prices.
/// </summary>
public partial class DrnServiceDeskScreen
{
	private const double ReplySeconds = 6;
	// The host paces requests; reopen a moment after the action so the refresh isn't dropped.
	private const double ReopenDelay = 0.6;

	/// <summary>The NPC as the host opened it.</summary>
	[Parameter] public DrnServiceDesk Desk { get; set; }
	/// <summary>Close the overlay (Close button).</summary>
	[Parameter] public Action Closed { get; set; }

	private Guid pending;
	private string pendingKey;
	private double pendingSince;
	private double reopenAt;

	public DrnServiceDeskScreen() => AddClass( "drn-service-desk-screen" );

#if !SERVER
	private static DrnServicesState State => GameManager.LocalServices;
#else
	private static DrnServicesState State => DrnServicesState.Empty;
#endif

	private bool Busy => pending != Guid.Empty;
	private bool HasVehicle => !string.IsNullOrEmpty( Desk.Vehicle );
	private bool StaffOnDuty => Desk.Staffing is DrnBusinessStaffing.Staff or DrnBusinessStaffing.Grace;

	private string Title => !string.IsNullOrWhiteSpace( Desk.Title ) ? Desk.Title : DrnServicePost.DefaultTitle( Desk.Kind );

	private string Subtitle => Desk.Kind switch
	{
		DrnServicePostKind.Mechanic when HasVehicle => Desk.Vehicle,
		DrnServicePostKind.Mechanic => "Bring a vehicle you own or drive to the garage",
		_ when Desk.OnDuty => "Deliver a parcel to a door in the city",
		_ => "Couriers on duty take parcels here",
	};

	private static string Name( string name ) => string.IsNullOrWhiteSpace( name ) ? "someone" : name;
	private static string Percent( float value ) => $"{(int)MathF.Round( Math.Clamp( value, 0f, 100f ) )}%";

	private static DrnBadge.Tone Tone( float value ) => value switch
	{
		<= 15f => DrnBadge.Tone.Danger,
		<= 30f => DrnBadge.Tone.Warning,
		_ => DrnBadge.Tone.Success,
	};

	private string WorkDetail( int price, string what ) => price switch
	{
		< 0 when !HasVehicle => "No vehicle here",
		< 0 => "Not offered right now",
		0 => "Not needed",
		_ when StaffOnDuty => $"{what} · a mechanic does it, you pay when done",
		_ => $"{what} · done at once",
	};

	private string WorkButton( string work, int price ) =>
		pendingKey == work ? "Waiting…" : price <= 0 ? "Pay" : StaffOnDuty ? $"Ask · {DrnFormat.Money( price )}" : $"Pay {DrnFormat.Money( price )}";

	private static string MineTitle( DrnRepairJob job ) => job.Stage == DrnRepairStage.Waiting
		? $"{(job.Work == "refuel" ? "Refuel" : "Repair")}: waiting for a mechanic"
		: $"{(job.Work == "refuel" ? "Refuel" : "Repair")}: {Name( job.MechanicName )} is on it";

	private string TakeDetail => Desk.OnDuty
		? $"Pays {DrnFormat.Money( Desk.PayMin )}–{DrnFormat.Money( Desk.PayMax )} by distance"
		: "Join the courier company in Jobs and go on duty first";

	private string CollectTitle => Desk.Shipments == 1 ? "Collect a shipment for your store" : $"Collect {Desk.Shipments} shipments for your store";

	private static string ParcelDetail( DrnCourierParcel parcel )
	{
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var when = parcel.ReadyAt > now ? $"hand over in {DrnFormat.Duration( parcel.ReadyAt - now )}"
			: parcel.Expires > now ? $"expires in {DrnFormat.Duration( parcel.Expires - now )}" : "expired";
		return string.Join( " · ", parcel.Address, DrnFormat.Money( parcel.Pay ), when );
	}

	// ------------------------------------------------------------------ requests

	private void Work( string work ) => Send( work, r => GameManager.RequestRepair( Desk.Business, work, r ) );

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
		var money = good && !string.IsNullOrWhiteSpace( detail ) && (action == DrnServiceAction.CourierDeliver
			|| action == DrnServiceAction.RepairRequest && !StaffOnDuty);
		DrnNotify.Show( !good ? DrnNotifyKind.Warning : money ? DrnNotifyKind.Money : DrnNotifyKind.Success,
			good ? DoneText( action, detail ) : DrnServiceText.Reason( refusal ), key: "services" );
		if ( good ) reopenAt = RealTime.NowDouble + ReopenDelay;
	}

	private string DoneText( DrnServiceAction action, string detail )
	{
		var paid = string.IsNullOrWhiteSpace( detail ) ? "" : $" {detail}";
		return action switch
		{
			DrnServiceAction.RepairRequest when StaffOnDuty => $"Asked. A mechanic will take it; you pay{paid} when done.",
			DrnServiceAction.RepairRequest => $"Done. Paid{paid}.",
			DrnServiceAction.RepairCancel => "Cancelled.",
			DrnServiceAction.CourierTake when string.IsNullOrWhiteSpace( detail ) => "Shipment collected. Take it to your store's door and hand it over.",
			DrnServiceAction.CourierTake => $"Parcel taken. It pays{paid}. The address is in Services.",
			DrnServiceAction.CourierCancel => "Parcel handed back.",
			DrnServiceAction.CourierDeliver => string.IsNullOrWhiteSpace( detail ) ? "Handed over." : $"Handed over. Paid{paid}.",
			_ => "Done.",
		};
	}

	// Ask the host for a fresh desk (gauges, prices); it arrives through ServiceDeskOpened and replaces Desk.
	private void Reopen()
	{
		reopenAt = 0;
		GameManager.RequestServiceUse( Desk.Post, Guid.NewGuid() );
	}

	private void Close() => Closed?.Invoke();

	public override void Tick()
	{
		base.Tick();
		var now = RealTime.NowDouble;
		if ( Busy && now - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			pendingKey = null;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer. Check your vehicle or parcel before trying again.", key: "services" );
		}
		if ( reopenAt > 0 && now >= reopenAt ) Reopen();
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( Desk );
		hash.Add( State.MyRepair );
		hash.Add( State.Parcel );
		hash.Add( pendingKey );
		hash.Add( State.Parcel is null ? 0 : (long)RealTime.NowDouble );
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
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.ServiceResultReply -= Receive;
#endif
	}
}
