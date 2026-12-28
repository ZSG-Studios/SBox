namespace DarkRPNext;

/// <summary>
/// Host: the operator's <c>PropSpawnCost</c> (money per spawned or pasted root, 0 = free; Settings 5f0e7e2), charged through
/// Banking (<c>GameManager.BankCharge</c>, 39ce2ed: carried cash when it covers it, else bank, to the city treasury) after
/// every building check passes. A player who can't pay gets <see cref="DrnBuildRefusal.NoFunds"/> and the objects are removed.
/// </summary>
internal static class DrnPropCost
{
	internal static bool Charge( Connection actor, int roots )
	{
		if ( actor is null || roots <= 0 || !Networking.IsHost ) return true;
		var each = RpConfig.Current?.PropSpawnCost ?? 0;
		if ( each <= 0 ) return true;
		var amount = (long)each * roots;
		if ( amount > int.MaxValue || GameManager.Current is not { } manager )
		{
			DrnBuildRefusals.Send( actor, DrnBuildRefusal.NoFunds );
			return false;
		}

		DrnBankRefusal result;
		try { result = manager.BankCharge( actor, (int)amount, roots == 1 ? "Prop spawn" : $"Prop spawn x{roots}", Guid.NewGuid() ); }
		catch ( Exception ex ) { Log.Warning( $"Protection: prop spawn charge failed: {ex.Message}" ); result = DrnBankRefusal.Unavailable; }
		if ( result == DrnBankRefusal.None ) return true;
		DrnBuildRefusals.Send( actor, DrnBuildRefusal.NoFunds );
		return false;
	}
}
