using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DarkRPNext;

// Medical (Docs/Business-Plan.md section 3): shared types, reason codes, the wire format, pure rules and the
// patient/call/offer book. Nothing here touches Sandbox, so offline suites can compile this file as it is.

/// <summary>A paid medical service. Its id in BusinessPolicy is <see cref="DrnMedicalRules.ServiceId"/>.</summary>
public enum DrnMedicalService : byte
{
	/// <summary>Restore HealPoints of health (hospital).</summary>
	Heal = 1,
	/// <summary>Restore full health (hospital).</summary>
	Treat = 2,
	/// <summary>Bring a downed player back where they fell (hospital or EMS, without a call).</summary>
	Revive = 3,
	/// <summary>An EMS call answered: the paramedic or the NPC crew revives the caller (EMS).</summary>
	Callout = 4
}

/// <summary>Why the host refused a medical request. Sent as a byte; the client shows <see cref="DrnMedicalText.Reason"/>.</summary>
public enum DrnMedicalRefusal : byte
{
	None = 0,
	/// <summary>Medical, businesses or the money journal are unavailable right now.</summary>
	Unavailable = 1,
	/// <summary>Medical is switched off on this server.</summary>
	Disabled = 2,
	/// <summary>The actor must be alive for this.</summary>
	NotAlive = 3,
	/// <summary>The patient is alive (revive and EMS calls are for downed players).</summary>
	NotDown = 4,
	/// <summary>Too far from the patient, the body or the NPC.</summary>
	TooFar = 5,
	/// <summary>The actor's role can't perform medical services here.</summary>
	NotStaff = 6,
	/// <summary>The actor is not on duty at the business.</summary>
	NotOnDuty = 7,
	/// <summary>The patient can't pay the fee.</summary>
	NotEnoughMoney = 8,
	/// <summary>No such patient, or they respawned.</summary>
	NoPatient = 9,
	/// <summary>No such call, or it was cancelled.</summary>
	NoCall = 10,
	/// <summary>Another responder took the call.</summary>
	CallTaken = 11,
	/// <summary>An EMS call is already open for this patient.</summary>
	AlreadyCalled = 12,
	/// <summary>Too late: the revive window has ended.</summary>
	Expired = 13,
	/// <summary>No open offer: it expired, was withdrawn or answered.</summary>
	NoOffer = 14,
	/// <summary>Too many requests, or the last one is still being written.</summary>
	Busy = 15,
	/// <summary>The patient is already at full health.</summary>
	FullHealth = 16,
	/// <summary>Staff are on duty: the NPC doctor has stepped away.</summary>
	StaffOnDuty = 17,
	/// <summary>The business doesn't offer that service.</summary>
	NoService = 18,
	/// <summary>The patient declined.</summary>
	Declined = 19,
	/// <summary>The business is closed.</summary>
	Closed = 20,
	/// <summary>Nobody can answer: no paramedic on duty and no NPC crew on this server.</summary>
	NoResponders = 21,
	/// <summary>You can't treat or revive yourself.</summary>
	Self = 22
}

/// <summary>What a medical result answers.</summary>
public enum DrnMedicalAction : byte
{
	Open = 0, Treat = 1, Offer = 2, Accept = 3, Decline = 4, Call = 5, CancelCall = 6, AcceptCall = 7, Revive = 8, GiveUp = 9, Calls = 10
}

/// <summary>The state of an EMS call.</summary>
public enum DrnEmsCallState : byte
{
	/// <summary>Placed; on-duty paramedics can accept it.</summary>
	Waiting = 1,
	/// <summary>A paramedic accepted it and is on the way.</summary>
	Accepted = 2,
	/// <summary>No paramedic answered: the NPC crew is on the way.</summary>
	NpcDispatched = 3
}

/// <summary>One option on the NPC doctor's treatment screen.</summary>
public readonly record struct DrnTreatmentOption( DrnMedicalService Service, string Name, int Fee );

/// <summary>
/// What the treatment screen shows when the host accepted Use on an NPC doctor. <paramref name="Npc"/> names the doctor
/// in follow-up requests. Health is whole points. <paramref name="HealPoints"/> is what Heal restores.
/// </summary>
public readonly record struct DrnTreatmentSnapshot( Guid Npc, string BusinessId, string Title, int Health, int MaxHealth,
	int HealPoints, IReadOnlyList<DrnTreatmentOption> Options );

/// <summary>
/// One EMS call as an on-duty paramedic sees it. Position is the body's, in world units, for the menu map and
/// <see cref="DrnMedicalRules.Directions"/>; there is never a world marker. <paramref name="NpcEtaUnix"/> is when the
/// NPC crew arrives (0 unless NpcDispatched).
/// </summary>
public readonly record struct DrnEmsCall( Guid Id, long Patient, string PatientName, float X, float Y, float Z,
	long PlacedUnix, DrnEmsCallState State, long Responder, string ResponderName, int Fee, long NpcEtaUnix );

/// <summary>A treatment or revive offered to the local player by medical staff. Accept or decline it before it expires.</summary>
public readonly record struct DrnMedicalOffer( Guid Id, long From, string FromName, string BusinessName,
	DrnMedicalService Service, string ServiceName, int Fee, long ExpiresUnix );

/// <summary>
/// The local player's downed state for the death screen. <paramref name="Downed"/> false means alive or released.
/// <paramref name="HoldUntilUnix"/>: until then the normal respawn waits so the player can call EMS.
/// <paramref name="WindowEndsUnix"/>: the latest an EMS revive can come. <paramref name="CallFee"/> is the EMS call-out fee
/// (0 when unknown). <paramref name="CanCall"/> is false when medical is unavailable or nobody can answer.
/// </summary>
public readonly record struct DrnDownedState( bool Downed, long HoldUntilUnix, long WindowEndsUnix, bool Called,
	DrnEmsCallState CallState, string ResponderName, long NpcEtaUnix, int CallFee, bool CanCall );

/// <summary>Pure medical rules shared by the host, the dev session and offline suites.</summary>
public static class DrnMedicalRules
{
	/// <summary>World units per metre (s&amp;box units are inches).</summary>
	public const float UnitsPerMetre = 39.37f;
	/// <summary>Most calls one paramedic list shows.</summary>
	public const int MaxCalls = 32;

	/// <summary>The BusinessPolicy service id of a medical service.</summary>
	public static string ServiceId( DrnMedicalService service ) => service switch
	{
		DrnMedicalService.Heal => "heal",
		DrnMedicalService.Treat => "treat",
		DrnMedicalService.Revive => "revive",
		DrnMedicalService.Callout => "callout",
		_ => null
	};

	public static DrnMedicalService? ParseService( string text ) => (text ?? "").Trim().ToLowerInvariant() switch
	{
		"heal" => DrnMedicalService.Heal,
		"treat" or "treatment" => DrnMedicalService.Treat,
		"revive" => DrnMedicalService.Revive,
		"callout" or "call-out" => DrnMedicalService.Callout,
		_ => null
	};

	/// <summary>Services staff offer to a living patient (heal, treat) or a downed one (revive).</summary>
	public static bool ForLiving( DrnMedicalService service ) => service is DrnMedicalService.Heal or DrnMedicalService.Treat;

	/// <summary>
	/// Health after a treatment: Heal adds <paramref name="healPoints"/> up to the maximum, Treat restores the maximum.
	/// Null when the patient is dead, already full, or the inputs are not finite.
	/// </summary>
	public static float? HealthAfter( DrnMedicalService service, float health, float maximum, int healPoints )
	{
		if ( !float.IsFinite( health ) || !float.IsFinite( maximum ) || maximum <= 0 || health < 1 || health >= maximum ) return null;
		return service switch
		{
			DrnMedicalService.Heal when healPoints > 0 => MathF.Min( maximum, health + healPoints ),
			DrnMedicalService.Treat => maximum,
			_ => null
		};
	}

	/// <summary>Health a revived player comes back with: 1..maximum.</summary>
	public static float ReviveHealth( int configured, float maximum ) =>
		float.IsFinite( maximum ) && maximum >= 1 ? Math.Clamp( configured, 1, (int)maximum ) : Math.Max( 1, configured );

	/// <summary>Squared world distance; compare against range * range.</summary>
	public static double DistanceSquared( float ax, float ay, float az, float bx, float by, float bz )
	{
		double dx = ax - bx, dy = ay - by, dz = az - bz;
		return dx * dx + dy * dy + dz * dz;
	}

	public static bool InRange( float ax, float ay, float az, float bx, float by, float bz, int range ) =>
		range > 0 && DistanceSquared( ax, ay, az, bx, by, bz ) <= (double)range * range;

	private static readonly string[] Compass = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

	/// <summary>Eighth-turn compass from one point to another, with +X north and -Y east (CourierActions' convention), or null when closer than a metre.</summary>
	public static string Bearing( float fromX, float fromY, float toX, float toY )
	{
		var north = toX - fromX;
		var east = fromY - toY;
		if ( !float.IsFinite( north ) || !float.IsFinite( east ) || north * north + east * east < UnitsPerMetre * UnitsPerMetre ) return null;
		var sector = (int)Math.Floor( Math.Atan2( east, north ) * 4 / Math.PI + 0.5 );
		return Compass[((sector % 8) + 8) % 8];
	}

	/// <summary>Plain directions for the menu: "240 m north-east", or "here" within a metre.</summary>
	public static string Directions( float fromX, float fromY, float fromZ, float toX, float toY, float toZ )
	{
		var metres = Math.Sqrt( DistanceSquared( fromX, fromY, fromZ, toX, toY, toZ ) ) / UnitsPerMetre;
		if ( !double.IsFinite( metres ) ) return "";
		var bearing = Bearing( fromX, fromY, toX, toY );
		if ( bearing is null ) return "here";
		var rounded = metres < 100 ? Math.Max( 1, (int)Math.Round( metres ) ) : (int)(Math.Round( metres / 10 ) * 10);
		return $"{rounded.ToString( CultureInfo.InvariantCulture )} m {bearing}";
	}

	/// <summary>Whole seconds from <paramref name="nowUnix"/> to <paramref name="untilUnix"/>, never negative.</summary>
	public static int SecondsLeft( long nowUnix, long untilUnix ) => untilUnix <= nowUnix ? 0 : (int)Math.Min( int.MaxValue, untilUnix - nowUnix );
}

/// <summary>English text for medical reasons and services.</summary>
public static class DrnMedicalText
{
	public static string Reason( DrnMedicalRefusal refusal ) => refusal switch
	{
		DrnMedicalRefusal.None => "Done.",
		DrnMedicalRefusal.Unavailable => "Medical services are unavailable right now. Try again shortly.",
		DrnMedicalRefusal.Disabled => "Medical services are switched off on this server.",
		DrnMedicalRefusal.NotAlive => "You need to be alive for that.",
		DrnMedicalRefusal.NotDown => "That player isn't down.",
		DrnMedicalRefusal.TooFar => "You're too far away.",
		DrnMedicalRefusal.NotStaff => "Your role can't give medical care here.",
		DrnMedicalRefusal.NotOnDuty => "Go on duty first.",
		DrnMedicalRefusal.NotEnoughMoney => "The patient can't pay the fee.",
		DrnMedicalRefusal.NoPatient => "That patient is no longer waiting.",
		DrnMedicalRefusal.NoCall => "That call is no longer open.",
		DrnMedicalRefusal.CallTaken => "Another paramedic took that call.",
		DrnMedicalRefusal.AlreadyCalled => "EMS is already on the way.",
		DrnMedicalRefusal.Expired => "It's too late for a revive.",
		DrnMedicalRefusal.NoOffer => "That offer has expired.",
		DrnMedicalRefusal.Busy => "Still working on your last request.",
		DrnMedicalRefusal.FullHealth => "Already at full health.",
		DrnMedicalRefusal.StaffOnDuty => "Hospital staff are on duty. Ask them for care.",
		DrnMedicalRefusal.NoService => "That service isn't offered here.",
		DrnMedicalRefusal.Declined => "The patient declined.",
		DrnMedicalRefusal.Closed => "This business is closed.",
		DrnMedicalRefusal.NoResponders => "No one can answer an EMS call right now.",
		DrnMedicalRefusal.Self => "You can't treat yourself.",
		_ => "That didn't work."
	};

	public static string Service( DrnMedicalService service ) => service switch
	{
		DrnMedicalService.Heal => "Heal",
		DrnMedicalService.Treat => "Treatment",
		DrnMedicalService.Revive => "Revive",
		DrnMedicalService.Callout => "EMS call-out",
		_ => "Care"
	};

	public static string CallState( DrnEmsCallState state ) => state switch
	{
		DrnEmsCallState.Waiting => "Waiting for a paramedic",
		DrnEmsCallState.Accepted => "Paramedic on the way",
		DrnEmsCallState.NpcDispatched => "Ambulance crew on the way",
		_ => "Call"
	};
}

/// <summary>Wire format: one row per line, tab-separated fields. Strict unpack: malformed rows are dropped.</summary>
public static class DrnMedicalWire
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static string Text( string value ) =>
		value is null ? "" : new string( value.Where( c => !char.IsControl( c ) ).Take( 64 ).ToArray() );

	private static string F( float v ) => float.IsFinite( v ) ? v.ToString( "R", Inv ) : "0";

	private static IEnumerable<string[]> Rows( string packed, int fields ) =>
		(packed ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Select( r => r.Split( '\t' ) ).Where( r => r.Length == fields );

	private static long L( string s ) => long.TryParse( s, NumberStyles.AllowLeadingSign, Inv, out var v ) ? v : throw new FormatException();
	private static int I( string s ) => int.TryParse( s, NumberStyles.AllowLeadingSign, Inv, out var v ) ? v : throw new FormatException();
	private static float Fl( string s ) => float.TryParse( s, NumberStyles.Float, Inv, out var v ) && float.IsFinite( v ) ? v : throw new FormatException();
	private static Guid G( string s ) => Guid.TryParseExact( s, "N", out var g ) ? g : throw new FormatException();
	private static bool B( string s ) => s switch { "1" => true, "0" => false, _ => throw new FormatException() };

	private static T E<T>( string s ) where T : struct, Enum =>
		byte.TryParse( s, NumberStyles.None, Inv, out var b ) && Enum.IsDefined( typeof( T ), b ) ? (T)(object)b : throw new FormatException();

	private static List<T> Parse<T>( string packed, int fields, Func<string[], T> read )
	{
		var list = new List<T>();
		foreach ( var r in Rows( packed, fields ) )
		{
			try { list.Add( read( r ) ); }
			catch ( FormatException ) { }
		}
		return list;
	}

	public static string Pack( IEnumerable<DrnTreatmentOption> options ) => string.Join( '\n', (options ?? Array.Empty<DrnTreatmentOption>()).Select( o =>
		string.Join( '\t', ((byte)o.Service).ToString( Inv ), Text( o.Name ), o.Fee.ToString( Inv ) ) ) );

	public static IReadOnlyList<DrnTreatmentOption> UnpackOptions( string packed ) => Parse( packed, 3, r =>
		new DrnTreatmentOption( E<DrnMedicalService>( r[0] ), r[1], Math.Max( 0, I( r[2] ) ) ) );

	public static string Pack( IEnumerable<DrnEmsCall> calls ) => string.Join( '\n', (calls ?? Array.Empty<DrnEmsCall>()).Take( DrnMedicalRules.MaxCalls ).Select( c =>
		string.Join( '\t', c.Id.ToString( "N" ), c.Patient.ToString( Inv ), Text( c.PatientName ), F( c.X ), F( c.Y ), F( c.Z ),
			c.PlacedUnix.ToString( Inv ), ((byte)c.State).ToString( Inv ), c.Responder.ToString( Inv ), Text( c.ResponderName ),
			c.Fee.ToString( Inv ), c.NpcEtaUnix.ToString( Inv ) ) ) );

	public static IReadOnlyList<DrnEmsCall> UnpackCalls( string packed ) => Parse( packed, 12, r =>
		new DrnEmsCall( G( r[0] ), L( r[1] ), r[2], Fl( r[3] ), Fl( r[4] ), Fl( r[5] ), L( r[6] ), E<DrnEmsCallState>( r[7] ),
			L( r[8] ), r[9], Math.Max( 0, I( r[10] ) ), Math.Max( 0, L( r[11] ) ) ) );

	public static string Pack( DrnMedicalOffer o ) => string.Join( '\t', o.Id.ToString( "N" ), o.From.ToString( Inv ), Text( o.FromName ),
		Text( o.BusinessName ), ((byte)o.Service).ToString( Inv ), Text( o.ServiceName ), o.Fee.ToString( Inv ), o.ExpiresUnix.ToString( Inv ) );

	public static DrnMedicalOffer? UnpackOffer( string packed )
	{
		var rows = Parse( packed, 8, r => new DrnMedicalOffer( G( r[0] ), L( r[1] ), r[2], r[3], E<DrnMedicalService>( r[4] ), r[5],
			Math.Max( 0, I( r[6] ) ), L( r[7] ) ) );
		return rows.Count == 1 ? rows[0] : null;
	}

	public static string Pack( DrnDownedState d ) => string.Join( '\t', d.Downed ? "1" : "0", d.HoldUntilUnix.ToString( Inv ),
		d.WindowEndsUnix.ToString( Inv ), d.Called ? "1" : "0", ((byte)(d.Called ? d.CallState : DrnEmsCallState.Waiting)).ToString( Inv ),
		Text( d.ResponderName ), d.NpcEtaUnix.ToString( Inv ), d.CallFee.ToString( Inv ), d.CanCall ? "1" : "0" );

	public static DrnDownedState? UnpackDowned( string packed )
	{
		var rows = Parse( packed, 9, r => new DrnDownedState( B( r[0] ), L( r[1] ), L( r[2] ), B( r[3] ), E<DrnEmsCallState>( r[4] ), r[5],
			Math.Max( 0, L( r[6] ) ), Math.Max( 0, I( r[7] ) ), B( r[8] ) ) );
		return rows.Count == 1 ? rows[0] : null;
	}
}

/// <summary>A downed player waiting for a revive. Times are unix seconds (with fractions) on the host's clock.</summary>
internal sealed class MedicalPatient
{
	internal long Account;
	internal string Name = "";
	internal float X, Y, Z, Yaw;
	internal double DiedAt, HoldUntil, WindowEnds;
	internal MedicalCall Call;
}

/// <summary>An EMS call. One per patient at most.</summary>
internal sealed class MedicalCall
{
	internal Guid Id;
	internal long Patient;
	internal double PlacedAt, AcceptBy, NpcAt;
	internal long PlacedUnix;
	internal DrnEmsCallState State;
	internal long Responder;
	internal string ResponderName = "";
	/// <summary>The receipt every payment attempt for this call uses, so a retry never charges twice.</summary>
	internal Guid Receipt;
}

/// <summary>A treatment or revive offered by staff, waiting for the patient's answer.</summary>
internal sealed class MedicalOffer
{
	internal Guid Id;
	internal long From, Patient;
	internal string FromName = "", Business = "", BusinessName = "";
	internal DrnMedicalService Service;
	internal int Fee;
	internal double Expires;
	internal long ExpiresUnix;
	internal Guid Receipt;
	/// <summary>The staff member's request id, answered again when the patient accepts or declines.</summary>
	internal Guid Request;
}

/// <summary>What one <see cref="MedicalBook.Tick"/> changed.</summary>
internal sealed class MedicalTickResult
{
	/// <summary>Patients whose revive window ended: their call is gone and their respawn is no longer held.</summary>
	internal readonly List<MedicalPatient> Expired = new();
	/// <summary>Calls nobody accepted in time, now handed to the NPC crew.</summary>
	internal readonly List<MedicalCall> Escalated = new();
	/// <summary>Calls whose NPC crew has arrived: revive them now.</summary>
	internal readonly List<MedicalCall> NpcDue = new();
	/// <summary>Patients whose respawn hold just ended without a call.</summary>
	internal readonly List<MedicalPatient> Released = new();
	internal bool Changed => Expired.Count + Escalated.Count + NpcDue.Count + Released.Count > 0;
}

/// <summary>
/// The patients, EMS calls and staff offers of one host. Pure: the caller passes the clock and positions and does every
/// check that needs the scene (life, range, duty, money). Host and game thread only.
/// </summary>
internal sealed class MedicalBook
{
	private readonly Dictionary<long, MedicalPatient> patients = new();
	private readonly Dictionary<Guid, MedicalOffer> offers = new();
	private readonly HashSet<long> releasedNotified = new();

	/// <summary>Bumped on every change a client might see.</summary>
	internal long Revision { get; private set; }

	internal IEnumerable<MedicalPatient> Patients => patients.Values;
	internal IEnumerable<MedicalCall> Calls => patients.Values.Where( p => p.Call is not null ).Select( p => p.Call ).OrderBy( c => c.PlacedAt );

	internal MedicalPatient Get( long account ) => patients.TryGetValue( account, out var p ) ? p : null;

	internal MedicalCall FindCall( Guid id ) => id == Guid.Empty ? null : patients.Values.Select( p => p.Call ).FirstOrDefault( c => c?.Id == id );

	/// <summary>A player died at this position: they are a patient until they respawn, are revived or the window ends.</summary>
	internal MedicalPatient Died( long account, string name, float x, float y, float z, float yaw, double now, double holdSeconds, double windowSeconds )
	{
		if ( account <= 0 || !float.IsFinite( x ) || !float.IsFinite( y ) || !float.IsFinite( z ) ) return null;
		var p = new MedicalPatient
		{
			Account = account, Name = DrnMedicalWire.Text( name ), X = x, Y = y, Z = z, Yaw = float.IsFinite( yaw ) ? yaw : 0,
			DiedAt = now, HoldUntil = now + Math.Max( 0, holdSeconds ), WindowEnds = now + Math.Max( Math.Max( 0, holdSeconds ), windowSeconds )
		};
		patients[account] = p;
		releasedNotified.Remove( account );
		DropOffersFor( account );
		Revision++;
		return p;
	}

	/// <summary>True while the normal respawn must wait: during the decision hold, or while an EMS call is open.</summary>
	internal bool Holds( long account, double now ) =>
		patients.TryGetValue( account, out var p ) && now < p.WindowEnds && (now < p.HoldUntil || p.Call is not null);

	/// <summary>The patient chose to respawn: the call is cancelled and the hold ends. Returns the cancelled call, if any.</summary>
	internal MedicalCall GiveUp( long account )
	{
		if ( !patients.Remove( account, out var p ) ) return null;
		DropOffersFor( account );
		Revision++;
		return p.Call;
	}

	/// <summary>The patient is alive again (revived or respawned).</summary>
	internal bool Respawned( long account )
	{
		DropOffersFor( account );
		if ( !patients.Remove( account ) ) return false;
		Revision++;
		return true;
	}

	/// <summary>
	/// Place an EMS call. With paramedics on duty it waits <paramref name="acceptSeconds"/> for one of them to accept;
	/// without, the NPC crew (when allowed) arrives after <paramref name="npcSeconds"/>.
	/// </summary>
	internal DrnMedicalRefusal Call( long account, double now, long unix, bool staffOnDuty, bool npcCrew, double acceptSeconds,
		double npcSeconds, out MedicalCall call )
	{
		call = null;
		if ( !patients.TryGetValue( account, out var p ) ) return DrnMedicalRefusal.NoPatient;
		if ( now >= p.WindowEnds ) return DrnMedicalRefusal.Expired;
		if ( p.Call is not null ) return DrnMedicalRefusal.AlreadyCalled;
		if ( !staffOnDuty && !npcCrew ) return DrnMedicalRefusal.NoResponders;
		call = new MedicalCall
		{
			Id = Guid.NewGuid(), Patient = account, PlacedAt = now, PlacedUnix = unix, Receipt = Guid.NewGuid(),
			State = staffOnDuty ? DrnEmsCallState.Waiting : DrnEmsCallState.NpcDispatched,
			AcceptBy = staffOnDuty ? now + Math.Max( 0, acceptSeconds ) : now,
			NpcAt = staffOnDuty ? 0 : now + Math.Max( 0, npcSeconds )
		};
		p.Call = call;
		Revision++;
		return DrnMedicalRefusal.None;
	}

	/// <summary>The patient withdrew their call; their normal respawn hold applies again (it has usually ended).</summary>
	internal MedicalCall CancelCall( long account )
	{
		if ( !patients.TryGetValue( account, out var p ) || p.Call is null ) return null;
		var call = p.Call;
		p.Call = null;
		Revision++;
		return call;
	}

	/// <summary>A paramedic takes a call (also one the NPC crew is on its way to: the player is faster).</summary>
	internal DrnMedicalRefusal Accept( Guid id, long responder, string name )
	{
		var call = FindCall( id );
		if ( call is null ) return DrnMedicalRefusal.NoCall;
		if ( responder == call.Patient ) return DrnMedicalRefusal.Self;
		if ( call.State == DrnEmsCallState.Accepted ) return call.Responder == responder ? DrnMedicalRefusal.None : DrnMedicalRefusal.CallTaken;
		call.State = DrnEmsCallState.Accepted;
		call.Responder = responder;
		call.ResponderName = DrnMedicalWire.Text( name );
		call.NpcAt = 0;
		Revision++;
		return DrnMedicalRefusal.None;
	}

	/// <summary>A responder left duty or the city: their calls wait for someone else again.</summary>
	internal List<MedicalCall> ResponderGone( long responder, double now, double acceptSeconds )
	{
		var reopened = new List<MedicalCall>();
		foreach ( var call in Calls.Where( c => c.State == DrnEmsCallState.Accepted && c.Responder == responder ).ToArray() )
		{
			call.State = DrnEmsCallState.Waiting;
			call.Responder = 0;
			call.ResponderName = "";
			call.AcceptBy = now + Math.Max( 0, acceptSeconds );
			reopened.Add( call );
		}
		if ( reopened.Count > 0 ) Revision++;
		return reopened;
	}

	/// <summary>
	/// Advance the clock: end revive windows, hand calls nobody accepted to the NPC crew, and list the crews that arrived.
	/// <paramref name="staffOnDuty"/> false hands every waiting call to the crew at once.
	/// </summary>
	internal MedicalTickResult Tick( double now, bool staffOnDuty, bool npcCrew, double npcSeconds )
	{
		var result = new MedicalTickResult();
		foreach ( var p in patients.Values.ToArray() )
		{
			if ( now >= p.WindowEnds )
			{
				patients.Remove( p.Account );
				DropOffersFor( p.Account );
				result.Expired.Add( p );
				continue;
			}
			if ( p.Call is null && now >= p.HoldUntil && releasedNotified.Add( p.Account ) ) result.Released.Add( p );
			if ( p.Call is not { } call ) continue;
			if ( call.State == DrnEmsCallState.Waiting && npcCrew && (!staffOnDuty || now >= call.AcceptBy) )
			{
				call.State = DrnEmsCallState.NpcDispatched;
				call.NpcAt = now + Math.Max( 0, npcSeconds );
				result.Escalated.Add( call );
			}
			if ( call.State == DrnEmsCallState.NpcDispatched && now >= call.NpcAt ) result.NpcDue.Add( call );
		}
		foreach ( var offer in offers.Values.Where( o => now >= o.Expires ).ToArray() ) offers.Remove( offer.Id );
		if ( result.Changed ) Revision++;
		return result;
	}

	// ------------------------------------------------------------------ offers

	/// <summary>Staff offer a service to a patient; it replaces any earlier offer to the same patient.</summary>
	internal MedicalOffer Offer( long from, string fromName, long patient, string business, string businessName, DrnMedicalService service,
		int fee, double now, long unix, double seconds )
	{
		if ( from <= 0 || patient <= 0 || from == patient || fee < 0 || seconds <= 0 ) return null;
		DropOffersFor( patient );
		var offer = new MedicalOffer
		{
			Id = Guid.NewGuid(), From = from, FromName = DrnMedicalWire.Text( fromName ), Patient = patient, Business = business ?? "",
			BusinessName = DrnMedicalWire.Text( businessName ), Service = service, Fee = fee, Expires = now + seconds,
			ExpiresUnix = unix + (long)Math.Ceiling( seconds ), Receipt = Guid.NewGuid()
		};
		offers[offer.Id] = offer;
		Revision++;
		return offer;
	}

	/// <summary>The open offer to this patient, or null.</summary>
	internal MedicalOffer OfferFor( long patient, double now ) =>
		offers.Values.FirstOrDefault( o => o.Patient == patient && now < o.Expires );

	/// <summary>The patient answers. Returns the offer when it was theirs and still open; it is removed either way.</summary>
	internal MedicalOffer TakeOffer( Guid id, long patient, double now )
	{
		if ( !offers.TryGetValue( id, out var offer ) || offer.Patient != patient ) return null;
		offers.Remove( id );
		Revision++;
		return now < offer.Expires ? offer : null;
	}

	private void DropOffersFor( long patient )
	{
		foreach ( var offer in offers.Values.Where( o => o.Patient == patient ).ToArray() ) offers.Remove( offer.Id );
	}

	/// <summary>The downed state a patient's death screen shows.</summary>
	internal DrnDownedState StateFor( long account, double now, int callFee, bool canCall )
	{
		if ( !patients.TryGetValue( account, out var p ) ) return default;
		// The book's clock is unix seconds, so these stay the same from one push to the next.
		long At( double t ) => (long)Math.Ceiling( Math.Max( now, t ) );
		var call = p.Call;
		return new DrnDownedState( true, At( p.HoldUntil ), At( p.WindowEnds ), call is not null, call?.State ?? DrnEmsCallState.Waiting,
			call?.ResponderName ?? "", call is { State: DrnEmsCallState.NpcDispatched } ? At( call.NpcAt ) : 0, callFee, canCall && call is null );
	}
}
