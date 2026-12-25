global using System.Text;
namespace Sandbox { public static class Stub { } }
public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name ) { } public string Help { get; set; } }
public static class Log { public static void Info( object o ) { } public static void Warning( object o ) { } }
public record struct SteamId( long Value );
public sealed class Connection
{
	public Guid Id = Guid.NewGuid(); public SteamId SteamId = new( 76561198000000001 ); public string DisplayName = "Ann";
	public static Connection Local = new();
}
public static class Rpc { public static IDisposable FilterInclude( Connection c ) => new Nothing(); private sealed class Nothing : IDisposable { public void Dispose() { } } }
namespace DarkRPNext
{
	public static class DrnDevSession { public static bool Active = true; }
}
public sealed class DevProfile { public int Wallet = 100000; }
public sealed partial class GameManager
{
	public static GameManager Current = new();
	public readonly DevProfile Profile = new();
	partial void DevBusinessRead( Connection caller, byte action, string business, Guid request );
	partial void DevBusinessAct( Connection caller, byte action, string business, long player, string role, int a, int b, int c, bool flag, string text, Guid request );
	private DevProfile DevSessionFor( Connection caller ) => Profile;
	private void DevBankPush( DevProfile dev ) { }
}
public sealed partial class GameManager
{
	public const char BusinessInviteSeparator = '\u001e';
	public readonly Dictionary<string, object[]> Got = new();
	private void ReceiveBusinessApplications( params object[] a ) => Got["BusinessApplications"] = a;
	private void ReceiveBusinessContracts( params object[] a ) => Got["BusinessContracts"] = a;
	private void ReceiveBusinessDirectory( params object[] a ) => Got["BusinessDirectory"] = a;
	private void ReceiveBusinessFoundOptions( params object[] a ) => Got["BusinessFoundOptions"] = a;
	private void ReceiveBusinessLog( params object[] a ) => Got["BusinessLog"] = a;
	private void ReceiveBusinessMine( params object[] a ) => Got["BusinessMine"] = a;
	private void ReceiveBusinessOpenings( params object[] a ) => Got["BusinessOpenings"] = a;
	private void ReceiveBusinessOverview( params object[] a ) => Got["BusinessOverview"] = a;
	private void ReceiveBusinessResult( params object[] a ) => Got["BusinessResult"] = a;
	private void ReceiveBusinessServices( params object[] a ) => Got["BusinessServices"] = a;
	private void ReceiveCityBudget( params object[] a ) => Got["CityBudget"] = a;
	private void ReceiveCityBudgetLog( params object[] a ) => Got["CityBudgetLog"] = a;
	private void ReceiveCityPay( params object[] a ) => Got["CityPay"] = a;
}
public record struct Vector3( float x, float y, float z )
{
	public static Vector3 Zero => default;
	public float Distance( Vector3 o ) => 0;
}
public sealed class Player { public Vector3 WorldPosition; public static Player FindLocalPlayer() => null; }
public static class Objects { public static bool IsValid( this object o ) => o is not null; }
public sealed partial class GameManager
{
	public void Read( DarkRPNext.DrnBusinessAction kind, string business ) => DevBusinessRead( Connection.Local, (byte)kind, business, Guid.NewGuid() );
}
