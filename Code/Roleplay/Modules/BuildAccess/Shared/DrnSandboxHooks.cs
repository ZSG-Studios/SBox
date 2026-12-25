namespace DarkRPNext;

/// <summary>
/// What our two small hooks in Sandbox call (Tools/Sandbox/hooks): <c>GameObject.HasAccess</c> and <c>ISpawner.Create</c>.
/// They only ask; every rule is ours, on the server. If our side fails or is not there yet, the answer is no.
/// </summary>
internal static partial class DrnSandboxHooks
{
	/// <summary>
	/// Asked by <c>HasAccess</c> for everyone but the host. <paramref name="asking"/> is the name of the method that asked.
	/// True and false are final; null leaves it to Sandbox's own ownership rule.
	/// </summary>
	internal static bool? Access( GameObject target, Connection caller, string asking )
	{
		bool? answer = null;
#if SERVER
		if ( Networking.IsHost )
		{
			try { answer = Decide( target, caller, asking ); }
			catch ( Exception e )
			{
				Failed( e );
				answer = false;
			}
		}
#endif
		return answer;
	}

	/// <summary>
	/// Asked before Sandbox makes a spawner, so nothing is fetched for a request we refuse. The menus of a client or an
	/// editor host only draw with it, and are never refused here.
	/// </summary>
	internal static bool RefusesSpawner( string type, string path )
	{
		var refused = false;
#if SERVER
		if ( Networking.IsHost && Application.IsDedicatedServer )
		{
			try { refused = !Spawner( type, path, Rpc.Caller ); }
			catch ( Exception e )
			{
				Failed( e );
				refused = true;
			}
		}
#endif
		return refused;
	}
}
