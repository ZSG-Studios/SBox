public enum DrnMedicalRefusal { None, NotEnoughMoney, Unavailable }
public enum DrnBusinessLogKind { Service }
public record struct DrnBusinessLogRow( DrnBusinessLogKind Kind, long Amount, long Seller, string SellerName, string Customer, long Unix );
public sealed class Connection { public static Connection Local = new(); public string DisplayName = "Player"; }
public static class Log { public static void Info( string s ) { } }
public sealed class DevState { public long Wallet; }
public sealed class Hospital { public long Balance; public readonly List<DrnBusinessLogRow> Log = new(); }
public sealed class Tuning { public string HospitalBusiness = "drn.hospital"; }
public sealed class GameManager
{
	public long devCash;
	public readonly DevState Dev = new();
	public DevState DevSessionFor( Connection c ) => Dev;
	public Hospital DevFind( string id ) => null;
	public void DevBankPush( DevState dev ) { }
}
public sealed partial class Backend
{
	public GameManager manager;
	private readonly HashSet<Guid> paid = new();
	private readonly Tuning tuning = new();
	private bool devMedBroke;
	private const int CutPercent = 0;
	private const string DevBizHospital = "drn.hospital";
	private const long DevLocalAccount = 1;
}
