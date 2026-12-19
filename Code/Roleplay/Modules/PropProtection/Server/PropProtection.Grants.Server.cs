namespace DarkRPNext;

internal sealed partial class PropProtection
{
	/// <summary>
	/// Account-level build grants kept by another module (Parties: direct grants, friends, party), registered through
	/// <see cref="Api.Rp.Props.SetGrantRule"/>: may account <c>actor</c> do <c>action</c> to a prop owned by account
	/// <c>owner</c>, through a tool or context action (<c>tool</c> true) or the physgun (false)? Asked only for someone who is not the owner and holds no per-prop share or trusted-builder grant.
	/// Host only; null when no module registered one.
	/// </summary>
	private static Func<long, long, PropAction, bool, bool> grantRule;
	private static object grantRuleToken;

	internal static IDisposable SetGrantRule( Func<long, long, PropAction, bool, bool> rule )
	{
		var token = new object();
		grantRule = rule;
		grantRuleToken = token;
		return new GrantRelease( token );
	}

	private sealed class GrantRelease( object token ) : IDisposable
	{
		public void Dispose()
		{
			if ( !ReferenceEquals( grantRuleToken, token ) ) return;
			grantRule = null;
			grantRuleToken = null;
		}
	}

	// A failing or absent rule grants nothing. Paid props never delete or duplicate, whoever asks.
	private static bool GrantAllows( PropPolicy policy, long actor, PropAction action )
	{
		if ( grantRule is not { } rule || policy.Paid && action is PropAction.Delete or PropAction.Duplicate ) return false;
		if ( policy.Owner <= 0 || actor <= 0 || policy.Owner == actor ) return false;
		try { return rule( policy.Owner, actor, action, askingForTool ); }
		catch ( Exception ) { return false; }
	}
}
