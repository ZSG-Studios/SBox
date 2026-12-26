new SafeguardRequests().Bind();

/// <summary>Each live connection can trigger eight policy evaluations per second.</summary>
public sealed class SafeguardRequests : SafeguardMenuApi
{
	readonly Dictionary<Guid, int> counts = new();
	double reset;
	readonly Dictionary<Guid, double> offered = new();

	public void Bind()
	{
		SafeguardMenu.Hooks().Host = this;
	}

	// Once a session or map is all a player's machine sends, so once every two seconds is plenty.
	public override void Offer( Connection caller, string accounts )
	{
		if ( !Networking.IsHost || !SafeguardGrants.Online( caller ) || accounts is null || accounts.Length > 1400 ||
			!SafeguardGameItems.Allows( "sharing" ) ) return;
		if ( offered.TryGetValue( caller.Id, out var until ) && RealTime.Now < until && until < RealTime.Now + 3 ) return;
		offered[caller.Id] = RealTime.Now + 2;
		var host = SafeguardHost.For( Game.ActiveScene );
		if ( !host.IsValid() || !host.Active ) return;
		foreach ( var account in accounts.Split( ',' ).Take( 64 ) )
			if ( SafeguardMenu.Account( account ) ) host.KeepBuddy( caller, account );
	}

	public override string Handle( Connection caller, SafeguardRequest request )
	{
		if ( !Networking.IsHost || !SafeguardGrants.Online( caller ) ) return null;
		var now = RealTime.Now;
		if ( now >= reset || reset > now + 1 )
		{
			counts.Clear();
			reset = now + 1;
		}
		counts.TryGetValue( caller.Id, out var count );
		if ( count >= 9 ) return null;
		counts[caller.Id] = count + 1;
		if ( count == 8 ) return SafeguardMenu.Busy;
		var reply = SafeguardUtilities.Handle( caller, request.Op, request.Target, request.Recipient, request.Key, request.Value );
		// Only the server owner's own changes are kept.
		if ( request.Op == "rule" && caller.IsHost && reply.Contains( "\nresult=ok" ) )
		{
			try { SafeguardRuleFile.Save( request.Key, request.Value ); }
			catch ( System.Exception e ) { Log.Warning( $"Safeguard: the rule was not saved. {e.Message}" ); }
		}
		return reply;
	}
}
