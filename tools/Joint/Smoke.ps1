# Covers: safeguard
<#
.SYNOPSIS
The first phase of the joint run: a few seconds in which every addon ticks, so a script that throws is found before
anything else is run.

.DESCRIPTION
One loose prop, one welded build, one seat and a prop held with the Physgun and pulled up to the player. The runner
reads both engine logs afterwards and stops the whole run on any script exception; this function judges only that
the pieces were there.
#>

$smokeStage = @'
foreach ( var old in scene.GetAllObjects( false ).Where( x => x.IsValid() && x.Tags.Has( Mark ) && x.Root == x ).ToArray() )
	if ( old.IsValid() ) old.DestroyImmediate();
GameObject Loose( string name, Vector3 at )
{
	var go = Box( name, at, new Vector3( 24, 24, 24 ), Color.White );
	foreach ( var body in go.GetComponentsInChildren<Rigidbody>( true ) ) { body.Gravity = true; body.MotionEnabled = true; }
	return go;
}
Loose( "sm_prop", new Vector3( 220, -90, 14 ) );
var first = Loose( "sm_build", new Vector3( 220, 90, 14 ) );
var second = Loose( "sm_welded", new Vector3( 220, 115, 14 ) );
var weld = new GameObject( second, false, "weld" );
weld.AddComponent<FixedJoint>().Body = first;
Ownable.Set( weld, Connection.Local );
weld.Enabled = true;
var chair = GameObject.Clone( "entities/sents/chairs/plastic-chair.prefab", new CloneConfig { Transform = new Transform( new Vector3( 220, -160, 1 ) ), StartEnabled = true } );
if ( !chair.IsValid() ) return "FAILED no chair";
chair.Name = "sm_seat";
Own( chair );
Loose( "sm_held", new Vector3( 180, 0, 14 ) );
return Done();
'@

function Test-JointSmoke {
	Invoke-HostStage $smokeStage | Out-Null
	# Up to the player, where Safeguard has to judge a held prop against a body.
	Use-Hands 'drag' @( 180, 0, 14 ) @( 40, 0, 40 )
	# What is measured is that nothing throws while they tick.
	Start-Sleep -Seconds 3
	$there = Invoke-Script $script:HostGame 'return Game.ActiveScene.GetAllObjects( false ).Count( x => x.Root == x && x.Name.StartsWith( "sm_" ) ).ToString();'
	Judge 'Smoke' "the prop, the welded build, the seat and the held prop are there ($there of 5)" ( $there -eq '5' )
}
