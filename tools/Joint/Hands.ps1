# Dot-source after Guest.ps1: the real Physgun, driven by input.
# One Physgun action on a world point: drag it to another, drag and freeze, a click that moves nothing, or reload.
$hands = @'
var body = Game.Scripting.Run<GameObject>( "return Player.FindLocalPlayer().GameObject;" );
var controller = body.GetComponent<PlayerController>();
Game.Scripting.Run<string>( "var i = Player.FindLocalPlayer().GetComponent<PlayerInventory>(); i.SwitchWeapon( i.GetWeapon<Physgun>() ); return \"\";" );
body.WorldPosition = new Vector3( 20, 0, 0 );
await Task.Delay( 900, cancellationToken );
var from = new Vector3( __FX__f, __FY__f, __FZ__f );
var to = new Vector3( __TX__f, __TY__f, __TZ__f );
var mode = "__MODE__";
Angles Toward( Vector3 at ) => Rotation.LookAt( at - Game.ActiveScene.Camera.WorldPosition ).Angles();
for ( var i = 0; i < 20; i++ ) { controller.EyeAngles = Toward( from ); await Task.Delay( 30, cancellationToken ); }
var start = Rotation.From( Toward( from ) );
var end = Rotation.From( Toward( to ) );
var token = new GameObject( true, "joint_hands" );
var began = Time.NowDouble;
Action step = () =>
{
	if ( !token.IsValid() ) return;
	var time = (float)(Time.NowDouble - began);
	if ( mode == "reload" ) Sandbox.Input.SetAction( "reload", time > 0.1f && time < 0.3f );
	else
	{
		Sandbox.Input.SetAction( "attack1", time > 0.1f && time < (mode == "click" ? 0.3f : 2.2f) );
		if ( mode != "click" ) controller.EyeAngles = Rotation.Slerp( start, end, Math.Clamp( (time - 0.5f) / 1.2f, 0f, 1f ) ).Angles();
		if ( mode == "freeze" ) Sandbox.Input.SetAction( "attack2", time > 1.9f && time < 2.1f );
	}
	if ( time > 2.6f ) token.Destroy();
};
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, 5, step, "joint", "hands" );
Game.ActiveScene.AddHook( GameObjectSystem.Stage.StartUpdate, 5, step, "joint", "hands" );
await Task.Delay( 4000, cancellationToken );
return new { text = "done" };
'@

function Use-Hands( [string] $Mode, $From, $To = $From ) {
	$with = @{ MODE = $Mode; FX = "$($From[0])"; FY = "$($From[1])"; FZ = "$($From[2])"; TX = "$($To[0])"; TY = "$($To[1])"; TZ = "$($To[2])" }
	Invoke-Code $script:HostGame $hands $with | Out-Null
}
