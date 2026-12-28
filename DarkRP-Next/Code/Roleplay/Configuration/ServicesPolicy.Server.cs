using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Services settings (<c>darkrp/services.json</c>): switches, vehicle wear and fuel, and the bounds of the garage, taxi and
/// courier services. Every field is optional; an unknown field or a value out of range rejects the whole file and the last
/// good settings stay. Fees owners set live in Business (<c>repair</c>, <c>refuel</c>, <c>fare</c>); this file holds what
/// the server owner decides: rates, ranges, timers and caps. Docs: Docs/Configuration/Services.md.
/// </summary>
internal sealed class ServicesPolicy
{
	internal static ServicesPolicy Defaults { get; } = new();

	/// <summary>Largest fare or pay (DrnServiceRules.MaxAmount).</summary>
	internal const int MaxAmount = 1_000_000;

	internal bool Enabled { get; private set; } = true;
	internal bool MechanicEnabled { get; private set; } = true;
	internal bool TaxiEnabled { get; private set; } = true;
	internal bool CourierEnabled { get; private set; } = true;
	/// <summary>Milliseconds between two requests from one player.</summary>
	internal int RequestIntervalMs { get; private set; } = 250;

	// ---- vehicle wear and fuel
	internal bool ConditionEnabled { get; private set; } = true;
	/// <summary>Impact speed (units/s) up to which a crash does no damage.</summary>
	internal int SafeImpactSpeed { get; private set; } = 400;
	/// <summary>Impact speed (units/s) that takes 100 condition at DamageScale 1.</summary>
	internal int FatalImpactSpeed { get; private set; } = 1400;
	/// <summary>Percent of the impact damage applied (50 = half).</summary>
	internal int DamagePercent { get; private set; } = 50;
	/// <summary>At or below this condition the vehicle limps.</summary>
	internal int BrokenAt { get; private set; } = 15;
	internal bool FuelEnabled { get; private set; } = true;
	/// <summary>Units a full tank lasts (120000 ≈ 30 minutes of steady driving).</summary>
	internal int UnitsPerTank { get; private set; } = 120_000;
	/// <summary>Top speed (mph) of a broken or empty vehicle.</summary>
	internal int LimpSpeed { get; private set; } = 12;

	// ---- garage
	/// <summary>The customer and their vehicle must be this close to the garage's mechanic post to ask.</summary>
	internal int GarageRange { get; private set; } = 700;
	/// <summary>A mechanic must be this close to the vehicle to do the work.</summary>
	internal int WorkRange { get; private set; } = 250;
	/// <summary>Seconds a garage request waits for a mechanic before it lapses.</summary>
	internal int RepairRequestSeconds { get; private set; } = 300;
	/// <summary>With no mechanic on duty, the NPC mechanic does the work at the type's base fee.</summary>
	internal bool NpcMechanic { get; private set; } = true;

	// ---- taxi
	/// <summary>Seconds a call waits for a driver before it lapses.</summary>
	internal int CallSeconds { get; private set; } = 180;
	/// <summary>Driver and customer must be this close to start the meter.</summary>
	internal int StartRange { get; private set; } = 250;
	/// <summary>The meter only runs while the customer stays this close to the driver.</summary>
	internal int RideRange { get; private set; } = 300;
	/// <summary>Driving needs the driver in a vehicle's driver seat.</summary>
	internal bool RequireVehicle { get; private set; } = true;
	internal int FarePerThousandUnits { get; private set; } = 20;
	internal int FarePerMinute { get; private set; } = 5;
	internal int MinFare { get; private set; } = 10;
	internal int MaxFare { get; private set; } = 1000;
	/// <summary>Fastest believable movement (units/s); faster samples (teleports) are not metered.</summary>
	internal int MaxRideSpeed { get; private set; } = 2500;
	/// <summary>A started fare ends by itself after this many minutes.</summary>
	internal int MaxRideMinutes { get; private set; } = 30;

	// ---- courier
	/// <summary>Couriers take parcels within this range of the depot dispatcher.</summary>
	internal int DepotRange { get; private set; } = 300;
	/// <summary>The courier hands over within this range of the recipient.</summary>
	internal int HandoverRange { get; private set; } = 150;
	/// <summary>Recipient doors this close to or this far from the depot are not chosen.</summary>
	internal int MinDistance { get; private set; } = 1500;
	internal int MaxDistance { get; private set; } = 20_000;
	/// <summary>Pay per parcel: base plus a per-1000-units rate on the depot-to-door distance, within Min..Max.
	/// Recipients are NPCs, so this money enters the economy; Business's "delivery" fee does not change it.</summary>
	internal int BasePay { get; private set; } = 40;
	internal int PayPerThousandUnits { get; private set; } = 12;
	internal int MinPay { get; private set; } = 20;
	internal int MaxPay { get; private set; } = 400;
	/// <summary>Fastest believable courier speed (units/s): a parcel can't be handed over sooner than distance / speed.</summary>
	internal int MaxCourierSpeed { get; private set; } = 1200;
	/// <summary>Seconds before an undelivered parcel returns to the depot unpaid.</summary>
	internal int ParcelSeconds { get; private set; } = 900;

	/// <summary>Shipments (Stores' wholesale stock as a crate): off makes Stores restock at once. The shipping fee is
	/// ShipmentBaseFee plus ShipmentFeePerUnit per unit, at most ShipmentMaxFee; Stores adds it to the wholesale charge and
	/// the courier company is credited it on delivery.</summary>
	internal bool ShipmentsEnabled { get; private set; } = true;
	internal int ShipmentBaseFee { get; private set; } = 30;
	internal int ShipmentFeePerUnit { get; private set; } = 2;
	internal int ShipmentMaxFee { get; private set; } = 400;
	/// <summary>The cars parked at van posts, by the post's company. "" = that company gets no parked cars.</summary>
	internal string MechanicCarPrefab { get; private set; } = "prefabs/drn/vehicles/service_van.prefab";
	internal string TaxiCarPrefab { get; private set; } = "prefabs/drn/vehicles/taxi.prefab";
	internal string CourierCarPrefab { get; private set; } = "prefabs/drn/vehicles/box_truck.prefab";
	/// <summary>Seconds a van-post car may stand away from its post with nobody driving before it is parked back there.</summary>
	internal int VanReturnSeconds { get; private set; } = 120;

	private static bool Bool( JsonElement value, string name ) =>
		value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw new JsonException( $"{name} must be true or false." );

	private static int Int( JsonElement value, string name, int min, int max ) =>
		value.ValueKind == JsonValueKind.Number && value.TryGetInt32( out var v ) && v >= min && v <= max ? v
		: throw new JsonException( $"{name} must be a whole number from {min} to {max}." );

	private static string CarPrefab( JsonElement value, string name )
	{
		var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
		if ( text == "" ) return "";
		if ( text is not { Length: >= 8 and <= 160 } || !text.EndsWith( ".prefab", StringComparison.Ordinal ) || text.Contains( ".." ) )
			throw new JsonException( $"{name} must be a lowercase prefab path such as prefabs/drn/vehicles/taxi.prefab, or empty for none." );
		foreach ( var c in text )
			if ( c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '/' or '.' or '-') )
				throw new JsonException( $"{name} must be a lowercase prefab path such as prefabs/drn/vehicles/taxi.prefab, or empty for none." );
		return text;
	}

	internal static ServicesPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException( "Expected an object." );
		var p = new ServicesPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var f in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( f.Name ) ) throw new JsonException( $"Duplicate field {f.Name}." );
			var v = f.Value;
			var n = f.Name;
			switch ( n )
			{
				case nameof( Enabled ): p.Enabled = Bool( v, n ); break;
				case nameof( MechanicEnabled ): p.MechanicEnabled = Bool( v, n ); break;
				case nameof( TaxiEnabled ): p.TaxiEnabled = Bool( v, n ); break;
				case nameof( CourierEnabled ): p.CourierEnabled = Bool( v, n ); break;
				case nameof( RequestIntervalMs ): p.RequestIntervalMs = Int( v, n, 0, 5000 ); break;
				case nameof( ConditionEnabled ): p.ConditionEnabled = Bool( v, n ); break;
				case nameof( SafeImpactSpeed ): p.SafeImpactSpeed = Int( v, n, 0, 10_000 ); break;
				case nameof( FatalImpactSpeed ): p.FatalImpactSpeed = Int( v, n, 1, 20_000 ); break;
				case nameof( DamagePercent ): p.DamagePercent = Int( v, n, 0, 1000 ); break;
				case nameof( BrokenAt ): p.BrokenAt = Int( v, n, 0, 99 ); break;
				case nameof( FuelEnabled ): p.FuelEnabled = Bool( v, n ); break;
				case nameof( UnitsPerTank ): p.UnitsPerTank = Int( v, n, 1000, 10_000_000 ); break;
				case nameof( LimpSpeed ): p.LimpSpeed = Int( v, n, 5, 150 ); break;
				case nameof( GarageRange ): p.GarageRange = Int( v, n, 64, 5000 ); break;
				case nameof( WorkRange ): p.WorkRange = Int( v, n, 32, 2000 ); break;
				case nameof( RepairRequestSeconds ): p.RepairRequestSeconds = Int( v, n, 10, 3600 ); break;
				case nameof( NpcMechanic ): p.NpcMechanic = Bool( v, n ); break;
				case nameof( CallSeconds ): p.CallSeconds = Int( v, n, 10, 3600 ); break;
				case nameof( StartRange ): p.StartRange = Int( v, n, 32, 2000 ); break;
				case nameof( RideRange ): p.RideRange = Int( v, n, 32, 2000 ); break;
				case nameof( RequireVehicle ): p.RequireVehicle = Bool( v, n ); break;
				case nameof( FarePerThousandUnits ): p.FarePerThousandUnits = Int( v, n, 0, 10_000 ); break;
				case nameof( FarePerMinute ): p.FarePerMinute = Int( v, n, 0, 10_000 ); break;
				case nameof( MinFare ): p.MinFare = Int( v, n, 0, MaxAmount ); break;
				case nameof( MaxFare ): p.MaxFare = Int( v, n, 1, MaxAmount ); break;
				case nameof( MaxRideSpeed ): p.MaxRideSpeed = Int( v, n, 100, 20_000 ); break;
				case nameof( MaxRideMinutes ): p.MaxRideMinutes = Int( v, n, 1, 240 ); break;
				case nameof( DepotRange ): p.DepotRange = Int( v, n, 64, 5000 ); break;
				case nameof( HandoverRange ): p.HandoverRange = Int( v, n, 32, 1000 ); break;
				case nameof( MinDistance ): p.MinDistance = Int( v, n, 0, 100_000 ); break;
				case nameof( MaxDistance ): p.MaxDistance = Int( v, n, 1, 200_000 ); break;
				case nameof( BasePay ): p.BasePay = Int( v, n, 0, MaxAmount ); break;
				case nameof( PayPerThousandUnits ): p.PayPerThousandUnits = Int( v, n, 0, 10_000 ); break;
				case nameof( MinPay ): p.MinPay = Int( v, n, 0, MaxAmount ); break;
				case nameof( MaxPay ): p.MaxPay = Int( v, n, 1, MaxAmount ); break;
				case nameof( MaxCourierSpeed ): p.MaxCourierSpeed = Int( v, n, 100, 20_000 ); break;
				case nameof( ParcelSeconds ): p.ParcelSeconds = Int( v, n, 30, 7200 ); break;
				case nameof( ShipmentsEnabled ): p.ShipmentsEnabled = Bool( v, n ); break;
				case nameof( ShipmentBaseFee ): p.ShipmentBaseFee = Int( v, n, 0, MaxAmount ); break;
				case nameof( ShipmentFeePerUnit ): p.ShipmentFeePerUnit = Int( v, n, 0, 10_000 ); break;
				case nameof( ShipmentMaxFee ): p.ShipmentMaxFee = Int( v, n, 0, MaxAmount ); break;
				case nameof( MechanicCarPrefab ): p.MechanicCarPrefab = CarPrefab( v, n ); break;
				case nameof( TaxiCarPrefab ): p.TaxiCarPrefab = CarPrefab( v, n ); break;
				case nameof( CourierCarPrefab ): p.CourierCarPrefab = CarPrefab( v, n ); break;
				case nameof( VanReturnSeconds ): p.VanReturnSeconds = Int( v, n, 10, 3600 ); break;
				default: throw new JsonException( $"Unknown services field {n}." );
			}
		}
		if ( p.FatalImpactSpeed <= p.SafeImpactSpeed ) throw new JsonException( "FatalImpactSpeed must be above SafeImpactSpeed." );
		if ( p.MinFare > p.MaxFare ) throw new JsonException( "MinFare must not be above MaxFare." );
		if ( p.MinPay > p.MaxPay ) throw new JsonException( "MinPay must not be above MaxPay." );
		if ( p.MinDistance >= p.MaxDistance ) throw new JsonException( "MinDistance must be below MaxDistance." );
		if ( p.ShipmentBaseFee > p.ShipmentMaxFee ) throw new JsonException( "ShipmentBaseFee must not be above ShipmentMaxFee." );
		return p;
	}
}

/// <summary>Scene-local reader for <c>darkrp/services.json</c>. Publishes only complete, valid replacements.</summary>
internal sealed class ServicesConfig
{
	internal const string Path = "darkrp/services.json";
	internal ServicesPolicy Current { get; private set; } = ServicesPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				Current = ServicesPolicy.Defaults;
				error = null;
				return true;
			}
			Current = ServicesPolicy.Parse( data.ReadAllText( Path ) );
			error = null;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} Services settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. Services settings unchanged."; }
		return false;
	}
}
