using DarkRPNext.Client;

// Roster title (Scoreboard 615a53c): CLAUDE.md allows only "DarkRP Next" as a brand, so the inherited "Sandbox"
// lobby name never shows. DrnScoreboard.ServerTitle is compiled unchanged in DrnServerTitleProbe.
static class ServerTitleChecks
{
	internal static void Run( Action<bool, string> check )
	{
		check( DrnServerTitleProbe.Title( "Harbour City RP", "Some lobby" ) == "Harbour City RP",
			"the configured server name comes first" );
		check( DrnServerTitleProbe.Title( null, "  Night Shift  " ) == "Night Shift" && DrnServerTitleProbe.Title( "", "Night Shift" ) == "Night Shift",
			"without a configured name the lobby name shows, trimmed" );
		check( DrnServerTitleProbe.Title( null, "Sandbox" ) == "DarkRP Next" && DrnServerTitleProbe.Title( null, " sandbox " ) == "DarkRP Next"
			&& DrnServerTitleProbe.Title( null, "SANDBOX" ) == "DarkRP Next",
			"the inherited Sandbox lobby name, in any case or spacing, falls back to DarkRP Next" );
		check( DrnServerTitleProbe.Title( null, null ) == "DarkRP Next" && DrnServerTitleProbe.Title( null, "   " ) == "DarkRP Next",
			"no lobby name falls back to DarkRP Next" );
		check( DrnServerTitleProbe.Title( null, "Sandbox City" ) == "Sandbox City",
			"only the exact Sandbox default is replaced, not a name that contains it" );
	}
}
