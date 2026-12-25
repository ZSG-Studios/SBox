#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session (R-24): <c>rp_dev_page_state payments loading|error|off</c> forces this page's loading or error
/// state. Inactive outside the dev session (DrnDevPageState.For answers None).
/// </summary>
public partial class DrnPaymentsPage
{
	partial void ForcePageState( ref DrnPage.Status state )
	{
		switch ( DrnDevPageState.For( "payments" ) )
		{
			case DrnDevPageState.Forced.Loading: state = DrnPage.Status.Loading; break;
			case DrnDevPageState.Forced.Error: state = DrnPage.Status.Error; break;
		}
	}
}
#endif
