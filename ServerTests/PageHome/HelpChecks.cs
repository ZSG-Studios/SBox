using System.Text.RegularExpressions;

namespace DarkRPNext.Client;

// U6-43 (Help names the player's own keys) and R-33 (the figures Help states match the code's defaults).
public partial class DrnHelpPage
{
	internal static void CheckHelp( Action<bool, string> check )
	{
		var rows = Topics.SelectMany( t => t.Sections ).SelectMany( s => s.Rows ).ToArray();
		check( Tabs.Select( t => t.Id ).Where( id => id != "keys" ).SequenceEqual( Topics.Select( t => t.Id ) ), "every tab but Keys (drawn from the controls) has its topic, in order" );
		check( rows.All( r => r.Title.Length > 0 && r.Detail.Length > 0 ), "no empty Help row" );

		DrnControls.Bound.Clear();
		var off = rows.Select( r => WithKeys( r.Detail ) ).ToArray();
		check( off.All( t => !Regex.IsMatch( t, "\\{[a-z]+\\}" ) ), "with every key off no {token} is left" );
		check( off.All( t => !t.Contains( "Press ." ) && !t.Contains( "()" ) && !t.Contains( "Hold ." ) ), "and no hole where a key was" );

		foreach ( var control in Enum.GetValues<DrnControl>() ) DrnControls.Bound[control] = "K" + (int)control;
		var on = rows.Select( r => WithKeys( r.Detail ) ).ToArray();
		check( on.All( t => !Regex.IsMatch( t, "\\{[a-z]+\\}" ) ), "with keys bound no {token} is left" );
		check( WithKeys( "{use}" ) == "K" + (int)DrnControl.Use && WithKeys( "{messages}" ) == "K" + (int)DrnControl.Messages, "rows name the player's own key" );
		DrnControls.Bound[DrnControl.Use] = "G";
		check( WithKeys( "talk ({use})" ) == "talk (G)", "a rebind shows at once" );

		string Code( string path ) => File.ReadAllText( Source.Code + "/" + path );
		int Number( string path, string pattern )
		{
			var match = Regex.Match( Code( path ), pattern );
			check( match.Success, $"{path} no longer holds {pattern}" );
			return int.Parse( match.Groups[1].Value );
		}
		string Row( string title ) => rows.First( r => r.Title == title ).Detail;
		const string comms = "Modules/Communication/Shared/DrnComms.cs";
		check( Number( comms, "int LetterMinutes \\{ get; set; \\} = (\\d+)" ) == 2 && Row( "Letters" ).Contains( "a couple of minutes" ), "letters take two minutes" );
		check( Number( comms, "int BoardPostsPerPlayer \\{ get; set; \\} = (\\d+)" ) == 2 && Row( "Bulletin boards" ).Contains( "up to two of your own" ), "two notices each" );
		check( Number( comms, "int BoardHours \\{ get; set; \\} = (\\d+)" ) == 48 && Row( "Bulletin boards" ).Contains( "two days" ), "for two days" );
		var atm = Number( "Modules/Banking/Shared/DrnBanking.cs", "int ActivityRows = (\\d+)" );
		check( Row( "Using one" ).Contains( $"last {atm} movements" ), "ATM history length" );
		check( Number( "Configuration/BusinessPolicy.Server.cs", "int MaxMembershipsPerPlayer \\{ get; private set; \\} = (\\d+)" ) == 2
			&& Row( "Working for one" ).Contains( "two at a time" ), "two jobs at businesses" );
		var lead = Number( "Modules/Activities/Shared/DrnActivitiesRules.cs", "RegistrationMinutes = (\\d+), AttendancePercent" );
		check( Row( "Registering" ).Contains( $"from {lead} minutes before" ), "event registration lead" );
		check( Number( "Modules/Activities/Shared/DrnActivitiesRules.cs", "AttendancePercent = (\\d+), AttendanceReward" ) == 50
			&& Row( "Attending" ).Contains( "at least half" ), "half the event counts" );
		check( Code( "Modules/Vehicles/Shared/GameManager.GarageGuest.cs" ).Contains( "minutes is not (0 or 2 or 10)" )
			&& Row( "Lending a car" ).Contains( "2 minutes, 10 minutes or the session" ), "driver pass lengths" );
	}
}
