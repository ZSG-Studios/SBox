using DarkRPNext;

/// <summary>
/// Custody hooks for Government (PauseReports rulings "Detained players' weapons" and "Custody spawn").
/// While a player is in custody they hold no weapons: every weapon spawned from its own prefab is taken from their hands
/// (physics and tool gun included), owned weapon items stay in their inventory and are not given, and anything picked up is
/// taken again. On release the starting tools, job loadout and owned weapons come back. A detained player who respawns goes
/// back to their cell (Custody's TryCustodySpawn) instead of a job spawn or a revive at the body.
/// </summary>
public sealed partial class GameManager
{
	private double nextCustodyHold;
	// Accounts in custody at the last check; read every tick by Equipment's weapon sync.
	private readonly HashSet<long> custodyHeldAccounts = new();

	internal bool InCustodyHold( long account ) => custodyHeldAccounts.Contains( account );

	partial void CustodySpawnAt( Connection owner, ref bool placed, ref Transform location )
	{
		if ( owner is null || !TryCustodySpawn( owner, out var destination ) ) return;
		placed = true;
		location = destination;
	}

	partial void AdvanceCustodyWeapons()
	{
		var now = RealTime.NowDouble;
		if ( now < nextCustodyHold || !Application.IsDedicatedServer || !Networking.IsHost ) return;
		nextCustodyHold = now + 1;
		var held = new HashSet<long>();
		if ( RpConfig.Current?.Enabled( "Custody" ) == true )
			foreach ( var session in sessions.Values )
				if ( session.Owner is { } owner && ProfileReady( owner ) && CustodySecondsLeft( owner.SteamId.Value ) > 0 )
					held.Add( owner.SteamId.Value );
		var changed = new HashSet<long>( held );
		changed.SymmetricExceptWith( custodyHeldAccounts );
		custodyHeldAccounts.Clear();
		custodyHeldAccounts.UnionWith( held );
		foreach ( var account in held.Concat( changed ).Distinct() )
		{
			if ( UniqueJobMember( account ) is not { } owner || FindLivePlayer( owner ) is not { } player || !player.IsValid() ) continue;
			try { DrnLoadoutGuard.Enforce( player, new HashSet<string>( StringComparer.Ordinal ) ); }
			catch ( Exception e ) { Log.Warning( $"Custody weapon check skipped: {e.Message}" ); }
		}
	}
}
