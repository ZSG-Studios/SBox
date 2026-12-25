namespace DarkRPNext.Client;

// U1-43 (what Home shows), U1-44 (its shortcuts), R-36 (City news, Call EMS, Activities).
public partial class DrnHomePage
{
	internal static void CheckHome( Action<bool, string> check )
	{
		Connection.Local = new() { DisplayName = "Steam Sam", SteamId = new( 7 ) };
		Connection.All.Clear();
		Connection.All.AddRange( [Connection.Local, new() { DisplayName = "Zed", Staff = true }, new() { DisplayName = "amy", Staff = true },
			new() { DisplayName = "Left", Staff = true, Gone = true }] );
		GameManager.LocalJobTitle = "Medic";
		GameManager.LocalHudEconomy = new( 40, 120, 300 );
		GameManager.LocalBankBalances = (40, 960);
		Player.Local = new();

		var page = new DrnHomePage();
		var routes = new List<string>();
		page.Navigate = routes.Add;
		page.Tick();
		check( DarkRPNext.Api.SocialActions.Reads == 1 && GameManager.GovernmentReads == 1 && GameManager.ObjectiveReads == 1, "opening reads name, city news and objective once" );
		page.Tick();
		check( DarkRPNext.Api.SocialActions.Reads == 1, "and not again on the next tick" );

		var info = Snapshot();
		check( info.Name == "Steam Sam" && info.Avatar == "avatar:7" && info.Job == "Medic", "portrait, name and job" );
		check( info.Online == 3, "players online leaves out who has left" );
		check( info.Staff.SequenceEqual( new[] { "amy", "Zed" } ), "staff online, by name, live only" );
		var stats = Stats( info );
		check( stats.Select( s => s.Label ).SequenceEqual( new[] { "Cash", "Bank", "Salary · every 300s", "Players online" } ), "cash, bank, salary, players" );
		check( stats[0].Value == "$40" && stats[1].Value == "$960" && stats[2].Value == "$120", "their values" );

		GameManager.LocalBankBalances = (null, null);
		stats = Stats( Snapshot() );
		check( stats.Any( s => s.Label == "Bank" && s.Value == "$40" ) && stats.All( s => s.Label != "Cash" ), "a single wallet shows once, as Bank" );
		GameManager.LocalBankBalances = (40, 960);
		check( Stats( Snapshot() with { MoneyHidden = true, SalaryHidden = true } ).Single().Label == "Players online", "hidden money and salary are left out" );

		page.unread = 0;
		DarkRPNext.Api.SocialActions.Pending( "Jo Bloggs", "", 0 );
		check( page.characterName == "Jo Bloggs", "the character name replaces the Steam name" );

		check( Objective().Text == "", "no objective, no row" );
		var hash = page.BuildHash();
		GameManager.CurrentObjective = ("Deliver the parcel", "Courier");
		check( Objective() == ("Deliver the parcel", "Courier") && page.BuildHash() != hash, "a new objective redraws the page" );

		hash = page.BuildHash();
		DrnActivitiesCard.Shown = true;
		check( page.BuildHash() != hash, "U1-44: activities turning on redraws an open page, so its card is added" );
		DrnActivitiesCard.Shown = false;

		// Quick actions: each goes to the rail page of that id.
		var shell = File.ReadAllText( Source.Code + "/Client/DrnMenuShell.Shell.cs" );
		var ids = System.Text.RegularExpressions.Regex.Match( shell, "ShellIds =\\s*\\[(.*?)\\]" ).Groups[1].Value
			.Split( ',' ).Select( x => x.Trim().Trim( '"' ) ).ToHashSet();
		foreach ( var action in Actions )
		{
			check( ids.Contains( action.Route ), $"quick action {action.Route} is a rail page" );
			page.Go( action.Route );
		}
		page.Go( "jobs" );
		check( routes.SequenceEqual( new[] { "inventory", "shop", "payments", "character", "jobs" } ) && ids.Contains( "jobs" ), "shortcuts and Change job lead there" );
		var inventory = Actions.Single( a => a.Route == "inventory" );
		DrnControls.Bound.Clear();
		check( ActionKey( inventory ) == "", "an unbound key shows nothing" );
		DrnControls.Bound[DrnControl.Inventory] = "I";
		check( ActionKey( inventory ) == "Key: I", "a bound key is shown on the shortcut" );
		PrivateReplies.Unread = 2;
		page.Tick();
		page.OpenReplies();
		check( page.unread == 2 && PrivateReplies.Opened == 1, "unread replies are counted and open from Home" );

		check( page.News().Length == 0, "no news, no card" );
		GameManager.Government( new( DrnEmergencyKind.Lockdown, "riot", 90, 30, "theft", [new( 1, "old", "" ), new( 4, "d", "Ann" ), new( 3, "c", "" ), new( 2, "b", "" )] ) );
		var news = page.News();
		check( news.Select( n => n.Title ).SequenceEqual( new[] { "In custody · 30s left", "Lockdown · 90s left", "d", "c", "b" } ), "custody, emergency, then the three newest announcements" );
		check( news[2].Detail == "Ann" && news[3].Detail == "City Hall", "author, or City Hall" );

		check( CanCallEms(), "a living player is offered Call EMS" );
		Player.Local.Health = 0;
		check( !CanCallEms(), "a downed player is not" );
		page.CallEms();
		check( GameManager.EmsCalls.Count == 0, "and a call from them sends nothing" );
		Player.Local.Health = 100;
		page.CallEms();
		page.CallEms();
		check( GameManager.EmsCalls.Count == 1 && page.emsBusy && page.emsBusy, "one call at a time" );
		GameManager.Medical( Guid.NewGuid(), DrnMedicalRefusal.NoPatient, "" );
		check( page.emsBusy, "another request's answer is ignored" );
		GameManager.Medical( GameManager.EmsCalls[0], DrnMedicalRefusal.NoPatient, "" );
		check( !page.emsBusy && DrnNotify.Shown[^1].Title == "Refused: NoPatient", "the host's refusal is shown" );
		page.CallEms();
		RealTime.NowDouble += 7;
		page.Tick();
		check( !page.emsBusy && DrnNotify.Shown[^1].Title == "The server didn't answer.", "a silent host times out" );

		DrnDevPageState.Value = DrnDevPageState.Forced.Error;
		check( PageState == DrnPage.Status.Error && StateTitle == "Home didn't load", "forced error state (R-24)" );
		DrnDevPageState.Value = DrnDevPageState.Forced.None;
		check( PageState == DrnPage.Status.Ready, "and back" );

		page.OnDeleted();
		check( GameManager.Listeners == 0, "closing Home unsubscribes everything" );
	}
}
