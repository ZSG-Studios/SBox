using DarkRPNext;

namespace Sandbox
{
	public static class FileSystem { public static Mem Data { get; } = new(); }
	public class Mem
	{
		public Dictionary<string, MemoryStream> Files = new();
		public bool DirectoryExists( string path ) => true;
		public void CreateDirectory( string path ) { }
		public IEnumerable<string> FindFile( string root, string pattern, bool recursive ) => Files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => k[(root.Length + 1)..] );
		public Stream OpenWrite( string path, FileMode mode ) => Files[path] = new MemoryStream();
		public string ReadAllText( string path ) => System.Text.Encoding.UTF8.GetString( Files[path].ToArray() );
		public bool FileExists( string path ) => Files.ContainsKey( path );
	}
}

namespace DarkRPNext { internal enum BankPostResult { Unavailable, Refused, Applied, Repeated } }

public struct Vector3 { public float x, y, z; public static Vector3 operator +( Vector3 a, Vector3 b ) => a; public static Vector3 operator *( Vector3 a, float s ) => a; }
public readonly record struct SteamId( long Value );
public static class Application { public static bool IsDedicatedServer = true; }
public static class Networking { public static bool IsHost = true; }
public static class RealTime { public static double NowDouble = 100; }
public static class Rpc { public static IDisposable FilterInclude( Connection c ) => new Nothing(); private sealed class Nothing : IDisposable { public void Dispose() { } } }
public sealed class Connection { public Guid Id = Guid.NewGuid(); public SteamId SteamId; public string DisplayName = "Player"; }
public sealed class GameObject { }
public sealed class Player { public GameObject GameObject = new(); public (Vector3 Position, Vector3 Forward) EyeTransform; }
public struct TraceResult { public bool Hit; public GameObject GameObject; public Vector3 HitPosition; }
public sealed class SceneDouble
{
	public GameObject LookedAt;
	public TraceDouble Trace => new() { Scene = this };
}
public struct TraceDouble
{
	public SceneDouble Scene;
	public TraceDouble Ray( Vector3 from, Vector3 to ) => this;
	public TraceDouble IgnoreGameObjectHierarchy( GameObject o ) => this;
	public TraceResult Run() => new() { Hit = Scene.LookedAt is not null, GameObject = Scene.LookedAt };
}
public enum PropertyLookupStatus { Missing, Found }
public sealed record DoorGroup( string GroupId );
public sealed record DoorRef( DoorGroup Group );
public sealed record DoorTitle( long Owner );
public sealed record PropertyDoorTitle( DoorTitle Title, DoorRef Door );
public sealed class PropertyTitleLookup
{
	public static readonly PropertyTitleLookup Value = new();
	public readonly Dictionary<GameObject, PropertyDoorTitle> Doors = new();
	public static PropertyTitleLookup Get( SceneDouble scene ) => Value;
	public PropertyLookupStatus Lookup( GameObject door, out PropertyDoorTitle title ) =>
		Doors.TryGetValue( door, out title ) ? PropertyLookupStatus.Found : PropertyLookupStatus.Missing;
}
public static class Log { public static void Info( string _ ) { } public static void Warning( string _ ) { } }
internal static class Businesses { public static int Raised; internal static void RaiseBudget( DrnCityBudgetChange change ) => Raised++; }
public sealed class LedgerDouble
{
	public readonly Dictionary<long, long> Accounts = new();
	public long? Balance( long account ) => Accounts.GetValueOrDefault( account );
}
public sealed class PolicyHolder<T> { public T Current; }

public sealed partial class GameManager
{
	public readonly SceneDouble Scene = new();
	internal BusinessBook businessBook;
	internal readonly PolicyHolder<BusinessPolicy> businessConfig = new();
	internal readonly PolicyHolder<CityBudgetPolicy> cityBudgetConfig = new();
	private CityBudgetRecord cityBudgetRecord;
	private (int Tax, IReadOnlyList<(string Target, int PerTick)> Lines, bool IsDefault, long Mayor)? cityBudgetSeen;
	internal readonly List<DrnCityBudgetChange> cityBudgetChanges = new();
	private const string CityBudgetRoot = "drn_city_budget";
	private const int CityBudgetLogRows = 20;
	public long CityHead;
	public void Watch( long unix ) => WatchBudgetDefault( unix );
	internal long BusinessUnix = 1000;
	public readonly LedgerDouble BusinessLedger = new();
	private long businessPaidTick = -1;
	private double businessPayRetry;
	private readonly HashSet<string> wageWarnings = new();
	private PreviewDouble payPreview;
	public readonly Dictionary<long, long> Banks = new();
	internal readonly List<BusinessEntry> Posted = new();

	private sealed record PreviewDouble( (int IntervalSeconds, int X) Salaries );
	private Connection OnlineAccount( long account ) => new() { DisplayName = "Mayor May" };
	private string BudgetLineName( string target ) => target;
	private void RetryUnsettledPay( long unix, double real ) { }
	private void RecordPay( UnsettledPay pay, long unix ) { }
	private void KeepPay( UnsettledPay pay, double real ) { }
	private Connection WageWarningRecipient( BusinessRecord b ) => null;
	private void Reply( Connection c, string text ) { }
	private void PushBankBalances( Connection c ) { }
	private Player BusinessPawn( Connection caller ) => new();

	/// <summary>The bank and business ledger in one: a player leg needs the money, a receipt pays once.</summary>
	internal BankPostResult PostBusiness( BusinessEntry entry )
	{
		if ( entry?.Valid != true ) return BankPostResult.Refused;
		if ( Posted.Any( e => e.Receipt == entry.Receipt ) ) return BankPostResult.Repeated;
		foreach ( var id in Banks.Keys.ToArray() )
		{
			var delta = BusinessPayouts.PlayerBankDelta( entry, id );
			if ( Banks[id] + delta < 0 ) return BankPostResult.Refused;
		}
		foreach ( var id in Banks.Keys.ToArray() ) Banks[id] += BusinessPayouts.PlayerBankDelta( entry, id );
		foreach ( var account in businessBook.All.Select( b => b.Account ).Append( BusinessAccounts.Treasury ) )
			BusinessLedger.Accounts[account] = BusinessLedger.Accounts.GetValueOrDefault( account ) + BusinessPayouts.DeltaFor( entry, account );
		Posted.Add( entry );
		return BankPostResult.Applied;
	}

	private readonly Dictionary<(Guid Caller, int Read), double> businessNextRequest = new();
	private bool ProfileReady( Connection c ) => c is not null;
	private bool EnsureBusinesses() => true;
	public DrnBusinessRefusal? ReadRefused;
	public (Connection To, string Rows) LogSent;
	private Connection sending;
	private void SendBusinessResult( Connection c, Guid request, DrnBusinessAction kind, DrnBusinessRefusal refusal, string business ) => ReadRefused = refusal;
	private void ReceiveCityBudgetLog( Guid to, Guid request, string rows ) => LogSent = (to == sending.Id ? sending : null, rows);
	public void ReadLog( Connection c ) { sending = c; ReadRefused = null; LogSent = default; BusinessReadOnHost( c, (byte)DrnBusinessAction.BudgetLog, "", Guid.NewGuid() ); }
	public DrnBusinessRefusal Found( Connection caller, long account, string type, string name ) => FoundBusiness( caller, account, name, type, name, BusinessUnix );
	public DrnBusinessRefusal Budget( long mayor, int tax, params (string, int)[] lines ) => SetCityBudget( mayor, tax, lines );
	public void Tick( long unix ) => AdvanceBusinessPay( unix, unix );
	public int Interval => PayInterval;
}
