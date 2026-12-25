public static class Networking { public static bool IsHost = true; }
public static class RealTime { public static double NowDouble = 100; public static float Now => (float)NowDouble; }
public sealed class Connection { public Guid Id = Guid.NewGuid(); }
public enum NetFlags { HostOnly }
public static class Rpc
{
	public sealed class BroadcastAttribute( NetFlags flags ) : Attribute { public NetFlags Flags = flags; }
	public static List<Connection> Sent = new();
	public static IDisposable FilterInclude( Connection to ) { Sent.Add( to ); return null; }
}
// The notice file still names the namespace; cards go to NotifyDouble.
namespace Sandbox.UI { internal static class Unused { } }
