/// <summary>Only the host script handles these synchronous calls. No player RPC accepts this object.</summary>
public sealed class DrnSafeguardRequest
{
	public string Operation { get; internal init; }
	public Connection Caller { get; internal init; }
	public GameObject Target { get; internal init; }
	public Connection Recipient { get; internal init; }
	public string Key { get; internal init; }
	public bool Allow { get; internal init; }
	public int Seconds { get; internal init; }
	public int Limit { get; internal init; }
}

#if !SERVER
// The editor validates host script signatures against the client assembly too.
// Authority exists only on the dedicated server.
public static class DrnSafeguardBridge
{
	public static void Bind( Scene scene, Func<DrnSafeguardRequest, bool> handler, Action<GameObject> collision ) { }
	public static bool GroupAllows( Connection owner, Connection actor, GameObject target ) => false;
}
#endif
