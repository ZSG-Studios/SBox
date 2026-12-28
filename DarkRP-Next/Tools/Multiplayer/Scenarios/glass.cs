// Damage the lowest pane the way a weapon does (host only). Answers the pane's object id.
var pane = Game.ActiveScene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) )
	.Where( c => c.GetType().Name == "DowntownGlass" ).OrderBy( c => c.WorldPosition.z ).ThenBy( c => c.WorldPosition.Length ).FirstOrDefault();
if ( pane is not Component.IDamageable target ) return "no pane";
target.OnDamage( new DamageInfo { Damage = 50, Position = pane.WorldPosition, Origin = pane.WorldPosition + pane.WorldRotation.Forward * 40 } );
return pane.GameObject.Id.ToString();
