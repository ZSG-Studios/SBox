// What the staff page's live settings do to darkrp/settings.json (R-57). The staff handler in front of it is covered
// by StaffRows; a real server's disk is not.
using DarkRPNext;
using Sandbox;
using System.Text.Json.Nodes;

return GuardedRunner.Run( () =>
{
	var count = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }
	var data = FileSystem.Data;
	bool Apply( string key, int value, out string error ) => RpConfig.TryApplyLive( key, value, out error );

	Check( !Apply( "MaxProps", 10, out var error ) && error == "Settings aren't loaded yet." && RpConfig.LiveSettings().Count == 0, "nothing before settings load" );
	const string start = "{\"MaxProps\":50,\"Modules\":{\"Voting\":true}}";
	data.Content = start;
	Check( RpConfig.EnsureLoaded() && RpConfig.Current.MaxProps == 50, "load" );
	var rows = RpConfig.LiveSettings();
	Check( rows.Any( r => r is { Key: "MaxProps", IsModule: false, Value: 50 } ) && rows.Any( r => r is { Key: "Voting", IsModule: true, Value: 1, Max: 1 } ), "the staff rows show the active values" );
	Check( rows.All( r => r.Value >= r.Min && r.Value <= r.Max ), "every value is inside its range" );

	Check( Apply( "MaxProps", 20, out error ) && error is null && RpConfig.Current.MaxProps == 20 && (int)JsonNode.Parse( data.Content )["MaxProps"] == 20, "a number is saved and in force" );
	Check( Apply( "Voting", 0, out error ) && !RpConfig.Current.Enabled( "Voting" ) && !(bool)JsonNode.Parse( data.Content )["Modules"]["Voting"], "a module is switched off and saved" );
	Check( (int)JsonNode.Parse( data.Content )["MaxProps"] == 20, "other fields are kept" );

	var kept = data.Content;
	bool Unchanged() => data.Content == kept && RpConfig.Current.MaxProps == 20;
	Check( !Apply( "MaxProps", 1001, out error ) && error.StartsWith( "Use a value from 0 to" ) && Unchanged(), "out of range" );
	Check( !Apply( "Voting", 2, out error ) && Unchanged(), "a module takes 0 or 1" );
	Check( !Apply( "StartingCash", 5, out error ) && error == "That setting can't be changed live." && Unchanged(), "only listed settings" );

	Networking.IsHost = false;
	Check( !Apply( "MaxProps", 30, out error ) && error == "Only the host can change settings." && Unchanged(), "a client changes nothing" );
	Networking.IsHost = true;

	data.FailWrite = true;
	Check( !Apply( "MaxProps", 30, out error ) && error.Contains( "can't be written" ) && RpConfig.Current.MaxProps == 20 && data.Content == kept, "a failed write changes nothing and says so" );
	data.FailWrite = false;

	data.Content = "{ broken";
	Check( !Apply( "MaxProps", 30, out error ) && error.Contains( "invalid" ) && data.Content == "{ broken" && RpConfig.Current.MaxProps == 20, "a broken file is left alone" );
	data.Content = null;
	Check( !Apply( "MaxProps", 30, out error ) && error == "darkrp/settings.json is missing.", "no file, no change" );

	// A map file that sets the same field wins: the write is undone and the person is told where to change it.
	data.Content = kept;
	data.Files["darkrp/maps/test.town.json"] = "{\"MaxProps\":7}";
	Check( RpConfig.SelectMap( "test.town" ) && RpConfig.Current.MaxProps == 7, "a map that overrides the field" );
	Check( !Apply( "MaxProps", 30, out error ) && error.Contains( "map's settings file" ) && data.Content == kept && RpConfig.Current.MaxProps == 7, "the override is reported and the file restored" );

	Console.WriteLine( $"LiveSettings passed {count} checks" );
} );

// The declaring halves of hooks some configuration files implement. None is under test.
public sealed partial class GameManager
{
	static partial void ReadJobDoorAccess( string key, ref IReadOnlyList<string> jobs );
	static partial void ReadJobLoadout( string jobId, ref IReadOnlyList<string> weapons );
	internal const int JobLoadoutMax = 8;
	static partial void ReadProcessingRecipes( ref IReadOnlyList<DrnRecipe> recipes );
}
