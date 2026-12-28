// Services host order (GameManager.Services.Server.cs, read as source): who may act, in which order, and that money
// moves only through Business with a receipt fixed per job. Services' list in services-handover.md, "For QA".
static class HostOrder
{
	internal static void Run( Action<bool, string> check )
	{
		var host = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "GameManager.Services.Server.cs" ) ).ReplaceLineEndings( "\n" );
		string Body( string signature )
		{
			var start = host.IndexOf( signature, StringComparison.Ordinal );
			if ( start < 0 ) return "";
			var end = host.IndexOf( "\n\t}", start, StringComparison.Ordinal );
			return end < 0 ? host[start..] : host[start..end];
		}
		bool InOrderText( string text, params string[] steps )
		{
			var at = 0;
			foreach ( var step in steps ) { var i = text.IndexOf( step, at, StringComparison.Ordinal ); if ( i < 0 ) return false; at = i + step.Length; }
			return true;
		}
		void InOrder( string text, string label, params string[] steps )
		{
			var at = 0;
			foreach ( var step in steps )
			{
				var i = text.IndexOf( step, at, StringComparison.Ordinal );
				if ( i < 0 ) { check( false, $"{label}: missing or out of order: {step}" ); return; }
				at = i + step.Length;
			}
			check( true, label );
		}

		InOrder( Body( "internal void ServiceActOnHost(" ), "host: dedicated host only, per-caller pacing, then services on, Business ready and the caller's own live pawn before any action",
			"if ( caller is null || !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return;",
			"if ( serviceNextRequest.TryGetValue( caller.Id, out var next ) && now < next )", "DrnServiceRefusal.TooSoon",
			"serviceNextRequest[caller.Id] = now + ServicesSettings.RequestIntervalMs / 1000d;",
			"!ServicesSettings.Enabled ? DrnServiceRefusal.Disabled", "!Businesses.Available ? DrnServiceRefusal.Unavailable",
			"ServicePawn( caller ) is not { } pawn ? DrnServiceRefusal.NotAlive", "action switch",
			"catch ( Exception e )", "refusal = DrnServiceRefusal.Unavailable;", "SendServiceResult( caller, request, action, refusal, detail );" );
		check( Body( "private static bool Serving(" ).Contains( "Businesses.IsOnDuty( actor, business ) && Businesses.Can( actor, business, DrnBusinessPermission.Serve )" ),
			"serving means on duty with the Serve permission" );
		check( Body( "private static Guid ServiceReceipt(" ).Contains( "BusinessPayouts.Receipt( $\"services/{purpose}/{job:N}\" )" ),
			"receipts are derived from the job id, so a retry never pays twice" );

		InOrder( Body( "private DrnServiceRefusal TaxiAcceptOnHost(" ), "taxi accept: the call exists, not your own, still waiting, one job each, then on duty with Serve",
			"if ( call.Customer == caller ) return DrnServiceRefusal.OwnJob;", "if ( call.Stage != DrnTaxiStage.Waiting ) return DrnServiceRefusal.Taken;",
			"c.Driver == caller || c.Customer == caller ) ) return DrnServiceRefusal.AlreadyActive;", "if ( company is null || !Serving( caller, company ) )",
			"call.Driver = caller;" );
		InOrder( Body( "private DrnServiceRefusal FareStartOnHost(" ), "fare start needs Serve for the call's company", "if ( !Serving( caller, call.Business ) ) return DrnServiceRefusal.NotOnDuty;" );
		InOrder( Body( "private DrnServiceRefusal ChargeFare(" ), "the fare is paid through Business with the call's own receipt",
			"Businesses.PayService( call.Business, performer, call.Customer, fare, ServiceReceipt( \"fare\", call.Id ) )" );

		var request = Body( "private DrnServiceRefusal RepairRequestOnHost(" );
		InOrder( request, "repair request: one job each, the nearest garage within range, open, a vehicle, the owner's fee; staffed jobs wait for a mechanic",
			"if ( repairJobs.Values.Any( j => j.Customer == caller ) ) return DrnServiceRefusal.AlreadyActive;",
			"if ( post.Position.Distance( pawn.WorldPosition ) > range ) return DrnServiceRefusal.TooFar;", "{ Open: false } ) return DrnServiceRefusal.Closed;",
			"is not { } vehicle ) return DrnServiceRefusal.NoVehicle;", "Businesses.Fee( post.Business, work ) is not { } fee", "if ( price == 0 ) return DrnServiceRefusal.NothingToDo;",
			"if ( staffing == DrnBusinessStaffing.Staff )", "repairJobs[job.Id] = job;" );
		InOrder( request, "the NPC mechanic charges the type's template fee, never the owner's price, and pays before the work",
			"Businesses.TypeOf( post.Business ) is not { NpcFallback: true } type", "type.Service( work ) is not { } template || DrnServiceRules.TopUpPrice( template.Fee,",
			"Businesses.PayService( post.Business, null, caller, npcPrice, receipt )", "if ( paid != DrnServiceRefusal.None ) return paid;", "vehicle.Refuel(); else vehicle.Repair();" );
		InOrder( Body( "private DrnServiceRefusal RepairAcceptOnHost(" ), "repair accept: not your own, still waiting, one job each, on duty, then Serve",
			"if ( job.Customer == caller ) return DrnServiceRefusal.OwnJob;", "if ( job.Stage != DrnRepairStage.Waiting ) return DrnServiceRefusal.Taken;",
			"j.Mechanic == caller ) ) return DrnServiceRefusal.AlreadyActive;", "if ( !Businesses.IsOnDuty( caller, job.Business ) ) return DrnServiceRefusal.NotOnDuty;",
			"if ( !Serving( caller, job.Business ) ) return DrnServiceRefusal.NoPermission;", "job.Mechanic = caller;" );
		InOrder( Body( "private DrnServiceRefusal RepairDoOnHost(" ), "repair do: Serve, the vehicle still there and in reach, charge min(now, quoted) with the job's receipt, work only when paid",
			"if ( !Serving( caller, job.Business ) ) return DrnServiceRefusal.NotOnDuty;", "> ServicesSettings.WorkRange ) return DrnServiceRefusal.TooFar;",
			"var price = Math.Min( now, job.Quoted );", "if ( price <= 0 )",
			"Businesses.PayService( job.Business, caller, job.Customer, price, ServiceReceipt( job.Work, job.Id ) )",
			"if ( paid == DrnServiceRefusal.Unavailable ) return paid;", "if ( paid == DrnServiceRefusal.None )", "job.Vehicle.Refuel(); else job.Vehicle.Repair();" );

		InOrder( Body( "private DrnServiceRefusal CourierTakeOnHost(" ), "courier take: one parcel each, a depot in range, open, on duty, Serve, ledger ready, then a recipient",
			"if ( parcels.Values.Any( p => p.Courier == caller ) ) return DrnServiceRefusal.AlreadyActive;",
			"> ServicesSettings.DepotRange ) return DrnServiceRefusal.TooFar;", "{ Open: false } ) return DrnServiceRefusal.Closed;",
			"if ( !Businesses.IsOnDuty( caller, depot.Business ) ) return DrnServiceRefusal.NotOnDuty;", "if ( !Serving( caller, depot.Business ) ) return DrnServiceRefusal.NoPermission;",
			"if ( !Businesses.LedgerReady ) return DrnServiceRefusal.Unavailable;", "ReadyAt = now + DrnServiceRules.MinTravelSeconds(" );
		InOrder( Body( "private DrnServiceRefusal CourierDeliverOnHost(" ), "deliver: your parcel, its recipient, within HandoverRange, not before ReadyAt, on duty, then CreditService with the parcel's receipt",
			"p.Courier == caller ) is not { } parcel ) return DrnServiceRefusal.NoSuchJob;", "if ( parcel.Recipient.Id != post.Id ) return DrnServiceRefusal.NoSuchJob;",
			"> ServicesSettings.HandoverRange ) return DrnServiceRefusal.TooFar;", "if ( now < parcel.ReadyAt ) return DrnServiceRefusal.TooSoon;",
			"if ( !Businesses.IsOnDuty( caller, parcel.Business ) ) return DrnServiceRefusal.NotOnDuty;",
			"Businesses.CreditService( parcel.Business, caller, parcel.Pay, ServiceReceipt( \"delivery\", parcel.Id ) )",
			"if ( paid == DrnServiceRefusal.Unavailable ) return paid;", "parcels.Remove( parcel.Id );" );

		InOrder( Body( "private DrnServiceRefusal ServiceUseOnHost(" ), "Use on a service NPC: the post and its NPC exist and ServiceReaches passes before anything else",
			"is not { } post ) return DrnServiceRefusal.NoSuchJob;", "!npc.IsValid() ) return DrnServiceRefusal.NoSuchJob;",
			"if ( !ServiceReaches( pawn, npc ) ) return DrnServiceRefusal.TooFar;", "switch ( post.Kind )" );
		InOrder( host, "service reach: 200 units to the chest (50 up), and a sight line only the NPC may block",
			"internal const float ServiceUseReach = 200f, ServiceChestHeight = 50f;", "private bool ServiceReaches( Player pawn, GameObject npc )",
			"var chest = npc.WorldPosition + Vector3.Up * ServiceChestHeight;", "if ( !(distance <= ServiceUseReach) ) return false;",
			"Scene.Trace.Ray( eye, chest ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();", "return go.IsValid() && (go == npc ||" );
		var payments = System.Text.RegularExpressions.Regex.Matches( host, @"Businesses\.(PayService|CreditService)\(" ).Count;
		var receipted = System.Text.RegularExpressions.Regex.Matches( host, @"Businesses\.(PayService|CreditService)\([^;]*(ServiceReceipt\(|receipt \))" ).Count;
		check( payments >= 4 && payments == receipted, $"every Business payment carries a service receipt ({receipted} of {payments})" );

		// R-67: the activity counts only for a player who did the work and was paid.
		InOrder( Body( "private DrnServiceRefusal ChargeFare(" ), "R-67 fare: counted for the driver only after a settled payment, never for an unattended ride",
			"var performer = call.Driver is { } d && Serving( d, call.Business ) ? d : null;", "if ( result == DrnServiceRefusal.Unavailable ) return result;",
			"if ( result == DrnServiceRefusal.None && performer is not null ) DrnActivitiesHost.Record( performer, DrnActivityMetrics.Fare );" );
		InOrder( Body( "private DrnServiceRefusal RepairDoOnHost(" ), "R-67 repair: counted only for a paid repair by a mechanic, not a refuel",
			"if ( paid == DrnServiceRefusal.Unavailable ) return paid;", "if ( paid == DrnServiceRefusal.None )", "if ( job.Work == \"repair\" ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Repair );" );
		check( !Body( "private DrnServiceRefusal RepairRequestOnHost(" ).Contains( "DrnActivitiesHost" ), "R-67 the NPC mechanic counts for nobody" );

		// Company cars are Vehicles' job cars; Services only names the bays. The driver rule is checked in the Medical suite.
		var cars = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "GameManager.JobCars.cs" ) ).ReplaceLineEndings( "\n" );
		check( host.Contains( "internal const string ServiceVanTag = \"drn_service_van\";" ) && InOrderText( host, "SetJobCarBays( \"services\"", "post.Kind == DrnServicePostKind.Van", "new DrnJobCarBay( post.Id, post.Business", "ServiceVanTag" )
			&& InOrderText( cars, "go.Tags.Add( bay.Tag );", "go.NetworkSpawn();" ),
			"van: each van post parks one company car, tied to the post's business and tagged before it is networked" );
		check( Body( "internal void ReleaseServiceHooks()" ).Contains( "SetJobCarBays( \"services\", Array.Empty<DrnJobCarBay>() );" ),
			"van: the company cars go when Services releases its hooks" );

		// P-20: a resent or repeated delivery pays once. An uncertain credit keeps the parcel so the courier retries with
		// the same receipt (the ledger answers Repeated); once paid the parcel is gone, so a second hand-over is NoSuchJob.
		var shipments = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "Shipments.Server.cs" ) ).ReplaceLineEndings( "\n" );
		var start = shipments.IndexOf( "private DrnServiceRefusal CourierHandOverOnHost(", StringComparison.Ordinal );
		var handOver = start < 0 ? "" : shipments[start..shipments.IndexOf( "\n\t}", start, StringComparison.Ordinal )];
		InOrder( handOver, "shipment hand-over: your parcel, its shipment, at the door, not before ReadyAt, on duty, paid with the shipment's receipt, removed only after",
			"p.Courier == caller ) is not { } parcel ) return DrnServiceRefusal.NoSuchJob;", "if ( parcel.Shipment == Guid.Empty ) return CourierDeliverOnHost(",
			"> ServicesSettings.HandoverRange ) return DrnServiceRefusal.TooFar;", "if ( now < parcel.ReadyAt ) return DrnServiceRefusal.TooSoon;",
			"if ( !Businesses.IsOnDuty( caller, parcel.Business ) ) return DrnServiceRefusal.NotOnDuty;",
			"Businesses.CreditService( parcel.Business, caller, parcel.Pay, ServiceReceipt( \"shipment\", shipment.Id ) )",
			"if ( paid == DrnServiceRefusal.Unavailable ) return paid;", "parcels.Remove( parcel.Id );", "shipments.Remove( shipment.Id );", "SaveShipments();" );
		InOrder( handOver, "R-67 shipment: a paid delivery publishes its event, and counts here only when none was published",
			"if ( parcel.Pay > 0 && paid == DrnServiceRefusal.None )", "var published = false;",
			"ParcelDelivered( caller, ServiceReceipt( \"shipment\", shipment.Id ), before, ref published );",
			"if ( !published ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Delivery );" );
		check( System.Text.RegularExpressions.Regex.Matches( handOver, @"DrnActivitiesHost\.Record\(" ).Count == 1, "R-67 shipment: never counted a second time" );
		check( System.Text.RegularExpressions.Regex.Matches( handOver, @"Businesses\.CreditService\(" ).Count == 1 && !handOver.Contains( "Guid.NewGuid()" ),
			"shipment hand-over: one credit, never a fresh receipt" );
		InOrder( Body( "private DrnServiceRefusal CourierDeliverOnHost(" ), "delivery: the parcel goes only after a settled credit, and the activity counts only when paid",
			"if ( paid == DrnServiceRefusal.Unavailable ) return paid;", "parcels.Remove( parcel.Id );", "if ( paid == DrnServiceRefusal.None )", "var published = false;",
			"ParcelDelivered( caller, ServiceReceipt( \"delivery\", parcel.Id ), before, ref published );",
			"if ( !published ) DrnActivitiesHost.Record( caller, DrnActivityMetrics.Delivery );" );
		check( System.Text.RegularExpressions.Regex.Matches( Body( "private DrnServiceRefusal CourierDeliverOnHost(" ), @"DrnActivitiesHost\.Record\(" ).Count == 1, "delivery: never counted a second time" );
	}
}
