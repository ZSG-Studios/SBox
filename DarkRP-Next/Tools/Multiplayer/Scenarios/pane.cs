// Server: damage one Downtown pane as a hit would, through its own damage handler. Says whether it is broken.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var pane = Game.ActiveScene.GetAllObjects( true ).SelectMany( g => g.Components.GetAll<Component>() )
	.FirstOrDefault( x => x.GetType().Name == "DowntownGlass" && x.GameObject.Name.EndsWith( "@PANE@" ) );
if ( pane is not Component.IDamageable target ) return "no pane @PANE@";
target.OnDamage( new DamageInfo( 30f, pane.GameObject, null ) { Position = pane.WorldPosition } );
await Task.Delay( 200 );
return $"broken {pane.GetType().GetProperty( "IsBroken", bf ).GetValue( pane )}";
