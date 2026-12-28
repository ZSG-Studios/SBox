namespace DarkRPNext.Client;

/// <summary>Editor dev session only (R-24): Screen Check forces the page's loading and error states with
/// <c>rp_dev_page_state property|property.access loading|error|off</c>. Outside the dev session
/// <see cref="DrnDevPageState.For"/> is always None, so none of this changes the real page.</summary>
public partial class DrnPropertyPage
{
	private const string ForceKeyPage = "property", ForceKeyAccess = "property.access";

	private int devRevision = DrnDevPageState.Revision;

	private static DrnDevPageState.Forced ForcedPage => DrnDevPageState.For( ForceKeyPage );

	/// <summary>A forced access load sends nothing: loading stays (no timeout), error fails at once with Retry.</summary>
	private bool ForcedAccess()
	{
		switch ( DrnDevPageState.For( ForceKeyAccess ) )
		{
			case DrnDevPageState.Forced.Loading:
				accessToken = System.Guid.Empty;
				accessLoad = AccessLoad.Loading;
				AccessChanged();
				return true;
			case DrnDevPageState.Forced.Error:
				accessToken = System.Guid.Empty;
				accessStatus = DrnPropertyAccessStatus.Ok;
				accessLoad = AccessLoad.Error;
				AccessChanged();
				return true;
			default:
				return false;
		}
	}

	/// <summary>A force changed: show it, and read the access list again if it was read, so Retry after off is seen.</summary>
	private void TickDevState()
	{
		if ( devRevision == DrnDevPageState.Revision ) return;
		devRevision = DrnDevPageState.Revision;
		sinceWait = 0;
		signature = 0;
		if ( accessLoad != AccessLoad.NotRead ) ReadAccess( false );
		StateHasChanged();
	}
}
