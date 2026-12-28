using DarkRPNext;
using DarkRPNext.Client;

var failures = 0;
var count = 0;
void Check( bool ok, string what ) { count++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } }

var reasons = Enum.GetValues<DrnBuildRefusal>().Where( r => r != DrnBuildRefusal.None ).ToArray();
var texts = new HashSet<string>();
foreach ( var reason in reasons )
{
	var actor = new Connection();
	DrnNotify.Shown.Clear();
	Rpc.Sent.Clear();
	DrnBuildRefusals.Send( actor, reason );
	DrnBuildRefusals.Send( actor, DrnBuildRefusal.NotYours );
	Check( Rpc.Sent.SequenceEqual( [actor] ) && DrnNotify.Shown.Count == 1, $"{reason}: one notice, to the actor, repeats dropped" );
	Check( DrnNotify.Shown.Count == 1 && DrnNotify.Shown[0].Title == DrnBuildRefusals.Text( reason ) && texts.Add( DrnNotify.Shown[0].Title )
		&& DrnNotify.Shown[0].Kind == DrnNotifyKind.Warning && DrnNotify.Shown[0].Key == "build-refusal", $"{reason}: its own words as a warning card" );
}
DrnNotify.Shown.Clear();
var one = new Connection();
DrnBuildRefusals.Send( one, DrnBuildRefusal.NoFunds );
RealTime.NowDouble += 1;
DrnBuildRefusals.Send( one, DrnBuildRefusal.NoFunds );
Check( DrnNotify.Shown.Count == 2, "after the window the next refusal shows again" );
DrnBuildRefusals.Send( null, DrnBuildRefusal.NoFunds );
DrnBuildRefusals.Send( new Connection(), (DrnBuildRefusal)99 );
Networking.IsHost = false;
DrnBuildRefusals.Send( new Connection(), DrnBuildRefusal.NoFunds );
Check( DrnNotify.Shown.Count == 2, "no actor, unknown code or a non-host sends nothing" );

Console.WriteLine( failures == 0 ? $"RefusalRows passed {count} checks" : $"{failures} of {count} checks FAILED" );
return failures;
