namespace DarkRPNext;

/// <summary>
/// Host: Sandbox's duplicator copies whatever it is pointed at (MakeCopy has no ownership check). Patch 0003 raises
/// <see cref="IDuplicatorCopyEvents.OnCopying"/> before the copy is taken; this cancels it when any root the copy would
/// take is a city fixture (non-admins) or a paid build or a tracked root refused by Sandbox. The player gets CityProperty or NotYours.
/// </summary>
internal sealed class DrnCopyGuard : GameObjectSystem<DrnCopyGuard>, IDuplicatorCopyEvents
{
	public DrnCopyGuard( Scene scene ) : base( scene ) { }

	void IDuplicatorCopyEvents.OnCopying( DuplicatorCopyEvent e )
	{
		if ( e is null || e.Cancelled || !Networking.IsHost || e.Caller is null || e.Caller.IsHost ) return;
		var admin = Permissions.Has( e.Caller, Permissions.Admin );
		var protection = BuildLedger.Enabled ? BuildLedger.Get( Scene ) : null;
		try
		{
			foreach ( var root in e.Objects ?? (IReadOnlyList<GameObject>)new[] { e.Target } )
			{
				if ( !root.IsValid() ) continue;
				if ( !admin && DrnCityLock.IsCity( root ) ) { Refuse( e, DrnBuildRefusal.CityProperty ); return; }
				if ( protection is null || protection.OwnerAccount( root ) is null ) continue;
				if ( protection.IsPaid( root ) || !root.HasAccess( e.Caller ) ) { Refuse( e, DrnBuildRefusal.NotYours ); return; }
			}
		}
		catch ( Exception ex )
		{
			Log.Warning( $"Protection: copy check failed, refusing: {ex.Message}" );
			e.Cancel();
		}
	}

	private static void Refuse( DuplicatorCopyEvent e, DrnBuildRefusal reason )
	{
		e.Cancel();
		DrnBuildRefusals.Send( e.Caller, reason );
	}
}
