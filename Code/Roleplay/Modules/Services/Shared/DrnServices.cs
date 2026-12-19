using System.Globalization;

namespace DarkRPNext;

/// <summary>The three service businesses (Docs/Business-Plan.md §3): mechanic/garage, taxi company, courier company.</summary>
public enum DrnServiceKind : byte { None = 0, Mechanic = 1, Taxi = 2, Courier = 3 }

/// <summary>What a service NPC stands for.</summary>
public enum DrnServicePostKind : byte
{
	Mechanic = 1,
	Dispatcher = 2,
	Recipient = 3,
	/// <summary>Taxi office: a duty site only, no NPC.</summary>
	Office = 4,
	/// <summary>A company service van parked at the garage or depot (Settings' drivable drn.service_van, else the static model): no NPC, no duty site.</summary>
	Van = 5
}

/// <summary>One player action on a service. Every action is answered by <c>ServiceResultReply</c>.</summary>
public enum DrnServiceAction : byte
{
	None = 0,
	/// <summary>Customer: call a taxi to where you stand.</summary>
	TaxiCall = 1,
	/// <summary>Customer: cancel your waiting call. Driver: drop an accepted call before the fare starts.</summary>
	TaxiCancel = 2,
	/// <summary>Driver on duty: take a waiting call.</summary>
	TaxiAccept = 3,
	/// <summary>Driver: start the meter with the customer beside you.</summary>
	FareStart = 4,
	/// <summary>Driver or customer: stop the meter and charge the fare.</summary>
	FareEnd = 5,
	/// <summary>Customer: ask the garage to repair (text "repair") or refuel (text "refuel") your vehicle there.</summary>
	RepairRequest = 10,
	/// <summary>Customer: withdraw your waiting request. Mechanic: drop a job you accepted.</summary>
	RepairCancel = 11,
	/// <summary>Mechanic on duty: take a waiting request.</summary>
	RepairAccept = 12,
	/// <summary>Mechanic: do the work at the vehicle and charge the customer.</summary>
	RepairDo = 13,
	/// <summary>Courier on duty at the depot: take a parcel from the dispatcher.</summary>
	CourierTake = 20,
	/// <summary>Courier: hand the parcel back (no pay).</summary>
	CourierCancel = 21,
	/// <summary>Courier: hand the parcel to its recipient (Use on the recipient).</summary>
	CourierDeliver = 22,
	/// <summary>Use on a service NPC (mechanic, dispatcher, recipient): the host decides what it means.</summary>
	Use = 30
}

/// <summary>Why the host refused a service action. Show <see cref="DrnServiceText.Reason"/>.</summary>
public enum DrnServiceRefusal : byte
{
	None = 0,
	/// <summary>Services, businesses or money are unavailable right now.</summary>
	Unavailable = 1,
	/// <summary>This service is switched off on the server.</summary>
	Disabled = 2,
	/// <summary>Spawn first.</summary>
	NotAlive = 3,
	/// <summary>No such service business.</summary>
	NoBusiness = 4,
	/// <summary>Go on duty with this business first.</summary>
	NotOnDuty = 5,
	/// <summary>Your role can't do this.</summary>
	NoPermission = 6,
	/// <summary>Too far away (from the customer, the vehicle, the garage, the depot or the recipient).</summary>
	TooFar = 7,
	/// <summary>No vehicle of yours here.</summary>
	NoVehicle = 8,
	/// <summary>The vehicle needs no repair (or its tank is full).</summary>
	NothingToDo = 9,
	/// <summary>You already have a request, call, job or parcel.</summary>
	AlreadyActive = 10,
	/// <summary>No such call, job or parcel (it was cancelled, expired or finished).</summary>
	NoSuchJob = 11,
	/// <summary>Another driver or mechanic already took it.</summary>
	Taken = 12,
	/// <summary>Not enough cash and bank money.</summary>
	NotEnoughMoney = 13,
	/// <summary>The business is closed.</summary>
	Closed = 14,
	/// <summary>Too soon: the parcel can't have arrived yet, or a request came too fast.</summary>
	TooSoon = 15,
	/// <summary>No recipient doors are set up on this map.</summary>
	NoRecipients = 16,
	/// <summary>You can't serve yourself.</summary>
	OwnJob = 17,
	/// <summary>Driving needs a vehicle: sit in the driver's seat.</summary>
	NotDriving = 18,
	/// <summary>Business refused the payment (see the log).</summary>
	PaymentRefused = 19,
	/// <summary>The fare hasn't started.</summary>
	NotStarted = 20,
	/// <summary>Nobody can serve right now: no staff on duty and no NPC.</summary>
	NoStaff = 21
}

/// <summary>Where a taxi call stands.</summary>
public enum DrnTaxiStage : byte { Waiting = 0, Accepted = 1, Riding = 2 }

/// <summary>Where a garage job stands.</summary>
public enum DrnRepairStage : byte { Waiting = 0, Accepted = 1 }

/// <summary>A taxi call as the customer, the driver and the on-duty drivers see it. Pickup is where the customer called from.</summary>
public readonly record struct DrnTaxiCall( Guid Id, string Business, long Customer, string CustomerName, Vector3 Pickup,
	long Driver, string DriverName, DrnTaxiStage Stage, int BaseFee, float Metered, int Fare, long Created );

/// <summary>A garage job: Work is "repair" or "refuel"; Price is what the customer pays when it's done.</summary>
public readonly record struct DrnRepairJob( Guid Id, string Business, long Customer, string CustomerName, string Work,
	string Vehicle, Vector3 Position, int Price, long Mechanic, string MechanicName, DrnRepairStage Stage, long Created );

/// <summary>The local courier's parcel: who gets it, where their door is (for the menu map only), the pay, and when it
/// can be handed over at the earliest and expires (Unix seconds).</summary>
public readonly record struct DrnCourierParcel( Guid Id, string Business, string Recipient, string Address, Vector3 Drop,
	int Pay, long ReadyAt, long Expires );

/// <summary>A service place for the menu and map: the garage, the depot or the taxi office, with who serves now.</summary>
public readonly record struct DrnServicePlace( string Business, DrnServiceKind Kind, string Name, Vector3 Position,
	DrnBusinessStaffing Staffing, bool OnDuty );

/// <summary>Everything the local player's service screens need, pushed by the host when it changes.</summary>
public sealed record DrnServicesState(
	IReadOnlyList<DrnServicePlace> Places,
	DrnTaxiCall? MyCall,
	DrnTaxiCall? Driving,
	IReadOnlyList<DrnTaxiCall> OpenCalls,
	DrnRepairJob? MyRepair,
	DrnRepairJob? Working,
	IReadOnlyList<DrnRepairJob> OpenRepairs,
	DrnCourierParcel? Parcel )
{
	public static DrnServicesState Empty { get; } = new( Array.Empty<DrnServicePlace>(), null, null, Array.Empty<DrnTaxiCall>(),
		null, null, Array.Empty<DrnRepairJob>(), null );
}

/// <summary>
/// What a service NPC's screen shows, sent by the host when a player Uses the NPC. Mechanic: the vehicle at the garage
/// and the price of each job (-1: not offered, 0: not needed). Dispatcher: whether you're on duty and the pay range;
/// Shipments: Stores shipments waiting at the depot that the caller may collect for a store they are on duty at.
/// The screen's buttons are ordinary requests the host checks again.
/// </summary>
public readonly record struct DrnServiceDesk( Guid Npc, string Post, DrnServicePostKind Kind, string Business, string Title,
	string Vehicle, float Condition, float Fuel, int RepairPrice, int RefuelPrice, DrnBusinessStaffing Staffing, bool OnDuty,
	int PayMin, int PayMax, int Shipments = 0 );

/// <summary>Pure service maths, shared by host, dev session and tests. Amounts are whole dollars; distances world units.</summary>
public static class DrnServiceRules
{
	/// <summary>Largest single service charge.</summary>
	public const int MaxAmount = 1_000_000;

	/// <summary>
	/// A taxi fare: the business's base fee, plus <paramref name="perThousandUnits"/> for each 1000 units metered and
	/// <paramref name="perMinute"/> for each started minute, kept within <paramref name="min"/>..<paramref name="max"/>.
	/// Null for bad input.
	/// </summary>
	public static int? Fare( int baseFee, int perThousandUnits, int perMinute, int min, int max, double units, double seconds )
	{
		if ( baseFee < 0 || perThousandUnits < 0 || perMinute < 0 || min < 0 || max < min || max > MaxAmount
			|| !double.IsFinite( units ) || !double.IsFinite( seconds ) || units < 0 || seconds < 0 ) return null;
		var distancePart = Math.Ceiling( units / 1000d * perThousandUnits );
		var timePart = Math.Ceiling( seconds / 60d ) * perMinute;
		var total = baseFee + distancePart + timePart;
		return (int)Math.Clamp( total, min, max );
	}

	/// <summary>Courier pay for a parcel carried <paramref name="distance"/> units: base plus a per-1000-units rate, clamped.</summary>
	public static int? CourierPay( int basePay, int perThousandUnits, int min, int max, double distance )
	{
		if ( basePay < 0 || perThousandUnits < 0 || min < 0 || max < min || max > MaxAmount || !double.IsFinite( distance ) || distance < 0 ) return null;
		return (int)Math.Clamp( basePay + Math.Ceiling( distance / 1000d * perThousandUnits ), min, max );
	}

	/// <summary>
	/// The price of topping a 0–100 gauge (condition or fuel) up to full: the fee for a full job, pro rata to what is
	/// missing, at least 1. Zero when nothing is missing; null for bad input.
	/// </summary>
	public static int? TopUpPrice( int fullFee, float level )
	{
		if ( fullFee < 0 || fullFee > MaxAmount || !float.IsFinite( level ) ) return null;
		var missing = Math.Clamp( 100f - level, 0f, 100f );
		if ( missing < 0.5f ) return 0;
		return Math.Max( 1, (int)Math.Ceiling( fullFee * missing / 100d ) );
	}

	/// <summary>Condition points one impact takes: none at or below <paramref name="safe"/>, 100 at <paramref name="fatal"/>, times scale.</summary>
	public static float ImpactDamage( float speed, float safe, float fatal, float scale )
	{
		if ( !float.IsFinite( speed ) || !float.IsFinite( scale ) || scale <= 0 || fatal <= safe || speed <= safe ) return 0;
		return Math.Clamp( (speed - safe) / (fatal - safe) * 100f * scale, 0f, 100f );
	}

	/// <summary>Fuel percent used driving <paramref name="units"/> on a tank that lasts <paramref name="unitsPerTank"/>. 0 disables fuel.</summary>
	public static float FuelUsed( float units, float unitsPerTank ) =>
		!float.IsFinite( units ) || units <= 0 || !float.IsFinite( unitsPerTank ) || unitsPerTank <= 0 ? 0 : units / unitsPerTank * 100f;

	/// <summary>Seconds a parcel needs at least to travel <paramref name="distance"/> at <paramref name="maxSpeed"/> units/s (rounded up, at least 3).</summary>
	public static int MinTravelSeconds( float distance, float maxSpeed ) =>
		!float.IsFinite( distance ) || !float.IsFinite( maxSpeed ) || maxSpeed <= 0 ? 3 : Math.Max( 3, (int)Math.Ceiling( Math.Max( 0, distance ) / maxSpeed ) );

	/// <summary>True when a vehicle is limping: condition at or below <paramref name="brokenAt"/>, or out of fuel while fuel is on.</summary>
	public static bool Limping( float condition, float fuel, float brokenAt, bool fuelOn ) =>
		condition <= brokenAt || (fuelOn && fuel <= 0);

	/// <summary>The business service id for a garage job ("repair" or "refuel"), or null.</summary>
	public static string Work( string text ) => text is "repair" or "refuel" ? text : null;

	/// <summary>A shipment's shipping fee: base plus per unit, at most <paramref name="max"/>. Null for no units or bad input.</summary>
	public static int? ShippingFee( int baseFee, int perUnit, int max, int units ) =>
		units <= 0 || baseFee < 0 || perUnit < 0 || max < 0 ? null : (int)Math.Min( Math.Min( max, MaxAmount ), baseFee + (long)perUnit * units );
}

/// <summary>English text for refusals and results (new text is English only).</summary>
public static class DrnServiceText
{
	public static string Reason( DrnServiceRefusal refusal ) => refusal switch
	{
		DrnServiceRefusal.None => "Done.",
		DrnServiceRefusal.Unavailable => "Services are unavailable right now. Try again shortly.",
		DrnServiceRefusal.Disabled => "This service is switched off on this server.",
		DrnServiceRefusal.NotAlive => "Spawn first.",
		DrnServiceRefusal.NoBusiness => "That business doesn't exist.",
		DrnServiceRefusal.NotOnDuty => "Go on duty with this business first.",
		DrnServiceRefusal.NoPermission => "Your role can't do that.",
		DrnServiceRefusal.TooFar => "You're too far away.",
		DrnServiceRefusal.NoVehicle => "Bring a vehicle you own or drive.",
		DrnServiceRefusal.NothingToDo => "The vehicle doesn't need that.",
		DrnServiceRefusal.AlreadyActive => "You already have one going.",
		DrnServiceRefusal.NoSuchJob => "That's no longer open.",
		DrnServiceRefusal.Taken => "Someone else already took it.",
		DrnServiceRefusal.NotEnoughMoney => "Not enough cash or bank money.",
		DrnServiceRefusal.Closed => "The business is closed.",
		DrnServiceRefusal.TooSoon => "Too soon. Try again in a moment.",
		DrnServiceRefusal.NoRecipients => "No delivery addresses are set up on this map yet.",
		DrnServiceRefusal.OwnJob => "You can't serve yourself.",
		DrnServiceRefusal.NotDriving => "Sit in the driver's seat of a vehicle first.",
		DrnServiceRefusal.PaymentRefused => "The payment didn't go through.",
		DrnServiceRefusal.NotStarted => "The fare hasn't started.",
		DrnServiceRefusal.NoStaff => "Nobody can serve you right now.",
		_ => "Not possible right now."
	};

	public static string KindName( DrnServiceKind kind ) => kind switch
	{
		DrnServiceKind.Mechanic => "Garage",
		DrnServiceKind.Taxi => "Taxi company",
		DrnServiceKind.Courier => "Courier company",
		_ => "Service"
	};
}

/// <summary>Tab/newline wire for <see cref="DrnServicesState"/> (strings over RPC, like Business). Malformed rows are skipped.</summary>
public static class DrnServiceWire
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
	private const char Field = '\t', Row = '\n', Section = '\u001e';

	public static string Text( string value ) =>
		value is null ? "" : new string( value.Where( c => !char.IsControl( c ) ).Take( 64 ).ToArray() );

	private static string F( float v ) => float.IsFinite( v ) ? v.ToString( "0.#", Inv ) : "0";
	private static string V( Vector3 v ) => $"{F( v.x )},{F( v.y )},{F( v.z )}";

	private static Vector3 V( string s )
	{
		var p = s.Split( ',' );
		if ( p.Length != 3 ) throw new FormatException();
		return new( Fl( p[0] ), Fl( p[1] ), Fl( p[2] ) );
	}

	private static float Fl( string s ) => float.TryParse( s, NumberStyles.Float, Inv, out var v ) && float.IsFinite( v ) ? v : throw new FormatException();
	private static long L( string s ) => long.TryParse( s, NumberStyles.AllowLeadingSign, Inv, out var v ) ? v : throw new FormatException();
	private static int I( string s ) => int.TryParse( s, NumberStyles.AllowLeadingSign, Inv, out var v ) ? v : throw new FormatException();
	private static Guid G( string s ) => Guid.TryParseExact( s, "N", out var g ) ? g : throw new FormatException();
	private static byte B( string s ) => byte.TryParse( s, NumberStyles.None, Inv, out var v ) ? v : throw new FormatException();

	private static T E<T>( string s ) where T : struct, Enum =>
		Enum.IsDefined( typeof( T ), B( s ) ) ? (T)Enum.ToObject( typeof( T ), B( s ) ) : throw new FormatException();

	private static string Join( params string[] fields ) => string.Join( Field, fields );

	public static string Pack( DrnTaxiCall c ) => Join( c.Id.ToString( "N" ), Text( c.Business ), c.Customer.ToString( Inv ), Text( c.CustomerName ),
		V( c.Pickup ), c.Driver.ToString( Inv ), Text( c.DriverName ), ((byte)c.Stage).ToString( Inv ), c.BaseFee.ToString( Inv ),
		F( c.Metered ), c.Fare.ToString( Inv ), c.Created.ToString( Inv ) );

	public static DrnTaxiCall? UnpackCall( string s )
	{
		var r = (s ?? "").Split( Field );
		if ( r.Length != 12 ) return null;
		try { return new( G( r[0] ), r[1], L( r[2] ), r[3], V( r[4] ), L( r[5] ), r[6], E<DrnTaxiStage>( r[7] ), I( r[8] ), Fl( r[9] ), I( r[10] ), L( r[11] ) ); }
		catch ( FormatException ) { return null; }
	}

	public static string Pack( DrnRepairJob j ) => Join( j.Id.ToString( "N" ), Text( j.Business ), j.Customer.ToString( Inv ), Text( j.CustomerName ),
		Text( j.Work ), Text( j.Vehicle ), V( j.Position ), j.Price.ToString( Inv ), j.Mechanic.ToString( Inv ), Text( j.MechanicName ),
		((byte)j.Stage).ToString( Inv ), j.Created.ToString( Inv ) );

	public static DrnRepairJob? UnpackRepair( string s )
	{
		var r = (s ?? "").Split( Field );
		if ( r.Length != 12 || DrnServiceRules.Work( r[4] ) is null ) return null;
		try { return new( G( r[0] ), r[1], L( r[2] ), r[3], r[4], r[5], V( r[6] ), I( r[7] ), L( r[8] ), r[9], E<DrnRepairStage>( r[10] ), L( r[11] ) ); }
		catch ( FormatException ) { return null; }
	}

	public static string Pack( DrnCourierParcel p ) => Join( p.Id.ToString( "N" ), Text( p.Business ), Text( p.Recipient ), Text( p.Address ),
		V( p.Drop ), p.Pay.ToString( Inv ), p.ReadyAt.ToString( Inv ), p.Expires.ToString( Inv ) );

	public static DrnCourierParcel? UnpackParcel( string s )
	{
		var r = (s ?? "").Split( Field );
		if ( r.Length != 8 ) return null;
		try { return new( G( r[0] ), r[1], r[2], r[3], V( r[4] ), I( r[5] ), L( r[6] ), L( r[7] ) ); }
		catch ( FormatException ) { return null; }
	}

	public static string Pack( DrnServicePlace p ) => Join( Text( p.Business ), ((byte)p.Kind).ToString( Inv ), Text( p.Name ), V( p.Position ),
		((byte)p.Staffing).ToString( Inv ), p.OnDuty ? "1" : "0" );

	public static DrnServicePlace? UnpackPlace( string s )
	{
		var r = (s ?? "").Split( Field );
		if ( r.Length != 6 || r[5] is not ("0" or "1") ) return null;
		try { return new( r[0], E<DrnServiceKind>( r[1] ), r[2], V( r[3] ), E<DrnBusinessStaffing>( r[4] ), r[5] == "1" ); }
		catch ( FormatException ) { return null; }
	}

	/// <summary>One string for the whole state: eight sections separated by U+001E, rows by newline.</summary>
	public static string Pack( DrnServicesState s ) => string.Join( Section, new[]
	{
		string.Join( Row, s.Places.Take( 32 ).Select( Pack ) ),
		s.MyCall is { } a ? Pack( a ) : "",
		s.Driving is { } d ? Pack( d ) : "",
		string.Join( Row, s.OpenCalls.Take( 16 ).Select( Pack ) ),
		s.MyRepair is { } m ? Pack( m ) : "",
		s.Working is { } w ? Pack( w ) : "",
		string.Join( Row, s.OpenRepairs.Take( 16 ).Select( Pack ) ),
		s.Parcel is { } p ? Pack( p ) : ""
	} );

	public static DrnServicesState Unpack( string packed )
	{
		var parts = (packed ?? "").Split( Section );
		if ( parts.Length != 8 ) return DrnServicesState.Empty;
		static IEnumerable<string> Rows( string s ) => s.Split( Row, StringSplitOptions.RemoveEmptyEntries );
		return new(
			Rows( parts[0] ).Select( UnpackPlace ).Where( x => x is not null ).Select( x => x.Value ).ToArray(),
			UnpackCall( parts[1] ),
			UnpackCall( parts[2] ),
			Rows( parts[3] ).Select( UnpackCall ).Where( x => x is not null ).Select( x => x.Value ).ToArray(),
			UnpackRepair( parts[4] ),
			UnpackRepair( parts[5] ),
			Rows( parts[6] ).Select( UnpackRepair ).Where( x => x is not null ).Select( x => x.Value ).ToArray(),
			UnpackParcel( parts[7] ) );
	}

	public static string Pack( DrnServiceDesk d ) => Join( d.Npc.ToString( "N" ), Text( d.Post ), ((byte)d.Kind).ToString( Inv ), Text( d.Business ),
		Text( d.Title ), Text( d.Vehicle ), F( d.Condition ), F( d.Fuel ), d.RepairPrice.ToString( Inv ), d.RefuelPrice.ToString( Inv ),
		((byte)d.Staffing).ToString( Inv ), d.OnDuty ? "1" : "0", d.PayMin.ToString( Inv ), d.PayMax.ToString( Inv ), d.Shipments.ToString( Inv ) );

	public static DrnServiceDesk? UnpackDesk( string s )
	{
		var r = (s ?? "").Split( Field );
		// 14 fields before shipments (59b0130), 15 since.
		if ( r.Length is not (14 or 15) || r[11] is not ("0" or "1") ) return null;
		try
		{
			return new( G( r[0] ), r[1], E<DrnServicePostKind>( r[2] ), r[3], r[4], r[5], Fl( r[6] ), Fl( r[7] ), I( r[8] ), I( r[9] ),
				E<DrnBusinessStaffing>( r[10] ), r[11] == "1", I( r[12] ), I( r[13] ), r.Length == 15 ? I( r[14] ) : 0 );
		}
		catch ( FormatException ) { return null; }
	}
}
