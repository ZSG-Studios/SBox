// Client: turns the prop this player is driving toward the other player. Driving keeps the direction it started with, so
// turning the driver's eyes afterwards changes nothing.
var me = Player.FindLocalPlayer();
var them = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p != me );
for ( var i = 0; i < 30 && !me.IsDriving; i++ ) await Task.Delay( 100 );
if ( them is null || !me.IsDriving ) return $"not driving, other player {them is not null}";
var way = Rotation.LookAt( (them.WorldPosition - me.Driving.WorldPosition).WithZ( 0 ) ).Angles();
typeof( Player ).GetField( "_driveAngles", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic ).SetValue( me, way );
return $"aimed, {me.Driving.WorldPosition.Distance( them.WorldPosition ):0} units away";
