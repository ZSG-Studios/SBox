// Engine and other-module stand-ins. Notices, events, job changes and charges are recorded, not performed.
global using DarkRPNext;

public struct SteamIdDouble { public long Value; }
public sealed class Connection
{
	public static List<Connection> All = new();
	public Guid Id = Guid.NewGuid();
	public SteamIdDouble SteamId;
	public string DisplayName;
	public bool IsActive = true;
	public string Job = "drn.citizen";
	public bool Ready = true, Staff, Police, CityHall;
	public int Bank = 1000, Custody;
	public readonly List<string> Told = new();
	public Connection( long account, string name ) { SteamId = new() { Value = account }; DisplayName = name; }
}
public static class FileSystem { public static FileDouble Data = new(); }
public sealed class FileDouble { public bool FileExists( string p ) => false; public string ReadAllText( string p ) => ""; public void CreateDirectory( string p ) { } public void WriteAllText( string p, string t ) { } }
public static class RealTime { public static double NowDouble = 1000; }
public static class Log { public static readonly List<string> Lines = new(); public static void Warning( string s ) => Lines.Add( s ); }
public struct Vector3
{
	public float x, y, z;
	public static Vector3 Up => new() { z = 1 };
	public static Vector3 operator *( Vector3 v, float f ) => new() { x = v.x * f, y = v.y * f, z = v.z * f };
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new() { x = a.x + b.x, y = a.y + b.y, z = a.z + b.z };
}
public sealed class Player
{
	public float Health = 100;
	public bool Roofed;
	public Vector3 WorldPosition;
	public object GameObject => this;
	public bool IsValid() => true;
}
public sealed class Scene { public TraceDouble Trace => new(); }
public struct TraceDouble
{
	private object ignore;
	public TraceDouble Ray( Vector3 a, Vector3 b ) => this;
	public TraceDouble IgnoreGameObjectHierarchy( object go ) { ignore = go; return this; }
	public TraceDouble WithoutTags( string tag ) => this;
	public (bool Hit, int Unused) Run() => (((Player)ignore).Roofed, 0);
}

namespace DarkRPNext.Api
{
	public sealed record JobRow( string Id, string Name );
	public static class Rp
	{
		public static class Server { public static bool HasStaffCapability( Connection c, string capability ) => c.Staff; }
		public static class CityOffice { public static Connection Mayor; public static bool IsMayor( Connection c ) => c == Mayor; }
		public static class Jobs
		{
			public static IEnumerable<JobRow> GetAll() => new[] { new JobRow( "drn.police", "Police officer" ) };
			public static string GetCanonicalId( string id ) => id;
		}
	}
}

namespace DarkRPNext
{
	internal sealed class GovernmentConfigDouble { internal GovernmentPolicy Current = GovernmentPolicy.Defaults; }
}

public sealed class SessionDouble { }

public sealed partial class GameManager
{
	internal readonly GovernmentConfigDouble governmentConfig = new();
	public void Policy( string json ) => governmentConfig.Current = GovernmentPolicy.Parse( json );
	private readonly Dictionary<Guid, SessionDouble> sessions = new();
	private AccountsDouble Accounts => new();
	private sealed class AccountsDouble { public object Get( Guid id ) => new(); }
	private string SessionJobId( object profile, SessionDouble session ) => Connection.All.First( c => sessions.TryGetValue( c.Id, out var s ) && ReferenceEquals( s, session ) ).Job;
	public void Join( Connection c ) { Connection.All.Add( c ); sessions[c.Id] = new(); }
	public Scene Scene = new();
	public long CityHead;
	public readonly List<string> Notices = new(), Events = new(), Audit = new(), Returned = new();
	public readonly Dictionary<Connection, Player> Pawns = new();
	public bool RefuseJobChange;
	public int StatusPushes;
	private int CustodySecondsLeft( long account ) => Connection.All.First( c => c.SteamId.Value == account ).Custody;
	private Connection[] CitizensOnline() => Connection.All.Where( c => c.IsActive && c.Ready ).ToArray();
	private bool ProfileReady( Connection c ) => c.Ready;
	private void AuditGovernment( string line ) => Audit.Add( line );
	private void CityNotice( string line, DarkRPNext.Client.DrnNotifyKind kind = default ) => Notices.Add( line );
	private void PushGovernmentStatusToAll() => StatusPushes++;
	internal void CivicEvent( string icon, string title, string body ) => Events.Add( title + " | " + body );
	private bool ReturnToCitizen( Connection target, string why )
	{
		if ( RefuseJobChange ) return false;
		Returned.Add( why );
		target.Job = "drn.citizen";
		return true;
	}
	private bool IsMayorNow( Connection c ) => CityHead == c.SteamId.Value;
	private bool IsPoliceOnDuty( Connection c ) => c.Police;
	private bool OnDutyInType( Connection c, string type ) => c.CityHall;
	private Player FindLivePlayer( Connection c ) => Pawns.GetValueOrDefault( c );
	private void Reply( Connection c, string text ) => c.Told.Add( text );
	private DrnGovernmentRefusal ChargeCity( Connection c, int amount, int unused, out string detail )
	{
		detail = null;
		if ( c.Bank < amount ) return DrnGovernmentRefusal.Unavailable;
		c.Bank -= amount;
		return DrnGovernmentRefusal.None;
	}

	// Doors into the private host methods.
	public DrnGovernmentRefusal Start( Connection caller, Connection target, string reason ) => StartDemotion( caller, target, reason, RealTime.NowDouble, out _ );
	public DrnGovernmentRefusal Vote( Connection caller, int choice ) => CastDemotionBallot( caller, choice, out _ );
	public void DemotionTick() => AdvanceDemotion( RealTime.NowDouble );
	public DrnDemotionVote? Ballot( Connection reader ) => DemotionFor( reader );
	public DrnGovernmentRefusal Mayor( Connection caller, DrnGovernmentAction action, string text = "", int number = 0, int amount = 0, Guid target = default ) =>
		MayorAction( caller, action, text, number, amount, target, out _ );
	public void Emergencies() { EmergencyTick(); AdvanceCurfew( RealTime.NowDouble ); }
	public Guid EmergencyId => emergency?.Id ?? Guid.Empty;
	public DrnCityAnnouncement[] Announcements => cityAnnouncements.ToArray();
	private static long GovernmentUnix => (long)RealTime.NowDouble;
}
