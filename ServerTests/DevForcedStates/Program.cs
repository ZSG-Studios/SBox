// R-24: rp_dev_page_state services|reports loading|error shows that state and sends nothing; off loads the page again.
// How the states look is not covered.
using DarkRPNext.Client;
using Forced = DarkRPNext.Client.DrnDevPageState.Forced;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	DrnDevSession.Active = true;
	foreach ( var key in new[] { "services", "reports" } ) Check( DrnDevPageState.Keys.Contains( key ), key + " is a listed key" );

	// Services: forced while the page is open, and before it opens.
	foreach ( var openFirst in new[] { true, false } )
	{
		DrnDevPageState.Set( "clear" );
		var page = new DrnServicesPage();
		if ( openFirst ) { page.Tick(); Check( page.Status == DrnPage.Status.Ready, "services loads" ); }
		DrnDevPageState.Set( "services", "error" );
		var sent = GameManager.Requests;
		page.Tick();
		Check( page.Status == DrnPage.Status.Error, "services: forced error" );
		page.Retry();
		Check( page.Status == DrnPage.Status.Error && GameManager.Requests == sent, "services: Retry fails again and sends nothing" );
		DrnDevPageState.Set( "services", "loading" );
		page.Tick();
		RealTime.NowDouble += 60;
		page.Tick();
		Check( page.Status == DrnPage.Status.Loading && GameManager.Requests == sent, "services: forced loading never times out" );
		DrnDevPageState.Set( "services", "off" );
		page.Tick();
		Check( page.Status == DrnPage.Status.Ready && GameManager.Requests == sent + 1, "services: off asks the server again" );
	}

	foreach ( var openFirst in new[] { true, false } )
	{
		DrnDevPageState.Set( "clear" );
		var page = new DrnReportsPage();
		if ( openFirst ) { page.Tick(); Check( page.Status == DrnPage.Status.Ready, "reports loads" ); }
		DrnDevPageState.Set( "reports", "error" );
		var sent = DarkRPNext.Api.ReportActions.Requests;
		page.Tick();
		Check( page.Status == DrnPage.Status.Error, "reports: forced error" );
		page.Retry();
		Check( page.Status == DrnPage.Status.Error && DarkRPNext.Api.ReportActions.Requests == sent, "reports: Retry fails again and sends nothing" );
		DrnDevPageState.Set( "reports", "loading" );
		page.Tick();
		RealTime.NowDouble += 60;
		page.Tick();
		Check( page.Status == DrnPage.Status.Loading && DarkRPNext.Api.ReportActions.Requests == sent, "reports: forced loading never times out" );
		DrnDevPageState.Set( "reports", "off" );
		page.Tick();
		Check( page.Status == DrnPage.Status.Ready && DarkRPNext.Api.ReportActions.Requests == sent + 2, "reports: off asks the server again" );
	}

	DrnDevPageState.Set( "services", "error" );
	DrnDevSession.Active = false;
	Check( DrnDevPageState.For( "services" ) == Forced.None, "nothing is forced outside the dev session" );

	Console.WriteLine( $"DevForcedStates: {passed} checks passed" );
} );
