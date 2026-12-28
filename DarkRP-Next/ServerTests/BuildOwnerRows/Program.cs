var failures = 0;
var checks = 0;
void Check( bool ok, string what ) { checks++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var scene = new Scene();
var me = Connection.Local = new Connection( "Me" );
var sam = new Connection( "Sam" );
var prop = new GameObject { Scene = scene };
prop.Ownable = new Ownable { Scene = scene, Owner = sam };

// ---- the object card's lines
Check( Card.Owner( prop ) == "Sam" && Card.Access( prop, 2 ) == "Server checks access", "card: another player's object names them; access is the server's call" );
prop.Ownable.Owner = me;
Check( Card.Owner( prop ) == "You" && Card.Access( prop, 2 ) == "Yours", "card: your own object" );
prop.Ownable.Owner = null;
Check( Card.Owner( prop ) == "Owner offline" && Card.Access( prop, 2 ) == "Server checks access", "card: owner away" );
Check( Card.Access( new GameObject(), 2 ) == "Admin only", "card: no owner record, only an admin is offered actions" );
Check( Card.Owner( new GameObject() ) == "Unowned", "card: unowned" );
prop.City = true;
Check( Card.Owner( prop ) == "City" && Card.Access( prop, 2 ) == "City object", "card: city object" );
Check( Card.Access( prop, 0 ) == "View only", "card: nothing offered" );

// ---- what is never copied: Blueprint, Align and Stack ask this before they duplicate (Sandbox's own duplicator is taken
// off the toolgun; BuildAccess and Safeguard check that).
var ledger = BuildLedger.Current;
var theirs = new GameObject { Scene = scene };
var car = new GameObject { Scene = scene };
var guest = new Connection( "Guest" );
Copies.Stored = go => go == car;
Check( !Copies.Kept( theirs ), "an ordinary build may be copied by whoever the other rules let" );
ledger.Bought.Add( theirs );
Check( Copies.Kept( theirs ), "a paid build can't be copied" );
ledger.Bought.Clear();
Check( Copies.Kept( car ), "a bought car can't be copied, whoever owns it" );
Check( !Copies.Kept( null ), "no target, nothing kept" );
Copies.Stored = null;

// ---- a spawn or placement that can't be paid for is removed
var charged = new List<int>();
var pays = true;
BuildingTools.Charge = ( who, count ) => { charged.Add( count ); return pays; };
List<GameObject> Two() => [new GameObject(), new GameObject()];
var spawn = new SpawnEvent { Player = guest };
var roots = Two();
Paid.Spawned( spawn, roots );
Check( charged.SequenceEqual( new[] { 2 } ) && roots.All( r => !r.Destroyed ), "an admitted, paid spawn stays and is charged per root" );
pays = false;
roots = Two();
Paid.Spawned( spawn, roots );
Check( roots.All( r => r.Destroyed ), "an unpaid spawn is removed" );
charged.Clear();
Paid.Admission = BuildingModels.Refusal.ModelPolicy;
roots = Two();
Paid.Spawned( spawn, roots );
Check( charged.Count == 0 && roots.All( r => r.Destroyed ) && BuildingModels.Reported.Count == 1, "a refused spawn is removed and never charged" );
roots = Two();
var anchors = Two();
Paid.Placed( spawn, roots, anchors );
Check( roots.Concat( anchors ).All( r => r.Destroyed ), "an unpaid placement is removed with its rope anchors" );
pays = true;
roots = Two();
anchors = Two();
Paid.Placed( spawn, roots, anchors );
Check( roots.Concat( anchors ).All( r => !r.Destroyed ), "a paid placement stays" );

Console.WriteLine( failures == 0 ? $"BuildOwnerRows passed ({checks} checks)" : $"BuildOwnerRows: {failures} failed" );
return failures;
