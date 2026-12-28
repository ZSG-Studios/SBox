#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session (R-24): <c>rp_dev_page_state shop loading|error|off</c> forces this page's loading or error state.
/// Turning it off reloads the page. Inactive outside the dev session (DrnDevPageState.For answers None).
/// </summary>
public partial class DrnShopPage
{
	private int forcedRevision = DrnDevPageState.Revision;

	partial void ForcePageState( ref DrnPage.Status state )
	{
		switch ( DrnDevPageState.For( "shop" ) )
		{
			case DrnDevPageState.Forced.Loading: state = DrnPage.Status.Loading; break;
			case DrnDevPageState.Forced.Error: state = DrnPage.Status.Error; break;
		}
	}

	partial void TickForced()
	{
		if ( forcedRevision == DrnDevPageState.Revision ) return;
		forcedRevision = DrnDevPageState.Revision;
		if ( started && DrnDevPageState.For( "shop" ) == DrnDevPageState.Forced.None ) Reload();
	}
}
#endif
