global using Sandbox;
global using DarkRPNext;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public float Distance( Vector3 o ) => MathF.Sqrt( (x - o.x) * (x - o.x) + (y - o.y) * (y - o.y) + (z - o.z) * (z - o.z) );
	}
	public static class FileSystem { public static Mem Data { get; } = new(); }
	public sealed class Mem : DrnStandins.TextFiles { public override string ReadAllText( string path ) => Files[path]; }
	public static class Log
	{
		public static void Info( string m ) { }
		public static void Warning( string m ) { }
	}
}

public sealed class Connection
{
	public static List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId;
	public string DisplayName;
	public bool IsActive = true;
}
public sealed class Player { public Vector3 WorldPosition; }

namespace DarkRPNext
{
	internal static class DrnActivitiesHost { public static void Record( Connection c, string metric ) { } }
	internal static class DrnActivityMetrics { public const string Revive = "revive"; }

	// The business side: fee, duty and money. Pay records who was charged and who performed.
	internal sealed class Ems : IMedicalBackend
	{
		public MedicalTuning Tuning { get; } = new();
		public readonly HashSet<Connection> Duty = new();
		public readonly List<(string Business, Connection Performer, Connection Patient, int Fee)> Paid = new();
		public DrnMedicalRefusal PayResult = DrnMedicalRefusal.None;
		public DrnBusinessStaffing Staff = DrnBusinessStaffing.Npc;
		public bool Active => true;
		public bool MoneyReady { get; set; } = true;
		public bool PlayerReady( Connection player ) => true;
		public int? Fee( string business, DrnMedicalService service ) => 250;
		public string BusinessName( string business ) => "City EMS";
		public DrnBusinessStaffing Staffing( string business ) => Duty.Count > 0 ? DrnBusinessStaffing.Staff : Staff;
		public bool Serving( Connection actor, string business ) => actor is not null && Duty.Contains( actor );
		public DrnMedicalRefusal WhyNotServing( Connection actor, string business ) => DrnMedicalRefusal.NotStaff;
		public DrnMedicalRefusal Pay( string business, Connection performer, Connection patient, int fee, Guid receipt )
		{
			if ( PayResult == DrnMedicalRefusal.None ) Paid.Add( (business, performer, patient, fee) );
			return PayResult;
		}
	}
}

public sealed partial class GameManager
{
	private readonly MedicalBook medicalBook = new();
	private readonly HashSet<Guid> medicalApplied = new();
	private readonly Queue<Guid> medicalAppliedOrder = new();
	internal MedicalBook Book => medicalBook;
	public static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
	private static double MedicalNow => Now;

	private readonly Dictionary<Connection, Player> pawns = new();
	public readonly List<(Connection To, string Text)> Notices = new();
	public readonly List<Connection> Revived = new();
	public int Crews;
	private static readonly List<(Connection, string)> sent = new();

	public Connection Join( long account, string name, Vector3? at = null )
	{
		var c = new Connection { SteamId = (account, 0), DisplayName = name };
		Connection.All.Add( c );
		if ( at is { } p ) pawns[c] = new Player { WorldPosition = p };
		return c;
	}
	internal void Die( Connection c, Vector3 at, MedicalTuning tuning )
	{
		pawns.Remove( c );
		medicalBook.Died( c.SteamId.Value, c.DisplayName, at.x, at.y, at.z, 0, Now, tuning.HoldSeconds, tuning.ReviveWindowSeconds );
	}
	public void Stand( Connection c, Vector3 at ) => pawns[c] = new Player { WorldPosition = at };
	public IEnumerable<string> Told( Connection c ) => sent.Where( n => n.Item1 == c ).Select( n => n.Item2 );

	private Player MedicalPawn( Connection c ) => c is not null && pawns.TryGetValue( c, out var p ) ? p : null;
	private static Connection MedicalConnection( long account ) => Connection.All.FirstOrDefault( c => c.SteamId.Value == account && c.IsActive );
	private static void MedicalNotify( Connection to, string icon, string text ) { if ( to is not null ) sent.Add( (to, text) ); }
	private HashSet<long> MedicalStandInResponderSet() => new();
	private bool IsMedicalStandIn( long account ) => false;
	private void MedicalStandInRevived( long account ) { }
	private void MedicalRevive( IMedicalBackend backend, Connection patient, MedicalPatient body ) => Revived.Add( patient );
	private void MedicalSpawnCrew( IMedicalBackend backend, MedicalPatient body ) => Crews++;

	internal (DrnMedicalRefusal, string) Call( IMedicalBackend b, Connection c, long target = 0 ) => MedicalCallEms( b, c, target );
	internal (DrnMedicalRefusal, string) Accept( IMedicalBackend b, Connection c, Guid id ) => MedicalAcceptCall( b, c, id );
	internal (DrnMedicalRefusal, string) Revive( IMedicalBackend b, Connection c, Guid id ) => MedicalReviveCall( b, c, id );
	internal (DrnMedicalRefusal, string) Cancel( Connection c ) => MedicalCancelCall( c );
	internal void NpcArrives( IMedicalBackend b, MedicalCall call, double now ) => MedicalNpcRevive( b, call, now );
}
