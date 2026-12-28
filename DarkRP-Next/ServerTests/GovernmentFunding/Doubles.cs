using DarkRPNext;

namespace DarkRPNext { internal enum BankPostResult { Unavailable, Refused, Applied, Repeated } }
public readonly record struct SteamId( long Value );
public sealed class Connection { public Guid Id = Guid.NewGuid(); public SteamId SteamId; public string DisplayName = "Player"; }
public static class Log { public static void Info( string _ ) { } public static void Warning( string _ ) { } }

public sealed partial class GameManager
{
	internal BusinessBook businessBook;
	private BusinessBook LoadedBusinessBook => businessBook;
	private object BusinessLedger => this;
	private ConfigDouble businessConfig = new();
	private long BusinessNow => 2;
	private long CityHead => 0;
	private int SalesTaxPercent => 0;
	internal readonly List<BusinessEntry> Posted = new();
	private BankPostResult PostBusiness( BusinessEntry entry ) { Posted.Add( entry ); return BankPostResult.Applied; }
	private DrnBusinessRefusal? RetryUncertain( Guid receipt ) => null;
	private bool ProfileReady( Connection c ) => true;
	private int CashShare( Connection c, int amount ) => 0;
	private void AfterPay( BusinessEntry entry ) { }
	private sealed class ConfigDouble { public (bool Enabled, int Unused) Current => (true, 0); }
}


namespace Sandbox { public static class FileSystem { public static Mem Data { get; } = new(); }
	public class Mem { public bool FileExists( string path ) => false; public string ReadAllText( string path ) => ""; public bool DirectoryExists( string path ) => true; public void CreateDirectory( string path ) { } public Stream OpenWrite( string path, FileMode mode ) => new MemoryStream(); } }
