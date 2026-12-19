namespace DarkRPNext.Client;

#if !SERVER
/// <summary>
/// Editor dev session only: <c>rp_dev_page_state atm &lt;loading|error|off&gt;</c> forces Recent activity into its loading
/// or error state (<see cref="DrnDevPageState"/>); the open screen reloads it when a force changes, so Retry can be seen.
/// </summary>
public partial class DrnAtmScreen
{
	private int devRevision = DrnDevPageState.Revision;

	partial void DevForceActivity( ref bool forced )
	{
		switch ( DrnDevPageState.For( "atm" ) )
		{
			case DrnDevPageState.Forced.Loading:
				forced = true;
				break;
			case DrnDevPageState.Forced.Error:
				activityRequest = Guid.Empty;
				activityState = Load.Failed;
				forced = true;
				break;
		}
	}

	partial void DevTick( double now )
	{
		if ( devRevision != DrnDevPageState.Revision )
		{
			devRevision = DrnDevPageState.Revision;
			LoadActivity();
		}
		if ( DrnDevPageState.For( "atm" ) == DrnDevPageState.Forced.Loading ) activitySince = now;
	}
}
#endif
