using DarkRPNext;

// Permit storage (ed5d3288, H2-14 / R-55) and city alerts (1ed9d9f5). PermitBook's paths run as they are; the host wiring
// is engine-bound, so it is pinned as source: read drn_government first and the legacy darkrp/government file only when
// the new one is missing, write only the new path; a HUD alert for emergencies and law changes (Mayor and staff), and the
// demotion outcome to its starter always and to its target only when the vote fails.
static class AlertChecks
{
	static string Source( string file ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );

	static string Body( string source, string signature )
	{
		var start = source.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = source.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? source[start..] : source[start..end];
	}

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	static int Count( string text, string part )
	{
		int n = 0, at = 0;
		while ( (at = text.IndexOf( part, at, StringComparison.Ordinal )) >= 0 ) { n++; at += part.Length; }
		return n;
	}

	internal static void Run( Action<bool, string> check )
	{
		check( PermitBook.Path == "drn_government/permits.json" && PermitBook.LegacyPath == "darkrp/government/permits.json",
			"permits: saved in drn_government/permits.json; the old darkrp/government/permits.json is kept only as the legacy path" );
		var gov = Source( "GameManager.Government.Server.cs" );
		var ensure = Body( gov, "if ( permitBook is not null ) return;" );
		check( ensure.Contains( "() => data.FileExists( PermitBook.Path ) ? data.ReadAllText( PermitBook.Path )\n\t\t\t\t: data.FileExists( PermitBook.LegacyPath ) ? data.ReadAllText( PermitBook.LegacyPath ) : null," ),
			"permits: the new file is read first; the legacy file only when the new one does not exist" );
		check( InOrder( ensure, "text =>", "if ( !data.DirectoryExists( \"drn_government\" ) ) data.CreateDirectory( \"drn_government\" );", "data.WriteAllText( PermitBook.Path, text );" ),
			"permits: a save creates drn_government and writes the new path" );
		check( Count( gov, "PermitBook.LegacyPath" ) == 2 && !gov.Contains( "\"darkrp/government\"" ) && !System.Text.RegularExpressions.Regex.IsMatch( gov, @"(WriteAllText|DeleteFile)\( PermitBook\.LegacyPath" ),
			"permits: the legacy file is only read, never written or deleted" );

		// One notification system (user, 23 Dec): the city event's card is the only notice; no alert banner or chat copy beside it.
		var civic = Body( gov, "internal void CivicEvent( string icon, string title, string body )" );
		check( InOrder( civic, "if ( DrnCommsHost.PostEvent( icon, title, body ) == 0 )", "DrnNotify.SendAll(", "catch ( Exception e )" )
			&& !gov.Contains( "CityAlert" ) && !gov.Contains( "PlayerAlert" ) && !gov.Contains( "Notify( $\"" ),
			"alerts: city news is one card, saved as an event, or the card alone when event messages are off; it never throws" );
		check( gov.Contains( "CivicEvent( \"warning\", $\"{DrnGovernmentText.Emergency( emergencyKind )} declared\", line );" )
			&& InOrder( Body( gov, "private void EndEmergencyNow( string why )" ), "emergency = null;", "CivicEvent( \"verified\", \"Emergency over\", line );" ),
			"alerts: an emergency declared or over is a city event" );
		check( gov.Contains( "CivicEvent( \"gavel\", \"Law repealed\", $\"{active.Id}: {active.SuggestedText}\" );" )
			&& gov.Contains( "CivicEvent( \"gavel\", \"New law\", $\"{law.Id}: {law.SuggestedText}\" );" )
			&& InOrder( gov, "case DrnGovernmentAction.Announce:", "lastAnnouncement = now;", "CivicEvent( \"campaign\", $\"Mayor {caller.DisplayName}\", text );", "message = \"Announcement made.\";" ),
			"alerts: a Mayor announcement, enactment or repeal is a city event titled for it" );
		var laws = Source( "GameManager.Laws.Server.cs" );
		check( laws.Contains( "partial void LawChanged( string title, string body );" )
			&& InOrder( Body( gov, "partial void LawChanged( string title, string body )" ), "CivicEvent( \"gavel\", title, body );" )
			&& InOrder( laws, "activeLaws.Add( law );", "LawChanged( \"New law\", $\"{law.Id}: {law.SuggestedText}\" );" )
			&& InOrder( laws, "manager.activeLaws.Remove( law );", "manager.LawChanged( \"Law repealed\", $\"{law.Id}: {law.SuggestedText}\" );" ),
			"alerts: staff enactment and repeal go through LawChanged (declared in Laws, implemented in Government): a city event" );

		var end = Body( Source( "GameManager.Demotion.Server.cs" ), "private void EndDemotion( DemotionVote d, Connection demoted, string outcome )" );
		var warrantsSrc = Source( "GameManager.Warrants.Server.cs" );
		check( InOrder( Body( warrantsSrc, "private DrnGovernmentRefusal IssueWarrant(" ), "if ( IsWanted( account ) ) return DrnGovernmentRefusal.AlreadyActive;", "warrants[account] = new Warrant(",
				"try { SendJobAlert( \"drn.police\", $\"Warrant: {target.DisplayName}\", $\"{reason} (issued by {caller.DisplayName}, {minutes} min)\" ); }", "catch ( Exception e )", "return DrnGovernmentRefusal.None;" )
			&& Count( warrantsSrc, "SendJobAlert(" ) == 1,
			"alerts: only a newly issued warrant alerts police on the job (drn.police), after it is stored, never throwing; revoked or expired warrants alert nobody" );
		var demotionSrc = Source( "GameManager.Demotion.Server.cs" );
		check( InOrder( end, "demotion = null;", "CivicEvent( \"how_to_vote\", title, body );" ) && !demotionSrc.Contains( "SendJobAlert(" ),
			"alerts: the demotion outcome is one city event" );
	}
}
