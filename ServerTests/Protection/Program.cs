using DarkRPNext;
using DarkRPNext.Api;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
int checks = 0;
BuildingModels.RecordRefusals();
void Check( bool ok, string label )
{
	if ( !ok ) throw new Exception( label );
	checks++;
}

var scene = Game.ActiveScene = new Scene();
var system = new PropProtection( scene );
Global.IConnectionEvents events = system;
Connection Join( long id )
{
	var actor = new Connection( id );
	Connection.All.Add( actor );
	events.OnPlayerJoined( new PlayerData { Owner = actor } );
	return actor;
}
void Leave( Connection actor )
{
	events.OnPlayerLeft( new PlayerData { Owner = actor } );
	Connection.All.Remove( actor );
}
GameObject Spawn( Connection actor )
{
	var go = new GameObject { Scene = scene };
	system.TrackSpawn( go, actor );
	return go;
}
var owner = Join( 1 );
var other = Join( 2 );
var guest = Join( 3 );
var a = Spawn( owner );
var b = Spawn( owner );
var foreign = Spawn( other );
const PropAction locks = PropAction.AxisLocks;
Check( Rp.Props.Can( owner, a, locks ), "owner" );
Check( !Rp.Props.Can( other, a, locks ), "stranger" );
Check( !Rp.Props.Can( owner, a, locks, foreign ), "foreign endpoint" );
Check( !Rp.Props.Can( owner, a, (PropAction)99 ), "unknown action" );
Check( !Rp.Props.SetGrant( other, a, guest, locks, true ), "foreign grant" );
Check( !Rp.Props.SetGrant( owner, a, guest, PropAction.Delete, true ), "delete grant" );
Check( Rp.Props.SetGrant( owner, a, guest, locks, true ), "grant" );
Check( Rp.Props.SetGrant( owner, a, guest, locks, true ), "retry" );
Check( Rp.Props.Can( guest, a, locks ), "delegate" );
Check( !Rp.Props.Can( guest, b, locks ), "different object" );
Check( !Rp.Props.Can( guest, a, PropAction.Edit ), "general edit" );
Check( !Rp.Props.Can( guest, a, PropAction.Collisions ), "different action" );
Check( Rp.Props.SetGrant( owner, a, guest, locks, false ) && !Rp.Props.Can( guest, a, locks ), "revoke" );
Rp.Props.SetGrant( owner, a, guest, locks, true );
system.InspectRevokeAll( owner, a );
Check( !Rp.Props.Can( guest, a, locks ), "revoke all" );
foreign.Parent = b;
b.Children.Add( foreign );
Check( !Rp.Props.Can( owner, b, PropAction.Delete ), "foreign child" );
Check( !Rp.Props.Can( other, foreign, locks ), "foreign root" );
var paid = Spawn( owner );
Check( Rp.Props.MarkPaid( paid ) && !Rp.Props.Can( owner, paid, PropAction.Duplicate ), "paid copy" );
var world = new GameObject { Scene = scene };
world.Tags.Add( "world" );
system.TrackSpawn( world, owner );
Check( !Rp.Props.Can( owner, world, locks ), "world" );
RpConfig.Loaded = false;
Check( !Rp.Props.Can( owner, a, locks ), "missing settings" );
RpConfig.Loaded = true;
var parent = Spawn( owner );
var child = Spawn( owner );
child.Parent = parent;
parent.Children.Add( child );
Check( Rp.Props.MarkPaid( child ), "paid child" );
system.TrackSpawn( a, other );
Check( a.Item.Owner == owner, "repeat tracking preserves owner" );
Rp.Props.SetGrant( owner, a, guest, locks, true );
Leave( owner );
Check( !Rp.Props.Can( guest, a, locks ), "delegation paused while offline" );
Check( !Rp.Props.Can( owner, a, locks ), "stale actor" );
RealTime.NowDouble = 9;
system.Tick();
Check( !a.Destroyed, "grace" );
var back = Join( 1 );
RealTime.NowDouble = 12;
system.Tick();
Check( !a.Destroyed && a.Item.Owner == back && Rp.Props.Can( back, a, locks ), "reconnect" );
Check( Rp.Props.Can( guest, a, locks ), "delegation restored" );
Leave( back );
RealTime.NowDouble = 15;
Leave( back );
RealTime.NowDouble = 22;
system.Tick();
Check( !parent.Destroyed && !child.Destroyed, "paid descendant vetoes deletion" );
Check( a.Destroyed, "duplicate leave and expiry" );
Check( !b.Destroyed && !foreign.Destroyed && !world.Destroyed && !paid.Destroyed, "safe cleanup" );
Check( PropPolicy.Fits( 48, 2, 50 ) && !PropPolicy.Fits( 49, 2, 50 ), "whole dupe quota" );
Check( !PropPolicy.Fits( 1, int.MaxValue, 50 ) && !PropPolicy.Fits( 0, 1, 0 ), "overflow and zero" );
BuildingChecks.Run( guest, Check );
CopyChecks.Run( Check );
ShareChecks.Run( Check );
FeedbackChecks.Run( Check );
DisconnectChecks.Run( Check );
TrustedChecks.Run( Check );
GameManager.CheckBuilderCommands( Check );
BurstChecks.Run( Check );
BuilderPlacementChecks.Run( Check );
ProtectionRowChecks.Run( Check );
Console.WriteLine( $"{checks} protection checks passed" );
}
