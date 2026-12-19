using System;
using Sandbox;

#if !SERVER
namespace DarkRPNext.Client;

/// <summary>Editor dev session helpers for screen checks (Docs/Team/screenchecks/ui-city.md). Inactive outside the dev
/// session: they only open the page on a tab and hold the page's own replies so loading and error can be seen.</summary>
public partial class DrnCityPage
{
	/// <summary>While set, the page drops every reply it receives, so it shows loading and then its error after the timeout.</summary>
	private static bool devHold;

	private static bool DevHeld => devHold && DrnDevSession.Active;

	[ConCmd( "rp_dev_city", Help = "Editor dev session: open the M menu on City at a tab: overview, government, places, map, budget, permits, notices." )]
	public static void DevOpenCityCommand( string tab = "overview" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_city works only in the editor dev session (rp_dev_session 1)." ); return; }
		var id = (tab ?? "").Trim().ToLowerInvariant();
		if ( id is not (Overview or GovernmentTab or PlacesTab or MapTab or BudgetTab or PermitsTab or NoticesTab) )
		{
			Log.Info( "rp_dev_city <overview|government|places|map|budget|permits|notices>" );
			return;
		}
		pendingTab = id;
		if ( livePage.IsValid() && !livePage.IsDeleting ) return;
		if ( !DrnMenu.ShowPage( "city" ) ) { pendingTab = null; Log.Info( "rp_dev_city: the M menu couldn't open from here." ); }
	}

	[ConCmd( "rp_dev_city_hold", Help = "Editor dev session: 1 makes the City page drop its replies (loading, then the error with Retry after 6 s); 0 lets them through." )]
	public static void DevHoldCityCommand( int hold = 1 )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_city_hold works only in the editor dev session (rp_dev_session 1)." ); return; }
		devHold = hold != 0;
		Log.Info( devHold ? "City page: replies held." : "City page: replies let through." );
	}

	/// <summary>While set, every city summary the page receives is replaced by this one (Overview election and poll states).</summary>
	private static CitySummary? devSummary;

	private static bool DevSummaryOn => devSummary is not null && DrnDevSession.Active;

	[ConCmd( "rp_dev_city_election", Help = "Editor dev session: rp_dev_city_election <none|nominations|voting|term|off> [poll 0|1] forces the City Overview's election phase and open poll; off returns to the host's summary." )]
	public static void DevElectionCommand( string phase = "", int poll = 0 )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_city_election works only in the editor dev session (rp_dev_session 1)." ); return; }
		CityElectionPhase? value = (phase ?? "").Trim().ToLowerInvariant() switch
		{
			"none" => CityElectionPhase.None,
			"nominations" => CityElectionPhase.Nominations,
			"voting" => CityElectionPhase.Voting,
			"term" => CityElectionPhase.Term,
			_ => null,
		};
		if ( value is null && !string.Equals( phase?.Trim(), "off", StringComparison.OrdinalIgnoreCase ) )
		{
			Log.Info( "rp_dev_city_election <none|nominations|voting|term|off> [poll 0|1]" );
			return;
		}
		devSummary = value is { } p
			? new CitySummary( true, true, p == CityElectionPhase.Term ? "Dev Mayor" : "", p, p == CityElectionPhase.None ? 0 : 300,
				poll != 0 ? "Should the city build a new park downtown?" : "", poll != 0 ? 600 : 0, livePage.IsValid() ? livePage.summary.ActiveLaws : 0 )
			: null;
		Log.Info( devSummary is null ? "City Overview: the host's summary again." : $"City Overview: forced {value}{(poll != 0 ? " with an open poll" : "")}." );
		if ( livePage.IsValid() && !livePage.IsDeleting ) livePage.Reload();
	}
}
#endif
