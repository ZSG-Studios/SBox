using DarkRPNext;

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
var system = new BuildLedger( scene );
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
foreign.Parent = b;
b.Children.Add( foreign );
var paid = Spawn( owner );
Check( system.MarkPaid( paid ) && system.IsPaid( paid ), "paid build" );
var world = new GameObject { Scene = scene };
world.Tags.Add( "world" );
system.TrackSpawn( world, owner );
Check( system.OwnerAccount( world ) is null, "world" );
var parent = Spawn( owner );
var child = Spawn( owner );
child.Parent = parent;
parent.Children.Add( child );
Check( system.MarkPaid( child ), "paid child" );
system.TrackSpawn( a, other );
Check( a.Item.Owner == owner, "repeat tracking preserves owner" );
Leave( owner );
RealTime.NowDouble = 9;
system.Tick();
Check( !a.Destroyed, "grace" );
var back = Join( 1 );
RealTime.NowDouble = 12;
system.Tick();
Check( !a.Destroyed && a.Item.Owner == back, "reconnect" );
Leave( back );
RealTime.NowDouble = 15;
Leave( back );
RealTime.NowDouble = 22;
system.Tick();
Check( !parent.Destroyed && !child.Destroyed, "paid descendant vetoes deletion" );
Check( a.Destroyed, "duplicate leave and expiry" );
Check( !b.Destroyed && !foreign.Destroyed && !world.Destroyed && !paid.Destroyed, "safe cleanup" );
Check( BuildRecord.Fits( 48, 2, 50 ) && !BuildRecord.Fits( 49, 2, 50 ), "whole dupe quota" );
Check( !BuildRecord.Fits( 1, int.MaxValue, 50 ) && !BuildRecord.Fits( 0, 1, 0 ), "overflow and zero" );
BuildingChecks.Run( guest, Check );
DisconnectChecks.Run( Check );
GameManager.CheckBuilderCommands( Check );
BurstChecks.Run( Check );
BuilderPlacementChecks.Run( Check );
ProtectionRowChecks.Run( Check );
StaffChecks.Run( Check );
Console.WriteLine( $"{checks} protection checks passed" );
}
