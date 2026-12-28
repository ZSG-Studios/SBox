global using DarkRPNext;
global using DarkRPNext.Client;

public static class Application { public static bool IsDedicatedServer = true; }
public static class Networking { public static bool IsHost = true; }
public static class Time { public static double NowDouble = 100; }
public static class RealTime { public static double NowDouble = 100; }
public static class GamePreferences { public static bool DrawHud = true; }
public sealed class Connection( string name )
{
	public static readonly List<Connection> All = new();
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	public Guid Id = Guid.NewGuid();
	public bool IsActive = true;
	public string DisplayName = name;
}
public static class Rpc
{
	public static Connection Caller;
	public sealed class HostAttribute : Attribute { }
	public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags = flags; }
	public static List<Connection> Sent = new();
	public static IDisposable FilterInclude( Connection to ) { Sent.Add( to ); return null; }
}
public enum NetFlags { HostOnly }

namespace DarkRPNext
{
	public static class Placeholder { }
}
namespace DarkRPNext.Client
{
	public enum PointerEvents { None }
	public sealed class Styles { public PointerEvents PointerEvents; }
	public sealed class Sheets { public void Load( string path ) { } }
	public class Panel
	{
		public readonly Styles Style = new();
		public readonly Sheets StyleSheet = new();
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual int BuildHash() => 0;
		public int Hash() => BuildHash();
	}
	public static class DrnTheme { public static int Revision; }
	public static class DrnThemeSheet { public static bool HighContrast; }
	public static class DrnPlayerHud { public static float BackgroundRevision; }
	public partial class DrnObjective
	{
		private object chips;
		private static object Chips() => null;
		private int ChipsHash() => chips is null ? 0 : 1;
		public string Shown => Showing ? text : "";
	}
}

public enum DrnTaxiStage { Called, Riding }
internal static class DrnServiceWire { public static string Text( string s ) => s; }
internal sealed record Recipient( string Title, string Address );
internal sealed record Parcel( Connection Courier, Recipient Recipient );
internal sealed record TaxiCall( Connection Driver, Connection Customer, DrnTaxiStage Stage );
internal sealed record RepairJob( Connection Mechanic, string Work, string VehicleName );

public sealed partial class GameManager
{
	public static GameManager Current { get; set; }
	public readonly HashSet<Guid> Ready = new();
	private bool ProfileReady( Connection c ) => Ready.Contains( c.Id );
	public Connection Local;
	private bool HasLocalRecipient( Guid to ) => Local?.Id == to;
	private readonly Dictionary<Guid, Parcel> parcels = new();
	private readonly Dictionary<Guid, TaxiCall> taxiCalls = new();
	private readonly Dictionary<Guid, RepairJob> repairJobs = new();
	private readonly Dictionary<Connection, string> serviceObjectives = new();
}

// Settings · HUD · Objective indicators.
public static class DrnPlayerSettings { public static string Objectives = "on"; public static string Effective( string id ) => Objectives; }
