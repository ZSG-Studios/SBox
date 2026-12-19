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

		check( InOrder( Body( gov, "internal void CityAlert( string title, string text )" ), "try { SendJobAlert( \"\", title, text ); }", "catch ( Exception e )" )
			&& InOrder( Body( gov, "internal void PlayerAlert( Connection to, string title, string text )" ), "try { if ( to is not null ) SendPlayerAlert( to, title, text ); }", "catch ( Exception e )" )
			&& Body( Source( "GameManager.JobNotice.Server.cs" ), "internal void SendPlayerAlert( Connection to, string title, string text )" ).Contains( "SendJobNotice( to, DrnJobNoticeKind.Alert, title, text, \"\" );" ),
			"alerts: a city alert goes to every ready player, a player alert to one; neither throws" );
		// 0e17e752: HUD's emergency banner already shows both, so emergencies send no alert banner; the city events and chat stay.
		var declare = gov[Math.Max( 0, gov.IndexOf( "case DrnGovernmentAction.DeclareEmergency:", StringComparison.Ordinal ) )..];
		declare = declare[..Math.Max( 0, declare.IndexOf( "case DrnGovernmentAction.EndEmergency:", StringComparison.Ordinal ) )];
		var over = Body( gov, "private void EndEmergencyNow( string why )" );
		check( declare.Contains( "CivicEvent( \"warning\", $\"{DrnGovernmentText.Emergency( emergencyKind )} declared\", line );" ) && declare.Contains( "Notify( $\"EMERGENCY · {line}\" );" )
			&& InOrder( over, "emergency = null;", "Notify( $\"EMERGENCY OVER · {line}\" );", "CivicEvent( \"verified\", \"Emergency over\", line );" )
			&& !declare.Contains( "CityAlert(" ) && !declare.Contains( "SendJobAlert(" ) && !over.Contains( "CityAlert(" ) && !over.Contains( "SendJobAlert(" ),
			"alerts: an emergency declared or over is a city event and a chat line, never an alert banner (HUD's emergency banner shows it)" );
		check( gov.Contains( "CivicEvent( \"gavel\", \"Law repealed\", $\"{active.Id}: {active.SuggestedText}\" );\n\t\t\tCityAlert( \"Law repealed\", $\"{active.Id}: {active.SuggestedText}\" );" )
			&& gov.Contains( "CivicEvent( \"gavel\", \"New law\", $\"{law.Id}: {law.SuggestedText}\" );\n\t\tCityAlert( \"New law\", $\"{law.Id}: {law.SuggestedText}\" );" ),
			"alerts: a law the Mayor enacts or repeals is a city alert" );
		var laws = Source( "GameManager.Laws.Server.cs" );
		check( laws.Contains( "partial void LawChanged( string title, string body );" )
			&& InOrder( Body( gov, "partial void LawChanged( string title, string body )" ), "CivicEvent( \"gavel\", title, body );", "CityAlert( title, body );" )
			&& InOrder( laws, "activeLaws.Add( law );", "LawChanged( \"New law\", $\"{law.Id}: {law.SuggestedText}\" );" )
			&& InOrder( laws, "manager.activeLaws.Remove( law );", "manager.LawChanged( \"Law repealed\", $\"{law.Id}: {law.SuggestedText}\" );" ),
			"alerts: staff enactment and repeal go through LawChanged (declared in Laws, implemented in Government): city event and alert" );

		var end = Body( Source( "GameManager.Demotion.Server.cs" ), "private void EndDemotion( DemotionVote d, Connection demoted, string outcome )" );
		check( InOrder( end, "demotion = null;", "Connection Online( long account ) => Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == account && ProfileReady( c ) );",
				"PlayerAlert( Online( d.StartedBy ), title, body );", "if ( demoted is null ) PlayerAlert( Online( d.Target ), title, body );" )
			&& Count( end, "PlayerAlert(" ) == 2,
			"alerts: a demotion outcome alerts its starter always, and its target only when the vote fails (a demoted target gets the Demoted notice)" );

		// c921383e: Mayor announcements, new warrants and the demoted job's team.
		check( InOrder( gov, "case DrnGovernmentAction.Announce:", "lastAnnouncement = now;", "CivicEvent( \"campaign\", $\"Mayor {caller.DisplayName}\", text );", "CityAlert( $\"Mayor {caller.DisplayName}\", text );", "message = \"Announcement made.\";" ),
			"alerts: a Mayor announcement is a city alert titled Mayor <name>" );
		var warrantsSrc = Source( "GameManager.Warrants.Server.cs" );
		check( InOrder( Body( warrantsSrc, "private DrnGovernmentRefusal IssueWarrant(" ), "if ( IsWanted( account ) ) return DrnGovernmentRefusal.AlreadyActive;", "warrants[account] = new Warrant(",
				"try { SendJobAlert( \"drn.police\", $\"Warrant: {target.DisplayName}\", $\"{reason} (issued by {caller.DisplayName}, {minutes} min)\" ); }", "catch ( Exception e )", "return DrnGovernmentRefusal.None;" )
			&& Count( warrantsSrc, "SendJobAlert(" ) == 1 && !warrantsSrc.Contains( "CityAlert(" ) && !warrantsSrc.Contains( "PlayerAlert(" ),
			"alerts: only a newly issued warrant alerts police on the job (drn.police), after it is stored, never throwing; revoked or expired warrants alert nobody" );
		var demotionSrc = Source( "GameManager.Demotion.Server.cs" );
		check( demotionSrc.Contains( "public string TargetName, Job, JobId, Reason, StartedByName;" ) && demotionSrc.Contains( "Job = DrnGovernmentWire.Clean( JobLabel( job ), 64 ), JobId = job," )
			&& InOrder( end, "if ( demoted is null ) PlayerAlert( Online( d.Target ), title, body );", "try { SendJobAlert( d.JobId, title, body ); }", "catch ( Exception e )" )
			&& Count( demotionSrc, "SendJobAlert(" ) == 1 && Count( demotionSrc, "PlayerAlert(" ) == 2,
			"alerts: the demotion outcome also goes to the job's team by its raw id (JobId; Job is the label); a failed start alerts nobody" );
	}
}
