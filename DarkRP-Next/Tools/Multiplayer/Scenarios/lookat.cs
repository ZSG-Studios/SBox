// Client: turn level toward the other player, so their nameplate is on screen (stand() looks at their middle from close by).
var me = Player.FindLocalPlayer();
var them = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p != me );
if ( me is null || them is null ) return "no other player";
me.Controller.EyeAngles = Rotation.LookAt( (them.WorldPosition - me.WorldPosition).WithZ( 0 ) ).Angles();
await Task.Delay( 700 );
return "level";
