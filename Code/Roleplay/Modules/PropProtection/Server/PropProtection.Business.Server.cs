namespace DarkRPNext;

internal sealed partial class PropProtection
{
	/// <summary>
	/// Business's interior rule (registered through <see cref="Api.Rp.Props.SetBusinessRule"/>): may
	/// <c>actor</c> do <c>action</c> to a prop owned by <c>ownerAccount</c> standing at <c>position</c>? Asked only
	/// for someone who is not the owner and holds no share. Host only; null when Business is off or absent.
	/// </summary>
	private static Func<long, Connection, Vector3, PropAction, bool> businessRule;
	private static object businessRuleToken;

	internal static IDisposable SetBusinessRule( Func<long, Connection, Vector3, PropAction, bool> rule )
	{
		var token = new object();
		businessRule = rule;
		businessRuleToken = token;
		return new Release( token );
	}

	private sealed class Release( object token ) : IDisposable
	{
		public void Dispose()
		{
			if ( !ReferenceEquals( businessRuleToken, token ) ) return;
			businessRule = null;
			businessRuleToken = null;
		}
	}

	// A failing or absent rule grants nothing. Paid props never delete or duplicate, whoever asks.
	private static bool BusinessAllows( PropPolicy policy, Connection actor, GameObject go, PropAction action )
	{
		if ( businessRule is not { } rule || policy.Paid && action is PropAction.Delete or PropAction.Duplicate ) return false;
		if ( policy.Owner <= 0 || policy.Owner == (long)actor.SteamId ) return false;
		try { return rule( policy.Owner, actor, (go.Root ?? go).WorldTransform.Position, action ); }
		catch ( Exception ) { return false; }
	}
}
