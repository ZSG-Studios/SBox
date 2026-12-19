namespace DarkRPNext;

/// <summary>
/// Host: listens to Sandbox patch 0001 (<see cref="IOwnableAccessEvents.OnAccessDenied"/>, raised only after Ownable's own
/// owner/admin rule refused) and grants the caller when PropProtection's ledger says the prop's owner allowed it:
/// Business staff on their business's props, Parties' account grants. Per-prop shares, city fixtures, players and
/// refused tools are never widened (see <see cref="PropProtection.GrantsAccess"/>). The patch carries no source, so the
/// caller's held toolgun mode is read here.
/// </summary>
internal sealed class DrnAccessGrants : GameObjectSystem<DrnAccessGrants>, IOwnableAccessEvents
{
	public DrnAccessGrants( Scene scene ) : base( scene ) { }

	void IOwnableAccessEvents.OnAccessDenied( OwnableAccessEvent e )
	{
		if ( e is null || e.Granted || !Networking.IsHost || e.Caller is null || !e.Target.IsValid() ) return;
		if ( DrnCityLock.IsCity( e.Target ) ) return;
		if ( PropProtection.Get( Scene ) is not { } protection ) return;
		try
		{
			if ( protection.GrantsAccess( e.Caller, e.Target, HeldMode( e.Caller ) ) ) e.Grant();
		}
		catch ( Exception error )
		{
			Log.Warning( $"Protection: access grant check failed: {error.GetType().Name}." );
		}
	}

	private static string HeldMode( Connection caller ) =>
		Player.FindForConnection( caller ) is { } pawn && pawn.IsValid()
		&& pawn.GetComponent<PlayerInventory>()?.ActiveWeapon is Toolgun gun && gun.GetCurrentMode() is { } mode
			? mode.GetType().Name
			: null;
}
